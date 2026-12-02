using System;
using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods;
using TopiaForge.Ui.Ballot;
using static TopiaForge.Samples.Ui.ExampleLobbyLayout;

namespace TopiaForge.Samples.Ui
{
    // A lobby owned by the consuming context. Build the board once per visible state change.
    internal sealed partial class ExampleLobby : IDisposable
    {
        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private readonly IPlayerDirectory directory;
        private readonly MultiplayerSessionId sessionId;
        private readonly bool host;
        private readonly UiSurfaceKind presentation;
        private readonly string talkAction;
        private readonly string chatAction;
        private readonly UiSoundRef readyCue;
        private readonly List<Seat> seats = new List<Seat>();
        private readonly List<Viewer> viewers = new List<Viewer>();
        private readonly int[] counts = new int[Maps.Length];
        private IDisposable? refresh;
        private IDisposable? joined;
        private IDisposable? left;
        private IDisposable? changed;
        private IDisposable? tracking;
        private IBallot? vote;
        private BallotResult? result;
        private int voted;
        private int nextSeat;
        private bool rosterDirty;
        private bool disposed;

        private ExampleLobby(IModContext context, IMultiplayerSession session, UiSurfaceKind presentation,
            string talkAction, string chatAction, UiSoundRef readyCue)
        {
            this.context = context;
            this.session = session;
            directory = session.Players;
            var snapshot = session.Snapshot;
            sessionId = snapshot.Id;
            host = snapshot.HasWorldAuthority;
            this.presentation = presentation;
            this.talkAction = talkAction;
            this.chatAction = chatAction;
            this.readyCue = readyCue;
            ReadRoster();
        }

        internal bool IsShowing => !disposed && viewers.Count != 0;

        internal static OperationResult<ExampleLobby> Open(IModContext context, IReadOnlyList<IPlayer> audience,
            UiSurfaceKind presentation, string talkAction, string chatAction, UiSoundRef readyCue)
        {
            if (context.Lifetime.IsStopping)
                return OperationResult<ExampleLobby>.Failure(ModErrorCode.Cancelled, "The lobby scope is stopping.");
            if (!context.TryGetMultiplayer(out var session) || session == null || session.Snapshot.State == MultiplayerSessionState.Ended)
                return OperationResult<ExampleLobby>.Failure(ModErrorCode.Unavailable, "The example needs a multiplayer player directory.");
            if (presentation != UiSurfaceKind.Window && presentation != UiSurfaceKind.Overlay ||
                audience.Count == 0 || audience.Count > 64)
                return OperationResult<ExampleLobby>.Failure(ModErrorCode.InvalidArgument, "Choose a lobby window or overlay and one to sixty-four viewers.");

            var lobby = new ExampleLobby(context, session, presentation, talkAction, chatAction, readyCue);
            var opened = false;
            try
            {
                foreach (var player in audience)
                {
                    var seat = lobby.Find(player);
                    if (seat == null || !lobby.host && !player.IsLocal || lobby.HasViewer(seat))
                        return OperationResult<ExampleLobby>.Failure(ModErrorCode.InvalidArgument, "Each lobby viewer needs a current, distinct player handle.");
                    var viewer = new Viewer(lobby, seat);
                    var made = player.Ui.CreateSurface(lobby.Request(viewer));
                    if (!made.TryGetValue(out viewer.Surface))
                        return OperationResult<ExampleLobby>.Failure(made.ErrorCode, made.ErrorMessage);
                    lobby.viewers.Add(viewer);
                }

                lobby.joined = lobby.directory.SubscribeJoined(lobby.RosterChanged);
                lobby.left = lobby.directory.SubscribeLeft(lobby.RosterChanged);
                lobby.changed = session.SubscribeChanged(lobby.ObserveSession);
                var scheduled = context.Scheduler.Every(TimeSpan.FromMilliseconds(100), lobby.Refresh);
                if (!scheduled.TryGetValue(out lobby.refresh))
                    return OperationResult<ExampleLobby>.Failure(scheduled.ErrorCode, scheduled.ErrorMessage);
                lobby.tracking = context.Lifetime.Track(lobby);
                opened = lobby.IsShowing;
                return opened ? OperationResult<ExampleLobby>.Success(lobby) :
                    OperationResult<ExampleLobby>.Failure(ModErrorCode.Cancelled, "The lobby scope is stopping.");
            }
            catch (ObjectDisposedException)
            {
                return OperationResult<ExampleLobby>.Failure(ModErrorCode.Cancelled, "The lobby scope is stopping.");
            }
            finally
            {
                if (!opened) lobby.Dispose();
            }
        }

        private void RosterChanged(IPlayer _) => rosterDirty = true;

        private void ObserveSession(MultiplayerSessionSnapshot current)
        {
            if (!current.Id.Equals(sessionId) || current.State == MultiplayerSessionState.Ended ||
                current.HasWorldAuthority != host) Dispose();
        }

        private void Refresh()
        {
            if (disposed) return;
            var redraw = rosterDirty;
            if (redraw) ReadRoster();
            for (var index = viewers.Count - 1; index >= 0; index--)
            {
                var viewer = viewers[index];
                if (viewer.Surface?.IsVisible == true && viewer.Seat.Player.IsPresent) continue;
                RetireViewer(viewer);
                if (disposed) return;
                redraw = true;
            }
            if (vote?.IsOpen == true && CopyCounts()) redraw = true;
            if (redraw) Render();
        }

