using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests;

internal static partial class Program
{
    private static void BoxArtworkFitsMeasuredBounds()
    {
        var smallSlice = Artwork.Replace("id\":\"panel", "id\":\"tiny").Replace("assetName\":\"panel", "assetName\":\"panel-small").Replace(":4", ":1");
        const string frame = """
            {"id":"box-frame","target":"box","radius":"small","decoration":{"mode":"frame","image":"panel"}}
            """;
        const string tiny = """
            {"id":"box-small-frame","target":"box","radius":"small","decoration":{"mode":"frame","image":"tiny"}}
            """;
        const string band = """
            {"id":"box-band","target":"box","radius":"small","decoration":{"mode":"band","image":"band.diagonal","edge":"top","thickness":10.5}}
            """;
        var theme = Parse($$"""
            {"schema":1,"id":"box-decorations","images":[{{Artwork}},{{smallSlice}},{{Band}}],"styles":[{{frame}},{{tiny}},{{band}}]}
            """);
        var bounds = UiLayoutConstraints.Loose(240, 160);
        var box = new UiBox(24, 24, style: new UiStyleRef("box-frame"), id: "frame");
        var strip = new UiBox(26, 12, style: new UiStyleRef("box-band"), id: "band");
        var button = new UiButton("adjacent", "Continue", () => { });
        var layout = new UiRow(box, strip, button);
        var full = Arrange(layout, bounds, theme);
        var contrast = Arrange(layout, bounds, theme, highContrast: true);
        foreach (var node in new UiNode[] { box, strip, button })
        {
            var plain = full.Placements.Single(item => ReferenceEquals(item.Node, node));
            var strong = contrast.Placements.Single(item => ReferenceEquals(item.Node, node));
            Check(plain.Bounds.X == strong.Bounds.X && plain.Bounds.Y == strong.Bounds.Y &&
                plain.Bounds.Width == strong.Bounds.Width && plain.Bounds.Height == strong.Bounds.Height);
        }
        Check(full.Placements.Single(item => ReferenceEquals(item.Node, box)).Artwork?.Mode == UiThemeDecorationMode.Frame &&
            full.Placements.Single(item => ReferenceEquals(item.Node, strip)).Artwork?.Mode == UiThemeDecorationMode.Band);
        var size = new UiLayoutExtent(24, 24);
        var highFrame = UiLayoutDecoration.Resolve(box, theme, theme, size, highContrast: true);
        var highStrip = UiLayoutDecoration.Resolve(strip, theme, theme, size, highContrast: true);
        Check(highFrame.Artwork == null && highStrip.Artwork == null && highFrame.BorderWidth == 3 && highStrip.BorderWidth == 3);

        foreach (var high in new[] { false, true })
        {
            LayoutReject(() => Arrange(new UiBox(8, 24, style: new UiStyleRef("box-frame")), bounds, theme, high),
                UiLayoutFailure.InvalidLayout, "positive interior");
            LayoutReject(() => Arrange(new UiSizedBox(box, width: 8), bounds, theme, high),
                UiLayoutFailure.InvalidLayout, "positive interior");
            LayoutReject(() => Arrange(new UiBox(4, 24, style: new UiStyleRef("box-small-frame")), bounds, theme, high),
                UiLayoutFailure.InvalidLayout, "high-contrast border");
            LayoutReject(() => Arrange(new UiBox(26, 10, style: new UiStyleRef("box-band")), bounds, theme, high),
                UiLayoutFailure.InvalidLayout, "measured axis");
        }
    }
}
