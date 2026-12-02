using System;

namespace TopiaForge.Mods
{
    /// <summary>Identifies an entry in the effective theme's identity palette.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiIdentityRef : IEquatable<UiIdentityRef>
    {
        /// <summary>Creates a reference from the exact palette entry id.</summary>
        /// <exception cref="ArgumentException">The id does not follow the theme identifier rules.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiIdentityRef(string id)
        {
            if (!UiThemeIds.IsAuthorId(id))
                throw new ArgumentException("An identity id must be a valid theme identifier.", nameof(id));

            Id = id;
        }

        /// <summary>Gets the ordinal palette entry id.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string Id { get; }

        /// <summary>Compares the palette entry ids using ordinal equality.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool Equals(UiIdentityRef? other) => other != null && StringComparer.Ordinal.Equals(Id, other.Id);

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public override bool Equals(object? obj) => obj is UiIdentityRef other && Equals(other);

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);
    }

    /// <summary>An immutable speaker name and optional palette identity for captions and logs.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiSpeaker : IEquatable<UiSpeaker>
    {
        internal const int MaximumNameLength = 32;

        /// <summary>Creates a speaker from 1 to 32 UTF-16 units of single-line plain text.</summary>
        /// <param name="name">The ordinary text of the speaker's name. Markup is treated as typed.</param>
        /// <param name="identity">The optional entry in the effective theme's identity palette.</param>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
        /// <exception cref="ArgumentException">The name is blank, too long, or contains invalid single-line text.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiSpeaker(string name, UiIdentityRef? identity = null)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            if (name.Length > MaximumNameLength || !UiPlainText.IsSingleLine(name))
                throw new ArgumentException("A speaker name must contain 1 to 32 units of single-line plain text.", nameof(name));

            Name = name;
            Identity = identity;
        }

        /// <summary>Gets the stored speaker name as plain text.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string Name { get; }

        /// <summary>Gets the optional palette identity for the speaker.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiIdentityRef? Identity { get; }

        /// <summary>Compares the ordinal speaker names and palette identities.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool Equals(UiSpeaker? other) =>
            other != null && StringComparer.Ordinal.Equals(Name, other.Name) && Equals(Identity, other.Identity);

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public override bool Equals(object? obj) => obj is UiSpeaker other && Equals(other);

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public override int GetHashCode() => HashCode.Combine(StringComparer.Ordinal.GetHashCode(Name), Identity);
    }

    /// <summary>Chooses how a participant's identity and name are presented.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public enum UiParticipantStyle
    {
        /// <summary>Shows the swatch, number, and name on one line.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Chip = 0,

        /// <summary>Shows the identity and name with a state word for lists and scoreboards.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Row = 1,

        /// <summary>Shows the swatch and number, with the name retained for accessibility.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Compact = 2
    }

    /// <summary>Describes a participant as known to the viewer.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public enum UiParticipantTalkState
    {
        /// <summary>The participant is present and quiet.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Idle = 0,

        /// <summary>The participant is currently audible to the viewer or transmitting on the viewer's own chip.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Talking = 1,

        /// <summary>The viewer has muted this participant locally.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        MutedByYou = 2,

        /// <summary>The host muted this participant, shown to the host and the muted participant.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        MutedByHost = 3,

        /// <summary>Voice is disabled or unavailable for the viewer's own participant.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        VoiceOff = 4,

        /// <summary>The participant has left since appearing in the viewer's roster.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Left = 5,

        /// <summary>The participant has never appeared in the viewer's roster.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Unknown = 6
    }

    /// <summary>Displays a session participant using the viewing player's own roster and voice state.</summary>
    /// <remarks>Create this node with the UiParticipants factories in TopiaForge.Mods.Multiplayer.</remarks>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiParticipant : UiNode
    {
        internal UiParticipant(string participant, UiIdentityRef? identity, UiParticipantStyle style,
            bool showTalkState, string? id) : base(id)
        {
            if (string.IsNullOrWhiteSpace(participant) || participant.Length > 128)
                throw new ArgumentException("A valid participant identity is required.", nameof(participant));
            foreach (var character in participant)
                if (char.IsControl(character))
                    throw new ArgumentException("A participant identity cannot contain control characters.", nameof(participant));
            if ((uint)style > (uint)UiParticipantStyle.Compact)
                throw new ArgumentOutOfRangeException(nameof(style));

            Participant = participant;
            Identity = identity;
            Style = style;
            ShowTalkState = showTalkState;
        }

        internal string Participant { get; }

        /// <summary>Gets the optional identity applied to the participant's swatch and number.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiIdentityRef? Identity { get; }

        /// <summary>Gets the authored visual arrangement.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiParticipantStyle Style { get; }

        /// <summary>Gets whether to show talk state in addition to presence information.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool ShowTalkState { get; }
    }
}
