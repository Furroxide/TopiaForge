using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

// These source-linked tests model Unity object identity and cleanup on the host
// thread. The actual AssetBundle and AudioClip APIs compile in the loader build.
namespace UnityEngine
{
    internal class Object
    {
        private static int next;
        private readonly int id = Interlocked.Increment(ref next);
        internal int Unloads { get; set; }
        internal int GetInstanceID() => id;
    }

    internal sealed class AudioClip : Object { }
    internal static class Time { internal static double realtimeSinceStartupAsDouble { get; set; } }
    internal sealed class Sprite : Object { internal Object? texture { get; set; } }

    internal sealed class AssetBundle : Object
    {
        internal int BundleUnloads { get; private set; }
        internal void Unload(bool unloadAllLoadedObjects)
        {
            if (!unloadAllLoadedObjects) throw new InvalidOperationException("Expected complete bundle retirement.");
            BundleUnloads++;
        }
    }

    internal static class Resources
    {
        internal static void UnloadAsset(Object asset) => asset.Unloads++;
    }
}

namespace TMPro
{
    internal sealed class TMP_FontAsset : UnityEngine.Object
    {
        internal UnityEngine.Object? material { get; set; }
        internal UnityEngine.Object[]? atlasTextures { get; set; }
    }
}

namespace TopiaForge.Mods.UnityUi
{
    internal sealed class TopiaForgeContainer { }

    internal static class TopiaForgeToasts
    {
        internal const int MaximumSoundCaptions = 3;
        internal static void SetSoundCaptions(string?[] captions) { }
    }
}

namespace TopiaForge.ModManager
{
    internal interface IUnityUiSoundClipSource : IUiSoundClipSource
    {
        IUnityUiSoundClipLease? Pin();
    }

    internal interface IUnityUiSoundClipLease : IDisposable
    {
        UnityEngine.AudioClip Clip { get; }
    }

    internal sealed class UnityUiSoundOutput : IUiSoundVoiceOutput, IDisposable
    {
        public bool TryPlay(int slot, IUiSoundClipSource clip, float gain) => throw new InvalidOperationException("The late cue played.");
        public bool IsPlaying(int slot) => false;
        public void SetGain(int slot, float gain) { }
        public void Stop(int slot) { }
        public void Dispose() { }
    }

    internal static class UiSoundSettingsView
    {
        internal static void Build(TopiaForge.Mods.UnityUi.TopiaForgeContainer content, UiSoundPlayerSettings settings) { }
    }

    internal sealed class UnityUiThemeNativeLoader : IUiThemeNativeLoader
    {
        internal static readonly List<UnityUiThemeNativeLoader> Instances = new();
        internal readonly Tests.SoundNativeProbe Probe = new();

        internal UnityUiThemeNativeLoader(IHostDispatcher dispatcher, AdmittedUiCatalogue catalogue) => Instances.Add(this);

        public Task<OperationResult<UiThemeRegistration>> LoadAsync(UiThemeDescriptor descriptor, OwnerModLifetime owner) =>
            Task.FromResult(OperationResult<UiThemeRegistration>.Failure(ModErrorCode.Unavailable, "The probe loads audio only."));

        internal Task<OperationResult<UnityEngine.AudioClip>> LoadSoundAsync(UiThemeSound sound, OwnerModLifetime owner) =>
            Probe.Load(sound, owner);
    }
}
