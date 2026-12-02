using System;

namespace TopiaForge.Mods
{
    /// <summary>One viewer's physical marker bounds and visibility after shared projection.</summary>
    internal struct UiWorldMarkerPlacement
    {
        internal UiWorldMarkerPlacement(float distance, string? hiddenReason)
            : this()
        {
            Distance = distance;
            HiddenReason = hiddenReason;
        }

        internal UiWorldMarkerPlacement(UiLayoutRect glyphBounds, UiLayoutRect labelBounds, UiLayoutRect identityBounds,
            float distance, float opacity, bool onEdge, float arrowDegrees, UiGlyph glyph)
            : this()
        {
            GlyphBounds = glyphBounds;
            LabelBounds = labelBounds;
            IdentityBounds = identityBounds;
            Distance = distance;
            Opacity = opacity;
            OnEdge = onEdge;
            ArrowDegrees = arrowDegrees;
            Glyph = glyph;
            Visible = true;
        }

        internal bool Visible { get; }
        internal string? HiddenReason { get; }
        internal float Distance { get; }
        internal bool OnEdge { get; }
        internal float ArrowDegrees { get; }
        internal float Opacity { get; }
        internal UiGlyph Glyph { get; }
        internal bool GlyphOnly { get; set; }
        internal UiLayoutRect GlyphBounds { get; }
        internal UiLayoutRect LabelBounds { get; }
        internal UiLayoutRect IdentityBounds { get; }
        internal double X => GlyphBounds.X + GlyphBounds.Width * .5d;
        internal double Y => GlyphBounds.Y + GlyphBounds.Height * .5d;
    }

    /// <summary>Shared camera-space admission, screen placement and label overlap for world markers.</summary>
    internal static partial class UiWorldMarkerProjection
    {
        internal const int MaximumMarkers = 32;
        internal const float GlyphReferenceSize = 28f;
        private const float MinimumVisibleDistance = 1.5f;
        private const float FadeStart = .8f;
        private const double Gap = 4d;

        internal static bool IsValidTarget(UiWorldMarkerRequest request, bool playerAvatar) => !playerAvatar || !request.ThroughWalls;

        internal static UiLayoutDecoration LabelDecoration(UiThemeDescriptor descriptor, UiLayoutExtent extent, bool highContrast) =>
            UiLayoutDecoration.ResolveComponent(descriptor, UiThemeTarget.Badge, extent, highContrast);

        /// <summary>Places the shared row, given the measured pixel size of the label with its optional distance.</summary>
        internal static UiWorldMarkerPlacement Place(UiWorldMarkerRequest request, in UiWorldMarkerAnchor anchor,
            in UiWorldMarkerViewport viewport, UiLayoutExtent measuredLabel, bool playerAvatar, bool blocked,
            ReadOnlySpan<UiLayoutRect> hudReservations = default)
        {
            var distance = anchor.Distance;
            if (distance < MinimumVisibleDistance) return new UiWorldMarkerPlacement(distance, "too near");
            if (!float.IsFinite(distance) || distance >= request.MaximumDistance)
                return new UiWorldMarkerPlacement(distance, "too far");

            var onEdge = !anchor.IsOnScreen(viewport.Screen);
            if (onEdge && playerAvatar) return new UiWorldMarkerPlacement(distance, "player off screen");
            if (onEdge && !request.EdgeArrow) return new UiWorldMarkerPlacement(distance, null);
            if (!onEdge && blocked && (playerAvatar || !request.ThroughWalls))
                return new UiWorldMarkerPlacement(distance, "blocked");

            var safe = viewport.SafeArea;
            var glyph = viewport.GlyphSize;
            var gap = Gap * viewport.PixelsPerUnit;
            var badge = request.Identity == null ? default : UiIdentityPresentation.ImageBadge(glyph, glyph, viewport.PixelsPerUnit);
            var width = glyph + gap + measuredLabel.Width + (badge.HasArea ? gap + badge.Width : 0d);
            var height = Math.Max(glyph, measuredLabel.Height);
            if (!(glyph > 0 && measuredLabel.Width > 0 && measuredLabel.Height > 0 &&
                  double.IsFinite(width) && double.IsFinite(height) &&
                  width <= safe.Width && height <= safe.Height))
                return new UiWorldMarkerPlacement(distance, null);

            UiLayoutRect row;
            bool labelBeforeGlyph;
            var arrow = 0f;
            var size = new UiLayoutExtent(width, height);
            if (onEdge)
            {
                if (!TryPlaceEdge(anchor, viewport, size, hudReservations, out row, out var edge, out arrow))
                    return new UiWorldMarkerPlacement(distance, null);
                labelBeforeGlyph = edge == MarkerEdge.Right;
            }
            else if (!TryPlaceOnScreen(anchor, safe, size, glyph, hudReservations, out row, out labelBeforeGlyph))
            {
                return new UiWorldMarkerPlacement(distance, null);
            }

            var glyphX = labelBeforeGlyph ? row.Right - glyph : row.X;
            var labelX = labelBeforeGlyph ? row.X : row.Right - measuredLabel.Width;
            var identityX = labelBeforeGlyph ? glyphX - gap - badge.Width : glyphX + glyph + gap;
            var glyphBounds = CenteredVertically(row, glyphX, glyph, glyph);
            var labelBounds = CenteredVertically(row, labelX, measuredLabel.Width, measuredLabel.Height);
            var identityBounds = badge.HasArea ? CenteredVertically(row, identityX, badge.Width, badge.Height) : default;
            var start = request.MaximumDistance * FadeStart;
            var opacity = distance <= start ? 1f : (request.MaximumDistance - distance) / (request.MaximumDistance - start);
            return new UiWorldMarkerPlacement(glyphBounds, labelBounds, identityBounds, distance, opacity, onEdge, arrow,
                onEdge ? UiGlyph.Next : request.Glyph);
        }

