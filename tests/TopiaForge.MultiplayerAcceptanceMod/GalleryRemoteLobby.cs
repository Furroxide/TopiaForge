using System;
using TopiaForge.Mods;
using TopiaForge.Samples.Ui;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.MultiplayerAcceptance
{
    internal sealed class GalleryRemoteLobby : IDisposable
    {
        internal const string OptInFile = "gallery-remote-preview-lobby-only.enabled";
        private const int VariantCount = 4;
        private static readonly UiSoundRef Feedback = new UiSoundRef(LobbyGalleryFixture.PairedSoundPack, LobbyGalleryFixture.Feedback);
        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private readonly bool bindingsReady;
        private GalleryReadyPair? pair;
        private ExampleLobby? lobby;
        private UiThemeRef? priorTheme;
        private bool selectedTheme;
        private int next;

        internal GalleryRemoteLobby(IModContext context, IMultiplayerSession session)
        {
            this.context = context;
            this.session = session;
            bindingsReady = LobbyGalleryFixture.RegisterBindings(context.Input);
            if (!bindingsReady) context.Logger.Warn("The paired lobby example bindings could not be registered.");
        }

        internal void ShowNext(MultiplayerSessionSnapshot snapshot, IPlayer guest)
        {
            Close();
            if (!bindingsReady || context.Lifetime.IsStopping || GalleryReadyPair.Find(session, snapshot, guest) is not { } active)
                return;
            var kind = (next & 1) == 0 ? UiSurfaceKind.Window : UiSurfaceKind.Overlay;
            var theme = (next & 2) == 0 ? null : FoundationPages.SurvivalTheme;
            priorTheme = context.Ui.Themes.SelectedTheme;
            var selected = context.Ui.Themes.UseTheme(theme);
            if (!selected.Succeeded)
            {
                context.Logger.Warn("The paired lobby palette was refused (" + selected.ErrorCode + ").");
                return;
            }

            selectedTheme = true;
            _ = context.Ui.Sounds.PreloadAsync(Feedback, context.Lifetime.StoppingToken);
            var opened = LobbyGalleryPages.OpenLobby(context, new[] { active.Host, active.Guest }, kind, Feedback);
            if (!opened.TryGetValue(out lobby) || !active.Matches(session, session.Snapshot))
            {
                Close();
                context.Logger.Warn("The paired lobby was refused or lost its ready pair (" + opened.ErrorCode + ").");
                return;
            }
            pair = active;
            next = (next + 1) % VariantCount;
            context.Logger.Info("Published the paired Example Lobby.");
        }

        internal void Observe(MultiplayerSessionSnapshot snapshot)
        {
            if (pair != null && !pair.Matches(session, snapshot)) Close();
        }

        internal void Close()
        {
            pair = null;
            lobby?.Dispose();
            lobby = null;
            if (!selectedTheme) return;
            selectedTheme = false;
            if (!context.Lifetime.IsStopping) _ = context.Ui.Themes.UseTheme(priorTheme);
            priorTheme = null;
        }

        public void Dispose() => Close();
    }
}
