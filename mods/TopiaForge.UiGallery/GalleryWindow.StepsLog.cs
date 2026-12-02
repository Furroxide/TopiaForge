using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryWindow
    {
        private void BuildLists(TopiaForgeContainer page, UiSurfaceKind kind)
        {
            var demos = page.Row(TopiaForgeGap.Sm);
            demos.Button("Steps", () => ShowSteps(kind, UiAxis.Horizontal), TopiaForgeButtonStyle.Outline);
            demos.Button("Vertical steps", () => ShowSteps(kind, UiAxis.Vertical), TopiaForgeButtonStyle.Outline);
            demos.Button("Oldest-first log", () => ShowLog(kind, newestFirst: false), TopiaForgeButtonStyle.Outline);
            demos.Button("Newest-first log", () => ShowLog(kind, newestFirst: true), TopiaForgeButtonStyle.Outline);
            ListsPage.Build(page);
        }

        private void ShowSteps(UiSurfaceKind kind, UiAxis direction) =>
            ShowSafePreview(StepsLogGalleryPages.Steps(kind, direction, previewUi.ClockTime, IsSurvivalPreview));

        private void ShowLog(UiSurfaceKind kind, bool newestFirst)
        {
            if (disposed || preview != null) return;
            var log = new GalleryLogPreview(kind, newestFirst, IsSurvivalPreview, logger);
            ShowSafePreview(log.Request());
            if (preview is { } opened) log.Attach(opened);
        }
    }
}
