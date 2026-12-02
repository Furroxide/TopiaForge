using System;
using TopiaForge.Mods;

namespace TopiaForge.MultiplayerAcceptance
{
    internal sealed class GalleryRemoteSounds : IDisposable
    {
        internal const string OptInFile = "gallery-remote-preview-sounds-only.enabled";
        internal const string PackId = "f7-sound-preview";
        internal const string DefinitionPath = "ui/themes/f7-sound-preview.json";
        internal const string SurfaceId = "gallery-remote-sound-cues";
        internal const string SwitcherId = "remote-sound-switcher";
        internal const string PurposeId = "remote-sound-purpose";
        internal const string StingerStyleId = "stinger.f7-wave";
        private static readonly UiSoundRef Feedback = new UiSoundRef(PackId, "switch.click");
        private static readonly UiSoundRef Notification = new UiSoundRef(PackId, "wave.start");
        private static readonly UiSoundRef Alert = new UiSoundRef(PackId, "alert.chime");
        private static readonly (UiSoundRef Sound, bool Addressed, string Purpose)[] DirectCues =
        {
            (Feedback, false, "Host feedback cue · soft click"),
            (Feedback, true, "Guest feedback cue · soft click"),
            (Notification, false, "Host notification cue · horn"),
            (Notification, true, "Guest notification cue · horn"),
            (Alert, false, "Host alert cue · warning chime"),
            (Alert, true, "Guest alert cue · warning chime"),
        };

        internal static readonly UiThemeRef Theme = new UiThemeRef(PackId);
        internal static int SwitchStep => DirectCues.Length + 1;
        internal static int StingerStep => SwitchStep + 1;

        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private readonly UiThemeRef? priorTheme;
        private Pair? active;
        private IUiSurface? host;
        private IUiSurface? remote;
        private int next;
        private bool selectedTheme;
        private bool disposed;

        internal GalleryRemoteSounds(IModContext context, IMultiplayerSession session)
        {
            this.context = context;
            this.session = session;
            priorTheme = context.Ui.Themes.SelectedTheme;
        }

        internal static UiSurfaceRequest Request() =>
            new UiSurfaceRequest(SurfaceId, "Paired sound cues", "", width: 640, height: 300,
                content: Content(0)).WithTheme(Theme);

        internal static UiNode Content(int step) => new UiColumn(
            new UiText(Purpose(step), UiTextStyle.Body, id: PurposeId),
            new UiAnimatedSwitcher(SwitcherId, new UiText(step < SwitchStep ? "Relay ready" : "Relay online", UiTextStyle.Label),
                step < SwitchStep ? "ready" : "online", cue: Feedback));

        internal static string Purpose(int step) => step == 0 ? "Silent baseline on both viewers" :
            step == SwitchStep ? "Relay online · feedback cue on both viewers" :
            step == StingerStep ? "Wave starting · notification cue on both viewers" : DirectCues[step - 1].Purpose;

        internal static UiStingerRequest Stinger() => new UiStingerRequest("Wave starting", "Notification cue · horn",
            role: UiPaintRole.Warning, style: new UiStyleRef(StingerStyleId), durationSeconds: 2d);

        internal void ShowNext(MultiplayerSessionSnapshot snapshot, IPlayer guest)
        {
            if (disposed || context.Lifetime.IsStopping) return;
            if (next == 0)
            {
                Retire();
                if (snapshot.LocalParticipantId is { } hostId && snapshot.TryGetParticipant(hostId, out var hostRow) &&
                    snapshot.TryGetParticipant(guest.Id, out var guestRow) && hostRow != null && guestRow != null)
                {
                    var pair = new Pair(snapshot.Id, hostRow, guestRow, guest);
                    if (IsCurrent(pair, session.Snapshot)) Open(pair);
                }
                return;
            }

            var step = next;
            if (active is not { } current || !ReferenceEquals(current.Guest, guest) || !Publish(current, step))
            {
                Retire();
                return;
            }
            next = step == StingerStep ? 0 : step + 1;
            Record(step);
        }

        private void Open(Pair pair)
        {
            if (!Accept(context.Ui.Themes.UseTheme(Theme), "select the cue pack")) return;
            selectedTheme = true;
            IUiSurface? local = null;
            IUiSurface? guest = null;
            try
            {
                var request = Request();
                if (!IsCurrent(pair, session.Snapshot)) return;
                var localResult = context.Ui.CreateSurface(request);
                if (!Accept(localResult, "open the host board") || !localResult.TryGetValue(out local) ||
                    !IsCurrent(pair, session.Snapshot)) return;
                var guestResult = pair.Guest.Ui.CreateSurface(request);
                if (!Accept(guestResult, "open the guest board") || !guestResult.TryGetValue(out guest) ||
                    !IsCurrent(pair, session.Snapshot) || !local.IsVisible || !guest.IsVisible) return;

                active = pair;
                host = local;
                remote = guest;
                local = guest = null;
                next = 1;
                Record(0);
            }
            finally
            {
                try { Close(local, guest); }
                finally { if (active == null) RestoreTheme(); }
            }
        }

