using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class MultiplayerPresentation
    {
        internal OperationResult<bool> SendSoundEvent(ParticipantId peer, string owner, UiSoundRef sound, ArraySegment<byte> payload)
        {
            var generation = players.Channel?.GetGeneration(peer) ?? 0;
            if (!Hosting || generation == 0) return PlayerDirectory.Unavailable<bool>();

            var budget = DeliveryFor(peer, generation).SoundLimit(owner);
            var admission = budget.Inspect(sound, Now);
            if (admission == UiSoundAdmissionResult.Coalesced) return UiPresentationTheme.Allowed;
            if (admission == UiSoundAdmissionResult.RateLimited)
                return OperationResult<bool>.Failure(ModErrorCode.RateLimited, "This package's UI sounds for the player are too frequent.");
            var sent = SendEvent(peer, payload);
            if (sent.Succeeded) budget.Commit(sound);
            return sent;
        }

        private bool ReceiveSound(WorldWireReader reader)
        {
            var audience = UiNodeWireCodec.Text(reader, 128);
            if (audience.Length == 0 || audience != players.Snapshot?.LocalParticipantId?.Value) return false;
            var sound = UiWireCodec.ReadSoundCue(reader, out var envelope);
            if (envelope.ThemeId != null ||
                !players.AuthenticateUiPackage(envelope.OwnerPackageId, envelope.PackageDigest.Span, out var package)) return false;

            // A compatible peer may have a different archive. No other package can supply this clip.
            if (package == null) return true;
            var catalogue = package.Manifest.AdmittedUi;
            if (catalogue == null || !UiPresentationSounds.Resolve(catalogue, sound, out var entry).Succeeded) return false;
            if (Receiver.Ui is IRemoteUiSoundReceiver sink)
                sink.PlayRemoteSound(envelope.OwnerPackageId, catalogue, sound, entry!);
            return true;
        }

        private void ResetRemoteSounds()
        {
            if (receiver?.Ui is IRemoteUiSoundReceiver sink) sink.ResetRemoteSounds();
        }
    }
}
