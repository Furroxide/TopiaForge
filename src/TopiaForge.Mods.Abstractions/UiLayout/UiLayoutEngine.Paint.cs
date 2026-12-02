using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    internal sealed partial class UiLayoutEngine
    {
        private readonly List<PaintRecord> paint = new List<PaintRecord>();

        private void Place(Slot root, UiLayoutRect clip, UiOuterScroll? outerScroll)
        {
            var clips = new PlacementClips(clip, clip, clip, null);
            if (outerScroll is { } outer)
            {
                var top = -outer.BeforeComposition;
                var height = Math.Max(outer.ApertureHeight, outer.BeforeComposition + root.Size.Height + outer.AfterComposition);
                var viewport = new UiLayoutRect(clip.X, top, clip.Width, outer.ApertureHeight);
                var canvas = new UiLayoutRect(clip.X, top, clip.Width, height);
                // Admission considers every legal offset. Renderers apply the current crop to the same layout.
                var projection = new ScrollProjection(null, viewport, height - outer.ApertureHeight);
                clips = new PlacementClips(clip, clip, canvas, projection);
            }
            Place(root, 0, 0, clips, default);
        }

        private void Place(Slot slot, double x, double y, PlacementClips clips, UiDecorationRotation parentRotation)
        {
            var bounds = new UiLayoutRect(x, y, slot.Size.Width, slot.Size.Height);
            var placement = slot.Placement;
            var rotation = parentRotation.Then(bounds, placement.TiltDegrees);
            placement.Bounds = bounds;
            placement.Clip = clips.Visible;
            placements.Add(placement);
            var protectedGroup = slot.PaintKind == UiLayoutPaintKind.Protected;
            if (protectedGroup && !clips.Content.Contains(bounds)) throw Clipped(slot);
            if (protectedGroup && rotation.Active && clips.Scroll == null && !clips.Paint.Contains(rotation.Bounds(bounds)))
                throw Clipped(slot);
            if (protectedGroup && clips.Scroll is { } scroll)
            {
                // Keep existing fixed-mask clipping of outer paint. The remaining focus envelope and full
                // hit target must fit in the scroll aperture at a legal offset.
                var required = rotation.Bounds(bounds.WithOutsets(slot.FocusOutsets)).Intersect(clips.Paint);
                if (!scroll.CanReveal(required, slot.ScrollLineHeight)) throw Clipped(slot);
            }

            if (slot.PaintKind != UiLayoutPaintKind.None)
            {
                var rectangle = slot.LocalPaintBounds?.Translate(x, y) ?? bounds;
                var normal = rectangle.WithOutsets(slot.PaintOutsets);
                var focused = rectangle.WithOutsets(new UiLayoutOutsets(
                    Math.Max(slot.PaintOutsets.Left, slot.FocusOutsets.Left),
                    Math.Max(slot.PaintOutsets.Top, slot.FocusOutsets.Top),
                    Math.Max(slot.PaintOutsets.Right, slot.FocusOutsets.Right),
                    Math.Max(slot.PaintOutsets.Bottom, slot.FocusOutsets.Bottom)));
                var paintedNormal = rotation.Bounds(normal);
                var paintedFocus = rotation.Bounds(focused);
                placement.PaintBounds = paintedFocus.Intersect(clips.Visible);
                paint.Add(new PaintRecord(placement, slot.PaintKind,
                    paintedNormal.Intersect(clips.Paint), paintedFocus.Intersect(clips.Paint), clips.Scroll,
                    rotation, normal, focused));
            }

            var childClips = ClipChildren(slot, bounds, clips, rotation);
            foreach (var child in slot.Children)
            {
                Place(child, x + child.X, y + child.Y, childClips, rotation);
            }
        }

        private static PlacementClips ClipChildren(Slot slot, UiLayoutRect bounds, PlacementClips inherited,
            UiDecorationRotation rotation)
        {
            var content = inherited.Content.Intersect(bounds);
            if (!slot.ClipsChildren) return new PlacementClips(content, inherited.Visible, inherited.Paint, inherited.Scroll);
            var paintedBounds = rotation.Bounds(bounds);
            var visible = inherited.Visible.Intersect(paintedBounds);
            if (slot.Node is UiScroll && bounds.HasArea && inherited.Content.Contains(bounds))
            {
                // Validate the whole vertical scroll canvas. Rows beyond the current crop can become visible together.
                var canvas = new UiLayoutRect(content.X, bounds.Y, content.Width,
                    Math.Max(bounds.Height, slot.Children[0].Size.Height));
                var scroll = new ScrollProjection(inherited.Scroll, inherited.Paint.Intersect(bounds), canvas.Height - bounds.Height);
                return new PlacementClips(canvas, visible, canvas, scroll);
            }

            return new PlacementClips(content, visible, inherited.Paint.Intersect(paintedBounds), inherited.Scroll);
        }

        private void ValidatePaint()
        {
            var protectedGroups = new List<PaintRecord>();
            var backdrops = new List<PaintRecord>();
            foreach (var later in paint)
            {
                foreach (var earlier in protectedGroups)
                {
                    if (VisibleTogether(later.Placement, earlier.Placement) && later.Intersects(earlier))
                        throw new UiLayoutException(UiLayoutFailure.OccludedContent, later.Placement.Path,
                            "This painter covers a protected group at " + earlier.Placement.Path + ".");
                }

                if (later.Kind == UiLayoutPaintKind.Protected)
                {
                    foreach (var backdrop in backdrops)
                    {
                        if (!VisibleTogether(later.Placement, backdrop.Placement) || !later.Intersects(backdrop)) continue;
                        later.Placement.RequiresBackplate = true;
                        break;
                    }
                    protectedGroups.Add(later);
                }
                else if (later.Kind == UiLayoutPaintKind.Image || later.Placement.Node is UiBox)
                {
                    backdrops.Add(later);
                }
            }
        }

        private readonly struct PlacementClips
        {
            internal PlacementClips(UiLayoutRect content, UiLayoutRect visible, UiLayoutRect paint, ScrollProjection? scroll)
            {
                Content = content;
                Visible = visible;
                Paint = paint;
                Scroll = scroll;
            }

            internal UiLayoutRect Content { get; }
            internal UiLayoutRect Visible { get; }
            internal UiLayoutRect Paint { get; }
            internal ScrollProjection? Scroll { get; }
        }

        private readonly struct PaintRecord
        {
            internal PaintRecord(UiLayoutPlacement placement, UiLayoutPaintKind kind, UiLayoutRect normal, UiLayoutRect focused,
                ScrollProjection? scroll, UiDecorationRotation rotation, UiLayoutRect unrotated, UiLayoutRect unrotatedFocus)
            {
                Placement = placement;
                Kind = kind;
                Normal = normal;
                Focused = focused;
                Scroll = scroll;
                Rotation = rotation;
                Unrotated = unrotated;
                UnrotatedFocus = unrotatedFocus;
            }

            internal UiLayoutPlacement Placement { get; }
            internal UiLayoutPaintKind Kind { get; }
            private UiLayoutRect Normal { get; }
            private UiLayoutRect Focused { get; }
            private ScrollProjection? Scroll { get; }
            private UiDecorationRotation Rotation { get; }
            private UiLayoutRect Unrotated { get; }
            private UiLayoutRect UnrotatedFocus { get; }

            // Only one control has input focus. Check each possible ring against the other group's normal paint.
            internal bool Intersects(PaintRecord other)
            {
                // Siblings moving in the same rotated coordinate system preserve their existing separation.
                if (Rotation.Active && Rotation.SameAs(other.Rotation) && ReferenceEquals(Scroll, other.Scroll) &&
                    !Unrotated.Intersects(other.UnrotatedFocus) && !UnrotatedFocus.Intersects(other.Unrotated))
                    return false;
                var common = ScrollProjection.Common(Scroll, other.Scroll);
                var normal = ScrollProjection.Sweep(Normal, Scroll, common);
                var focused = ScrollProjection.Sweep(Focused, Scroll, common);
                return normal.Intersects(ScrollProjection.Sweep(other.Focused, other.Scroll, common)) ||
                    focused.Intersects(ScrollProjection.Sweep(other.Normal, other.Scroll, common));
            }
        }

        private sealed class ScrollProjection
        {
            private readonly ScrollProjection? parent;
            private readonly UiLayoutRect viewport;
            private readonly double maximumOffset;
            private readonly int depth;

            internal ScrollProjection(ScrollProjection? parent, UiLayoutRect viewport, double maximumOffset)
            {
                this.parent = parent;
                this.viewport = viewport;
                this.maximumOffset = maximumOffset;
                depth = (parent?.depth ?? 0) + 1;
            }

            internal bool CanReveal(UiLayoutRect rect, double? lineHeight)
            {
                var reveal = new UiVerticalReveal(rect.Y, rect.Height, lineHeight);
                for (ScrollProjection? scroll = this; scroll != null; scroll = scroll.parent)
                    if (!reveal.Project(scroll.viewport.Y, scroll.viewport.Bottom, -scroll.maximumOffset)) return false;
                return true;
            }

            // Movement shared by both painters preserves their relative positions.
            internal static ScrollProjection? Common(ScrollProjection? left, ScrollProjection? right)
            {
                while (!ReferenceEquals(left, right))
                {
                    if (left == null || right == null) return null;
                    if (left.depth >= right.depth) left = left.parent;
                    else right = right.parent;
                }
                return left;
            }

            internal static UiLayoutRect Sweep(UiLayoutRect rect, ScrollProjection? scroll, ScrollProjection? common)
            {
                while (rect.HasArea && scroll != null && !ReferenceEquals(scroll, common))
                {
                    // Clip in this scroll's parent canvas before applying any movement of that canvas.
                    rect = new UiLayoutRect(rect.X, rect.Y - scroll.maximumOffset, rect.Width, rect.Height + scroll.maximumOffset)
                        .Intersect(scroll.viewport);
                    scroll = scroll.parent;
                }
                return rect;
            }
        }
    }
}
