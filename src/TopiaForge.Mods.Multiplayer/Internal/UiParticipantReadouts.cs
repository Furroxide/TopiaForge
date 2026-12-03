using System;
using System.Collections.Generic;

namespace TopiaForge.Mods.Internal
{
    /// <summary>One participant's display information on the observing process.</summary>
    internal readonly struct UiParticipantReadout
    {
        internal UiParticipantReadout(string name, string displayName, bool isLocal, UiParticipantTalkState state, string? stateLabel)
        {
            Name = name;
            DisplayName = displayName;
            IsLocal = isLocal;
            State = state;
            StateLabel = stateLabel;
        }

        internal string Name { get; }
        internal string DisplayName { get; }
        internal bool IsLocal { get; }
        internal UiParticipantTalkState State { get; }

        // Unknown has its own display name. Consumers use that name alongside its Unknown glyph.
        internal string? StateLabel { get; }
    }

    /// <summary>Voice facts measured by this viewer. Readouts authorize host-mute queries before calling here.</summary>
    internal interface IUiParticipantVoice
    {
        bool IsHostMuted(ParticipantId participant);
        bool IsMutedByYou(ParticipantId participant);
        bool IsHeard(ParticipantId participant);
        bool VoiceOff { get; }
        bool IsTransmitting { get; }
    }

    /// <summary>Observes one viewer's roster and resolves participant nodes on that process.</summary>
    internal sealed class UiParticipantReadouts
    {
        private const int NameCapacity = 256;
        private const string UnknownName = "Unknown player";
        internal static readonly UiParticipantReadout Unknown = new UiParticipantReadout(
            UnknownName, UnknownName, false, UiParticipantTalkState.Unknown, null);

        private readonly Dictionary<string, LinkedListNode<Entry>> names =
            new Dictionary<string, LinkedListNode<Entry>>(NameCapacity, StringComparer.Ordinal);
        private readonly LinkedList<Entry> recent = new LinkedList<Entry>();
        private UiParticipantRoster roster;
        private bool hosting;
        private bool retainsDeparted = true;

        internal void Observe(MultiplayerSessionSnapshot? snapshot, bool hosting, ulong generation = 0,
            bool retainDeparted = true) => ObserveRoster(UiParticipantRoster.FromSnapshot(snapshot, generation), hosting, retainDeparted);

        internal void ObserveRoster(UiParticipantRoster next, bool hosting, bool retainDeparted = true)
        {
            this.hosting = hosting;
            var participants = next.Participants;
            var sameSession = next.Id.Equals(roster.Id) && next.Generation == roster.Generation;
            if (sameSession && next.State == roster.State &&
                ReferenceEquals(participants, roster.Participants) && retainsDeparted == retainDeparted) return;

            if (participants == null || next.State == MultiplayerSessionState.Ended || !sameSession)
            {
                names.Clear();
                recent.Clear();
            }

            roster = next;
            retainsDeparted = retainDeparted;
            if (participants == null || next.State == MultiplayerSessionState.Ended) return;

            // Move all still-listed names ahead of any eviction. The untouched prefix now holds only last-seen names.
            var untouched = names.Count;
            for (var index = 0; index < participants.Count; index++)
            {
                var participant = participants[index];
                if (!names.TryGetValue(participant.Id.Value, out var entry)) continue;
                entry.Value.Observe(participant);
                recent.Remove(entry);
                recent.AddLast(entry);
                untouched--;
            }

            var oldest = recent.First;
            for (var index = 0; index < untouched; index++)
            {
                if (retainDeparted)
                {
                    oldest!.Value.Depart();
                    oldest = oldest.Next;
                }
                else
                {
                    EvictOldest();
                }
            }

            for (var index = 0; index < participants.Count; index++)
            {
                var participant = participants[index];
                if (names.ContainsKey(participant.Id.Value)) continue;
                if (names.Count == NameCapacity) EvictOldest();
                names.Add(participant.Id.Value, recent.AddLast(new Entry(participant)));
            }
        }

        internal UiParticipantReadout Read(UiParticipant node, IUiParticipantVoice? voice = null)
        {
            if (!names.TryGetValue(node.Participant, out var name)) return Unknown;
            var entry = name.Value;
            var participant = entry.Participant;
            var local = participant?.IsLocal == true;
            var displayName = node.Style == UiParticipantStyle.Chip ? entry.LocalChipName ?? entry.Name : entry.Name;
            var state = participant == null || !participant.IsConnected
                ? UiParticipantTalkState.Left
                : node.ShowTalkState ? ReadTalkState(participant, voice) : UiParticipantTalkState.Idle;
            var label = state switch
            {
                UiParticipantTalkState.Left => "Left",
                UiParticipantTalkState.MutedByHost => "Muted by host",
                UiParticipantTalkState.MutedByYou => "Muted",
                UiParticipantTalkState.VoiceOff => "Voice off",
                UiParticipantTalkState.Talking => "Talking",
                UiParticipantTalkState.Idle when node.ShowTalkState && node.Style == UiParticipantStyle.Row => "Idle",
                _ => null
            };
            return new UiParticipantReadout(entry.Name, displayName, local, state, label);
        }

        private UiParticipantTalkState ReadTalkState(MultiplayerParticipant participant, IUiParticipantVoice? voice)
        {
            var local = participant.IsLocal;
            if (voice != null && (hosting || local) && voice.IsHostMuted(participant.Id))
                return UiParticipantTalkState.MutedByHost;
            if (!local && voice?.IsMutedByYou(participant.Id) == true)
                return UiParticipantTalkState.MutedByYou;
            if (local && (voice == null || voice.VoiceOff))
                return UiParticipantTalkState.VoiceOff;
            if (voice != null && (local ? voice.IsTransmitting : voice.IsHeard(participant.Id)))
                return UiParticipantTalkState.Talking;
            return UiParticipantTalkState.Idle;
        }

        private void EvictOldest()
        {
            names.Remove(recent.First!.Value.Id.Value);
            recent.RemoveFirst();
        }

        private sealed class Entry
        {
            internal Entry(MultiplayerParticipant participant)
            {
                Id = participant.Id;
                Observe(participant);
            }

            internal ParticipantId Id { get; }
            internal MultiplayerParticipant? Participant { get; private set; }
            internal string Name { get; private set; } = string.Empty;
            internal string? LocalChipName { get; private set; }

            internal void Observe(MultiplayerParticipant participant)
            {
                if (!string.Equals(Participant?.DisplayName, participant.DisplayName, StringComparison.Ordinal))
                {
                    Name = UiParticipants.PlainName(participant.DisplayName, MultiplayerParticipant.MaximumDisplayNameLength);
                    LocalChipName = null;
                }

                LocalChipName = participant.IsLocal ? LocalChipName ?? Name + " (you)" : null;
                Participant = participant;
            }

            internal void Depart()
            {
                Participant = null;
                LocalChipName = null;
            }
        }
    }
}
