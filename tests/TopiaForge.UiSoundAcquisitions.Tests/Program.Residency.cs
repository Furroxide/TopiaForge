using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager.Tests;

internal static partial class Program
{
    private static void SelectedThemeRetainsAChildsPreload()
    {
        using var fixture = new Fixture();
        using var child = new OwnerModLifetime();
        using var sibling = new OwnerModLifetime();
        var packages = new UnityUiThemePackages(fixture.Dispatcher);
        var resources = packages.ForPackage(fixture.Owner, fixture.Catalogue);
        using var root = new UiThemeScope(fixture.Owner, fixture.Catalogue, acquisitions: resources);
        Check(resources.RetainsSound(fixture.Sound), "The actual root holds its default audio pack without an image or font registration.");
        var sounds = packages.ForSounds(fixture.Owner, fixture.Catalogue);
        var loaded = sounds.PreloadAsync(child, fixture.Sound, CancellationToken.None);
        fixture.Dispatcher.Step();
        var native = UnityUiThemeNativeLoader.Instances[^1].Probe;
        native[0].Ready();
        fixture.Dispatcher.Until(() => loaded.IsCompleted);
        Check(loaded.Result.Succeeded);
        var original = Require(sounds.Play(child, fixture.Sound));
        child.BeginStop();
        fixture.Dispatcher.Step();
        Check(original.State == UiSoundClipState.Failed && original.Pin() == null &&
            native[0].Disposals == 0, "Stopping the child ends its playback scope while the selected pack retains the clip.");
        var reused = Require(sounds.Play(sibling, fixture.Alias));
        using (var pin = reused.Pin())
            Check(reused.State == UiSoundClipState.Ready && ReferenceEquals(pin?.Clip, native[0].Clip) && native.Count == 1,
                "A sibling aliases the exact resident clip without waiting for another acquire.");
        sibling.BeginStop();
        fixture.Dispatcher.Step();
        Check(reused.State == UiSoundClipState.Failed && native[0].Disposals == 0);

        Check(root.UseTheme(new UiThemeRef("plain-pack")).Succeeded);
        fixture.Dispatcher.Until(() => native[0].Disposals == 1);
        Check(!resources.RetainsSound(fixture.Sound) && native.Count == 1,
            "Releasing the last theme lease retires an otherwise unclaimed clip exactly once.");
    }

    private static void ExpiredCueUpdatesViewerDiagnostics()
    {
        using var fixture = new Fixture();
        using var scope = new OwnerModLifetime();
        using var hub = new UnityUiSoundHub(fixture.Dispatcher, new UiSoundPlayerSettings());
        Time.realtimeSinceStartupAsDouble = 0d;
        var cue = new UiSoundRef("audio-pack", fixture.Sound.Id);
        Check(hub.Play("example.sound", scope, cue, fixture.Sound, fixture.Acquisitions).Succeeded);
        fixture.Dispatcher.Step();
        Check(hub.DroppedLate == 0);
        Time.realtimeSinceStartupAsDouble = 0.25d;
        hub.Tick();
        Check(hub.DroppedLate == 0, "The exact 250 ms endpoint is still available.");
        Time.realtimeSinceStartupAsDouble = 0.251d;
        hub.Tick();
        Check(hub.DroppedLate == 1, "The actual viewer hub exposes late drops to manager diagnostics.");
        fixture.Probe[0].Ready();
        fixture.Dispatcher.Step();
        hub.Tick();
        Check(hub.DroppedLate == 1, "A later clip completion neither plays nor adds a new drop.");
        for (var index = 0; index < 256; index++) hub.Tick();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 4096; index++) hub.Tick();
        Check(GC.GetAllocatedBytesForCurrentThread() == before && hub.DroppedLate == 1,
            "The viewer diagnostic stays allocation-free between events.");
        Time.realtimeSinceStartupAsDouble = 0d;
    }
}
