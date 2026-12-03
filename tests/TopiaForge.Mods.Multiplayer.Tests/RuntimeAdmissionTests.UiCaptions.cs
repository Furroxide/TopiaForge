using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunCaptionWire()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(204, Sandbox);
        long? now = null;
        using var host = new UiDeliveryEndpoint(rig.Host, () => now ?? rig.Network.Now, author: true);
        var legacy = rig.AddPeer("Older caption viewer", Sandbox);
        using var previous = new UiDeliveryEndpoint(legacy, () => rig.Network.Now, author: false);
        OfferUiContract(legacy, InternalUiPresentationContract.ControlsVersion);
        var peer = rig.AddPeer("Caption viewer", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => rig.Network.Now, author: false);
        var bystander = rig.AddPeer("Other caption viewer", Sandbox);
        using var other = new UiDeliveryEndpoint(bystander, () => rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Caption audience", 6));
        rig.JoinAndWait(legacy);
        rig.JoinAndWait(peer);
        rig.JoinAndWait(bystander);
        var oldTarget = OverlayTarget(rig, host, legacy);
        var target = OverlayTarget(rig, host, peer);
        var otherTarget = OverlayTarget(rig, host, bystander);

        var owner = new MarkerEntity();
        var viewer = new MarkerEntity();
        host.Replication.References = new MarkerReferences { Entity = owner };
        guest.Replication.References = new MarkerReferences { Entity = viewer };
        var caption = new UiCaptionRequest("Door open", new UiSpeaker("<b>Guide</b>", new UiIdentityRef("sky")))
            .WithTags(new[] { "Route", "Ready" }).WithMinimumDuration(4.5).WithSource(owner);
        var refusal = oldTarget.Ui.Captions.Show(caption);
        That(refusal.ErrorCode == ModErrorCode.Unavailable && refusal.ErrorMessage == UiPresentationTheme.RequiredIdentityRuntime,
            "A v3 target refuses before the sender touches the wire.");
        var invalid = new UiCaptionRequest("A line", new UiSpeaker("Guide", new UiIdentityRef("unavailable-color")));
        That(target.Ui.Captions.Show(invalid).ErrorCode == ModErrorCode.InvalidArgument,
            "An authored identity must be present in the effective palette.");
        var unreplicated = new MarkerEntity();
        That(target.Ui.Captions.Show(caption.WithSource(unreplicated)).ErrorCode == ModErrorCode.Unavailable,
            "An unregistered author-side entity cannot escape in a caption.");

        var hostId = rig.Host.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(host.Directory!.TryGet(hostId, out var own) && own!.Ui.Captions.Show(caption).Succeeded &&
            host.Ui.LocalCaptions.Count == 1 && ReferenceEquals(host.Ui.LocalCaptions[0].Source, owner),
            "A locally addressed caption uses the owner's targeted local ingress.");
        var signed = Convert.FromHexString(rig.Host.Control.UiPresentationPackageDigest(Sandbox.Id)!);
        Reject("wrong-recipient", new UiWireEventEnvelope(Sandbox.Id, signed, null, new byte[32]));
        Reject(target.Id.Value, new UiWireEventEnvelope(Sandbox.Id, new byte[32], null, new byte[32]));
        That(guest.Ui.RemoteCaptions.Count == 0, "Forged package and audience facts never reach the renderer.");

        now = rig.Network.Now;
        That(target.Ui.Captions.Show(caption).Succeeded && rig.Run(() => guest.Ui.RemoteCaptions.Count == 1),
            "The selected v4 target receives the admitted caption.");
        var entry = guest.Ui.RemoteCaptions[0];
        That(entry.Owner == Sandbox.Id && ReferenceEquals(entry.Palette, UiThemePackParser.Default) &&
            entry.Request is { Speaker.Name: "<b>Guide</b>", Speaker.Identity.Id: "sky", Text: "Door open", MinimumDuration: 4.5 } &&
            entry.Request.Tags.SequenceEqual(caption.Tags) && ReferenceEquals(entry.Request.Source, viewer),
            "The receiver preserves the authenticated package and paint and resolves the viewer's own replica.");
        That(previous.Ui.RemoteCaptions.Count == 0 && other.Ui.RemoteCaptions.Count == 0 && host.Ui.RemoteCaptions.Count == 0,
            "A targeted caption never broadcasts to legacy, host or bystander viewers.");

        viewer.IsAlive = false;
        That(target.Ui.Captions.Show(caption).Succeeded && rig.Run(() => guest.Ui.RemoteCaptions.Count == 2) &&
            guest.Ui.RemoteCaptions[1].Request.Source == null,
            "A source without a live local replica shows immediately in the band.");
        viewer.IsAlive = true;
        rig.Run(() => false, maximumMicros: 150_000);
        That(guest.Ui.RemoteCaptions.Count == 2, "Materializing a later replica never replays the caption.");

        var sound = new UiCaptionRequest("Alarm sounds", kind: UiCaptionKind.Sound);
        for (var index = 2; index < 8; index++)
            That(target.Ui.Captions.Show(sound).Succeeded, "The exact caption burst of eight is usable.");
        That(target.Ui.Captions.Show(sound).ErrorCode == ModErrorCode.RateLimited, "The ninth caption is refused.");
        That(rig.Run(() => guest.Ui.RemoteCaptions.Count == 8), "All eight budgeted frames arrive.");
        That(otherTarget.Ui.Captions.Show(sound).Succeeded &&
            rig.Run(() => other.Ui.RemoteCaptions.Count == 1) && guest.Ui.RemoteCaptions.Count == 8,
            "Another authenticated target has its own allowance.");
        now += 249_999;
        That(target.Ui.Captions.Show(sound).ErrorCode == ModErrorCode.RateLimited, "Less than a quarter second does not refill a token.");
        now += 1;
        That(target.Ui.Captions.Show(sound).Succeeded && rig.Run(() => guest.Ui.RemoteCaptions.Count == 9),
            "The next token is available at exactly four captions per second.");

        guest.Players.Presentation!.Reset();
        rig.Run(() => false, maximumMicros: 150_000);
        That(guest.Ui.RemoteCaptions.Count == 0 && guest.Ui.CaptionResets > 0,
            "Presentation reset retires the sink, and no prior caption replays.");
        Console.WriteLine("K3 targeted captions passed v3 refusal, exact v4 delivery, source locality, rate and retirement.");

        void Reject(string audience, UiWireEventEnvelope envelope)
        {
            var writer = new WorldWireWriter();
            writer.Begin(UiCaptionDelivery.EventKind);
            writer.WriteString(string.Empty);
            writer.WriteString(audience);
            UiWireCodec.WriteCaptionShow(writer, envelope, caption.WithSource(null), default);
            var before = guest.Players.Rejected;
            That(host.Players.Channel!.Send(writer.Segment, InternalSystemTarget.Only(target.Id)).Succeeded &&
                rig.Run(() => guest.Players.Rejected == before + 1),
                "The real receiver refuses a caption without authenticated ownership and audience.");
        }
    }

    private sealed partial class ThemeProbe : IUiLocalCaptionOrigin, IRemoteUiCaptionReceiver
    {
        internal readonly List<UiCaptionRequest> LocalCaptions = new();
        internal readonly List<(string Owner, UiCaptionRequest Request, UiThemeDescriptor? Palette)> RemoteCaptions = new();
        internal int CaptionResets;

        public OperationResult<bool> ShowTargetedLocalCaption(UiCaptionRequest request)
        {
            LocalCaptions.Add(request);
            return OperationResult<bool>.Success(true);
        }

        public OperationResult<bool> ShowRemoteCaption(string ownerPackageId, UiCaptionRequest request, UiThemeDescriptor? identityPalette)
        {
            RemoteCaptions.Add((ownerPackageId, request, identityPalette));
            return OperationResult<bool>.Success(true);
        }

        public void ResetRemoteCaptions()
        {
            RemoteCaptions.Clear();
            CaptionResets++;
        }
    }
}
