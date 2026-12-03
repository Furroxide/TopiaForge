using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal readonly struct WorldNametagParticipant
    {
        internal WorldNametagParticipant(MultiplayerParticipant player)
        { Id = player.Id; Key = player.PlayerKey; Lifetime = player.LifetimeId; }

        internal ParticipantId Id { get; }
        private MultiplayerPlayerKey Key { get; }
        private Guid Lifetime { get; }

        internal bool Matches(MultiplayerParticipant player) =>
            (player.IsConnected || player.IsLocal) && Id.Equals(player.Id) &&
            Key.Equals(player.PlayerKey) && Lifetime == player.LifetimeId;

        internal bool Current(MultiplayerSessionSnapshot roster) =>
            roster.TryGetParticipant(Id, out var player) && Matches(player!);
    }

    internal readonly struct WorldNametagState
    {
        internal static readonly WorldNametagState Hidden = new WorldNametagState(true, null, null);

        internal WorldNametagState(bool hiddenByLease, NametagDecoration? decoration, UiIdentityEntry? identity)
        { HiddenByLease = hiddenByLease; Decoration = decoration; Identity = identity; }

        internal bool HiddenByLease { get; }
        internal NametagDecoration? Decoration { get; }
        // With a non-null Decoration.Identity, null here is the shared neutral question-mark treatment.
        internal UiIdentityEntry? Identity { get; }
    }

    internal sealed class WorldNametagLeases : IDisposable
    {
        private readonly Dictionary<ParticipantId, Viewer> viewers = new Dictionary<ParticipantId, Viewer>();
        private readonly Dictionary<ulong, Lease> leases = new Dictionary<ulong, Lease>();
        private readonly List<ParticipantId> departures = new List<ParticipantId>();
        private MultiplayerSessionSnapshot? seenRoster;
        private ulong seenChannel;
        private ulong nextId;
        private ulong revision;
        private bool disposed;

        internal ulong Generation { get; set; }

        internal bool AtLimit(MultiplayerParticipant player, ulong link, bool decoration) =>
            Find(player, link)?.List(decoration).Count >= NametagLimits.MaximumLeasesPerViewer;

        internal ulong RevisionFor(MultiplayerParticipant player, ulong link) => Find(player, link)?.Revision ?? 0;

        private Viewer? Find(MultiplayerParticipant player, ulong link) =>
            viewers.TryGetValue(player.Id, out var viewer) && viewer.Player.Matches(player) && viewer.Link == link ? viewer : null;

        internal OperationResult<IViewLease> Add(IModLifetime scope, MultiplayerParticipant[] audience, ulong[] links,
            List<WorldNametagParticipant>? targets, WorldNametagParticipant target, NametagDecoration? decoration,
            UiIdentityEntry? identity, UiWireEnvelope? envelope)
        {
            var lease = new Lease(this, checked(++nextId), targets, target, decoration, identity, envelope);
            try { lease.Tracking = scope.Track(lease); }
            catch (ObjectDisposedException) when (scope.IsStopping) { lease.Dispose(); }
            if (disposed || scope.IsStopping || lease.Retired)
            {
                lease.Dispose();
                return OperationResult<IViewLease>.Failure(ModErrorCode.Cancelled, "The name-tag scope or world is stopping.");
            }

            for (var index = 0; index < audience.Length; index++)
            {
                var player = audience[index];
                if (!viewers.TryGetValue(player.Id, out var viewer))
                    viewers.Add(player.Id, viewer = new Viewer(player, links[index]));
                viewer.List(decoration != null).Add(lease);
                viewer.Revision = checked(++revision);
                lease.Audience.Add(viewer);
            }
            leases.Add(lease.Id, lease);
            return OperationResult<IViewLease>.Success(lease);
        }

        internal void Refresh(MultiplayerSessionSnapshot roster, IInternalSystemChannel? channel)
        {
            var channelGeneration = channel?.Generation ?? 0;
            if (ReferenceEquals(seenRoster, roster) && seenChannel == channelGeneration) return;
            seenRoster = roster;
            seenChannel = channelGeneration;
            foreach (var entry in viewers)
                if (!entry.Value.Player.Current(roster) ||
                    entry.Value.Link != 0 && channel?.GetGeneration(entry.Key) != entry.Value.Link)
                    departures.Add(entry.Key);
            foreach (var id in departures)
            {
                var viewer = viewers[id];
                Retire(viewer, viewer.Hides);
                Retire(viewer, viewer.Decorations);
                viewers.Remove(id);
            }
            departures.Clear();

            foreach (var lease in leases.Values)
            {
                if (!lease.DropDepartedTargets(roster)) continue;
                foreach (var viewer in lease.Audience) viewer.Revision = checked(++revision);
            }
        }

        internal WorldNametagRecord[] Derive(MultiplayerParticipant player, ulong link)
        {
            var viewer = Find(player, link);
            if (viewer == null) return Array.Empty<WorldNametagRecord>();
            var result = new List<WorldNametagRecord>(viewer.Hides.Count + viewer.Decorations.Count);
            foreach (var lease in viewer.Hides)
            {
                if (lease.Envelope == null) continue;
                ParticipantId[]? targets = null;
                if (lease.Targets != null)
                {
                    targets = new ParticipantId[lease.Targets.Count];
                    for (var index = 0; index < targets.Length; index++) targets[index] = lease.Targets[index].Id;
                }
                result.Add(new WorldNametagRecord(lease.Envelope, lease.Id, targets));
            }
            foreach (var lease in viewer.Decorations)
                if (lease.TargetAvailable && lease.Envelope is { } envelope)
                    result.Add(new WorldNametagRecord(envelope, lease.Id, lease.Target.Id, lease.Decoration!));
            result.Sort(static (left, right) => left.Id.CompareTo(right.Id));
            return result.ToArray();
        }

        internal WorldNametagState Read(MultiplayerParticipant viewer, MultiplayerParticipant target)
        {
            var local = Find(viewer, 0);
            if (local == null) return default;
            foreach (var lease in local.Hides)
            {
                if (lease.Targets == null) return WorldNametagState.Hidden;
                foreach (var candidate in lease.Targets)
                    if (candidate.Matches(target)) return WorldNametagState.Hidden;
            }
            for (var index = local.Decorations.Count - 1; index >= 0; index--)
            {
                var lease = local.Decorations[index];
                if (lease.TargetAvailable && lease.Target.Matches(target))
                    return new WorldNametagState(false, lease.Decoration, lease.Identity);
            }
            return default;
        }

        private static void Retire(Viewer viewer, List<Lease> entries)
        {
            while (entries.Count != 0)
            {
                var lease = entries[entries.Count - 1];
                entries.RemoveAt(entries.Count - 1);
                lease.Audience.Remove(viewer);
                if (lease.Audience.Count == 0) lease.Dispose();
            }
        }

        private void Remove(Lease lease)
        {
            leases.Remove(lease.Id);
            foreach (var viewer in lease.Audience)
            {
                viewer.List(lease.Decoration != null).Remove(lease);
                if (viewer.Hides.Count == 0 && viewer.Decorations.Count == 0) viewers.Remove(viewer.Player.Id);
                else viewer.Revision = checked(++revision);
            }
            lease.Audience.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            var retiring = new List<Lease>(leases.Values);
            List<Exception>? failures = null;
            foreach (var lease in retiring)
            {
                try { lease.Dispose(); }
                catch (Exception error) { (failures ??= new List<Exception>()).Add(error); }
            }
            seenRoster = null;
            if (failures != null) throw new AggregateException(failures);
        }

        private sealed class Viewer
        {
            internal Viewer(MultiplayerParticipant player, ulong link)
            { Player = new WorldNametagParticipant(player); Link = link; }

            internal readonly WorldNametagParticipant Player;
            internal readonly ulong Link;
            internal readonly List<Lease> Hides = new List<Lease>();
            internal readonly List<Lease> Decorations = new List<Lease>();
            internal ulong Revision;
            internal List<Lease> List(bool decoration) => decoration ? Decorations : Hides;
        }

        private sealed class Lease : IViewLease
        {
            internal Lease(WorldNametagLeases owner, ulong id, List<WorldNametagParticipant>? targets,
                WorldNametagParticipant target, NametagDecoration? decoration, UiIdentityEntry? identity, UiWireEnvelope? envelope)
            { this.owner = owner; Id = id; Targets = targets; Target = target; Decoration = decoration; Identity = identity; Envelope = envelope; }

            private readonly WorldNametagLeases owner;
            internal readonly ulong Id;
            internal readonly List<WorldNametagParticipant>? Targets;
            internal readonly WorldNametagParticipant Target;
            internal readonly NametagDecoration? Decoration;
            internal readonly UiIdentityEntry? Identity;
            internal readonly UiWireEnvelope? Envelope;
            internal readonly List<Viewer> Audience = new List<Viewer>();
            internal bool TargetAvailable = true;
            internal bool Retired;
            internal IDisposable? Tracking;
            public bool IsActive => !Retired && Audience.Count != 0;

            internal bool DropDepartedTargets(MultiplayerSessionSnapshot roster)
            {
                if (Decoration != null)
                {
                    if (!TargetAvailable || Target.Current(roster)) return false;
                    TargetAvailable = false;
                    return true;
                }
                if (Targets == null) return false;
                var before = Targets.Count;
                for (var index = Targets.Count - 1; index >= 0; index--)
                    if (!Targets[index].Current(roster)) Targets.RemoveAt(index);
                return Targets.Count != before;
            }

            public void Dispose()
            {
                UnityMainThreadGuard.AssertCurrent();
                if (!Retired)
                {
                    Retired = true;
                    owner.Remove(this);
                }
                var tracking = Tracking;
                Tracking = null;
                tracking?.Dispose();
            }
        }
    }

    internal sealed partial class WorldViewLeases
    {
        internal WorldNametagLeases Nametags { get; } = new WorldNametagLeases();
    }
}
