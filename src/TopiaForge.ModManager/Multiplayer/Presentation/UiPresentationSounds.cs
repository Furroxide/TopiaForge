using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>Checks a cue against the exact descriptor of its admitted owning package.</summary>
    internal static class UiPresentationSounds
    {
        private static readonly OperationResult<bool> Missing = OperationResult<bool>.Failure(ModErrorCode.NotFound,
            "This package does not declare the requested UI sound.");
        private static readonly OperationResult<bool> Foreign = OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
            "The UI sound reference belongs to another package descriptor.");

        internal static OperationResult<bool> Resolve(UiThemeScope? scope, UiSoundRef sound,
            out UiThemeDescriptor? pack, out UiThemeSound? entry)
        {
            if (scope == null || !scope.TryDescribe(sound.PackId, out pack)) pack = null;
            return Resolve(pack, sound, out entry);
        }

        internal static OperationResult<bool> Resolve(AdmittedUiCatalogue? catalogue, UiSoundRef sound, out UiThemeSound? entry)
        {
            var pack = catalogue != null && catalogue.TryGet(sound.PackId, out var declared) ? declared : null;
            return Resolve(pack, sound, out entry);
        }

        private static OperationResult<bool> Resolve(UiThemeDescriptor? pack, UiSoundRef sound, out UiThemeSound? entry)
        {
            entry = null;
            if (!sound.DescriptorDigest.IsEmpty && (pack == null || !sound.DescriptorDigest.Span.SequenceEqual(pack.Digest.Span)))
                return Foreign;
            entry = pack?.FindSound(sound.SoundId);
            return entry == null ? Missing : UiPresentationTheme.Allowed;
        }

        internal static OperationResult<bool> CheckTree(UiNode? node, UiThemeScope? scope)
        {
            if (node == null) return UiPresentationTheme.Allowed;
            if (node is UiAnimatedSwitcher { Cue: { } cue })
            {
                var result = Resolve(scope, cue, out _, out _);
                if (!result.Succeeded) return result;
            }
            var children = UiNodeChildren.Of(node);
            for (var index = 0; index < children.Count; index++)
            {
                var result = CheckTree(children[index], scope);
                if (!result.Succeeded) return result;
            }
            return UiPresentationTheme.Allowed;
        }
    }
}
