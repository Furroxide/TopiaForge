using System;
using System.Collections.Generic;
using System.Threading;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class NetworkRobotSpeech
    {
        private const int MaximumThinking = 32;
        private const long ThinkingMicros = 30_000_000;
        private readonly List<SharedThinking> sharedThinking = new List<SharedThinking>();
        private readonly List<ReceivedThinking> receivedThinking = new List<ReceivedThinking>();
        private readonly TokenBucket outgoingThinking;
        private readonly TokenBucket incomingThinking;
        private ulong nextThinkingNonce, seenThinkingNonce;

        private IDisposable? StartSharedThinking(RuntimeReplication context, IEntity entity, string kind, uint entityId, IDisposable? local)
        {
            var now = clock();
            if (sharedThinking.Count >= MaximumThinking || services.Players?.Presence is not { } presence ||
                !services.TryGetReplicaFactory(kind, out var factory) || factory is not IInternalSpeechProvider provider ||
                !provider.IsSpeechVisible(entity, canonical: true)) return local;

            SharedThinking? occurrence = null;
            foreach (var peer in presence.Peers)
            {
                if (peer.IsLocal || !TryReadyListener(peer.Id, entity, entityId, now, out var gate) || !SupportsPresentation(peer.Id, gate))
                    continue;
                if (occurrence == null)
                {
                    if (!outgoingThinking.TryTake(now) || !StageCaption(context, entity, "thinking", tags: null)) return local;
                    occurrence = new SharedThinking(this, context, entity, entityId, kind, provider, ++nextThinkingNonce, now, local);
                }

                RobotSpeechWire.Header(writer, RobotSpeechWire.Thinking, gate.World, gate.Challenge, occurrence.Nonce, entityId);
                writer.WriteByte(1);
                writer.WriteUInt64(gate.Stamp);
                writer.WriteString(kind);
                if (writer.TryAppend(captionWriter) && world.Channel.TrySendTo(peer.Id, writer, writer.Length))
                    occurrence.Recipients.Add(new ThinkingRecipient(peer.Id, gate));
            }

            if (occurrence == null || occurrence.Recipients.Count == 0) return local;
            sharedThinking.Add(occurrence);
            return occurrence;
        }

        private bool ReceiveThinking(ParticipantId sender, WorldWireReader reader, ulong messageWorld,
            string messageChallenge, ulong nonceValue, uint entityId)
        {
            if (!presentationOffered || !IsCurrentHost(sender, messageWorld, messageChallenge) || nonceValue == 0 || entityId == 0 ||
                !reader.TryReadByte(out var start) || start > 1) return false;
            if (start == 0)
            {
                if (!reader.AtEnd) return false;
                for (var index = receivedThinking.Count - 1; index >= 0; index--)
                    if (receivedThinking[index].Nonce == nonceValue && receivedThinking[index].EntityId == entityId)
                    {
                        EndReceivedThinking(index);
                        break;
                    }
                return true;
            }

            var now = clock();
            if (nonceValue <= seenThinkingNonce || !reader.TryReadUInt64(out var stamp) || stamp > (ulong)now ||
                !reader.TryReadString(128, out var kind) || !InternalReplicationLimits.IsText(kind, 128) ||
                !TryReadPresentation(reader, "thinking", expectedOwner: null, out var request, out var palette, out var owner) ||
                request.Tags.Count != 0) return false;
            seenThinkingNonce = nonceValue;

            if (now - (long)stamp > 2_000_000 || receivedThinking.Count >= MaximumThinking || !incomingThinking.TryTake(now) ||
                !world.Client.SpeechTarget(entityId, owner, kind, out var entity) || entity == null || !LocalEligible(entity, entityId) ||
                !services.TryGetReplicaFactory(kind, out var factory) || factory is not IInternalSpeechProvider provider ||
                !provider.IsSpeechVisible(entity, canonical: false)) return true;

            var view = BeginReceivedCaption(owner, request, entity, palette, thinking: true);
            if (view != null) receivedThinking.Add(new ReceivedThinking(nonceValue, entityId, owner, kind, entity, provider, view, now));
            return true;
        }

        private void TickThinking(long now)
        {
            for (var index = sharedThinking.Count - 1; index >= 0; index--)
            {
                var thought = sharedThinking[index];
                if (thought.EndRequested || now - thought.Started >= ThinkingMicros ||
                    !thought.Context.IsCurrentSpeechOwner(thought.Entity, thought.Kind) ||
                    !services.TryGetReplicaFactory(thought.Kind, out var factory) || !ReferenceEquals(factory, thought.Provider) ||
                    !thought.Provider.IsSpeechVisible(thought.Entity, canonical: true))
                    EndSharedThinking(thought);
            }
            for (var index = receivedThinking.Count - 1; index >= 0; index--)
            {
                var thought = receivedThinking[index];
                if (now - thought.Started >= ThinkingMicros ||
                    !world.Client.SpeechTarget(thought.EntityId, thought.Owner, thought.Kind, out var live) ||
                    !ReferenceEquals(live, thought.Entity) || !LocalEligible(thought.Entity, thought.EntityId) ||
                    !services.TryGetReplicaFactory(thought.Kind, out var factory) || !ReferenceEquals(factory, thought.Provider) ||
                    !thought.Provider.IsSpeechVisible(thought.Entity, canonical: false))
                    EndReceivedThinking(index);
            }
        }

        private void EndSharedThinking(SharedThinking thought)
        {
            if (!sharedThinking.Remove(thought)) return;
            foreach (var recipient in thought.Recipients)
            {
                var gate = recipient.Gate;
                if (gate.Generation != world.Channel.GetGeneration(recipient.Id) ||
                    !ready.TryGetValue(recipient.Id, out var current) || current.Generation != gate.Generation ||
                    current.Challenge != gate.Challenge || current.World != gate.World ||
                    !SupportsPresentation(recipient.Id, current)) continue;
                RobotSpeechWire.Header(writer, RobotSpeechWire.Thinking, gate.World, gate.Challenge, thought.Nonce, thought.EntityId);
                writer.WriteByte(0);
                world.Channel.TrySendTo(recipient.Id, writer, writer.Length);
            }
            thought.Local?.Dispose();
        }

        private void EndReceivedThinking(int index)
        {
            var thought = receivedThinking[index];
            receivedThinking.RemoveAt(index);
            thought.View.Dispose();
        }

        private void RetireThinking()
        {
            while (sharedThinking.Count > 0) EndSharedThinking(sharedThinking[sharedThinking.Count - 1]);
            while (receivedThinking.Count > 0) EndReceivedThinking(receivedThinking.Count - 1);
        }

        private readonly struct ThinkingRecipient
        {
            internal ThinkingRecipient(ParticipantId id, ReadyPeer gate) { Id = id; Gate = gate; }
            internal ParticipantId Id { get; }
            internal ReadyPeer Gate { get; }
        }

        private sealed class SharedThinking : IDisposable
        {
            private readonly NetworkRobotSpeech owner;
            private int endRequested;

            internal SharedThinking(NetworkRobotSpeech owner, RuntimeReplication context, IEntity entity, uint entityId,
                string kind, IInternalSpeechProvider provider, ulong nonce, long started, IDisposable? local)
            {
                this.owner = owner;
                Context = context;
                Entity = entity;
                EntityId = entityId;
                Kind = kind;
                Provider = provider;
                Nonce = nonce;
                Started = started;
                Local = local;
            }

            internal readonly List<ThinkingRecipient> Recipients = new List<ThinkingRecipient>();
            internal RuntimeReplication Context { get; }
            internal IEntity Entity { get; }
            internal uint EntityId { get; }
            internal string Kind { get; }
            internal IInternalSpeechProvider Provider { get; }
            internal ulong Nonce { get; }
            internal long Started { get; }
            internal IDisposable? Local { get; }
            internal bool EndRequested => Volatile.Read(ref endRequested) != 0;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref endRequested, 1) == 0 && UnityMainThreadGuard.IsCurrent)
                    owner.EndSharedThinking(this);
            }
        }

        private readonly struct ReceivedThinking
        {
            internal ReceivedThinking(ulong nonce, uint entityId, string owner, string kind, IEntity entity,
                IInternalSpeechProvider provider, IDisposable view, long started)
            {
                Nonce = nonce;
                EntityId = entityId;
                Owner = owner;
                Kind = kind;
                Entity = entity;
                Provider = provider;
                View = view;
                Started = started;
            }

            internal ulong Nonce { get; }
            internal uint EntityId { get; }
            internal string Owner { get; }
            internal string Kind { get; }
            internal IEntity Entity { get; }
            internal IInternalSpeechProvider Provider { get; }
            internal IDisposable View { get; }
            internal long Started { get; }
        }
    }
}