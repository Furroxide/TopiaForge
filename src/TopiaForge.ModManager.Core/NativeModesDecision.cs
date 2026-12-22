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
    /// one modifying package marks them as modded; otherwise they play as normal. This file names no manifest type:
    /// <see cref="NativeModesPolicy"/> reads each package from its manifest, and the UI Gallery compiles this file with
    /// the front door's model to show its views over made-up packages.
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

        /// <summary>
        /// Rolls the packages a launch loads up to one decision: they are put in display order, by display name ignoring
        /// ASCII case and then by id, and the strongest effect among them wins.
        /// </summary>
        internal static NativeModesDecision RollUp(IEnumerable<PackageNativeModes> packages)
        {
            if (packages == null)
            {
                throw new ArgumentNullException(nameof(packages));
            }

            var ordered = packages
                .OrderBy(package => AsciiLower(package.DisplayName), StringComparer.Ordinal)
                .ThenBy(package => package.PackageId, StringComparer.Ordinal)
                .ToArray();
            var effect = ordered.Any(package => package.Effect == NativeModesEffect.Unsupported)
                ? NativeModesEffect.Unsupported
                : ordered.Any(package => package.Effect == NativeModesEffect.Modified)
                    ? NativeModesEffect.Modified
                    : NativeModesEffect.Unaffected;
            return new NativeModesDecision(effect, ordered);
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
    }
}
