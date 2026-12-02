using System;
using System.Collections.Generic;

namespace TopiaForge.Mods.Testing
{
    internal sealed partial class FakeUiTreeCapture
    {
        private static readonly UiCaptureViewport ReferenceViewport = new UiCaptureViewport(1920, 1080);
        internal static bool VerifyComposition(FakeUiService service, FakeUiSurface surface, UiNode? content, FakeUiImages images) =>
            VerifyComposition(service, surface, content, images, out _);

        internal static bool VerifyComposition(FakeUiService service, FakeUiSurface surface, UiNode? content, FakeUiImages images,
            out UiLayoutResult? measured)
        {
            measured = null;
            if (content == null && surface.Request.Kind != UiSurfaceKind.Overlay) return true;
            var capture = new FakeUiTreeCapture(service, surface, ReferenceViewport, UiCaptureControlState.Rest, null, images);
            return surface.Request.Kind == UiSurfaceKind.Overlay
                ? capture.VerifyOverlay(content, out measured)
                : capture.VerifyComposition(content!, out measured, admitting: true);
        }

        private bool VerifyComposition(UiNode content, out UiLayoutResult? measured, bool admitting = false)
        {
            var (body, bodyClip, origin) = CompositionArea(SurfaceBounds());
            var (layout, placeholderOverlap) = ArrangePresentation(content, body, origin);
            measured = layout;
            if (!placeholderOverlap && !HasUnfittingImage(layout, body.X, origin)) return true;
            if (admitting && surface.Receiver == null && !ImageNoticeFits(body, bodyClip))
                throw new UiLayoutException(UiLayoutFailure.ClippedContent, "/fallback", "The image fallback notice cannot fit.");
            return false;
        }

        private (UiCaptureRect Body, UiCaptureRect Clip, float Origin) CompositionArea(UiCaptureRect bounds)
        {
            var padding = 12f * layoutScale;
            var interior = bounds.Inset(padding, padding, 2f * padding, padding);
            var clip = interior.Inset(0f, TextSize(UiTextStyle.Heading) + gap, 0f, 0f);
            var body = clip.Inset(gap, 0f, gap, 0f);
            var origin = body.Y;
            if (surface.Body.Length != 0) origin += MeasureText(surface.Body, UiTextStyle.Body, body.Width).Height + gap;
            return (body, clip, origin);
        }

        private bool TryArrangeClampedHudArtwork(UiNode content, out UiLayoutResult layout, out UiCaptureRect body, out float origin)
        {
            layout = null!;
            body = default;
            origin = 0f;
            if (surface.Request.Kind != UiSurfaceKind.Hud || !images.HasUnreadyLabels()) return false;
            var physical = SurfaceBounds();
            var width = surface.Request.Width * layoutScale;
            var height = surface.Request.Height * layoutScale;
            if (physical.Width >= width && physical.Height >= height) return false;

            // The authored placement supplies hidden image geometry when only the retained HUD aperture shrinks.
            (body, _, origin) = CompositionArea(new UiCaptureRect(physical.X, physical.Y, width, height));
            try
            {
                (layout, var placeholderOverlap) = ArrangePresentation(content, body, origin);
                return placeholderOverlap || HasUnfittingImage(layout, body.X, origin);
            }
            catch (UiLayoutException) { return false; }
        }

        private (UiLayoutResult Layout, bool PlaceholderOverlap) ArrangePresentation(UiNode content, UiCaptureRect body, float top)
        {
            try { return (Arrange(content, body, top, MeasurePlacement), false); }
            catch (UiLayoutException failure) when (failure.Failure == UiLayoutFailure.OccludedContent && images.HasUnreadyLabels())
            {
                try { return (Arrange(content, body, top, MeasureWithoutPlaceholderLabels), true); }
                catch (UiLayoutException) { }
                throw;
            }
        }

