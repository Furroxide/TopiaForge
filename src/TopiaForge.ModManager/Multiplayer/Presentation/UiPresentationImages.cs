using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>Projects package-local image metadata into an immutable, bounded presentation tree.</summary>
    internal static class UiPresentationImages
    {
        internal static OperationResult<bool> Prepare(UiNode? content, UiThemeScope? scope, UiThemeDescriptor? theme,
            out UiNode? presentation)
        {
            presentation = null;
            try
            {
                // Check depth and node count before walking either the styles or the image references.
                UiComposition.Validate(content);
                var identity = UiIdentityAdmission.Check(content, theme);
                if (!identity.Succeeded) return identity;
                var styles = UiPresentationTheme.StylesValid(content, theme);
                if (!styles.Succeeded) return styles;
                if (content == null) return UiPresentationTheme.Allowed;
                var soundResult = UiPresentationTheme.Allowed;
                presentation = UiTreeProjection.Rewrite(content, Project);
                return !soundResult.Succeeded ? soundResult : presentation == null ? ImageMissing : UiPresentationTheme.Allowed;

                UiNode? Project(UiNode candidate)
                {
                    if (candidate is UiImage image) return NormalizeImage(image, scope);
                    if (candidate is UiActionSlot { Image: not null } slot) return NormalizeSlot(slot, scope);
                    if (candidate is not UiAnimatedSwitcher { Cue: { } cue } switcher) return candidate;
                    soundResult = UiPresentationSounds.Resolve(scope, cue, out var pack, out _);
                    if (!soundResult.Succeeded) return null;
                    if (!cue.DescriptorDigest.IsEmpty) return candidate;
                    var exact = new UiSoundRef(cue.PackId, cue.SoundId, pack!.Digest.Span);
                    return new UiAnimatedSwitcher(switcher.Id!, switcher.Child, switcher.Key, switcher.Enter, switcher.Exit, exact);
                }
            }
            catch (ArgumentException error)
            {
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, error.Message);
            }
        }

        private static readonly OperationResult<bool> ImageMissing = OperationResult<bool>.Failure(ModErrorCode.NotFound,
            "$.images: This package does not declare the requested UI image.");

        private static UiImage? NormalizeImage(UiImage image, UiThemeScope? scope)
        {
            if (scope == null || !scope.TryDescribe(image.Image.PackId, out var pack) || pack == null ||
                UiImageProjection.Find(pack, image.Image.ImageId) is not { } metadata)
                return null;
            var frame = UiImageProjection.ResolveFrame(image, metadata);
            return image.Width == frame.Width && image.Height == frame.Height &&
                image.PackDescriptorDigest.Span.SequenceEqual(pack.Digest.Span) ? image
                : image.WithWireMetadata(frame.Width, frame.Height, pack.Digest.Span);
        }

        private static UiActionSlot? NormalizeSlot(UiActionSlot slot, UiThemeScope? scope)
        {
            var image = NormalizeImage(UiImageProjection.ForActionSlot(slot, remote: false), scope);
            if (image == null) return null;
            return slot.PackDescriptorDigest.Span.SequenceEqual(image.PackDescriptorDigest.Span) ? slot
                : slot.WithWireImageDigest(image.PackDescriptorDigest.Span);
        }

        internal static bool ViewerAdmits(UiNode? node, UiRemoteThemeSelection selection)
        {
            var catalogue = selection.Package?.Manifest.AdmittedUi;
            return catalogue == null || Admits(node, catalogue);
        }

        private static bool Admits(UiNode? node, AdmittedUiCatalogue catalogue)
        {
            if (node == null) return true;
            if (node is UiAnimatedSwitcher { Cue: { } cue } && !UiPresentationSounds.Resolve(catalogue, cue, out _).Succeeded)
                return false;
            if (node is UiImage image) return AdmitsImage(image, catalogue);
            if (node is UiActionSlot { Image: not null } slot)
                return AdmitsImage(UiImageProjection.ForActionSlot(slot, remote: true), catalogue);

            var children = UiNodeChildren.Of(node);
            for (var index = 0; index < children.Count; index++)
                if (!Admits(children[index], catalogue)) return false;
            return true;
        }

        private static bool AdmitsImage(UiImage image, AdmittedUiCatalogue catalogue)
        {
            // Unknown or different descriptors have no local art authority. Keep the transmitted box for fallback.
            if (!catalogue.TryGet(image.Image.PackId, out var pack) ||
                !image.PackDescriptorDigest.Span.SequenceEqual(pack.Digest.Span)) return true;
            var metadata = UiImageProjection.Find(pack, image.Image.ImageId);
            if (metadata == null) return false;
            try { _ = UiImageProjection.ResolveFrame(image, metadata); }
            catch (ArgumentException) { return false; }
            return true;
        }

    }
}
