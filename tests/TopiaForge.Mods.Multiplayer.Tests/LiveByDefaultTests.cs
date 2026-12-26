extern alias provider;

using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using provider::TopiaForge.Multiplayer.Network;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;
using DeveloperSessions = provider::TopiaForge.Multiplayer.DeveloperSessions;
using MultiplayerMod = provider::TopiaForge.Multiplayer.MultiplayerMod;

namespace TopiaForge.Mods.Multiplayer.Tests;

/// <summary>
/// The Multiplayer mod as players get it. Every other live test composes its provider by hand and hands it live sessions,
/// which is how a release once went out with them switched off and every test green. These load the mod's own entry
/// point with nothing set in the environment.
/// </summary>
internal static class LiveByDefaultTests
{
    private const string Service = "https://play.example.org";

    internal static void Run()
    {
        TheShippedModRunsLiveSessionsWithNothingSet();
        OnlyAnExplicitZeroSwitchesThemOff();
        ADevelopmentPeerStaysOnLoopbackWithoutVoice();
        Console.WriteLine("Live by default: shipped entry point, explicit off switch and development peers passed.");
    }

    private static void TheShippedModRunsLiveSessionsWithNothingSet()
    {
        Load(null, (control, log) =>
        {
            That(control.IsLiveAvailable, "a normal launch has live multiplayer available");
            That(control.Voice != null, "and voice chat beside it, for the player to turn on");
            var runtime = new MultiplayerRuntimeHost("2679", "0.2.0", new RecordingMultiplayerLog());
            runtime.ConfigureServiceOrigin(null, Service);
            That(control.AttachRuntime(runtime), "the runtime attaches");
            That(control.GetStatus().Internet.ServiceConfigured, "and Internet play reaches the service the launcher configured");
            That(!log.Any(line => line.Contains("switched off", StringComparison.Ordinal)), "and nothing says it is switched off");
        });
    }

    private static void OnlyAnExplicitZeroSwitchesThemOff()
    {
        Load("0", (control, log) =>
        {
            That(!control.IsLiveAvailable && control.Voice == null, "0 leaves only solo play, for diagnosing a problem");
            That(log.Any(line => line.Contains("TOPIAFORGE_LIVE_MULTIPLAYER=0", StringComparison.Ordinal)), "and the log names the variable that did it");
        });
        foreach (var setting in new[] { null, string.Empty, "1", "true", "false", "00" })
            That(DeveloperSessions.IsLiveEnabled(setting), "live sessions stay on for " + (setting ?? "no setting"));
    }

    private static void ADevelopmentPeerStaysOnLoopbackWithoutVoice()
    {
        var player = MultiplayerMod.ComposeLive(null, developmentPeer: false, new MemoryDataFiles(), new TestContent())!;
        That(player.Voice && !player.LoopbackOnly, "a player's game uses the network, with voice");
        var peer = MultiplayerMod.ComposeLive(null, developmentPeer: true, new MemoryDataFiles(), new TestContent())!;
        That(!peer.Voice && peer.LoopbackOnly, "a local development peer keeps to loopback, without voice");
    }

    private static void Load(string? setting, Action<IInternalMultiplayerControl, IReadOnlyList<string>> check)
    {
        var before = Environment.GetEnvironmentVariable(DeveloperSessions.LiveVariable);
        try
        {
            Environment.SetEnvironmentVariable(DeveloperSessions.LiveVariable, setting);
            using var context = new FakeModContext();
            using var runner = new ModLifecycleRunner(new MultiplayerMod(), context);
            runner.Load();
            That(context.Extensions.TryGet<IInternalMultiplayerControl>(out var control), "the mod publishes its control");
            check(control!, context.Logger.Entries.Select(entry => entry.Message).ToArray());
            runner.Unload();
        }
        finally
        {
            Environment.SetEnvironmentVariable(DeveloperSessions.LiveVariable, before);
        }
    }
}
