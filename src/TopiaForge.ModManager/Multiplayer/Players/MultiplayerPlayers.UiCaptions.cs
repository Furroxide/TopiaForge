using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class MultiplayerPlayers
    {
        internal OperationResult<bool> ShowTargetedCaption(PlayerContext context, ParticipantId peer, UiCaptionRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var refused = CheckUi<bool>(context, peer);
            if (refused != null) return refused;
            if (IsLocal(peer))
                return context.UiService is IUiLocalCaptionOrigin local
                    ? local.ShowTargetedLocalCaption(request) : UnavailableUiCaptions.Instance.Show(request);

            if (!context.Networked) return Unshared<bool>();
            if (!SupportsUiVersion(peer, UiWireCodec.IdentityContractVersion))
                return UiPresentationTheme.UnsupportedVersion(UiWireCodec.IdentityContractVersion);
            if (Presentation == null || (Channel?.GetGeneration(peer) ?? 0) == 0)
                return PlayerDirectory.Unavailable<bool>();

            UiThemeDescriptor? declared = null;
            var scope = (context.UiService as IUiPresentationThemeSource)?.PresentationThemeScope;
            if (scope != null && !scope.TryDescribe((UiThemeRef?)null, out declared))
                return UiPresentationTheme.UnknownTheme;
            if (request.Speaker?.Identity is { } identity &&
                UiIdentityPresentation.Resolve(identity, declared ?? UiThemePackParser.Default) == null)
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
                    "The selected theme does not declare this caption speaker identity.");

            var reference = default(InternalNetRef);
            if (request.Source is { } source &&
                (!source.IsAlive || PresentationReferences?.TryCreateRef(source, out reference) != true))
                return OperationResult<bool>.Failure(ModErrorCode.Unavailable,
                    "The caption source must be a live replicated entity.");

            if (!TryOutgoingUiDigest(context.Mod, requireSignedRoster: true, out var digest))
                return UiPresentationTheme.UnadmittedPackage;
            var envelope = UiPresentationTheme.EventEnvelope(context.Mod, digest!, declared);
            Begin(UiCaptionDelivery.EventKind, string.Empty);
            Writer.WriteString(peer.Value);
            UiWireCodec.WriteCaptionShow(Writer, envelope, request, reference);
            return Presentation.SendEvent(peer, Writer.Segment, captionOwner: context.Mod);
        }
    }
}
