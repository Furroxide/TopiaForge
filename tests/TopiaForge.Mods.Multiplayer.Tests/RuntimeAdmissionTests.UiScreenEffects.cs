extern alias provider;

using TopiaForge.ModManager;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.ModManager.Tests;
using TopiaForge.ModManager.TestDoubles;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;
using TopiaForge.Worlds;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunScreenEffects()
    {
        ExactEffectProjectionFrames();
        EffectProjectionReplayAndAuthentication();
        ScreenEffectsUseTheirAdmittedAudience();
        ScreenEffectsExpireBeforeAnIncompleteProjection();
        FakeScreenEffectsUseTheSameViewerRules();
        Console.WriteLine("K4 screen effects passed exact record 84 frames, authenticated per-player delivery, and fake viewer rules.");
    }

    private static void ScreenEffectsUseTheirAdmittedAudience()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(230, Sandbox);
        using var host = new ScreenEffectEndpoint(rig.Host, () => rig.Network.Now);
        var targetPeer = rig.AddPeer("Effect viewer", Sandbox);
        using var target = new ScreenEffectEndpoint(targetPeer, () => rig.Network.Now);
        var otherPeer = rig.AddPeer("Other viewer", Sandbox);
        using var other = new ScreenEffectEndpoint(otherPeer, () => rig.Network.Now);
        var oldPeer = rig.AddPeer("Previous kit", Sandbox);
        using var previous = new ScreenEffectEndpoint(oldPeer, () => rig.Network.Now);
        OfferUiContract(oldPeer, InternalUiPresentationContract.IdentityVersion);
        rig.StartHosting(new InternalHostSettings("Screen effect audiences", 6));
        rig.JoinAndWait(targetPeer);
        rig.JoinAndWait(otherPeer);
        rig.JoinAndWait(oldPeer);
        That(rig.Run(() => target.Views.ReadyToDraw && other.Views.ReadyToDraw && previous.Views.ReadyToDraw),
            "Every guest initially receives the inherited effect-free view.");

        var here = host.Player(rig.Host);
        var there = host.Player(targetPeer);
        var previousPlayer = host.Player(oldPeer);
        var fog = VisionFog.Radius(19);
        using var fogLease = NeedEffectLease(host.World.Fog(fog));
        That(rig.Run(() => Nullable.Equals(target.Renderer.Fog, fog) && Nullable.Equals(other.Renderer.Fog, fog) &&
            Nullable.Equals(previous.Renderer.Fog, fog)),
            "The production provider still sends shared fog to v4 and v5 peers.");
        var ledger = host.Views.For(host.Renderer);
        var before = ledger.Version;
        var active = host.Scope.TrackedResourceCount;
        var flash = UiScreenEffect.Flash(UiTone.Danger);
        That(previousPlayer.View.Effect(flash).ErrorCode == ModErrorCode.Unavailable &&
            host.World.Effect(flash).ErrorCode == ModErrorCode.Unavailable &&
            new[] { here, there, previousPlayer }.View().Effect(flash).ErrorCode == ModErrorCode.Unavailable &&
            ledger.Version == before && host.Scope.TrackedResourceCount == active && host.Viewer.LeaseCount == 0,
            "A v4 recipient refuses targeted, shared and mixed-audience effects before any lease or paint changes.");
        That(rig.Host.Control.UiContractVersionOf(there.Id) == UiWireCodec.PolishContractVersion &&
            rig.Host.Control.UiContractVersionOf(previousPlayer.Id) == UiWireCodec.IdentityContractVersion,
            "The admission test uses actual negotiated v5 and v4 peers.");

        var outsider = host.Replication.Bind("io.example.unadmitted",
            new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer), host.Scope);
        That(outsider.PlayerWorldView(host.Renderer, there.Id.Value!).Effect(flash).ErrorCode == ModErrorCode.Unavailable &&
            ledger.Version == before, "An unsigned author cannot submit another package's screen effect.");
        var participant = host.Replication.Bind(Sandbox.Id,
            new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.Participant), host.Scope);
        That(participant.WorldView(host.Renderer).Effect(flash).ErrorCode == ModErrorCode.NotAuthoritative,
            "Participant code cannot author screen effects.");

        target.Viewer.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Off, false, 0f, true), rig.Network.Now);
        using var tinted = NeedEffectLease(there.View.Effect(UiScreenEffect.Tint(UiTone.Primary, .4f, .6f)));
        using var faded = NeedEffectLease(there.View.Effect(UiScreenEffect.Fade(.8f, 200)));
        That(tinted.IsActive && faded.IsActive &&
            rig.Run(() => target.Viewer.Current.FadeOpacity == .8f) && target.Viewer.Current.Tint.Strength == 0f &&
            host.Viewer.LeaseCount == 0 && other.Viewer.LeaseCount == 0 && previous.Viewer.LeaseCount == 0,
            "The signed target alone receives two leases, and its private settings suppress tint while keeping fade.");
        target.Viewer.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Full, true, 1f, true), rig.Network.Now);
        That(target.Viewer.Current.Tint.Strength == .4f && target.Viewer.Current.Desaturation == .6f && tinted.IsActive,
            "A local settings change redraws the held tint without changing its host lease.");

        using var localOnly = NeedEffectLease(here.View.Effect(UiScreenEffect.Fade(.25f, 0)));
        That(host.Viewer.Current.FadeOpacity == .25f && target.Viewer.Current.FadeOpacity == .8f,
            "Host-local player controls use the separately addressed world state.");
        That(AllocationProbe.Measure("settled authenticated screen effect projection", () => target.Views.Run(0f),
            frames: 4096, warmups: 128) == 0, "A settled guest projection allocates zero bytes.");
        That(AllocationProbe.Measure("settled hosted screen effect projection", () => host.Views.Run(0f),
            frames: 4096, warmups: 128) == 0, "A settled host projection allocates zero bytes.");

        using var oneShot = NeedEffectLease(there.View.Effect(flash));
        var repeated = new ViewSnapshot(ScreenEffectEndpoint.WorldId, null, fog, [], ledger.Effects
            .Where(effect => effect.Player == there.Id.Value)
            .Select(effect => new WorldViewEffectRecord(effect.Audience.Envelope!, (ulong)effect.Id, effect.Effect)).ToArray());
        That(rig.Run(() => target.Viewer.Current.FlashesShown == 1) && other.Viewer.Current.FlashesShown == 0,
            "A one-shot starts on the intended guest only.");
        That(rig.Run(() => !oneShot.IsActive && target.Viewer.LeaseCount == 2) && target.Viewer.Current.FlashesShown == 1,
            "The remote flash lease retires itself after one envelope.");
        SendEffectSnapshot(rig.Host, there.Id, repeated);
        rig.Run(() => false, maximumMicros: 100_000);
        That(target.Viewer.LeaseCount == 2 && target.Viewer.Current.FlashesShown == 1 &&
            target.Viewer.Current.FadeOpacity == .8f, "A repeated authenticated snapshot cannot replay the completed flash.");
        faded.Dispose();
        That(rig.Run(() => target.Viewer.Current.FadeOpacity == 0f) && target.Viewer.Current.Tint.Strength == .4f &&
            host.Viewer.Current.FadeOpacity == .25f && Nullable.Equals(target.Renderer.Fog, fog),
            "A removal record retires its own effect and preserves other effects and legacy fog.");

        var validProjection = ledger.Effects.Single(effect => effect.Player == there.Id.Value);
        var badDigest = new UiWireEnvelope(Sandbox.Id, new byte[32], validProjection.Audience.Generation, null, new byte[32]);
        SendEffectSnapshot(rig.Host, there.Id, new ViewSnapshot(ScreenEffectEndpoint.WorldId, null, null, [],
            [new WorldViewEffectRecord(badDigest, (ulong)validProjection.Id + 1_000, UiScreenEffect.Fade(1f, 0))]));
        That(rig.Run(() => targetPeer.Log.Lines.Any(message => message.Contains("last view stays", StringComparison.Ordinal))) &&
            Nullable.Equals(target.Renderer.Fog, fog) && target.Viewer.Current.FadeOpacity == 0f && target.Viewer.Current.Tint.Strength == .4f,
            "A wrong package digest rejects the complete snapshot including its unrelated fog replacement.");

        oldPeer.Control.Leave();
        That(rig.Run(() => !rig.Host.Control.SessionSnapshot.TryGetParticipant(previousPlayer.Id, out var row) || row?.IsConnected != true),
            "The v4 participant leaves before shared K4 admission.");
        using var shared = NeedEffectLease(host.World.Effect(UiScreenEffect.Vignette(UiTone.Warning, .75f)));
        That(host.Views.RequiredEffectUiVersion == UiWireCodec.PolishContractVersion &&
            rig.Run(() => other.Viewer.Current.Vignette.Strength == .75f) && host.Viewer.Current.Vignette.Strength == .75f,
            "A shared persistent lease reaches the supported audience and requires v5 for future admission.");
        var lateLegacy = rig.AddPeer("Late v4 viewer", Sandbox);
        OfferUiContract(lateLegacy, InternalUiPresentationContract.IdentityVersion);
        That(lateLegacy.Control.Join(lateLegacy.Target(), new InternalJoinSettings()).Succeeded &&
            rig.Run(() => lateLegacy.Control.GetStatus().JoinPhase == InternalJoinPhase.Ended) &&
            lateLegacy.Control.GetStatus().ContentProblems.Count != 0,
            "The production admission callback refuses an incompatible future viewer while the world holds shared effects.");
        shared.Dispose();
        That(host.Views.RequiredEffectUiVersion == UiWireCodec.LegacyContractVersion,
            "Retiring the shared lease returns the inherited admission requirement.");
    }

    private static void ScreenEffectsExpireBeforeAnIncompleteProjection()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(231, Sandbox);
        long clockOffset = 0;
        using var host = new ScreenEffectEndpoint(rig.Host, () => rig.Network.Now + clockOffset);
        var peer = rig.AddPeer("Delayed viewer", Sandbox);
        using var guest = new ScreenEffectEndpoint(peer, () => rig.Network.Now);
        rig.StartHosting(new InternalHostSettings("Flash projection deadline", 4));
        rig.JoinAndWait(peer);
        That(rig.Run(() => guest.Views.ReadyToDraw), "The guest is ready before publishing a long snapshot.");
        var player = host.Player(peer);
        using var flash = NeedEffectLease(player.View.Effect(UiScreenEffect.Flash()));
        for (var index = 0; index < 100; index++) _ = NeedEffectLease(player.View.Effect(UiScreenEffect.Tint(UiTone.Accent, .4f)));
        rig.Host.Frame();
        That(flash.IsActive && guest.Viewer.LeaseCount == 0, "Only the first four bounded frames have been sent.");
        clockOffset += UiScreenEffects.LogicalFlashMicros + 1;
        That(rig.Run(() => guest.Viewer.LeaseCount == 100) && !flash.IsActive && guest.Viewer.Current.FlashesShown == 0,
            "The replacement snapshot supersedes incomplete frames without delivering their expired one-shot.");
        That(rig.Run(() => guest.Viewer.Current.Tint.Strength == .4f) && guest.Viewer.Current.FlashesShown == 0,
            "Persistent peers of an expired flash still arrive and settle without replay.");
        using var shadow = NeedEffectLease(guest.World.Effect(UiScreenEffect.Flash()));
        That(shadow.IsActive && guest.Viewer.Current.FlashesShown == 0, "Joined authoritative scripts only receive a local shadow lease.");
        peer.Composition.Disconnect();
        That(!shadow.IsActive, "Detaching the viewer ends even a pending flash shadow lease.");
    }

    private static IViewLease NeedEffectLease(OperationResult<IViewLease> result) =>
        result.TryGetValue(out var lease) ? lease : throw new InvalidOperationException("Effect lease refused: " + result.ErrorCode);

    private static void SendEffectSnapshot(ControlPeer sender, ParticipantId receiver, ViewSnapshot snapshot)
    {
        var channel = sender.Provider.Engine.FindSystemChannel(InternalSystemChannelKind.PerPlayer)!;
        for (var index = 0; index < WorldViewWire.Steps(snapshot); index++)
            That(channel.Send(new ArraySegment<byte>(WorldViewWire.Write(snapshot, index)), InternalSystemTarget.Only(receiver)).Value == 1,
                "The fixture sends its complete snapshot via the existing authenticated per-player channel.");
    }

    private sealed class ScreenEffectEndpoint : IDisposable
    {
        internal const string WorldId = "world-one";
        private readonly WorldViewTests.ViewFixture context = new();
        private readonly FakeModLifetime worldScope = new();
        private readonly PlayerDirectory directory;
        private readonly ControlPeer peer;
        internal readonly MultiplayerReplication Replication;
        internal readonly EffectRenderer Renderer = new();
        internal readonly IWorldView World;
        internal RuntimeWorldViews Views => Replication.Views;
        internal UiScreenEffects Viewer => Views.ScreenEffects;
        internal FakeModLifetime Scope => context.Fake.Lifetime;

        internal ScreenEffectEndpoint(ControlPeer peer, Func<long> clock)
        {
            this.peer = peer;
            var runtime = peer.Composition;
            runtime.Disconnect();
            Replication = new MultiplayerReplication(runtime, clock);
            var presence = MultiplayerPresence.Install(runtime, Replication, new FakePresenceBackend { RecordTrails = false }, clock);
            var players = MultiplayerPlayers.Install(runtime, presence);
            Replication.Players = players;
            var originalRequired = runtime.Host.RequiredSharedUiVersion;
            runtime.Host.RequiredSharedUiVersion = () => Math.Max(originalRequired?.Invoke() ?? UiWireCodec.LegacyContractVersion,
                Views.RequiredEffectUiVersion);
            context.Replication = Replication.Bind(Sandbox.Id,
                new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer), Scope);
            context.ViewReadiness = new WorldReadiness(new WorldSceneIdentity(42, "Workshop"), TransformState.Identity);
            context.ViewLifetime = worldScope;
            var provider = new WorldViewProvider(context, (_, _) => Renderer);
            World = (IWorldView)provider.CreateOwnerFacade(typeof(IWorldView), context);
            That(context.Extensions.Register(World).Succeeded, "The real world facade is available through the consumer context.");
            var owner = players.Bind(Sandbox.Id, true, context.Logger, Scope, context.LocalPlayer, context.Ui, new ModInputActivity());
            owner.ViewContext = context;
            owner.AppearanceProfile = new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer);
            directory = new PlayerDirectory(() => peer.Session.Snapshot, () => 0, owner);
            owner.Directory = directory;
            That(runtime.Connect(), "The real provider attaches the world-view stage.");
            ((IInternalWorldViewFacade)World).Activate(WorldId);
        }

        internal IPlayer Player(ControlPeer target)
        {
            var id = target.Session.Snapshot.LocalParticipantId!.Value;
            That(directory.TryGet(id, out var player), "The production player directory resolves an admitted viewer.");
            return player!;
        }

        public void Dispose()
        {
            peer.Composition.Disconnect();
            directory.Dispose();
            context.Dispose();
            worldScope.Dispose();
        }
    }

    private sealed class EffectRenderer : IInternalWorldViewRenderer
    {
        internal VisionFog? Fog;
        public bool IsAlive { get; private set; } = true;
        public bool FogAvailable => true;
        public bool EnvironmentAvailable => false;
        public IReadOnlyList<string> Presets => Array.Empty<string>();
        public event Action Stopped = delegate { };
        public bool HasPreset(string preset) => false;
        public OperationResult<bool> SetEnvironment(string? preset) => OperationResult<bool>.Success(true);
        public OperationResult<bool> SetFog(VisionFog? fog) { Fog = fog; return OperationResult<bool>.Success(true); }
        public OperationResult<IDisposable> Hide(IEntity entity) => OperationResult<IDisposable>.Failure(ModErrorCode.Unavailable, "No test entity.");
        public void Dispose() { if (IsAlive) { IsAlive = false; Stopped(); } }
    }
}
