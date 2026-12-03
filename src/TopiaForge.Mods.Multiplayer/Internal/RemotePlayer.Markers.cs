namespace TopiaForge.Mods.Internal
{
    internal sealed partial class RemotePlayer : IUiWorldMarkers
    {
        public IUiWorldMarkers Markers { get { directory.CheckThread(); return this; } }

        OperationResult<IUiWorldMarker> IUiWorldMarkers.Add(UiWorldMarkerRequest request) =>
            IsPresent && backend != null ? backend.Ui(Id).Markers.Add(request) : Fail<IUiWorldMarker>();
    }
}
