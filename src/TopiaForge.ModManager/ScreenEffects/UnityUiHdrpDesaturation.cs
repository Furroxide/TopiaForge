using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityObject = UnityEngine.Object;

namespace TopiaForge.ModManager
{
    /// <summary>A viewer-local colour override above the Performance mod's priority 1000.</summary>
    internal sealed class UnityUiHdrpDesaturation : IUnityUiEffectDesaturation
    {
        private const float Priority = 1100f;
        private GameObject? host;
        private VolumeProfile? profile;
        private ColorAdjustments? adjustments;
        private bool active;

        public bool TryApply(Camera? camera, float strength)
        {
            if (!TryGetLayer(camera, out var layer))
            {
                Clear();
                return false;
            }
            if (host == null) CreateVolume(layer);
            var currentHost = host!;
            if (currentHost.layer != layer)
            {
                Clear();
                currentHost.layer = layer;
            }
            var saturation = -100f * strength;
            if (adjustments!.saturation.value != saturation) adjustments.saturation.value = saturation;
            if (!active)
            {
                currentHost.SetActive(true);
                active = true;
            }
            return true;
        }

        public void Clear()
        {
            if (!active) return;
            active = false;
            if (host != null) host.SetActive(false);
        }

        public void Dispose()
        {
            Clear();
            DestroyResources();
        }

        private void CreateVolume(int layer)
        {
            DestroyResources();
            try
            {
                host = new GameObject("TopiaForge screen-effect desaturation");
                host.SetActive(false);
                host.layer = layer;
                UnityObject.DontDestroyOnLoad(host);
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.hideFlags = HideFlags.DontSave;
                adjustments = profile.Add<ColorAdjustments>(overrides: false);
                adjustments.hideFlags = HideFlags.DontSave;
                adjustments.saturation.overrideState = true;
                var volume = host.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = Priority;
                volume.weight = 1f;
                volume.sharedProfile = profile;
            }
            catch
            {
                DestroyResources();
                throw;
            }
        }

        private static bool TryGetLayer(Camera? camera, out int layer)
        {
            layer = 0;
            if (camera == null || !(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset)) return false;
            var data = camera.GetComponent<HDAdditionalCameraData>();
            if (data == null) return false;
            var bits = unchecked((uint)data.volumeLayerMask.value);
            if (bits == 0) return false;
            while ((bits & 1u) == 0u)
            {
                bits >>= 1;
                layer++;
            }
            return true;
        }

        private void DestroyResources()
        {
            active = false;
            if (host != null) UnityObject.Destroy(host);
            if (adjustments != null) UnityObject.Destroy(adjustments);
            if (profile != null) UnityObject.Destroy(profile);
            host = null;
            profile = null;
            adjustments = null;
        }
    }
}