        private UiLayoutResult Arrange(UiNode content, UiCaptureRect body, float top, UiLayoutMeasureLeaf measure)
        {
            var width = body.Width / (double)layoutScale;
            var limits = surface.Request.Kind is UiSurfaceKind.Window or UiSurfaceKind.FullscreenTool
                ? UiLayoutConstraints.ForVerticalScroll(width, body.Height / (double)layoutScale,
                    Math.Max(0d, (top - body.Y) / (double)layoutScale))
                : new UiLayoutConstraints(width, width, 0d, Math.Max(0, (body.Bottom - top) / (double)layoutScale));
            return UiLayoutEngine.Arrange(content, limits, measure, layoutScale, preferences.HighContrast, decorations: DecorationContext);
        }

        private UiLayoutLeafMeasurement MeasurePlacement(UiNode node, UiLayoutConstraints limits, bool disabled)
        {
            if (node is UiKeyGlyph or UiActionSlot) return MeasureAction(node, limits);
            if (node is UiParticipant participant) return MeasureParticipant(participant, limits);
            if (node is UiSteps sequence) return MeasureSteps(sequence, limits);
            if (node is UiLog log) return MeasureLog(log, limits);
            if (node is UiIcon or UiImage or UiBadge or UiPips) return MeasureArt(node, limits);
            if (node is UiStatBar or UiCountdown { UsesStatusFormat: true } or UiProgress { Thresholds: not null })
                return MeasureStatus(node, limits);
            if (node is UiCard || node is UiBox)
            {
                var extent = new UiLayoutExtent(limits.MinWidth, limits.MinHeight);
                var decoration = ResolveDecoration(node, extent);
                return new UiLayoutLeafMeasurement(extent, UiLayoutPaintKind.Painter, decoration.ShadowOutsets);
            }

            var pixels = MeasureLeaf(node, (float)(limits.MaxWidth * layoutScale));
            var size = new UiLayoutExtent(ToReferenceUnits(pixels.Width, limits.MaxWidth),
                ToReferenceUnits(pixels.Height, limits.MaxHeight));
            var interactive = UiLayoutTree.IsInteractive(node);
            var shadows = node is UiButton button && button.Style != UiButtonStyle.Ghost && !disabled && !preferences.HighContrast
                ? new UiLayoutOutsets(3d, 0d, 0d, 4d) : default;
            var focus = interactive && !disabled ? (preferences.HighContrast ? 5d : 4d) : 0d;
            return new UiLayoutLeafMeasurement(size, UiLayoutPaintKind.None, shadows, new UiLayoutOutsets(focus, focus, focus, focus),
                scrollLineHeight: node is UiText text ? TextSize(text.Style) / (double)layoutScale : null);
        }

        private UiLayoutLeafMeasurement MeasureWithoutPlaceholderLabels(UiNode node, UiLayoutConstraints limits, bool disabled) =>
            node is UiImage image ? MeasureImage(image, protectLabel: false) : MeasurePlacement(node, limits, disabled);

        private double ToReferenceUnits(float pixels, double limit)
        {
            var units = pixels / (double)layoutScale;
            return units > limit && units - limit < 0.0001d ? limit : units;
        }

        private void PaintComposition(UiNode content, UiCaptureRect body, UiCaptureRect clip, float top, float scrollOffset)
        {
            var unscrolled = top + scrollOffset * layoutScale;
            var origin = surface.Request.Kind == UiSurfaceKind.Hud ? unscrolled : top;
            UiLayoutResult layout;
            bool placeholderOverlap;
            try { (layout, placeholderOverlap) = ArrangePresentation(content, body, unscrolled); }
            catch (UiLayoutException failure)
            {
                if (TryArrangeClampedHudArtwork(content, out var retained, out var authoredBody, out var authoredOrigin))
                    PaintImageFallback(retained, authoredBody, clip, authoredOrigin);
                else PaintLayoutFailure(body, clip, failure);
                return;
            }

            if (placeholderOverlap || HasUnfittingImage(layout, body.X, origin))
            {
                PaintImageFallback(layout, body, clip, origin);
                return;
            }

            PaintPlacedComposition(layout, body, clip, origin, UiPaintRole.Surface);
        }

