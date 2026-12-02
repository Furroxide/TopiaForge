using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    // Ephemeral private events, deliberately absent from spawn descriptors and late-join baselines.
    internal sealed partial class NetworkRobotSpeech : IWorldMessageHandler, IMultiplayerFrameStage
    {
        private const long DeadlineMicros = 15_000_000;
        private readonly NetworkWorld world;
        private readonly MultiplayerReplication services;
        private readonly Func<long> clock;
        private readonly WorldWireWriter writer = new WorldWireWriter(RobotSpeechWire.MaximumBytes);
        private readonly Dictionary<ParticipantId, ReadyPeer> ready = new Dictionary<ParticipantId, ReadyPeer>();
        private readonly Dictionary<ParticipantId, HandshakePace> handshakePaces = new Dictionary<ParticipantId, HandshakePace>();
        private readonly Dictionary<IEntity, SpeechPace> speechPaces = new Dictionary<IEntity, SpeechPace>();
        private readonly List<IEntity> expiredPaces = new List<IEntity>();
        private readonly List<Playback> active = new List<Playback>();
        private readonly List<ParticipantId> removed = new List<ParticipantId>();
        private readonly TokenBucket outgoing, incoming, declines;
        private ulong nonce, seenNonce, generation, instance;
        private string challenge = "";
        private bool readySent, resetting, ticking;
        private long nextReady;
        private NetRealm realm;
        private string? runningWorld;
        private int sceneVersion;
        internal int ActiveCount => active.Count;
        internal long StartedAt(int index) => active[index].Started;

        internal NetworkRobotSpeech(NetworkWorld world, MultiplayerReplication services, Func<long> clock)
        {
            this.world = world; this.services = services; this.clock = clock;
            outgoing = new TokenBucket(4, 2, clock()); incoming = new TokenBucket(8, 4, clock());
            declines = new TokenBucket(8, 4, clock());
            outgoingThinking = new TokenBucket(4, 2, clock());
            incomingThinking = new TokenBucket(8, 4, clock());
            world.Channel.Register(RobotSpeechWire.Ready, this);
            world.Channel.Register(RobotSpeechWire.Line, this);
            world.Channel.Register(RobotSpeechWire.Cancel, this);
            world.Channel.Register(RobotSpeechWire.Withdraw, this);
            world.Channel.Register(RobotSpeechWire.Finished, this);
            world.Channel.Register(RobotSpeechWire.Thinking, this);
            world.Channel.Register(RobotSpeechWire.PresentationOffer, this);
        }
        public void Run(float deltaTime) => Tick();

        internal Task<OperationResult<bool>> SayAsync(RuntimeReplication context, IEntity entity, string kind,
            string text, Func<bool> owns, CancellationToken token, IReadOnlyList<string>? tags = null)
        {
            if (resetting) return Unavailable();
            Tick();
            if (token.IsCancellationRequested) return Result(ModErrorCode.Cancelled, "Robot speech was cancelled.");
            if (!RobotSpeechWire.Text(text)) return Result(ModErrorCode.InvalidArgument, "Robot speech needs 1 to 512 plain-text characters.");
            if (speechPaces.ContainsKey(entity)) return Result(ModErrorCode.RateLimited, "This robot spoke too recently.");
            if (!services.TryGetReplicaFactory(kind, out var factory) || factory is not IInternalSpeechProvider provider
                || !provider.IsSpeechVisible(entity, canonical: true)) return Unavailable();
            var identity = provider.VoiceIdentity(entity);
            if (!identity.TryGetValue(out var voice) || !RobotSpeechWire.Hex(voice, 64)) return Unavailable();
            uint id = 0;
            var shared = MultiplayerSpawnLedger.Records(context.Profile) && realm == NetRealm.ListenHost;
            if (shared && (!world.Host.SpeechTarget(entity, context.OwnerModId, kind, out id) || instance == 0)) return Unavailable();
            if (active.Count >= 32 || !outgoing.TryTake(clock())) return Result(ModErrorCode.RateLimited, "Robot speech is busy; retry a fresh line shortly.");
            foreach (var previous in active)
                if (ReferenceEquals(previous.Entity, entity))
                    previous.RequestCancellation();
            bool Current() => owns() && services.TryGetReplicaFactory(kind, out var registered) && ReferenceEquals(registered, provider);
            var started = clock();
            var operation = new Playback(entity, provider, ++nonce, started, Current, token, context.Lifetime.StoppingToken) { WireId = id };
            active.Add(operation);
            speechPaces[entity] = new SpeechPace(started, Current);
            var presence = services.Players?.Presence;
            if (shared && presence != null)
            {
                var framedPresentation = false;
                foreach (var peer in presence.Peers)
                {
                    if (peer.IsLocal || !TryReadyListener(peer.Id, entity, id, started, out var gate)) continue;
                    var enhanced = SupportsPresentation(peer.Id, gate);
                    if (enhanced && !framedPresentation)
                    {
                        framedPresentation = true;
                        StageCaption(context, entity, text, tags);
                    }
                    RobotSpeechWire.Header(writer, RobotSpeechWire.Line, instance, gate.Challenge, operation.Nonce, id);
                    writer.WriteUInt64(gate.Stamp);
                    writer.WriteString(context.OwnerModId); writer.WriteString(kind); writer.WriteString(voice); writer.WriteString(text);
                    if (enhanced) writer.TryAppend(captionWriter);
                    if (!world.Channel.TrySendTo(peer.Id, writer, writer.Length)) continue;
                    operation.Recipients.Add(new Recipient(peer.Id, gate, id));
                }
            }
            if (!operation.CancellationRequested && LocalEligible(entity, id) && provider.IsSpeechVisible(entity, canonical: false))
            {
                operation.StartLocal(voice, text);
                BeginLocalCaption(operation, context, text, tags);
            }
            return operation.Completion.Task;
        }

        private bool Eligible(ParticipantId participant, IEntity entity, uint entityId)
        {
            var presence = services.Players?.Presence;
            if (presence == null || runningWorld == null || !presence.Host.IsCurrentWorld
                || !presence.TryGetPeer(participant, out var peer) || peer == null || !peer.IsConnected || peer.Removed
                || (!peer.IsLocal && peer.PlacedWorld != runningWorld)
                || services.Views.IsHiddenForSpeech(runningWorld, participant, entity, entityId)) return false;
            var position = presence.ValidatedPosition(participant);
            return position.HasValue && Near(entity.Position, new Vec3(position.Value.X, position.Value.Y, position.Value.Z));
        }

        private bool LocalEligible(IEntity entity, uint entityId)
        {
            var presence = services.Players?.Presence;
            if (presence == null) return false;
            if (realm == NetRealm.ListenHost)
                return presence.LocalParticipant is ParticipantId local && Eligible(local, entity, entityId);
            return (realm == NetRealm.Offline || runningWorld != null) && presence.Backend.TryReadLocalPlayer(out var sample)
                && Near(entity.Position, new Vec3(sample.Feet.X, sample.Feet.Y, sample.Feet.Z));
        }
        internal static bool Near(Vec3 a, Vec3 b)
        {
            if (!a.IsFinite || !b.IsFinite) return false;
            var x = (double)a.X - b.X; var y = (double)a.Y - b.Y; var z = (double)a.Z - b.Z;
            return x * x + y * y + z * z <= RobotSpeechWire.Earshot * RobotSpeechWire.Earshot;
        }

        private static async Task<OperationResult<bool>> SafePlay(IInternalSpeechProvider provider, IEntity entity, string voice, string text, CancellationToken token)
        {
            try { return await provider.PlaySpeechAsync(entity, voice, text, token); }
            catch (OperationCanceledException) { return OperationResult<bool>.Failure(ModErrorCode.Cancelled, "Robot speech was cancelled."); }
            catch (Exception) { return OperationResult<bool>.Failure(ModErrorCode.Unavailable, "Native robot speech is unavailable; retry after the provider recovers."); }
        }
        private static Task<OperationResult<bool>> Unavailable() => Result(ModErrorCode.Unavailable,
            "Robot speech needs a visible current-world body and matching native voice bindings; retry after recovery.");
        private static Task<OperationResult<bool>> Result(ModErrorCode code, string message) => Task.FromResult(OperationResult<bool>.Failure(code, message));

        private sealed class ReadyPeer
        {
            internal readonly ulong Generation, World;
            internal readonly string Challenge;
            internal readonly ulong Stamp;
            internal readonly long ReceivedAt;
            internal bool PresentationOffered;
            internal ReadyPeer(ulong generation, ulong world, string challenge, ulong stamp, long receivedAt)
            { Generation = generation; World = world; Challenge = challenge; Stamp = stamp; ReceivedAt = receivedAt; }
        }
        private sealed class SpeechPace
        {
            internal readonly long Started;
            internal readonly Func<bool> Current;
            internal SpeechPace(long started, Func<bool> current) { Started = started; Current = current; }
        }
        private sealed class HandshakePace
        {
            internal readonly ulong Generation;
            internal readonly TokenBucket Budget;
            private ulong requestedWorld, requestedStamp;
            private string? requestedChallenge;
            private long requestedAt;
            private bool offered;

            internal HandshakePace(ulong generation, long now) { Generation = generation; Budget = new TokenBucket(4, 2, now); }

            internal void ObserveReady(ulong world, string challenge, ulong stamp, long now)
            {
                if (stamp <= requestedStamp) return;
                if (requestedWorld != world || requestedChallenge != challenge) offered = false;
                requestedWorld = world;
                requestedChallenge = challenge;
                requestedStamp = stamp;
                requestedAt = now;
            }

            internal bool TryOffer(ulong world, string challenge, ulong stamp, long now)
            {
                if (offered || requestedWorld != world || requestedChallenge != challenge || requestedStamp != stamp ||
                    now - requestedAt > 2_000_000) return false;
                offered = true;
                return true;
            }

            internal bool HasOfferFor(ulong world, string challenge) =>
                offered && requestedWorld == world && requestedChallenge == challenge;

            internal void Withdraw(string challenge)
            {
                if (requestedChallenge != challenge) return;
                requestedChallenge = null;
                offered = false;
            }
        }
        private sealed class Recipient
        {
            internal readonly ParticipantId Id;
            internal readonly ReadyPeer Gate;
            internal readonly uint Entity;
            internal bool Completed;
            // Reported that it played the line to the end, not only that it stopped.
            internal bool Heard;
            internal Recipient(ParticipantId id, ReadyPeer gate, uint entity) { Id = id; Gate = gate; Entity = entity; }
        }
        private sealed class Playback
        {
            internal readonly IEntity Entity;
            internal readonly IInternalSpeechProvider Provider;
            internal readonly ulong Nonce;
            internal readonly long Started;
            internal readonly Func<bool> Current;
            private readonly CancellationToken caller, ownerStopping;
            private bool requested;
            internal readonly List<Recipient> Recipients = new List<Recipient>();
            internal readonly TaskCompletionSource<OperationResult<bool>> Completion = new TaskCompletionSource<OperationResult<bool>>();
            internal Task<OperationResult<bool>>? Task;
            internal OperationResult<bool>? Failure;
            internal bool ListenerLost;
            private CancellationTokenSource? localCancellation;
            private bool cancellingLocal;
            internal uint WireId;
            internal IDisposable? Caption;
            internal Playback(IEntity entity, IInternalSpeechProvider provider, ulong nonce, long started, Func<bool> current,
                CancellationToken caller = default, CancellationToken ownerStopping = default)
            {
                Entity = entity; Provider = provider; Nonce = nonce; Started = started; Current = current;
                this.caller = caller; this.ownerStopping = ownerStopping;
            }
            internal bool CancellationRequested => requested || caller.IsCancellationRequested || ownerStopping.IsCancellationRequested;
            internal void RequestCancellation() => requested = true;
            internal void StartLocal(string voice, string text)
            {
                localCancellation = new CancellationTokenSource();
                Task = SafePlay(Provider, Entity, voice, text, localCancellation.Token);
            }
            internal void CancelLocal()
            {
                var source = localCancellation;
                if (source == null || source.IsCancellationRequested) return;
                cancellingLocal = true;
                try { source.Cancel(); }
                catch (AggregateException) { }
                finally
                {
                    cancellingLocal = false;
                    if (localCancellation == null) source.Dispose();
                }
            }
            internal void ReleaseCaptionHold()
            {
                var current = Caption;
                Caption = null;
                current?.Dispose();
            }
            internal void DisposeLocal()
            {
                ReleaseCaptionHold();
                var source = localCancellation;
                localCancellation = null;
                if (!cancellingLocal) source?.Dispose();
            }
        }
    }
}
