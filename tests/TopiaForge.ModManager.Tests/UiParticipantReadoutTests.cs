using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiParticipantReadoutTests
    {
        private static readonly ParticipantId HostId = new ParticipantId("host-wire-id");
        private static readonly ParticipantId PlayerId = new ParticipantId("player-wire-id");
        private static readonly ParticipantId GuestId = new ParticipantId("guest-wire-id");
        private static readonly MultiplayerSessionId Session = new MultiplayerSessionId("roster");

        internal static void Run()
        {
            HostMuteIsLocalToTheHostAndMutedPlayer();
            VoiceStatesAreSourcedFromTheViewer();
            PresenceAndNamesUseTheActiveRosterLifetime();
            LastSeenNamesAreBounded();
            SteadyLookupAllocatesNothing();
            Console.WriteLine("K3 participant readouts passed for viewer privacy, name lifetime and bounded allocation.");
        }

        private static void HostMuteIsLocalToTheHostAndMutedPlayer()
        {
            var node = UiParticipants.For(PlayerId, style: UiParticipantStyle.Row);
            var host = View(HostId, out var hostControl, hosting: true);
            var player = View(PlayerId, out var playerControl);
            var guest = View(GuestId, out var guestControl);
            hostControl.HostMuted.Add(PlayerId);
            hostControl.Voice.Mutes.Add(PlayerId);
            hostControl.Voice.Heard.Add(PlayerId);
            playerControl.HostMuted.Add(PlayerId);
            playerControl.Voice.Enabled = false;
            // Deliberately over-share at the provider boundary. No guest query for another player may reach it.
            guestControl.HostMuted.Add(PlayerId);
            host.Observe(hostControl.Control);
            player.Observe(playerControl.Control);
            guest.Observe(guestControl.Control);

            Require(host.Read(node).State == UiParticipantTalkState.MutedByHost && hostControl.HostMuteReads == 1,
                "The host sees their moderation before local listener mute and playback.");
            Require(player.Read(node).State == UiParticipantTalkState.MutedByHost && playerControl.HostMuteReads == 1,
                "The muted player sees their own host mute before Voice off.");
            Require(guest.Read(node).State == UiParticipantTalkState.Idle && guestControl.HostMuteReads == 0,
                "A guest's participant row must never query another player's host mute.");

            var hidden = UiParticipants.For(PlayerId, style: UiParticipantStyle.Row, showTalkState: false);
            var hiddenHost = host.Read(hidden);
            var hiddenPlayer = player.Read(hidden);
            Require(hiddenHost.State == UiParticipantTalkState.Idle && hiddenHost.StateLabel == null &&
                hiddenPlayer.State == UiParticipantTalkState.Idle && hiddenPlayer.StateLabel == null &&
                hostControl.HostMuteReads == 1 && playerControl.HostMuteReads == 1,
                "A hidden readout exposes no voice state or Idle label, and never samples per-player voice.");
        }

        private static void VoiceStatesAreSourcedFromTheViewer()
        {
            var remote = UiParticipants.For(PlayerId, style: UiParticipantStyle.Row);
            var own = UiParticipants.For(GuestId);
            var hearer = View(GuestId, out var hears);
            var other = View(HostId, out _);
            hears.Voice.Heard.Add(PlayerId);
            Require(hearer.Read(remote).State == UiParticipantTalkState.Talking && other.Read(remote).StateLabel == "Idle",
                "The same authored node uses playback activity from its own observing process.");

            hears.Voice.Heard.Clear();
            Require(hearer.Read(remote).State == UiParticipantTalkState.Idle,
                "Talking clears as soon as the provider's decoded playback indicator expires.");
            hears.Voice.Heard.Add(PlayerId);
            hears.Voice.Mutes.Add(PlayerId);
            hearer.Observe(hears.Control);
            Require(hearer.Read(remote).StateLabel == "Muted" && hearer.Read(remote).State == UiParticipantTalkState.MutedByYou,
                "The provider's applied listener mute precedes playback, even while the playback indicator lingers.");

            hears.Voice.Mutes.Clear();
            hears.Voice.MuteAll = true;
            hearer.Observe(hears.Control);
            Require(hearer.Read(remote).State == UiParticipantTalkState.MutedByYou &&
                hearer.Read(own).State == UiParticipantTalkState.Idle,
                "Hear nobody mutes other participants without muting the viewer.");
            hears.Voice.MuteAll = false;
            hears.Voice.Enabled = false;
            hearer.Observe(hears.Control);
            Require(hearer.Read(own).State == UiParticipantTalkState.VoiceOff &&
                hearer.Read(remote).State == UiParticipantTalkState.Talking,
                "The viewer's voice switch changes their own state and still allows local receive playback.");

            hears.Voice.Enabled = true;
            foreach (var state in new[] { InternalVoiceTransmitState.NotOffered, InternalVoiceTransmitState.NotConnected,
                InternalVoiceTransmitState.Failed })
            {
                hears.Voice.TransmitState = state;
                hearer.Observe(hears.Control);
                Require(hearer.Read(own).State == UiParticipantTalkState.VoiceOff, "An unavailable local voice shows Voice off.");
            }

            hears.Voice.TransmitState = InternalVoiceTransmitState.NoListeners;
            hearer.Observe(hears.Control);
            Require(hearer.Read(own).State == UiParticipantTalkState.Idle && hearer.Read(own).StateLabel == null,
                "A healthy local player without listeners is Idle, with no extra label on a Chip.");

            hears.Voice.TransmitState = InternalVoiceTransmitState.Transmitting;
            hearer.Observe(hears.Control);
            Require(hearer.Read(own).State == UiParticipantTalkState.Talking && hearer.Read(own).DisplayName == "Guest (you)",
                "Own transmission comes from the transmit indicator and adds the local Chip suffix.");
            var row = hearer.Read(UiParticipants.For(GuestId, style: UiParticipantStyle.Row));
            var compact = hearer.Read(UiParticipants.For(GuestId, style: UiParticipantStyle.Compact));
            Require(row.DisplayName == "Guest" && compact.Name == "Guest" && compact.DisplayName == compact.Name,
                "Row and Compact retain the full semantic name without a Chip suffix.");

            hears.Voice.Mutes.Add(PlayerId);
            hearer.Observe(hears.Control);
            hears.Voice.FailCopy = true;
            hearer.Observe(hears.Control);
            Require(hearer.Read(remote).State == UiParticipantTalkState.Idle && hearer.Read(own).State == UiParticipantTalkState.VoiceOff,
                "A failing voice service leaves no stale or partly copied flags.");
        }

        private static void PresenceAndNamesUseTheActiveRosterLifetime()
        {
            var source = View(GuestId, out var control);
            var node = UiParticipants.For(PlayerId, showTalkState: false);
            const string typed = "<b>Renamed</b>";
            control.Snapshot = Roster(GuestId, [Player(PlayerId, typed + "\u202e")]);
            source.Observe(control.Control);
            Require(source.Read(node).Name == typed && !source.Read(node).IsLocal,
                "Current names are sanitized for plain labels without interpreting markup.");

            control.Snapshot = Roster(GuestId, [Player(PlayerId, typed, connected: false)]);
            source.Observe(control.Control);
            Require(source.Read(node).State == UiParticipantTalkState.Left && source.Read(node).StateLabel == "Left",
                "A disconnected grace entry shows Left even when ordinary voice state is hidden.");

            control.Snapshot = Roster(GuestId, [Player(PlayerId, "Reconnected")], MultiplayerSessionState.Reconnecting);
            source.Observe(control.Control);
            Require(source.Read(node).State == UiParticipantTalkState.Idle && source.Read(node).Name == "Reconnected",
                "A retained roster resumes the same participant when their link returns.");

            control.Snapshot = Roster(GuestId, []);
            source.Observe(control.Control);
            Require(source.Read(node).Name == "Reconnected" && source.Read(node).State == UiParticipantTalkState.Left,
                "Departure keeps the newest observed display name.");
            var unknown = source.Read(UiParticipants.For(new ParticipantId("private-opaque-id"), showTalkState: false));
            Require(unknown.State == UiParticipantTalkState.Unknown && unknown.Name == "Unknown player" &&
                unknown.DisplayName == unknown.Name, "An unknown participant is named generically, never by its ID.");

            control.RosterGeneration++;
            source.Observe(control.Control);
            Require(source.Read(node).State == UiParticipantTalkState.Unknown,
                "A same-session list replacement forgets old IDs even when no intermediate snapshot is observed.");

            control.Snapshot = Roster(GuestId, [Player(PlayerId, "First host")]);
            source.Observe(control.Control);
            control.Snapshot = Roster(GuestId, [], session: new MultiplayerSessionId("new-roster"));
            source.Observe(control.Control);
            Require(source.Read(node).State == UiParticipantTalkState.Unknown, "A new session cannot reuse a departed name.");

            control.Snapshot = Roster(GuestId, [Player(PlayerId, "Old provider")]);
            source.Observe(control.Control);
            var replacement = NewControl(Roster(GuestId, []));
            replacement.RosterGeneration = control.RosterGeneration;
            source.Observe(replacement.Control);
            Require(source.Read(node).State == UiParticipantTalkState.Unknown, "Provider replacement clears names even with the same roster ids.");

            replacement.Snapshot = Roster(GuestId, [Player(PlayerId, "Ended participant")], MultiplayerSessionState.Ended);
            source.Observe(replacement.Control);
            Require(source.Read(node).State == UiParticipantTalkState.Unknown, "An ended roster does not reseed private names.");
            replacement.Snapshot = Roster(GuestId, [Player(PlayerId, "Attached")]);
            source.Observe(replacement.Control);
            source.Observe(null);
            Require(source.Read(node).State == UiParticipantTalkState.Unknown, "Detaching clears the viewer's names and voice source.");

            var oldControl = NewControl(Roster(GuestId, [Player(PlayerId, "Older provider")]), tracksGeneration: false);
            source.Observe(oldControl.Control);
            Require(source.Read(node).Name == "Older provider", "An older provider can still supply current roster names.");
            oldControl.Snapshot = Roster(GuestId, []);
            source.Observe(oldControl.Control);
            Require(source.Read(node).State == UiParticipantTalkState.Unknown,
                "Joined providers without list lifetime cannot reuse a missing participant's name.");

            var generationControl = DispatchProxy.Create<IRosterControl, ControlProbe>();
            var generationProbe = (ControlProbe)generationControl;
            generationProbe.Snapshot = Roster(GuestId, [Player(PlayerId, "Generation-only provider")]);
            source.Observe(generationControl);
            generationProbe.Snapshot = Roster(GuestId, []);
            source.Observe(generationControl);
            Require(source.Read(node) is { Name: "Generation-only provider", State: UiParticipantTalkState.Left },
                "A provider with only the generation capability retains names within the same list.");
            generationProbe.RosterGeneration++;
            source.Observe(generationControl);
            Require(source.Read(node).State == UiParticipantTalkState.Unknown,
                "The snapshot fallback respects the generation when an older provider replaces its participant list.");
        }

        private static void LastSeenNamesAreBounded()
        {
            var readouts = new UiParticipantReadouts();
            var population = new MultiplayerParticipant[256];
            for (var index = 0; index < population.Length; index++)
                population[index] = Player(new ParticipantId("first-" + index), "Name " + index);
            readouts.Observe(Roster(null, population), false);

            var newcomer = Player(new ParticipantId("newcomer"), "Newcomer");
            readouts.Observe(Roster(null, [newcomer, population[0]]), false);
            Require(readouts.Read(UiParticipants.For(population[0].Id)).Name == "Name 0",
                "Admission of a new participant protects the oldest name still in the current roster.");
            Require(readouts.Read(UiParticipants.For(population[1].Id)).State == UiParticipantTalkState.Unknown &&
                readouts.Read(UiParticipants.For(population[2].Id)).State == UiParticipantTalkState.Left,
                "The 257th name evicts the oldest departed entry and keeps other previously observed names.");

            for (var index = 0; index < population.Length; index++)
                population[index] = Player(new ParticipantId("new-" + index), "Replacement " + index);
            readouts.Observe(Roster(null, population), false);
            Require(readouts.Read(UiParticipants.For(newcomer.Id)).State == UiParticipantTalkState.Unknown,
                "A full disjoint roster fits without keeping names outside the 256-entry limit.");
            foreach (var participant in population)
                Require(readouts.Read(UiParticipants.For(participant.Id)).Name == participant.DisplayName,
                    "Every present participant survived cache eviction.");
        }

        private static void SteadyLookupAllocatesNothing()
        {
            var source = View(GuestId, out var control);
            control.Voice.Heard.Add(PlayerId);
            var remote = UiParticipants.For(PlayerId);
            var own = UiParticipants.For(GuestId);
            var readouts = new UiParticipantReadouts();
            var freshSnapshot = Roster(GuestId, [Player(HostId, "Host"), Player(PlayerId, "Player")]);
            readouts.Observe(control.Snapshot, false);
            for (var index = 0; index < 512; index++)
            {
                _ = source.Read(remote);
                _ = readouts.Read(own);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 20_000; index++)
            {
                readouts.Observe((index & 1) == 0 ? control.Snapshot : freshSnapshot, false);
                var heard = source.Read(remote);
                var self = readouts.Read(own);
                if (heard.State != UiParticipantTalkState.Talking || self.DisplayName != "Guest (you)")
                    throw new InvalidOperationException("The steady lookup must still resolve actual view state and the local label.");
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(allocated == 0, "Unchanged roster observation and participant lookup must allocate 0 bytes. Measured " + allocated + ".");
        }

        private static UiParticipantReadoutSource View(ParticipantId local, out ControlProbe control, bool hosting = false)
        {
            var remotes = new List<MultiplayerParticipant>(2);
            if (!local.Equals(HostId)) remotes.Add(Player(HostId, "Host"));
            if (!local.Equals(PlayerId)) remotes.Add(Player(PlayerId, "Player"));
            if (!local.Equals(GuestId)) remotes.Add(Player(GuestId, "Guest"));
            control = NewControl(Roster(local, remotes.ToArray()));
            control.Role = hosting ? InternalSessionRole.ListenHost : InternalSessionRole.Client;
            var source = new UiParticipantReadoutSource();
            source.Observe(control.Control);
            return source;
        }

        private static MultiplayerSessionSnapshot Roster(ParticipantId? local, MultiplayerParticipant[] remote,
            MultiplayerSessionState state = MultiplayerSessionState.Ready, MultiplayerSessionId? session = null)
        {
            var players = new List<MultiplayerParticipant>(remote);
            var sides = MultiplayerExecutionSide.Client;
            if (local is { } id)
            {
                var isHost = id.Equals(HostId);
                if (isHost) sides |= MultiplayerExecutionSide.Server;
                var name = isHost ? "Host" : id.Equals(GuestId) ? "Guest" : "Player";
                players.Add(new MultiplayerParticipant(id, name, true, true, isHost,
                    MultiplayerConnectionQuality.Unknown, null, default));
            }

            var host = players.Find(participant => participant.IsHost)?.Id;
            return new MultiplayerSessionSnapshot(session ?? Session, state, MultiplayerProcessKind.Interactive,
                sides, local, players, new NetworkTick(0), new SessionSeed(1), host, MultiplayerSessionEndReason.None);
        }

        private static MultiplayerParticipant Player(ParticipantId id, string name, bool connected = true) =>
            new MultiplayerParticipant(id, name, false, connected, id.Equals(HostId),
                MultiplayerConnectionQuality.Unknown, null, default);

        private static ControlProbe NewControl(MultiplayerSessionSnapshot snapshot, bool tracksGeneration = true)
        {
            var control = tracksGeneration
                ? DispatchProxy.Create<IRosterViewControl, ControlProbe>()
                : DispatchProxy.Create<IInternalMultiplayerControl, ControlProbe>();
            var probe = (ControlProbe)control;
            probe.Snapshot = snapshot;
            probe.Control = control;
            return probe;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal interface IRosterControl : IInternalMultiplayerControl, IInternalUiParticipantRoster { }
        internal interface IRosterViewControl : IInternalMultiplayerControl, IInternalUiParticipantRosterView { }

        public class ControlProbe : DispatchProxy
        {
            internal IInternalMultiplayerControl Control { get; set; } = null!;
            internal MultiplayerSessionSnapshot Snapshot { get; set; } = null!;
            internal InternalSessionRole Role { get; set; } = InternalSessionRole.Client;
            internal ulong RosterGeneration { get; set; } = 1;
            internal VoiceProbe Voice { get; } = new VoiceProbe();
            internal HashSet<ParticipantId> HostMuted { get; } = new HashSet<ParticipantId>();
            internal int HostMuteReads { get; private set; }

            protected override object? Invoke(MethodInfo? method, object?[]? arguments)
            {
                switch (method?.Name)
                {
                    case "get_SessionSnapshot": return Snapshot;
                    case "get_Role": return Role;
                    case "get_ParticipantListGeneration": return RosterGeneration;
                    case "get_CurrentRoster": return UiParticipantRoster.FromSnapshot(Snapshot, RosterGeneration);
                    case "get_Voice": return Voice;
                    case nameof(IInternalMultiplayerControl.IsServerMuted):
                        HostMuteReads++;
                        return HostMuted.Contains((ParticipantId)arguments![0]!);
                    default: throw new InvalidOperationException("The participant reader called a provider operation outside its read-only boundary.");
                }
            }
        }

        internal sealed class VoiceProbe : IInternalVoiceService
        {
            internal HashSet<ParticipantId> Heard { get; } = new HashSet<ParticipantId>();
            internal HashSet<ParticipantId> Mutes { get; } = new HashSet<ParticipantId>();
            internal bool MuteAll { get; set; }
            internal bool FailCopy { get; set; }

            public bool Enabled { get; set; } = true;
            public InternalVoiceTransmitState TransmitState { get; set; }
            public bool IsSpeaking(ParticipantId speaker) => Heard.Contains(speaker);
            public bool GetListenerMutes(ICollection<ParticipantId> into)
            {
                into.Clear();
                foreach (var participant in Mutes) into.Add(participant);
                if (FailCopy) throw new InvalidOperationException("Scripted provider failure.");
                return MuteAll;
            }

            public CancellationToken CaptureSessionToken => throw new NotSupportedException();
            public InternalVoiceTransmitMode Mode { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public float ActivationThresholdDb { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public float InputLevelDb => throw new NotSupportedException();
            public void SubmitCapture(float[] samples, int count, int sampleRate) => throw new NotSupportedException();
            public void SetTransmitting(bool transmitting) => throw new NotSupportedException();
            public IVoicePlaybackStream GetPlaybackStream(ParticipantId speaker) => throw new NotSupportedException();
            public bool TryGetPlaybackStream(ParticipantId speaker, out IVoicePlaybackStream? stream) => throw new NotSupportedException();
            public void SetListenerMutes(IReadOnlyCollection<ParticipantId> muted, bool muteAll = false) => throw new NotSupportedException();
            public InternalVoiceStatistics GetStatistics() => throw new NotSupportedException();
        }
    }
}
