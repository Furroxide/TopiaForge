using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    // One recipient's complete authenticated name-tag projection, including its retired lease watermark.
    internal sealed class ReceivedWorldNametags
    {
        internal static readonly ReceivedWorldNametags Empty = new ReceivedWorldNametags();
        private readonly MultiplayerSessionId session;
        private readonly WorldNametagParticipant viewer;
        private readonly string? world;
        private readonly ulong generation;
        private readonly ulong highWater;
        private readonly Entry[] entries = Array.Empty<Entry>();

        private ReceivedWorldNametags() { }

        private ReceivedWorldNametags(MultiplayerSessionSnapshot roster, MultiplayerParticipant targetViewer,
            string? world, ulong generation, ulong highWater, Entry[] entries)
        {
            session = roster.Id; viewer = new WorldNametagParticipant(targetViewer); this.world = world;
            this.generation = generation; this.highWater = highWater; this.entries = entries;
        }

        internal bool TryStage(ViewSnapshot snapshot, MultiplayerSessionSnapshot? roster, MultiplayerPlayers? players,
            bool supportsNametags, out ReceivedWorldNametags staged)
        {
            staged = this;
            if (roster?.LocalParticipantId is not { } local ||
                !roster.TryGetParticipant(local, out var localPlayer) || !roster.Id.IsValid)
            {
                staged = Empty;
                return snapshot.Nametags.Length == 0;
            }

            var sameViewer = session.Equals(roster.Id) && viewer.Matches(localPlayer!);
            if (snapshot.Nametags.Length == 0)
            {
                staged = !sameViewer ? Empty : entries.Length == 0 ? this :
                    new ReceivedWorldNametags(roster, localPlayer!, world, generation, highWater, Array.Empty<Entry>());
                return true;
            }

            if (!supportsNametags || players == null || snapshot.World.Length == 0 ||
                snapshot.ArrivalRoster is not { } arrival || !arrival.Id.Equals(roster.Id) ||
                !arrival.TryGetParticipant(local, out var originalViewer) ||
                !new WorldNametagParticipant(originalViewer!).Matches(localPlayer!)) return false;
            var scope = snapshot.Nametags[0].Envelope.Generation;
            if (sameViewer && (scope < generation || scope == generation && snapshot.World != world)) return false;
            var sameScope = sameViewer && scope == generation;
            var prior = sameScope ? entries : Array.Empty<Entry>();
            var oldMark = sameScope ? highWater : 0;
            var newMark = oldMark;
            var next = new List<Entry>(snapshot.Nametags.Length);
            var previous = 0;
            UiWireEnvelope? authenticated = null;
            UiThemeDescriptor? palette = null;
            foreach (var record in snapshot.Nametags)
            {
                if (record.Envelope.Generation != scope) return false;
                if (!UiPresentationTheme.SameEnvelope(authenticated, record.Envelope))
                {
                    if (!players.AuthenticateUiTheme(record.Envelope, null, out var theme)) return false;
                    authenticated = record.Envelope;
                    palette = authenticated.ThemeId == null ? UiThemePackParser.Default : UiPresentationTheme.ViewerTheme(theme);
                }

                while (previous < prior.Length && prior[previous].Record.Id < record.Id) previous++;
                if (previous < prior.Length && prior[previous].Record.Id == record.Id)
                {
                    var known = prior[previous];
                    if (!record.Continues(known.Record)) return false;
                    if (!record.Removed) next.Add(known.Retain(record));
                }
                else if (record.Id > oldMark && !record.Removed)
                {
                    if (!Entry.TryCreate(arrival, record, palette, out var entry)) return false;
                    next.Add(entry);
                }
                newMark = Math.Max(newMark, record.Id);
            }

            staged = new ReceivedWorldNametags(roster, localPlayer!, snapshot.World, scope, newMark, next.ToArray());
            return true;
        }

        internal WorldNametagState Read(MultiplayerSessionId active, string activeWorld,
            MultiplayerParticipant currentViewer, MultiplayerParticipant currentTarget)
        {
            if (world != activeWorld || !session.Equals(active) || !viewer.Matches(currentViewer)) return default;
            var decoration = default(WorldNametagState);
            for (var index = entries.Length - 1; index >= 0; index--)
            {
                var entry = entries[index];
                if (entry.Record.Decoration == null)
                {
                    if (entry.Hides(currentTarget)) return WorldNametagState.Hidden;
                }
                else if (decoration.Decoration == null && entry.Target.Matches(currentTarget))
                    decoration = new WorldNametagState(false, entry.Record.Decoration, entry.Identity);
            }
            return decoration;
        }

        private readonly struct Entry
        {
            internal readonly WorldNametagRecord Record;
            private readonly WorldNametagParticipant[]? targets;
            internal readonly WorldNametagParticipant Target;
            internal readonly UiIdentityEntry? Identity;

            private Entry(WorldNametagRecord record, WorldNametagParticipant[]? targets, WorldNametagParticipant target,
                UiIdentityEntry? identity)
            { Record = record; this.targets = targets; Target = target; Identity = identity; }

            internal static bool TryCreate(MultiplayerSessionSnapshot roster, WorldNametagRecord record,
                UiThemeDescriptor? palette, out Entry entry)
            {
                entry = default;
                if (record.Decoration is { } decoration)
                {
                    if (!Capture(roster, record.Target, out var target)) return false;
                    entry = new Entry(record, null, target,
                        palette == null ? null : UiIdentityPresentation.Resolve(decoration.Identity, palette));
                    return true;
                }

                WorldNametagParticipant[]? participants = null;
                if (record.Targets != null)
                {
                    participants = new WorldNametagParticipant[record.Targets.Length];
                    for (var index = 0; index < participants.Length; index++)
                        if (!Capture(roster, record.Targets[index], out participants[index])) return false;
                }
                entry = new Entry(record, participants, default, null);
                return true;
            }

            internal Entry Retain(WorldNametagRecord current)
            {
                if (targets == null || current.Targets!.Length == targets.Length) return this;
                var selected = new WorldNametagParticipant[current.Targets.Length];
                for (var index = 0; index < selected.Length; index++)
                    foreach (var target in targets)
                        if (target.Id.Equals(current.Targets[index])) { selected[index] = target; break; }
                return new Entry(current, selected, default, null);
            }

            internal bool Hides(MultiplayerParticipant participant)
            {
                if (targets == null) return true;
                foreach (var target in targets) if (target.Matches(participant)) return true;
                return false;
            }

            private static bool Capture(MultiplayerSessionSnapshot roster, ParticipantId id, out WorldNametagParticipant target)
            {
                target = default;
                if (!roster.TryGetParticipant(id, out var player) || !player!.IsConnected && !player.IsLocal) return false;
                target = new WorldNametagParticipant(player);
                return true;
            }
        }
    }
}
