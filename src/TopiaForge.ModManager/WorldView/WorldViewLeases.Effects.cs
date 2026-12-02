using System;
using System.Collections.Generic;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal readonly struct WorldFlashViewer
    {
        internal WorldFlashViewer(string id, MultiplayerPlayerKey playerKey = default, ulong link = 0)
        { Id = id; PlayerKey = playerKey; Link = link; }

        internal string Id { get; }
        internal MultiplayerPlayerKey PlayerKey { get; }
        internal ulong Link { get; }
    }

    internal sealed class WorldEffectAudience
    {
        internal WorldEffectAudience(ulong generation, UiWireEnvelope? envelope, WorldFlashViewer[]? flashViewers)
        { Generation = generation; Envelope = envelope; FlashViewers = flashViewers; }

        internal ulong Generation { get; }
        internal UiWireEnvelope? Envelope { get; }
        internal WorldFlashViewer[]? FlashViewers { get; }
    }

    internal sealed class HostedWorldEffect
    {
        internal HostedWorldEffect(long id, string? ownerPackage, string? player, UiScreenEffect effect, WorldEffectAudience audience)
        { Id = id; OwnerPackage = ownerPackage; Player = player; Effect = effect; Audience = audience; }

        internal long Id { get; }
        internal string? OwnerPackage { get; }
        internal string? Player { get; }
        internal UiScreenEffect Effect { get; }
        internal WorldEffectAudience Audience { get; }
        internal long StartedAt { get; set; } = -1;
        internal bool IsFlash => Effect.Kind == UiScreenEffectKind.Flash;

        internal bool Addresses(string player, MultiplayerPlayerKey playerKey = default, ulong link = 0)
        {
            if (Player != null && Player != player) return false;
            if (!IsFlash) return true;
            if (Audience.FlashViewers is not { } viewers) return false;
            foreach (var viewer in viewers)
                if (viewer.Id == player && viewer.Link == link && viewer.PlayerKey.Equals(playerKey)) return true;
            return false;
        }
    }

    internal sealed partial class WorldViewLeases
    {
        private readonly SortedDictionary<long, HostedWorldEffect> effects = new SortedDictionary<long, HostedWorldEffect>();
        private readonly List<long> flashLeases = new List<long>();
        private Func<string?, string?, UiScreenEffect, OperationResult<WorldEffectAudience>>? authorizeEffect;
        private Action<HostedWorldEffect>? applyEffect;
        private Action<HostedWorldEffect>? releaseEffect;

        internal void ConfigureEffects(Func<string?, string?, UiScreenEffect, OperationResult<WorldEffectAudience>> authorize,
            Action<HostedWorldEffect> apply, Action<HostedWorldEffect> release)
        {
            authorizeEffect = authorize;
            applyEffect = apply;
            releaseEffect = release;
        }

        internal IEnumerable<HostedWorldEffect> Effects => effects.Values;
        internal bool HasPendingFlashLeases => flashLeases.Count != 0;
        internal bool HasEffect(ulong id) => id <= long.MaxValue && effects.ContainsKey((long)id);
        internal void AdvanceEffectLeases(long nowMicros)
        {
            for (var index = flashLeases.Count - 1; index >= 0; index--)
            {
                var effect = effects[flashLeases[index]];
                if (effect.StartedAt < 0) effect.StartedAt = nowMicros;
                else if (nowMicros - effect.StartedAt >= UiScreenEffects.LogicalFlashMicros) RemoveEffect(effect.Id);
            }
        }

        private OperationResult<WorldEffectAudience> StageEffect(string? author, string? player, UiScreenEffect effect)
        {
            if (effect == null)
                return OperationResult<WorldEffectAudience>.Failure(ModErrorCode.InvalidArgument, "An effect is required.");
            if (ledger.Count >= WorldViewLedger<IEntity>.MaximumLeases)
                return OperationResult<WorldEffectAudience>.Failure(ModErrorCode.RateLimited, "This view has reached its active lease limit.");
            return authorizeEffect?.Invoke(author, player, effect) ??
                OperationResult<WorldEffectAudience>.Failure(ModErrorCode.Unavailable, "This view cannot present screen effects.");
        }

        private OperationResult<IViewLease> AddEffect(Controls caller, string? player, string? author, UiScreenEffect effect)
        {
            var checkedAudience = StageEffect(author, player, effect);
            if (!checkedAudience.TryGetValue(out var audience)) return Failure(checkedAudience.ErrorCode, checkedAudience.ErrorMessage);
            var id = ledger.Add(new WorldViewLedger<IEntity>.Entry(null, 0, 0, null, player));
            if (id == 0) return Failure(ModErrorCode.RateLimited, "This view has reached its active lease limit.");

            var entry = new HostedWorldEffect(id, author, player, effect, audience);
            var lease = new Lease(this, id, null, caller.AssertThread);
            effects.Add(id, entry);
            leases.Add(id, lease);
            if (entry.IsFlash) flashLeases.Add(id);
            try
            {
                lease.Tracking = caller.Lifetime.Track(lease);
                if (!lease.IsActive)
                {
                    RemoveEffect(id);
                    lease.Detach();
                    return Failure(ModErrorCode.Cancelled, "The part of the mod that asked for this is stopping.");
                }
                applyEffect?.Invoke(entry);
                Version++;
                return OperationResult<IViewLease>.Success(lease);
            }
            catch
            {
                try { RemoveEffect(id); } catch { }
                return Failure(ModErrorCode.External, "The screen effect could not be applied.");
            }
        }

        private bool RemoveEffect(long id)
        {
            if (!effects.TryGetValue(id, out var entry)) return false;
            effects.Remove(id);
            if (entry.IsFlash) flashLeases.Remove(id);
            ledger.Remove(id);
            leases.TryGetValue(id, out var lease);
            leases.Remove(id);
            Version++;
            try { releaseEffect?.Invoke(entry); }
            finally { lease?.Detach(); }
            return true;
        }

        private void ReleaseAllEffects()
        {
            List<Exception>? failures = null;
            try
            {
                foreach (var entry in effects.Values)
                    try { releaseEffect?.Invoke(entry); }
                    catch (Exception error) { (failures ??= new List<Exception>()).Add(error); }
            }
            finally
            {
                effects.Clear();
                flashLeases.Clear();
            }
            if (failures != null) throw new AggregateException(failures);
        }

        private sealed partial class Controls
        {
            private readonly string? ownerPackage;

            public OperationResult<IViewLease> Effect(UiScreenEffect effect) =>
                Refused() ?? owner.AddEffect(this, player, ownerPackage, effect);

            public OperationResult<bool> CheckEffect(UiScreenEffect effect)
            {
                var refused = Refused();
                if (refused != null) return OperationResult<bool>.Failure(refused.ErrorCode, refused.ErrorMessage);
                var audience = owner.StageEffect(ownerPackage, player, effect);
                return audience.Succeeded ? ViewEffectAdmission.Allowed :
                    OperationResult<bool>.Failure(audience.ErrorCode, audience.ErrorMessage);
            }
        }
    }
}
