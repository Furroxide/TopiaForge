using System;

namespace TopiaForge.Mods
{
    /// <summary>A short plain-text log tag with a semantic fill and readable foreground.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiLogTag : IEquatable<UiLogTag>
    {
        internal const int MaximumLabelLength = 24;

        /// <summary>Creates a tag with 1 to 24 UTF-16 units of single-line plain text.</summary>
        /// <param name="label">The tag's literal text.</param>
        /// <param name="role">The fill and foreground pair from the effective theme.</param>
        /// <exception cref="ArgumentNullException"><paramref name="label"/> is null.</exception>
        /// <exception cref="ArgumentException">The label is blank, too long, or contains invalid single-line text.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="role"/> is undefined.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiLogTag(string label, UiPaintRole role = UiPaintRole.Surface)
        {
            if (label == null) throw new ArgumentNullException(nameof(label));
            if (label.Length > MaximumLabelLength || !UiPlainText.IsSingleLine(label))
                throw new ArgumentException("A log tag must contain 1 to 24 units of single-line plain text.", nameof(label));
            if (!Enum.IsDefined(typeof(UiPaintRole), role)) throw new ArgumentOutOfRangeException(nameof(role));

            Label = label;
            Role = role;
        }

        internal string Label { get; }
        internal UiPaintRole Role { get; }

        /// <summary>Compares the tag's ordinal label and semantic paint role.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool Equals(UiLogTag? other) =>
            other != null && Role == other.Role && StringComparer.Ordinal.Equals(Label, other.Label);

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public override bool Equals(object? obj) => obj is UiLogTag other && Equals(other);

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public override int GetHashCode() => HashCode.Combine(StringComparer.Ordinal.GetHashCode(Label), Role);
    }
}
