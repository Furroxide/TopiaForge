using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>Shares acquisitions only among scopes using the same immutable admitted package catalogue.</summary>
    internal sealed class UnityUiThemePackages
    {
        private readonly IHostDispatcher dispatcher;
        private readonly ConditionalWeakTable<AdmittedUiCatalogue, Package> packages =
            new ConditionalWeakTable<AdmittedUiCatalogue, Package>();
        internal UnityUiThemePackages(IHostDispatcher dispatcher) { this.dispatcher = dispatcher; }

        internal UiThemeAcquisitions ForPackage(IModLifetime owner, AdmittedUiCatalogue catalogue)
        {
            var package = GetPackage(catalogue);
            if (package.Visual == null ||
                (package.VisualOwner!.IsStopping && !owner.IsStopping))
            {
                package.Visual = new UiThemeAcquisitions(dispatcher, owner, package.Loader);
                package.Visual.ResidencyReleased += package.RetireUnclaimedSounds;
                package.VisualOwner = owner;
            }
            return package.Visual;
        }

        internal UnityUiSoundAcquisitions ForSounds(IModLifetime packageOwner, AdmittedUiCatalogue catalogue)
        {
            UnityMainThreadGuard.AssertCurrent();
            var package = GetPackage(catalogue);
            if (package.SoundEpochs.TryGetValue(packageOwner, out var existing)) return existing;
            if (package.SoundHasSessionOwner && package.CurrentSounds is { } current && current.TryPromote(packageOwner))
            {
                package.SoundEpochs.Add(packageOwner, current);
                package.SoundHasSessionOwner = false;
                return current;
            }
            return InstallSoundOwner(package, catalogue, packageOwner, sessionOwner: false);
        }

        internal UnityUiSoundAcquisitions ForRemoteSounds(IModLifetime session, AdmittedUiCatalogue catalogue)
        {
            UnityMainThreadGuard.AssertCurrent();
            var package = GetPackage(catalogue);
            if (package.CurrentSounds is { IsActive: true } current) return current;
            if (package.VisualOwner is { IsStopping: false } visual && !ReferenceEquals(visual, session))
            {
                if (!package.SoundEpochs.TryGetValue(visual, out var existing))
                    return ForSounds(visual, catalogue);
                if (existing.IsActive) return existing;
            }
            if (package.SoundEpochs.TryGetValue(session, out var seeded))
            {
                if (session.IsStopping || seeded.IsActive) return seeded;
                package.SoundEpochs.Remove(session);
            }
            return InstallSoundOwner(package, catalogue, session, sessionOwner: true);
        }

        private UnityUiSoundAcquisitions InstallSoundOwner(Package package, AdmittedUiCatalogue catalogue,
            IModLifetime packageOwner, bool sessionOwner)
        {
            var stopping = packageOwner.IsStopping;
            var preceding = stopping ? Task.CompletedTask : package.CurrentSounds?.RetireAsync() ?? Task.CompletedTask;
            var created = new UnityUiSoundAcquisitions(dispatcher, packageOwner, catalogue,
                package.Loader.LoadSoundAsync, preceding, package.RetainsSound);
            package.SoundEpochs.Add(packageOwner, created);
            if (!stopping)
            {
                package.CurrentSounds = created;
                package.SoundHasSessionOwner = sessionOwner;
            }
            return created;
        }

        private Package GetPackage(AdmittedUiCatalogue catalogue)
        {
            if (packages.TryGetValue(catalogue, out var package)) return package;
            package = new Package(new UnityUiThemeNativeLoader(dispatcher, catalogue));
            packages.Add(catalogue, package);
            return package;
        }

        private sealed class Package
        {
            internal Package(UnityUiThemeNativeLoader loader) { Loader = loader; }
            internal readonly UnityUiThemeNativeLoader Loader;
            internal IModLifetime? VisualOwner;
            internal UiThemeAcquisitions? Visual;
            internal readonly ConditionalWeakTable<IModLifetime, UnityUiSoundAcquisitions> SoundEpochs =
                new ConditionalWeakTable<IModLifetime, UnityUiSoundAcquisitions>();
            internal UnityUiSoundAcquisitions? CurrentSounds;
            internal bool SoundHasSessionOwner;

            internal bool RetainsSound(UiThemeSound sound) => Visual?.RetainsSound(sound) == true;

            internal void RetireUnclaimedSounds() => CurrentSounds?.RetireUnclaimed();
        }
    }
}
