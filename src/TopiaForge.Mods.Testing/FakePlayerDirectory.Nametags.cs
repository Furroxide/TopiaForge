using System;
using System.Collections.Generic;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakePlayerDirectory
    {
        internal const int RequiredNametagUiVersion = NametagLimits.WireVersion;
        private const float NametagNearDistance = .6f;
        private const float NametagFarDistance = 40f;
        private readonly Dictionary<ParticipantId, NametagViewer> nametagViewers = new Dictionary<ParticipantId, NametagViewer>();

        /// <summary>Captures a name tag for one viewer at the current poses and viewer settings.</summary>
        /// <param name="viewer">The participant whose view is inspected.</param>
        /// <param name="target">The participant whose name tag is inspected.</param>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public FakeNametagState GetNametag(ParticipantId viewer, ParticipantId target)
        {
            var shown = ReadNametag(viewer, target, out var hidden, out var decoration, out var identity, out var scale);
            return new FakeNametagState(hidden, decoration, identity, shown, scale);
        }

        /// <summary>Sets the fake line of sight for one pair of current players. Pairs start clear.</summary>
        /// <param name="viewer">The participant whose sight is changed.</param>
        /// <param name="target">The participant whose name tag may be occluded.</param>
        /// <param name="clear">Whether the viewer has a clear line of sight to the target.</param>
        /// <exception cref="ArgumentException">The viewer or target is absent.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public void SetLineOfSight(ParticipantId viewer, ParticipantId target, bool clear)
        {
            Check();
            if (!states.ContainsKey(viewer)) throw new ArgumentException("The viewer is absent.", nameof(viewer));
            if (!states.TryGetValue(target, out var targetState)) throw new ArgumentException("The target is absent.", nameof(target));
            if (clear)
            {
                if (nametagViewers.TryGetValue(viewer, out var bucket)) bucket.Blocked.Remove(targetState);
            }
            else NametagViewerFor(viewer).Blocked.Add(targetState);
        }

        internal bool ReadNametag(ParticipantId viewer, ParticipantId target, out bool hidden,
            out NametagDecoration? decoration, out UiIdentityEntry? identity, out float scale)
        {
            hidden = false;
            decoration = null;
            identity = null;
            scale = 1f;
            if (disposed || !states.TryGetValue(viewer, out var viewerState)) return false;
            scale = viewerState.Ui.Accessibility.UiScale;
            if (viewer.Equals(target) || !states.TryGetValue(target, out var targetState)) return false;

            var view = NametagViewerFor(viewer);
            hidden = view.Hides(targetState);
            if (hidden || view.Blocked.Contains(targetState) ||
                targetState.Entity is not { IsAlive: true } avatar ||
                (appearances.TryGetValue(target, out var nameplate) && !nameplate.Visible) ||
                viewerState.Player.Snapshot is not { } viewerPose || targetState.Player.Snapshot is not { } targetPose ||
                view.HidesAvatar(WorldView, viewer, avatar)) return false;

            var distanceSquared = (viewerPose.AimRay.Origin - targetPose.AimRay.Origin).LengthSquared;
            if (!(distanceSquared > NametagNearDistance * NametagNearDistance &&
                distanceSquared < NametagFarDistance * NametagFarDistance)) return false;
            var lease = view.DecorationFor(targetState);
            decoration = lease?.Decoration;
            identity = lease?.Identity;
            return true;
        }

        private NametagViewer NametagViewerFor(ParticipantId viewer)
        {
            if (!nametagViewers.TryGetValue(viewer, out var result))
                nametagViewers.Add(viewer, result = new NametagViewer());
            return result;
        }

        private void RetireNametags(ParticipantId viewer, FakePlayerState player)
        {
            if (nametagViewers.Remove(viewer, out var retired)) retired.Retire();
            foreach (var state in nametagViewers.Values) state.Blocked.Remove(player);
        }

        private sealed class NametagViewer
        {
            private IReadOnlyList<IEntity> hiddenAvatars = Array.Empty<IEntity>();
            private long hiddenVersion = long.MinValue;
            internal readonly List<NametagLease> HidesByLease = new List<NametagLease>();
            internal readonly List<NametagLease> Decorations = new List<NametagLease>();
            internal readonly HashSet<FakePlayerState> Blocked = new HashSet<FakePlayerState>();

            internal bool Hides(FakePlayerState target)
            {
                foreach (var lease in HidesByLease)
                    if (lease.Targets == null || lease.Targets.Contains(target)) return true;
                return false;
            }

            internal NametagLease? DecorationFor(FakePlayerState target)
            {
                for (var index = Decorations.Count - 1; index >= 0; index--)
                    if (ReferenceEquals(Decorations[index].DecoratedTarget, target)) return Decorations[index];
                return null;
            }

            internal bool HidesAvatar(FakeWorldView world, ParticipantId viewer, IEntity avatar)
            {
                var version = world.NametagHideVersion;
                if (hiddenVersion != version)
                {
                    hiddenAvatars = world.GetHiddenEntities(viewer);
                    hiddenVersion = version;
                }
                for (var index = 0; index < hiddenAvatars.Count; index++)
                    if (ReferenceEquals(hiddenAvatars[index], avatar)) return true;
                return false;
            }

            internal void Retire()
            {
                RemoveFrom(HidesByLease);
                RemoveFrom(Decorations);
                Blocked.Clear();
            }

            private void RemoveFrom(List<NametagLease> leases)
            {
                while (leases.Count != 0)
                {
                    var index = leases.Count - 1;
                    var lease = leases[index];
                    leases.RemoveAt(index);
                    lease.RetireViewer(this);
                }
            }
        }
    }
}
