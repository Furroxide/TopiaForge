using System;

namespace TopiaForge.Mods
{
    public partial interface IUiService
    {
        /// <summary>Gets world markers shown only on this viewer and owned by the current scope.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        IUiWorldMarkers Markers => UnavailableUiWorldMarkers.Instance;
    }

    /// <summary>Creates scoped world markers, with space for 32 markers for this owner and viewer.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public interface IUiWorldMarkers
    {
        /// <summary>Adds a marker until its scope, world or followed entity ends.</summary>
        /// <param name="request">The immutable world anchor and presentation.</param>
        /// <returns>A marker lease, or an error if the target or presentation cannot be admitted.</returns>
        /// <remarks>A full pool returns <see cref="ModErrorCode.RateLimited"/>. A player avatar cannot be marked through walls.
        /// A targeted marker needs an entity the viewer can resolve and a compatible UI contract.</remarks>
        [RequiresTopiaForge(UiKitRelease.K3)]
        OperationResult<IUiWorldMarker> Add(UiWorldMarkerRequest request);
    }

    /// <summary>An owned world marker. Dispose the lease to remove the marker and release its slot.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public interface IUiWorldMarker : IDisposable
    {
        /// <summary>Gets whether the lease and its followed entity, if any, are still alive.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        bool IsAlive { get; }

        /// <summary>Replaces the anchor and presentation while keeping the same lease.</summary>
        /// <param name="request">The replacement fixed position or followed entity and its presentation.</param>
        /// <returns>Success when committed. An invalid replacement leaves the current marker intact.</returns>
        [RequiresTopiaForge(UiKitRelease.K3)]
        OperationResult<bool> Update(UiWorldMarkerRequest request);

        /// <summary>Moves the marker to a fixed world position, detaching it from any followed entity.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The position is not finite.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        void SetPosition(Vec3 position);
    }

    internal sealed class UnavailableUiWorldMarkers : IUiWorldMarkers
    {
        internal static readonly IUiWorldMarkers Instance = new UnavailableUiWorldMarkers();
        private static readonly OperationResult<IUiWorldMarker> Result = OperationResult<IUiWorldMarker>.Failure(
            ModErrorCode.Unavailable, "This UI host does not provide world markers. Update its implementation.");

        private UnavailableUiWorldMarkers() { }

        public OperationResult<IUiWorldMarker> Add(UiWorldMarkerRequest request) => Result;
    }
}
