using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using static TopiaForge.Ui.Ballot.BallotViewLayout;

namespace TopiaForge.Ui.Ballot
{
    internal sealed partial class BallotSession
    {
        private UiNode? renderedRoster;

        private OperationResult<bool> CreateView(Voter voter, bool hud)
        {
            var surfaceRequest = Request(request.Id, request.Title, hud ? UiSurfaceKind.Hud : request.Kind,
                BuildView(voter, hud));
            var created = voter.Player.Ui.CreateSurface(surfaceRequest);
            if (!created.TryGetValue(out var surface))
                return OperationResult<bool>.Failure(created.ErrorCode, created.ErrorMessage);
            voter.Surface = surface;
            voter.ShowsHud = hud;
            return OperationResult<bool>.Success(true);
        }

        private void UpdateView(Voter voter)
        {
            var hud = !request.ChangeAllowed && voter.Vote.HasValue;
            if (voter.Surface != null && voter.ShowsHud != hud)
                voter.ReleaseSurface();
            var updated = voter.Surface == null
                ? CreateView(voter, hud)
                : voter.Surface.SetContent(BuildView(voter, hud));
            if (!updated.Succeeded)
                context.Logger.Warn("Ballot surface update failed: " + updated.ErrorMessage);
        }

        private UiNode BuildView(Voter voter, bool hud)
        {
            var selected = voter.Selection ?? voter.Vote;
            var cards = new UiNode[request.Options.Count];
            var hasIdentity = false;
            for (var index = 0; index < cards.Length; index++)
            {
                var option = request.Options[index];
                cards[index] = Card(option.Label, option.Detail, option.Image, option.Identity, index, hud,
                    selected == index, voter.Vote.HasValue ? renderedCounts[index] : (int?)null, voter.Select[index]);
                hasIdentity |= option.Identity != null;
            }

            if (hud)
            {
                var lockedSkip = request.SkipLabel is string skip
                    ? new UiRow(new UiText(skip, UiTextStyle.Label), CountLabel(renderedSkipCount, "ballot.skip.count"))
                    : null;
                return Content(voter.Countdown, renderedVoted, renderedEligible, cards, hasIdentity, true,
                    null, Array.Empty<UiNode>(), lockedSkip);
            }

            var actions = new List<UiNode>();
            if (request.SkipLabel is string skipLabel)
            {
                var style = selected == cards.Length ? UiButtonStyle.Primary : UiButtonStyle.Secondary;
                actions.Add(new UiButton("ballot.skip", skipLabel, voter.Select[cards.Length], style));
                if (voter.Vote.HasValue) actions.Add(CountLabel(renderedSkipCount, "ballot.skip.count"));
            }
            if (request.Confirmation == BallotConfirmation.SelectThenConfirm)
                actions.Add(new UiButton("ballot.confirm", "Confirm vote", voter.Confirm,
                    enabled: voter.Selection.HasValue && voter.Selection != voter.Vote));
            return Content(voter.Countdown, renderedVoted, renderedEligible, cards, hasIdentity, false,
                renderedRoster, actions, null);
        }

        private void RefreshVoterNames()
        {
            if (!request.VotersShown) return;
            var names = new List<UiNode>();
            foreach (var voter in voters)
                if (voter.Eligible && voter.Vote.HasValue)
                    names.Add(new UiText(voter.Player.DisplayName, UiTextStyle.Label));
            renderedRoster = names.Count == 0 ? null : new UiColumn(
                new UiNode[] { new UiText("Voted", UiTextStyle.Label), new UiWrap(names) }, PanelLayout,
                id: "ballot.voters");
        }
    }
}
