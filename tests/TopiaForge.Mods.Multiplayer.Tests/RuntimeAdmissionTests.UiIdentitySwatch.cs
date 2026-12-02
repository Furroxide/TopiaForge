using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods.Internal;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunK4IdentitySwatch()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        var parsed = UiThemePackParser.Parse("""
            {"schema":1,"id":"swatch-palette",
             "identities":[{"id":"mist","name":"Mist","number":11,"color":"#6EA8FE","pattern":"stripes"}]}
            """u8);
        That(parsed.TryGetValue(out var palette), "The shared package supplies an exact test palette.");
        var catalogue = new AdmittedUiCatalogue(null, new Dictionary<string, UiThemeDescriptor> { [palette!.Id] = palette });
        using var rig = new ControlRig(243, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true, catalogue);
        var old = rig.AddPeer("Earlier palette viewer", Sandbox);
        old.UseRuntime(new UncheckedRuntimeHost(old.Runtime, InternalUiPresentationContract.IdentityVersion));
        var peer = rig.AddPeer("Current palette viewer", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => rig.Network.Now, author: false, catalogue);
        rig.StartHosting(new InternalHostSettings("Swatch compatibility", 4));
        rig.JoinAndWait(old);
        rig.JoinAndWait(peer);
        var oldTarget = OverlayTarget(rig, host, old);
        var target = OverlayTarget(rig, host, peer);
        var seen = guest.Ui.Art!.Surfaces;
        var leaf = new UiIdentitySwatch(new UiIdentityRef("mist"), "swatch");
        var content = new UiColumn(new UiText("Choice"), leaf);
        var sharedRequest = new UiSurfaceRequest("shared-swatch", "Shared identity", "", UiSurfaceKind.Hud, 320, 160, content);
        var targetRequest = new UiSurfaceRequest("target-swatch", "Private identity", "", width: 420, height: 230, content: content);

        That(host.Shared(sharedRequest).ErrorCode == ModErrorCode.InvalidArgument &&
            target.Ui.CreateSurface(targetRequest).ErrorCode == ModErrorCode.InvalidArgument &&
            seen.Count == 0 && host.Ui.Art!.Surfaces.Count == 0, "An unknown swatch in the effective palette publishes no canvas.");
        That(host.Ui.Themes.UseTheme(new UiThemeRef(palette.Id)).Succeeded, "Select the exact palette.");
        That(host.Shared(sharedRequest).ErrorCode == ModErrorCode.Unavailable &&
            oldTarget.Ui.CreateSurface(targetRequest).ErrorCode == ModErrorCode.Unavailable &&
            seen.Count == 0 && host.Ui.Art!.Surfaces.Count == 0, "A v4 affected viewer refuses tag 87 before either surface commits.");
        using var addressed = (RemoteUiSurface)target.Ui.CreateSurface(targetRequest).Value!;
        That(rig.Run(() => seen.ContainsKey(targetRequest.Title)), "A capable addressed viewer receives tag 87 with a v4 peer still joined.");
        var addressedView = seen[targetRequest.Title];
        That(FindNode<UiIdentitySwatch>(addressedView.Content, "swatch").Identity.Id == "mist" &&
            ReferenceEquals(UiPresentationTheme.ViewerTheme(addressedView.Theme), palette),
            "The receiver sees the exact authenticated palette and tag 87 identity.");

        That(rig.Host.Control.Kick(oldTarget.Id, "Continue with the supported viewer.").Succeeded &&
            rig.Run(() => (host.Players.Channel?.GetGeneration(oldTarget.Id) ?? 0) == 0),
            "The older viewer leaves before the admitted shared case.");
        using var shared = (MirroredHudPresenter)host.Shared(sharedRequest).Value!;
        That(rig.Run(() => seen.ContainsKey(sharedRequest.Title)), "The shared baseline reaches the compatible viewer.");
        var sharedView = seen[sharedRequest.Title];

        RefuseUnadmittedSwatchRevisions(rig, host, guest, target, addressed, addressedView, shared, sharedView);
        That(host.Ui.Themes.UseTheme(null).Succeeded &&
            rig.Run(() => addressedView.Theme.Envelope is { ThemeId: null } && sharedView.Theme.Envelope is { ThemeId: null }),
            "Both real receivers retain their token and accept the authored theme switch when the old identity becomes unresolved.");
        That(ReferenceEquals(seen[targetRequest.Title], addressedView) && ReferenceEquals(seen[sharedRequest.Title], sharedView) &&
            UiIdentityPresentation.Resolve(FindNode<UiIdentitySwatch>(addressedView.Content, "swatch").Identity,
                UiThemePackParser.Default) == null &&
            UiIdentityPresentation.Resolve(FindNode<UiIdentitySwatch>(sharedView.Content, "swatch").Identity,
                UiThemePackParser.Default) == null,
            "The retained node and same canvas are available for neutral fallback on both routes.");
        That(addressed.SetContent(new UiIdentitySwatch(leaf.Identity, "fresh")).ErrorCode == ModErrorCode.InvalidArgument &&
            shared.SetContent(new UiIdentitySwatch(leaf.Identity, "fresh")).ErrorCode == ModErrorCode.InvalidArgument,
            "A newly authored composition cannot use the retained fallback exception.");

        var prior = addressedView.Content;
        var renamed = new UiColumn(new UiText("Choice"), new UiIdentitySwatch(leaf.Identity, "unadmitted-seat"));
        var rejected = guest.Players.Rejected;
        SendTargetedRevision(host, target.Id, addressed.Token, addressed.Revision + 1, addressed.Request, renamed, addressed.Envelope);
        That(rig.Run(() => guest.Players.Rejected > rejected) && ReferenceEquals(prior, addressedView.Content),
            "A newly authored swatch cannot borrow the missing identity from another retained position.");

        That(AllocationProbe.Measure("settled targeted swatch", () => _ = addressed.SetContent(content), 10_000, warmups: 10) == 0 &&
            AllocationProbe.Measure("settled shared swatch", () => _ = shared.SetContent(content), 10_000, warmups: 10) == 0,
            "Unchanged writes allocate no bytes on either retained route.");
        Console.WriteLine("K4 tag 87 passed exact targeted and shared admission, v4 refusal, transactional reject, palette refresh and settled writes.");
    }

    private static void RefuseUnadmittedSwatchRevisions(ControlRig rig, UiDeliveryEndpoint host, UiDeliveryEndpoint guest,
        IPlayer target, RemoteUiSurface addressed, ArtCanvas addressedView, MirroredHudPresenter shared, ArtCanvas sharedView)
    {
        var malformed = new UiIdentitySwatch(new UiIdentityRef("not-in-palette"), "new");
        var targetedContent = addressedView.Content;
        var sharedContent = sharedView.Content;
        var original = addressed.Envelope!;
        var rejected = guest.Players.Rejected;
        SendTargetedRevision(host, target.Id, addressed.Token, addressed.Revision + 1, addressed.Request, malformed, original);
        That(rig.Run(() => guest.Players.Rejected > rejected) && ReferenceEquals(targetedContent, addressedView.Content),
            "The authenticated receiver rejects a new unknown swatch without replacing the previous targeted tree.");

        rejected = guest.Players.Rejected;
        var wrong = new WorldWireWriter(MultiplayerPresentation.MaximumBytes);
        wrong.Begin((byte)UiSurfaceKind.Hud);
        wrong.WriteVarUInt(100);
        wrong.WriteString("Unknown shared swatch");
        wrong.WriteString("");
        wrong.WriteSingle(320);
        wrong.WriteSingle(160);
        wrong.WriteByte((byte)UiHudAnchor.BottomLeft);
        wrong.WriteByte((byte)UiHudVisibility.Always);
        wrong.WriteByte(1);
        UiWireCodec.Prepare(wrong, malformed, host.Players.UiClockEpoch, retained: false, shared.Encoded!.Value.Envelope!);
        var baseline = new WorldWireWriter(MultiplayerPlayers.MaximumMessageBytes);
        baseline.Begin(30);
        baseline.WriteString("");
        baseline.WriteVarUInt(100_000);
        baseline.WriteVarUInt(2);
        baseline.WriteBytes(shared.Payload!);
        baseline.WriteBytes(wrong.Segment.AsSpan());
        baseline.WriteVarUInt(0);
        That(host.Players.Channel!.Send(baseline.Segment, InternalSystemTarget.Only(target.Id)).Succeeded &&
            rig.Run(() => guest.Players.Rejected > rejected) &&
            ReferenceEquals(sharedContent, sharedView.Content) && guest.Ui.Art!.Surfaces.Count == 2,
            "The entire shared baseline remains intact if another admitted package canvas includes a new unknown swatch.");
    }
}
