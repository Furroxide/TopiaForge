using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Ui.Ballot;
using static TopiaForge.Samples.Ui.ExampleLobbyLayout;

namespace TopiaForge.Samples.Ui
{
    internal sealed partial class ExampleLobby
    {
        internal const string SurfaceId = ExampleLobbyLayout.SurfaceId;
        internal const string VoteId = ExampleLobbyLayout.VoteId;
        internal const string VoteTitle = ExampleLobbyLayout.VoteTitle;
        internal const string SkipLabel = ExampleLobbyLayout.VoteSkipLabel;
        internal const string TieNote = ExampleLobbyLayout.TieNote;
        internal const string OpenVote = ExampleLobbyLayout.OpenVote;
        internal const string ToggleReady = ExampleLobbyLayout.ToggleReady;
        internal const string Leave = ExampleLobbyLayout.Leave;
        private const double VoteSeconds = 30d;

        private static readonly BallotOption[] Options =
            Array.ConvertAll(Maps, map => new BallotOption(map.Id, map.Label));

        private UiSurfaceRequest Request(Viewer viewer)
        {
            return ExampleLobbyLayout.Request(presentation, Roster(), counts, VoteStatus(),
                Buttons(viewer), talkAction, chatAction, readyCue);
        }

        private SeatDisplay[] Roster()
        {
            var rows = new SeatDisplay[seats.Count];
            for (var index = 0; index < rows.Length; index++)
            {
                var seat = seats[index];
                var participant = UiParticipants.For(seat.Player, seat.Identity, UiParticipantStyle.Row, showTalkState: true,
                    id: "lobby.participant." + seat.Suffix);
                rows[index] = new SeatDisplay(participant, seat.Suffix, seat.Ready);
            }

            return rows;
        }

        private List<UiButton> Buttons(Viewer viewer)
        {
            var actions = new List<UiButton>
            {
                new UiButton(ToggleReady, viewer.Seat.Ready ? "Not ready" : "Ready", viewer.ToggleReady),
                new UiButton(Leave, "Leave", viewer.Leave, UiButtonStyle.Danger),
            };

            if (CanStart(viewer))
                actions.Add(new UiButton(OpenVote, "Open map vote", viewer.StartVote, UiButtonStyle.Secondary,
                    enabled: vote?.IsOpen != true));
            return actions;
        }

        private string VoteStatus()
        {
            if (vote?.IsOpen == true)
                return FormattableString.Invariant($"{voted} of {viewers.Count} voted");
            if (result?.Skipped == true) return SkippedVote;
            if (result != null)
            {
                foreach (var option in Maps)
                    if (option.Id == result.WinnerOptionId) return WinnerLabel(option.Label);
                return NoWinner;
            }
            return WaitingForVote;
        }
    }
}
