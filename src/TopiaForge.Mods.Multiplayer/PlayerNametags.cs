using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    /// <summary>Specifies one whole decoration for a player's name tag.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class NametagDecoration
    {
        internal const int MaximumBadgeLength = 12;

        /// <summary>Creates a decoration with optional badge, palette identity and marker glyph.</summary>
        /// <param name="badge">An optional badge of 1 to 12 UTF-16 units of single-line plain text.</param>
        /// <param name="badgeTone">The semantic foreground tone for the badge.</param>
        /// <param name="identity">The optional identity in the decorating scope's theme palette.</param>
        /// <param name="marker">An optional glyph placed before the player's name.</param>
        /// <exception cref="ArgumentException">The badge is blank, too long or contains invalid single-line text.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="badgeTone"/> or <paramref name="marker"/> is undefined.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public NametagDecoration(string? badge = null, UiTone badgeTone = UiTone.Accent,
            UiIdentityRef? identity = null, UiGlyph? marker = null)
        {
            if (badge != null && (badge.Length > MaximumBadgeLength || !UiPlainText.IsSingleLine(badge)))
                throw new ArgumentException("A badge must contain 1 to 12 units of single-line plain text.", nameof(badge));
            if (!Enum.IsDefined(typeof(UiTone), badgeTone)) throw new ArgumentOutOfRangeException(nameof(badgeTone));
            if (marker is { } glyph) UiGlyphLabels.Validate(glyph, nameof(marker));
            Badge = badge;
            BadgeTone = badgeTone;
            Identity = identity;
            Marker = marker;
        }

        /// <summary>Gets the optional literal label of the badge.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string? Badge { get; }

        /// <summary>Gets the badge's semantic foreground tone.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiTone BadgeTone { get; }

        /// <summary>Gets the optional scope palette reference. An unknown entry draws the grey question-mark identity.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiIdentityRef? Identity { get; }

        /// <summary>Gets the optional marker glyph shown before the player's name.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiGlyph? Marker { get; }
    }

    /// <summary>
    /// Host-only changes to the name tags addressed viewers see. Leases end when disposed, when their scope ends,
    /// or for an addressed viewer who leaves. Name tags still obey the viewer's hide set and line of sight.
    /// </summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public interface INametagView
    {
        /// <summary>Hides the captured list of at most 256 targets until the lease ends.</summary>
        /// <param name="targets">The players whose tags to hide, or null to hide every other player, including later joiners.</param>
        /// <returns>The lease, or a refusal if authority, target, viewer support or the 256-live-hide limit prevents the change.</returns>
        [RequiresTopiaForge(UiKitRelease.K4)]
        OperationResult<IViewLease> Hide(IEnumerable<IPlayer>? targets = null);

        /// <summary>Decorates one player's tag for these viewers. The newest live decoration wins whole.</summary>
        /// <param name="target">The current player whose tag to decorate.</param>
        /// <param name="decoration">The decoration, with any identity resolved in the owning scope's theme.</param>
        /// <returns>The lease, or a refusal if authority, target, viewer support or the 256-live-decoration limit prevents the change.</returns>
        [RequiresTopiaForge(UiKitRelease.K4)]
        OperationResult<IViewLease> Decorate(IPlayer target, NametagDecoration decoration);
    }

    public partial interface IPlayer
    {
        /// <summary>Gets host-only name-tag changes addressed to this player.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        INametagView Nametags => UnavailableNametagView.Instance;
    }

    internal sealed class UnavailableNametagView : INametagView
    {
        private static readonly OperationResult<IViewLease> Unavailable =
            OperationResult<IViewLease>.Failure(ModErrorCode.Unavailable, "Name-tag controls are unavailable.");
        internal static readonly INametagView Instance = new UnavailableNametagView();
        private UnavailableNametagView() { }
        public OperationResult<IViewLease> Hide(IEnumerable<IPlayer>? targets = null) => Unavailable;
        public OperationResult<IViewLease> Decorate(IPlayer target, NametagDecoration decoration) => Unavailable;
    }
}
