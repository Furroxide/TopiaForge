using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService : IUiCaptionSink, IRemoteUiCaptionReceiver, IRemoteRobotCaptionReceiver, IUiLocalCaptionOrigin
    {
        private UnityCaptionHub? captionHub;
        private UnityCaptionScope? captionScope;
        private UnityCaptionScope? targetedCaptionScope;
        private UnityCaptionIngress? remoteCaptions;
        private UnityCaptionIngress? robotCaptions;
        private string? captionPackageId;

        internal void AttachCaptions(UnityCaptionHub viewer, string packageId)
        {
            captionHub = viewer;
            captionPackageId = packageId;
        }

        public IUiCaptions Captions => (IUiCaptions?)CaptionScope() ?? UnavailableUiCaptions.Instance;

        OperationResult<bool> IUiCaptionSink.ReceiveCaption(UiCaptionRequest request, UiThemeDescriptor? identityPalette) =>
            CaptionScope()?.ReceiveCaption(request, identityPalette) ?? UnavailableUiCaptions.Instance.Show(request);

        IDisposable? IUiCaptionSink.BeginRobotCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette) =>
            CaptionScope()?.BeginRobotCaption(request, replacementKey, identityPalette);

        IDisposable? IUiCaptionSink.BeginThinkingCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette) =>
            CaptionScope()?.BeginThinkingCaption(request, replacementKey, identityPalette);

        IInternalListeningCaption? IInternalLocalCaptionInput.BeginListeningCaption() => CaptionScope()?.BeginListeningCaption();

        OperationResult<bool> IUiLocalCaptionOrigin.ShowTargetedLocalCaption(UiCaptionRequest request) =>
            CaptionScope(targeted: true)?.Show(request) ?? UnavailableUiCaptions.Instance.Show(request);

        OperationResult<bool> IRemoteUiCaptionReceiver.ShowRemoteCaption(string ownerPackageId,
            UiCaptionRequest request, UiThemeDescriptor? identityPalette) =>
            RemoteCaptionIngress(ref remoteCaptions)?.Show(ownerPackageId, request, identityPalette) ?? UnityCaptionScope.Closed;

        IDisposable? IRemoteRobotCaptionReceiver.BeginRemoteRobotCaption(string ownerPackageId, UiCaptionRequest request,
            IEntity source, UiThemeDescriptor? identityPalette, bool thinking) =>
            RemoteCaptionIngress(ref robotCaptions)?.BeginRobot(ownerPackageId, request, source, identityPalette, thinking);

        void IRemoteRobotCaptionReceiver.ResetRemoteRobotCaptions() => robotCaptions?.Reset();

        private UnityCaptionIngress? RemoteCaptionIngress(ref UnityCaptionIngress? ingress)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (captionHub == null || lifetime.IsStopping) return null;
            if (ingress == null)
            {
                ingress = new UnityCaptionIngress(captionHub, lifetime);
                lifetime.Track(ingress);
            }
            return ingress;
        }

        void IRemoteUiCaptionReceiver.ResetRemoteCaptions() => remoteCaptions?.Reset();

        private UnityCaptionScope? CaptionScope(bool targeted = false)
        {
            UnityMainThreadGuard.AssertCurrent();
            ref var cached = ref (targeted ? ref targetedCaptionScope : ref captionScope);
            if (cached != null || captionHub == null || captionPackageId == null || lifetime.IsStopping) return cached;
            var created = new UnityCaptionScope(captionHub, captionPackageId, lifetime, () => themeScope);
            lifetime.Track(created);
            return cached = created;
        }
    }
}
