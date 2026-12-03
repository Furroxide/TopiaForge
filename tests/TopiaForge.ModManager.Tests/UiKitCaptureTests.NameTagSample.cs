using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        internal static void InstallNameTagSampleBackdrop(FakeUiService ui, string definition)
        {
            GalleryDecorationAssets.Install(ui);
            Check(ui.AddThemeFixture(definition).Succeeded, "Declare the actual Gallery Survival theme.");
            PreloadNameTagSampleBackdrop(ui);
        }

        internal static void PreloadNameTagSampleBackdrop(FakeUiService ui)
        {
            var readiness = ui.Themes.PreloadAsync(FoundationPages.SurvivalTheme);
            ui.CompletePendingThemeRegistrations();
            Check(readiness.GetAwaiter().GetResult().Succeeded, "The Survival preview must paint its exact admitted palette.");
        }
    }
}
