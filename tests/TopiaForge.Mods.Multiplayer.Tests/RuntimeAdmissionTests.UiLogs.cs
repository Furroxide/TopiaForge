using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunLogWire()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(204, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true);
        var previous = rig.AddPeer("Controls version", Sandbox);
        using var legacy = new UiDeliveryEndpoint(previous, () => rig.Network.Now, author: false);
        OfferUiContract(previous, InternalUiPresentationContract.ControlsVersion);
        var peer = rig.AddPeer("Log version", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Mixed log versions", 6));
        rig.JoinAndWait(previous);
        rig.JoinAndWait(peer);
        var oldTarget = OverlayTarget(rig, host, previous);
        var target = OverlayTarget(rig, host, peer);
        var original = new UiText("Earlier content", UiTextStyle.Label);
        using var oldWindow = (RemoteUiSurface)oldTarget.Ui.CreateSurface(Request("legacy", "Earlier window", original)).Value!;
        using var shared = (MirroredHudPresenter)host.Shared(Request("shared", "Shared log", original, UiSurfaceKind.Hud)).Value!;
        That(rig.Run(() => legacy.Ui.Surfaces.Count == 2 && guest.Ui.Surfaces.ContainsKey("Shared log")),
            "The mixed session first admits its established content.");
        var oldRevision = oldWindow.Revision;
        var oldShared = shared.Encoded;
        var time = host.Ui.ClockTime;
        var originalEntry = new UiLogEntry(time + 1.5d, "<b>Gate opened</b>", new UiSpeaker("Relay", new UiIdentityRef("sky")),
            UiTone.Success, new[] { new UiLogTag("Pass", UiPaintRole.Success), new UiLogTag("Signal", UiPaintRole.Surface) }, "gate");
        var log = new UiLog(new[] { originalEntry, new UiLogEntry(time + 76.25d, "Uplink ready", id: "uplink") },
            time, visibleRows: 2, newestFirst: true, id: "relay-log");

        var refused = oldTarget.Ui.CreateSurface(Request("unavailable", "Unavailable log", log));
        That(IsIdentityRefusal(refused.ErrorCode, refused.ErrorMessage) &&
            oldWindow.SetContent(log).ErrorCode == ModErrorCode.Unavailable &&
            shared.SetContent(log).ErrorCode == ModErrorCode.Unavailable &&
            ReferenceEquals(oldWindow.Content, original) && oldWindow.Revision == oldRevision &&
            ReferenceEquals(shared.Content, original) && ReferenceEquals(shared.Encoded?.Bytes, oldShared?.Bytes),
            "Neither a v3 addressed request nor a mixed shared replacement commits any of the new log.");

        using var window = (RemoteUiSurface)target.Ui.CreateSurface(Request("addressed", "Addressed log", log)).Value!;
        That(rig.Run(() => guest.Ui.Surfaces.ContainsKey("Addressed log")) &&
            !legacy.Ui.Surfaces.ContainsKey("Addressed log") &&
            guest.Ui.Surfaces["Addressed log"].Theme.Envelope?.OwnerPackageId == Sandbox.Id,
            "Only the admitted compatible recipient sees the addressed window under its authenticated owner.");
        var actual = (UiLog)guest.Ui.Surfaces["Addressed log"].Surface.Content!;
        That(actual is { Id: "relay-log", VisibleRows: 2, NewestFirst: true } && actual.Origin == time &&
            actual.Entries.Count == 2 && actual.Entries[0].At == time + 1.5d &&
            actual.Entries[0].Text == "<b>Gate opened</b>" && actual.Entries[0].Tone == UiTone.Success &&
            actual.Entries[0].Id == "gate" && Equals(actual.Entries[0].Speaker, originalEntry.Speaker) &&
            actual.Entries[0].Tags.SequenceEqual(originalEntry.Tags) && actual.ElapsedAt(1) == "1:16",
            "The exact immutable entry, speaker, palette identity, tags and elapsed timestamps survive delivery.");

        var budgetOverflow = new UiLog(Enumerable.Range(0, 512).Select(index =>
            new UiLogEntry(time + index, new string('m', 100), id: index.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            time, visibleRows: 2, id: "relay-log");
        var revision = window.Revision;
        That(window.SetContent(budgetOverflow).ErrorCode == ModErrorCode.RateLimited &&
            ReferenceEquals(window.Content, log) && ReferenceEquals(actual, guest.Ui.Surfaces["Addressed log"].Surface.Content) &&
            window.Revision == revision, "An oversized recognized v4 log refuses without replacing the existing addressable tree.");

        var settled = AllocationProbe.Measure("settled addressed log", () =>
        {
            if (!window.SetContent(log).Succeeded) throw new InvalidOperationException("Unchanged log update failed.");
        }, frames: 4096, warmups: 128);
        That(settled == 0 && window.Revision == revision, "A settled log tree makes no allocation or new publication.");

        previous.Control.Leave();
        That(rig.Run(() => !rig.Host.Control.SessionSnapshot.TryGetParticipant(oldTarget.Id, out var old) || !old!.IsConnected),
            "The incompatible recipient leaves the authenticated stream.");
        var retained = guest.Ui.Surfaces["Shared log"];
        That(shared.SetContent(log).Succeeded && rig.Run(() => retained.Surface.Content is UiLog received &&
            received.Entries[0].Id == originalEntry.Id && received.Entries[0].Tags.SequenceEqual(originalEntry.Tags)) &&
            ReferenceEquals(retained, guest.Ui.Surfaces["Shared log"]), "The same shared native-boundary handle accepts v4 once all recipients support it.");
        Console.WriteLine("K3 Log negotiated v3 refusal, addressed and shared v4 routes, transactional budgets and 4,096 settled updates at 0 B.");

        static UiSurfaceRequest Request(string id, string title, UiNode content, UiSurfaceKind kind = UiSurfaceKind.Window) =>
            new(id, title, string.Empty, kind, 660, 420, content);
    }
}
