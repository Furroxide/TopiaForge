namespace TopiaForge.Mods
{
    internal static class UiDecorationContrast
    {
        private static readonly UiThemeColor White = new UiThemeColor(255, 255, 255);

        internal static UiThemeColor Tint(UiThemeDecoration decoration, UiThemeScheme scheme, UiPaintRole role) =>
            decoration.Tone is UiTone tone ? scheme.ResolveForeground(tone, role) : White;

        internal static bool Readable(UiThemeDecoration background, UiThemeScheme scheme, UiPaintRole role, UiThemeColor ink)
        {
            var fill = scheme.GetPair(role).Fill;
            return UiThemeColors.Contrast(ink, fill) >= 4.5d &&
                UiThemeColors.ContrastOnBlend(ink, fill, Tint(background, scheme, role), background.Opacity) >= 4.5d;
        }
    }
}
