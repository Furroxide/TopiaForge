using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService : IUiLocalMarkerOrigin, IRemoteUiMarkerReceiver
    {
        private UnityWorldMarkerHub? markerHub;
        private UnityWorldMarkerScope? markerScope;

        internal void AttachWorldMarkers(UnityWorldMarkerHub viewer) => markerHub = viewer;

        public IUiWorldMarkers Markers => (IUiWorldMarkers?)MarkerScope() ?? UnavailableUiWorldMarkers.Instance;

        OperationResult<IUiWorldMarker> IUiLocalMarkerOrigin.AddTargetedLocalMarker(UiWorldMarkerRequest request) =>
            MarkerScope()?.AddTargetedLocal(request) ?? UnavailableUiWorldMarkers.Instance.Add(request);

        OperationResult<IRemoteUiWorldMarker> IRemoteUiMarkerReceiver.AddRemoteMarker(UiWorldMarkerRequest request,
            UiMarkerPresentation presentation, bool playerAvatar) =>
            MarkerScope()?.AddRemote(request, presentation, playerAvatar) ??
            OperationResult<IRemoteUiWorldMarker>.Failure(ModErrorCode.Unavailable, "This viewer does not provide world markers.");

        private UnityWorldMarkerScope? MarkerScope()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (markerScope != null || markerHub == null) return markerScope;
            var created = new UnityWorldMarkerScope(markerHub, host, lifetime, () => themeScope, themePackages);
            if (!lifetime.IsStopping) lifetime.Track(created);
            return markerScope = created;
        }
    }
}
