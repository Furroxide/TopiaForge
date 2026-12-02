namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakePlayerDirectory
    {
        internal const int RequiredMarkerUiVersion = 4;

        private bool IsMarkerAvatar(IEntity entity)
        {
            foreach (var player in states.Values)
                if (ReferenceEquals(player.Entity, entity)) return true;
            return false;
        }

        private void RetireMarkerViewer(FakePlayerState departing)
        {
            departing.Ui.RetireMarkerViewer();
            if (departing.Entity == null) return;
            foreach (var player in states.Values) player.Ui.RetireMarkersFollowing(departing.Entity);
        }

        private sealed partial class FakeTargetUi : IUiWorldMarkers
        {
            private static readonly OperationResult<IUiWorldMarker> Unsupported = OperationResult<IUiWorldMarker>.Failure(
                ModErrorCode.Unavailable, "The player does not support world markers.");

            public IUiWorldMarkers Markers => this;

            OperationResult<IUiWorldMarker> IUiWorldMarkers.Add(UiWorldMarkerRequest request)
            {
                if (!owner.Allowed(id)) return Refused<IUiWorldMarker>();
                var state = owner.State(id);
                var remote = id.Value != "local";
                if (remote && state.UiContractVersion < RequiredMarkerUiVersion) return Unsupported;
                return state.Ui.AddMarker(request, remote ? FakeWorldMarkerRoute.RemotePlayer : FakeWorldMarkerRoute.LocalPlayer);
            }
        }
    }
}
