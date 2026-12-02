using System.Reflection;
using TopiaForge.ModManager;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery.Pages;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunPairedBallot()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(242, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true);
        var receiver = rig.AddPeer("Target peer", Sandbox);
        using var guest = new UiDeliveryEndpoint(receiver, () => rig.Network.Now, author: false);
        guest.Ui.AllowReplacementTitleOverlap = true;
        var outsider = rig.AddPeer("Observer", Sandbox);
        using var observer = new UiDeliveryEndpoint(outsider, () => rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Paired ballot fixture", 4));
        rig.JoinAndWait(receiver);
        rig.JoinAndWait(outsider);
        using var context = new FakeModContext();
        var owner = host.Players.Bind(Sandbox.Id, true, context.Logger, context.Lifetime,
            context.LocalPlayer, host.Ui, new ModInputActivity());
        owner.ViewContext = context;
        owner.AppearanceProfile = new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer);
        using var directory = new PlayerDirectory(() => rig.Host.Session.Snapshot, () => 0, owner);
        owner.Directory = directory;
        var id = receiver.Session.Snapshot.LocalParticipantId!.Value;
        That(directory.TryGet(id, out var reached), "The ready guest is in this exact consuming directory.");
        var player = reached!;
        var local = directory.Local!;
        var session = DispatchProxy.Create<IMultiplayerSession, PairedBallotSessionProxy>();
        var projection = (PairedBallotSessionProxy)session;
        projection.Provider = rig.Host.Session;
        projection.Directory = directory;
        That(context.Extensions.Register(session).Succeeded, "The ballot binds the actual authenticated player directory.");
        var result = BallotGalleryPage.Open(context, new[] { local, player }, UiSurfaceKind.Overlay, locked: true);
        That(result.TryGetValue(out var ballot), "The actual Ballot admission succeeds for the addressed pair. " + result.ErrorMessage);
        using (ballot!)
        {
            const string title = "Choose a route";
            That(rig.Run(() => guest.Ui.Surfaces.ContainsKey(title)), "The guest gets the ordinary authenticated ballot overlay.");
            var remote = guest.Ui.Surfaces[title];
            var hostSurface = host.Ui.LocalSurfaces.Single(surface => surface.Id == BallotGalleryPage.BallotId);
            That(!remote.Request.Dismissible && remote.Request.Kind == UiSurfaceKind.Overlay &&
                remote.Theme.Envelope?.OwnerPackageId == Sandbox.Id &&
                remote.Theme.Package?.Sha256 == receiver.Control.UiPresentationPackageDigest(Sandbox.Id) &&
                observer.Ui.Surfaces.Count == 0, "Only the exact package's addressed guest receives the private overlay.");
            var swatch = remote.Surface.Capture(new UiCaptureViewport(1920, 1080)).Nodes
                .Single(node => node.Id == "ballot.identity.0");
            That(swatch is { SemanticLabel: "Sky, 2", IdentityNumber: 2, Width: 36, Height: 36 } &&
                FindNode<UiIdentitySwatch>(remote.ReceivedContent, "ballot.identity.0").Identity.Id == "sky",
                "The actual Ballot sends an identity-only option through the authenticated target and resolves its capture.");

            That(remote.Surface.ActivateButton("ballot.option.2").Succeeded &&
                rig.Run(() => UiLayoutTree.TryFind(remote.ReceivedContent, "ballot.confirm", out var button, out _) &&
                    button is UiButton { Enabled: true }) && ballot!.Voted == 0,
                "The guest selection reaches the host and changes only that viewer's confirm control.");
            var confirmation = remote.Surface.ActivateButton("ballot.confirm");
            var shown = rig.Run(() => !remote.Surface.IsVisible &&
                guest.Ui.Surfaces.TryGetValue(title, out var hud) && hud.Request.Kind == UiSurfaceKind.Hud);
            That(confirmation.Succeeded && shown && ballot!.Voted == 1 && hostSurface.IsVisible && observer.Ui.Surfaces.Count == 0,
                "The addressed guest confirms via the real callback and receives a private countdown HUD. "
                + $"Click={confirmation.ErrorCode}, shown={shown}, voted={ballot!.Voted}, rejected={host.Players.Rejected}, "
                + $"last create={guest.Ui.LastCreateFailure}, host visible={hostSurface.IsVisible}, guest surfaces={guest.Ui.Surfaces.Count}. "
                + string.Join(" | ", context.Logger.Entries.Select(entry => entry.Message)));
            var guestHud = guest.Ui.Surfaces[title].Surface.Capture(new UiCaptureViewport(1920, 1080));
            That(!remote.Surface.IsVisible && guestHud.CheckAccessibility().Count == 0 && guestHud.Nodes.All(row =>
                !row.Text.Contains(local.DisplayName, StringComparison.Ordinal)),
                "The decoded guest HUD is accessible and has no host choice attribution. "
                + string.Join(", ", guestHud.CheckAccessibility().Select(issue => $"{issue.Kind} {issue.Path}")));

            That(hostSurface.ActivateButton("ballot.option.2").Succeeded &&
                hostSurface.ActivateButton("ballot.confirm").Succeeded && ballot!.Result?.WinnerOptionId == "dock" &&
                rig.Run(() => guest.Ui.Surfaces.Count == 0) && observer.Ui.Surfaces.Count == 0,
                "The host closes the completed ballot and retires the remote HUD without broadcasting results.");

            var next = BallotGalleryPage.Open(context, new[] { local, player }, UiSurfaceKind.Window, locked: true);
            That(next.TryGetValue(out var leaving), "Reopen on the ready original participant.");
            using (leaving!)
            {
                That(rig.Run(() => guest.Ui.Surfaces.ContainsKey(title)), "The guest receives the opposite Window presentation.");
                receiver.Control.Leave();
                That(rig.Run(() => !guest.Ui.Surfaces.ContainsKey(title)), "Disconnect retires the guest's previous vote surfaces.");
            }
        }
        Console.WriteLine("K4 paired Ballot negotiated and delivered authenticated overlays, confirmations, private HUD, and retirement.");
    }
}

public class PairedBallotSessionProxy : DispatchProxy
{
    internal IMultiplayerSession Provider { get; set; } = null!;
    internal IPlayerDirectory Directory { get; set; } = null!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod?.Name == "get_Players" ? Directory : targetMethod!.Invoke(Provider, args);
}
