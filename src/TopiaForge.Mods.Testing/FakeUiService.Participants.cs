using System;
using System.Collections.Generic;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService
    {
        private FakeParticipantState? participantState;
        private FakeParticipantState ParticipantState => participantState ??= new FakeParticipantState();

        /// <summary>Adds or updates this viewer's roster entry for a participant.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void SetParticipant(ParticipantId participant, string displayName, bool isLocal = false, bool isHost = false)
        {
            gameThread.AssertCurrent();
            ParticipantState.SetParticipant(participant, displayName, isLocal, isHost);
        }

        /// <summary>Sets whether this viewer hears the participant, or is transmitting for its own entry.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void SetHeard(ParticipantId participant, bool heard)
        {
            gameThread.AssertCurrent();
            var state = ParticipantState;
            state.SetFlag(state.Heard, participant, heard);
        }

        /// <summary>Sets a participant's mute on this viewer.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void SetMutedByYou(ParticipantId participant, bool muted)
        {
            gameThread.AssertCurrent();
            var state = ParticipantState;
            state.SetFlag(state.MutedByYou, participant, muted);
        }

        /// <summary>Sets a host mute, which the host and the muted participant can observe.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void SetMutedByHost(ParticipantId participant, bool muted)
        {
            gameThread.AssertCurrent();
            var state = ParticipantState;
            state.SetFlag(state.MutedByHost, participant, muted);
        }

        /// <summary>Sets whether this viewer's voice service is off.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void SetVoiceOff(bool off)
        {
            gameThread.AssertCurrent();
            ParticipantState.VoiceOff = off;
        }

        /// <summary>Removes a participant from the current roster while preserving its last name.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void RemoveParticipant(ParticipantId participant)
        {
            gameThread.AssertCurrent();
            ParticipantState.RemoveParticipant(participant);
        }

        internal UiParticipantReadout ReadParticipant(UiParticipant node)
        {
            var state = ParticipantState;
            return state.Readouts.Read(node, state);
        }

        private sealed class FakeParticipantState : IUiParticipantVoice
        {
            private static readonly MultiplayerSessionId RosterId = new MultiplayerSessionId("fake-ui-roster");
            private readonly Dictionary<ParticipantId, MultiplayerParticipant> current =
                new Dictionary<ParticipantId, MultiplayerParticipant>();
            private ParticipantId? local;
            private ParticipantId? host;

            internal readonly UiParticipantReadouts Readouts = new UiParticipantReadouts();
            internal readonly HashSet<ParticipantId> Heard = new HashSet<ParticipantId>();
            internal readonly HashSet<ParticipantId> MutedByYou = new HashSet<ParticipantId>();
            internal readonly HashSet<ParticipantId> MutedByHost = new HashSet<ParticipantId>();
            public bool VoiceOff { get; set; }
            public bool IsTransmitting => local is { } id && Heard.Contains(id);
            public bool IsHostMuted(ParticipantId participant) => MutedByHost.Contains(participant);
            public bool IsMutedByYou(ParticipantId participant) => MutedByYou.Contains(participant);
            public bool IsHeard(ParticipantId participant) => Heard.Contains(participant);

            internal void SetParticipant(ParticipantId participant, string name, bool isLocal, bool isHost)
            {
                if (isLocal && local is { } currentLocal && !currentLocal.Equals(participant))
                    throw new ArgumentException("The fake roster already has a local participant.", nameof(participant));
                if (isHost && host is { } currentHost && !currentHost.Equals(participant))
                    throw new ArgumentException("The fake roster already has a host.", nameof(participant));
                if (current.Count == MultiplayerSessionSnapshot.MaximumParticipantCount && !current.ContainsKey(participant))
                    throw new ArgumentException("The fake roster is full.", nameof(participant));

                var entry = new MultiplayerParticipant(participant, name, isLocal, true, isHost,
                    MultiplayerConnectionQuality.Unknown, null, default);
                current[participant] = entry;
                if (isLocal || local?.Equals(participant) == true) local = isLocal ? participant : (ParticipantId?)null;
                if (isHost || host?.Equals(participant) == true) host = isHost ? participant : (ParticipantId?)null;
                Publish();
            }

            internal void RemoveParticipant(ParticipantId participant)
            {
                Check(participant);
                if (!current.Remove(participant)) return;
                if (local?.Equals(participant) == true) local = null;
                if (host?.Equals(participant) == true) host = null;
                Heard.Remove(participant);
                MutedByYou.Remove(participant);
                MutedByHost.Remove(participant);
                Publish();
            }

            internal void SetFlag(HashSet<ParticipantId> set, ParticipantId participant, bool value)
            {
                Check(participant);
                if (!current.ContainsKey(participant)) return;
                if (value) set.Add(participant);
                else set.Remove(participant);
            }

            private static void Check(ParticipantId participant)
            {
                if (!participant.IsValid) throw new ArgumentException("A valid participant is required.", nameof(participant));
            }

            private void Publish()
            {
                var participants = new MultiplayerParticipant[current.Count];
                current.Values.CopyTo(participants, 0);
                var hosting = local is { } viewer && host is { } sessionHost && viewer.Equals(sessionHost);
                var sides = hosting ? MultiplayerExecutionSide.Client | MultiplayerExecutionSide.Server : MultiplayerExecutionSide.Client;
                Readouts.Observe(new MultiplayerSessionSnapshot(RosterId, MultiplayerSessionState.Ready,
                    MultiplayerProcessKind.Interactive, sides, local, participants, default, default,
                    host, MultiplayerSessionEndReason.None), hosting);
            }
        }
    }
}
