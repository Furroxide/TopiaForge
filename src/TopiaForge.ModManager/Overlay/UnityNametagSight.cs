using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Tests one viewer's sight against physics-static world geometry.</summary>
    internal sealed class UnityNametagSight
    {
        private readonly RaycastHit[] hits = new RaycastHit[32];

        internal static Transform? ColliderRoot(IEntity? entity) =>
            (entity as IInternalNativeObjectEntity)?.NativeObject is GameObject root && root != null ? root.transform : null;

        internal bool HasSight(Vec3 camera, Vec3 head, Transform? viewer, Transform? target, out int castSlots)
        {
            castSlots = 1;
            if (IsClear(camera, head, viewer, target)) return true;
            castSlots = 2;
            return IsClear(camera, new Vec3(head.X, head.Y - 0.6f, head.Z), viewer, target);
        }

        private bool IsClear(Vec3 camera, Vec3 point, Transform? viewer, Transform? target)
        {
            var start = new Vector3(camera.X, camera.Y, camera.Z);
            var delta = new Vector3(point.X, point.Y, point.Z) - start;
            var distance = delta.magnitude;
            if (!float.IsFinite(distance)) return false;
            if (distance == 0f) return true;

            var count = UnityEngine.Physics.RaycastNonAlloc(start, delta / distance, hits, distance,
                UnityEngine.Physics.AllLayers, QueryTriggerInteraction.Ignore);
            // A full unordered buffer cannot prove there was no additional solid hit.
            if (count == hits.Length) return false;
            for (var index = 0; index < count; index++)
            {
                var collider = hits[index].collider;
                if (collider == null || collider is CharacterController ||
                    collider.attachedRigidbody != null || collider.attachedArticulationBody != null) continue;
                var transform = collider.transform;
                if (!BelongsTo(transform, viewer) && !BelongsTo(transform, target)) return false;
            }
            return true;
        }

        private static bool BelongsTo(Transform collider, Transform? avatar) =>
            avatar != null && (collider == avatar || collider.IsChildOf(avatar));
    }
}
