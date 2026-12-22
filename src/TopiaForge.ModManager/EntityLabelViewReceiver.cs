using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    // Only the runtime's registry adapter implements this private bridge. It never wraps/registers a new object.
    internal interface IEntityLabelTargetSource
    {
        object? RegisteredLabelTarget(IEntity entity);
    }

    internal static class ViewLabelTarget
    {
        internal static bool Matches(IInternalNativeEntityReadContext context, IEntityLabelTargetSource? source,
            IEntity current, IEntity label)
        {
            try
            {
                if (!current.IsAlive || !label.IsAlive) return false;
                var target = Resolve(context, source, current);
                return target != null && ReferenceEquals(target, Resolve(context, source, label));
            }
            catch (Exception) { return false; }
        }
        private static object? Resolve(IInternalNativeEntityReadContext context, IEntityLabelTargetSource? source, IEntity entity) =>
            entity is IInternalOwnedNativeEntity ? NativeViewProviderTarget.Resolve(context, entity) : source?.RegisteredLabelTarget(entity);
    }

    internal interface IEntityLabelViewReceiver
    {
        void FollowEntityView(Func<IEntity, bool> visible);
    }
}
