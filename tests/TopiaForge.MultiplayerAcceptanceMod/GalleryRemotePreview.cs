using System;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.MultiplayerAcceptance
{
    /// <summary>Shows one fixed development fixture on the host and one admitted guest when explicitly requested.</summary>
    internal sealed class GalleryRemotePreview : IDisposable
    {
        internal const string OptInFile = "gallery-remote-preview.enabled";
        internal const string StatusOnlyOptInFile = "gallery-remote-preview-status-only.enabled";
        internal const string RetainedCountdownOptInFile = "gallery-remote-preview-retained-countdown.enabled";
        internal const string ParticipantsOnlyOptInFile = "gallery-remote-preview-participants-only.enabled";
        internal const string MotionOnlyOptInFile = "gallery-remote-preview-motion-only.enabled";
        internal const string DecorationsOnlyOptInFile = "gallery-remote-preview-decorations-only.enabled";
        private const string SkipExampleBindings = "gallery-remote-preview-no-bindings.enabled";
        internal const string InputAction = "gallery-remote-preview";
        private static readonly ControlGalleryPage[] ControlPages = (ControlGalleryPage[])Enum.GetValues(typeof(ControlGalleryPage));
        private const int VariantsPerPage = 6;
        private const int ControlPalettesPerPage = 3;
        internal const int StatusVariantCount = 8;
        internal const int ActionVariantCount = 8;
        private static int FoundationVariantCount => FoundationPages.TransportPages.Count * VariantsPerPage;
        internal static int K1VariantCount => FoundationVariantCount + 3;
        internal static int StatusStart => K1VariantCount + ControlPages.Length * ControlPalettesPerPage;
        internal static int ActionStart => StatusStart + StatusVariantCount;
        internal static int VariantCount => ActionStart + ActionVariantCount;
        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private readonly IDisposable update;
        private readonly IDisposable changed;
        private readonly int first;
        private readonly int limit;
        private readonly bool retainCountdown;
        private readonly bool participantsOnly;
        private readonly bool motionOnly;
        private readonly bool decorationsOnly;
        private readonly GalleryRemotePresentation? presentation;
        private readonly GalleryRemoteMarkers? markers;
        private readonly GalleryRemoteSounds? sounds;
        private readonly GalleryRemoteScreenEffects? effects;
        private readonly GalleryRemoteNametags? nametags;
        private readonly GalleryRemoteBallot? ballot;
        private readonly GalleryRemoteLobby? lobby;
        private int next;
        private IUiSurface? localSurface;
        private IUiSurface? remoteSurface;
        private MultiplayerSessionId? activeSession;
        private ParticipantId? activeGuest;
        private IPlayer? retainedTarget;
        private bool replaced;

        private GalleryRemotePreview(IModContext context, IMultiplayerSession session, IInputAction action)
        {
            this.context = context;
            this.session = session;
            retainCountdown = context.Files.DataFileExists(RetainedCountdownOptInFile);
            var statusOnly = retainCountdown || context.Files.DataFileExists(StatusOnlyOptInFile);
            if (!statusOnly && context.Files.DataFileExists(GalleryRemoteMarkers.OptInFile))
                markers = new GalleryRemoteMarkers(context, session);
            if (!statusOnly && markers == null && context.Files.DataFileExists(GalleryRemotePresentation.OptInFile))
                presentation = new GalleryRemotePresentation(context, session);
            participantsOnly = !statusOnly && markers == null && presentation == null &&
                context.Files.DataFileExists(ParticipantsOnlyOptInFile);
            motionOnly = !statusOnly && markers == null && presentation == null && !participantsOnly &&
                context.Files.DataFileExists(MotionOnlyOptInFile);
            if (!statusOnly && markers == null && presentation == null && !participantsOnly && !motionOnly)
            {
                if (context.Files.DataFileExists(GalleryRemoteSounds.OptInFile))
                    sounds = new GalleryRemoteSounds(context, session);
                else if (context.Files.DataFileExists(GalleryRemoteScreenEffects.OptInFile))
                    effects = new GalleryRemoteScreenEffects(context, session);
            }
            decorationsOnly = !statusOnly && !participantsOnly && !motionOnly && markers == null && presentation == null &&
                sounds == null && effects == null && context.Files.DataFileExists(DecorationsOnlyOptInFile);
            if (!statusOnly && !participantsOnly && !motionOnly && !decorationsOnly && markers == null && presentation == null &&
                sounds == null && effects == null && context.Files.DataFileExists(GalleryRemoteNametags.OptInFile))
                nametags = new GalleryRemoteNametags(context, session);
            if (!statusOnly && markers == null && presentation == null && !participantsOnly &&
                !motionOnly && !decorationsOnly && sounds == null && effects == null && nametags == null &&
                context.Files.DataFileExists(GalleryRemoteBallot.OptInFile))
                ballot = new GalleryRemoteBallot(context, session);
            if (!statusOnly && !participantsOnly && !motionOnly && !decorationsOnly && markers == null && presentation == null &&
                sounds == null && effects == null && nametags == null && ballot == null && context.Files.DataFileExists(GalleryRemoteLobby.OptInFile))
                lobby = new GalleryRemoteLobby(context, session);
            first = retainCountdown ? ActionStart - 1 : statusOnly ? StatusStart : 0;
            limit = participantsOnly ? ParticipantPairGallery.VariantCount : decorationsOnly ? 2 : statusOnly ? ActionStart : VariantCount;
            next = first;
            changed = session.SubscribeChanged(Observe);
            update = context.Events.SubscribeUpdate(_ =>
            {
                if (action.WasPressed) ShowNext();
            });
        }

        internal static void Attach(IModContext context)
        {
            if (!context.TryGetMultiplayer(out var session) || session == null)
            {
                context.Logger.Warn("Gallery preview needs the multiplayer provider.");
                return;
            }
            var registration = context.Input.RegisterAction(new InputActionDefinition(InputAction,
                "Show the next Gallery preview on the listen pair", new[] { InputBinding.Key("F7") },
                suppressWhileUiFocused: false));
            if (!registration.TryGetValue(out var action))
            {
                context.Logger.Warn("Gallery preview input could not be registered (" + registration.ErrorCode + ").");
                return;
            }
            if (!context.Files.DataFileExists(SkipExampleBindings))
            {
                var expedition = context.Input.RegisterAction(ControlGalleryPages.Expedition());
                var ledger = context.Input.RegisterAction(ControlGalleryPages.Ledger());
                var actions = ActionGalleryPages.RegisterActions(context.Input);
                if (!expedition.Succeeded || !ledger.Succeeded || !actions)
                    context.Logger.Warn("One or more Gallery example bindings could not be registered or cleared.");
            }
            context.Lifetime.Track(new GalleryRemotePreview(context, session, action));
        }

        private void ShowNext()
        {
            if (context.Lifetime.IsStopping) return;
            var snapshot = session.Snapshot;
            var guestId = FindGuest(snapshot);
            if (!guestId.HasValue || !session.Players.TryGet(guestId.Value, out var guest) || guest == null ||
                !guest.Id.Equals(guestId.Value) || !guest.IsPresent || guest.IsLocal)
            {
                presentation?.Observe(snapshot);
                markers?.Observe(snapshot);
                if (motionOnly || decorationsOnly) Observe(snapshot);
                sounds?.Observe(snapshot);
                effects?.Observe(snapshot);
                nametags?.Close();
                ballot?.Observe(snapshot);
                lobby?.Close();
                context.Logger.Warn("The Gallery preview needs a ready listen host and exactly one connected guest.");
                return;
            }

            if (markers != null)
            {
                markers.ShowNext(snapshot, guest);
                return;
            }
            if (presentation != null)
            {
                presentation.ShowNext(snapshot, guest);
                return;
            }
            if (sounds != null)
            {
                sounds.ShowNext(snapshot, guest);
                return;
            }

            if (effects != null)
            {
                effects.ShowNext(snapshot, guest);
                return;
            }

            if (nametags != null)
            {
                nametags.ShowNext(snapshot, guest);
                return;
            }

            if (lobby != null)
            {
                lobby.ShowNext(snapshot, guest);
                return;
            }

            if (motionOnly && localSurface is { } localMotion && remoteSurface is { } remoteMotion &&
                activeSession.HasValue && activeSession.Value.Equals(snapshot.Id) && ReferenceEquals(retainedTarget, guest))
            {
                ToggleMotionHud(snapshot.Id, guest, localMotion, remoteMotion);
                return;
            }

            if (ballot != null)
            {
                ballot.ShowNext(snapshot, guest);
                return;
            }

            CloseSurfaces();
            var request = participantsOnly
                ? ParticipantPairGallery.Create(snapshot.LocalParticipantId!.Value, guest.Id, next)
                : motionOnly ? MotionGalleryPages.HudTransitions(null)
                : decorationsOnly ? DecorationGalleryPages.CreateWindow(next == 0 ? DecorationGalleryPages.Stock : FoundationPages.SurvivalTheme,
                    TryDecoratedContrast) : Request(next, context.Ui.ClockTime);
            var local = context.Ui.CreateSurface(request);
            if (!local.TryGetValue(out var host))
            {
                context.Logger.Warn("The host Gallery preview was refused (" + local.ErrorCode + ").");
                return;
            }
            if ((participantsOnly || motionOnly || decorationsOnly) && !StillOwnsPair(snapshot.Id, guest))
            {
                host.Dispose();
                return;
            }
            var remote = guest.Ui.CreateSurface(request);
            if (!remote.TryGetValue(out var reflected))
            {
                host.Dispose();
                context.Logger.Warn("The guest Gallery preview was refused (" + remote.ErrorCode + ").");
                return;
            }

            if ((participantsOnly || motionOnly || decorationsOnly) && !StillOwnsPair(snapshot.Id, guest))
            {
                try { reflected.Dispose(); }
                finally { host.Dispose(); }
                return;
            }
            localSurface = host;
            remoteSurface = reflected;
            activeSession = snapshot.Id;
            activeGuest = guestId;
            if (retainCountdown || motionOnly || decorationsOnly) retainedTarget = guest;
            if (++next == limit) next = first;
            context.Logger.Info("Published the paired Gallery fixture '" + request.Id + "'.");
        }

        private void ToggleMotionHud(MultiplayerSessionId id, IPlayer guest, IUiSurface host, IUiSurface remote)
        {
            if (!StillOwnsPair(id, guest)) { CloseSurfaces(); return; }
            var show = !host.IsVisible;
            if (show) host.Show(); else host.Hide();
            if (!StillOwnsPair(id, guest)) { CloseSurfaces(); return; }
            if (show) remote.Show(); else remote.Hide();
            if (!StillOwnsPair(id, guest)) CloseSurfaces();
        }

        private void TryDecoratedContrast()
        {
            var attempt = context.Ui.CreateSurface(DecorationGalleryPages.LowContrastHud());
            if (attempt.TryGetValue(out var unreadable)) unreadable.Dispose();
            if (attempt.ErrorCode == ModErrorCode.InvalidArgument &&
                attempt.ErrorMessage.Contains("plain and decorated fill", StringComparison.Ordinal))
                context.Logger.Info("The deliberately unreadable decorated HUD was refused.");
            else context.Logger.Warn("The decorated HUD contrast rejection was not observed.");
        }

        internal static ParticipantId? FindGuest(MultiplayerSessionSnapshot snapshot)
        {
            if (snapshot.State != MultiplayerSessionState.Ready || snapshot.ProcessKind != MultiplayerProcessKind.Interactive ||
                !snapshot.LocalParticipantId.HasValue || (snapshot.ExecutionSides & MultiplayerExecutionSide.Server) == 0)
                return null;

            var local = snapshot.LocalParticipantId.Value;
            ParticipantId? guest = null;
            foreach (var participant in snapshot.Participants)
            {
                if (!participant.IsConnected || participant.Id.Equals(local)) continue;
                if (guest.HasValue) return null;
                guest = participant.Id;
            }
            return guest;
        }

        internal static UiSurfaceRequest Request(int variant, double clockTime)
        {
            if ((uint)variant >= (uint)VariantCount) throw new ArgumentOutOfRangeException(nameof(variant));
            if (variant >= ActionStart)
            {
                var action = variant - ActionStart;
                var actionPage = (ActionGalleryPage)(action / 4);
                var surface = (action & 1) == 0 ? UiSurfaceKind.Window : UiSurfaceKind.Hud;
                return ActionGalleryPages.CreateRequest(actionPage, surface, clockTime,
                    (action & 2) == 0 ? null : FoundationPages.TransportTheme, transport: true);
            }
            if (variant >= StatusStart)
            {
                var status = variant - StatusStart;
                var statusPage = (StatusGalleryPage)(status / 4);
                var statusKind = (status & 1) == 0 ? UiSurfaceKind.Window : UiSurfaceKind.Hud;
                return StatusGalleryPages.CreateRequest(statusPage, statusKind, clockTime, (status & 2) == 0
                    ? null : FoundationPages.TransportTheme);
            }
            if (variant >= K1VariantCount)
            {
                var controlVariant = variant - K1VariantCount;
                return ControlGalleryPages.Create(ControlPages[controlVariant / ControlPalettesPerPage],
                    Palette(controlVariant % ControlPalettesPerPage));
            }
            if (variant >= FoundationVariantCount)
                return FoundationLayoutPages.LayoutNotice(Palette(variant - FoundationVariantCount));
            var page = FoundationPages.TransportPages[variant / VariantsPerPage];
            var kind = (variant & 1) == 0 ? UiSurfaceKind.Window : UiSurfaceKind.Hud;
            return FoundationPages.CreateTransportRequest(page, kind, Palette(variant % VariantsPerPage / 2));

            static UiThemeRef? Palette(int index) => index switch
            {
                1 => FoundationPages.TransportTheme,
                2 => FoundationPages.SurvivalTheme,
                _ => null,
            };
        }

        private void Observe(MultiplayerSessionSnapshot snapshot)
        {
            if (markers != null)
            {
                markers.Observe(snapshot);
                return;
            }
            if (presentation != null)
            {
                presentation.Observe(snapshot);
                return;
            }
            if (sounds != null)
            {
                sounds.Observe(snapshot);
                return;
            }

            if (effects != null)
            {
                effects.Observe(snapshot);
                return;
            }

            if (nametags != null)
            {
                nametags.Observe(snapshot);
                return;
            }

            if (ballot != null)
            {
                ballot.Observe(snapshot);
                return;
            }

            if (lobby != null)
            {
                lobby.Observe(snapshot);
                return;
            }

            if (!activeSession.HasValue) return;
            var guest = FindGuest(snapshot);
            if (!guest.Equals(activeGuest) || (retainedTarget != null && !OwnsRetainedTarget(retainedTarget)))
            {
                CloseSurfaces();
                return;
            }
            if (activeSession.Value.Equals(snapshot.Id)) return;

            // A map replacement can keep the original player and publication alive while the stream resynchronizes.
            if (retainCountdown && retainedTarget != null && !replaced && remoteSurface?.IsVisible == true && localSurface?.IsVisible == true)
            {
                activeSession = snapshot.Id;
                replaced = true;
                context.Logger.Info("Kept the Countdown fixture on its existing player route through a session replacement.");
                return;
            }
            CloseSurfaces();
        }

        private bool StillOwnsPair(MultiplayerSessionId id, IPlayer expected)
        {
            var current = session.Snapshot;
            return current.Id.Equals(id) && Nullable.Equals(FindGuest(current), expected.Id) && OwnsRetainedTarget(expected);
        }

        private bool OwnsRetainedTarget(IPlayer expected) => expected.IsPresent &&
            session.Players.TryGet(expected.Id, out var current) && ReferenceEquals(current, expected);

        public void Dispose()
        {
            update.Dispose();
            changed.Dispose();
            presentation?.Dispose();
            markers?.Dispose();
            sounds?.Dispose();
            effects?.Dispose();
            nametags?.Dispose();
            ballot?.Dispose();
            lobby?.Dispose();
            CloseSurfaces();
        }

        private void CloseSurfaces()
        {
            var host = localSurface;
            var guest = remoteSurface;
            localSurface = null;
            remoteSurface = null;
            activeSession = null;
            activeGuest = null;
            retainedTarget = null;
            replaced = false;
            try { host?.Dispose(); }
            finally { guest?.Dispose(); }
        }
    }
}
