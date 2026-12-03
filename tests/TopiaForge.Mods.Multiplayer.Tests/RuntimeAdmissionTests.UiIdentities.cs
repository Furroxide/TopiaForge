using System.Text;
using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.Internal;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private static void IdentitiesUseTheirAdmittedRoutes()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        var parsed = UiThemePackParser.Parse(Encoding.UTF8.GetBytes("""
            {"schema":1,"id":"marks","images":[
              {"id":"signal","bundlePath":"ui/marks.bundle","assetName":"signal","licensePath":"licenses/art.txt",
               "pixelWidth":96,"pixelHeight":64,"isMask":true}
            ]}
            """), packaged: true, fileHash: _ => new byte[32]);
        var pack = parsed.Value ?? throw new InvalidOperationException(parsed.ErrorMessage);
        var catalogue = new AdmittedUiCatalogue(null, new Dictionary<string, UiThemeDescriptor> { [pack.Id] = pack });

        using var rig = new ControlRig(173, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true, catalogue);
        var oldPeer = rig.AddPeer("Controls receiver", Sandbox);
        using var earlier = new UiDeliveryEndpoint(oldPeer, () => rig.Network.Now, author: false, catalogue);
        OfferUiContract(oldPeer, InternalUiPresentationContract.ControlsVersion);
        var newPeer = rig.AddPeer("Identity receiver", Sandbox);
        using var current = new UiDeliveryEndpoint(newPeer, () => rig.Network.Now, author: false, catalogue);
        OfferUiContract(newPeer, InternalUiPresentationContract.IdentityVersion);
        rig.StartHosting(new InternalHostSettings("Identity compatibility", 6));
        rig.JoinAndWait(oldPeer);
        rig.JoinAndWait(newPeer);
        var oldId = oldPeer.Control.SessionSnapshot.LocalParticipantId!.Value;
        var currentId = newPeer.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(InternalUiPresentationContract.IdentityVersion == 4 &&
            rig.Host.Control.UiContractVersionOf(oldId) == 3 &&
            rig.Host.Control.UiContractVersionOf(currentId) == 4,
            "The real provider preserves separate advertised v3 and v4 capabilities.");
        That(rig.Run(() => (host.Players.Channel?.GetGeneration(oldId) ?? 0) != 0 &&
            (host.Players.Channel?.GetGeneration(currentId) ?? 0) != 0), "Both negotiated peers have authenticated UI streams.");
        That(host.Directory!.TryGet(oldId, out var oldTarget) && oldTarget != null, "The v3 peer is targetable.");
        That(host.Directory.TryGet(currentId, out var target) && target != null, "The v4 peer is targetable.");

        var original = UiProgress.WithThresholds(.85f, "Pressure", new UiThresholds(.85d, .95d, UiThresholdDirection.AtOrAbove));
        using var oldPanel = (RemoteUiSurface)oldTarget!.Ui.CreateSurface(
            new UiSurfaceRequest("baseline", "Controls baseline", "", content: original)).Value!;
        using var shared = (MirroredHudPresenter)host.Shared(new UiSurfaceRequest("shared", "Shared identity HUD", "",
            UiSurfaceKind.Hud, 600, 360, original)).Value!;
        That(rig.Run(() => earlier.Ui.Art!.Surfaces.ContainsKey("Controls baseline") &&
            earlier.Ui.Art.Surfaces.ContainsKey("Shared identity HUD") &&
            current.Ui.Art!.Surfaces.ContainsKey("Shared identity HUD")),
            "Both negotiated versions receive the existing K2 compositions.");
        var oldRevision = oldPanel.Revision;
        var originalPublication = shared.Encoded;
        var currentShared = current.Ui.Art!.Surfaces["Shared identity HUD"];
        var oldShared = earlier.Ui.Art!.Surfaces["Shared identity HUD"];
        var oldSharedTree = oldShared.Content;
        var currentSharedTree = currentShared.Content;

        var identity = new UiIdentityRef("sky");
        var participant = UiParticipants.For(target!, identity, UiParticipantStyle.Compact, showTalkState: false, id: "member");
        var image = UiImage.IdentityTinted(new UiImageRef(pack.Id, "signal"), "Station signal", identity, id: "mask");
        var timer = new UiCountdown(host.Ui.ClockTime + 40d, "Time");
        var tabs = new UiTabs("tabs", new[]
        {
            new UiTab("home", "Home", new UiText("Ready")),
            new UiTab("crew", "Crew", new UiColumn(timer, participant, image))
        }, "home");
        var onHud = new UiColumn(original, participant, image);

        var refused = oldPanel.SetContent(tabs);
        var unavailable = oldTarget.Ui.CreateSurface(new UiSurfaceRequest("bad", "Unsupported identity", "", content: tabs));
        var withheld = shared.SetContent(onHud);
        rig.Run(() => false, maximumMicros: 300_000);
        That(IsIdentityRefusal(refused.ErrorCode, refused.ErrorMessage) &&
            IsIdentityRefusal(unavailable.ErrorCode, unavailable.ErrorMessage) &&
            IsIdentityRefusal(withheld.ErrorCode, withheld.ErrorMessage) &&
            timer.ClockEpoch == null && oldPanel.Revision == oldRevision && ReferenceEquals(oldPanel.Content, original) &&
            ReferenceEquals(shared.PresentationContent, original) && originalPublication.HasValue &&
            ReferenceEquals(shared.Encoded?.Bytes, originalPublication.Value.Bytes) &&
            ReferenceEquals(oldShared.Content, oldSharedTree) && ReferenceEquals(currentShared.Content, currentSharedTree),
            "The v3 recipient refuses both routes at the v4 boundary before any candidate clock or publication commits.");

        var shown = target!.Ui.CreateSurface(new UiSurfaceRequest("identity", "Targeted identity", "", content: tabs));
        That(shown.Succeeded, shown.ErrorMessage);
        using var addressed = (RemoteUiSurface)shown.Value!;
        That(addressed.Token == oldPanel.Token + 1 && rig.Run(() => current.Ui.Art.Surfaces.ContainsKey("Targeted identity")),
            "The compatible target gets the next token and receives the hidden-tab tree.");
        var receipt = current.Ui.Art.Surfaces["Targeted identity"];
        That(receipt.Theme.Envelope?.OwnerPackageId == Sandbox.Id &&
            receipt.Theme.Package?.Sha256 == newPeer.Control.UiPresentationPackageDigest(Sandbox.Id) &&
            IdentityFieldsArrived(receipt.Content, currentId, pack) &&
            timer.ClockEpoch == host.Players.UiClockEpoch && !earlier.Ui.Art.Surfaces.ContainsKey("Targeted identity"),
            "The authenticated v4 route carries the opaque id and normalized identity mask only to its recipient.");
        var allocated = AllocationProbe.Measure("settled targeted K3 identities", () =>
        {
            if (!addressed.SetContent(tabs).Succeeded) throw new InvalidOperationException("The retained identity tree must succeed.");
        }, frames: 4096, warmups: 128);
        That(allocated == 0 && addressed.Revision == 1, "A settled identity tree allocates no bytes and keeps its revision.");

        oldPeer.Control.Leave();
        That(rig.Run(() => !rig.Host.Control.SessionSnapshot.TryGetParticipant(oldId, out var gone) || !gone!.IsConnected),
            "The earlier peer leaves before upgrading the shared surface.");
        That(shared.SetContent(onHud).Succeeded &&
            rig.Run(() => IdentityFieldsArrived(currentShared.Content, currentId, pack)) &&
            ReferenceEquals(currentShared, current.Ui.Art.Surfaces["Shared identity HUD"]),
            "The existing shared surface accepts v4 once every receiving peer supports it.");
        var sharedBytes = AllocationProbe.Measure("settled shared K3 identities", () =>
        {
            if (!shared.SetContent(onHud).Succeeded) throw new InvalidOperationException("The retained identity tree must succeed.");
        }, frames: 4096, warmups: 128);
        That(sharedBytes == 0 && ReferenceEquals(shared.Content, onHud),
            "A settled shared identity tree allocates no bytes and preserves the authored composition.");

        var later = rig.AddPeer("Later controls receiver", Sandbox);
        later.UseRuntime(new UncheckedRuntimeHost(later.Runtime, InternalUiPresentationContract.ControlsVersion));
        That(later.Control.Join(later.Target(), new InternalJoinSettings()).Succeeded &&
            rig.Run(() => later.Control.GetStatus().JoinPhase == InternalJoinPhase.Ended) &&
            later.Control.GetStatus().ContentProblems.Contains(UiPresentationTheme.RequiredIdentityRuntime) &&
            current.Ui.Art.Surfaces.Count == 2, "The retained K3 publication gives a later v3 join the exact v4 refusal.");
        Console.WriteLine("K3 identity delivery passed for mixed versions, v4 addressed/shared routes, late admission, and 4,096 settled reapplications per route at 0 B.");
    }

    private static bool IsIdentityRefusal(ModErrorCode code, string message) =>
        code == ModErrorCode.Unavailable && message == "This UI requires TopiaForge UI contract 4 on every recipient. Update TopiaForge to continue.";

    private static bool IdentityFieldsArrived(UiNode? node, ParticipantId id, UiThemeDescriptor pack) =>
        UiLayoutTree.TryFind(node, "member", out var member, out _) &&
        member is UiParticipant { Identity.Id: "sky", Style: UiParticipantStyle.Compact, ShowTalkState: false } received &&
        received.Participant == id.Value && UiLayoutTree.TryFind(node, "mask", out var mask, out _) &&
        mask is UiImage { Width: 96f, Height: 64f, IdentityTint.Id: "sky", Tint: null } art &&
        art.PackDescriptorDigest.Span.SequenceEqual(pack.Digest.Span);
}
