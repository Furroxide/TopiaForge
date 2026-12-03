using System;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    internal static class DecorationGalleryPages
    {
        internal const string SurfaceId = "gallery-decorations";
        internal static readonly UiThemeRef Stock = new UiThemeRef("decoration-preview");
        private static readonly UiStyleRef Band = new UiStyleRef("card.band");
        private static readonly UiStyleRef Frame = new UiStyleRef("card.framed");
        private static readonly UiStyleRef Dots = new UiStyleRef("card.dotted");

        internal static UiSurfaceRequest CreateWindow(UiThemeRef theme, Action reject) =>
            new UiSurfaceRequest(SurfaceId, "Decorations", string.Empty, width: 750f, height: 540f,
                content: new UiColumn(new UiNode[]
                {
                    new UiGrid(new UiNode[]
                    {
                        new UiCard(new UiText("The strip adds padding inside the edge."), new UiText("Band", UiTextStyle.Title),
                            Band, id: "decoration-card-band"),
                        new UiCard(new UiText("The opaque centre carries the text."), new UiText("Frame", UiTextStyle.Title),
                            Frame, id: "decoration-card-frame"),
                        new UiCard(new UiText("The mask repeats under this label."), new UiText("Background", UiTextStyle.Title),
                            Dots, id: "decoration-card-background"),
                        new UiColumn(
                            new UiText("Box decoration", UiTextStyle.Title),
                            new UiRow(
                                new UiBox(24f, 24f, style: new UiStyleRef("box.frame"), id: "decoration-box-frame"),
                                new UiBox(80f, 24f, style: new UiStyleRef("box.band"), id: "decoration-box-band"),
                                new UiBox(72f, 24f, style: new UiStyleRef("box.dotted"), id: "decoration-box-background"))),
                    }, minimumCellWidth: 270f, maximumColumns: 2, spacing: UiSpace.Md),
                    new UiWrap(new UiNode[]
                    {
                        new UiBadge("Framed badge", style: new UiStyleRef("badge.frame"), id: "decoration-badge-frame"),
                        new UiBadge("Tilted badge", style: new UiStyleRef("badge.tilted"), id: "decoration-badge-tilt"),
                    }, spacing: UiSpace.Lg, runSpacing: UiSpace.Md),
                    new UiButton("decoration-reject", "Try low contrast on HUD", reject),
                }, new UiFlexLayout(UiSpace.Lg)))
                .WithTheme(theme);

        internal static UiSurfaceRequest LowContrastHud() =>
            new UiSurfaceRequest("gallery-decoration-contrast", "Contrast preview", string.Empty, UiSurfaceKind.Hud, width: 350f, height: 120f,
                content: new UiCard(new UiText("Low signal", tone: UiTone.Danger, id: "weak-ink"),
                    style: Dots, id: "ink-card")).WithTheme(Stock);
    }
}
