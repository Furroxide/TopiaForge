using System;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.ModManager.TestDoubles;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class WorldViewTests
    {
        internal static void WithNametagHides(Action<Func<bool>, Action, string> test)
        {
            var rig = new PresenceRig();
            var host = rig.Host;
            host.Runtime.Disconnect();
            var players = MultiplayerPlayers.Install(host.Runtime, host.Presence);
            host.Runtime.Connect();
            rig.HostWith(1);
            rig.Frames(20);
            var avatar = host.AvatarOf(rig.Players[0])!;
            using var renderer = new AvatarRenderer(host);
            host.Replication.Views.Activate(new AvatarBinding(host.World!, renderer));
            using var scope = new FakeModLifetime();
            var seam = host.Replication.Bind("example.mode",
                new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer), scope);
            using var author = new PlayersTestServices(players, host.Control, host.Backend, "example.mode");
            author.Context.AppearanceProfile = new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer);
            var viewer = author.Player(host.Id);
            var subject = author.Player(rig.Players[0].Id);
            try
            {
                using var badge = Lease(viewer.Nametags.Decorate(subject, new NametagDecoration("SCOUT")));
                Check(host.Presence.NametagCount == 1 && host.Presence.TryGetNametag(0, out var tag) &&
                    tag.Presentation.Decoration?.Badge == "SCOUT", "The presenter's source includes the real decoration and excludes the viewer.");
                Exercise("world-view avatar hold", () =>
                {
                    var hold = Lease(seam.PlayerWorldView(renderer, host.Id.Value).Hide(avatar.Entity));
                    Check(renderer.Hidden.Contains(avatar.Entity), "PP-3 uses an actual local avatar hide hold");
                    return hold;
                });
                Exercise("addressed name-tag hold", () => Lease(viewer.Nametags.Hide(new[] { subject })));
                Exercise("global nameplate hide", () =>
                {
                    var result = subject.Appearance.SetNameplate(visible: false);
                    Check(result.TryGetValue(out var hold), result.ErrorMessage);
                    return hold!;
                });
            }
            finally
            {
                foreach (var node in rig.All) node.Runtime.Disconnect();
            }

            void Exercise(string reason, Func<IDisposable> acquire)
            {
                IDisposable? hold = null;
                try { test(() => host.Presence.TryGetNametag(0, out _), () => hold = acquire(), reason); }
                finally { hold?.Dispose(); }
                rig.Frames(6);
            }
        }
    }
}
