using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunNametags()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        ExactNametagProjectionFrames();
        NametagsUseTheirAdmittedAudience();
        NametagsRetireTheirExactParticipants();
        NametagsBindTheRosterAtWireArrival();
        NametagsDiscardAnIncompleteRetiredDecoration();
        NametagProjectionKeepsTheLastAuthenticatedView();
        Console.WriteLine("K4 name tags passed exact records 85/86, authenticated viewer privacy, lifecycle, and 0 B settled reads.");
    }

    private static void NametagsUseTheirAdmittedAudience()
    {
        using var rig = new ControlRig(236, Sandbox);
        using var host = new ScreenEffectEndpoint(rig.Host, () => rig.Network.Now);
        var addressedPeer = rig.AddPeer("Name-tag viewer", Sandbox);
        using var addressed = new ScreenEffectEndpoint(addressedPeer, () => rig.Network.Now);
        var subjectPeer = rig.AddPeer("Name-tag subject", Sandbox);
        using var subject = new ScreenEffectEndpoint(subjectPeer, () => rig.Network.Now);
        var oldPeer = rig.AddPeer("Legacy viewer", Sandbox);
        using var legacy = new ScreenEffectEndpoint(oldPeer, () => rig.Network.Now);
        OfferUiContract(oldPeer, InternalUiPresentationContract.IdentityVersion);

        var pack = UiThemePackParser.Parse(File.ReadAllBytes(Path.Combine(NetworkFixtures.RepositoryRoot(), "mods",
            "TopiaForge.UiGallery", "ui", "themes", "survival-identities.json"))).Value!;
        var catalogue = new AdmittedUiCatalogue(null, new Dictionary<string, UiThemeDescriptor> { [pack.Id] = pack });
        addressedPeer.Runtime.Inventory.Packages.Single(package => package.Manifest.Id == Sandbox.Id).Manifest.AdmittedUi = catalogue;

        rig.StartHosting(new InternalHostSettings("Private name tags", 7));
        rig.JoinAndWait(addressedPeer);
        rig.JoinAndWait(subjectPeer);
        rig.JoinAndWait(oldPeer);
        That(rig.Run(() => addressed.Views.ReadyToDraw && subject.Views.ReadyToDraw && legacy.Views.ReadyToDraw),
            "All viewers receive their existing world view on the established private route.");

        using var scope = new FakeModLifetime();
        var themed = new ThemeProbe(scope, catalogue);
        That(themed.Themes.UseTheme(new UiThemeRef(pack.Id)).Succeeded, "The exact mod author scope selects its Survival identity palette.");
        using var directory = NametagDirectory(host, rig.Host, scope, themed, ModExecutionContext.GamemodeServer);
        var here = NametagPlayer(directory, rig.Host);
        var viewer = NametagPlayer(directory, addressedPeer);
        var other = NametagPlayer(directory, subjectPeer);
        var previous = NametagPlayer(directory, oldPeer);
        var before = scope.TrackedResourceCount;
        var full = new NametagDecoration("Scout", UiTone.Success, new UiIdentityRef("pine"), UiGlyph.Flag);
        That(new[] { here, viewer, previous }.Nametags().Hide([other]).ErrorCode == ModErrorCode.Unavailable &&
            previous.Nametags.Decorate(other, full).ErrorCode == ModErrorCode.Unavailable &&
            scope.TrackedResourceCount == before && !host.Views.ReadNametag(other.Id).HiddenByLease &&
            !addressed.Views.ReadNametag(other.Id).HiddenByLease,
            "A mixed v4/v5 batch refuses every affected viewer before starting a lease, including the host.");
        That(addressed.Player(addressedPeer).Nametags.Hide().ErrorCode == ModErrorCode.NotAuthoritative,
            "A connected guest cannot author even its local private projection.");
        using var participantScope = new FakeModLifetime();
        using var participant = NametagDirectory(host, rig.Host, participantScope, themed, ModExecutionContext.Participant);
        That(NametagPlayer(participant, addressedPeer).Nametags.Hide().ErrorCode == ModErrorCode.NotAuthoritative,
            "Participant code on the host cannot author the team's tags.");
        using var foreignScope = new FakeModLifetime();
        using var foreign = NametagDirectory(host, rig.Host, foreignScope, themed, ModExecutionContext.GamemodeServer, "io.example.unadmitted");
        That(NametagPlayer(foreign, addressedPeer).Nametags.Hide().ErrorCode == ModErrorCode.Unavailable &&
            viewer.Nametags.Decorate(NametagPlayer(foreign, subjectPeer), full).ErrorCode == ModErrorCode.InvalidArgument,
            "An unadmitted package and a player handle from a different consuming scope each refuse before sending a view.");

        var observer = host.Player(rig.Host).Id;
        var personalFog = VisionFog.Radius(21);
        SendEffectSnapshot(rig.Host, other.Id, new ViewSnapshot(ScreenEffectEndpoint.WorldId, null, personalFog, []));
        That(rig.Run(() => Nullable.Equals(subject.Renderer.Fog, personalFog)), "The bystander receives its distinct prior baseline.");
        var bystanderChannel = subjectPeer.Provider.Engine.FindSystemChannel(InternalSystemChannelKind.PerPlayer)!;
        var previousChannel = oldPeer.Provider.Engine.FindSystemChannel(InternalSystemChannelKind.PerPlayer)!;
        var bystanderReceipt = bystanderChannel.GetStatistics().Received;
        var legacyReceipt = previousChannel.GetStatistics().Received;
        using var first = NeedEffectLease(viewer.Nametags.Decorate(other, full));
        That(rig.Run(() => addressed.Views.ReadNametag(other.Id).Decoration?.Badge == "Scout"),
            "Only the named recipient resolves the scoped decoration.");
        That(addressed.Views.ReadNametag(other.Id).Identity is { Number: 4, Pattern: UiIdentityPattern.Stripes } pine &&
            pine.Color.Equals(new UiThemeColor(0x28, 0x63, 0x52)) &&
            host.Views.ReadNametag(other.Id).Decoration == null && subject.Views.ReadNametag(other.Id).Decoration == null &&
            legacy.Views.ReadNametag(other.Id).Decoration == null && subject.Views.ReadNametag(observer).Decoration == null,
            "The receiver uses the exact author's palette and every unintended viewer retains its original tags.");
        That(themed.Themes.UseTheme(null).Succeeded, "Future decorations can use the scope's reset selection.");
        using var unknown = NeedEffectLease(viewer.Nametags.Decorate(other,
            new NametagDecoration(identity: new UiIdentityRef("unknown-entry"))));
        That(rig.Run(() => addressed.Views.ReadNametag(other.Id).Decoration?.Identity?.Id == "unknown-entry") &&
            addressed.Views.ReadNametag(other.Id) is { Identity: null, Decoration: { Badge: null, Marker: null } },
            "The most recent lease wins whole, and an unresolved identity uses the shared neutral swatch.");
        unknown.Dispose();
        That(rig.Run(() => addressed.Views.ReadNametag(other.Id).Identity?.Number == 4),
            "Removing the newest lease restores the still-live older authored palette.");

        using var hidden = NeedEffectLease(viewer.Nametags.Hide([other]));
        using var extra = NeedEffectLease(viewer.Nametags.Hide([other]));
        That(rig.Run(() => addressed.Views.ReadNametag(other.Id).HiddenByLease) &&
            addressed.Views.ReadNametag(other.Id).Decoration == null && !subject.Views.ReadNametag(observer).HiddenByLease,
            "Any live addressed hide suppresses the entire decoration on the intended recipient.");
        hidden.Dispose();
        rig.Run(() => false, maximumMicros: 80_000);
        That(addressed.Views.ReadNametag(other.Id).HiddenByLease, "Removing one overlapping hide leaves the other one in force.");
        extra.Dispose();
        That(rig.Run(() => addressed.Views.ReadNametag(other.Id).Decoration?.Marker == UiGlyph.Flag) &&
            Nullable.Equals(subject.Renderer.Fog, personalFog),
            "Removal restores the underlying marker and leaves a non-addressed recipient's view projection unchanged.");

        var oldWorldView = addressed.Views.ReadNametag(other.Id);
        That(AllocationProbe.Measure("settled viewer name-tag lookup", () => addressed.Views.ReadNametag(other.Id), 4096, 128) == 0 &&
            AllocationProbe.Measure("settled name-tag world host delivery", () => host.Views.Run(0), 4096, 128) == 0 &&
            oldWorldView.Decoration != null, "The admitted headless renderer read and an idle host view allocate zero bytes.");

        for (var index = 0; index < 256; index++) _ = NeedEffectLease(here.Nametags.Hide());
        var credits = scope.TrackedResourceCount;
        That(new[] { viewer, here }.Nametags().Hide([other]).ErrorCode == ModErrorCode.RateLimited &&
            scope.TrackedResourceCount == credits && !addressed.Views.ReadNametag(other.Id).HiddenByLease,
            "A full per-viewer hide bucket refuses a mixed-capacity batch without using room on another recipient.");
        for (var index = 0; index < 256; index++) _ = NeedEffectLease(here.Nametags.Decorate(other, full));
        That(here.Nametags.Decorate(other, full).ErrorCode == ModErrorCode.RateLimited,
            "The independent decoration bucket also stops at 256 live leases.");
        scope.Dispose();
        That(!first.IsActive && rig.Run(() => addressed.Views.ReadNametag(other.Id).Decoration == null) &&
            !host.Views.ReadNametag(other.Id).HiddenByLease && Nullable.Equals(subject.Renderer.Fog, personalFog) &&
            bystanderChannel.GetStatistics().Received == bystanderReceipt && previousChannel.GetStatistics().Received == legacyReceipt,
            "Scope retirement and other changes send zero new frames to either unaddressed v5 or v4 bystander.");
    }

    private static PlayerDirectory NametagDirectory(ScreenEffectEndpoint node, ControlPeer peer, FakeModLifetime scope,
        IUiService ui, ModExecutionContext execution, string? package = null)
    {
        var owner = node.Replication.Players!.Bind(package ?? Sandbox.Id, true, new CapturedModLogger(), scope,
            new FakeLocalPlayerService(scope), ui, new ModInputActivity());
        owner.AppearanceProfile = new ModNetProfile(ModNetworkClass.Shared, execution);
        var directory = new PlayerDirectory(() => peer.Session.Snapshot, () => 0, owner);
        owner.Directory = directory;
        return directory;
    }

    private static IPlayer NametagPlayer(PlayerDirectory directory, ControlPeer peer)
    {
        That(directory.TryGet(peer.Session.Snapshot.LocalParticipantId!.Value, out var player), "The fixture has a real player handle in the consuming scope.");
        return player!;
    }
}
