using System;
using System.Globalization;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    internal enum MotionLayout { Row, Column, Wrap, Grid }

    internal static class MotionGalleryPages
    {
        internal const string SwitcherSurface = "gallery-motion-switcher";
        internal const string StaggerSurface = "gallery-motion-stagger";
        internal const string HudSurface = "gallery-motion-hud";
        internal const string HudText = "Relay ready.";
        internal const string HudTextId = "motion-hud-text";
        internal const string SwitcherId = "motion-switcher";
        internal const string StaggerId = "motion-stagger";
        internal const string TextId = "motion-copy";
        internal const string PresetField = "motion-preset";
        internal const string LayoutField = "motion-layout";
        internal const string ChangeKey = "motion-change-key";
        internal const string KeepKey = "motion-keep-key";
        internal const string ToggleChild = "motion-toggle-child";
        internal const string Replay = "motion-replay";
        internal const string ShortCopy = "Relay online";
        internal const string LongCopy = "The relay is online. Bring the spare batteries back through the lower gate and leave the radio on.";

        private static readonly UiChoice[] Presets =
        {
            new UiChoice(nameof(UiTransition.None), "None"),
            new UiChoice(nameof(UiTransition.Fade), "Fade"),
            new UiChoice(nameof(UiTransition.FadeScale), "Fade and scale"),
            new UiChoice(nameof(UiTransition.SlideUp), "Slide up"),
            new UiChoice(nameof(UiTransition.SlideDown), "Slide down"),
            new UiChoice(nameof(UiTransition.SlideLeft), "Slide left"),
            new UiChoice(nameof(UiTransition.SlideRight), "Slide right"),
            new UiChoice(nameof(UiTransition.Pop), "Pop"),
            new UiChoice(nameof(UiTransition.Typewriter), "Typewriter"),
        };
        private static readonly UiChoice[] Layouts =
        {
            new UiChoice(nameof(MotionLayout.Row), "Row"),
            new UiChoice(nameof(MotionLayout.Column), "Column"),
            new UiChoice(nameof(MotionLayout.Wrap), "Wrap"),
            new UiChoice(nameof(MotionLayout.Grid), "Grid"),
        };
        private static readonly string[] Items = { "Relay", "Lamps", "Gates", "Radio" };

        internal static UiAnimatedSwitcher Switcher(UiTransition preset, int revision, bool alternate, bool present) =>
            new UiAnimatedSwitcher(SwitcherId, present ? new UiText(alternate ? LongCopy : ShortCopy,
                UiTextStyle.Body, id: TextId) : null, revision.ToString(CultureInfo.InvariantCulture), preset);

        internal static UiNode SwitcherContent(UiTransition preset, int revision, bool alternate, bool present,
            Action<string> select, Action changeKey, Action keepKey, Action toggleChild) => new UiColumn(
                new UiDropdown(PresetField, "Preset", Presets, preset.ToString(), select),
                new UiRow(new UiButton(ChangeKey, "Change key", changeKey),
                    new UiButton(KeepKey, "Keep key", keepKey, UiButtonStyle.Secondary),
                    new UiButton(ToggleChild, present ? "Hide sample" : "Show sample", toggleChild, UiButtonStyle.Secondary)),
                Switcher(preset, revision, alternate, present));

        internal static UiStaggered Stagger(MotionLayout layout, int revision)
        {
            var tiles = new UiNode[Items.Length];
            for (var index = 0; index < Items.Length; index++)
            {
                var id = StaggerItemId(index);
                tiles[index] = new UiSizedBox(new UiText(Items[index], UiTextStyle.Label, id: id), width: 120f);
            }
            var group = layout switch
            {
                MotionLayout.Row => (UiLayoutNode)new UiRow(tiles),
                MotionLayout.Column => new UiColumn(tiles),
                MotionLayout.Wrap => new UiWrap(tiles),
                MotionLayout.Grid => new UiGrid(tiles, 120f, maximumColumns: 2),
                _ => throw new ArgumentOutOfRangeException(nameof(layout)),
            };
            return new UiStaggered(StaggerId, group, revision.ToString(CultureInfo.InvariantCulture),
                UiTransition.FadeScale, intervalMs: 100);
        }

        internal static string StaggerItemId(int index) => "motion-item-" + index.ToString(CultureInfo.InvariantCulture);

        internal static UiNode StaggerContent(MotionLayout layout, int revision, Action<string> select, Action replay)
        {
            var width = layout == MotionLayout.Row ? 560f : 320f;
            return new UiColumn(new UiDropdown(LayoutField, "Layout", Layouts, layout.ToString(), select),
                new UiButton(Replay, "Replay stagger", replay), new UiSizedBox(Stagger(layout, revision), width: width));
        }

        internal static UiSurfaceRequest HudTransitions(UiThemeRef? theme) =>
            new UiSurfaceRequest(HudSurface, "HUD transition", "", UiSurfaceKind.Hud, 340f, 136f,
                new UiText(HudText, id: HudTextId))
                .WithHudAnchor(UiHudAnchor.TopRight)
                .WithHudVisibility(UiHudVisibility.Always)
                .WithTheme(theme)
                .WithTransition(UiTransition.SlideUp, UiTransition.Fade);
    }
}
