using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal sealed partial class MultiplayerPresentation
    {
        private bool ReceiveCaption(WorldWireReader reader)
        {
            var audience = UiNodeWireCodec.Text(reader, 128);
            if (audience.Length == 0 || audience != players.Snapshot?.LocalParticipantId?.Value) return false;
            var request = UiWireCodec.ReadCaptionShow(reader, out var envelope, out var source);
            if (!players.AuthenticateUiPackage(envelope.OwnerPackageId, envelope.PackageDigest.Span, out var package))
                return false;

            var palette = envelope.ThemeId == null ? UiThemePackParser.Default
                : UiPresentationTheme.ViewerTheme(envelope.ThemeId, envelope.DescriptorDigest.Span, package?.Manifest.AdmittedUi);
            if (palette != null && request.Speaker?.Identity is { } identity &&
                UiIdentityPresentation.Resolve(identity, palette) == null) return false;

            // An absent viewer replica still allows the immediate caption in the band.
            if (source.IsSpecified && players.PresentationReferences?.TryResolveRef(source, out var entity) == true &&
                entity?.IsAlive == true)
                request = request.WithSource(entity);
            return Receiver.Ui is IRemoteUiCaptionReceiver sink &&
                sink.ShowRemoteCaption(envelope.OwnerPackageId, request, palette).Succeeded;
        }

        private void ResetRemoteCaptions()
        {
            if (receiver?.Ui is IRemoteUiCaptionReceiver sink) sink.ResetRemoteCaptions();
        }
    }
}
