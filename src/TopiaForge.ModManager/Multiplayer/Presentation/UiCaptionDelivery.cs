using System;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal static class UiCaptionDelivery
    {
        internal const byte EventKind = 38;
        internal const int Burst = 8;
        internal const int PerSecond = 4;
        // The largest caption can contain three-byte text and tags plus all optional addressing fields.
        internal const int MaximumPayloadBytes = 2400;
    }

    internal interface IUiLocalCaptionOrigin
    {
        OperationResult<bool> ShowTargetedLocalCaption(UiCaptionRequest request);
    }

    internal interface IRemoteRobotCaptionReceiver
    {
        IDisposable? BeginRemoteRobotCaption(string ownerPackageId, UiCaptionRequest request, IEntity source,
            UiThemeDescriptor? identityPalette, bool thinking);
        void ResetRemoteRobotCaptions();
    }

    internal interface IRemoteUiCaptionReceiver
    {
        OperationResult<bool> ShowRemoteCaption(string ownerPackageId, UiCaptionRequest request, UiThemeDescriptor? identityPalette);
        void ResetRemoteCaptions();
    }
}