        private void PaintPlacedComposition(UiLayoutResult layout, UiCaptureRect body, UiCaptureRect clip, float origin,
            UiPaintRole rootBackdrop, string prefix = "", UiCaptureMotion? forcedMotion = null,
            UiDecorationRotation inheritedRotation = default)
        {
            var paintContexts = new Dictionary<UiLayoutPlacement,
                (UiPaintRole Backdrop, UiDecorationRotation Rotation, UiCaptureRect DescendantClip)>(layout.Placements.Count);
            foreach (var placement in layout.Placements)
            {
                if (!VisibleTabPage(placement)) continue;
                currentMotion = forcedMotion ?? ObserveMotion(placement);
                var paintParent = placement.Parent == null
                    ? (Backdrop: rootBackdrop, Rotation: inheritedRotation, DescendantClip: clip)
                    : paintContexts[placement.Parent];
                backdrop = paintParent.Backdrop;
                inheritedDisabled = placement.Disabled;
                var node = placement.Node;
                var path = prefix + placement.Path;
                if (node.Id != null) path += ":" + Uri.EscapeDataString(node.Id);
                var bounds = ScreenRect(placement.Bounds, body.X, origin);
                var boundsClip = paintParent.DescendantClip;
                currentRotation = paintParent.Rotation.Then(LayoutRect(bounds), placement.TiltDegrees);
                if (node is UiImage image)
                {
                    var art = images[image];
                    bounds = ScreenRect(UiImageProjection.FixedBox(placement.Bounds, art.Width, art.Height), body.X, origin);
                }
                if (placement.RequiresBackplate && (images.HasImages || placement.DecoratedBackground.HasValue) &&
                    node is UiText or UiCountdown)
                {
                    Add(path + "/backplate", null, "TextBackplate", bounds, boundsClip,
                        new UiCaptureNodeContent(string.Empty, string.Empty, 0f, 0f, UiCaptureNodeFlags.Decorative),
                        new UiCaptureNodePaint(null, scheme.GetPair(backdrop).Fill));
                }
                if (forcedMotion == null && node is UiAnimatedSwitcher switcher)
                    PaintOutgoing(switcher, path, bounds, boundsClip, body.Width, currentRotation);
                switch (node)
                {
                    case UiTabs:
                        Add(path, node.Id, nameof(UiTabs), bounds, boundsClip, EmptyContent, default);
                        break;
                    case UiTooltip tooltip:
                        PaintTooltip(tooltip, path, bounds, boundsClip);
                        break;
                    case UiButton tabButton when placement.Parent?.Node is UiTabs tabs && placement.ChildIndex >= tabs.Tabs.Count:
                        PaintTab(tabs, tabButton, placement.ChildIndex - tabs.Tabs.Count, path, bounds, boundsClip);
                        break;
                    case UiCard:
                    case UiBox:
                        PaintDecoration(placement, path, bounds, boundsClip);
                        break;
                    case UiDivider divider:
                        var thickness = (preferences.HighContrast ? 3f : 2f) * layoutScale;
                        var inset = (int)divider.Before * layoutScale;
                        var stroke = currentRotation.Active
                            ? RotatedCaptureBounds(new UiCaptureRect(bounds.X, bounds.Y + inset, bounds.Width,
                                Math.Clamp(bounds.Height - inset, 0f, thickness)), currentRotation).Intersect(boundsClip)
                            : ScreenRect(placement.PaintBounds, body.X, origin);
                        Add(path, node.Id, nameof(UiDivider), stroke, boundsClip, EmptyContent,
                            new UiCaptureNodePaint(scheme.ResolveBoundary(backdrop), scheme.GetPair(backdrop).Fill,
                                borderWidth: Math.Min(thickness, stroke.Height)), alreadyRotated: true);
                        break;
                    case UiLayoutNode:
                    case UiAnimatedSwitcher:
                    case UiStaggered:
                    case UiScroll:
                    case UiSplitPane:
                    case UiPadding:
                    case UiSizedBox:
                    case UiExpanded:
                    case UiSpacer:
                    case UiPositioned:
                        Add(path, node.Id, node.GetType().Name, bounds, boundsClip, EmptyContent, default);
                        break;
                    default:
                        PaintLeaf(node, path, bounds, boundsClip);
                        break;
                }

                var descendantClip = node is UiScroll or UiStack
                    ? boundsClip.Intersect(RotatedCaptureBounds(bounds, currentRotation))
                    : boundsClip;
                paintContexts.Add(placement, (backdrop, currentRotation, descendantClip));
            }
            currentMotion = null;
            currentRotation = default;
        }

