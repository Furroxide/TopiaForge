using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.Ui.Ballot
{
    internal sealed partial class BallotSession : IBallot
    {
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(100);
        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private readonly MultiplayerSessionId sessionId;
        private readonly BallotRequest request;
        private readonly Voter[] voters;
        private readonly Dictionary<ParticipantId, Voter> votersById;
        private readonly int[] counts;
        private readonly int[] renderedCounts;
        private IDisposable? departures;
        private IDisposable? sessionChanges;
        private IDisposable? scopeCleanup;
        private IDisposable? deadline;
        private IDisposable? refresh;
        private int eligible;
        private int skipCount;
        private int renderedSkipCount;
        private int renderedEligible;
        private int renderedVoted;

        internal BallotSession(IModContext context, IMultiplayerSession session, BallotRequest request,
            IReadOnlyList<IPlayer> players)
        {
            this.context = context;
            this.session = session;
            sessionId = session.Snapshot.Id;
            this.request = request;
            eligible = renderedEligible = players.Count;
            counts = new int[request.Options.Count];
            renderedCounts = new int[counts.Length];
            Counts = Array.AsReadOnly(counts);
            voters = new Voter[players.Count];
            votersById = new Dictionary<ParticipantId, Voter>(players.Count);
            for (var index = 0; index < voters.Length; index++)
            {
                var voter = new Voter(this, players[index]);
                voters[index] = voter;
                votersById.Add(voter.Player.Id, voter);
            }
        }

        public bool IsOpen { get; private set; } = true;
        public int Voted { get; private set; }
        public IReadOnlyList<int> Counts { get; }
        public BallotResult? Result { get; private set; }
        public event Action<BallotResult>? Closed;

        internal OperationResult<bool> Start()
        {
            var remaining = request.ClosesAt - context.Ui.ClockTime;
            if (!double.IsFinite(remaining) || remaining <= 0)
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "The ballot deadline must be in the future.");
            foreach (var voter in voters)
            {
                var created = CreateView(voter, hud: false);
                if (!created.Succeeded) return created;
            }

            departures = session.Players.SubscribeLeft(OnLeft);
            sessionChanges = session.SubscribeChanged(OnSessionChanged);
            var scheduled = ScheduleDeadline(remaining);
            if (!scheduled.Succeeded) return scheduled;
            scopeCleanup = context.Lifetime.Defer(() => Close());
            return OperationResult<bool>.Success(true);
        }

        public OperationResult<bool> Close()
        {
            if (!IsOpen) return OperationResult<bool>.Success(false);
            IsOpen = false;
            var result = MakeResult();
            Result = result;
            Release(ref deadline);
            Release(ref refresh);
            Release(ref departures);
            Release(ref sessionChanges);
            Release(ref scopeCleanup);
            foreach (var voter in voters) voter.ReleaseSurface();

            var subscribers = Closed;
            Closed = null;
            if (subscribers != null)
            {
                foreach (Action<BallotResult> subscriber in subscribers.GetInvocationList())
                {
                    try { subscriber(result); }
                    catch (Exception error) { context.Logger.Error(error, "Ballot closed callback failed."); }
                }
            }
            return OperationResult<bool>.Success(true);
        }

        public void Dispose() => Close();

        private static void Release(ref IDisposable? lease)
        {
            var owned = lease;
            lease = null;
            owned?.Dispose();
        }

        private void OnSessionChanged(MultiplayerSessionSnapshot snapshot)
        {
            if (!snapshot.Id.Equals(sessionId) || !snapshot.HasWorldAuthority || snapshot.State == MultiplayerSessionState.Ended)
                Close();
        }

        private OperationResult<bool> ScheduleDeadline(double remaining)
        {
            // Shorten only the scheduler delay for dates outside its useful range.
            // The ballot still uses the original deadline on the SDK clock.
            var delay = TimeSpan.FromSeconds(Math.Min(remaining, 86400d));
            if (delay == TimeSpan.Zero) delay = TimeSpan.FromTicks(1);
            var scheduled = context.Scheduler.After(delay, AtDeadline);
            if (!scheduled.TryGetValue(out deadline))
                return OperationResult<bool>.Failure(scheduled.ErrorCode, scheduled.ErrorMessage);
            return OperationResult<bool>.Success(true);
        }

        private void AtDeadline()
        {
            deadline = null;
            if (!IsOpen) return;
            var remaining = request.ClosesAt - context.Ui.ClockTime;
            if (!double.IsFinite(remaining) || remaining <= 0 || !ScheduleDeadline(remaining).Succeeded) Close();
        }

        private void Select(Voter voter, int choice)
        {
            if (!CanVote(voter)) return;
            if (request.Confirmation == BallotConfirmation.OnSelect)
            {
                Cast(voter, choice);
                return;
            }
            if (voter.Selection == choice) return;
            voter.Selection = choice;
            UpdateView(voter);
        }

        private void Confirm(Voter voter)
        {
            if (CanVote(voter) && voter.Selection is int choice) Cast(voter, choice);
        }

        private bool CanVote(Voter voter)
        {
            if (!IsOpen || CloseIfExpired() || !voter.Eligible || !voter.Player.IsPresent) return false;
            return request.ChangeAllowed || !voter.Vote.HasValue;
        }

        private void Cast(Voter voter, int choice)
        {
            if (voter.Vote == choice) return;
            if (voter.Vote is int previous) ChangeCount(previous, -1);
            else Voted++;
            voter.Vote = choice;
            voter.Selection = null;
            ChangeCount(choice, 1);
            if (CloseIfFinal()) return;
            UpdateView(voter);
            QueueRefresh();
        }

        private void OnLeft(IPlayer player)
        {
            if (!IsOpen || CloseIfExpired() || !votersById.TryGetValue(player.Id, out var voter) || !voter.Eligible) return;
            voter.Eligible = false;
            voter.ReleaseSurface();
            eligible--;
            if (voter.Vote is int choice)
            {
                ChangeCount(choice, -1);
                Voted--;
            }
            if (!CloseIfFinal()) QueueRefresh();
        }

        private void ChangeCount(int choice, int adjustment)
        {
            if (choice == counts.Length) skipCount += adjustment;
            else counts[choice] += adjustment;
        }

        private bool CloseIfFinal()
        {
            if (request.ChangeAllowed || Voted != eligible) return false;
            Close();
            return true;
        }

        private bool CloseIfExpired()
        {
            if (context.Ui.ClockTime < request.ClosesAt) return false;
            Close();
            return true;
        }

        private void QueueRefresh()
        {
            if (refresh != null || !IsOpen) return;
            var scheduled = context.Scheduler.After(RefreshInterval, Refresh);
            if (!scheduled.TryGetValue(out refresh)) Close();
        }

        private void Refresh()
        {
            refresh = null;
            if (!IsOpen || CloseIfExpired()) return;
            Array.Copy(counts, renderedCounts, counts.Length);
            renderedVoted = Voted;
            renderedEligible = eligible;
            renderedSkipCount = skipCount;
            RefreshVoterNames();
            foreach (var voter in voters)
                if (voter.Eligible) UpdateView(voter);
        }

        private BallotResult MakeResult()
        {
            var choices = new Dictionary<ParticipantId, string?>();
            foreach (var voter in voters)
            {
                if (!voter.Eligible || voter.Vote is not int choice) continue;
                choices.Add(voter.Player.Id, choice == counts.Length ? null : request.Options[choice].Id);
            }

            var leaders = new List<int>();
            var largest = 0;
            for (var index = 0; index < counts.Length; index++)
            {
                var count = counts[index];
                if (count == 0 || count < largest) continue;
                if (count > largest)
                {
                    largest = count;
                    leaders.Clear();
                }
                leaders.Add(index);
            }

            var skipped = skipCount > largest;
            string? winner = null;
            if (!skipped && leaders.Count == 1) winner = request.Options[leaders[0]].Id;
            else if (!skipped && leaders.Count > 1 && request.TieBreak == BallotTieBreak.Random)
            {
                var random = request.Seed is int seed ? new Random(seed) : new Random();
                winner = request.Options[leaders[random.Next(leaders.Count)]].Id;
            }
            return new BallotResult(winner, skipped, counts, Voted, eligible, choices);
        }

        private sealed class Voter
        {
            internal Voter(BallotSession ballot, IPlayer player)
            {
                Player = player;
                Countdown = UiCountdown.WithFormat(ballot.request.ClosesAt, "closes in", UiCountdownFormat.MinutesSeconds,
                    id: "ballot.countdown");
                var count = ballot.counts.Length + (ballot.request.SkipLabel == null ? 0 : 1);
                Select = new Action[count];
                for (var index = 0; index < count; index++)
                {
                    var choice = index;
                    Select[index] = () => ballot.Select(this, choice);
                }
                Confirm = () => ballot.Confirm(this);
            }

            internal IPlayer Player { get; }
            internal UiCountdown Countdown { get; }
            internal Action[] Select { get; }
            internal Action Confirm { get; }
            internal bool Eligible { get; set; } = true;
            internal int? Selection { get; set; }
            internal int? Vote { get; set; }
            internal bool ShowsHud { get; set; }
            internal IUiSurface? Surface { get; set; }

            internal void ReleaseSurface()
            {
                var surface = Surface;
                Surface = null;
                surface?.Dispose();
            }
        }
    }
}
