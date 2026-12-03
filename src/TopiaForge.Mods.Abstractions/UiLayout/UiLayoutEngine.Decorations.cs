using System;

namespace TopiaForge.Mods
{
    /// <summary>The selected art and the authored admission rules for a surface layout.</summary>
    internal readonly struct UiDecorationLayoutContext
    {
        internal UiDecorationLayoutContext(UiThemeDescriptor effective, UiThemeDescriptor? declared, bool hud)
        {
            Effective = effective;
            Declared = declared;
            Hud = hud;
        }

        internal UiThemeDescriptor Effective { get; }
        internal UiThemeDescriptor? Declared { get; }
        internal bool Hud { get; }
    }

    /// <summary>The known fill and maximum mask coverage beneath text in a decorated card.</summary>
    internal readonly struct UiDecoratedBackground
    {
        private readonly UiThemeDecoration background;

        internal UiDecoratedBackground(UiThemeDecoration background, UiThemeScheme scheme, UiPaintRole fill)
        {
            this.background = background;
            Scheme = scheme;
            Fill = fill;
        }

        internal UiThemeScheme Scheme { get; }
        internal UiPaintRole Fill { get; }
        internal bool Reads(UiThemeColor ink) => UiDecorationContrast.Readable(background, Scheme, Fill, ink);
        internal bool Reads(UiTone tone) => Reads(Scheme.ResolveForeground(tone, Fill));
    }

    internal sealed partial class UiLayoutEngine
    {
        private void PrepareDecoration(Slot slot)
        {
            if (decorations is not { } context) return;
            var reference = slot.Node switch
            {
                UiCard card => card.Style,
                UiBox box => box.Style,
                UiBadge badge => badge.Style,
                UiPips pips => pips.Style,
                UiActionSlot action => action.Style,
                _ => null,
            };
            var placement = slot.Placement;
            if (slot.Node is UiCard) placement.DecoratedBackground = null;
            if (reference != null && context.Declared is { } declared)
            {
                UiLayoutDecoration resolved;
                try
                {
                    resolved = UiLayoutDecoration.Resolve(slot.Node, context.Effective, declared, default, highContrast);
                }
                catch (ArgumentException error)
                {
                    throw LayoutError(slot, error.Message);
                }
                placement.Artwork = resolved.Artwork;
                placement.TiltDegrees = resolved.TiltDegrees;
                var authored = declared.Styles[reference.Id];
                placement.UnderAuthoredTilt |= authored.TiltDegrees != 0f;
                ValidateFrame(slot, authored.Decoration);
                if (slot.Node is UiCard && authored.Decoration is { Mode: UiThemeDecorationMode.Background } background)
                    placement.DecoratedBackground = new UiDecoratedBackground(background,
                        declared.SelectScheme(context.Hud, highContrast: false), authored.Fill ?? UiPaintRole.Surface);
            }
            if (placement.UnderAuthoredTilt && (UiLayoutTree.IsInteractive(slot.Node) || slot.Node is UiScroll ||
                !context.Hud && slot.Node is UiLog log && log.Entries.Count > log.VisibleRows))
                throw new UiLayoutException(UiLayoutFailure.TiltedControl, placement.Path,
                    "A tilted node and its subtree must be presentation-only.");
        }

        private static void ValidateFrame(Slot slot, UiThemeDecoration? artwork)
        {
            if (artwork is not { Mode: UiThemeDecorationMode.Frame } frame) return;
            UiLayoutOutsets padding;
            if (slot.Node is UiCard card) padding = UiDecorationGeometry.CardPadding(card, null);
            else if (slot.Node is UiBadge)
            {
                const double inset = UiDecorationGeometry.BadgeInset;
                padding = new UiLayoutOutsets(inset, inset, inset, inset);
            }
            else return;

            if (!UiDecorationGeometry.FrameFits(frame.Image.Slice!.Value, padding))
                throw LayoutError(slot, "The frame's four borders must fit inside the node's padding.");
        }

