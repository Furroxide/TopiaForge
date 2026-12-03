using System;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal interface IUnityUiSoundClipSource : IUiSoundClipSource
    {
        IUnityUiSoundClipLease? Pin();
    }

    internal interface IUnityUiSoundClipLease : IDisposable
    {
        AudioClip Clip { get; }
    }

    /// <summary>One viewer's bounded, non-positional playback under Unity's listener volume.</summary>
    internal sealed class UnityUiSoundOutput : IUiSoundVoiceOutput, IDisposable
    {
        private readonly IUnityUiSoundClipLease?[] clips = new IUnityUiSoundClipLease?[UiSoundScheduler.MaximumVoices];
        private GameObject? root;
        private AudioSource[]? sources;
        private bool disposed;

        public bool TryPlay(int slot, IUiSoundClipSource clip, float gain)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed || clip is not IUnityUiSoundClipSource native || native.Pin() is not { } candidate)
                return false;

            var committed = false;
            try
            {
                var value = candidate.Clip;
                if (value == null || value.loadState != AudioDataLoadState.Loaded) return false;
                var voice = EnsureSources()[slot];
                var previous = clips[slot];
                var previousGain = voice.volume;
                var previousSample = previous == null ? 0 : voice.timeSamples;
                var playing = previous != null && voice.isPlaying;
                try
                {
                    voice.Stop();
                    voice.clip = value;
                    voice.volume = gain;
                    voice.Play();
                }
                catch (UnityException)
                {
                    voice.Stop();
                    voice.clip = previous?.Clip;
                    voice.volume = previousGain;
                    if (playing)
                    {
                        voice.timeSamples = previousSample;
                        voice.Play();
                    }
                    return false;
                }

                clips[slot] = candidate;
                committed = true;
                previous?.Dispose();
                return true;
            }
            catch (UnityException)
            {
                return false;
            }
            finally
            {
                if (!committed) candidate.Dispose();
            }
        }

        public bool IsPlaying(int slot)
        {
            if (sources != null && sources[slot].isPlaying) return true;
            Stop(slot);
            return false;
        }

        public void SetGain(int slot, float gain)
        {
            if (sources != null) sources[slot].volume = gain;
        }

        public void Stop(int slot)
        {
            if (clips[slot] is not { } held) return;
            clips[slot] = null;
            try
            {
                if (sources == null) return;
                sources[slot].Stop();
                sources[slot].clip = null;
            }
            finally { held.Dispose(); }
        }

        private AudioSource[] EnsureSources()
        {
            if (sources != null) return sources;
            var host = new GameObject("TopiaForge UI sounds");
            try
            {
                UnityEngine.Object.DontDestroyOnLoad(host);
                var created = new AudioSource[UiSoundScheduler.MaximumVoices];
                for (var index = 0; index < created.Length; index++)
                {
                    var source = host.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.loop = false;
                    source.spatialBlend = 0f;
                    source.ignoreListenerVolume = false;
                    source.ignoreListenerPause = true;
                    created[index] = source;
                }
                root = host;
                return sources = created;
            }
            catch
            {
                UnityEngine.Object.Destroy(host);
                throw;
            }
        }

        public void Dispose()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed) return;
            disposed = true;
            for (var slot = 0; slot < clips.Length; slot++) Stop(slot);
            if (root != null) UnityEngine.Object.Destroy(root);
            sources = null;
            root = null;
        }
    }
}
