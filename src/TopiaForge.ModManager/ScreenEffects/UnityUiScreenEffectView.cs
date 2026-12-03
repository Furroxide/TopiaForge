using System;
using System.IO;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.UI;
using UnityObject = UnityEngine.Object;

namespace TopiaForge.ModManager
{
    /// <summary>Paints the already resolved effects for this process's viewer.</summary>
    internal sealed class UnityUiScreenEffectView : IDisposable
    {
        private static readonly Rect FullViewport = new Rect(0f, 0f, 1f, 1f);
        private const string DesaturationUnavailable =
            "Screen effects: HDRP desaturation is unavailable for the viewer camera. Other effects remain available.";
        private readonly Action<string> diagnostic;
        private GameObject? root;
        private RectTransform? viewport;
        private Canvas? canvas;
        private Image? vignette;
        private Image? tint;
        private Image? flash;
        private Image? fade;
        private Texture2D? vignetteTexture;
        private Sprite? vignetteSprite;
        private IUnityUiEffectDesaturation? desaturation;
        private bool overlaysVisible;
        private bool reportedUnavailable;
        private bool backendUnavailable;
        private bool disposed;

        internal UnityUiScreenEffectView(Action<string> diagnostic)
        {
            this.diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
        }

        internal void Apply(Camera? camera, in UiScreenEffectsFrame frame, in UiScreenFlashSample flash)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed) return;
            if (frame.Vignette.Strength > 0f || frame.Tint.Strength > 0f || flash.Strength > 0f || frame.FadeOpacity > 0f)
            {
                EnsureCanvas();
                MatchViewport(camera);
                if (frame.Vignette.Strength > 0f && vignetteSprite == null) BuildVignette();
                Paint(vignette!, frame.Vignette.Color, frame.Vignette.Strength);
                Paint(tint!, frame.Tint.Color, frame.Tint.Strength);
                Paint(this.flash!, flash.Color, flash.Strength);
                Paint(fade!, UiScreenEffectPalette.FadeColor, frame.FadeOpacity);
                if (!overlaysVisible)
                {
                    root!.SetActive(true);
                    overlaysVisible = true;
                }
            }
            else HideCanvas();
            SetDesaturation(camera, frame.Desaturation);
        }

        internal void Clear()
        {
            UnityMainThreadGuard.AssertCurrent();
            HideCanvas();
            desaturation?.Clear();
        }

        public void Dispose()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed) return;
            disposed = true;
            Clear();
            desaturation?.Dispose();
            DestroyCanvas();
        }

        private void EnsureCanvas()
        {
            if (root != null) return;
            DestroyCanvas();
            root = TopiaForgeLayers.CreateKitCanvas("TopiaForge screen effects", TopiaForgeLayerPriority.ScreenEffects,
                interactive: false, persistent: true);
            try
            {
                root.SetActive(false);
                canvas = root.GetComponent<Canvas>();
                viewport = CreateRect("Viewer viewport", root.transform);
                vignette = CreateImage("Vignette");
                tint = CreateImage("Tint");
                flash = CreateImage("Flash");
                fade = CreateImage("Fade");
            }
            catch
            {
                DestroyCanvas();
                throw;
            }
        }

        private Image CreateImage(string name)
        {
            var rect = CreateRect(name, viewport!);
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.maskable = false;
            image.type = Image.Type.Simple;
            image.preserveAspect = false;
            image.enabled = false;
            return image;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, worldPositionStays: false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private void MatchViewport(Camera? camera)
        {
            var bounds = camera != null ? camera.rect : FullViewport;
            var display = camera != null ? camera.targetDisplay : 0;
            if (canvas!.targetDisplay != display) canvas.targetDisplay = display;
            if (!viewport!.anchorMin.Equals(bounds.min)) viewport.anchorMin = bounds.min;
            if (!viewport.anchorMax.Equals(bounds.max)) viewport.anchorMax = bounds.max;
        }

        private static void Paint(Image image, UiScreenEffectColor color, float strength)
        {
            if (strength <= 0f)
            {
                if (image.enabled) image.enabled = false;
                return;
            }
            var value = new Color(color.Red, color.Green, color.Blue, strength);
            if (!image.color.Equals(value)) image.color = value;
            if (!image.enabled) image.enabled = true;
        }

        private void BuildVignette()
        {
            const int size = UiVignetteMask.Size;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Sprite? sprite = null;
            try
            {
                var pixels = new Color32[size * size];
                for (var y = 0; y < size; y++)
                    for (var x = 0; x < size; x++)
                        pixels[y * size + x] = new Color32(255, 255, 255, UiVignetteMask.Alpha(x, y));
                texture.SetPixels32(pixels);
                texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f,
                    extrude: 0, meshType: SpriteMeshType.FullRect);
                sprite.hideFlags = HideFlags.DontSave;
                vignette!.sprite = sprite;
                vignetteTexture = texture;
                vignetteSprite = sprite;
            }
            catch
            {
                if (sprite != null) UnityObject.Destroy(sprite);
                UnityObject.Destroy(texture);
                throw;
            }
        }

        private void HideCanvas()
        {
            if (!overlaysVisible) return;
            overlaysVisible = false;
            if (root != null) root.SetActive(false);
        }

        private void DestroyCanvas()
        {
            overlaysVisible = false;
            if (root != null)
            {
                TopiaForgeLayers.Release(root);
                UnityObject.Destroy(root);
            }
            if (vignetteSprite != null) UnityObject.Destroy(vignetteSprite);
            if (vignetteTexture != null) UnityObject.Destroy(vignetteTexture);
            root = null;
            canvas = null;
            viewport = null;
            vignette = tint = flash = fade = null;
            vignetteSprite = null;
            vignetteTexture = null;
        }

        private void SetDesaturation(Camera? camera, float strength)
        {
            if (strength <= 0f)
            {
                desaturation?.Clear();
                return;
            }
            if (backendUnavailable) return;
            try
            {
                desaturation ??= CreateDesaturation();
                if (desaturation.TryApply(camera, strength)) return;
            }
            catch (Exception error) when (error is TypeLoadException or MissingMemberException or FileNotFoundException or
                FileLoadException or TypeInitializationException or NotSupportedException or UnityException)
            {
                backendUnavailable = true;
                desaturation?.Dispose();
                desaturation = null;
            }
            if (reportedUnavailable) return;
            reportedUnavailable = true;
            diagnostic(DesaturationUnavailable);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IUnityUiEffectDesaturation CreateDesaturation() => new UnityUiHdrpDesaturation();
    }

    internal interface IUnityUiEffectDesaturation : IDisposable
    {
        bool TryApply(Camera? camera, float strength);
        void Clear();
    }

    internal static class UiVignetteMask
    {
        internal const int Size = 128;
        private const int Edge = (Size - 1) * (Size - 1);
        private const int Centre = Edge * 9 / 25;

        internal static byte Alpha(int x, int y)
        {
            var dx = 2 * x - (Size - 1);
            var dy = 2 * y - (Size - 1);
            var distance = dx * dx + dy * dy;
            var blend = Math.Clamp((distance - Centre) * 255 / (Edge - Centre), 0, 255);
            return (byte)(blend * blend * (3 * 255 - 2 * blend) / (255 * 255));
        }
    }
}
