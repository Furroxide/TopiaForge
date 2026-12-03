using System;

namespace TopiaForge.Mods
{
    /// <summary>Controls how an image preserves its aspect ratio within its bounds.</summary>
    [RequiresTopiaForge(UiKitRelease.K1)]
    public enum UiImageFit
    {
        /// <summary>Shows the whole image, with unused space around it as needed.</summary>
        Contain = 0,
        /// <summary>Fills the image bounds with a centered crop.</summary>
        Cover = 1
    }

    /// <summary>Draws a verified image from the calling mod's package.</summary>
    [RequiresTopiaForge(UiKitRelease.K1)]
    public sealed class UiImage : UiNode
    {
        /// <summary>Creates an image with a plain-text label and optional independently sized axes.</summary>
        /// <remarks>
        /// Each explicit axis must be between 1 and 1,024 reference units. An omitted axis uses the declared
        /// sprite's pixel dimension and is subject to the same limit. Contain and cover preserve the sprite's aspect ratio.
        /// The host verifies package ownership, image metadata, and mask format before rendering. A tint is allowed only for a mask.
        /// </remarks>
        public UiImage(UiImageRef image, string semanticLabel, float? width = null, float? height = null,
            UiImageFit fit = UiImageFit.Contain, UiTone? tint = null,
            bool decorative = false, string? id = null)
            : this(image, semanticLabel, width, height, fit, tint, decorative, id, default, null)
        {
        }

        /// <summary>Creates a package mask image tinted by a palette identity with an accompanying number badge.</summary>
        /// <param name="image">The package-local image reference. The host verifies the mask during admission.</param>
        /// <param name="semanticLabel">The ordinary text label, or an empty string for decorative art.</param>
        /// <param name="identity">The entry in the effective theme's identity palette.</param>
        /// <param name="width">The width in reference units, or null for the verified sprite width.</param>
        /// <param name="height">The height in reference units, or null for the verified sprite height.</param>
        /// <param name="fit">The aspect-preserving fit within the image bounds.</param>
        /// <param name="decorative">Whether the image is purely visual.</param>
        /// <param name="id">The optional stable composition id.</param>
        /// <remarks>Both resolved axes must be at least 36 reference units for admission.</remarks>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public static UiImage IdentityTinted(UiImageRef image, string semanticLabel, UiIdentityRef identity,
            float? width = null, float? height = null, UiImageFit fit = UiImageFit.Contain,
            bool decorative = false, string? id = null) =>
            new UiImage(image, semanticLabel, width, height, fit, null, decorative, id, default,
                identity ?? throw new ArgumentNullException(nameof(identity)));

        internal UiImage(UiImageRef image, string semanticLabel, float width, float height, UiImageFit fit,
            UiTone? tint, bool decorative, string? id, ReadOnlySpan<byte> packDescriptorDigest)
            : this(image, semanticLabel, width, height, fit, tint, decorative, id, packDescriptorDigest, null)
        {
        }

        internal UiImage(UiImageRef image, string semanticLabel, float width, float height, UiImageFit fit,
            UiTone? tint, bool decorative, string? id, ReadOnlySpan<byte> packDescriptorDigest, UiIdentityRef? identityTint)
            : this(image, semanticLabel, (float?)width, (float?)height, fit, tint, decorative, id,
                CopyDigest(packDescriptorDigest), identityTint)
        {
        }

        private UiImage(UiImageRef image, string semanticLabel, float? width, float? height, UiImageFit fit,
            UiTone? tint, bool decorative, string? id, ReadOnlyMemory<byte> packDescriptorDigest, UiIdentityRef? identityTint)
            : base(id)
        {
            Image = image ?? throw new ArgumentNullException(nameof(image));
            UiArtValues.Label(semanticLabel, decorative, nameof(semanticLabel));
            UiArtValues.ImageDimension(width, nameof(width));
            UiArtValues.ImageDimension(height, nameof(height));
            if (!Enum.IsDefined(typeof(UiImageFit), fit))
                throw new ArgumentOutOfRangeException(nameof(fit));
            if (tint is UiTone tone && !Enum.IsDefined(typeof(UiTone), tone))
                throw new ArgumentOutOfRangeException(nameof(tint));
            if (tint.HasValue && identityTint != null)
                throw new ArgumentException("An identity-tinted image cannot also have a tone tint.", nameof(identityTint));

            SemanticLabel = semanticLabel;
            Width = width;
            Height = height;
            Fit = fit;
            Tint = tint;
            IdentityTint = identityTint;
            Decorative = decorative;
            PackDescriptorDigest = packDescriptorDigest;
        }

        /// <summary>Gets the package-local image reference.</summary>
        public UiImageRef Image { get; }
        /// <summary>Gets the authored semantic label, or an empty string for decorative art.</summary>
        public string SemanticLabel { get; }
        /// <summary>Gets the requested width, or null to use the verified sprite width.</summary>
        public float? Width { get; }
        /// <summary>Gets the requested height, or null to use the verified sprite height.</summary>
        public float? Height { get; }
        /// <summary>Gets the aspect-preserving fit within the allocated image bounds.</summary>
        public UiImageFit Fit { get; }
        /// <summary>Gets the authored tone tint for a mask, when present.</summary>
        public UiTone? Tint { get; }
        /// <summary>Gets the palette identity used to tint a mask, when present.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiIdentityRef? IdentityTint { get; }
        /// <summary>Gets whether the image is purely visual.</summary>
        public bool Decorative { get; }

        // Present on an outgoing normalized image or decoded presentation only.
        internal ReadOnlyMemory<byte> PackDescriptorDigest { get; }

        internal UiImage WithWireMetadata(float width, float height, ReadOnlySpan<byte> packDescriptorDigest) =>
            new UiImage(Image, SemanticLabel, width, height, Fit, Tint, Decorative, Id, packDescriptorDigest, IdentityTint);

        private static ReadOnlyMemory<byte> CopyDigest(ReadOnlySpan<byte> packDescriptorDigest)
        {
            if (packDescriptorDigest.Length != 32)
                throw new ArgumentException("A remote image requires its package-local theme descriptor's SHA-256 digest.",
                    nameof(packDescriptorDigest));
            return packDescriptorDigest.ToArray();
        }
    }

    internal static class UiArtValues
    {
        internal static void Label(string text, bool decorative, string parameter)
        {
            if (text == null) throw new ArgumentNullException(parameter);
            if (decorative)
            {
                if (text.Length != 0)
                    throw new ArgumentException("Decorative art cannot also have a semantic label.", parameter);
            }
            else if (text.Length > 256 || string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("A plain-text label of 1 to 256 units is required.", parameter);
            }
        }

        internal static void ImageDimension(float? value, string parameter)
        {
            if (value is float size && !(size >= 1f && size <= 1024f))
                throw new ArgumentOutOfRangeException(parameter, "Image dimensions must be between 1 and 1,024 units.");
        }

        internal static void PaintRole(UiPaintRole role, string parameter)
        {
            if (!Enum.IsDefined(typeof(UiPaintRole), role))
                throw new ArgumentOutOfRangeException(parameter);
        }
    }
}
