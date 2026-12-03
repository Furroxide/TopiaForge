using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    /// <summary>Inspectable deterministic implementation of one RobotKit agent.</summary>
    public sealed class FakeRobotAgent : IRobotAgent, IInternalSpeechAgent, IInternalCaptionSpeechAgent
    {
        private const float SpeechEarshot = 20f;
        private static readonly UiSpeaker DefaultCaptionSpeaker = new UiSpeaker("Robot");
        private readonly FakeModLifetime lifetime;
        private readonly Func<Vec3?> listenerPosition;
        private Action<FakeRobotAgent>? release;
        private IDisposable? lifetimeLease;
        private RobotInteractionOptions interaction;
        private readonly Func<bool> isGuestOrigin;
        private readonly Func<bool> isClient;

        internal FakeRobotAgent(
            string id,
            RobotAgentSpawnRequest request,
            FakeModLifetime lifetime,
            Func<Vec3?> listenerPosition,
            Action<FakeRobotAgent> release,
            Func<bool> isGuestOrigin,
            Func<bool> isClient)
        {
            Id = id;
            Name = request.Name ?? id;
            Position = request.Position;
            BrainMode = request.BrainMode;
            Gait = request.Gait;
            MoveSpeed = request.MoveSpeed;
            TurnSpeed = request.TurnSpeed;
            StopDistance = request.StopDistance;
            Tint = request.Tint;
            Scale = request.Scale;
            interaction = request.Interaction;
            this.lifetime = lifetime;
            this.listenerPosition = listenerPosition;
            this.release = release;
            this.isGuestOrigin = isGuestOrigin;
            this.isClient = isClient;
        }

        internal UiSpeaker? CaptionSpeaker { get; private set; }

        internal bool BelongsTo(FakeModLifetime owner) => ReferenceEquals(lifetime, owner);

        OperationResult<bool> IInternalCaptionSpeechAgent.SetCaptionSpeaker(UiSpeaker? speaker)
        {
            if (!IsAlive || isGuestOrigin())
                return OperationResult<bool>.Failure(ModErrorCode.NotAuthoritative,
                    "Only the owning host context may set a robot's caption speaker.");
            CaptionSpeaker = speaker;
            return OperationResult<bool>.Success(true);
        }

        Task<OperationResult<bool>> IInternalSpeechAgent.SayAsync(string text, CancellationToken cancellationToken) =>
            Task.FromResult(Say(text, null, cancellationToken));

        Task<OperationResult<bool>> IInternalCaptionSpeechAgent.SayWithCaptionTagsAsync(string text,
            IReadOnlyList<string> tags, CancellationToken token) => Task.FromResult(Say(text, tags, token));

        IDisposable? IInternalCaptionSpeechAgent.BeginThinkingCaption()
        {
            if (!IsAlive || isGuestOrigin() || !ListenerInEarshot()) return null;
            return lifetime.CaptionViewer?.BeginThinkingCaption(Caption("Thinking"), this);
        }

        private OperationResult<bool> Say(string text, IReadOnlyList<string>? tags, CancellationToken token)
        {
            if (token.IsCancellationRequested || lifetime.IsStopping)
                return OperationResult<bool>.Failure(ModErrorCode.Cancelled, "The fake robot speech was cancelled.");
            if (!IsAlive || isGuestOrigin())
                return OperationResult<bool>.Failure(ModErrorCode.NotAuthoritative, "Only the owning host context may speak.");
            var viewer = lifetime.CaptionViewer;
            if (viewer == null)
                return OperationResult<bool>.Failure(ModErrorCode.Unavailable, "There is no fake caption viewer for this robot.");
            if (string.IsNullOrWhiteSpace(text) || !InternalReplicationLimits.IsText(text, UiCaptionRequest.MaximumTextLength) ||
                text.IndexOf('<') >= 0 || text.IndexOf('>') >= 0)
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "Robot speech needs 1 to 512 plain-text characters.");
            if (!ListenerInEarshot()) return OperationResult<bool>.Success(false);

            try
            {
                var request = Caption(text);
                viewer.ShowRobotCaption(tags == null ? request : request.WithTags(tags), this);
                return OperationResult<bool>.Success(true);
            }
            catch (ArgumentException)
            {
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "Robot speech needs 1 to 512 plain-text characters.");
            }
        }

        private UiCaptionRequest Caption(string text) =>
            new UiCaptionRequest(text, CaptionSpeaker ?? DefaultCaptionSpeaker).WithSource(this);

        private bool ListenerInEarshot() =>
            listenerPosition() is { } listener && (listener - Position).LengthSquared <= SpeechEarshot * SpeechEarshot;

        internal void AttachLifetimeLease(IDisposable lease)
        {
            lifetimeLease = lease ?? throw new ArgumentNullException(nameof(lease));
        }

        /// <inheritdoc />
        public string Id { get; }

        /// <inheritdoc />
        public string Name { get; private set; }

        /// <inheritdoc />
        public bool IsAlive => release != null;

        /// <inheritdoc />
        public Vec3 Position { get; private set; }

        /// <inheritdoc />
        public Vec3 HeadPosition => Position + new Vec3(0f, 1.8f * Scale, 0f);

        /// <inheritdoc />
        public RobotBrainMode BrainMode { get; private set; }

        /// <inheritdoc />
        public bool IsMoving { get; private set; }

        /// <inheritdoc />
        public bool HasReachedTarget { get; private set; }

        /// <inheritdoc />
        public float MoveSpeed { get; private set; }

        /// <inheritdoc />
        public float TurnSpeed { get; private set; }

        /// <inheritdoc />
        public float StopDistance { get; private set; }

        /// <inheritdoc />
        public RobotGait Gait { get; private set; }

        /// <summary>Gets the most recently assigned tint.</summary>
        public RobotColor? Tint { get; private set; }

        /// <summary>Gets the most recently assigned emote shortcode.</summary>
        public string Emote { get; private set; } = string.Empty;

        /// <summary>Gets the current uniform scale.</summary>
        public float Scale { get; private set; }

        /// <summary>Gets accumulated deterministic damage.</summary>
        public float DamageTaken { get; private set; }

        /// <summary>Gets the most recent movement target.</summary>
        public Vec3? MovementTarget { get; private set; }

        /// <summary>Gets or sets whether movement intents complete by teleporting in this deterministic fake.</summary>
        public bool AutoCompleteMovement { get; set; } = true;

        /// <inheritdoc />
        public OperationResult<bool> SetBrainMode(RobotBrainMode mode)
        {
            if (!Enum.IsDefined(typeof(RobotBrainMode), mode))
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "Unknown robot brain mode.");
            return Mutate(() => BrainMode = mode, mode == RobotBrainMode.Autonomous);
        }

        /// <inheritdoc />
        public OperationResult<bool> ConfigureMovement(RobotMovementSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            return Mutate(() =>
            {
                Gait = settings.Gait;
                MoveSpeed = settings.MoveSpeed;
                TurnSpeed = settings.TurnSpeed;
                StopDistance = settings.StopDistance;
            });
        }

        /// <inheritdoc />
        public OperationResult<bool> MoveTo(Vec3 position) => Mutate(() =>
        {
            MovementTarget = position;
            if (AutoCompleteMovement)
            {
                Position = position;
                IsMoving = false;
                HasReachedTarget = true;
            }
            else
            {
                IsMoving = true;
                HasReachedTarget = false;
            }
        });

        /// <inheritdoc />
        public OperationResult<bool> Chase(IEntity target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            return MoveTo(target.Position);
        }

        /// <inheritdoc />
        public OperationResult<bool> Stop() => Mutate(() =>
        {
            IsMoving = false;
            MovementTarget = null;
        });

        /// <inheritdoc />
        public OperationResult<bool> SetTint(RobotColor color) => Mutate(() => Tint = color);

        /// <inheritdoc />
        public OperationResult<bool> SetEmote(string emojiShortcode) =>
            Mutate(() => Emote = emojiShortcode ?? string.Empty);

        /// <inheritdoc />
        public OperationResult<bool> SetName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "A robot name is required.");
            }

            return Mutate(() => Name = name);
        }

        /// <inheritdoc />
        public OperationResult<bool> SetScale(float scale)
        {
            if (scale <= 0f || float.IsNaN(scale) || float.IsInfinity(scale))
            {
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "Robot scale must be finite and positive.");
            }

            return Mutate(() => Scale = scale);
        }

        /// <inheritdoc />
        public OperationResult<bool> SetInteraction(RobotInteractionOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return Mutate(() => interaction = options, options.NativeTalkMode == RobotNativeTalkMode.Enabled,
                options.CustomInteraction != null);
        }

        /// <inheritdoc />
        public OperationResult<bool> ApplyDamage(float amount, RobotDamageType type, string source)
        {
            if (amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
            {
                return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "Damage must be finite and positive.");
            }

            return Mutate(() => DamageTaken += amount);
        }

        /// <inheritdoc />
        public OperationResult<bool> Kill(RobotDamageType type, string source)
        {
            if (!IsAlive)
            {
                return OperationResult<bool>.Success(false);
            }

            Dispose();
            return OperationResult<bool>.Success(true);
        }

        /// <inheritdoc />
        public OperationResult<bool> Ragdoll() => AliveResult();

        /// <inheritdoc />
        public OperationResult<bool> Knockback(Vec3 impulse) => AliveResult();

        /// <inheritdoc />
        public OperationResult<bool> Despawn()
        {
            var changed = IsAlive;
            Dispose();
            return OperationResult<bool>.Success(changed);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            var callback = release;
            release = null;
            try
            {
                callback?.Invoke(this);
            }
            finally
            {
                IsMoving = false;
                Interlocked.Exchange(ref lifetimeLease, null)?.Dispose();
            }
        }

        private OperationResult<bool> Mutate(Action action, bool requiresNativeBrain = false, bool requiresHostInteraction = false)
        {
            if (!IsAlive)
            {
                return OperationResult<bool>.Failure(ModErrorCode.InvalidState, "The fake robot is not alive.");
            }

            if (requiresNativeBrain && isGuestOrigin())
                return OperationResult<bool>.Failure(ModErrorCode.NotAuthoritative,
                    "Autonomous robots and native conversation require a host call outside a guest-origin callback.");

            if (requiresHostInteraction && isClient())
                return OperationResult<bool>.Failure(ModErrorCode.NotAuthoritative,
                    "Custom robot interactions must be installed by the host.");

            action();
            return OperationResult<bool>.Success(true);
        }

        private OperationResult<bool> AliveResult() => IsAlive
            ? OperationResult<bool>.Success(true)
            : OperationResult<bool>.Failure(ModErrorCode.InvalidState, "The fake robot is not alive.");
    }
}
