namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        private const string StandaloneSwatchScenarios = """
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using UnityEngine;

            namespace TopiaForge.ModManager
            {
                internal static partial class ParticipantNativeProbe
                {
                    private static void StandaloneSwatchPaint()
                    {
                        var descriptor = Parse(CustomPalette);
                        foreach (var scheme in new[] { TopiaForgeScheme.Paper, TopiaForgeScheme.Hud })
                        {
                            var theme = new TopiaForgeResolvedTheme(descriptor, scheme, false);
                            var host = new UiHost(theme, 1f);
                            var parent = new TopiaForgeContainer(host, scheme, new GameObject("Composition"));
                            TopiaForgeAnchors.Place(parent.Rect, 0, 0, 36, 36);
                            var view = new TopiaForgeIdentitySwatchView(parent, new UiIdentityRef("harbor"), UiPaintRole.Raised);
                            var swatch = view.Go.Find("Identity swatch");
                            var fill = swatch.Find("Identity fill").GetComponent<TopiaForgeRoundedImage>();
                            var edge = swatch.Find("Identity edge").GetComponent<TopiaForgeRoundedImage>();
                            var pattern = swatch.Find("Identity pattern").GetComponent<TopiaForgeIdentityPatternGraphic>();
                            var badge = view.Go.Find("Identity number badge").GetComponent<TopiaForgeRoundedImage>();
                            var number = badge.gameObject.Find("Identity number").GetComponent<TMP_Text>();
                            var paper = descriptor.SelectScheme(scheme == TopiaForgeScheme.Hud, false);
                            var pair = paper.GetPair(UiPaintRole.Surface);
                            Check(ViewColor(fill).Equals(new UiThemeColor(0x11, 0x44, 0x66)) &&
                                pattern.Pattern == UiIdentityPattern.Diamonds && edge.ResolvedBorderWidth == 2f &&
                                edge.color == ColorOf(paper.ResolveBoundary(UiPaintRole.Raised)) &&
                                number.text == "92" && number.fontSize == 18f && number.font != null &&
                                number.color == ColorOf(pair.On) && badge.color == ColorOf(pair.Fill) &&
                                !number.raycastTarget && !edge.raycastTarget && !badge.raycastTarget,
                                "The authored standalone swatch uses the shipped K3 edge, color and pattern, with an inert readable number badge.");
                            Check(pattern.color == ColorOf(UiThemeColors.MoreReadableExtreme(ViewColor(fill))),
                                "The actual pattern ink contrasts with the palette color.");
                            var first = view.Go;
                            var fallback = new TopiaForgeResolvedTheme(UiThemePackParser.Default, scheme, true);
                            ((ITopiaForgeThemeAware)view).ApplyTheme(fallback);
                            Check(object.ReferenceEquals(first, view.Go) && number.text == "?" &&
                                pattern.Pattern == UiIdentityPattern.Solid && edge.ResolvedBorderWidth == 3 &&
                                ViewColor(fill).Equals(UiIdentityPresentation.UnknownColor) &&
                                parent.Rect.sizeDelta == new Vector2(36f, 36f),
                                "A high-contrast theme change repaints the existing fixed box with the neutral swatch and question mark.");
                            Check(AllocationProbe.Measure("settled native identity swatch",
                                () => ((ITopiaForgeThemeAware)view).ApplyTheme(fallback), 10_000, warmups: 10) == 0,
                                "Settled identity repaint callbacks allocate no bytes.");
                            host.EffectiveUiScale = .75f;
                            ((ITopiaForgeThemeAware)view).ApplyTheme(fallback);
                            Check(number.fontSize == 24f && badge.rectTransform.sizeDelta.x == 29f &&
                                badge.rectTransform.sizeDelta.y == 22f,
                                "Minimum UI scale preserves readable digits and the fixed badge stays inside the box.");
                        }
                        System.Console.WriteLine("Native standalone identity paints both schemes, a contrast-safe edge and retained neutral; settled repaint 0 B/10,000.");
                    }
                }
            }
            """;
    }
}
