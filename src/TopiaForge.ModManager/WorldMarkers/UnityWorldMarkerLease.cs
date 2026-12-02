using System;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine.SceneManagement;

namespace TopiaForge.ModManager
{
    internal sealed class UnityWorldMarkerLease : IUiWorldMarker, IRemoteUiWorldMarker
    {
        private static readonly OperationResult<bool> Ended = OperationResult<bool>.Failure(
            ModErrorCode.Cancelled, "The world marker has ended.");
        private UnityWorldMarkerScope? owner;
        private UnityWorldMarkerAppearance? appearance;
        private readonly Scene scene;
        private UiWorldMarkerDistanceText distance;

        internal UnityWorldMarkerLease(UnityWorldMarkerScope owner, Scene scene, UiWorldMarkerRequest request,
            UnityWorldMarkerOrigin origin, UnityWorldMarkerTarget target, UnityWorldMarkerAppearance appearance)
        {
            this.owner = owner;
            this.scene = scene;
            this.appearance = appearance;
            Request = request;
            Origin = origin;
            Target = target;
        }

        public bool IsAlive
        {
            get
            {
                UnityMainThreadGuard.AssertCurrent();
                return owner?.IsAlive == true && scene.isLoaded && Target.IsAlive;
            }
        }

        internal UnityWorldMarkerOrigin Origin { get; }
        internal UnityWorldMarkerScope Owner => owner!;
        internal UnityWorldMarkerTarget Target { get; private set; }
        internal UiWorldMarkerRequest Request { get; private set; }
        internal UnityWorldMarkerAppearance Appearance => appearance!;
        internal TopiaForgeWorldMarkerView? View { get; private set; }

        public OperationResult<bool> Update(UiWorldMarkerRequest request) => Replace(request, null, false);

        OperationResult<bool> IRemoteUiWorldMarker.Update(UiWorldMarkerRequest request, UiMarkerPresentation presentation,
            bool playerAvatar) => Replace(request, presentation, playerAvatar);

        private OperationResult<bool> Replace(UiWorldMarkerRequest request, UiMarkerPresentation? presentation, bool playerAvatar)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (request == null) throw new ArgumentNullException(nameof(request));
            return owner?.Replace(this, request, presentation, playerAvatar) ?? Ended;
        }

        public void SetPosition(Vec3 position)
        {
            if (!IsAlive) return;
            Request = Request.WithPosition(position);
            Target = UnityWorldMarkerTarget.Fixed(position);
        }

        internal void Commit(UiWorldMarkerRequest request, UnityWorldMarkerTarget target, UnityWorldMarkerAppearance next)
        {
            var previous = appearance;
            Request = request;
            Target = target;
            appearance = next;
            try { previous?.Dispose(); }
            catch (Exception)
            {
                // Cleanup of superseded paint cannot turn an already committed revision into a refusal.
            }
        }

        internal string FormatDistance(float metres, bool uppercase) => distance.Format(metres, uppercase);

        internal void AttachView(TopiaForgeContainer layer) => View = new TopiaForgeWorldMarkerView(layer);

        internal void ReleaseView()
        {
            var view = View;
            View = null;
            view?.Destroy();
        }

        public void Dispose()
        {
            UnityMainThreadGuard.AssertCurrent();
            var scope = owner;
            owner = null;
            var resources = appearance;
            appearance = null;
            try { scope?.Release(this); }
            finally { resources?.Dispose(); }
        }
    }
}
