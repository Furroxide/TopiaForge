using System.Security.Cryptography;
using TopiaForge.ModManager;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.Multiplayer.TeamNameTagsSample;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunTeamNametagSample()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        var archiveHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(TeamNameTagsSampleMod).Assembly.Location)));
        const string sampleId = "io.github.furroxide.topiaforge.samples.team-name-tags";
        var package = new PackageSpec(sampleId, "0.2.0", archiveHash, "session", "required");
        using var rig = new ControlRig(241, Sandbox, package);
        using var host = new ScreenEffectEndpoint(rig.Host, () => rig.Network.Now);
        var skyPeer = rig.AddPeer("Sky one", Sandbox, package);
        using var sky = new ScreenEffectEndpoint(skyPeer, () => rig.Network.Now);
        var orangePeer = rig.AddPeer("Orange two", Sandbox, package);
        using var orange = new ScreenEffectEndpoint(orangePeer, () => rig.Network.Now);
        var skyMatePeer = rig.AddPeer("Sky two", Sandbox, package);
        using var skyMate = new ScreenEffectEndpoint(skyMatePeer, () => rig.Network.Now);

        rig.StartHosting(new InternalHostSettings("Team name tags", 7));
        rig.JoinAndWait(skyPeer);
        rig.JoinAndWait(orangePeer);
        rig.JoinAndWait(skyMatePeer);
        That(rig.Run(() => sky.Views.ReadyToDraw && orange.Views.ReadyToDraw && skyMate.Views.ReadyToDraw),
            "The real provider admits both teams before starting the sample.");
        var hostId = host.Player(rig.Host).Id;
        var skyId = host.Player(skyPeer).Id;
        var orangeId = host.Player(orangePeer).Id;
        var skyMateId = host.Player(skyMatePeer).Id;

        using var driver = new TeamNametagDriver(rig.Host, host, sampleId);
        using var guestDriver = new TeamNametagDriver(skyPeer, sky, sampleId);
        That(rig.Run(() => Has(host, orangeId, "Orange team", 1) && Has(orange, hostId, "Orange team", 1) &&
            Has(sky, skyMateId, "Sky team", 2) && Has(skyMate, skyId, "Sky team", 2) &&
            Score(sky, hostId, "Orange") && Score(sky, skyMateId, "Sky")),
            "Actual module load decorates only teammates with kit identities and publishes the team scoreboard.");
        That(host.Views.ReadNametag(hostId).Decoration == null && sky.Views.ReadNametag(hostId).Decoration == null &&
            orange.Views.ReadNametag(skyId).Decoration == null && !host.Views.ReadNametag(skyId).HiddenByLease,
            "The host's own tag and both teams' opponent tags receive no decoration.");
        guestDriver.Press();
        rig.Run(() => false, maximumMicros: 80_000);
        That(!host.Views.ReadNametag(skyId).HiddenByLease && !sky.Views.ReadNametag(hostId).HiddenByLease &&
            guestDriver.Context.Ui.Toasts.Count == 0, "A guest input edge cannot take either team's hide leases.");

        driver.Press();
        That(rig.Run(() => BothTeamsHideOpponents()) && Has(host, orangeId, "Orange team", 1) &&
            Has(sky, skyMateId, "Sky team", 2) && driver.Context.Ui.Toasts.Last().Message == "Hiding phase started.",
            "The host input applies hides in both directions and neither team's teammate decoration is suppressed.");

        var latePeer = rig.AddPeer("Orange late join", Sandbox, package);
        using var late = new ScreenEffectEndpoint(latePeer, () => rig.Network.Now);
        rig.JoinAndWait(latePeer);
        var lateId = host.Player(latePeer).Id;
        That(rig.Run(() => late.Views.ReadyToDraw && Has(host, lateId, "Orange team", 1) &&
            Has(late, hostId, "Orange team", 1) && Hidden(late, skyId) && Hidden(sky, lateId) && Score(late, lateId, "Orange")),
            "A late player joins the smaller team, sees its teammates and obtains both current opponent-hide routes.");

        var oldLifetime = NametagRow(rig.Host, orangeId).LifetimeId;
        orangePeer.Control.Leave();
        That(rig.Run(() => !Connected(rig.Host, orangeId)) &&
            host.Views.ReadNametag(orangeId) is { HiddenByLease: false, Decoration: null },
            "The departed admission retires its name-tag projection while its team continues.");
        rig.JoinAndWait(orangePeer);
        That(orangePeer.Session.Snapshot.LocalParticipantId is { } returnedId && returnedId.Equals(orangeId) &&
            NametagRow(rig.Host, orangeId).LifetimeId != oldLifetime &&
            rig.Run(() => Has(host, orangeId, "Orange team", 1) && Has(orange, hostId, "Orange team", 1) &&
                Hidden(sky, orangeId) && Hidden(orange, skyId)),
            "The rejoined participant has a fresh incarnation and receives freshly addressed leases.");

        driver.Press();
        That(rig.Run(() => !Hidden(host, skyId) && !Hidden(sky, hostId) && !Hidden(late, skyId) && !Hidden(sky, lateId)) &&
            Has(sky, skyMateId, "Sky team", 2) && Has(orange, lateId, "Orange team", 1) &&
            driver.Context.Ui.Toasts.Last().Message == "Hiding phase ended.",
            "Ending the phase releases opponent hides on both teams while retaining the teammate badges.");

        using var baseline = new FakeModContext();
        using var baselineUpdate = baseline.Events.SubscribeUpdate(_ => { });
        var dispatchBytes = AllocationProbe.Measure("fake update delivery", () => baseline.Events.RaiseUpdate(0.016f), 4096, 128);
        var driverBytes = AllocationProbe.Measure("settled team sample", driver.Advance, 4096, 128);
        That(driverBytes == dispatchBytes, "The sample adds zero allocations to 4,096 settled update deliveries.");

        driver.Press();
        That(rig.Run(BothTeamsHideOpponents), "The same trigger starts a second hiding phase.");
        driver.Dispose();
        That(rig.Run(() => !Hidden(host, skyId) && !Hidden(sky, hostId) &&
            host.Views.ReadNametag(orangeId).Decoration == null && sky.Views.ReadNametag(skyMateId).Decoration == null &&
            sky.Replication.Players!.Scoreboard.All(column => column.Mod != sampleId)),
            "Scope shutdown retires both leases and removes the Team scoreboard column.");
        Console.WriteLine("Team Name Tags sample passed both provider audiences, late join, same-id replacement, input, cleanup and 0 B above dispatch.");

        bool BothTeamsHideOpponents() => Hidden(host, skyId) && Hidden(host, skyMateId) &&
            Hidden(orange, skyId) && Hidden(sky, hostId) && Hidden(sky, orangeId) && Hidden(skyMate, hostId) &&
            !Hidden(host, orangeId) && !Hidden(sky, skyMateId);

        bool Score(ScreenEffectEndpoint endpoint, ParticipantId player, string team) => endpoint.Replication.Players!.Scoreboard
            .Any(column => column.Mod == sampleId && column.Definition.Id == "team" &&
                column.Values.TryGetValue(player, out var value) && value.Display == team);

        static bool Hidden(ScreenEffectEndpoint endpoint, ParticipantId target) => endpoint.Views.ReadNametag(target).HiddenByLease;

        static bool Has(ScreenEffectEndpoint endpoint, ParticipantId target, string badge, int number)
        {
            var state = endpoint.Views.ReadNametag(target);
            return !state.HiddenByLease && state.Decoration?.Badge == badge && state.Identity?.Number == number;
        }
    }

    private sealed class TeamNametagDriver : IInternalPlayerContext, IDisposable
    {
        private readonly ControlPeer peer;
        private readonly ScreenEffectEndpoint endpoint;
        private readonly TeamNameTagsSampleMod instance = new();
        private bool disposed;

        internal TeamNametagDriver(ControlPeer peer, ScreenEffectEndpoint endpoint, string id)
        {
            this.peer = peer;
            this.endpoint = endpoint;
            Context = new FakeModContext(new ModIdentity(id, "Team Name Tags", SemanticVersion.Parse("0.2.0")));
            var facade = peer.Provider.Engine.CreateFacade(id, Context.Lifetime);
            facade.BindPlayers(this);
            That(Context.Extensions.Register<IMultiplayerSession>(facade).Succeeded, "Bind the real provider to the sample context.");
            instance.Load(Context);
            peer.ModsUpdate = Advance;
        }

        internal FakeModContext Context { get; }

        public IPlayerDirectory CreatePlayers(IMultiplayerSession session, Func<ulong> generation)
        {
            var owner = endpoint.Replication.Players!.Bind(Context.Identity.Id, true, Context.Logger, Context.Lifetime,
                Context.LocalPlayer, Context.Ui, new ModInputActivity());
            owner.AppearanceProfile = new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.Process);
            var directory = new PlayerDirectory(() => session.Snapshot, generation, owner);
            owner.Directory = directory;
            return directory;
        }

        internal void Press() => Context.Input.SetValue("team-tags-hiding", 1f);

        internal void Advance()
        {
            Context.Events.RaiseUpdate(0.016f);
            Context.Input.SetValue("team-tags-hiding", 0f);
            Context.Input.FinishFrame();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            peer.ModsUpdate = null;
            instance.Unload();
            Context.Dispose();
        }
    }
}