        private void ValidateBoxDecorationBounds()
        {
            if (decorations?.Declared is not { } declared) return;
            foreach (var placement in placements)
            {
                if (placement.Node is not UiBox { Style: { } style } || declared.Styles[style.Id].Decoration is not { } art)
                    continue;
                var width = placement.Bounds.Width;
                var height = placement.Bounds.Height;
                if (art.Mode == UiThemeDecorationMode.Frame)
                {
                    var slice = art.Image.Slice!.Value;
                    const double strong = UiDecorationGeometry.StrongFrameStroke;
                    if (width <= Math.Max(slice.Left + slice.Right, 2d * strong) ||
                        height <= Math.Max(slice.Top + slice.Bottom, 2d * strong))
                    {
                        throw new UiLayoutException(UiLayoutFailure.InvalidLayout, placement.Path,
                            "The Box frame and its high-contrast border must leave a positive interior on both axes.");
                    }
                }
                else if (art.Mode == UiThemeDecorationMode.Band &&
                    art.Thickness > (art.Edge is UiThemeDecorationEdge.Left or UiThemeDecorationEdge.Right ? width : height))
                {
                    throw new UiLayoutException(UiLayoutFailure.InvalidLayout, placement.Path,
                        "The Box band must fit its measured axis.");
                }
            }
        }

        private void ValidateDecorationText()
        {
            if (!decorations.HasValue) return;
            foreach (var placement in placements)
            {
                if (placement.DecoratedBackground is not { } backdrop ||
                    placement.RequiresBackplate && !IsTabHeader(placement)) continue;
                if (!TextReads(placement, backdrop))
                    throw new UiLayoutException(UiLayoutFailure.DecorationContrast, placement.Path,
                        "Text must read against both its plain and decorated fill.");
            }
        }

        // An unselected tab uses ghost paint and has no opaque plate.
        private static bool IsTabHeader(UiLayoutPlacement placement) =>
            placement.Parent?.Node is UiTabs tabs && placement.ChildIndex >= tabs.Tabs.Count;

        private static bool TextReads(UiLayoutPlacement placement, UiDecoratedBackground backdrop) => placement.Node switch
        {
            UiText text when !string.IsNullOrWhiteSpace(text.Text) => backdrop.Reads(text.Tone),
            UiCountdown countdown => CountdownReads(countdown, backdrop),
            UiProgress progress when progress.DisplayLabel.Length != 0 => backdrop.Reads(UiStatusPresentation.For(progress).Tone),
            UiBadge badge when badge.Presentation != UiBadgeStyle.Filled =>
                backdrop.Reads(UiStatusColors.Badge(backdrop.Scheme, badge, backdrop.Fill).On),
            UiPips pips when pips.Label.Length != 0 => backdrop.Reads(UiTone.Neutral),
            UiButton { Style: UiButtonStyle.Ghost } when !placement.Disabled => backdrop.Reads(UiTone.Primary),
            UiToggle or UiCheckbox => backdrop.Reads(placement.Disabled ? UiTone.Muted : UiTone.Neutral),
            UiSlider => backdrop.Reads(UiTone.Muted) && (placement.Disabled || backdrop.Reads(UiTone.Neutral)),
            UiTextInput input => backdrop.Reads(UiTone.Muted) && (input.Error == null || backdrop.Reads(UiTone.Danger)),
            UiDropdown => backdrop.Reads(UiTone.Muted),
            UiKeyBindingField => backdrop.Reads(UiTone.Muted) && backdrop.Reads(UiTone.Warning),
            _ => true,
        };

        private static bool CountdownReads(UiCountdown countdown, UiDecoratedBackground backdrop)
        {
            // The renderer can see any remaining time from the authored deadline down to zero.
            if (!backdrop.Reads(UiStatusPresentation.For(countdown, countdown.EndsAt).Tone)) return false;
            if (countdown.Thresholds is not { } thresholds) return true;
            return backdrop.Reads(UiStatusPresentation.For(countdown, 0d).Tone) &&
                (thresholds.Warning <= 0d || thresholds.Warning >= countdown.EndsAt ||
                 backdrop.Reads(UiStatusPresentation.For(countdown, thresholds.Warning).Tone));
        }
    }
}
