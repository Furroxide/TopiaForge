using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    /// <summary>The loader-owned delivery boundary. Callers use the viewer's main thread.</summary>
    internal interface IUiCaptionSink : IInternalLocalCaptionInput
    {
        OperationResult<bool> ReceiveCaption(UiCaptionRequest request, UiThemeDescriptor? identityPalette);
        IDisposable? BeginRobotCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette = null);
        IDisposable? BeginThinkingCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette = null);
    }
}