        private void ReadRoster()
        {
            for (var index = seats.Count - 1; index >= 0; index--)
                if (!seats[index].Player.IsPresent) seats.RemoveAt(index);
            var players = directory.Players;
            for (var index = 0; index < players.Count && seats.Count < 64; index++)
            {
                var player = players[index];
                if (Find(player) != null) continue;
                var identity = FirstUnusedIdentity();
                var suffix = (++nextSeat).ToString(CultureInfo.InvariantCulture);
                seats.Add(new Seat(player, identity, suffix));
            }
            rosterDirty = false;
        }

        private UiIdentityRef? FirstUnusedIdentity()
        {
            foreach (var candidate in Identities)
            {
                var used = false;
                foreach (var seat in seats)
                    if (ReferenceEquals(seat.Identity, candidate)) { used = true; break; }
                if (!used) return candidate;
            }
            return null;
        }

        private Seat? Find(IPlayer player)
        {
            foreach (var seat in seats)
                if (ReferenceEquals(seat.Player, player)) return seat;
            return null;
        }

        private bool HasViewer(Seat seat)
        {
            foreach (var viewer in viewers)
                if (ReferenceEquals(viewer.Seat, seat)) return true;
            return false;
        }

        private bool Owns(Viewer viewer) => !disposed && viewers.Contains(viewer) && viewer.Seat.Player.IsPresent;

        private void SetReady(Viewer viewer)
        {
            if (!Owns(viewer)) return;
            viewer.Seat.Ready = !viewer.Seat.Ready;
            Render();
        }

        private bool CanStart(Viewer viewer) => host && viewer.Seat.Player.IsLocal;

        private void StartVote(Viewer viewer)
        {
            if (!Owns(viewer) || !CanStart(viewer) || vote?.IsOpen == true) return;

            var audience = new IPlayer[viewers.Count];
            for (var index = 0; index < audience.Length; index++)
                audience[index] = viewers[index].Seat.Player;
            var request = new BallotRequest(VoteId, VoteTitle, Options, context.Ui.ClockTime + VoteSeconds)
                .WithSkip(SkipLabel)
                .WithConfirmation(BallotConfirmation.OnSelect)
                .WithChangeAllowed(true)
                .WithTieBreak(BallotTieBreak.Random)
                .WithPresentation(presentation);

            var opened = Ballots.Open(context, request, audience);
            if (!opened.TryGetValue(out var ballot))
            {
                viewer.Surface?.SetBody("The map vote could not open.");
                return;
            }

            viewer.Surface?.SetBody(string.Empty);
            vote = ballot;
            result = null;
            ballot.Closed += VoteClosed;
            CopyCounts();
            Render();
        }

        private bool CopyCounts()
        {
            var active = vote!;
            var dirty = active.Voted != voted;
            voted = active.Voted;
            for (var index = 0; index < counts.Length; index++)
            {
                var next = active.Counts[index];
                dirty |= next != counts[index];
                counts[index] = next;
            }
            return dirty;
        }

        private void VoteClosed(BallotResult outcome)
        {
            result = outcome;
            CopyCounts();
            if (!disposed) Render();
        }

        private void Render()
        {
            foreach (var viewer in viewers)
            {
                var update = viewer.Surface?.SetContent(Request(viewer).Content!);
                if (update?.Succeeded == false && !context.Lifetime.IsStopping)
                    context.Logger.Warn("The example lobby update could not be applied (" + update.ErrorCode + ").");
            }
        }

        private void RetireViewer(Viewer viewer)
        {
            if (!viewers.Remove(viewer)) return;
            viewer.Seat.Ready = false;
            viewer.Release();
            if (viewers.Count == 0) Dispose();
            else if (vote?.IsOpen == true && viewer.Seat.Player.IsPresent) vote.Close();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            refresh?.Dispose();
            joined?.Dispose();
            left?.Dispose();
            changed?.Dispose();
            if (vote != null)
            {
                vote.Closed -= VoteClosed;
                vote.Dispose();
                vote = null;
            }
            foreach (var viewer in viewers) viewer.Release();
            viewers.Clear();
            tracking?.Dispose();
            tracking = null;
        }

        private sealed class Seat
        {
            internal Seat(IPlayer player, UiIdentityRef? identity, string suffix)
            { Player = player; Identity = identity; Suffix = suffix; }
            internal readonly IPlayer Player;
            internal readonly UiIdentityRef? Identity;
            internal readonly string Suffix;
            internal bool Ready;
        }

        private sealed class Viewer
        {
            internal Viewer(ExampleLobby owner, Seat seat)
            {
                Seat = seat;
                ToggleReady = () => owner.SetReady(this);
                Leave = () => { if (owner.Owns(this)) { owner.RetireViewer(this); if (!owner.disposed) owner.Render(); } };
                StartVote = () => owner.StartVote(this);
            }

            internal readonly Seat Seat;
            internal readonly Action ToggleReady;
            internal readonly Action Leave;
            internal readonly Action StartVote;
            internal IUiSurface? Surface;

            internal void Release()
            {
                var surface = Surface;
                Surface = null;
                surface?.Dispose();
            }
        }
    }
}
