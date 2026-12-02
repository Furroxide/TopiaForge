using System.Globalization;

namespace TopiaForge.Mods.Testing
{
    /// <summary>Captures one player's name tag as it appears to one fake viewer.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class FakeNametagState
    {
        internal FakeNametagState(bool hidden, NametagDecoration? decoration, UiIdentityEntry? identity, bool shown, float textScale)
        {
            HiddenByLease = hidden;
            Decoration = decoration;
            Shown = shown;
            TextScale = textScale;
            if (decoration?.Identity == null) return;
            IdentityLabel = identity?.Number.ToString(CultureInfo.InvariantCulture) ?? UiIdentityPresentation.UnknownNumber;
            IdentityColor = identity?.Color ?? UiIdentityPresentation.UnknownColor;
            IdentityPattern = identity?.Pattern ?? UiIdentityPattern.Solid;
        }

        /// <summary>Gets whether a live name-tag hide lease covers this target for this viewer.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool HiddenByLease { get; }

        /// <summary>Gets the newest live decoration when the tag is shown.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public NametagDecoration? Decoration { get; }

        /// <summary>Gets whether the tag passes the viewer's leases, hide set, sight, nameplate and distance checks.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool Shown { get; }

        /// <summary>Gets the viewer's UI scale, independent of the target's distance.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float TextScale { get; }

        internal string? IdentityLabel { get; }
        internal UiThemeColor? IdentityColor { get; }
        internal UiIdentityPattern? IdentityPattern { get; }
    }
}
