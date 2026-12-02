using System;
using System.Collections.Generic;
using System.Diagnostics;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class RuntimeWorldViews
    {
        private readonly Func<long> effectClock;
        private readonly ReceivedWorldEffects remoteEffects = new ReceivedWorldEffects();
        private readonly List<(IDisposable Lease, long At)> shadowFlashes = new List<(IDisposable, long)>();
        private IInternalWorldViewRenderer? localEffectRenderer;
        private ViewSnapshot? appliedEffects;
        private ulong effectGeneration;

        internal UiScreenEffects ScreenEffects { get; } = new UiScreenEffects();
        internal long EffectNow => effectClock();
        internal int RequiredEffectUiVersion
        {
            get
            {
                if (binding != null && worlds.TryGetValue(binding.Renderer, out var world))
                    foreach (var effect in world.Effects)
                        if (effect.Player == null && !effect.IsFlash && (effect.Audience.Envelope != null ||
                            effect.OwnerPackage != null && EffectEnvelope(effect.OwnerPackage, effect.Audience.Generation) != null))
                            return UiWireCodec.PolishContractVersion;
                return UiWireCodec.LegacyContractVersion;
            }
        }

        private static long ReadEffectClock() => (long)(Stopwatch.GetTimestamp() * (1_000_000d / Stopwatch.Frequency));

        private void ConfigureWorldEffects(WorldViewLeases world, IInternalWorldViewRenderer renderer)
        {
            var scope = checked(++effectGeneration);
            world.ConfigureEffects((author, player, effect) => AdmitEffect(renderer, scope, author, player, effect),
                effect =>
                {
                    if (!effect.Addresses(Local) || binding != null && !ReferenceEquals(binding.Renderer, renderer)) return;
                    if (localEffectRenderer != null && !ReferenceEquals(localEffectRenderer, renderer)) return;
                    localEffectRenderer = renderer;
                    if (!ScreenEffects.TryAdd((ulong)effect.Id, effect.Effect, EffectNow))
                        throw new InvalidOperationException("The local viewer could not admit the screen effect.");
                },
                effect =>
                {
                    if (ReferenceEquals(localEffectRenderer, renderer)) ScreenEffects.Remove((ulong)effect.Id, EffectNow);
                });
        }

        private OperationResult<WorldEffectAudience> AdmitEffect(IInternalWorldViewRenderer renderer, ulong scope,
            string? owner, string? player, UiScreenEffect effect)
        {
            var flash = effect.Kind == UiScreenEffectKind.Flash;
            var local = Local;
            if (binding != null && !ReferenceEquals(binding.Renderer, renderer)) return EffectRouteUnavailable();
            if (services.Runtime.Realm == NetRealm.Offline || player == local)
            {
                if (player != null && player != local) return EffectRouteUnavailable();
                if (localEffectRenderer != null && !ReferenceEquals(localEffectRenderer, renderer)) return EffectRouteUnavailable();
                return OperationResult<WorldEffectAudience>.Success(new WorldEffectAudience(scope, null,
                    flash ? new[] { new WorldFlashViewer(local) } : null));
            }
            var session = services.Runtime.Control?.SessionSnapshot;
            if (binding == null || channel?.IsOpen != true ||
                session?.Id.IsValid != true || string.IsNullOrEmpty(owner)) return EffectRouteUnavailable();

            var found = player == null;
            var recipients = flash ? new List<WorldFlashViewer>() : null;
            foreach (var candidate in session.Participants)
            {
                if (player != null && candidate.Id.Value != player) continue;
                if (!candidate.IsConnected && !candidate.IsLocal)
                {
                    if (player != null) return EffectRouteUnavailable();
                    continue;
                }
                found = true;
                if (!candidate.IsLocal && !SupportsEffects(candidate.Id))
                {
                    var unsupported = UiPresentationTheme.UnsupportedVersion(UiWireCodec.PolishContractVersion);
                    return OperationResult<WorldEffectAudience>.Failure(unsupported.ErrorCode, unsupported.ErrorMessage);
                }
                var link = candidate.IsLocal ? 0 : channel.GetGeneration(candidate.Id);
                if (!candidate.IsLocal && link == 0 && player != null) return EffectRouteUnavailable();
                // A flash belongs to the exact current participant admission and ready link.
                if (candidate.IsLocal) recipients?.Add(new WorldFlashViewer(candidate.Id.Value!));
                else if (link != 0) recipients?.Add(new WorldFlashViewer(candidate.Id.Value!, candidate.PlayerKey, link));
            }
            if (!found) return EffectRouteUnavailable();
            var envelope = EffectEnvelope(owner!, scope);
            if (envelope == null)
                return OperationResult<WorldEffectAudience>.Failure(ModErrorCode.Unavailable,
                    UiPresentationTheme.UnadmittedPackage.ErrorMessage);
            return OperationResult<WorldEffectAudience>.Success(new WorldEffectAudience(scope, envelope, recipients?.ToArray()));
        }

        private static OperationResult<WorldEffectAudience> EffectRouteUnavailable() =>
            OperationResult<WorldEffectAudience>.Failure(ModErrorCode.Unavailable, "The player's screen-effect view is unavailable.");

        private bool SupportsEffects(ParticipantId player) =>
            (services.Runtime.Control?.UiContractVersionOf(player) ?? UiWireCodec.LegacyContractVersion) >= UiWireCodec.PolishContractVersion;

        private UiWireEnvelope? EffectEnvelope(string owner, ulong scope) =>
            services.Players?.TryOutgoingUiDigest(owner, requireSignedRoster: true, out var digest) == true
                ? UiPresentationTheme.Envelope(owner, digest!, scope, theme: null) : null;

        private WorldViewEffectRecord[] DeriveEffects(WorldViewLeases world, MultiplayerParticipant player, ulong link)
        {
            List<WorldViewEffectRecord>? result = null;
            foreach (var effect in world.Effects)
            {
                if (!effect.Addresses(player.Id.Value!, player.PlayerKey, link)) continue;
                var envelope = effect.Audience.Envelope ??
                    (effect.OwnerPackage == null ? null : EffectEnvelope(effect.OwnerPackage, effect.Audience.Generation));
                if (envelope != null)
                    (result ??= new List<WorldViewEffectRecord>()).Add(new WorldViewEffectRecord(envelope, (ulong)effect.Id, effect.Effect));
            }
            return result?.ToArray() ?? Array.Empty<WorldViewEffectRecord>();
        }

        private bool DropRetiredPending(Delivery delivery)
        {
            if (delivery.Pending is not { Effects.Length: > 0 } pending) return false;
            var world = binding == null ? null : For(binding.Renderer);
            foreach (var effect in pending.Effects)
            {
                if (effect.Removed || world?.HasEffect(effect.LeaseId) == true) continue;
                var superseded = delivery.Step != 0;
                delivery.Pending = null;
                delivery.PendingState = null;
                delivery.Bytes = null;
                delivery.Step = 0;
                delivery.Version = long.MinValue;
                return superseded;
            }
            return false;
        }

        private static ViewSnapshot WithEffectRemovals(ViewSnapshot current, ViewSnapshot? former)
        {
            if (former == null || former.World != current.World || former.Effects.Length == 0 ||
                current.Effects.Length != 0 && current.Effects[0].Envelope.Generation != former.Effects[0].Envelope.Generation)
                return current;
            var currentIndex = 0;
            List<WorldViewEffectRecord>? combined = null;
            foreach (var previous in former.Effects)
            {
                while (currentIndex < current.Effects.Length && current.Effects[currentIndex].LeaseId < previous.LeaseId) currentIndex++;
                if (currentIndex < current.Effects.Length && current.Effects[currentIndex].LeaseId == previous.LeaseId) continue;
                // A full replacement remains authoritative when retaining every removal would exceed the existing view cap.
                combined ??= new List<WorldViewEffectRecord>(current.Effects);
                if (combined.Count == UiScreenEffects.MaximumLeases) return current;
                combined.Add(new WorldViewEffectRecord(previous.Envelope, previous.LeaseId, previous.Effect, removed: true));
            }
            if (combined == null) return current;
            combined.Sort(static (left, right) => left.LeaseId.CompareTo(right.LeaseId));
            return new ViewSnapshot(current.World, current.Environment, current.Fog, current.Hidden, combined.ToArray());
        }

        private bool AcceptEffectProjection(ViewSnapshot next)
        {
            var session = services.Runtime.Control?.SessionSnapshot.Id ?? default;
            // The provider tracks guest offers on the host. The receiving runtime checks its own grammar here.
            if (next.Effects.Length != 0 && services.Runtime.Host.UiContractVersion < UiWireCodec.PolishContractVersion) return false;
            if (!remoteEffects.CanAccept(session, next, AuthenticatedEffectOwner)) return false;
            var view = binding is { } bound && bound.WorldId == next.World && bound.Renderer.IsAlive ? ScreenEffects : null;
            remoteEffects.Accept(session, next, view, EffectNow);
            appliedEffects = view != null ? next : null;
            return true;
        }

        private bool AuthenticatedEffectOwner(UiWireEnvelope envelope) =>
            services.Players?.AuthenticateUiPackage(envelope.OwnerPackageId, envelope.PackageDigest.Span, out _) == true;

        private void ApplyPersistentEffects()
        {
            if (ReferenceEquals(appliedEffects, received)) return;
            remoteEffects.ApplyPersistent(ScreenEffects, EffectNow);
            appliedEffects = received;
        }

        private void ClearEffectPaint()
        {
            ScreenEffects.Reset(EffectNow);
            appliedEffects = null;
            localEffectRenderer = null;
        }

        private void AdvanceEffects()
        {
            long? time = null;
            foreach (var world in worlds.Values)
            {
                if (!world.HasPendingFlashLeases) continue;
                time ??= EffectNow;
                world.AdvanceEffectLeases(time.Value);
            }
            if (shadowFlashes.Count == 0 && !ScreenEffects.NeedsTick) return;
            var at = time ?? EffectNow;
            for (var index = shadowFlashes.Count - 1; index >= 0; index--)
                if (at - shadowFlashes[index].At >= UiScreenEffects.LogicalFlashMicros)
                    shadowFlashes[index].Lease.Dispose();
            if (ScreenEffects.NeedsTick) ScreenEffects.Advance(at);
        }

        internal void TrackShadowFlash(IDisposable lease, long at) => shadowFlashes.Add((lease, at));
        private void EndShadowFlashes()
        {
            while (shadowFlashes.Count != 0) shadowFlashes[shadowFlashes.Count - 1].Lease.Dispose();
        }

        internal void ForgetShadowFlash(IDisposable lease)
        {
            for (var index = shadowFlashes.Count - 1; index >= 0; index--)
                if (ReferenceEquals(shadowFlashes[index].Lease, lease)) { shadowFlashes.RemoveAt(index); return; }
        }
    }
}
