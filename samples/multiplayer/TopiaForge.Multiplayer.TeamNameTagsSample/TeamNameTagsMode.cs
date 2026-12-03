using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.Multiplayer.TeamNameTagsSample
{
    internal sealed class TeamNameTagsMode : IDisposable
    {
        private static readonly NametagDecoration Orange = new NametagDecoration(
            "Orange team", UiTone.Neutral, new UiIdentityRef("orange"));
        private static readonly NametagDecoration Sky = new NametagDecoration(
            "Sky team", UiTone.Neutral, new UiIdentityRef("sky"));
        private static readonly ScoreboardColumnDefinition TeamColumn = new ScoreboardColumnDefinition("team", "Team");

        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private readonly List<Member> roster = new List<Member>();
        private readonly List<IPlayer> orange = new List<IPlayer>();
        private readonly List<IPlayer> sky = new List<IPlayer>();
        private readonly List<IViewLease> decorations = new List<IViewLease>();
        private readonly List<IViewLease> hides = new List<IViewLease>();
        private IScoreboardColumn? scoreboard;
        private MultiplayerSessionId sessionId;
        private bool hiding;
        private bool needsDecorations;
        private bool needsHides;
        private float retryRemaining;

        internal TeamNameTagsMode(IModContext context, IMultiplayerSession session)
        {
            this.context = context;
            this.session = session;
        }

        internal void Update(float deltaTime, bool toggleHiding)
        {
            var snapshot = session.Snapshot;
            if (!snapshot.HasWorldAuthority || snapshot.State != MultiplayerSessionState.Ready)
            {
                if (sessionId.IsValid) Reset();
                return;
            }

            if (!sessionId.Equals(snapshot.Id))
            {
                Reset();
                sessionId = snapshot.Id;
            }

            if (!MatchesRoster(snapshot) && !RefreshRoster(snapshot)) return;
            if (toggleHiding)
            {
                hiding = !hiding;
                DisposeLeases(hides);
                needsHides = hiding;
                retryRemaining = 0;
            }

            needsHides |= hiding && HasExpiredLease(hides);
            needsDecorations |= HasExpiredLease(decorations);
            if (retryRemaining > 0 && deltaTime > 0)
                retryRemaining -= Math.Min(1f, deltaTime);

            if (retryRemaining <= 0)
            {
                if (needsHides) needsHides = !ApplyHides();
                if (needsDecorations) needsDecorations = !ApplyDecorations();
                if (scoreboard?.IsActive != true) UpdateScoreboard();
                if (needsHides || needsDecorations || scoreboard?.IsActive != true) retryRemaining = 0.5f;
            }

            if (toggleHiding)
            {
                var message = !hiding ? "Hiding phase ended." :
                    needsHides ? "Hiding phase is waiting for player views." : "Hiding phase started.";
                context.Ui.ShowToast(message, needsHides ? UiTone.Warning : UiTone.Neutral);
            }
        }

        private bool MatchesRoster(MultiplayerSessionSnapshot snapshot)
        {
            var index = 0;
            for (var row = 0; row < snapshot.Participants.Count; row++)
            {
                var participant = snapshot.Participants[row];
                if (!participant.IsConnected && !participant.IsLocal) continue;
                if (index == roster.Count || !roster[index].Matches(participant)) return false;
                index++;
            }
            return index == roster.Count;
        }

        private bool RefreshRoster(MultiplayerSessionSnapshot snapshot)
        {
            var retained = new Dictionary<ParticipantId, Member>();
            foreach (var member in roster) retained.Add(member.Player.Id, member);

            var next = new List<Member>();
            var orangeCount = 0;
            var skyCount = 0;
            foreach (var participant in snapshot.Participants)
            {
                if (!participant.IsConnected && !participant.IsLocal) continue;
                if (!session.Players.TryGet(participant.Id, out var player) || player == null || !player.IsPresent) return false;
                bool? team = null;
                if (retained.TryGetValue(participant.Id, out var old) && old.Matches(participant))
                {
                    team = old.OrangeTeam;
                    if (old.OrangeTeam) orangeCount++;
                    else skyCount++;
                }
                next.Add(new Member(player, participant.LifetimeId, team));
            }

            DisposeLeases(hides);
            DisposeLeases(decorations);
            scoreboard?.Dispose();
            scoreboard = null;
            roster.Clear();
            orange.Clear();
            sky.Clear();
            foreach (var member in next)
            {
                var isOrange = member.Team ?? orangeCount <= skyCount;
                roster.Add(new Member(member.Player, member.Lifetime, isOrange));
                if (isOrange)
                {
                    orange.Add(member.Player);
                    if (!member.Team.HasValue) orangeCount++;
                }
                else
                {
                    sky.Add(member.Player);
                    if (!member.Team.HasValue) skyCount++;
                }
            }

            needsDecorations = true;
            needsHides = hiding;
            retryRemaining = 0;
            return true;
        }

        private bool ApplyHides()
        {
            DisposeLeases(hides);
            if (orange.Count == 0 || sky.Count == 0) return true;
            if (Keep(orange.Nametags().Hide(sky), hides) && Keep(sky.Nametags().Hide(orange), hides)) return true;
            DisposeLeases(hides);
            return false;
        }

        private bool ApplyDecorations()
        {
            DisposeLeases(decorations);
            if (DecorateTeammates(orange, Orange) && DecorateTeammates(sky, Sky)) return true;
            DisposeLeases(decorations);
            return false;
        }

        private bool DecorateTeammates(List<IPlayer> team, NametagDecoration decoration)
        {
            if (team.Count < 2) return true;
            var viewers = new List<IPlayer>(team.Count - 1);
            foreach (var target in team)
            {
                viewers.Clear();
                foreach (var viewer in team)
                    if (!viewer.Id.Equals(target.Id)) viewers.Add(viewer);
                if (!Keep(viewers.Nametags().Decorate(target, decoration), decorations)) return false;
            }
            return true;
        }

        private void UpdateScoreboard()
        {
            if (roster.Count == 0) return;
            var result = session.Players.RegisterScoreboardColumn(TeamColumn);
            if (!result.TryGetValue(out var column)) return;
            foreach (var member in roster)
            {
                if (column.SetValue(member.Player.Id, member.OrangeTeam ? "Orange" : "Sky", member.OrangeTeam ? 0 : 1).Succeeded) continue;
                column.Dispose();
                return;
            }

            scoreboard = column;
        }

        private static bool Keep(OperationResult<IViewLease> result, List<IViewLease> leases)
        {
            if (!result.TryGetValue(out var lease)) return false;
            leases.Add(lease);
            return true;
        }

        private static bool HasExpiredLease(List<IViewLease> leases)
        {
            foreach (var lease in leases)
                if (!lease.IsActive) return true;
            return false;
        }

        private static void DisposeLeases(List<IViewLease> leases)
        {
            foreach (var lease in leases) lease.Dispose();
            leases.Clear();
        }

        private void Reset()
        {
            DisposeLeases(hides);
            DisposeLeases(decorations);
            scoreboard?.Dispose();
            scoreboard = null;
            roster.Clear();
            orange.Clear();
            sky.Clear();
            sessionId = default;
            hiding = needsDecorations = needsHides = false;
            retryRemaining = 0;
        }

        public void Dispose() => Reset();

        private readonly struct Member
        {
            internal Member(IPlayer player, Guid lifetime, bool? team)
            {
                Player = player;
                Lifetime = lifetime;
                Team = team;
            }

            internal IPlayer Player { get; }
            internal Guid Lifetime { get; }
            internal bool? Team { get; }
            internal bool OrangeTeam => Team.GetValueOrDefault();
            internal bool Matches(MultiplayerParticipant row) => Player.Id.Equals(row.Id) && Lifetime.Equals(row.LifetimeId);
        }
    }
}
