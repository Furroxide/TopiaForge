using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class WorldViewTests
    {
        internal static void RunLabelReads()
        {
            assertions = 0; PlayerLabelReads();
            Console.WriteLine("Read-only player labels passed: " + assertions + " assertions (directory, fallback, replacement and reconnect authority).");
        }
        internal static void AnchoredPlayerLabels(Func<IEntity?> readCurrent, Func<IEntity, bool> matchesCurrent,
            Func<IEntity> replace, Func<int> registrations, bool directory)
        {
            var rig = new PresenceRig(); var host = rig.Host;
            host.Backend.LocalPlayerEntitySource = readCurrent;
            host.Backend.LocalPlayerIdentity = matchesCurrent;
            try
            {
                if (directory)
                {
                    host.Runtime.Disconnect();
                    host.Replication.Players = MultiplayerPlayers.Install(host.Runtime, host.Presence);
                    host.Runtime.Connect();
                }
                rig.HostWith(0); rig.Frames(4);
                using var renderer = new LabelReadRenderer();
                host.Replication.Views.Activate(new AvatarBinding(host.World!, renderer));
                using var lifetime = new FakeModLifetime();
                var seam = host.Replication.Bind("example.mode", new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer), lifetime);
                using var ui = new LabelReadReceiver(); _ = new NetUiService(ui, seam);
                var old = host.Backend.LocalPlayerEntity!;
                using var hide = Lease(seam.PlayerWorldView(renderer, host.Id.Value).Hide(old));
                var names = (IDictionary)typeof(RuntimeWorldViews).GetField("names", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host.Replication.Views)!;
                var named = names[old]!;
                var root = named.GetType().GetField("Root", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var candidate = replace();
                var unrelated = new FakeEntity("visible", "Visible", Vec3.Zero);
                var calls = registrations(); var reads = host.Backend.LocalPlayerEntityReads;
                Check(!ui.Visible(candidate) && ui.Visible(unrelated), "anchored replacement label must be hidden before refresh");
                for (var warm = 0; warm < 100; warm++) { ui.Visible(candidate); ui.Visible(unrelated); }
                var before = GC.GetAllocatedBytesForCurrentThread(); var correct = true;
                for (var read = 0; read < 10000; read++) correct &= !ui.Visible(candidate) && ui.Visible(unrelated);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Check(correct && allocated == 0 && registrations() == calls && host.Backend.LocalPlayerEntityReads == reads
                    && ReferenceEquals(root.GetValue(named), old), "anchored label reads must preserve zero allocation, registry and retained-root state");
                host.Replication.Views.For(renderer).RefreshLocal();
                Check(registrations() > calls && ReferenceEquals(root.GetValue(named), candidate) && !ui.Visible(candidate),
                    "normal refresh must select the same anchored player root as presentation reads");
            }
            finally { foreach (var node in rig.All) node.Runtime.Disconnect(); }
        }
        private static void PlayerLabelReads()
        {
            foreach (var directory in new[] { true, false }) PlayerLabelReads(directory);
        }
        private static void PlayerLabelReads(bool directory)
        {
            var rig = new PresenceRig();
            var host = rig.Host;
            if (directory)
            {
                host.Runtime.Disconnect();
                host.Replication.Players = MultiplayerPlayers.Install(host.Runtime, host.Presence);
                host.Runtime.Connect();
            }
            rig.HostWith(1); rig.Frames(20);
            using var renderer = new LabelReadRenderer();
            host.Replication.Views.Activate(new AvatarBinding(host.World!, renderer));
            using var scope = new FakeModLifetime();
            var seam = host.Replication.Bind("example.mode", new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer), scope);
            using var ui = new LabelReadReceiver();
            _ = new NetUiService(ui, seam);
            var old = host.Backend.LocalPlayerEntity!;
            using var hide = Lease(seam.PlayerWorldView(renderer, host.Id.Value).Hide(old));
            var names = (IDictionary)typeof(RuntimeWorldViews).GetField("names", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host.Replication.Views)!;
            var named = names[old]!;
            var root = named.GetType().GetField("Root", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var replacement = host.Backend.ReplaceLocalPlayer();
            var unrelated = new FakeEntity("visible", "Visible", Vec3.Zero);
            var reads = host.Backend.LocalPlayerEntityReads;
            Check(ui.Visible(unrelated) && !ui.Visible(replacement), "player label read compares the supplied current root before refresh");
            Check(host.Backend.LocalPlayerEntityReads == reads && ReferenceEquals(root.GetValue(named), old),
                "unrelated and replacement label reads neither resolve the local player nor advance its retained root");
            for (var warm = 0; warm < 100; warm++) { ui.Visible(unrelated); ui.Visible(replacement); }
            var before = GC.GetAllocatedBytesForCurrentThread();
            var correct = true;
            for (var read = 0; read < 10000; read++) correct &= ui.Visible(unrelated) && !ui.Visible(replacement);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(correct && allocated == 0 && host.Backend.LocalPlayerEntityReads == reads && ReferenceEquals(root.GetValue(named), old),
                "directory and fallback label reads allocate zero bytes and preserve resolver state");
            var saved = host.Control.SessionSnapshot;
            host.Control.SnapshotOverride = LabelSnapshot(saved, host.Id, lifetime: Guid.NewGuid());
            host.Presence.Reconcile(rig.Clock.Read());
            Check(ui.Visible(replacement) == directory, "directory names reject stale connection lifetimes while fallback names follow a same-key reconnect");
            host.Control.SnapshotOverride = LabelSnapshot(saved, host.Id, connected: false);
            Check(ui.Visible(replacement), "disconnected admission cannot adopt a new root from a label read");
            host.Control.SnapshotOverride = LabelSnapshot(saved, host.Id, key: new MultiplayerPlayerKey("other-key"));
            Check(ui.Visible(replacement), "player key replacement cannot borrow the preceding named hide");
            var otherId = new ParticipantId("other-player");
            host.Control.SnapshotOverride = new MultiplayerSessionSnapshot(saved.Id, saved.State, saved.ProcessKind, saved.ExecutionSides,
                otherId, new[] { new MultiplayerParticipant(otherId, "Other", true, true, true, MultiplayerConnectionQuality.Unknown,
                    null, new MultiplayerPlayerKey("other-player-key"), Guid.NewGuid()) }, saved.Tick, saved.Seed, otherId, saved.EndReason);
            Check(ui.Visible(replacement), "another participant cannot borrow the admitted player's hide");
            host.Control.SnapshotOverride = LabelSnapshot(saved, host.Id, session: new MultiplayerSessionId("other-session"));
            Check(ui.Visible(replacement), "network session replacement cannot borrow the preceding named hide");
            host.Control.SnapshotOverride = saved;
            host.Presence.Reconcile(rig.Clock.Read());
            var world = host.World; host.World = "other-world";
            Check(ui.Visible(replacement), "a label cannot borrow the player's root from another world"); host.World = world;
            Check(host.Backend.LocalPlayerEntityReads == reads && ReferenceEquals(root.GetValue(named), old),
                "refused authority comparisons leave player lookup state unchanged");
            host.Replication.Views.For(renderer).RefreshLocal();
            Check(host.Backend.LocalPlayerEntityReads > reads && ReferenceEquals(root.GetValue(named), replacement) && !ui.Visible(replacement),
                "normal refresh remains responsible for resolving and retaining the replacement root");
            // A real remote avatar reconnect exercises the retained native root and the normal name refresh.
            var subject = rig.Players[0];
            var avatar = host.AvatarOf(subject)!.Entity;
            using var remote = Lease(seam.PlayerWorldView(renderer, host.Id.Value).Hide(avatar));
            rig.Network.LoseLink(subject.Control); rig.Frames(2);
            Check(!ui.Visible(avatar), "existing native hold remains hidden through reconnect grace");
            rig.Network.Restore(subject.Control); rig.Frames(12);
            Check(!ui.Visible(host.AvatarOf(subject)!.Entity), "same-key reconnect keeps the authoritative hidden player after normal refresh");
            foreach (var node in rig.All) node.Runtime.Disconnect();
        }
        private static MultiplayerSessionSnapshot LabelSnapshot(MultiplayerSessionSnapshot source, ParticipantId changed,
            Guid? lifetime = null, MultiplayerPlayerKey? key = null, bool? connected = null, MultiplayerSessionId? session = null) =>
            new MultiplayerSessionSnapshot(session ?? source.Id, source.State, source.ProcessKind, source.ExecutionSides,
                source.LocalParticipantId, source.Participants.Select(p => p.Id.Equals(changed)
                    ? new MultiplayerParticipant(p.Id, p.DisplayName, p.IsLocal, connected ?? p.IsConnected, p.IsHost, p.Quality,
                        p.PingMilliseconds, key ?? p.PlayerKey, lifetime ?? p.LifetimeId) : p).ToArray(), source.Tick, source.Seed, source.HostParticipantId, source.EndReason);
        private sealed class LabelReadReceiver : IUiService, IEntityLabelViewReceiver, IDisposable
        {
            private readonly FakeModContext context = new FakeModContext();
            internal Func<IEntity, bool> Visible = null!;
            public void FollowEntityView(Func<IEntity, bool> visible) => Visible = visible;
            public UiAccessibilityPreferences Accessibility => context.Ui.Accessibility;
            public OperationResult<UiAccessibilityPreferences> ApplyAccessibility(UiAccessibilityPreferences preferences) => context.Ui.ApplyAccessibility(preferences);
            public OperationResult<IUiSurface> CreateSurface(UiSurfaceRequest request) => context.Ui.CreateSurface(request);
            public OperationResult<IUiModal> ShowModal(UiModalRequest request, Action<bool> completed) => context.Ui.ShowModal(request, completed);
            public OperationResult<bool> ShowToast(string message, UiTone tone = UiTone.Neutral) => context.Ui.ShowToast(message, tone);
            public void Dispose() => context.Dispose();
        }
        private sealed class LabelReadRenderer : IInternalWorldViewRenderer
        {
            public bool IsAlive { get; private set; } = true;
            public bool EnvironmentAvailable => false;
            public bool FogAvailable => false;
            public IReadOnlyList<string> Presets => Array.Empty<string>();
            public event Action Stopped = delegate { };
            public bool HasPreset(string preset) => false;
            public OperationResult<bool> SetEnvironment(string? preset) => OperationResult<bool>.Success(true);
            public OperationResult<bool> SetFog(VisionFog? fog) => OperationResult<bool>.Success(true);
            public OperationResult<IDisposable> Hide(IEntity entity) => OperationResult<IDisposable>.Success(new AvatarHold(() => { }));
            public void Dispose() { if (!IsAlive) return; Stopped(); IsAlive = false; }
        }
    }
}
