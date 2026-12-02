using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed partial class NetUiService : IUiCaptionSink, IUiGalleryCaptionPreview
    {
        OperationResult<bool> IUiCaptionSink.ReceiveCaption(UiCaptionRequest request, UiThemeDescriptor? identityPalette) =>
            inner is IUiCaptionSink sink ? sink.ReceiveCaption(request, identityPalette) : UnavailableUiCaptions.Instance.Show(request);

        IDisposable? IUiCaptionSink.BeginRobotCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette) =>
            (inner as IUiCaptionSink)?.BeginRobotCaption(request, replacementKey, identityPalette);

        IDisposable? IUiCaptionSink.BeginThinkingCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette) =>
            (inner as IUiCaptionSink)?.BeginThinkingCaption(request, replacementKey, identityPalette);

        IInternalListeningCaption? IInternalLocalCaptionInput.BeginListeningCaption() => (inner as IInternalLocalCaptionInput)?.BeginListeningCaption();

        IDisposable? IUiGalleryCaptionPreview.BeginThinkingSample(IEntity? source) =>
            (inner as IUiGalleryCaptionPreview)?.BeginThinkingSample(source);

        UiGalleryListeningSample? IUiGalleryCaptionPreview.BeginListeningSample() =>
            (inner as IUiGalleryCaptionPreview)?.BeginListeningSample();
    }
}
