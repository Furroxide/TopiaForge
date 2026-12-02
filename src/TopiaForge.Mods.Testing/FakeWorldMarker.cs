using System;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    internal enum FakeWorldMarkerRoute { LocalScope, LocalPlayer, RemotePlayer }

    /// <summary>An inspectable world marker owned by a fake UI scope.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class FakeWorldMarker : IUiWorldMarker
    {
        private const float HeadOffset = .35f;
        private static readonly OperationResult<bool> Ended = OperationResult<bool>.Failure(
            ModErrorCode.Cancelled, "This world marker has ended.");

        private FakeUiService? owner;
        private IDisposable? lifetimeLease;
        private UiWorldMarkerDistanceText readout;

        internal FakeWorldMarker(FakeUiService owner, UiWorldMarkerRequest request, int scene, FakeWorldMarkerRoute route)
        {
            this.owner = owner;
            Request = request;
            Scene = scene;
            Route = route;
        }

        /// <summary>Gets the most recently accepted anchor and presentation.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiWorldMarkerRequest Request { get; private set; }

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool IsAlive => owner?.IsMarkerAlive(this) == true;

        internal int Scene { get; }
        internal FakeWorldMarkerRoute Route { get; }
        internal bool Targeted => Route != FakeWorldMarkerRoute.LocalScope;

        internal void AttachLifetime(IDisposable lease)
        {
            if (owner == null) lease.Dispose();
            else lifetimeLease = lease;
        }

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public OperationResult<bool> Update(UiWorldMarkerRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var active = owner;
            if (active?.IsMarkerAlive(this) != true) return Ended;
            var result = active.ReplaceMarker(this, request);
            if (result.Succeeded) Request = request;
            return result;
        }

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void SetPosition(Vec3 position)
        {
            if (IsAlive) Request = Request.WithPosition(position);
        }

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void Dispose()
        {
            var removed = owner;
            owner = null;
            var lease = lifetimeLease;
            lifetimeLease = null;
            removed?.RemoveMarker(this);
            lease?.Dispose();
        }

        internal string FormatDistance(float distance, bool uppercase) => readout.Format(distance, uppercase);

        internal bool TryPosition(out Vec3 position)
        {
            position = default;
            if (!IsAlive) { Dispose(); return false; }
            try
            {
                position = Request.Entity is { } entity ? entity.Position + new Vec3(0, HeadOffset, 0) : Request.Position;
                if (position.IsFinite) return true;
            }
            catch (Exception)
            {
                // An entity adapter can vanish between its lifetime and pose checks.
            }
            Dispose();
            return false;
        }
    }
}
