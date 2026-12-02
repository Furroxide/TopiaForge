using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.Ui.Ballot
{
    /// <summary>Opens a ballot on the world authority.</summary>
    [RequiresTopiaForge(BallotRelease.Version)]
    public static class Ballots
    {
        /// <summary>Opens a targeted vote for the supplied voters or every player currently present.</summary>
        /// <param name="context">The host mod context that owns the surfaces, deadline and result.</param>
        /// <param name="request">The options, presentation, and deadline on the host UI clock.</param>
        /// <param name="voters">One to sixty-four distinct present players, or null for the current directory.</param>
        /// <returns>The open ballot, or a failure with no retained surfaces from this request.</returns>
        [RequiresTopiaForge(BallotRelease.Version)]
        public static OperationResult<IBallot> Open(IModContext context, BallotRequest request, IEnumerable<IPlayer>? voters = null)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (context.Lifetime.IsStopping) return Stopping();
            if (!context.TryGetMultiplayer(out var session) || session == null)
                return OperationResult<IBallot>.Failure(ModErrorCode.Unavailable, "Ballots require the multiplayer player directory.");
            if (!session.Snapshot.HasWorldAuthority)
                return OperationResult<IBallot>.Failure(ModErrorCode.NotAuthoritative, "Only the host can open a ballot.");
            if (session.Snapshot.State == MultiplayerSessionState.Ended)
                return OperationResult<IBallot>.Failure(ModErrorCode.Unavailable, "The multiplayer session has ended.");

            var audience = ResolveVoters(session.Players, voters);
            if (!audience.TryGetValue(out var players))
                return OperationResult<IBallot>.Failure(audience.ErrorCode, audience.ErrorMessage);
            var ballot = new BallotSession(context, session, request, players);
            var opened = false;
            try
            {
                var started = ballot.Start();
                if (!started.Succeeded) return OperationResult<IBallot>.Failure(started.ErrorCode, started.ErrorMessage);
                opened = true;
                return OperationResult<IBallot>.Success(ballot);
            }
            catch (NotSupportedException)
            {
                return OperationResult<IBallot>.Failure(ModErrorCode.Unavailable, "Ballots require the session UI clock.");
            }
            catch (ObjectDisposedException)
            {
                return Stopping();
            }
            catch (ArgumentException error)
            {
                return OperationResult<IBallot>.Failure(ModErrorCode.InvalidArgument, error.Message);
            }
            finally
            {
                if (!opened) ballot.Dispose();
            }
        }

        private static OperationResult<IReadOnlyList<IPlayer>> ResolveVoters(IPlayerDirectory directory, IEnumerable<IPlayer>? voters)
        {
            var players = new List<IPlayer>();
            var ids = new HashSet<ParticipantId>();
            foreach (var voter in voters ?? directory.Players)
            {
                if (players.Count == 64 || voter == null || !voter.IsPresent || !ids.Add(voter.Id) ||
                    !directory.TryGet(voter.Id, out var present) || present == null || !present.Key.Equals(voter.Key))
                    return InvalidVoters();
                players.Add(present);
            }
            return players.Count == 0 ? InvalidVoters() : OperationResult<IReadOnlyList<IPlayer>>.Success(players);
        }

        private static OperationResult<IReadOnlyList<IPlayer>> InvalidVoters() =>
            OperationResult<IReadOnlyList<IPlayer>>.Failure(ModErrorCode.InvalidArgument, "Use one to sixty-four distinct present voters.");

        private static OperationResult<IBallot> Stopping() =>
            OperationResult<IBallot>.Failure(ModErrorCode.Cancelled, "The mod scope is stopping.");
    }
}
