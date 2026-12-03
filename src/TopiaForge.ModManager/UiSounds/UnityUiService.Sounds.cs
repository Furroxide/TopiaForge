using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService : IUiSoundService, IRemoteUiSoundReceiver
    {
        private UnityUiSoundHub? soundHub;
        private string? soundOwner;
        private Dictionary<(string Owner, ulong Token), ReceivedSoundScope>? receivedSounds;

        internal void AttachSounds(UnityUiSoundHub viewer, string ownerPackageId)
        {
            soundHub = viewer;
            soundOwner = ownerPackageId;
            lifetime.Track(lifetime.StoppingToken.Register(() => viewer.Retire(lifetime)));
        }

        public IUiSoundService Sounds => soundHub == null ? UnavailableUiSoundService.Instance : this;

        OperationResult<bool> IUiSoundService.Play(UiSoundRef sound) => PlayLocalSound(sound);

        Task<OperationResult<bool>> IUiSoundService.PreloadAsync(UiSoundRef sound, CancellationToken cancellationToken)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (sound == null) throw new ArgumentNullException(nameof(sound));
            if (cancellationToken.IsCancellationRequested || lifetime.IsStopping)
                return Task.FromResult(UnityUiSoundHub.Stopped);
            var resolved = UiPresentationSounds.Resolve(themeScope, sound, out _, out var entry);
            if (!resolved.Succeeded) return Task.FromResult(resolved);
            return LocalSoundAcquisitions()!.PreloadAsync(lifetime, entry!, cancellationToken);
        }

        private OperationResult<bool> PlayLocalSound(UiSoundRef sound)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (sound == null) throw new ArgumentNullException(nameof(sound));
            if (lifetime.IsStopping || soundHub == null || soundOwner == null) return UnityUiSoundHub.Stopped;
            var resolved = UiPresentationSounds.Resolve(themeScope, sound, out var pack, out var entry);
            if (!resolved.Succeeded) return resolved;
            var exact = sound.DescriptorDigest.IsEmpty ? new UiSoundRef(sound.PackId, sound.SoundId, pack!.Digest.Span) : sound;
            return soundHub.Play(soundOwner, lifetime, exact, entry!, LocalSoundAcquisitions()!);
        }

        partial void BindMotionSound(UnityUiSurface surface, UiRemoteThemeSelection? theme)
        {
            if (theme is { } received)
            {
                if (received.Envelope is not { } envelope || received.Package?.Manifest.AdmittedUi is not { } catalogue) return;
                var owner = envelope.OwnerPackageId;
                surface.AttachMotionSound(sound =>
                {
                    if (UiPresentationSounds.Resolve(catalogue, sound, out var entry).Succeeded)
                        PlayReceivedSound(owner, 0, catalogue, sound, entry!);
                });
                return;
            }

            surface.AttachMotionSound(sound => PlayLocalSound(sound), tree => UiPresentationSounds.CheckTree(tree, themeScope));
        }

        private Action? StingerCue(UiStingerRequest request, UiThemeDescriptor? pack, AdmittedUiCatalogue? catalogue = null,
            string? owner = null, ulong token = 0)
        {
            if (soundHub == null || pack?.FindStingerSound(request) is not { } entry) return null;
            var sound = new UiSoundRef(pack.Id, entry.Id, pack.Digest.Span);
            if (owner == null) return () => PlayLocalSound(sound);
            return catalogue == null ? null : () => PlayReceivedSound(owner, token, catalogue, sound, entry);
        }

        private UnityUiSoundAcquisitions? LocalSoundAcquisitions() =>
            themeScope?.Catalogue is { } catalogue ? themePackages.ForSounds(themeScope.PackageLifetime, catalogue) : null;

        OperationResult<bool> IRemoteUiSoundReceiver.PlayRemoteSound(string owner, AdmittedUiCatalogue catalogue,
            UiSoundRef sound, UiThemeSound entry) => PlayReceivedSound(owner, 0, catalogue, sound, entry);

        private OperationResult<bool> PlayReceivedSound(string owner, ulong token, AdmittedUiCatalogue catalogue,
            UiSoundRef sound, UiThemeSound entry)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (soundHub == null || lifetime.IsStopping) return UnityUiSoundHub.Stopped;
            var key = (owner, token);
            if (receivedSounds == null)
            {
                receivedSounds = new Dictionary<(string Owner, ulong Token), ReceivedSoundScope>();
                lifetime.Defer(((IRemoteUiSoundReceiver)this).ResetRemoteSounds);
            }
            var scopes = receivedSounds;
            if (!scopes.TryGetValue(key, out var scope) || !ReferenceEquals(scope.Catalogue, catalogue))
            {
                if (scope != null) CloseReceivedSound(scope);
                scopes[key] = scope = new ReceivedSoundScope(catalogue);
            }

            var acquisitions = themePackages.ForRemoteSounds(lifetime, catalogue);
            return soundHub.Play(owner, scope.Lifetime, sound, entry, acquisitions);
        }

        private void RetireReceivedSound(string owner, ulong token)
        {
            if (receivedSounds?.Remove((owner, token), out var scope) == true) CloseReceivedSound(scope);
        }

        void IRemoteUiSoundReceiver.ResetRemoteSounds()
        {
            if (receivedSounds == null) return;
            foreach (var scope in receivedSounds.Values) CloseReceivedSound(scope);
            receivedSounds.Clear();
        }

        private void CloseReceivedSound(ReceivedSoundScope scope)
        {
            soundHub?.Retire(scope.Lifetime);
            scope.Lifetime.Dispose();
        }

        private sealed class ReceivedSoundScope
        {
            internal ReceivedSoundScope(AdmittedUiCatalogue catalogue) => Catalogue = catalogue;
            internal AdmittedUiCatalogue Catalogue { get; }
            internal OwnerModLifetime Lifetime { get; } = new OwnerModLifetime();
        }
    }
}
