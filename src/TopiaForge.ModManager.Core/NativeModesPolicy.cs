using System;
using System.Collections.Generic;
using System.Linq;

namespace TopiaForge.ModManager.Core
{
    /// <summary>How a package affects Robotopia's own modes: the demo, the saved game and level select.</summary>
    public enum NativeModesEffect
    {
        /// <summary>Robotopia's own modes play as normal while the package is loaded.</summary>
        Unaffected = 0,

        /// <summary>The package changes Robotopia's own modes. That may be its purpose.</summary>
        Modified = 1,

        /// <summary>Robotopia's own modes must not run while the package is loaded.</summary>
        Unsupported = 2,
    }

    /// <summary>Where a package's effect on Robotopia's own modes came from.</summary>
    public enum NativeModesSource
    {
        /// <summary>The manifest declares <c>nativeModes</c>.</summary>
        Declared = 0,

        /// <summary>The package declares contributions, whose games start in a session.</summary>
        Contributions = 1,

        /// <summary>Nothing else applied, so the package counts as changing them.</summary>
        Default = 2,
    }

    /// <summary>One package's effect on Robotopia's own modes, declared or inferred.</summary>
    public sealed class PackageNativeModes
    {
        public PackageNativeModes(string packageId, string displayName, NativeModesEffect effect, NativeModesSource source)
        {
            PackageId = packageId ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            Effect = effect;
            Source = source;
        }

        public string PackageId { get; }

        public string DisplayName { get; }

        public NativeModesEffect Effect { get; }

        public NativeModesSource Source { get; }

        /// <summary>Whether the author left the value to inference.</summary>
        public bool IsInferred => Source != NativeModesSource.Declared;
    }

    /// <summary>
    /// The effect a whole profile has on Robotopia's own modes. One unsupported package turns them off; otherwise
    /// one modifying package marks them as modded; otherwise they play as normal.
    /// </summary>
    public sealed class NativeModesDecision
    {
        /// <summary>The decision for a profile that loads no packages, such as Safe Mode.</summary>
        public static readonly NativeModesDecision None =
            new NativeModesDecision(NativeModesEffect.Unaffected, Array.Empty<PackageNativeModes>());

        internal NativeModesDecision(NativeModesEffect effect, IReadOnlyList<PackageNativeModes> packages)
        {
            Effect = effect;
            Packages = packages;
            Reasons = effect == NativeModesEffect.Unaffected
                ? (IReadOnlyList<PackageNativeModes>)Array.Empty<PackageNativeModes>()
                : packages.Where(package => package.Effect == effect).ToArray();
        }

        /// <summary>The profile's effect on Robotopia's own modes.</summary>
        public NativeModesEffect Effect { get; }

        /// <summary>Every package, in display order.</summary>
        public IReadOnlyList<PackageNativeModes> Packages { get; }

        /// <summary>
        /// The packages behind <see cref="Effect"/>, in display order. Empty when the profile leaves Robotopia's own
        /// modes unaffected: there is nothing to name.
        /// </summary>
        public IReadOnlyList<PackageNativeModes> Reasons { get; }

        /// <summary>Whether the player can start Robotopia's own modes at all.</summary>
        public bool AllowsNativeModes => Effect != NativeModesEffect.Unsupported;
    }

    /// <summary>
    /// Reads and infers each package's effect on Robotopia's own modes, and rolls a profile up to one decision.
    /// Mirrors <c>native_modes.dart</c> in <c>packages/launcher_domain</c>; the cases under
    /// <c>tests/fixtures/native-modes</c> run against both.
    /// </summary>
    public static class NativeModesPolicy
    {
        public const string UnaffectedValue = "unaffected";
        public const string ModifiedValue = "modified";
        public const string UnsupportedValue = "unsupported";
        public const string InvalidValueMessage = "nativeModes must be unaffected, modified or unsupported.";

