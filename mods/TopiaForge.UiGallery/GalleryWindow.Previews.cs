using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryWindow
    {
        private void ShowPresentation(PresentationPage page)
        {
            if (disposed || HasPreview) return;
            var theme = IsSurvivalPreview && page == PresentationPage.Captions ? IdentityGalleryPages.SampleTheme : PreviewTheme;
            presentation = GalleryPresentation.Open(context, page, theme, PreviewPreferences(ui.AccessibilityProfile));
            if (presentation != null) active.Close();
        }

        private static UiAccessibilityPreferences PreviewPreferences(TopiaForgeAccessibilityProfile profile) =>
            new UiAccessibilityPreferences(profile.HighContrast, profile.UiScale, profile.ReducedMotion, profile.MotionIntensity);

        private void ShowFoundation(FoundationPage page, UiSurfaceKind kind) =>
            ShowSafePreview(FoundationPages.CreateRequest(page, kind, PreviewTheme, ReportInteraction));

        private void ShowControls(ControlGalleryPage page) =>
            ShowSafePreview(ControlGalleryPages.Create(page, report: ReportInteraction));

        private void ShowStatus(StatusGalleryPage page, UiSurfaceKind kind) =>
            ShowSafePreview(StatusGalleryPages.CreateRequest(page, kind, previewUi.ClockTime));

        private void ShowActions(ActionGalleryPage page, UiSurfaceKind kind) =>
            ShowSafePreview(ActionGalleryPages.CreateRequest(page, kind, previewUi.ClockTime));

        private void ShowSafePreview(UiSurfaceRequest request)
        {
            var profile = ui.AccessibilityProfile;
            if (disposed || HasContentPreview) return;
            var theme = request.Theme ?? PreviewTheme;
            var previous = previewUi.Accessibility;
            var clearedTheme = theme == null ? previewUi.Themes.SelectedTheme : null;
            if (clearedTheme != null)
            {
                var cleared = previewUi.Themes.UseTheme(null);
                if (!cleared.Succeeded)
                {
                    logger.Warn("Gallery preview could not select Kit (" + cleared.ErrorCode + "): " + cleared.ErrorMessage);
                    return;
                }
            }

            priorPreviewSettings = (previous, clearedTheme);
            try
            {
                var applied = previewUi.ApplyAccessibility(PreviewPreferences(profile));
                if (!applied.Succeeded)
                {
                    logger.Warn("Gallery preview settings could not be applied (" + applied.ErrorCode + "): " + applied.ErrorMessage);
                    return;
                }

                var result = previewUi.CreateSurface(theme == null ? request : request.WithTheme(theme));
                if (!result.TryGetValue(out preview) || preview == null)
                {
                    logger.Warn("Gallery preview could not be opened (" + result.ErrorCode + "): " + result.ErrorMessage);
                    return;
                }

                CloseIdentityReport();
                active.Close();
            }
            finally
            {
                if (preview == null) RestorePreviewSettings();
            }
        }

        private void ReturnToGallery()
        {
            ClosePreview();
            active.Show();
        }

        private void ClosePreview()
        {
            soundPreview?.Follow(null);
            CloseScreenEffects();
            motionHudPreview = false;
            try { preview?.Dispose(); }
            finally
            {
                preview = null;
                RestorePreviewSettings();
            }
            presentation?.Dispose();
            presentation = null;
            CloseWorldMarkers();
            CloseLobbyPreview();
            identityFallback?.Dispose();
            identityFallback = null;
            CloseIdentityReport();
        }

        private void RestorePreviewSettings()
        {
            var previous = priorPreviewSettings;
            priorPreviewSettings = null;
            if (!previous.HasValue || context.Lifetime.IsStopping) return;
            if (previous.Value.ClearedTheme != null)
            {
                var selected = previewUi.Themes.UseTheme(previous.Value.ClearedTheme);
                if (!selected.Succeeded)
                    logger.Warn("Gallery preview theme could not be restored (" + selected.ErrorCode + "): " + selected.ErrorMessage);
            }
            var restored = previewUi.ApplyAccessibility(previous.Value.Accessibility);
            if (!restored.Succeeded)
                logger.Warn("Gallery preview settings could not be restored (" + restored.ErrorCode + "): " + restored.ErrorMessage);
        }

        private void ReportInteraction(string message) => preview?.SetBody(message);

        private bool HasContentPreview => preview != null || presentation != null || identityFallback != null || worldMarkers != null || LobbyPreviewActive;
        private bool HasPreview => HasContentPreview || identityReport != null;

        private bool IsSurvivalPreview => previewPalette == 1;
        private UiThemeRef? PreviewTheme => IsSurvivalPreview ? FoundationPages.SurvivalTheme : null;

        private void SelectPreviewPalette(int index)
        {
            previewPalette = index;
            foreach (var control in paletteControls)
                control.SetValue(index);
        }
    }
}
