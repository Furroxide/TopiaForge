using System.Collections.Generic;

namespace TopiaForge.Mods.Internal
{
    /// <summary>The provider's identity-list lifetime on the viewing process.</summary>
    internal interface IInternalUiParticipantRoster
    {
        /// <summary>Changes when the prior participant list's identities can be assigned to other players.</summary>
        ulong ParticipantListGeneration { get; }
    }

    /// <summary>A provider that exposes the current roster without rebuilding the session snapshot.</summary>
    internal interface IInternalUiParticipantRosterView : IInternalUiParticipantRoster
    {
        /// <summary>Gets the current identity list independently of the simulation tick.</summary>
        UiParticipantRoster CurrentRoster { get; }
    }

    internal readonly struct UiParticipantRoster
    {
        internal UiParticipantRoster(MultiplayerSessionId id, MultiplayerSessionState state,
            IReadOnlyList<MultiplayerParticipant> participants, ulong generation)
        {
            Id = id;
            State = state;
            Participants = participants;
            Generation = generation;
        }

        internal MultiplayerSessionId Id { get; }
        internal MultiplayerSessionState State { get; }
        internal IReadOnlyList<MultiplayerParticipant>? Participants { get; }
        // Changes when the prior participant list's identities can be assigned to other players.
        internal ulong Generation { get; }

        internal static UiParticipantRoster FromSnapshot(MultiplayerSessionSnapshot? snapshot, ulong generation = 0) =>
            snapshot == null ? default : new UiParticipantRoster(snapshot.Id, snapshot.State, snapshot.Participants, generation);
    }
}
