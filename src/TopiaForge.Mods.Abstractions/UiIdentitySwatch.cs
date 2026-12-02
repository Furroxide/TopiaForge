using System;

namespace TopiaForge.Mods
{
    /// <summary>Displays a 36 by 36 palette swatch with a pattern, border and readable identity number.</summary>
    /// <remarks>
    /// The containing surface's theme supplies the identity and the accessible name and number.
    /// A new composition requires a declared entry. If a later theme lacks that entry, a retained swatch shows a question mark.
    /// </remarks>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class UiIdentitySwatch : UiNode
    {
        /// <summary>Creates a presentation-only swatch for a palette entry.</summary>
        /// <param name="identity">The identity declared by the containing surface's effective theme.</param>
        /// <param name="id">An optional node identifier within the composition.</param>
        /// <exception cref="ArgumentNullException"><paramref name="identity"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="id"/> is invalid.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiIdentitySwatch(UiIdentityRef identity, string? id = null) : base(id) =>
            Identity = identity ?? throw new ArgumentNullException(nameof(identity));

        /// <summary>Gets the identity in the containing surface's effective palette.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiIdentityRef Identity { get; }
    }
}