        private static bool TryPlaceOnScreen(in UiWorldMarkerAnchor anchor, UiLayoutRect safe, UiLayoutExtent size, double glyph,
            ReadOnlySpan<UiLayoutRect> reservations, out UiLayoutRect row, out bool labelBeforeGlyph)
        {
            var halfGlyph = glyph * .5d;
            var right = Math.Max(safe.X, safe.Right - size.Width);
            var bottom = Math.Max(safe.Y, safe.Bottom - size.Height);
            var y = Math.Clamp(anchor.Y - size.Height * .5d, safe.Y, bottom);
            var after = new UiLayoutRect(Math.Clamp(anchor.X - halfGlyph, safe.X, right), y, size.Width, size.Height);
            var before = new UiLayoutRect(Math.Clamp(anchor.X + halfGlyph - size.Width, safe.X, right), y, size.Width, size.Height);
            var afterFits = Fits(after, safe, reservations);
            var beforeFits = Fits(before, safe, reservations);
            // Keep the glyph on its projection whenever placing the label on the other side makes room.
            labelBeforeGlyph = beforeFits && (!afterFits ||
                Math.Abs(before.Right - halfGlyph - anchor.X) < Math.Abs(after.X + halfGlyph - anchor.X));
            row = labelBeforeGlyph ? before : after;
            return beforeFits || afterFits;
        }

        private static UiLayoutRect CenteredVertically(UiLayoutRect row, double x, double width, double height) =>
            new UiLayoutRect(x, row.Y + (row.Height - height) * .5d, width, height);

        /// <summary>Demotes overlapping labels in nearest-first order and returns the number of far-to-near draw indices.</summary>
        internal static int ResolveOverlap(Span<UiWorldMarkerPlacement> placements, Span<int> drawOrder)
        {
            if (drawOrder.Length < placements.Length)
                throw new ArgumentException("The draw-order buffer needs a slot for each placement.", nameof(drawOrder));

            // Continuous distances can reorder viewers' markers. At equal distance the earlier input keeps precedence.
            var count = 0;
            for (var index = 0; index < placements.Length; index++)
            {
                ref var placement = ref placements[index];
                if (!placement.Visible) continue;
                placement.GlyphOnly = false;
                var insertion = count;
                while (insertion > 0 && placement.Distance < placements[drawOrder[insertion - 1]].Distance)
                {
                    drawOrder[insertion] = drawOrder[insertion - 1];
                    insertion--;
                }
                drawOrder[insertion] = index;
                count++;
            }

            for (var farther = 1; farther < count; farther++)
            {
                ref var placement = ref placements[drawOrder[farther]];
                for (var nearer = 0; nearer < farther; nearer++)
                {
                    ref var other = ref placements[drawOrder[nearer]];
                    if (other.GlyphOnly || !placement.LabelBounds.Intersects(other.LabelBounds)) continue;
                    placement.GlyphOnly = true;
                    break;
                }
            }

            drawOrder.Slice(0, count).Reverse();
            return count;
        }
    }
}
