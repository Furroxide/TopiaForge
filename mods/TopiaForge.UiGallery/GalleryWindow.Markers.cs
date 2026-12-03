using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryWindow
    {
        private GalleryWorldMarkers? worldMarkers;

        private void BuildHud(TopiaForgeContainer page)
        {
            var markers = page.Row(TopiaForgeGap.Sm);
            markers.Button("Marker survey", () => ShowWorldMarkers(WorldMarkerGalleryPage.Survey));
            markers.Button("Edge arrows", () => ShowWorldMarkers(WorldMarkerGalleryPage.Directions));
            markers.Button("Wall occlusion", () => ShowWorldMarkers(WorldMarkerGalleryPage.Walls));
            markers.Button("Marker identity", () => ShowWorldMarkers(WorldMarkerGalleryPage.Palette));
            HudPage.Build(page);
        }

        private void ShowWorldMarkers(WorldMarkerGalleryPage page)
        {
            if (disposed || worldMarkers != null || preview != null || presentation != null || identityFallback != null) return;
            worldMarkers = GalleryWorldMarkers.Open(context, page, IsSurvivalPreview, PreviewPreferences(ui.AccessibilityProfile));
            if (worldMarkers == null) return;
            CloseIdentityReport();
            active.Close();
        }

        private void CloseWorldMarkers()
        {
            worldMarkers?.Dispose();
            worldMarkers = null;
        }
    }
}
