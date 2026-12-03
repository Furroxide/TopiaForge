using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.Samples.Ui;
using TopiaForge.Ui.Ballot;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryWindow
    {
        private static readonly UiSoundRef LobbyFeedback = new UiSoundRef(LobbyGalleryFixture.LocalSoundPack, LobbyGalleryFixture.Feedback);
        private ExampleLobby? lobbyPreview;
        private IBallot? ballotPreview;
        private (UiThemeRef? Theme, UiAccessibilityPreferences Accessibility)? previousLobbySettings;

        private bool LobbyPreviewActive => lobbyPreview != null || ballotPreview != null;
        private bool LobbyPreviewClosed => lobbyPreview?.IsShowing == false || ballotPreview?.IsOpen == false;

        private void BuildLobbyPreviews(TopiaForgeContainer page, TopiaForgeScheme scheme)
        {
            var kind = scheme == TopiaForgeScheme.Paper ? UiSurfaceKind.Window : UiSurfaceKind.Overlay;
            var row = page.Row(TopiaForgeGap.Sm);
            row.Button("Ballot", () => ShowLobbyPreview(kind, ballot: true), TopiaForgeButtonStyle.Outline);
            row.Button("Example lobby", () => ShowLobbyPreview(kind, ballot: false), TopiaForgeButtonStyle.Outline);
        }

        private void ShowLobbyPreview(UiSurfaceKind kind, bool ballot)
        {
            if (disposed || HasContentPreview) return;
            if (!context.TryGetMultiplayer(out var session) || session?.Players.Local is not { } local ||
                ballot && !session.Snapshot.HasWorldAuthority)
            {
                previewUi.ShowToast(ballot ? "Open the ballot on the host." : "The example lobby needs a player session.", UiTone.Neutral);
                return;
            }

            previousLobbySettings = (previewUi.Themes.SelectedTheme, previewUi.Accessibility);
            var ready = false;
            try
            {
                var settings = previewUi.ApplyAccessibility(PreviewPreferences(ui.AccessibilityProfile));
                if (!settings.Succeeded)
                {
                    LogLobbyFailure(settings.ErrorCode);
                    return;
                }
                var theme = previewUi.Themes.UseTheme(PreviewTheme);
                if (!theme.Succeeded)
                {
                    LogLobbyFailure(theme.ErrorCode);
                    return;
                }

                var viewers = new[] { local };
                if (ballot)
                {
                    var opened = BallotGalleryPage.Open(context, viewers, kind, locked: false, includeArt: true);
                    if (!opened.TryGetValue(out ballotPreview)) LogLobbyFailure(opened.ErrorCode);
                }
                else
                {
                    _ = previewUi.Sounds.PreloadAsync(LobbyFeedback, context.Lifetime.StoppingToken);
                    var opened = LobbyGalleryPages.OpenLobby(context, viewers, kind, LobbyFeedback);
                    if (!opened.TryGetValue(out lobbyPreview)) LogLobbyFailure(opened.ErrorCode);
                }

                if (!LobbyPreviewActive) return;
                CloseIdentityReport();
                active.Close();
                ready = true;
            }
            finally
            {
                if (!ready) CloseLobbyPreview();
            }
        }

        private void LogLobbyFailure(ModErrorCode error) => logger.Warn("The lobby example could not open (" + error + ").");

        private void CloseLobbyPreview()
        {
            var lobby = lobbyPreview;
            var ballot = ballotPreview;
            lobbyPreview = null;
            ballotPreview = null;
            var previous = previousLobbySettings;
            previousLobbySettings = null;
            try
            {
                lobby?.Dispose();
                ballot?.Dispose();
            }
            finally
            {
                if (previous is { } settings && !context.Lifetime.IsStopping)
                {
                    try { _ = previewUi.Themes.UseTheme(settings.Theme); }
                    finally { _ = previewUi.ApplyAccessibility(settings.Accessibility); }
                }
            }
        }
    }
}
