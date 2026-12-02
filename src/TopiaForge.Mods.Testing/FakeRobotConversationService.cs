using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    /// <summary>Queued deterministic conversation service.</summary>
    public sealed class FakeRobotConversationService : IRobotConversationService
    {
        private readonly FakeModLifetime lifetime;
        private static readonly OperationResult<RobotConversationTurnResult> Cancelled =
            OperationResult<RobotConversationTurnResult>.Failure(ModErrorCode.Cancelled, "The fake conversation turn was cancelled.");
        private readonly Queue<Task<OperationResult<RobotConversationTurnResult>>> turns =
            new Queue<Task<OperationResult<RobotConversationTurnResult>>>();

        /// <summary>Creates a fake conversation service.</summary>
        public FakeRobotConversationService(FakeModLifetime lifetime)
        {
            this.lifetime = lifetime ?? throw new ArgumentNullException(nameof(lifetime));
        }

        /// <inheritdoc />
        public bool IsAvailable { get; set; } = true;

        /// <summary>Gets the number of active conversations.</summary>
        public int ActiveConversationCount { get; private set; }

        /// <summary>Queues one successful turn for the next submit call.</summary>
        public void EnqueueTurn(
            string reply,
            string decision,
            IReadOnlyDictionary<string, string>? values = null) =>
            turns.Enqueue(Task.FromResult(OperationResult<RobotConversationTurnResult>.Success(
                new RobotConversationTurnResult(
                    reply,
                    decision,
                    values ?? new Dictionary<string, string>()))));

        /// <summary>Queues one failed turn for the next submit call.</summary>
        public void EnqueueFailure(ModErrorCode errorCode, string message) =>
            turns.Enqueue(Task.FromResult(OperationResult<RobotConversationTurnResult>.Failure(errorCode, message)));

        internal void EnqueuePendingTurn(ControlledOperation<RobotConversationTurnResult> turn) => turns.Enqueue(turn.Task);

        /// <inheritdoc />
        public OperationResult<IRobotConversation> BeginConversation(RobotConversationRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (!IsAvailable)
            {
                return OperationResult<IRobotConversation>.Failure(
                    ModErrorCode.Unavailable,
                    "The fake conversation service is unavailable.");
            }

            var speaker = request.Speaker as FakeRobotAgent;
            if (speaker?.BelongsTo(lifetime) != true) speaker = null;
            var conversation = new Conversation(this, request.MaxTurns, speaker, () => ActiveConversationCount--);
            ActiveConversationCount++;
            return lifetime.TrackResult<IRobotConversation>(
                conversation,
                conversation.AttachLifetimeLease,
                "The fake mod stopped before the conversation could begin.");
        }

        private Task<OperationResult<RobotConversationTurnResult>> TakeTurn() => turns.Count > 0
            ? turns.Dequeue()
            : Task.FromResult(OperationResult<RobotConversationTurnResult>.Failure(
                ModErrorCode.NotFound, "No fake conversation turn is queued."));

        private sealed class Conversation : IRobotConversation
        {
            private readonly FakeRobotConversationService service;
            private readonly IInternalCaptionSpeechAgent? speaker;
            private Action? release;
            private IDisposable? lifetimeLease;
            private ControlledOperation<RobotConversationTurnResult>? pending;
            private IDisposable? pendingThinking;

            public Conversation(FakeRobotConversationService service, int maxTurns, IInternalCaptionSpeechAgent? speaker, Action release)
            {
                this.service = service;
                this.speaker = speaker;
                MaxTurns = maxTurns;
                this.release = release;
            }

            public void AttachLifetimeLease(IDisposable lease)
            {
                lifetimeLease = lease ?? throw new ArgumentNullException(nameof(lease));
            }

            public bool IsEnded => release == null || TurnCount >= MaxTurns;
            public int TurnCount { get; private set; }
            public int MaxTurns { get; }

            public Task<OperationResult<RobotConversationTurnResult>> SubmitAsync(
                string playerText,
                CancellationToken cancellationToken = default)
            {
                if (cancellationToken.IsCancellationRequested ||
                    service.lifetime.StoppingToken.IsCancellationRequested)
                {
                    return Task.FromResult(Cancelled);
                }

                if (IsEnded)
                {
                    return Task.FromResult(OperationResult<RobotConversationTurnResult>.Failure(
                        ModErrorCode.InvalidState,
                        "The fake conversation has ended."));
                }

                if (Volatile.Read(ref pending) != null)
                    return Task.FromResult(OperationResult<RobotConversationTurnResult>.Failure(
                        ModErrorCode.Conflict, "A fake conversation turn is already pending."));

                var thinking = speaker?.BeginThinkingCaption();
                var turn = service.TakeTurn();
                if (!turn.IsCompleted) return AwaitTurn(turn, thinking, cancellationToken);

                using (thinking)
                    return Task.FromResult(FinishTurn(turn.GetAwaiter().GetResult()));
            }

            private async Task<OperationResult<RobotConversationTurnResult>> AwaitTurn(
                Task<OperationResult<RobotConversationTurnResult>> turn, IDisposable? thinking, CancellationToken cancellationToken)
            {
                using var stopped = new ControlledOperation<RobotConversationTurnResult>();
                pendingThinking = thinking;
                Volatile.Write(ref pending, stopped);
                using var cancellation = cancellationToken.Register(CancelPendingTurn);
                try
                {
                    var completed = await Task.WhenAny(turn, stopped.Task).ConfigureAwait(false);
                    if (cancellationToken.IsCancellationRequested || release == null || service.lifetime.IsStopping)
                        return Cancelled;
                    return FinishTurn(await completed.ConfigureAwait(false));
                }
                finally
                {
                    Interlocked.Exchange(ref pendingThinking, null)?.Dispose();
                    Volatile.Write(ref pending, null);
                }
            }

            private OperationResult<RobotConversationTurnResult> FinishTurn(OperationResult<RobotConversationTurnResult> result)
            {
                if (result.Succeeded)
                {
                    TurnCount++;
                    if (TurnCount >= MaxTurns)
                    {
                        Dispose();
                    }
                }

                return result;
            }

            private void CancelPendingTurn()
            {
                Interlocked.Exchange(ref pendingThinking, null)?.Dispose();
                Volatile.Read(ref pending)?.Cancel();
            }

            public void Dispose()
            {
                var callback = Interlocked.Exchange(ref release, null);
                CancelPendingTurn();
                try
                {
                    callback?.Invoke();
                }
                finally
                {
                    Interlocked.Exchange(ref lifetimeLease, null)?.Dispose();
                }
            }
        }
    }
}
