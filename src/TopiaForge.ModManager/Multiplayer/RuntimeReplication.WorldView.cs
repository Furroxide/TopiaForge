using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class RuntimeReplication
    {
        public void ActivateWorldView(IInternalWorldViewBinding binding)
        { UnityMainThreadGuard.AssertCurrent(); services.Views.Activate(binding); }
        public IViewControls WorldView(IInternalWorldViewRenderer renderer) => BindView(renderer, null);
        public IViewControls PlayerWorldView(IInternalWorldViewRenderer renderer, string player) => BindView(renderer, player);
        private IViewControls BindView(IInternalWorldViewRenderer renderer, string? player)
        {
            UnityMainThreadGuard.AssertCurrent();
            return new RoutedView(this, renderer, player);
        }
        private sealed class RoutedView : IViewControls, IInternalViewEffectAdmission
        {
            private readonly RuntimeReplication owner;
            private readonly IInternalWorldViewRenderer renderer;
            private readonly string? player;
            internal RoutedView(RuntimeReplication owner, IInternalWorldViewRenderer renderer, string? player)
            { this.owner = owner; this.renderer = renderer; this.player = player; }
            public OperationResult<IViewLease> Environment(string preset) => Change(v => v.Environment(preset));
            public OperationResult<IViewLease> Fog(VisionFog fog) => Change(v => v.Fog(fog));
            public OperationResult<IViewLease> Hide(IEntity entity) => Change(v => v.Hide(entity));
            public OperationResult<IViewLease> Effect(UiScreenEffect effect)
            {
                var refused = Refused<IViewLease>();
                if (refused != null) return refused;
                if (effect == null) return OperationResult<IViewLease>.Failure(ModErrorCode.InvalidArgument, "An effect is required.");
                if (owner.Realm != InternalNetRealm.Client) return Controls().Effect(effect);
                return OperationResult<IViewLease>.Success(new ShadowViewLease(owner.lifetime, renderer,
                    effect.Kind == UiScreenEffectKind.Flash ? owner.services.Views : null));
            }

            public OperationResult<bool> CheckEffect(UiScreenEffect effect)
            {
                var refused = Refused<bool>();
                if (refused != null) return refused;
                if (effect == null) return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "An effect is required.");
                return owner.Realm == InternalNetRealm.Client
                    ? ViewEffectAdmission.Allowed : ViewEffectAdmission.Check(Controls(), effect);
            }

            private IViewControls Controls() => owner.services.Views.For(renderer).Bind(owner.lifetime, () => ModErrorCode.None,
                () => UnityMainThreadGuard.AssertCurrent(), player, owner.OwnerModId);

            private OperationResult<T>? Refused<T>() where T : notnull
            {
                UnityMainThreadGuard.AssertCurrent();
                if (owner.ExecutionContext == InternalExecutionContext.Participant
                    || owner.Realm != InternalNetRealm.Offline && (owner.NetworkClass == InternalNetworkClass.ClientLocal || owner.NetworkClass == InternalNetworkClass.Standalone)
                    || owner.Realm == InternalNetRealm.Client && owner.CurrentIntent.Source != InternalIntent.None)
                    return OperationResult<T>.Failure(ModErrorCode.NotAuthoritative, "Only the host changes a player's view. Use the server controller.");
                if (owner.lifetime.IsStopping || !renderer.IsAlive)
                    return OperationResult<T>.Failure(ModErrorCode.Cancelled, "The view's scope or world is stopping.");
                return null;
            }

            private OperationResult<IViewLease> Change(Func<IViewControls, OperationResult<IViewLease>> change)
            {
                var refused = Refused<IViewLease>();
                if (refused != null) return refused;
                if (owner.Realm == InternalNetRealm.Client)
                {
                    var shadow = new ShadowViewLease(owner.lifetime, renderer);
                    return OperationResult<IViewLease>.Success(shadow);
                }
                return change(Controls());
            }
        }
        private sealed class ShadowViewLease : IViewLease
        {
            private readonly IModLifetime lifetime;
            private readonly IInternalWorldViewRenderer renderer;
            private readonly RuntimeWorldViews? flashClock;
            private readonly long issuedAt;
            private IDisposable? tracking;
            private bool disposed;
            internal ShadowViewLease(IModLifetime lifetime, IInternalWorldViewRenderer renderer, RuntimeWorldViews? flashClock = null)
            {
                this.lifetime = lifetime; this.renderer = renderer; this.flashClock = flashClock;
                issuedAt = flashClock?.EffectNow ?? 0;
                var hold = lifetime.Track(this);
                if (disposed) { hold.Dispose(); return; }
                tracking = hold;
                renderer.Stopped += Dispose;
                flashClock?.TrackShadowFlash(this, issuedAt);
            }
            public bool IsActive => !disposed && !lifetime.IsStopping && renderer.IsAlive &&
                (flashClock == null || flashClock.EffectNow - issuedAt < UiScreenEffects.LogicalFlashMicros);
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                flashClock?.ForgetShadowFlash(this);
                renderer.Stopped -= Dispose;
                var hold = tracking; tracking = null; hold?.Dispose();
            }
        }
    }
}
