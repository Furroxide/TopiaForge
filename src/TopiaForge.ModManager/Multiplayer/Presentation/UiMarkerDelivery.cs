using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal static class UiMarkerDelivery
    {
        internal const byte UpsertKind = 36;
        internal const byte RemoveKind = 37;
        internal const long MinimumUpdateInterval = 100_000L;
    }

    internal readonly struct UiMarkerPresentation
    {
        internal UiMarkerPresentation(UiThemeDescriptor? declared, AdmittedUiCatalogue? catalogue,
            bool hasDeclaredTheme, ReadOnlyMemory<byte> imagePackDigest)
        {
            Declared = declared;
            Catalogue = catalogue;
            HasDeclaredTheme = hasDeclaredTheme;
            ImagePackDigest = imagePackDigest;
        }

        internal UiThemeDescriptor? Declared { get; }
        internal AdmittedUiCatalogue? Catalogue { get; }
        internal bool HasDeclaredTheme { get; }
        internal ReadOnlyMemory<byte> ImagePackDigest { get; }
    }

    internal interface IUiLocalMarkerOrigin
    {
        OperationResult<IUiWorldMarker> AddTargetedLocalMarker(UiWorldMarkerRequest request);
    }

    internal interface IRemoteUiMarkerReceiver
    {
        OperationResult<IRemoteUiWorldMarker> AddRemoteMarker(UiWorldMarkerRequest request, UiMarkerPresentation presentation,
            bool playerAvatar);
    }

    internal interface IRemoteUiWorldMarker : IDisposable
    {
        bool IsAlive { get; }
        OperationResult<bool> Update(UiWorldMarkerRequest request, UiMarkerPresentation presentation, bool playerAvatar);
    }
}
