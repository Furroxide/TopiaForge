using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal delegate bool TryReadWorldMarkerAvatar(IEntity entity, out Vec3 head);

    internal sealed class UnityWorldMarkerScene
    {
        private readonly UnityEntityRegistry entities;
        private readonly RaycastHit[] hits = new RaycastHit[32];

        internal UnityWorldMarkerScene(UnityEntityRegistry entities) { this.entities = entities; }

        internal TryReadWorldMarkerAvatar? ReadAvatar { get; set; }

        internal UnityWorldMarkerTarget Bind(UiWorldMarkerRequest request, IModLifetime owner, bool verifiedPlayer) =>
            Bind(request.Entity, request.Position, owner, verifiedPlayer);

        internal UnityWorldMarkerTarget Bind(IEntity? entity, Vec3 position, IModLifetime owner, bool verifiedPlayer)
        {
            if (entity == null) return UnityWorldMarkerTarget.Fixed(position);
            Transform? native = null;
            IEntity? avatar = null;
            PresenceAvatarIdentity? avatarTag = null;
            var player = verifiedPlayer;
            if (entities.TryGetMarkerObject(entity, owner, out var nativeObject))
            {
                native = nativeObject.transform;
                var presence = nativeObject.GetComponentInParent<PresenceAvatarIdentity>();
                if (presence != null)
                {
                    avatarTag = presence;
                    avatar = entities.GetOrCreate(presence.gameObject);
                    player = true;
                }
                else if (nativeObject.GetComponentInParent<PlayerController>() is { } local && local != null)
                {
                    player = true;
                }
            }
            return new UnityWorldMarkerTarget(entity, native, avatarTag, avatar, player);
        }

        internal bool TryAnchor(in UnityWorldMarkerTarget target, out Vec3 anchor, out Transform? ignoredColliderRoot, out bool player)
        {
            anchor = target.Position;
            ignoredColliderRoot = target.Native;
            player = target.Player;
            if (target.Entity == null) return true;
            try
            {
                if (target.Native != null)
                {
                    if (!target.Native.gameObject.activeInHierarchy) return false;
                    var avatarTag = target.Native.GetComponentInParent<PresenceAvatarIdentity>();
                    if (avatarTag != null)
                    {
                        player = true;
                        ignoredColliderRoot = avatarTag.transform;
                        var avatar = avatarTag == target.AvatarTag && target.Avatar != null ? target.Avatar : entities.GetOrCreate(avatarTag.gameObject);
                        return ReadAvatar?.Invoke(avatar, out anchor) == true && anchor.IsFinite;
                    }
                    if (target.Native.GetComponentInParent<PlayerController>() is { } local && local != null)
                    {
                        player = true;
                        ignoredColliderRoot = local.transform;
                    }
                }
                if (target.Avatar != null) return false;
                anchor = target.Entity.Position + new Vec3(0f, TopiaForgeNametagLayer.DefaultVerticalOffset, 0f);
                return anchor.IsFinite;
            }
            catch (Exception)
            {
                // The owner or native entity can go away before this frame samples its pose.
                return false;
            }
        }

        internal bool IsBlocked(Vec3 camera, Vec3 position, Transform? target)
        {
            var start = new Vector3(camera.X, camera.Y, camera.Z);
            var delta = new Vector3(position.X, position.Y, position.Z) - start;
            var distance = delta.magnitude;
            if (distance <= .1f) return false;
            var count = UnityEngine.Physics.RaycastNonAlloc(start, delta / distance, hits, distance - .05f,
                UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var blocked = count == hits.Length;
            for (var index = 0; index < count; index++)
            {
                var hit = hits[index].collider;
                if (hit != null && (target == null || !hit.transform.IsChildOf(target))) blocked = true;
                hits[index] = default;
            }
            return blocked;
        }
    }

    internal readonly struct UnityWorldMarkerTarget
    {
        private UnityWorldMarkerTarget(Vec3 position) : this() { Position = position; }

        internal UnityWorldMarkerTarget(IEntity entity, Transform? native, PresenceAvatarIdentity? avatarTag, IEntity? avatar, bool player)
            : this()
        {
            Entity = entity;
            Native = native;
            AvatarTag = avatarTag;
            Avatar = avatar;
            Player = player;
        }

        internal Vec3 Position { get; }
        internal IEntity? Entity { get; }
        internal Transform? Native { get; }
        internal PresenceAvatarIdentity? AvatarTag { get; }
        internal IEntity? Avatar { get; }
        internal bool Player { get; }
        internal bool IsAlive => UiLabelState.EntityAlive(Entity);

        internal static UnityWorldMarkerTarget Fixed(Vec3 position) => new UnityWorldMarkerTarget(position);
    }
}
