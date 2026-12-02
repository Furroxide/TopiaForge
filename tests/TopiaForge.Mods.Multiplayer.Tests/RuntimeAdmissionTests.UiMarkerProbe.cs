using TopiaForge.ModManager;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private sealed partial class ThemeProbe : IRemoteUiMarkerReceiver, IUiLocalMarkerOrigin
    {
        internal readonly List<MarkerViewProbe> RemoteMarkerViews = new();
        internal readonly List<MarkerViewProbe> LocalMarkerViews = new();

        public OperationResult<IRemoteUiWorldMarker> AddRemoteMarker(UiWorldMarkerRequest request,
            UiMarkerPresentation presentation, bool playerAvatar)
        {
            var view = new MarkerViewProbe(request, presentation, playerAvatar);
            RemoteMarkerViews.Add(view);
            return OperationResult<IRemoteUiWorldMarker>.Success(view);
        }

        public OperationResult<IUiWorldMarker> AddTargetedLocalMarker(UiWorldMarkerRequest request)
        {
            var view = new MarkerViewProbe(request, default, playerAvatar: false);
            LocalMarkerViews.Add(view);
            return OperationResult<IUiWorldMarker>.Success(view);
        }
    }

    private sealed class MarkerViewProbe(UiWorldMarkerRequest request, UiMarkerPresentation presentation, bool playerAvatar)
        : IUiWorldMarker, IRemoteUiWorldMarker
    {
        private bool disposed;
        internal UiWorldMarkerRequest Request { get; private set; } = request;
        internal UiMarkerPresentation Presentation { get; private set; } = presentation;
        internal bool Avatar { get; private set; } = playerAvatar;
        internal int Updates { get; private set; }
        public bool IsAlive => !disposed && Request.Entity?.IsAlive != false;

        public OperationResult<bool> Update(UiWorldMarkerRequest next) =>
            ReferenceEquals(next.Entity, Request.Entity) && (next.Entity != null || next.Position.Equals(Request.Position))
                ? Update(next, Presentation, Avatar)
                : OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "Use SetPosition to move this marker.");
        public OperationResult<bool> Update(UiWorldMarkerRequest next, UiMarkerPresentation nextPresentation, bool nextAvatar)
        {
            Request = next;
            Presentation = nextPresentation;
            Avatar = nextAvatar;
            Updates++;
            return UiPresentationTheme.Allowed;
        }

        public void SetPosition(Vec3 position) => Update(Request.WithPosition(position), Presentation, nextAvatar: false);
        public void Dispose() => disposed = true;
    }
}
