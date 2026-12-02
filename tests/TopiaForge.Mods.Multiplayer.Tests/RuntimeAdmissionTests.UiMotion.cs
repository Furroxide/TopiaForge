using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods.Internal;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunK4MotionWire()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        SurfaceMotionTrailersAreTransactional();
        var parsed = UiThemePackParser.Parse("""
            {"schema":1,"id":"motion-theme","styles":[{"id":"wave","target":"stinger","radius":"card","enter":"pop"}]}
            """u8);
        That(parsed.TryGetValue(out var theme) && theme.MinimumWireVersion == UiWireCodec.PolishContractVersion,
            "The provider test uses an actual v5 stinger descriptor.");
        var catalogue = new AdmittedUiCatalogue(null, new Dictionary<string, UiThemeDescriptor> { ["motion-theme"] = theme! });
        using var rig = new ControlRig(181, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true, catalogue);
        That(host.Ui.Themes.UseTheme(new UiThemeRef("motion-theme")).Succeeded, "Select the admitted v5 descriptor before peers join.");

        var older = rig.AddPeer("Earlier renderer", Sandbox);
        older.UseRuntime(new UncheckedRuntimeHost(older.Runtime, InternalUiPresentationContract.IdentityVersion));
        var modern = rig.AddPeer("Motion renderer", Sandbox);
        using var guest = new UiDeliveryEndpoint(modern, () => rig.Network.Now, author: false, catalogue);
        rig.StartHosting(new InternalHostSettings("Motion compatibility", 4));
        rig.JoinAndWait(older);
        rig.JoinAndWait(modern);
        var legacyTarget = OverlayTarget(rig, host, older);
        var currentTarget = OverlayTarget(rig, host, modern);
        var legacySubscribed = older.Control.OpenSystemChannel(InternalSystemChannelKind.Players);
        That(legacySubscribed.TryGetValue(out var opened), "The v4 test peer can record the authenticated Players stream.");
        using var legacyStream = opened!;
        var named = new UiStingerRequest("Wave clear", style: new UiStyleRef("wave"));

        That(legacyTarget.Ui.ShowStinger(named).ErrorCode == ModErrorCode.Unavailable &&
            host.Stinger(named).ErrorCode == ModErrorCode.Unavailable &&
            host.Ui.StingerPreflights == 0 && host.Ui.LocalStingers.Count == 0 &&
            guest.Ui.RemoteStingers.Count == 0 && !OldReceivedStinger(legacyStream),
            "A v5-only named stinger changes no queue on an older target or mixed shared route.");
        That(currentTarget.Ui.ShowStinger(named).Succeeded && rig.Run(() => guest.Ui.RemoteStingers.Count == 1),
            "A v5 target receives the new style while the v4 peer stays joined.");
        var delivered = guest.Ui.RemoteStingers[0];
        That(delivered.Request.Style?.Id == "wave" && ReferenceEquals(delivered.Theme, theme) &&
            delivered.Theme!.Styles["wave"].Component.Enter == UiTransition.Pop &&
            delivered.Envelope!.DescriptorDigest.Span.SequenceEqual(theme!.Digest.Span) &&
            !OldReceivedStinger(legacyStream), "The addressed renderer receives only the exact admitted style and digest.");

        var request = new UiSurfaceRequest("motion-probe", "Motion probe", "", UiSurfaceKind.Hud, 420f, 110f,
            new UiAnimatedSwitcher("phase", new UiText("Prepare"), "warmup"));
        That(host.Shared(request).ErrorCode == ModErrorCode.Unavailable && host.Ui.LocalSurfaces.Count == 0 &&
            legacyTarget.Ui.CreateSurface(request).ErrorCode == ModErrorCode.Unavailable,
            "A retained switcher starts no local surface or remote commit when the required recipient is v4.");

        That(rig.Host.Control.Kick(legacyTarget.Id, "Continue with the v5 test viewer.").Succeeded &&
            rig.Run(() => (host.Players.Channel?.GetGeneration(legacyTarget.Id) ?? 0) == 0),
            "Retire the v4 stream before checking the shared version 5 route.");
        var compatible = new UiStingerRequest("New wave", style: new UiStyleRef("wave"));
        That(host.Stinger(compatible).Succeeded &&
            rig.Run(() => guest.Ui.RemoteStingers.Count == 2) && host.Ui.LocalStingers.Count == 1,
            "Once all compatible viewers can render the style, the host and guest each see the shared update.");
        Console.WriteLine("K4 motion uses transactional v5 gating and the exact addressed or shared stinger descriptor.");
    }

    private static void SurfaceMotionTrailersAreTransactional()
    {
        using var rig = new ControlRig(189, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true);
        var older = rig.AddPeer("Earlier surface renderer", Sandbox);
        older.UseRuntime(new UncheckedRuntimeHost(older.Runtime, InternalUiPresentationContract.IdentityVersion));
        var modern = rig.AddPeer("Surface renderer", Sandbox);
        using var guest = new UiDeliveryEndpoint(modern, () => rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Shell motion compatibility", 4));
        rig.JoinAndWait(older);
        rig.JoinAndWait(modern);
        var legacyTarget = OverlayTarget(rig, host, older);
        var currentTarget = OverlayTarget(rig, host, modern);
        var legacy = Overlay("Stock", new UiText("Retained status"));
        var outgoing = Overlay("Authored", new UiText("Authored status")).WithTransition(UiTransition.SlideUp, UiTransition.Fade);
        var hud = SizedHud("Motion HUD", new UiText("HUD status")).WithTransition(UiTransition.Fade, UiTransition.SlideLeft);
        using var stock = (MirroredHudPresenter)host.Shared(legacy).Value!;
        That(rig.Run(() => guest.Ui.Surfaces.ContainsKey("Stock")) &&
            guest.Ui.Surfaces["Stock"].Request is { Enter: UiTransition.SlideUp, Exit: UiTransition.Fade, ExplicitTransition: null } &&
            host.Players.Presentation!.RequiredUiVersion == UiWireCodec.ControlsContractVersion,
            "A v5 viewer keeps the implicit K2 overlay and both public getters on a mixed audience.");
        That(legacyTarget.Ui.CreateSurface(outgoing).ErrorCode == ModErrorCode.Unavailable &&
            legacyTarget.Ui.CreateSurface(hud).ErrorCode == ModErrorCode.Unavailable &&
            host.Shared(outgoing).ErrorCode == ModErrorCode.Unavailable && host.Shared(hud).ErrorCode == ModErrorCode.Unavailable &&
            host.Ui.LocalSurfaces.Count == 1 && guest.Ui.Surfaces.Count == 1,
            "An explicit v5 shell refuses v4 targets and mixed shared audiences before either viewer changes.");
        using var addressed = (RemoteUiSurface)currentTarget.Ui.CreateSurface(outgoing).Value!;
        That(rig.Run(() => guest.Ui.Surfaces.ContainsKey("Authored")), "A supported addressed viewer receives the shell trailer.");
        var observed = guest.Ui.Surfaces["Authored"];
        That(observed.Request.ExplicitTransition == (UiTransition.SlideUp, UiTransition.Fade) && observed.Theme.Envelope != null,
            "The receiver creates an explicit overlay even when its values equal the implicit getters.");
        var envelope = observed.Theme.Envelope!;
        RejectTarget(writer =>
        {
            writer[^2] = 8;
            return writer;
        }, outgoing);
        RejectTarget(writer =>
        {
            writer[^1] = 8;
            return writer;
        }, outgoing);
        RejectTarget(static writer => writer, outgoing.WithTransition(UiTransition.None));
        That(addressed.SetContent(new UiText("Next genuine status")).Succeeded &&
            rig.Run(() => observed.ReceivedContent is UiText { Text: "Next genuine status" }),
            "A genuine addressed revision still commits after both invalid presets and an immutable-option change.");

        var repeatRequest = SizedHud("Repeat motion", new UiText("Relay ready.", id: "motion-hud-text"))
            .WithTransition(UiTransition.SlideUp, UiTransition.Fade);
        using var repeatingHud = (RemoteUiSurface)currentTarget.Ui.CreateSurface(repeatRequest).Value!;
        That(rig.Run(() => guest.Ui.Surfaces.ContainsKey("Repeat motion")), "The paired HUD reaches the authenticated guest.");
        var retained = guest.Ui.Surfaces["Repeat motion"];
        var retainedEnvelope = retained.Theme.Envelope;
        var revision = repeatingHud.Revision;
        repeatingHud.Hide();
        That(rig.Run(() => !retained.IsVisible), "Addressed Hide reaches the existing native presenter boundary.");
        repeatingHud.Show();
        That(rig.Run(() => retained.IsVisible) && ReferenceEquals(retained, guest.Ui.Surfaces["Repeat motion"]) &&
            ReferenceEquals(retainedEnvelope, retained.Theme.Envelope) && repeatingHud.Revision == revision,
            "The paired HUD reopens on the original authorized route and retained v5 options.");

        That(rig.Host.Control.Kick(legacyTarget.Id, "Continue with the v5 test viewer.").Succeeded &&
            rig.Run(() => (host.Players.Channel?.GetGeneration(legacyTarget.Id) ?? 0) == 0), "Retire the old surface viewer.");
        using var shared = (MirroredHudPresenter)host.Shared(hud).Value!;
        That(rig.Run(() => guest.Ui.Surfaces.ContainsKey("Motion HUD")) &&
            guest.Ui.Surfaces["Motion HUD"].Request.ExplicitTransition == (UiTransition.Fade, UiTransition.SlideLeft) &&
            host.Players.Presentation!.RequiredUiVersion == UiWireCodec.PolishContractVersion,
            "The v5 shared HUD carries both presets after the last incompatible recipient leaves.");
        var sharedHud = guest.Ui.Surfaces["Motion HUD"];
        var sharedStock = guest.Ui.Surfaces["Stock"];
        var updatedStock = WholeSharedRecord(stock.Payload!, UiSurfaceKind.Overlay, new UiText("Uncommitted status"),
            sharedStock.Theme.Envelope);
        RejectShared(8);
        RejectShared((byte)UiTransition.Fade);
        That(stock.SetContent(new UiText("New stock")).Succeeded && shared.SetContent(new UiText("New HUD")).Succeeded &&
            rig.Run(() => sharedStock.ReceivedContent is UiText { Text: "New stock" } &&
                sharedHud.ReceivedContent is UiText { Text: "New HUD" }),
            "The complete valid baseline still commits after invalid candidates.");

        using var initialHidden = host.Shared(Overlay("Hidden v5", new UiText("Later")).WithTransition(UiTransition.Fade)).Value!;
        initialHidden.Hide();
        That(rig.Run(() => guest.Ui.Surfaces.ContainsKey("Hidden v5")) &&
            guest.Ui.Surfaces["Hidden v5"].Request.StartsHidden && !guest.Ui.Surfaces["Hidden v5"].IsVisible,
            "An initially hidden explicit baseline cannot animate an entry and exit on the new viewer.");

        void RejectTarget(Func<byte[], byte[]> mutate, UiSurfaceRequest candidate)
        {
            var writer = new WorldWireWriter(MultiplayerPlayers.MaximumMessageBytes);
            writer.Begin(10); writer.WriteString(Sandbox.Id); writer.WriteString(currentTarget.Id.Value);
            writer.WriteVarUInt(addressed.Token); writer.WriteVarUInt(addressed.Revision + 1);
            UiWireCodec.WriteTargetedSurfaceBody(writer, candidate, "Uncommitted body", true,
                new UiText("Uncommitted content"), guest.Players.UiClockEpoch, retained: false, envelope);
            var rejected = guest.Players.Rejected;
            var bytes = mutate(writer.Segment.AsSpan().ToArray());
            That(host.Players.Channel!.Send(new ArraySegment<byte>(bytes), InternalSystemTarget.Only(currentTarget.Id)).Succeeded &&
                rig.Run(() => guest.Players.Rejected > rejected) &&
                observed.ReceivedContent is UiText { Text: "Authored status" } && ReferenceEquals(observed.Theme.Envelope, envelope),
                "A malformed or changed addressed trailer cannot commit content, ownership or a newer revision.");
        }

        void RejectShared(byte exit)
        {
            var invalid = shared.Payload!.ToArray();
            invalid[^1] = exit;
            var frame = new WorldWireWriter(MultiplayerPlayers.MaximumMessageBytes);
            frame.Begin(30); frame.WriteString(""); frame.WriteVarUInt(ulong.MaxValue); frame.WriteVarUInt(2);
            frame.WriteBytes(updatedStock); frame.WriteBytes(invalid); frame.WriteVarUInt(0);
            var rejected = guest.Players.Rejected;
            That(host.Players.Channel!.Send(frame.Segment, InternalSystemTarget.Only(currentTarget.Id)).Succeeded &&
                rig.Run(() => guest.Players.Rejected > rejected) &&
                sharedStock.ReceivedContent is UiText { Text: "Retained status" } &&
                sharedHud.ReceivedContent is UiText { Text: "HUD status" },
                "One invalid shared trailer preserves the entire preceding canvas baseline.");
        }
    }
}
