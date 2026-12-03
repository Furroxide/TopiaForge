using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class NetworkRobotSpeech
    {
        private readonly WorldWireWriter captionWriter = new WorldWireWriter(RobotSpeechWire.MaximumPresentationBytes);
        private bool presentationOffered;
        private IRemoteRobotCaptionReceiver? robotCaptionReceiver;

        private void OfferPresentation(long readyStamp)
        {
            if (presentationOffered || readyStamp <= 0 ||
                (services.Runtime.Control?.LocalUiContractVersion ?? InternalUiPresentationContract.LegacyVersion)
                    < InternalUiPresentationContract.IdentityVersion) return;
            RobotSpeechWire.Header(writer, RobotSpeechWire.PresentationOffer, instance, challenge, (ulong)readyStamp, 0);
            presentationOffered = world.Channel.TrySendToHost(writer);
        }

        private bool AcceptPresentationOffer(ParticipantId sender, ulong messageWorld, string messageChallenge, ulong stamp)
        {
            var control = services.Runtime.Control;
            if (realm != NetRealm.ListenHost || control == null || messageWorld != instance ||
                !control.SessionSnapshot.TryGetParticipant(sender, out var peer) || peer == null || peer.IsLocal || !peer.IsConnected ||
                control.UiContractVersionOf(sender) < InternalUiPresentationContract.IdentityVersion ||
                !handshakePaces.TryGetValue(sender, out var pace) || pace.Generation != world.Channel.GetGeneration(sender) ||
                !pace.TryOffer(messageWorld, messageChallenge, stamp, clock())) return false;
            // If this Ready used the last token, its exact offer still applies. If Ready itself was
            // paced, keep the offer until an eligible renewal admits the same challenge.
            if (ready.TryGetValue(sender, out var gate) && gate.Generation == pace.Generation &&
                gate.World == messageWorld && gate.Challenge == messageChallenge && gate.Stamp == stamp)
                gate.PresentationOffered = true;
            return true;
        }

        private bool TryReadyListener(ParticipantId id, IEntity entity, uint wireId, long now,
            [NotNullWhen(true)] out ReadyPeer? gate) =>
            ready.TryGetValue(id, out gate) && gate.World == instance && gate.Generation == world.Channel.GetGeneration(id) &&
            now - gate.ReceivedAt <= 2_000_000 && Eligible(id, entity, wireId);

        private bool SupportsPresentation(ParticipantId participant, ReadyPeer gate) =>
            gate.PresentationOffered &&
            (services.Runtime.Control?.UiContractVersionOf(participant) ?? InternalUiPresentationContract.LegacyVersion)
                >= InternalUiPresentationContract.IdentityVersion;

        private bool IsCurrentHost(ParticipantId sender, ulong messageWorld, string messageChallenge) =>
            realm == NetRealm.Client && messageWorld == instance && messageChallenge == challenge && readySent &&
            generation == world.Channel.Generation &&
            (services.Runtime.Control?.SessionSnapshot.HostParticipantId ?? InternalSystemMessage.HeadlessHostSender).Equals(sender);

        private bool StageCaption(RuntimeReplication context, IEntity entity, string text, IReadOnlyList<string>? tags)
        {
            captionWriter.Reset();
            if (services.Players?.TryOutgoingUiDigest(context.OwnerModId, requireSignedRoster: true, out var digest) != true)
                return false;

            UiThemeDescriptor? theme = null;
            var scope = (context.Ui as IUiPresentationThemeSource)?.PresentationThemeScope;
            if (scope != null && !scope.TryDescribe((UiThemeRef?)null, out theme)) return false;
            try
            {
                var request = WithAvailableIdentity(context.RobotCaption(entity, text, tags), theme ?? UiThemePackParser.Default);
                UiWireCodec.WriteRobotCaption(captionWriter, UiPresentationTheme.EventEnvelope(context.OwnerModId, digest!, theme), request);
                return true;
            }
            catch (ArgumentException)
            {
                captionWriter.Reset();
                return false;
            }
        }

        private bool TryReadPresentation(WorldWireReader reader, string text, string? expectedOwner,
            [NotNullWhen(true)] out UiCaptionRequest? request, out UiThemeDescriptor? palette, out string owner)
        {
            request = null;
            palette = null;
            owner = string.Empty;
            if (!presentationOffered || world.Client.SpeechWorld != instance ||
                reader.Remaining > RobotSpeechWire.MaximumPresentationBytes) return false;
            try
            {
                var read = UiWireCodec.ReadRobotCaption(reader, text, out var envelope);
                owner = envelope.OwnerPackageId;
                if ((expectedOwner != null && owner != expectedOwner) ||
                    services.Players?.AuthenticateUiPackage(owner, envelope.PackageDigest.Span, out var package) != true)
                    return false;
                palette = envelope.ThemeId == null ? UiThemePackParser.Default
                    : UiPresentationTheme.ViewerTheme(envelope.ThemeId, envelope.DescriptorDigest.Span, package?.Manifest.AdmittedUi);
                request = WithAvailableIdentity(read, palette);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static UiCaptionRequest WithAvailableIdentity(UiCaptionRequest request, UiThemeDescriptor? palette)
        {
            var speaker = request.Speaker;
            if (speaker?.Identity is not { } identity || (palette != null && UiIdentityPresentation.Resolve(identity, palette) != null))
                return request;

            // Automatic speech keeps the authored name when the selection or an installed descriptor lacks the swatch.
            var named = new UiCaptionRequest(request.Text, new UiSpeaker(speaker.Name));
            return request.Tags.Count == 0 ? named : named.WithTags(request.Tags);
        }

        private IDisposable? BeginReceivedCaption(string owner, UiCaptionRequest request, IEntity entity,
            UiThemeDescriptor? palette, bool thinking)
        {
            robotCaptionReceiver ??= services.Players?.Presentation?.UiReceiver as IRemoteRobotCaptionReceiver;
            return robotCaptionReceiver?.BeginRemoteRobotCaption(owner, request.WithSource(entity), entity, palette, thinking);
        }

        private void ResetReceivedCaptions()
        {
            var receiver = robotCaptionReceiver;
            robotCaptionReceiver = null;
            receiver?.ResetRemoteRobotCaptions();
        }
    }
}