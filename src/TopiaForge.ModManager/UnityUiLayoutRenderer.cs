using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        /// <summary>Retains a native view for each occurrence in a measured declarative tree.</summary>
        private sealed partial class UnityUiLayoutRenderer
        {
            private readonly UiNode content;
            private readonly TopiaForgeContainer stage;
            private readonly UiSurfaceArtwork? artwork;
            private readonly UiSurfaceInputContext? input;
            private readonly Dictionary<UiNode, NativeLeaf> leaves = new Dictionary<UiNode, NativeLeaf>(NodeIdentity.Instance);
            private readonly Dictionary<UiNode, NativeArtLeaf> art = new Dictionary<UiNode, NativeArtLeaf>(NodeIdentity.Instance);
            private readonly Dictionary<UiNode, NativeStatusLeaf> status = new Dictionary<UiNode, NativeStatusLeaf>(NodeIdentity.Instance);
            private Dictionary<UiNode, TopiaForgeSteps>? stepViews;
            private Dictionary<UiNode, TopiaForgeLogView>? logViews;
            private Dictionary<string, TopiaForgeLogView>? retainedLogs;
            private readonly bool logScroll;
            private readonly NativeNode root;
            private NativeArtLeaf? unavailableImage;
            internal string? UnavailableImagePath { get; private set; }
            internal bool HasRetainedImageNotice => unavailableImage?.IsMissingSemanticImage == true;

            private UnityUiLayoutRenderer(UiNode content, TopiaForgeContainer stage, UiThemeDescriptor? declared,
                UiCallbackGate callbacks, UiGraphRetentionTransaction graphs, UiSurfaceArtwork? artwork,
                UnityUiLayoutRenderer? previous, Action? pageChanged, UiSurfaceInputContext? input,
                UiParticipantReadoutSource? participantReadouts, bool logScroll)
            {
                this.participantReadouts = participantReadouts;
                this.logScroll = logScroll;
                this.content = content;
                this.stage = stage;
                this.artwork = artwork;
                this.input = input;
                root = Create(content, stage, declared, UiPaintRole.Surface, false, callbacks, graphs, previous, pageChanged);
                root.Container.EnsureLayoutElement().ignoreLayout = true;
            }

            /// <summary>Builds and verifies a replacement in the caller's hidden staging container.</summary>
            internal static UnityUiLayoutRenderer Stage(UiNode content, TopiaForgeContainer stage, UiLayoutConstraints limits,
                UiThemeDescriptor? declared, UiCallbackGate callbacks, UiGraphRetentionTransaction graphs,
                UiSurfaceArtwork? artwork = null, UnityUiLayoutRenderer? previous = null, Action? pageChanged = null,
                UiSurfaceInputContext? input = null, UiParticipantReadoutSource? participantReadouts = null, bool logScroll = true)
            {
                UiLayoutTree.Validate(content);
                var renderer = new UnityUiLayoutRenderer(content, stage, declared, callbacks, graphs, artwork, previous, pageChanged,
                    input, participantReadouts, logScroll);
                renderer.Rearrange(limits, declared, previous);
                return renderer;
            }

            /// <summary>Validates a dirty viewport or theme against the retained native leaves before applying geometry.</summary>
            internal void Rearrange(UiLayoutConstraints limits, UiThemeDescriptor? declared,
                UnityUiLayoutRenderer? previous = null)
            {
                var theme = root.Container.ResolvedTheme;
                var effective = theme.Descriptor ?? UiThemePackParser.Default;
                var canvas = stage.Go.GetComponentInParent<Canvas>(includeInactive: true);
                var pixelsPerUnit = canvas != null && canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;
                var protectImageLabels = true;
                var measuredMissingImage = false;
                var decorations = new UiDecorationLayoutContext(effective, declared, theme.Scheme == TopiaForgeScheme.Hud);
                UiLayoutResult result;
                try { result = UiLayoutEngine.Arrange(content, limits, Measure, pixelsPerUnit, theme.HighContrast, decorations); }
                catch (UiLayoutException error) when (measuredMissingImage && error.Failure == UiLayoutFailure.OccludedContent)
                {
                    // If valid image paint alone fits, only the temporary label needs the kit notice.
                    protectImageLabels = false;
                    result = UiLayoutEngine.Arrange(content, limits, Measure, pixelsPerUnit, theme.HighContrast, decorations);
                }
                var positions = PreparePositions(result, effective, declared, theme.HighContrast, previous);
                var scheme = effective.SelectScheme(theme.Scheme == TopiaForgeScheme.Hud, theme.HighContrast);
                UnavailableImagePath = null;
                unavailableImage = null;
                foreach (var position in positions)
                {
                    if (!IsVisibleTabPage(position.Placement)) continue;
                    if (position.View.Art is not { } leaf ||
                        (protectImageLabels ? !leaf.NeedsImageNotice(position.Bounds) : !leaf.IsMissingSemanticImage)) continue;
                    UnavailableImagePath = position.Placement.Path;
                    unavailableImage = leaf;
                    break;
                }
                foreach (var position in positions) ApplyPosition(position, scheme, theme, effective, declared);
                stage.Fixed((float)result.Size.Width, (float)result.Size.Height);

                UiLayoutLeafMeasurement Measure(UiNode node, UiLayoutConstraints constraints, bool disabled)
                {
                    if (node is UiCard or UiBox)
                    {
                        var bounds = new UiLayoutExtent(constraints.MaxWidth, constraints.MaxHeight);
                        var decoration = UiLayoutDecoration.Resolve(node, effective, declared, bounds, theme.HighContrast);
                        return new UiLayoutLeafMeasurement(bounds, UiLayoutPaintKind.Painter, decoration.ShadowOutsets);
                    }

                    if (status.TryGetValue(node, out var statusLeaf))
                        return statusLeaf.Measure(constraints, effective, declared, theme.HighContrast);
                    if (node is UiSteps && stepViews!.TryGetValue(node, out var steps)) return steps.Measure(constraints, theme, effective);
                    if (node is UiLog && logViews!.TryGetValue(node, out var log))
                    {
                        var size = log.Measure((float)constraints.MaxWidth);
                        var decoration = log.Decoration((float)size.Width, (float)size.Height);
                        return new UiLayoutLeafMeasurement(size, UiLayoutPaintKind.Protected, decoration.ShadowOutsets);
                    }
                    if (node is UiParticipant && participantMeasurements!.TryGetValue(node, out var participant))
                    {
                        var size = participant.Measure((float)constraints.MaxWidth);
                        var decoration = participant.Decoration((float)size.Width, (float)size.Height);
                        return new UiLayoutLeafMeasurement(size, UiLayoutPaintKind.Protected, decoration.ShadowOutsets);
                    }
                    if (keyGlyphs.TryGetValue(node, out var glyph)) return glyph.Measure(constraints);
                    if (actionSlots.TryGetValue(node, out var slot)) return slot.Measure(effective, declared, theme.HighContrast);
                    if (!art.TryGetValue(node, out var artLeaf)) return leaves[node].Measure(node, constraints, disabled);
                    measuredMissingImage |= artLeaf.IsMissingSemanticImage;
                    return artLeaf.Measure(constraints, effective, declared, theme.HighContrast, protectImageLabels);
                }
            }

            private NativeNode Create(UiNode node, TopiaForgeContainer parent, UiThemeDescriptor? declared, UiPaintRole backdrop,
                bool ancestorDisabled, UiCallbackGate callbacks, UiGraphRetentionTransaction graphs,
                UnityUiLayoutRenderer? previous, Action? pageChanged)
            {
                var view = new NativeNode(parent.CreateChild(node.Id ?? node.GetType().Name));
                var childRoot = view.Container;
                switch (node)
                {
                    case UiAnimatedSwitcher or UiStaggered:
                        RegisterMotion(node, view);
                        break;
                    case UiCard or UiBox:
                        view.Shadow = AddGraphic<TopiaForgeRoundedImage>(view.Container, "Shadow");
                        view.Fill = AddGraphic<TopiaForgeRoundedImage>(view.Container, "Fill");
                        view.Border = AddGraphic<TopiaForgeRoundedImage>(view.Container, "Border");
                        if (node is UiCard card)
                        {
                            var theme = view.Container.ResolvedTheme;
                            var effective = theme.Descriptor ?? UiThemePackParser.Default;
                            backdrop = UiLayoutDecoration.Resolve(node, effective, declared, default, theme.HighContrast).Fill;
                            ancestorDisabled |= card.Disabled;
                            if (card.Selected) view.Mark = AddGraphic<Image>(view.Container, "Selection mark");
                        }
                        break;
                    case UiDivider:
                        view.Divider = AddGraphic<UnityUiLayoutDivider>(view.Container, "Divider");
                        break;
                    case UiStack:
                        view.Container.Go.AddComponent<RectMask2D>();
                        break;
                    case UiScroll:
                        childRoot = CreateScroll(view);
                        break;
                    case UiTabs tabs:
                        CreateTabs(tabs, view, declared, backdrop, ancestorDisabled, callbacks, graphs, previous, pageChanged);
                        return view;
                    case UiLayoutNode or UiPadding or UiSizedBox or UiExpanded or UiSpacer or UiPositioned or UiSplitPane or UiTooltip:
                        break;
                    case UiIdentitySwatch swatch:
                        view.Backplate = AddGraphic<Image>(view.Container, "Identity backing");
                        view.IdentitySwatch = new TopiaForgeIdentitySwatchView(view.Container, swatch.Identity, backdrop);
                        return view;
                    case UiIcon or UiBadge or UiPips or UiImage:
                        view.Backplate = AddGraphic<Image>(view.Container, "Art backing");
                        view.Backplate.enabled = false;
                        var artHost = view.Container.CreateChild("Artwork");
                        TopiaForgeAnchors.Stretch(artHost.Rect);
                        view.Art = new NativeArtLeaf(artHost, node, artwork, callbacks);
                        art.TryAdd(node, view.Art);
                        return view;
                    case UiLog log:
                        view.Log = new TopiaForgeLogView(view.Container, log, hud: !logScroll, backdrop: backdrop);
                        (logViews ??= new Dictionary<UiNode, TopiaForgeLogView>(NodeIdentity.Instance)).TryAdd(node, view.Log);
                        return view;
                    case UiSteps steps:
                        view.Steps = new TopiaForgeSteps(view.Container, steps, callbacks.Clock, callbacks.ClockEpoch);
                        (stepViews ??= new Dictionary<UiNode, TopiaForgeSteps>(NodeIdentity.Instance)).TryAdd(node, view.Steps);
                        return view;
                    case UiParticipant participant:
                        CreateParticipant(view, participant, backdrop);
                        return view;
                    case UiKeyGlyph keyGlyph:
                        CreateKeyGlyph(view, keyGlyph);
                        return view;
                    case UiActionSlot slot:
                        CreateActionSlot(view, slot, callbacks);
                        return view;
                    default:
                        view.Backplate = AddGraphic<Image>(view.Container, "Text backing");
                        view.Backplate.enabled = false;
                        var leafHost = view.Container.CreateChild("Widget");
                        TopiaForgeAnchors.Stretch(leafHost.Rect);
                        if (NativeStatusLeaf.Handles(node))
                        {
                            var statusHost = leafHost.CreateChild("Status");
                            TopiaForgeAnchors.Stretch(statusHost.Rect);
                            view.Status = new NativeStatusLeaf(statusHost, node, callbacks);
                            status.TryAdd(node, view.Status);
                            return view;
                        }
                        var paint = node is UiKeyBindingField keyBinding ? RenderInputBinding(keyBinding, leafHost, ancestorDisabled, backdrop) :
                            RenderNode(node, leafHost, callbacks, graphs, ancestorDisabled, backdrop);
                        if (node is UiGraphCanvas graph)
                        {
                            RegisterGraphHost(graph, leafHost);
                            return view;
                        }
                        var leaf = new NativeLeaf(leafHost, node, backdrop, paint);
                        view.Leaf = leaf;
                        // An id-less node may occur twice. Its font, content, and sizing inputs are the same per surface.
                        leaves.TryAdd(node, leaf);
                        return view;
                }

                var children = UiNodeChildren.Of(node);
                if (children.Count == 0) return view;
                view.Children = new NativeNode[children.Count];
                for (var index = 0; index < children.Count; index++)
                {
                    view.Children[index] = Create(children[index], childRoot, declared, backdrop, ancestorDisabled, callbacks, graphs,
                        previous, pageChanged);
                }
                view.Motion?.Prepare();
                if (node is UiTooltip tooltip)
                    TopiaForgeScopedTooltip.Install(view.Container, tooltip.Message, !ancestorDisabled, backdrop);
                return view;
            }

            private Action<UiPaintRole> RenderInputBinding(UiKeyBindingField field, TopiaForgeContainer host,
                bool disabled, UiPaintRole backdrop)
            {
                var scope = input ?? new UiSurfaceInputContext(null, string.Empty);
                var widget = new TopiaForgeInputBindingField(host, field, scope.OwnerPackageId, scope.Resolve(field.ActionName),
                    scope.Conflict, !disabled, backdrop);
                return widget.SetBackdrop;
            }

            private NativePlacement[] PreparePositions(UiLayoutResult result, UiThemeDescriptor effective, UiThemeDescriptor? declared,
                bool highContrast, UnityUiLayoutRenderer? previous)
            {
                var positions = new NativePlacement[result.Placements.Count];
                var indices = new Dictionary<UiLayoutPlacement, int>(positions.Length);
                for (var index = 0; index < positions.Length; index++)
                {
                    var placement = result.Placements[index];
                    var hasParent = placement.Parent != null;
                    var parent = hasParent ? positions[indices[placement.Parent!]] : default;
                    var node = hasParent ? parent.View.Children[placement.ChildIndex] : root;
                    var backdrop = hasParent ? parent.ChildBackdrop : UiPaintRole.Surface;
                    var bounds = placement.Bounds;
                    if (hasParent) bounds = bounds.Translate(-parent.Placement.Bounds.X, -parent.Placement.Bounds.Y);
                    var decoration = placement.Node is UiCard or UiBox
                        ? UiLayoutDecoration.Resolve(placement.Node, effective, declared, new UiLayoutExtent(bounds.Width, bounds.Height), highContrast)
                        : default;
                    positions[index] = new NativePlacement(node, placement, bounds, backdrop, decoration, node.Leaf?.Prepare(placement));
                    if (node.Log is { } log)
                    {
                        var key = UiLogScroll.ViewportKey(log.Content, placement.Path);
                        (retainedLogs ??= new Dictionary<string, TopiaForgeLogView>(StringComparer.Ordinal))[key] = log;
                        if (previous?.retainedLogs?.TryGetValue(key, out var retained) == true)
                            positions[index].PreviousLog = retained;
                    }
                    indices.Add(placement, index);
                    if (hasParent && placement.Parent!.Node is UiScroll) positions[indices[placement.Parent]].ScrollHeight = bounds.Height;
                }
                return positions;
            }

            private void ApplyPosition(NativePlacement position, UiThemeScheme scheme, TopiaForgeResolvedTheme theme,
                UiThemeDescriptor effective, UiThemeDescriptor? declared)
            {
                var view = position.View;
                var bounds = position.Bounds;
                if (view.MotionPaint != null) view.MotionPaint.Place(bounds);
                else Place(view.Container.Rect, bounds);
                view.Motion?.FitExit();
                PlaceTilt(view, position);
                switch (position.Placement.Node)
                {
                    case UiCard or UiBox:
                        PaintDecoration(position, scheme, theme, declared);
                        break;
                    case UiDivider divider:
                        var line = view.Divider!;
                        var thickness = Math.Max(0, Math.Min(theme.HighContrast ? 3 : 2, bounds.Height - (int)divider.Before));
                        Place(line.rectTransform, new UiLayoutRect(0, (int)divider.Before, bounds.Width, thickness));
                        line.SetDashed(divider.LineStyle == UiLineStyle.Dashed);
                        line.color = ColorOf(scheme.ResolveBoundary(position.Backdrop));
                        break;
                    case UiScroll:
                        var contentRect = view.Scroll!.content;
                        var canvasHeight = Math.Max(bounds.Height, position.ScrollHeight);
                        var offset = Math.Clamp(contentRect.anchoredPosition.y, 0, canvasHeight - bounds.Height);
                        Place(contentRect, new UiLayoutRect(0, -offset, bounds.Width, canvasHeight));
                        break;
                    case UiIdentitySwatch:
                        const float size = UiIdentityPresentation.StandaloneSwatchSize;
                        Place(view.Container.Rect, new UiLayoutRect(bounds.X, bounds.Y, size, size));
                        PaintLeafBacking(view, position, scheme);
                        view.IdentitySwatch!.ApplyBackdrop(position.Backdrop);
                        break;
                    case UiIcon or UiBadge or UiPips or UiImage:
                        PaintLeafBacking(view, position, scheme);
                        view.Art!.Apply(bounds, position.Backdrop, scheme, theme, effective, declared, position.Placement.Artwork);
                        break;
                    case UiLog:
                        view.Log!.SetBackdrop(position.Backdrop);
                        if (!view.Log.Apply((float)bounds.Width, (float)bounds.Height, position.PreviousLog))
                            throw new UiLayoutException(UiLayoutFailure.ClippedContent, position.Placement.Path, "The log cannot fit its allocation.");
                        break;
                    case UiSteps:
                        view.Steps!.Apply(bounds, position.Backdrop, scheme, theme, effective);
                        break;
                    case UiParticipant:
                        view.Participant!.SetBackdrop(position.Backdrop);
                        if (!view.Participant.Arrange((float)bounds.Width, (float)bounds.Height))
                            throw new UiLayoutException(UiLayoutFailure.ClippedContent, position.Placement.Path,
                                "The participant readout cannot fit its allocation.");
                        break;
                    case UiKeyGlyph:
                        view.KeyGlyph!.Apply(bounds, position.Backdrop, position.Placement.Disabled);
                        break;
                    case UiActionSlot:
                        view.ActionSlot!.Apply(position.Backdrop, scheme, theme, effective, declared);
                        break;
                    default:
                        if (view.Status is { } statusLeaf)
                        {
                            PaintLeafBacking(view, position, scheme);
                            statusLeaf.Apply(bounds, position.Backdrop, scheme, theme, effective, declared);
                            break;
                        }
                        if (view.Backplate != null)
                        {
                            position.Leaf?.Apply();
                            PaintLeafBacking(view, position, scheme);
                            view.Leaf?.ApplyBackdrop(position.Backdrop, theme);
                            view.TabButton?.Paint(position.Backdrop);
                        }
                        break;
                }
            }

            private static void PlaceTilt(NativeNode view, NativePlacement position)
            {
                var degrees = position.Placement.TiltDegrees;
                if (degrees == 0f && view.TiltDegrees == 0f) return;
                var rect = view.Container.Rect;
                if (degrees != 0f)
                {
                    var centre = rect.anchoredPosition + new Vector2((float)position.Bounds.Width / 2f,
                        -(float)position.Bounds.Height / 2f);
                    rect.pivot = new Vector2(.5f, .5f);
                    rect.anchoredPosition = centre;
                }
                if (degrees != view.TiltDegrees)
                    rect.localRotation = degrees == 0f ? Quaternion.identity : Quaternion.Euler(0f, 0f, -degrees);
                view.TiltDegrees = degrees;
            }

            private static void PaintLeafBacking(NativeNode view, NativePlacement position, UiThemeScheme scheme)
            {
                var backing = view.Backplate!;
                backing.enabled = position.Placement.RequiresBackplate;
                if (!backing.enabled) return;
                TopiaForgeAnchors.Stretch(backing.rectTransform);
                backing.color = ColorOf(scheme.GetPair(position.Backdrop).Fill);
            }

            private void PaintDecoration(NativePlacement position, UiThemeScheme scheme, TopiaForgeResolvedTheme theme,
                UiThemeDescriptor? declared)
            {
                var view = position.View;
                var decoration = position.Decoration;
                var radius = (float)decoration.CornerRadius;
                var border = (float)decoration.BorderWidth;
                var bounds = position.Bounds;
                var pair = scheme.GetPair(decoration.Fill);
                var selected = position.Placement.Node is UiCard { Selected: true };
                var ringInk = selected ? scheme.ResolveFocus(position.Backdrop) : scheme.ResolveBoundary(position.Backdrop);
                var shadow = view.Shadow!;
                shadow.enabled = decoration.ShadowX != 0 || decoration.ShadowY != 0;
                if (shadow.enabled)
                {
                    Place(shadow.rectTransform, new UiLayoutRect(decoration.ShadowX, decoration.ShadowY, bounds.Width, bounds.Height));
                    var ink = ColorOf(scheme.GetPair(position.Backdrop).On);
                    ink.a = theme.Shadow.a;
                    shadow.color = ink;
                    shadow.SetShape(radius);
                }
                TopiaForgeAnchors.Stretch(view.Fill!.rectTransform);
                view.Fill.color = ColorOf(pair.Fill);
                view.Fill.SetShape(radius);
                var appliedArtwork = position.Placement.Artwork;
                var paint = NativeDecorationPaint.Apply(ref view.DecorationPaint, view.Container, view.Fill, view.Border!, artwork,
                    declared, appliedArtwork, scheme, decoration.Fill);
                if (paint == null && appliedArtwork is { Mode: UiThemeDecorationMode.Frame }) border = Math.Max(2f, border);
                view.Border!.enabled = border > 0;
                if (view.Border.enabled)
                {
                    TopiaForgeAnchors.Stretch(view.Border.rectTransform);
                    view.Border.color = ColorOf(ringInk);
                    view.Border.SetShape(radius, border);
                }
                if (view.Mark is { } mark && position.Placement.Node is UiCard card)
                {
                    var padding = UiDecorationGeometry.CardPadding(card, paint);
                    var frame = paint?.Mode == UiThemeDecorationMode.Frame ? paint.Image.Slice : null;
                    var top = frame?.Top ?? border;
                    var right = frame?.Right ?? border;
                    if (paint is { Mode: UiThemeDecorationMode.Band, Edge: UiThemeDecorationEdge.Top }) top += paint.Thickness;
                    if (paint is { Mode: UiThemeDecorationMode.Band, Edge: UiThemeDecorationEdge.Right }) right += paint.Thickness;
                    var room = Math.Min(padding.Top - top - border, padding.Right - right - border);
                    var size = Math.Min(12, room);
                    mark.enabled = bounds.Width >= 12 && bounds.Height >= 2 * top;
                    if (!mark.enabled) return;
                    if (size >= 8)
                    {
                        mark.sprite = TopiaForgeSprites.Icon(TopiaForgeIcon.Check);
                        mark.color = ColorOf(pair.On);
                        Place(mark.rectTransform, new UiLayoutRect(bounds.Width - padding.Right + right, top, size, size));
                    }
                    else
                    {
                        // Leave a notch in the selected outline when the caller leaves no room for a check mark.
                        mark.sprite = null;
                        mark.color = ColorOf(pair.Fill);
                        Place(mark.rectTransform, new UiLayoutRect((bounds.Width - 8) / 2, 0, 8, frame?.Top ?? border));
                    }
                }
            }

            private static TopiaForgeContainer CreateScroll(NativeNode view)
            {
                var viewport = view.Container.CreateChild("Viewport");
                TopiaForgeAnchors.Stretch(viewport.Rect);
                viewport.Go.AddComponent<RectMask2D>();
                var hitArea = viewport.Go.AddComponent<Image>();
                hitArea.color = Color.clear;
                hitArea.raycastTarget = true;
                var content = viewport.CreateChild("Scroll content");
                Place(content.Rect, default);
                var scroll = view.Container.Go.AddComponent<ScrollRect>();
                scroll.viewport = viewport.Rect;
                scroll.content = content.Rect;
                scroll.horizontal = false;
                scroll.vertical = true;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 28f;
                view.Scroll = scroll;
                return content;
            }

            private static T AddGraphic<T>(TopiaForgeContainer parent, string name) where T : Graphic
            {
                var graphic = parent.CreateChildGameObject(name).AddComponent<T>();
                graphic.raycastTarget = false;
                return graphic;
            }

            private static void Place(RectTransform rect, UiLayoutRect bounds) =>
                TopiaForgeAnchors.Place(rect, (float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height);

            private static Color ColorOf(UiThemeColor color) => new Color32(color.R, color.G, color.B, byte.MaxValue);

            private sealed class NodeIdentity : IEqualityComparer<UiNode>
            {
                internal static readonly NodeIdentity Instance = new NodeIdentity();

                public bool Equals(UiNode? first, UiNode? second) => ReferenceEquals(first, second);
                public int GetHashCode(UiNode node) => RuntimeHelpers.GetHashCode(node);
            }

            private sealed class NativeNode
            {
                internal NativeNode(TopiaForgeContainer container) => Container = container;

                internal TopiaForgeContainer Container { get; }
                internal NativeNode[] Children { get; set; } = Array.Empty<NativeNode>();
                internal NativeMotionBinding? Motion { get; set; }
                internal TopiaForgeTransitionPaint? MotionPaint { get; set; }
                internal TopiaForgeRoundedImage? Shadow { get; set; }
                internal TopiaForgeRoundedImage? Fill { get; set; }
                internal TopiaForgeRoundedImage? Border { get; set; }
                internal NativeDecorationPaint? DecorationPaint;
                internal float TiltDegrees { get; set; }
                internal Image? Mark { get; set; }
                internal Image? Backplate { get; set; }
                internal ScrollRect? Scroll { get; set; }
                internal UnityUiLayoutDivider? Divider { get; set; }
                internal NativeLeaf? Leaf { get; set; }
                internal NativeArtLeaf? Art { get; set; }
                internal NativeTabButton? TabButton { get; set; }
                internal NativeStatusLeaf? Status { get; set; }
                internal NativeKeyGlyph? KeyGlyph { get; set; }
                internal NativeActionSlot? ActionSlot { get; set; }
                internal TopiaForgeIdentitySwatchView? IdentitySwatch { get; set; }
                internal TopiaForgeParticipantView? Participant { get; set; }
                internal TopiaForgeSteps? Steps { get; set; }
                internal TopiaForgeLogView? Log { get; set; }
            }

            private struct NativePlacement
            {
                internal NativePlacement(NativeNode view, UiLayoutPlacement placement, UiLayoutRect bounds,
                    UiPaintRole backdrop, UiLayoutDecoration decoration, LeafArrangement? leaf)
                {
                    View = view;
                    Placement = placement;
                    Bounds = bounds;
                    Backdrop = backdrop;
                    Decoration = decoration;
                    Leaf = leaf;
                    ScrollHeight = 0;
                    PreviousLog = null;
                }

                internal NativeNode View { get; }
                internal UiLayoutPlacement Placement { get; }
                internal UiLayoutRect Bounds { get; }
                internal UiPaintRole Backdrop { get; }
                internal UiPaintRole ChildBackdrop => Placement.Node is UiCard ? Decoration.Fill : Backdrop;
                internal UiLayoutDecoration Decoration { get; }
                internal LeafArrangement? Leaf { get; }
                internal double ScrollHeight { get; set; }
                internal TopiaForgeLogView? PreviousLog { get; set; }
            }
        }
    }
}
