using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class MultiplayerPlayers
    {
        internal OperationResult<bool> PlayTargetedSound(PlayerContext context, ParticipantId peer, UiSoundRef request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var refused = CheckUi<bool>(context, peer);
            if (refused != null) return refused;
            if (IsLocal(peer)) return context.UiService.Sounds.Play(request);
            if (!context.Networked) return Unshared<bool>();
            if (!SupportsUiVersion(peer, UiWireCodec.PolishContractVersion))
                return UiPresentationTheme.UnsupportedVersion(UiWireCodec.PolishContractVersion);
            if (Presentation == null || (Channel?.GetGeneration(peer) ?? 0) == 0)
                return PlayerDirectory.Unavailable<bool>();

            var scope = (context.UiService as IUiPresentationThemeSource)?.PresentationThemeScope;
            var resolved = UiPresentationSounds.Resolve(scope, request, out var pack, out _);
            if (!resolved.Succeeded) return resolved;
            if (!TryOutgoingUiDigest(context.Mod, requireSignedRoster: true, out var digest))
                return UiPresentationTheme.UnadmittedPackage;

            var exact = new UiSoundRef(request.PackId, request.SoundId, pack!.Digest.Span);
            var envelope = UiPresentationTheme.EventEnvelope(context.Mod, digest!, theme: null);
            Begin(UiSoundDelivery.EventKind, string.Empty);
            Writer.WriteString(peer.Value);
            UiWireCodec.WriteSoundCue(Writer, envelope, exact);
            return Presentation.SendSoundEvent(peer, context.Mod, exact, Writer.Segment);
        }
    }
}
