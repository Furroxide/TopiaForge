using System;

namespace TopiaForge.Mods
{
    /// <summary>Creates participant displays and speaker snapshots from the multiplayer roster.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public static class UiParticipants
    {
        /// <summary>Creates a participant node resolved from this session identity on each viewer.</summary>
        /// <param name="participant">The provider's session-scoped participant identity.</param>
        /// <param name="identity">The optional identity in the effective theme's palette.</param>
        /// <param name="style">The layout for the participant display.</param>
        /// <param name="showTalkState">Whether to show voice state. Left and Unknown are always shown.</param>
        /// <param name="id">The optional stable composition id.</param>
        /// <exception cref="ArgumentException"><paramref name="participant"/> is invalid.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is invalid.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public static UiParticipant For(ParticipantId participant, UiIdentityRef? identity = null,
            UiParticipantStyle style = UiParticipantStyle.Chip, bool showTalkState = true, string? id = null)
        {
            if (!participant.IsValid)
                throw new ArgumentException("A valid participant identity is required.", nameof(participant));

            return new UiParticipant(participant.Value, identity, style, showTalkState, id);
        }

        /// <summary>Creates a participant node using the player's session identity.</summary>
        /// <param name="player">The player whose identity the viewer will resolve.</param>
        /// <param name="identity">The optional identity in the effective theme's palette.</param>
        /// <param name="style">The layout for the participant display.</param>
        /// <param name="showTalkState">Whether to show voice state. Left and Unknown are always shown.</param>
        /// <param name="id">The optional stable composition id.</param>
        /// <exception cref="ArgumentNullException"><paramref name="player"/> is null.</exception>
        /// <exception cref="ArgumentException">The player's participant identity is invalid.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is invalid.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public static UiParticipant For(IPlayer player, UiIdentityRef? identity = null,
            UiParticipantStyle style = UiParticipantStyle.Chip, bool showTalkState = true, string? id = null)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));

            return For(player.Id, identity, style, showTalkState, id);
        }

        /// <summary>Snapshots the player's current name as single-line text of at most 32 UTF-16 units.</summary>
        /// <remarks>A truncated name ends with an ellipsis. A name with no visible text becomes "Unnamed player."</remarks>
        /// <param name="player">The player whose current display name is captured.</param>
        /// <param name="identity">The optional identity to store with the speaker.</param>
        /// <exception cref="ArgumentNullException"><paramref name="player"/> is null.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public static UiSpeaker Speaker(IPlayer player, UiIdentityRef? identity = null)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));

            return new UiSpeaker(PlainName(player.DisplayName, UiSpeaker.MaximumNameLength), identity);
        }

        internal static string PlainName(string? displayName, int maximumLength)
        {
            var name = UiPlainText.Sanitize(displayName, maximumLength);
            return name.Length == 0 ? "Unnamed player" : name;
        }
    }
}
