using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class UnityEntityRegistry
    {
        internal bool TryGetMarkerObject(IEntity entity, IModLifetime caller, out GameObject native)
        {
            if (TryGetGameObject(entity, out native)) return true;
            if (!disposed && entity is IInternalOwnedNativeEntity owned &&
                owned.NativeReadScope is IInternalNativeEntityReadScope scope && scope.IsCurrent(caller) &&
                IsNativeReadSceneLoaded(scope) && entity.IsAlive && owned.NativeObject is GameObject root && root != null)
            {
                native = root;
                return true;
            }
            return false;
        }
    }
}
