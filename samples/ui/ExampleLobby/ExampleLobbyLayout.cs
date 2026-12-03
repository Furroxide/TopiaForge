using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods;

namespace TopiaForge.Samples.Ui
{
    internal static class ExampleLobbyLayout
    {
        internal const string SurfaceId = "example-lobby";
        internal const string Title = "Example lobby";
        internal const float Width = 1160f;
        internal const float Height = 720f;
        internal const string VoteTitle = "Vote for the next map";
        internal const string VoteId = "example-lobby.map-vote";
        internal const string VoteSkipLabel = "Skip, any map is fine";
        internal const string ToggleReady = "lobby.ready";
        internal const string Leave = "lobby.leave";
        internal const string OpenVote = "lobby.open-vote";
        internal const string WaitingForVote = "Waiting for the host to open the vote.";
        internal const string SkippedVote = "The lobby skipped the map vote.";
        internal const string NoWinner = "The vote closed without a map.";
        internal static string WinnerLabel(string label) => "Next map · " + label;
        internal const string TieNote = "Ties go to a random pick among the leaders. You can change your vote until it closes.";

        internal static readonly UiIdentityRef[] Identities =
        {
            new UiIdentityRef("orange"), new UiIdentityRef("sky"), new UiIdentityRef("green"),
            new UiIdentityRef("yellow"), new UiIdentityRef("blue"), new UiIdentityRef("vermilion"),
            new UiIdentityRef("purple"),
        };

        internal static readonly (string Id, string Label)[] Maps =
        {
            ("night-market", "Night market"), ("rooftop-yard", "Rooftop yard"), ("old-depot", "Old depot"),
        };

        private static readonly UiFlexLayout BoardSpacing = new UiFlexLayout(UiSpace.Sm);
        private static readonly UiInsets CardInset = new UiInsets(UiSpace.Sm);
        private static readonly UiSteps Steps = new UiSteps(new[]
        {
            new UiStep("Lobby", UiStepStatus.Active), new UiStep("Round"), new UiStep("Results"),
        }, id: "lobby.steps");
        private static readonly UiNode Joining = new UiColumn(new UiNode[]
        {
            new UiText("Joining", UiTextStyle.Label),
            new UiProgress(.72f, "Downloading the map", UiTone.Accent, id: "lobby.download"),
        }, new UiFlexLayout(UiSpace.Xs), id: "lobby.joining");

        internal readonly struct SeatDisplay
        {
            internal SeatDisplay(UiParticipant participant, string suffix, bool ready)
            {
                Participant = participant;
                Suffix = suffix;
                Ready = ready;
            }
            internal UiParticipant Participant { get; }
            internal string Suffix { get; }
            internal bool Ready { get; }
        }

        internal static UiSurfaceRequest Request(UiSurfaceKind kind, IReadOnlyList<SeatDisplay> seats,
            IReadOnlyList<int> counts, string voteStatus, IReadOnlyList<UiButton> actions,
            string talkAction, string chatAction, UiSoundRef readyCue)
        {
            var board = new UiGrid(new[] { Roster(seats, readyCue), VoteBoard(counts, voteStatus) },
                minimumCellWidth: 350f, maximumColumns: 2, spacing: UiSpace.Md, runSpacing: UiSpace.Sm, id: "lobby.board");
            var content = new UiColumn(new UiNode[]
            {
                Steps,
                kind == UiSurfaceKind.Overlay ? new UiScroll(board, height: 172f) : board,
                new UiWrap(actions, id: "lobby.actions"),
                new UiWrap(new UiNode[]
                {
                    new UiRow(new UiKeyGlyph(talkAction, id: "lobby.talk-key"), new UiText("Hold to talk", UiTextStyle.Label)),
                    new UiRow(new UiKeyGlyph(chatAction, id: "lobby.chat-key"), new UiText("Type", UiTextStyle.Label)),
                }, id: "lobby.bindings"),
            }, BoardSpacing, id: "lobby.content");
            return new UiSurfaceRequest(SurfaceId, Title, string.Empty, kind, Width, Height, content);
        }

        private static UiNode Roster(IReadOnlyList<SeatDisplay> seats, UiSoundRef readyCue)
        {
            var ready = 0;
            var rows = new List<UiNode>(seats.Count + 1);
            foreach (var seat in seats)
            {
                if (seat.Ready) ready++;
                rows.Add(new UiCard(new UiRow(new UiNode[]
                {
                    new UiExpanded(seat.Participant),
                    new UiAnimatedSwitcher("lobby.ready." + seat.Suffix,
                        seat.Ready ? new UiBadge("Ready", UiPaintRole.Success, icon: UiGlyph.Check) :
                            new UiBadge("Not ready", UiPaintRole.Surface, UiBadgeStyle.Outlined),
                        key: seat.Ready ? "ready" : "waiting", cue: readyCue)
                }, BoardSpacing), padding: CardInset, id: "lobby.seat." + seat.Suffix));
            }
            rows.Add(Joining);
            var stagger = new UiStaggered("lobby.players-entrance", new UiColumn(rows, BoardSpacing),
                key: "players", transition: UiTransition.Fade, intervalMs: 60);
            var heading = new UiRow(new UiText("Players", UiTextStyle.Heading), new UiSpacer(),
                new UiText(ready.ToString(CultureInfo.InvariantCulture) + " ready", UiTextStyle.Label, id: "lobby.ready-count"));
            return new UiCard(stagger, heading, padding: CardInset, id: "lobby.roster");
        }

        private static UiNode VoteBoard(IReadOnlyList<int> counts, string voteStatus)
        {
            var rows = new List<UiNode> { new UiText(voteStatus, UiTextStyle.Label, id: "lobby.vote-status") };
            for (var index = 0; index < Maps.Length; index++)
            {
                var count = counts[index];
                rows.Add(new UiCard(new UiColumn(new UiText(Maps[index].Label, UiTextStyle.Label),
                    new UiText(CountLabel(count), UiTextStyle.Label,
                        id: "lobby.map-count." + Maps[index].Id)), padding: CardInset));
            }

            rows.Add(new UiText(TieNote, UiTextStyle.Body, id: "lobby.tie-rule"));
            return new UiCard(new UiColumn(rows, BoardSpacing), new UiText(VoteTitle, UiTextStyle.Heading),
                padding: CardInset, id: "lobby.vote-board");
        }

        internal static string CountLabel(int count) => count == 0 ? "No votes yet" :
            count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " vote" : " votes");
    }
}
