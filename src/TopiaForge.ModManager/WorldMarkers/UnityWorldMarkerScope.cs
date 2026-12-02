using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine.SceneManagement;

namespace TopiaForge.ModManager
{
    internal enum UnityWorldMarkerOrigin { Scope, TargetedLocal, Remote }

    /// <summary>The leases an owner can add to the viewer's native world layer.</summary>
    internal sealed class UnityWorldMarkerScope : IUiWorldMarkers, IDisposable
    {
        private static readonly OperationResult<bool> Committed = OperationResult<bool>.Success(true);
        private static readonly OperationResult<bool> OwnerStopped = OperationResult<bool>.Failure(
            ModErrorCode.Cancelled, "The world marker scope or target has ended.");
        private static readonly OperationResult<bool> DifferentTarget = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "Update must keep the world marker's target. Use SetPosition to move it.");
        private static readonly OperationResult<bool> PlayerThroughWalls = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "A marker following a player avatar cannot show through walls.");

        private readonly IModLifetime lifetime;
        private readonly Func<UiThemeScope?> themeScope;
        private readonly UnityUiThemePackages packages;
        private readonly List<UnityWorldMarkerLease> markers = new List<UnityWorldMarkerLease>();
        private int localCount;
        private int targetedLocalCount;
        private bool disposed;

        internal UnityWorldMarkerScope(UnityWorldMarkerHub viewer, UiHost host, IModLifetime lifetime,
            Func<UiThemeScope?> themeScope, UnityUiThemePackages packages)
        {
            Viewer = viewer;
            Host = host;
            this.lifetime = lifetime;
            this.themeScope = themeScope;
            this.packages = packages;
        }

        internal UnityWorldMarkerHub Viewer { get; }
        internal UiHost Host { get; }
        internal UiThemeScope? ThemeScope => themeScope();
        internal bool IsAlive => !disposed && !lifetime.IsStopping && !Viewer.IsDisposed;

        public OperationResult<IUiWorldMarker> Add(UiWorldMarkerRequest request) => AddLocal(request, UnityWorldMarkerOrigin.Scope);

        internal OperationResult<IUiWorldMarker> AddTargetedLocal(UiWorldMarkerRequest request) =>
            AddLocal(request, UnityWorldMarkerOrigin.TargetedLocal);

        internal OperationResult<IRemoteUiWorldMarker> AddRemote(UiWorldMarkerRequest request, UiMarkerPresentation presentation,
            bool playerAvatar)
        {
            var added = Create(request, UnityWorldMarkerOrigin.Remote, presentation, playerAvatar);
            return added.TryGetValue(out var lease) ? OperationResult<IRemoteUiWorldMarker>.Success(lease)
                : OperationResult<IRemoteUiWorldMarker>.Failure(added.ErrorCode, added.ErrorMessage);
        }

        private OperationResult<IUiWorldMarker> AddLocal(UiWorldMarkerRequest request, UnityWorldMarkerOrigin origin)
        {
            var added = Create(request, origin, null, false);
            return added.TryGetValue(out var lease) ? OperationResult<IUiWorldMarker>.Success(lease)
                : OperationResult<IUiWorldMarker>.Failure(added.ErrorCode, added.ErrorMessage);
        }

        private OperationResult<UnityWorldMarkerLease> Create(UiWorldMarkerRequest request, UnityWorldMarkerOrigin origin,
            UiMarkerPresentation? presentation, bool playerAvatar)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!IsAlive) return Failure(OwnerStopped.ErrorCode, OwnerStopped.ErrorMessage);
            var scene = SceneManager.GetActiveScene();
            if (!Viewer.InGameplay || !scene.IsValid() || !scene.isLoaded)
                return Failure(ModErrorCode.InvalidState, "Enter a world before adding a world marker.");
            Viewer.Prune();
            if ((origin == UnityWorldMarkerOrigin.Scope && localCount >= UiWorldMarkerProjection.MaximumMarkers) ||
                (origin == UnityWorldMarkerOrigin.TargetedLocal && targetedLocalCount >= UiWorldMarkerProjection.MaximumMarkers))
                return Failure(ModErrorCode.RateLimited, "The world marker pool is full.");

            UnityWorldMarkerLease? lease = null;
            try
            {
                var target = Viewer.World.Bind(request, lifetime, playerAvatar);
                if (!target.IsAlive) return Failure(ModErrorCode.NotFound, "The marker's entity no longer exists.");
                if (!UiWorldMarkerProjection.IsValidTarget(request, target.Player))
                    return Failure(PlayerThroughWalls.ErrorCode, PlayerThroughWalls.ErrorMessage);
                var prepared = UnityWorldMarkerAppearance.Stage(request, ThemeScope, presentation, packages, lifetime);
                if (!prepared.TryGetValue(out var appearance)) return Failure(prepared.ErrorCode, prepared.ErrorMessage);
                lease = new UnityWorldMarkerLease(this, scene, request, origin, target, appearance);
                markers.Add(lease);
                if (origin == UnityWorldMarkerOrigin.Scope) localCount++;
                if (origin == UnityWorldMarkerOrigin.TargetedLocal) targetedLocalCount++;
                Viewer.Add(lease);
                return OperationResult<UnityWorldMarkerLease>.Success(lease);
            }
            catch (Exception)
            {
                lease?.Dispose();
                return Failure(ModErrorCode.External, "The native world marker could not be prepared.");
            }
        }

        internal OperationResult<bool> Replace(UnityWorldMarkerLease lease, UiWorldMarkerRequest request,
            UiMarkerPresentation? presentation, bool playerAvatar)
        {
            if (!lease.IsAlive) return OwnerStopped;
            var old = lease.Request;
            if (!presentation.HasValue && (!ReferenceEquals(old.Entity, request.Entity) ||
                old.Entity == null && old.Position != request.Position))
                return DifferentTarget;
            try
            {
                var target = Viewer.World.Bind(request, lifetime, playerAvatar);
                if (!target.IsAlive) return OperationResult<bool>.Failure(ModErrorCode.NotFound, "The marker's entity no longer exists.");
                if (!UiWorldMarkerProjection.IsValidTarget(request, target.Player)) return PlayerThroughWalls;
                if (!presentation.HasValue && ReferenceEquals(old, request)) return Committed;
                var prepared = UnityWorldMarkerAppearance.Stage(request, ThemeScope, presentation, packages, lifetime);
                if (!prepared.TryGetValue(out var appearance))
                    return OperationResult<bool>.Failure(prepared.ErrorCode, prepared.ErrorMessage);
                lease.Commit(request, target, appearance);
                return Committed;
            }
            catch (Exception)
            {
                return OperationResult<bool>.Failure(ModErrorCode.External, "The native marker revision could not be prepared.");
            }
        }

        internal void Release(UnityWorldMarkerLease lease)
        {
            if (!markers.Remove(lease)) return;
            if (lease.Origin == UnityWorldMarkerOrigin.Scope) localCount--;
            if (lease.Origin == UnityWorldMarkerOrigin.TargetedLocal) targetedLocalCount--;
            Viewer.Remove(lease);
        }

        public void Dispose()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed) return;
            disposed = true;
            while (markers.Count != 0) markers[markers.Count - 1].Dispose();
        }

        private static OperationResult<UnityWorldMarkerLease> Failure(ModErrorCode code, string message) =>
            OperationResult<UnityWorldMarkerLease>.Failure(code, message);
    }
}
