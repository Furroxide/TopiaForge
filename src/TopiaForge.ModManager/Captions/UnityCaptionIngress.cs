using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>Owns authenticated caption deliveries separately for each package on a presentation channel.</summary>
    internal sealed class UnityCaptionIngress : IDisposable
    {
        private readonly UnityCaptionHub hub;
        private readonly IModLifetime lifetime;
        private readonly Dictionary<string, UnityCaptionScope> owners = new Dictionary<string, UnityCaptionScope>(StringComparer.Ordinal);

        internal UnityCaptionIngress(UnityCaptionHub hub, IModLifetime lifetime)
        {
            this.hub = hub;
            this.lifetime = lifetime;
        }

        internal OperationResult<bool> Show(string packageId, UiCaptionRequest request, UiThemeDescriptor? identityPalette)
        {
            return Owner(packageId)?.ReceiveCaption(request, identityPalette) ?? UnityCaptionScope.Closed;
        }

        internal IDisposable? BeginRobot(string packageId, UiCaptionRequest request, IEntity source,
            UiThemeDescriptor? identityPalette, bool thinking)
        {
            var scope = Owner(packageId);
            return thinking ? scope?.BeginThinkingCaption(request, source, identityPalette)
                : scope?.BeginRobotCaption(request, source, identityPalette);
        }

        private UnityCaptionScope? Owner(string packageId)
        {
            if (lifetime.IsStopping) return null;
            if (!owners.TryGetValue(packageId, out var scope))
                owners.Add(packageId, scope = new UnityCaptionScope(hub, packageId, lifetime, static () => null));
            return scope;
        }

        internal void Reset()
        {
            UnityMainThreadGuard.AssertCurrent();
            foreach (var scope in owners.Values) scope.Dispose();
            owners.Clear();
        }

        public void Dispose() => Reset();
    }
}
