using System;
using System.Collections.Generic;
using System.Linq;

namespace TopiaForge.ModManager.Core
{
    /// <summary>
    /// Reads and infers each package's effect on Robotopia's own modes from its manifest, and rolls a profile up to one
    /// decision with <see cref="NativeModesDecision.RollUp"/>. Mirrors <c>native_modes.dart</c> in
    /// <c>packages/launcher_domain</c>; the cases under <c>tests/fixtures/native-modes</c> run against both.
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

        /// <summary>Resolves the decision for the packages a launch loads, each read from its manifest.</summary>
        public static NativeModesDecision Resolve(IEnumerable<ModManifest> manifests)
        {
            if (manifests == null)
            {
                throw new ArgumentNullException(nameof(manifests));
            }

            return NativeModesDecision.RollUp(manifests.Select(Of));
        }

        private static bool HasContributions(ModContributions? contributions) =>
            contributions != null
            && ((contributions.Worlds?.Count ?? 0) > 0
                || (contributions.Gamemodes?.Count ?? 0) > 0
                || (contributions.LaunchTargets?.Count ?? 0) > 0);
    }
}
