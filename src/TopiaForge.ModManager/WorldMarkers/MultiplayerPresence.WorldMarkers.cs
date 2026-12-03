using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal sealed partial class MultiplayerPresence
    {
        internal bool TryReadWorldMarkerAvatar(IEntity entity, out Vec3 head)
        {
            head = default;
            RefreshShown();
            foreach (var peer in shown)
            {
                var avatar = peer.Avatar;
                if (avatar == null || !avatar.IsAlive || !ReferenceEquals(avatar.Entity, entity)) continue;
                if (!avatar.IsVisible || peer.Presentation?.Visible == false || replication.Views.HoldsLocally(entity)) return false;
                var position = avatar.HeadPosition;
                head = new Vec3(position.X, position.Y, position.Z);
                return head.IsFinite;
            }
            return false;
        }
    }
}
