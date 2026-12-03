using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryWindow
    {
        private void BuildStates(TopiaForgeContainer page)
        {
            page.Button("Decorations", () => ShowSafePreview(
                DecorationGalleryPages.CreateWindow(PreviewTheme ?? DecorationGalleryPages.Stock, TryDecoratedContrast)));
            StatesPage.Build(page);
        }

        private void TryDecoratedContrast()
        {
            var result = previewUi.CreateSurface(DecorationGalleryPages.LowContrastHud());
            if (result.TryGetValue(out var appeared)) appeared.Dispose();
            else if (result.ErrorCode == ModErrorCode.InvalidArgument &&
                result.ErrorMessage.Contains("plain and decorated fill", System.StringComparison.Ordinal))
            {
                ReportInteraction("The HUD style was rejected because its text cannot be read over the decorated fill.");
                return;
            }

            ReportInteraction("The HUD contrast test failed to resolve its expected rejection.");
        }
    }
}