        private bool Publish(Pair pair, int step)
        {
            if (host is not { } local || remote is not { } guest || !MayPublish(pair)) return false;
            var content = Content(step);
            if (!Accept(guest.SetContent(content), "update the guest board") || !MayPublish(pair) ||
                !Accept(local.SetContent(content), "update the host board") || !MayPublish(pair)) return false;

            if (step == SwitchStep) return true;
            if (step == StingerStep)
            {
                var stinger = Stinger();
                return Accept(pair.Guest.Ui.ShowStinger(stinger), "show the guest stinger") && MayPublish(pair) &&
                    Accept(context.Ui.ShowStinger(stinger), "show the local stinger") && MayPublish(pair);
            }

            var cue = DirectCues[step - 1];
            return Accept(cue.Addressed ? pair.Guest.Ui.PlaySound(cue.Sound) : context.Ui.Sounds.Play(cue.Sound),
                cue.Addressed ? "request the guest cue" : "request the local cue") && MayPublish(pair);
        }

        private bool MayPublish(Pair pair) => ReferenceEquals(active, pair) &&
            host?.IsVisible == true && remote?.IsVisible == true && IsCurrent(pair, session.Snapshot);

        private bool IsCurrent(Pair pair, MultiplayerSessionSnapshot snapshot) =>
            !disposed && !context.Lifetime.IsStopping && !session.CurrentSessionToken.IsCancellationRequested &&
            snapshot.Id.Equals(pair.Session) && Nullable.Equals(snapshot.LocalParticipantId, pair.Host.Id) &&
            Nullable.Equals(GalleryRemotePreview.FindGuest(snapshot), pair.Guest.Id) &&
            snapshot.TryGetParticipant(pair.Host.Id, out var hostRow) && hostRow is { IsLocal: true } &&
            SameAdmission(pair.Host, hostRow) && snapshot.TryGetParticipant(pair.Guest.Id, out var guestRow) &&
            guestRow is { IsLocal: false } && SameAdmission(pair.GuestRow, guestRow) &&
            pair.Guest.IsPresent && !pair.Guest.IsLocal && session.Players.TryGet(pair.Guest.Id, out var actual) &&
            ReferenceEquals(actual, pair.Guest);

        private static bool SameAdmission(MultiplayerParticipant initial, MultiplayerParticipant current) =>
            current.IsConnected && initial.LifetimeId.Equals(current.LifetimeId) && initial.PlayerKey.Equals(current.PlayerKey);

        internal void Observe(MultiplayerSessionSnapshot snapshot)
        {
            if (active is { } pair && !IsCurrent(pair, snapshot)) Retire();
        }

        private bool Accept<T>(OperationResult<T> result, string operation) where T : notnull
        {
            if (result.Succeeded) return true;
            context.Logger.Warn("The paired sound fixture could not " + operation + " (" + result.ErrorCode + ").");
            return false;
        }

        private void Record(int step) => context.Logger.Info("Published the paired Gallery sound fixture '" + Purpose(step) + "'.");

        private void RestoreTheme()
        {
            if (!selectedTheme) return;
            selectedTheme = false;
            if (!context.Lifetime.IsStopping && Equals(context.Ui.Themes.SelectedTheme, Theme))
                Accept(context.Ui.Themes.UseTheme(priorTheme), "restore the prior theme");
        }

        private static void Close(IUiSurface? local, IUiSurface? guest)
        {
            try { local?.Dispose(); }
            finally { guest?.Dispose(); }
        }

        private void Retire()
        {
            var local = host;
            var guest = remote;
            host = remote = null;
            active = null;
            next = 0;
            try { Close(local, guest); }
            finally { RestoreTheme(); }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Retire();
        }

        private sealed class Pair
        {
            internal Pair(MultiplayerSessionId session, MultiplayerParticipant host, MultiplayerParticipant guestRow, IPlayer guest)
            { Session = session; Host = host; GuestRow = guestRow; Guest = guest; }

            internal MultiplayerSessionId Session { get; }
            internal MultiplayerParticipant Host { get; }
            internal MultiplayerParticipant GuestRow { get; }
            internal IPlayer Guest { get; }
        }
    }
}
