using System;
using System.Collections.Generic;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService
    {
        private const string MarkerOwnerStopping = "The fake UI scope is stopping and cannot add world markers.";
        private static readonly OperationResult<bool> MarkerUpdated = OperationResult<bool>.Success(true);
        private static readonly OperationResult<bool> DifferentMarkerTarget = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "Update must keep the current marker target. Use SetPosition to move the marker.");
        private static readonly OperationResult<bool> PlayerThroughWalls = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "A marker following a player cannot be shown through walls.");
        private static readonly OperationResult<bool> UnreplicatedMarker = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "The addressed viewer cannot resolve this entity marker.");
        private static readonly OperationResult<bool> MarkerScopeEnded = OperationResult<bool>.Failure(
            ModErrorCode.Cancelled, "The fake UI scope has ended.");

        private readonly List<FakeWorldMarker> worldMarkers = new List<FakeWorldMarker>();
        private IReadOnlyList<FakeWorldMarker>? markerView;
        private FakeMarkerViewer? markerViewer;
        private IUiWorldMarkers? localMarkerService;
        private IDisposable? markerFrameEvents;
        private IDisposable? markerSceneEvents;
        private int targetedMarkerCount;

        private FakeMarkerViewer MarkerViewer => markerViewer ??= new FakeMarkerViewer(scenes, widgetEvents);

        /// <summary>Gets the live markers delivered to this fake viewer in creation order.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<FakeWorldMarker> Markers
        {
            get
            {
                gameThread.AssertCurrent();
                PruneMarkers();
                return markerView ??= worldMarkers.AsReadOnly();
            }
        }

        IUiWorldMarkers IUiService.Markers
        {
            get
            {
                gameThread.AssertCurrent();
                return localMarkerService ??= new LocalMarkerService(this);
            }
        }

        /// <summary>Sets this fake viewer's solid line-of-sight test. True means the camera-to-anchor line is blocked.</summary>
        /// <param name="blocked">The test for camera position and anchor position, or null for a clear view.</param>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void SetLineOfSight(Func<Vec3, Vec3, bool>? blocked)
        {
            gameThread.AssertCurrent();
            MarkerViewer.Blocked = blocked;
        }

        internal void FollowMarkerAvatars(Func<IEntity, bool> liveAvatar) => MarkerViewer.IsAvatar = liveAvatar;

        internal OperationResult<IUiWorldMarker> AddMarker(UiWorldMarkerRequest request, FakeWorldMarkerRoute route)
        {
            gameThread.AssertCurrent();
            if (request == null) throw new ArgumentNullException(nameof(request));
            var viewer = MarkerViewer;
            if (lifetime.IsStopping || viewer.Retired) return MarkerFailure(ModErrorCode.Cancelled, MarkerOwnerStopping);
            if (viewer.Scenes?.IsGameplay == false)
                return MarkerFailure(ModErrorCode.InvalidState, "Enter a world before placing a world marker.");
            if (!UiLabelState.EntityAlive(request.Entity))
                return MarkerFailure(ModErrorCode.NotFound, "The marker's entity has ended.");
            var target = ValidateMarkerTarget(request, route);
            if (!target.Succeeded) return MarkerFailure(target.ErrorCode, target.ErrorMessage);

            PruneMarkers();
            var count = route == FakeWorldMarkerRoute.LocalScope ? worldMarkers.Count - targetedMarkerCount : targetedMarkerCount;
            if (count >= UiWorldMarkerProjection.MaximumMarkers)
                return MarkerFailure(ModErrorCode.RateLimited, "The world-marker pool is full. Release a marker before adding another.");
            var checkedPaint = themeScope.Package.PrepareMarker(themeScope, request, out var imagePack);
            if (!checkedPaint.Succeeded) return MarkerFailure(checkedPaint.ErrorCode, checkedPaint.ErrorMessage);

            var marker = new FakeWorldMarker(this, request, viewer.Scenes?.ActiveInstanceId ?? 0, route);
            try
            {
                worldMarkers.Add(marker);
                if (marker.Targeted) targetedMarkerCount++;
                AttachMarkerEvents(viewer);
                if (!themeScope.Package.DemandMarker(themeScope, marker, imagePack))
                {
                    marker.Dispose();
                    return MarkerFailure(ModErrorCode.Cancelled, MarkerOwnerStopping);
                }
                marker.AttachLifetime(lifetime.Track(marker));
                return OperationResult<IUiWorldMarker>.Success(marker);
            }
            catch (ObjectDisposedException)
            {
                marker.Dispose();
                return MarkerFailure(ModErrorCode.Cancelled, MarkerOwnerStopping);
            }
        }

        internal bool IsMarkerAlive(FakeWorldMarker marker) =>
            !lifetime.IsStopping && !MarkerViewer.Retired && UiLabelState.EntityAlive(marker.Request.Entity) &&
            (marker.Route != FakeWorldMarkerRoute.RemotePlayer || marker.Request.Entity == null || IsPlayerAvatar(marker.Request.Entity));

        internal OperationResult<bool> ReplaceMarker(FakeWorldMarker marker, UiWorldMarkerRequest request)
        {
            var previous = marker.Request;
            if (!ReferenceEquals(request.Entity, previous.Entity) ||
                previous.Entity == null && request.Position != previous.Position)
                return DifferentMarkerTarget;
            var target = ValidateMarkerTarget(request, marker.Route);
            if (!target.Succeeded) return target;
            if (ReferenceEquals(previous, request)) return MarkerUpdated;
            var checkedPaint = themeScope.Package.PrepareMarker(themeScope, request, out var imagePack);
            if (!checkedPaint.Succeeded) return checkedPaint;
            return themeScope.Package.DemandMarker(themeScope, marker, imagePack) ? MarkerUpdated : MarkerScopeEnded;
        }

        internal void RemoveMarker(FakeWorldMarker marker)
        {
            if (!worldMarkers.Remove(marker)) return;
            if (marker.Targeted) targetedMarkerCount--;
            try { themeScope.Package.ReleaseMarker(themeScope, marker); }
            finally
            {
                if (worldMarkers.Count == 0) DetachMarkerEvents();
            }
        }

        internal void PruneMarkers()
        {
            for (var index = worldMarkers.Count - 1; index >= 0; index--)
                if (!worldMarkers[index].IsAlive) worldMarkers[index].Dispose();
        }

        internal void RetireMarkers(bool targetedOnly)
        {
            for (var index = worldMarkers.Count - 1; index >= 0; index--)
                if (!targetedOnly || worldMarkers[index].Targeted) worldMarkers[index].Dispose();
        }

        internal void RetireMarkerViewer()
        {
            MarkerViewer.Retired = true;
            RetireMarkers(targetedOnly: false);
        }

        internal void RetireMarkersFollowing(IEntity? entity)
        {
            if (entity == null) return;
            for (var index = worldMarkers.Count - 1; index >= 0; index--)
                if (ReferenceEquals(worldMarkers[index].Request.Entity, entity)) worldMarkers[index].Dispose();
        }

        private bool IsPlayerAvatar(IEntity? target) => target != null && MarkerViewer.IsAvatar?.Invoke(target) == true;

        private OperationResult<bool> ValidateMarkerTarget(UiWorldMarkerRequest request, FakeWorldMarkerRoute route)
        {
            var player = IsPlayerAvatar(request.Entity);
            if (!UiWorldMarkerProjection.IsValidTarget(request, player)) return PlayerThroughWalls;
            return route == FakeWorldMarkerRoute.RemotePlayer && request.Entity != null && !player ? UnreplicatedMarker : MarkerUpdated;
        }

        private void AttachMarkerEvents(FakeMarkerViewer viewer)
        {
            if (markerFrameEvents != null || viewer.Events == null) return;
            markerFrameEvents = viewer.Events.SubscribeLateUpdate(_ => PruneMarkers());
            markerSceneEvents = viewer.Events.SubscribeSceneLifecycle(EndMarkerWorld);
        }

        private void DetachMarkerEvents()
        {
            var frameEvents = markerFrameEvents;
            var sceneEvents = markerSceneEvents;
            markerFrameEvents = markerSceneEvents = null;
            try { sceneEvents?.Dispose(); }
            finally { frameEvents?.Dispose(); }
        }

        private void EndMarkerWorld(SceneLifecycleEvent scene)
        {
            if (scene.Phase != SceneLifecyclePhase.Unloaded) return;
            for (var index = worldMarkers.Count - 1; index >= 0; index--)
                if (worldMarkers[index].Scene == scene.SceneInstanceId) worldMarkers[index].Dispose();
        }

        private static OperationResult<IUiWorldMarker> MarkerFailure(ModErrorCode code, string error) =>
            OperationResult<IUiWorldMarker>.Failure(code, error);

        private sealed class FakeMarkerViewer
        {
            internal FakeMarkerViewer(FakeSceneService? scenes, FakeModEvents? events)
            {
                Scenes = scenes;
                Events = events;
            }

            internal FakeSceneService? Scenes { get; }
            internal FakeModEvents? Events { get; }
            internal Func<IEntity, bool>? IsAvatar { get; set; }
            internal Func<Vec3, Vec3, bool>? Blocked { get; set; }
            internal bool Retired { get; set; }
        }

        private sealed class LocalMarkerService : IUiWorldMarkers
        {
            private readonly FakeUiService owner;

            internal LocalMarkerService(FakeUiService owner) => this.owner = owner;

            public OperationResult<IUiWorldMarker> Add(UiWorldMarkerRequest request) => owner.AddMarker(request, FakeWorldMarkerRoute.LocalScope);
        }
    }
}
