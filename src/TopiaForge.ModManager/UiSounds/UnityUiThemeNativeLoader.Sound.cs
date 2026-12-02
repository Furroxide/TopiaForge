using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class UnityUiThemeNativeLoader
    {
        /// <summary>Loads only one declared audio entry under the package's shared bundle acquisition.</summary>
        internal async Task<OperationResult<AudioClip>> LoadSoundAsync(UiThemeSound sound, OwnerModLifetime owner)
        {
            try { await staging.WaitAsync(owner.StoppingToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { return Cancelled<AudioClip>(); }

            var gate = new StagingLease(staging);
            try { await dispatcher.InvokeAsync(() => owner.Track(gate)).ConfigureAwait(false); }
            catch (ObjectDisposedException) when (owner.IsStopping) { return Cancelled<AudioClip>(); }
            catch { gate.Dispose(); throw; }

            var bundles = new Dictionary<UiAdmittedBundle, LoadContext>();
            var context = await GetBundleAsync(sound, owner, bundles).ConfigureAwait(false);
            if (!context.TryGetValue(out var bundle)) return Failure<AudioClip, LoadContext>(context);
            var result = await LoadEntryAsync(owner, "$.sounds", bundle,
                () => bundle.Metadata.BeginSound(sound), request => request.asset as AudioClip,
                clip => bundle.Metadata.CheckSound(sound, clip)).ConfigureAwait(false);
            if (!result.TryGetValue(out var clip)) return result;
            gate.Dispose();
            var ready = await StartNativeAsync(owner, "$.sounds", () => new SoundDataRequest(clip)).ConfigureAwait(false);
            return ready.Succeeded ? result : Failure<AudioClip, SoundDataReady>(ready);
        }

        private sealed class SoundDataRequest : IAssetNativeRequest<SoundDataReady>
        {
            private readonly AudioClip clip;
            private bool failed;

            internal SoundDataRequest(AudioClip clip) => this.clip = clip;

            public bool HasStarted { get; private set; }
            public bool IsDone => failed || clip == null ||
                clip.loadState is AudioDataLoadState.Loaded or AudioDataLoadState.Failed;

            public void Start()
            {
                HasStarted = true;
                failed = clip == null || (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData());
            }

            public OperationResult<SoundDataReady> ReadResult() =>
                !failed && clip != null && clip.loadState == AudioDataLoadState.Loaded
                    ? OperationResult<SoundDataReady>.Success(SoundDataReady.Instance)
                    : OperationResult<SoundDataReady>.Failure(ModErrorCode.External, "$.sounds: The AudioClip data could not be loaded.");

            public void Dispose() { }
        }

        private sealed class SoundDataReady : IDisposable
        {
            internal static readonly SoundDataReady Instance = new SoundDataReady();
            public void Dispose() { }
        }
    }
}