        private bool VisibleTabPage(UiLayoutPlacement placement)
        {
            for (var page = placement.TabPage; page != null; page = page.Parent)
                if (surface.ActiveTabIndex((UiTabs)page.Group.Node) != page.PageIndex) return false;
            return true;
        }

        private void PaintDecoration(UiLayoutPlacement placement, string path, UiCaptureRect bounds, UiCaptureRect clip)
        {
            var node = placement.Node;
            var style = ResolveDecoration(node, new UiLayoutExtent(placement.Bounds.Width, placement.Bounds.Height));
            var pair = scheme.GetPair(style.Fill);
            var paint = new UiCaptureNodePaint(null, pair.Fill, (float)(style.CornerRadius * layoutScale),
                (float)(style.BorderWidth * layoutScale), (float)(style.ShadowX * layoutScale),
                (float)(style.ShadowY * layoutScale), style.StyleId, placement.Artwork, placement.TiltDegrees);
            var flags = placement.Disabled ? UiCaptureNodeFlags.Disabled : UiCaptureNodeFlags.None;
            var selected = node is UiCard { Selected: true };
            if (selected) flags |= UiCaptureNodeFlags.Selected | UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue;
            if (node is UiBox) flags |= UiCaptureNodeFlags.Decorative;
            Add(path, node.Id, node.GetType().Name, bounds, clip,
                new UiCaptureNodeContent(string.Empty, selected ? "Selected" : string.Empty, 0f, 0f, flags), paint);
            if (node is UiCard) backdrop = style.Fill;
        }

        private UiDecorationLayoutContext DecorationContext =>
            new UiDecorationLayoutContext(theme.Descriptor, declaredTheme, useHudScheme);

        private UiLayoutDecoration ResolveDecoration(UiNode node, UiLayoutExtent size) =>
            UiLayoutDecoration.Resolve(node, theme.Descriptor, declaredTheme, size, preferences.HighContrast);

        private void PaintLayoutFailure(UiCaptureRect body, UiCaptureRect clip, UiLayoutException failure)
        {
            var hud = surface.Request.Kind == UiSurfaceKind.Hud;
            if (hud) nodes.Clear();
            var clipped = failure.Failure == UiLayoutFailure.ClippedContent;
            var occluded = failure.Failure == UiLayoutFailure.OccludedContent;
            var flags = UiTreeCapture.LayoutDiagnosticFlags(failure.Failure);
            nodes.Add(new UiCapturedNode(failure.Path, null, "LayoutDiagnostic", default,
                new UiCaptureNodeContent(string.Empty, string.Empty, 0f, 0f, flags), default,
                theme.Descriptor.Id, usedFallback: true, isRendered: false, clipped, occluded));

            if (hud)
            {
                PaintHudLayoutNotice();
                return;
            }

            var kit = UiThemePackParser.Default;
            var pair = kit.SelectScheme(useHudScheme, preferences.HighContrast).GetPair(UiPaintRole.Surface);
            var size = MeasureText(UiHudLayoutNotice.Text, UiTextStyle.Body, body.Width, descriptor: kit);
            var bounds = new UiCaptureRect(body.X, body.Y, size.Width, size.Height);
            PaintNoticeText("/fallback", "LayoutFallback", UiHudLayoutNotice.Text, UiTextStyle.Body, bounds, pair,
                bounds.Overlaps(clip), clipped: !clip.Contains(bounds));
        }

        private UiCaptureRect ScreenRect(UiLayoutRect bounds, float left, float top) => new UiCaptureRect(
            left + (float)(bounds.X * layoutScale), top + (float)(bounds.Y * layoutScale),
            (float)(bounds.Width * layoutScale), (float)(bounds.Height * layoutScale));

        private static UiLayoutRect LayoutRect(UiCaptureRect bounds) =>
            new UiLayoutRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);

        private static UiCaptureRect RotatedCaptureBounds(UiCaptureRect bounds, UiDecorationRotation rotation) =>
            rotation.Active ? CaptureRect(rotation.Bounds(LayoutRect(bounds))) : bounds;

        private bool Enabled(bool authored) => authored && !inheritedDisabled;
    }
}
