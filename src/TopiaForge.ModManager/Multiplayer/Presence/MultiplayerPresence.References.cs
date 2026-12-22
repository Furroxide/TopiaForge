using System;
using System.Security.Cryptography;
using System.Text;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class MultiplayerPresence
    {
        // Session, participant and host-scoped key name a player lifetime, never an engine instance or avatar index.
        private static InternalNetRef Reference(MultiplayerSessionSnapshot snapshot, MultiplayerParticipant player)
        {
            var text = snapshot.Id.Value + "\n" + player.Id.Value + "\n" + player.PlayerKey.Value;
            using var hash = SHA256.Create();
            var bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(text));
            return new InternalNetRef(InternalNetRefKind.Player, BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant());
        }
        private bool Current(MultiplayerParticipant player)
        {
            return Realm != NetRealm.Offline && player.IsConnected && reconciled != null
                && control != null && reconciled.Id.Equals(control.SessionSnapshot.Id)
                && peersById.TryGetValue(player.Id, out var peer) && peer.IsConnected && !peer.Removed
                && peer.PlayerKey.Equals(player.PlayerKey);
        }
        internal bool TryCreatePlayerRef(IEntity entity, out InternalNetRef reference)
        {
            reference = default;
            if (entity == null || !entity.IsAlive || control == null) return false;
            var snapshot = control.SessionSnapshot;
            foreach (var player in snapshot.Participants)
                if (Current(player) && TryGetAvatar(player.Id, out var avatar) && ReferenceEquals(entity, avatar))
                { reference = Reference(snapshot, player); return true; }
            return false;
        }
        internal bool TryResolvePlayerRef(InternalNetRef reference, out IEntity? entity)
        {
            entity = null;
            if (reference.Kind != InternalNetRefKind.Player || control == null) return false;
            var snapshot = control.SessionSnapshot;
            foreach (var player in snapshot.Participants)
                if (Current(player) && Reference(snapshot, player).Equals(reference))
                    return TryGetAvatar(player.Id, out entity) && entity?.IsAlive == true;
            return false;
        }
        // Capture the fallback name's admitted participant when a host view is authored, not while labels draw.
        internal bool TryGetViewPlayerParticipant(IEntity entity, out ParticipantId participant, out MultiplayerPlayerKey key)
        {
            participant = default; key = default;
            if (control == null || !entity.IsAlive) return false;
            var snapshot = control.SessionSnapshot;
            for (var index = 0; index < snapshot.Participants.Count; index++)
            {
                var player = snapshot.Participants[index];
                if (!Current(player) || !TryGetAvatar(player.Id, out var current) || !ReferenceEquals(current, entity)) continue;
                participant = player.Id; key = player.PlayerKey; return true;
            }
            return false;
        }

        // Presentation reads compare a supplied root. They never ask LocalPlayerEntity to fill its registry cache.
        internal bool MatchesViewPlayer(MultiplayerParticipant player, IEntity candidate, string world,
            Func<IEntity, IEntity, bool>? matches)
        {
            if (!candidate.IsAlive || string.IsNullOrEmpty(world) || RunningWorld?.Invoke() != world || !Current(player)
                || !peersById.TryGetValue(player.Id, out var peer) || peer.PresentationLifetime != player.LifetimeId) return false;
            if (peer.IsLocal) return Backend.IsLocalPlayerEntity(candidate);
            if (peer.Avatar?.IsAlive != true || peer.AvatarWorld != world || peer.AvatarSceneVersion != (SceneVersion?.Invoke() ?? 0)
                || Realm == NetRealm.ListenHost && !Host.IsCurrentWorld) return false;
            var current = peer.Avatar.Entity;
            return ReferenceEquals(current, candidate) || matches?.Invoke(current, candidate) == true;
        }

        internal bool IsCurrentViewAvatar(IEntity entity, string world)
        {
            if (string.IsNullOrEmpty(world) || RunningWorld?.Invoke() != world || !TryCreatePlayerRef(entity, out _)) return false;
            // Existing avatars were created from validated presence. A replacement stream invalidates gameplay
            // pose/index/activity, while an owned view hold may resume on this exact live root after participant
            // admission returns. Its session/key, world and scene affinity remain mandatory.
            foreach (var peer in peers)
                if (!peer.IsLocal && peer.Avatar?.IsAlive == true && ReferenceEquals(peer.Avatar.Entity, entity))
                    return peer.AvatarWorld == world && peer.AvatarSceneVersion == (SceneVersion?.Invoke() ?? 0)
                        && (Realm != NetRealm.ListenHost || Host.IsCurrentWorld);
            return false;
        }
        // True while presence still holds this root for a remote player (the given one, when it is known): connected,
        // or inside the reconnect grace. A player who left or whose avatar was replaced no longer owns it.
        internal bool IsRetainedAvatar(IEntity entity, ParticipantId? participant = null)
        {
            foreach (var peer in peers)
                if (!peer.IsLocal && !peer.Removed && peer.Avatar?.IsAlive == true && ReferenceEquals(peer.Avatar.Entity, entity))
                    return participant == null || peer.Id.Equals(participant.Value);
            return false;
        }
    }
}
