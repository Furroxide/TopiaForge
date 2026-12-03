namespace UnityEngine.Rendering
{
    internal static class GraphicsSettings
    {
        internal static object? currentRenderPipeline { get; set; }
    }

    internal sealed class Volume : Component
    {
        internal bool isGlobal { get; set; }
        internal float priority { get; set; }
        internal float weight { get; set; }
        internal VolumeProfile? sharedProfile { get; set; }
    }

    internal class VolumeComponent : ScriptableObject
    {
        internal virtual void SetAll(bool overridden) { }
    }

    internal sealed class VolumeProfile : ScriptableObject
    {
        internal readonly List<VolumeComponent> components = new();
        internal T Add<T>(bool overrides) where T : VolumeComponent, new()
        {
            var added = new T();
            added.SetAll(overrides);
            components.Add(added);
            return added;
        }
    }
}

namespace UnityEngine.Rendering.HighDefinition
{
    internal sealed class HDRenderPipelineAsset { }
    internal sealed class HDAdditionalCameraData : Component { internal LayerMask volumeLayerMask; }

    internal sealed class ColorAdjustments : VolumeComponent
    {
        internal readonly Parameter saturation = new();
        internal readonly Parameter postExposure = new();
        internal readonly Parameter contrast = new();
        internal readonly Parameter colorFilter = new();
        internal readonly Parameter hueShift = new();

        internal override void SetAll(bool overridden) =>
            saturation.overrideState = postExposure.overrideState = contrast.overrideState =
                colorFilter.overrideState = hueShift.overrideState = overridden;

        internal sealed class Parameter
        {
            private float current;
            internal float value
            {
                get { TopiaForge.ModManager.Tests.NativeEffectProbe.Reads++; return current; }
                set { current = value; TopiaForge.ModManager.Tests.NativeEffectProbe.Writes++; }
            }
            internal bool overrideState;
        }
    }
}
