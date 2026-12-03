using System;

namespace TopiaForge.Mods
{
    /// <summary>Identifies a sound declared by a theme pack in the calling mod's package.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class UiSoundRef : IEquatable<UiSoundRef>
    {
        /// <summary>Creates an ordinal reference from the package-local pack and sound ids.</summary>
        /// <param name="packId">The id of the theme pack that declares the sound.</param>
        /// <param name="soundId">The id of the sound within that pack.</param>
        /// <exception cref="ArgumentException">A supplied id is outside the package-local identifier format.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiSoundRef(string packId, string soundId)
        {
            if (!UiThemeIds.IsAuthorId(packId))
                throw new ArgumentException("The pack id must be a package-local lowercase identifier.", nameof(packId));
            if (!UiThemeIds.IsAuthorId(soundId))
                throw new ArgumentException("The sound id must be a package-local lowercase identifier.", nameof(soundId));
            PackId = packId;
            SoundId = soundId;
        }

        internal UiSoundRef(string packId, string soundId, ReadOnlySpan<byte> descriptorDigest)
            : this(packId, soundId)
        {
            if (descriptorDigest.Length != 32)
                throw new ArgumentException("A received sound requires a SHA-256 pack descriptor digest.", nameof(descriptorDigest));

            DescriptorDigest = descriptorDigest.ToArray();
        }

        internal ReadOnlyMemory<byte> DescriptorDigest { get; }

        /// <summary>Gets the package-local theme pack id.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string PackId { get; }

        /// <summary>Gets the sound id within the declared theme pack.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string SoundId { get; }

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool Equals(UiSoundRef? other) => other != null &&
            StringComparer.Ordinal.Equals(PackId, other.PackId) && StringComparer.Ordinal.Equals(SoundId, other.SoundId);

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public override bool Equals(object? obj) => Equals(obj as UiSoundRef);

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public override int GetHashCode() =>
            HashCode.Combine(StringComparer.Ordinal.GetHashCode(PackId), StringComparer.Ordinal.GetHashCode(SoundId));
    }
}