        /// <summary>Reads a manifest value. Only the exact lower-case names are accepted.</summary>
        public static bool TryParse(string? value, out NativeModesEffect effect)
        {
            switch (value)
            {
                case UnaffectedValue:
                    effect = NativeModesEffect.Unaffected;
                    return true;
                case ModifiedValue:
                    effect = NativeModesEffect.Modified;
                    return true;
                case UnsupportedValue:
                    effect = NativeModesEffect.Unsupported;
                    return true;
                default:
                    effect = NativeModesEffect.Modified;
                    return false;
            }
        }

        /// <summary>The manifest value for <paramref name="effect"/>.</summary>
        public static string WireName(NativeModesEffect effect)
        {
            switch (effect)
            {
                case NativeModesEffect.Unaffected:
                    return UnaffectedValue;
                case NativeModesEffect.Unsupported:
                    return UnsupportedValue;
                default:
                    return ModifiedValue;
            }
        }

        /// <summary>The name the shared fixtures use for <paramref name="source"/>.</summary>
        public static string WireName(NativeModesSource source)
        {
            switch (source)
            {
                case NativeModesSource.Declared:
                    return "declared";
                case NativeModesSource.Contributions:
                    return "contributions";
                default:
                    return "default";
            }
        }

        /// <summary>
        /// Reads <paramref name="manifest"/>'s declared value, or infers one when it declares none. A package with
        /// contributions counts as unaffected, because its games start inside a session scope. Every other package
        /// counts as modified until its author says otherwise, and so does one that declares a value that is not one of
        /// the three, even an empty one: a wrong "modified" costs a save copy and a label, while a wrong "unaffected"
        /// would leave the player's save unprotected.
        /// </summary>
        public static PackageNativeModes Of(ModManifest manifest)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException(nameof(manifest));
            }

            NativeModesEffect effect;
            NativeModesSource source;
            if (TryParse(manifest.NativeModes, out var declared))
            {
                effect = declared;
                source = NativeModesSource.Declared;
            }
            else if (manifest.NativeModes == null && HasContributions(manifest.Contributions))
            {
                effect = NativeModesEffect.Unaffected;
                source = NativeModesSource.Contributions;
            }
            else
            {
                effect = NativeModesEffect.Modified;
                source = NativeModesSource.Default;
            }

            var displayName = string.IsNullOrWhiteSpace(manifest.Name) ? manifest.Id : manifest.Name;
            return new PackageNativeModes(manifest.Id, displayName, effect, source);
        }

        /// <summary>Resolves the decision for the packages a launch loads.</summary>
        public static NativeModesDecision Resolve(IEnumerable<ModManifest> manifests)
        {
            if (manifests == null)
            {
                throw new ArgumentNullException(nameof(manifests));
            }

            var packages = manifests
                .Select(Of)
                .OrderBy(package => AsciiLower(package.DisplayName), StringComparer.Ordinal)
                .ThenBy(package => package.PackageId, StringComparer.Ordinal)
                .ToArray();
            var effect = packages.Any(package => package.Effect == NativeModesEffect.Unsupported)
                ? NativeModesEffect.Unsupported
                : packages.Any(package => package.Effect == NativeModesEffect.Modified)
                    ? NativeModesEffect.Modified
                    : NativeModesEffect.Unaffected;
            return new NativeModesDecision(effect, packages);
        }

        /// <summary>
        /// Folds only ASCII letters, so the order matches the Dart resolver whatever each runtime's Unicode tables say.
        /// </summary>
        private static string AsciiLower(string value)
        {
            var characters = value.ToCharArray();
            for (var index = 0; index < characters.Length; index++)
            {
                if (characters[index] >= 'A' && characters[index] <= 'Z') characters[index] = (char)(characters[index] + 32);
            }

            return new string(characters);
        }

        private static bool HasContributions(ModContributions? contributions) =>
            contributions != null
            && ((contributions.Worlds?.Count ?? 0) > 0
                || (contributions.Gamemodes?.Count ?? 0) > 0
                || (contributions.LaunchTargets?.Count ?? 0) > 0);
    }
}
