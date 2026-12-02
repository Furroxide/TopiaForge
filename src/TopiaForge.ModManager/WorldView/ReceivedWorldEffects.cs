using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>Tracks an authenticated viewer's effect projection across complete snapshots and relinks.</summary>
    internal sealed class ReceivedWorldEffects
    {
        private readonly Dictionary<string, ulong> seen = new Dictionary<string, ulong>(StringComparer.Ordinal);
        private SortedDictionary<ulong, WorldViewEffectRecord> held = new SortedDictionary<ulong, WorldViewEffectRecord>();
        private MultiplayerSessionId session;
        private ulong generation;
        private string? world;

        internal bool CanAccept(MultiplayerSessionId admittedSession, ViewSnapshot snapshot, Func<UiWireEnvelope, bool> authenticate)
        {
            if (snapshot.Effects.Length == 0) return true;
            if (!admittedSession.IsValid || snapshot.World.Length == 0 ||
                snapshot.Effects.Length > UiScreenEffects.MaximumLeases) return false;
            var scope = snapshot.Effects[0].Envelope?.Generation ?? 0UL;
            if (scope == 0 || session.Equals(admittedSession) && (scope < generation ||
                scope == generation && world != snapshot.World)) return false;

            UiWireEnvelope? checkedOwner = null;
            ulong previousId = 0;
            var sameScope = session.Equals(admittedSession) && scope == generation;
            foreach (var record in snapshot.Effects)
            {
                var owner = record.Envelope;
                if (owner == null || record.Effect == null || owner.ThemeId != null || owner.Generation != scope ||
                    record.LeaseId <= previousId) return false;
                if (!ReferenceEquals(checkedOwner, owner) && !authenticate(owner)) return false;
                if (sameScope && held.TryGetValue(record.LeaseId, out var prior) && !prior.SameLease(record)) return false;
                checkedOwner = owner;
                previousId = record.LeaseId;
            }
            return true;
        }

        internal void Accept(MultiplayerSessionId admittedSession, ViewSnapshot snapshot, UiScreenEffects? viewer, long now)
        {
            if (!session.Equals(admittedSession) ||
                snapshot.Effects.Length != 0 && generation != snapshot.Effects[0].Envelope.Generation)
            {
                session = admittedSession;
                generation = snapshot.Effects.Length == 0 ? 0 : snapshot.Effects[0].Envelope.Generation;
                world = snapshot.Effects.Length == 0 ? null : snapshot.World;
                held.Clear();
                seen.Clear();
                viewer?.Reset(now);
            }
            if (snapshot.Effects.Length == 0 && held.Count == 0) return;

            var next = new SortedDictionary<ulong, WorldViewEffectRecord>();
            foreach (var record in snapshot.Effects)
                if (!record.Removed && (held.ContainsKey(record.LeaseId) || !AlreadyObserved(record)))
                    next.Add(record.LeaseId, record);

            if (viewer != null)
            {
                foreach (var prior in held)
                    if (!next.ContainsKey(prior.Key)) viewer.Remove(prior.Key, now);
                foreach (var entry in next)
                    if (entry.Value.Effect.Kind != UiScreenEffectKind.Flash || !held.ContainsKey(entry.Key))
                        viewer.TryAdd(entry.Key, entry.Value.Effect, now);
            }
            // Update the marks only after evaluating every row against the previously committed projection.
            foreach (var record in snapshot.Effects)
            {
                var owner = record.Envelope.OwnerPackageId;
                if (!seen.TryGetValue(owner, out var mark) || record.LeaseId > mark) seen[owner] = record.LeaseId;
            }
            held = next;
        }

        internal void ApplyPersistent(UiScreenEffects viewer, long now)
        {
            foreach (var entry in held)
                if (entry.Value.Effect.Kind != UiScreenEffectKind.Flash)
                    viewer.TryAdd(entry.Key, entry.Value.Effect, now);
        }

        private bool AlreadyObserved(WorldViewEffectRecord record) =>
            seen.TryGetValue(record.Envelope.OwnerPackageId, out var mark) && record.LeaseId <= mark;
    }
}
