using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Multiplayer
{
    /// <summary>
    /// Publishes the multiplayer provider: the session engine, hosting a solo session until a player opens it or joins
    /// another, and the internal control TopiaForge's runtime drives it through.
    /// </summary>
    public sealed class MultiplayerMod : TopiaForgeMod
    {
        /// <inheritdoc />
        protected override void OnLoad()
        {
            var diagnostics = new RoutedDiagnostics(Context.Logger);
            var content = new RuntimeContent(GameBuild(), Context.Runtime.LoaderVersion.ToString());

            // Every build a player gets runs live sessions; nothing in the environment has to ask for them.
            var peerRun = DeveloperPeerRendezvous.ReadRunId();
            var live = ComposeLive(Environment.GetEnvironmentVariable(DeveloperSessions.LiveVariable), peerRun != null,
                new Network.ModDataFiles(Context.Files), content);
            var provider = new MultiplayerProvider(Context.Identity.Id, diagnostics, live: live);
            Context.Lifetime.Track(provider);
            Register<IMultiplayerSession>(provider);

            var developer = provider.Live == null ? null : DeveloperSessions.Create(provider.Live, Context.Logger, () => content.IsLocalContentPending);
            var control = new InternalControl(provider, content, diagnostics, developer);
            Context.Lifetime.Track(control);
            Register<IInternalMultiplayerControl>(control);

            // Once the runtime attaches it pumps the provider first in the frame; until then the provider pumps itself.
            Context.Lifetime.Track(Context.Events.SubscribeUpdate(_ => control.PumpUnattached()));
            if (peerRun != null && provider.Live != null && live != null)
            {
                var receipt = new DeveloperPeerRendezvous(provider.Live, live.Files, peerRun, Context.Logger);
                Context.Lifetime.Track(receipt);
                Context.Lifetime.Track(Context.Events.SubscribeUpdate(_ => receipt.Pump()));
            }
            Context.Logger.Info(provider.Live == null
                ? "TopiaForge Multiplayer loaded with the solo session engine; TOPIAFORGE_LIVE_MULTIPLAYER=0 switched live sessions off."
                : "TopiaForge Multiplayer loaded with live sessions.");
        }

        /// <summary>
        /// Composes live sessions and voice chat together, or returns null when <paramref name="setting"/>, the value of
        /// <see cref="DeveloperSessions.LiveVariable"/>, switches them off. A local development peer stays on loopback, without voice.
        /// </summary>
        internal static Network.LiveSessionsSetup? ComposeLive(string? setting, bool developmentPeer, Network.INetworkDataFiles files, Network.ILiveSessionContent content) =>
            DeveloperSessions.IsLiveEnabled(setting)
                ? new Network.LiveSessionsSetup(files, content) { LoopbackOnly = developmentPeer, Voice = !developmentPeer }
                : null;

        private void Register<T>(T service) where T : class
        {
            var registration = Context.Extensions.Register(service);
            if (!registration.Succeeded)
            {
                throw new InvalidOperationException(registration.ErrorMessage);
            }
        }

        private string GameBuild() =>
            Context.Runtime.TryGetGameVersion(out var version) ? version.Patch.ToString(System.Globalization.CultureInfo.InvariantCulture) : "unknown";
    }
}
