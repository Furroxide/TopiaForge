using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed class PlayerWorldViewControls : IViewControls, IInternalViewEffectAdmission
    {
        private readonly IModContext? context;
        private readonly ParticipantId player;
        internal PlayerWorldViewControls(IModContext? context, ParticipantId player) { this.context = context; this.player = player; }
        public OperationResult<IViewLease> Environment(string preset) => Change(v => v.Environment(preset));
        public OperationResult<IViewLease> Fog(VisionFog fog) => Change(v => v.Fog(fog));
        public OperationResult<IViewLease> Hide(IEntity entity) => Change(v => v.Hide(entity));
        public OperationResult<IViewLease> Effect(UiScreenEffect effect) => Change(v => v.Effect(effect));
        public OperationResult<bool> CheckEffect(UiScreenEffect effect) => Change(v => ViewEffectAdmission.Check(v, effect));
        private OperationResult<T> Change<T>(Func<IViewControls, OperationResult<T>> change) where T : notnull
        {
            if (context?.Lifetime.IsStopping == true)
                return OperationResult<T>.Failure(ModErrorCode.Cancelled, "The view's scope is stopping.");
            return context != null && context.Extensions.TryGet<IWorldView>(out var view) && view is IInternalWorldViewFacade facade
                ? change(facade.ForPlayer(player.Value))
                : OperationResult<T>.Failure(ModErrorCode.Unavailable, "No active world view is available.");
        }
    }
}
