using System.Text;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager.Tests;

internal static partial class Program
{
    private static int Main()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        var failed = 0;
        foreach (var scenario in new Action[]
        {
            SharesConcurrentDemand, CancelBeforeNativeStart, LateResultRetiresBeforeRetry,
            FailedLoadCannotRevive, ActiveVoicePinsItsGeneration, ReusedCatalogueRetiresPreviousEpoch,
            LocalAndRemoteShareVisualOwner, RemoteFirstPromotesWithoutReacquiring,
            StoppingScopeCannotUseResidentClip, SelectedThemeRetainsAChildsPreload, ExpiredCueUpdatesViewerDiagnostics,
            SharedArtBundleReleasesClip, FailedRetirementBlocksRetry, SettledStateAllocatesNothing
        })
        {
            try
            {
                scenario();
                Console.WriteLine("PASS " + scenario.Method.Name);
            }
            catch (Exception error)
            {
                failed++;
                Console.Error.WriteLine("FAIL " + scenario.Method.Name + Environment.NewLine + error);
            }
        }
        return failed == 0 ? 0 : 1;
    }

    private static void SharesConcurrentDemand()
    {
        using var fixture = new Fixture();
        using var first = new OwnerModLifetime();
        using var sibling = new OwnerModLifetime();
        using var cancel = new CancellationTokenSource();
        var a = fixture.Acquisitions.PreloadAsync(first, fixture.Sound, CancellationToken.None);
        var b = fixture.Acquisitions.PreloadAsync(sibling, fixture.Sound, cancel.Token);
        var c = fixture.Acquisitions.PreloadAsync(sibling, fixture.Alias, CancellationToken.None);
        var wanted = Require(fixture.Acquisitions.Play(sibling, fixture.Sound));
        fixture.Dispatcher.Step();
        Check(fixture.Probe.Count == 1 && wanted.State == UiSoundClipState.Loading);

        first.BeginStop();
        Task.Run(cancel.Cancel).GetAwaiter().GetResult();
        fixture.Dispatcher.Step();
        Check(a.Result.ErrorCode == ModErrorCode.Cancelled && b.Result.ErrorCode == ModErrorCode.Cancelled &&
            !c.IsCompleted && !fixture.Probe[0].Owner.IsStopping);
        fixture.Probe[0].Ready();
        fixture.Dispatcher.Until(() => c.IsCompleted);
        Check(c.Result.Succeeded && wanted.State == UiSoundClipState.Ready &&
            ReferenceEquals(wanted, Require(fixture.Acquisitions.Play(sibling, fixture.Alias))) &&
            fixture.Probe[0].Disposals == 0);
        Check(ReferenceEquals(fixture.Acquisitions.PreloadAsync(sibling, fixture.Sound, CancellationToken.None),
            fixture.Acquisitions.PreloadAsync(sibling, fixture.Sound, CancellationToken.None)));
        sibling.BeginStop();
        fixture.Dispatcher.Until(() => fixture.Probe[0].Disposals == 1);
    }

    private static void CancelBeforeNativeStart()
    {
        using var fixture = new Fixture();
        using var scope = new OwnerModLifetime();
        using var cancel = new CancellationTokenSource();
        var waiting = fixture.Acquisitions.PreloadAsync(scope, fixture.Sound, cancel.Token);
        cancel.Cancel();
        fixture.Dispatcher.Step();
        Check(waiting.Result.ErrorCode == ModErrorCode.Cancelled && fixture.Probe.Count == 0);
    }

    private static void LateResultRetiresBeforeRetry()
    {
        using var fixture = new Fixture();
        using var original = new OwnerModLifetime();
        using var successor = new OwnerModLifetime();
        var old = Require(fixture.Acquisitions.Play(original, fixture.Sound));
        fixture.Dispatcher.Step();
        var attempt = fixture.Probe[0];
        original.BeginStop();
        var next = Require(fixture.Acquisitions.Play(successor, fixture.Sound));
        fixture.Dispatcher.Step();
        Check(fixture.Probe.Count == 1 && attempt.Owner.IsStopping && attempt.Disposals == 0 &&
            old.State == UiSoundClipState.Failed && next.State == UiSoundClipState.Loading);

        attempt.Ready();
        fixture.Dispatcher.Until(() => fixture.Probe.Count == 2);
        Check(attempt.Disposals == 1 && old.Pin() == null && next.State == UiSoundClipState.Loading);
        fixture.Probe[1].Ready();
        fixture.Dispatcher.Until(() => next.State == UiSoundClipState.Ready);
        using var lease = next.Pin();
        Check(ReferenceEquals(lease?.Clip, fixture.Probe[1].Clip) && old.Pin() == null);
    }

    private static void FailedLoadCannotRevive()
    {
        using var fixture = new Fixture();
        using var scope = new OwnerModLifetime();
        var original = Require(fixture.Acquisitions.Play(scope, fixture.Sound));
        var preload = fixture.Acquisitions.PreloadAsync(scope, fixture.Sound, CancellationToken.None);
        fixture.Dispatcher.Step();
        var first = fixture.Probe[0];
        first.FailEarly();
        fixture.Dispatcher.Until(() => preload.IsCompleted);
        Check(preload.Result.ErrorCode == ModErrorCode.External && original.State == UiSoundClipState.Failed);
        var next = Require(fixture.Acquisitions.Play(scope, fixture.Sound));
        fixture.Dispatcher.Step();
        Check(fixture.Probe.Count == 1 && first.Disposals == 0 && next.State == UiSoundClipState.Loading);
        first.Native.Complete();
        fixture.Dispatcher.Until(() => fixture.Probe.Count == 2);
        fixture.Probe[1].Ready();
        fixture.Dispatcher.Until(() => next.State == UiSoundClipState.Ready);
        Check(original.State == UiSoundClipState.Failed && original.Pin() == null && first.Disposals == 1);
    }

    private static void ActiveVoicePinsItsGeneration()
    {
        using var fixture = new Fixture();
        using var scope = new OwnerModLifetime();
        using var newcomer = new OwnerModLifetime();
        var source = fixture.Ready(scope);
        var first = fixture.Probe[0];
        var pin = source.Pin() ?? throw new InvalidOperationException("The ready source has no voice pin.");
        var secondPin = source.Pin() ?? throw new InvalidOperationException("A sibling voice needs a separate pin.");
        scope.BeginStop();
        fixture.Dispatcher.Step();
        var queued = Require(fixture.Acquisitions.Play(newcomer, fixture.Sound));
        Check(source.Pin() == null && queued.State == UiSoundClipState.Loading &&
            first.Disposals == 0 && ReferenceEquals(pin.Clip, first.Clip));
        Task.Run(pin.Dispose).GetAwaiter().GetResult();
        pin.Dispose();
        fixture.Dispatcher.Step();
        Check(first.Disposals == 0 && fixture.Probe.Count == 1);
        secondPin.Dispose();
        fixture.Dispatcher.Until(() => fixture.Probe.Count == 2);
        Check(first.Disposals == 1);
        fixture.Probe[1].Ready();
        fixture.Dispatcher.Until(() => queued.State == UiSoundClipState.Ready);
    }

    private static void ReusedCatalogueRetiresPreviousEpoch()
    {
        using var fixture = new Fixture();
        using var replacementOwner = new OwnerModLifetime();
        using var oldScope = new OwnerModLifetime();
        using var nextScope = new OwnerModLifetime();
        var registry = new UnityUiThemePackages(fixture.Dispatcher);
        var loaderCount = UnityUiThemeNativeLoader.Instances.Count;
        _ = registry.ForPackage(fixture.Owner, fixture.Catalogue);
        var previous = registry.ForSounds(fixture.Owner, fixture.Catalogue);
        var old = Require(previous.Play(oldScope, fixture.Sound));
        fixture.Dispatcher.Step();
        Check(UnityUiThemeNativeLoader.Instances.Count == loaderCount + 1);
        var native = UnityUiThemeNativeLoader.Instances[loaderCount].Probe;
        fixture.Owner.BeginStop();
        var replacement = registry.ForSounds(replacementOwner, fixture.Catalogue);
        var pending = Require(replacement.Play(nextScope, fixture.Sound));
        fixture.Dispatcher.Step();
        Check(!ReferenceEquals(previous, replacement) &&
            ReferenceEquals(previous, registry.ForSounds(fixture.Owner, fixture.Catalogue)) &&
            ReferenceEquals(replacement, registry.ForSounds(replacementOwner, fixture.Catalogue)) &&
            old.State == UiSoundClipState.Failed && native.Count == 1 && pending.State == UiSoundClipState.Loading);

        native[0].Ready();
        fixture.Dispatcher.Until(() => native.Count == 2);
        native[1].Ready();
        fixture.Dispatcher.Until(() => pending.State == UiSoundClipState.Ready);
        Check(native[0].Disposals == 1 && old.Pin() == null);
        var retired = replacement.RetireAsync();
        fixture.Dispatcher.Until(() => retired.IsCompleted);
        Check(retired.IsCompletedSuccessfully && native[1].Disposals == 1);
    }

    private static void StoppingScopeCannotUseResidentClip()
    {
        using var fixture = new Fixture();
        using var first = new OwnerModLifetime();
        using var second = new OwnerModLifetime();
        var ready = fixture.Ready(first);
        var source = Require(fixture.Acquisitions.Play(second, fixture.Sound));
        Task.Run(second.BeginStop).GetAwaiter().GetResult();
        Check(source.State == UiSoundClipState.Failed && source.Pin() == null && ready.State == UiSoundClipState.Ready);
        Check(fixture.Acquisitions.Play(second, fixture.Sound).ErrorCode == ModErrorCode.Cancelled);
        Check(fixture.Acquisitions.PreloadAsync(second, fixture.Sound, CancellationToken.None).Result.ErrorCode == ModErrorCode.Cancelled);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Check(fixture.Acquisitions.PreloadAsync(first, fixture.Sound, cancel.Token).Result.ErrorCode == ModErrorCode.Cancelled);
        fixture.Dispatcher.Step();
        Check(fixture.Probe.Count == 1 && fixture.Probe[0].Disposals == 0);
    }

    private static void LocalAndRemoteShareVisualOwner()
    {
        using var fixture = new Fixture();
        using var session = new OwnerModLifetime();
        using var localScope = new OwnerModLifetime();
        var registry = new UnityUiThemePackages(fixture.Dispatcher);
        _ = registry.ForPackage(fixture.Owner, fixture.Catalogue);
        var remote = registry.ForRemoteSounds(session, fixture.Catalogue);
        var received = Require(remote.Play(session, fixture.Sound));
        var local = registry.ForSounds(fixture.Owner, fixture.Catalogue);
        var source = Require(local.Play(localScope, fixture.Sound));
        fixture.Dispatcher.Step();
        var native = UnityUiThemeNativeLoader.Instances[^1].Probe;
        session.BeginStop();
        Check(ReferenceEquals(remote, local) && native.Count == 1 && !native[0].Owner.IsStopping &&
            source.State == UiSoundClipState.Loading && received.State == UiSoundClipState.Failed);
        native[0].Ready();
        fixture.Dispatcher.Until(() => source.State == UiSoundClipState.Ready);
        Check(received.Pin() == null);
    }

    private static void RemoteFirstPromotesWithoutReacquiring()
    {
        using var fixture = new Fixture();
        using var session = new OwnerModLifetime();
        using var localScope = new OwnerModLifetime();
        var registry = new UnityUiThemePackages(fixture.Dispatcher);
        var remote = registry.ForRemoteSounds(session, fixture.Catalogue);
        var received = Require(remote.Play(session, fixture.Sound));
        fixture.Dispatcher.Step();
        var native = UnityUiThemeNativeLoader.Instances[^1].Probe;
        Check(session.HasPendingNativeWork && !fixture.Owner.HasPendingNativeWork && native.Count == 1);
        var local = registry.ForSounds(fixture.Owner, fixture.Catalogue);
        Check(ReferenceEquals(remote, local) && !session.HasPendingNativeWork && fixture.Owner.HasPendingNativeWork);
        var source = Require(local.Play(localScope, fixture.Sound));
        session.BeginStop();
        Check(received.State == UiSoundClipState.Failed && !native[0].Owner.IsStopping);
        native[0].Ready();
        fixture.Dispatcher.Until(() => source.State == UiSoundClipState.Ready);
        Check(native.Count == 1 && received.Pin() == null);
    }

    private static void SharedArtBundleReleasesClip()
    {
        var native = new AssetBundle();
        var bundle = new UnityUiThemeBundle(native, () => { });
        using var art = bundle.Lease();
        using var sound = bundle.Lease();
        var image = new Sprite();
        var clip = new AudioClip();
        using var bitmap = bundle.LeaseAssets(new UnityEngine.Object[] { image }, image);
        using (bundle.LeaseAssets(new UnityEngine.Object[] { clip }, clip))
        {
            Check(native.BundleUnloads == 0 && clip.Unloads == 0);
        }
        Check(clip.Unloads == 1 && native.BundleUnloads == 0 && image.Unloads == 0);
    }

    private static void FailedRetirementBlocksRetry()
    {
        using var fixture = new Fixture(expectRetirementFailure: true);
        using var scope = new OwnerModLifetime();
        var failed = fixture.Acquisitions.PreloadAsync(scope, fixture.Sound, CancellationToken.None);
        fixture.Dispatcher.Step();
        var attempt = fixture.Probe[0];
        attempt.FailEarly();
        fixture.Dispatcher.Until(() => failed.IsCompleted);
        var queued = fixture.Acquisitions.PreloadAsync(scope, fixture.Sound, CancellationToken.None);
        attempt.Native.Complete(new InvalidOperationException("The probe could not certify retirement."));
        fixture.Dispatcher.Until(() => queued.IsCompleted);
        Check(queued.Result.ErrorCode == ModErrorCode.Unavailable && fixture.Probe.Count == 1 &&
            fixture.Acquisitions.Play(scope, fixture.Sound).ErrorCode == ModErrorCode.Unavailable);
    }

    private static void SettledStateAllocatesNothing()
    {
        using var fixture = new Fixture();
        using var scope = new OwnerModLifetime();
        var source = fixture.Ready(scope);
        for (var index = 0; index < 256; index++) Check(source.State == UiSoundClipState.Ready);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 4096; index++) Check(source.State == UiSoundClipState.Ready);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(bytes == 0);
        Console.WriteLine($"Resident sound state allocated {bytes} bytes across 4,096 reads.");
    }

    private static T Require<T>(OperationResult<T> result) where T : notnull =>
        result.TryGetValue(out var value) ? value : throw new InvalidOperationException(result.ErrorMessage);

    private static void Check(bool value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? check = null)
    {
        if (!value) throw new InvalidOperationException(check);
    }

    private sealed class Fixture : IDisposable
    {
        private const string BundlePath = "ui/audio/bundle";
        private static readonly string Digest = new string('A', 64);
        private readonly bool expectRetirementFailure;
        internal readonly SoundHostDispatcher Dispatcher = new();
        internal readonly OwnerModLifetime Owner = new();
        internal readonly SoundNativeProbe Probe = new();
        internal readonly UiThemeSound Sound = new("start", BundlePath, "horn", "LICENSES/art.txt",
            Digest, UiSoundCategory.Notification, "horn", 1f);
        internal readonly UiThemeSound Alias = new("alias", BundlePath, "horn", "LICENSES/art.txt",
            Digest, UiSoundCategory.Alert, "alarm", 0.7f);
        internal readonly AdmittedUiCatalogue Catalogue;
        internal readonly UnityUiSoundAcquisitions Acquisitions;

        internal Fixture(bool expectRetirementFailure = false)
        {
            this.expectRetirementFailure = expectRetirementFailure;
            var json = $$"""
                {"schema":1,"bundleSha256":"{{Digest}}","editorVersion":"6000.0.23f1",
                "textures":[],"sprites":[],"fonts":[],"sounds":[
                {"assetName":"horn","sampleCount":48000,"sampleRate":48000,"channels":1,"decodedBytes":192000,
                "sourceSha256":"{{Digest}}","license":"CC0-1.0","licenseSha256":"{{Digest}}"}]}
                """;
            var receipt = UiBundleReceipt.Parse(Encoding.UTF8.GetBytes(json), Digest);
            var bundle = new UiAdmittedBundle(".", BundlePath, BundlePath, Digest, receipt);
            var theme = Require(UiThemePackParser.Parse(Encoding.UTF8.GetBytes($$"""
                {"schema":1,"id":"audio-pack","sounds":[{"id":"start","bundlePath":"{{BundlePath}}",
                "assetName":"horn","licensePath":"LICENSES/art.txt","category":"notification","label":"horn","volume":1}]}
                """)));
            var empty = Require(UiThemePackParser.Parse("""{"schema":1,"id":"plain-pack"}"""u8));
            Catalogue = new AdmittedUiCatalogue(theme.Id, new Dictionary<string, UiThemeDescriptor>
                { [theme.Id] = theme, [empty.Id] = empty },
                new Dictionary<string, UiAdmittedBundle> { [BundlePath] = bundle });
            Acquisitions = new UnityUiSoundAcquisitions(Dispatcher, Owner, Catalogue, Probe.Load, Task.CompletedTask);
        }

        internal IUnityUiSoundClipSource Ready(IModLifetime scope)
        {
            var source = Require(Acquisitions.Play(scope, Sound));
            Dispatcher.Step();
            Probe[0].Ready();
            Dispatcher.Until(() => source.State == UiSoundClipState.Ready);
            return source;
        }

        public void Dispose()
        {
            Owner.BeginStop();
            var retirement = Acquisitions.RetireAsync();
            for (var index = 0; index < Probe.Count; index++) Probe[index].Ready();
            Dispatcher.Until(() => retirement.IsCompleted);
            Check(expectRetirementFailure ? retirement.IsFaulted : retirement.IsCompletedSuccessfully);
            var drain = Owner.DrainNativeWorkAsync();
            Dispatcher.Until(() => drain.IsCompleted);
            Owner.Dispose();
        }
    }
}
