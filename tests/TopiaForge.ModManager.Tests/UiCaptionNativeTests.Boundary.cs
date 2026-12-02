using System;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiCaptionNativeTests
    {
        private static string ExtendUnity() => UiWorldMarkerNativeTests.CaptionUnityBoundary
            .Replace("internal readonly record struct Vector2", "internal record struct Vector2", StringComparison.Ordinal)
            .Replace("internal sealed class GameObject", "public sealed class GameObject", StringComparison.Ordinal)
            .Replace("internal class Component", "public class Component", StringComparison.Ordinal)
            .Replace("internal class Transform", "public class Transform", StringComparison.Ordinal)
            .Replace("internal sealed class RectTransform", "public sealed class RectTransform", StringComparison.Ordinal)
            .Replace("internal static Vector2 zero => default; }", """
                internal static Vector2 zero => default;
                internal static Vector2 one => new(1, 1);
                public static Vector2 operator /(Vector2 value, float divisor) => new(value.x / divisor, value.y / divisor);
            }
            """, StringComparison.Ordinal)
            .Replace("internal readonly record struct Color(float r, float g, float b, float a)", "internal record struct Color(float r, float g, float b, float a)", StringComparison.Ordinal)
            .Replace("GetComponentInParent<T>()", "GetComponentInParent<T>(bool includeInactive = false)", StringComparison.Ordinal)
            .Replace("=> gameObject.GetComponentInParent<T>(bool includeInactive = false);", "=> gameObject.GetComponentInParent<T>(includeInactive);", StringComparison.Ordinal)
            .Replace("internal Quaternion localRotation;", """
            internal Quaternion localRotation;
            internal Vector2 offsetMin, offsetMax;
            internal Vector3 localScale;
            internal void GetWorldCorners(Vector3[] corners)
            {
                corners[0] = new(0, 0, 0);
                corners[1] = new(0, sizeDelta.y, 0);
                corners[2] = new(sizeDelta.x, sizeDelta.y, 0);
                corners[3] = new(sizeDelta.x, 0, 0);
            }
            """, StringComparison.Ordinal)
            .Replace("internal static float unscaledDeltaTime = 0f;", "internal static double realtimeSinceStartupAsDouble = 100d;", StringComparison.Ordinal)
            .Replace("internal const int width = 1920, height = 1080;", "internal static int width = 1920, height = 1080;", StringComparison.Ordinal)
            .Replace("internal sealed class Canvas : Component", """
            internal enum RenderMode { ScreenSpaceOverlay }
            internal static class RectTransformUtility
            {
                internal static Vector2 WorldToScreenPoint(Camera? camera, Vector3 point) => new(point.x, point.y);
            }
            internal sealed class Canvas : Component
            """, StringComparison.Ordinal)
            .Replace("internal float scaleFactor = 1;", """
            internal float scaleFactor = 1;
            internal Canvas rootCanvas => this;
            internal Camera? worldCamera;
            internal RenderMode renderMode;
            """, StringComparison.Ordinal)
            .Replace("internal enum TextWrappingModes { NoWrap }", """
            internal enum TextWrappingModes { NoWrap, Normal }
            internal enum TextOverflowModes { Ellipsis }
            """, StringComparison.Ordinal)
            .Replace("internal TextAlignmentOptions alignment;", """
            internal TextAlignmentOptions alignment;
            internal TextOverflowModes overflowMode;
            """, StringComparison.Ordinal)
            .Replace("return new(label.Length * fontSize * .5f, fontSize);", """
            var natural = label.Length * fontSize * .5f;
            if (textWrappingMode == TextWrappingModes.NoWrap || float.IsPositiveInfinity(width) || width <= 0f)
                return new(natural, fontSize);
            return new(Math.Min(natural, width), fontSize * Math.Max(1, MathF.Ceiling(natural / width)));
            """, StringComparison.Ordinal);

        private static string ExtendHost()
        {
            var host = UiWorldMarkerNativeTests.CaptionHostBoundary;
            var start = host.IndexOf("    internal sealed partial class UnityUiHudPlacement", StringComparison.Ordinal);
            var stop = host.IndexOf("    internal sealed partial class MultiplayerPresence", StringComparison.Ordinal);
            host = host.Remove(start, stop - start);
            return host
                .Replace("    internal enum TopiaForgeTextStyle { Label }", "", StringComparison.Ordinal)
                .Replace("    internal static class TopiaForgeTokens { internal const int LabelSize = 18; }", "", StringComparison.Ordinal)
                .Replace("    internal static class TopiaForgeAnchors { internal static void Stretch(RectTransform rect) { } }", "", StringComparison.Ordinal)
                .Replace("internal TopiaForgeContainer? LastLayer;", """
                internal TopiaForgeContainer? LastLayer;
                internal readonly Dictionary<string, TopiaForgeContainer> Layers = new();
                internal readonly Dictionary<string, TopiaForgeLayerBand> Bands = new();
                internal float EffectiveUiScale => EffectiveAccessibility.UiScale;
                """, StringComparison.Ordinal)
                .Replace("return LastLayer = new TopiaForgeContainer(this, scheme, root);", """
                Bands[name] = band;
                return LastLayer = Layers[name] = new TopiaForgeContainer(this, scheme, root);
                """, StringComparison.Ordinal)
                .Replace("public void Dispose() => LastLayer?.Destroy();", """
                public void Dispose()
                {
                    foreach (var layer in Layers.Values) layer.Destroy();
                }
                """, StringComparison.Ordinal);
        }

        private const string AdditionalHost = """
            using System;
            using TopiaForge.Mods;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.Mods.UnityUi
            {
                internal sealed class TopiaForgeIdentityPatternGraphic : Graphic
                {
                    internal UiIdentityPattern Pattern;
                    internal void SetPattern(UiIdentityPattern pattern, Color paint) { Pattern = pattern; color = paint; }
                }

                internal static class TopiaForgeTheme
                {
                    internal static event Action? Changed;
                    internal static void Refresh() => Changed?.Invoke();
                }

                internal static class TopiaForgeToasts
                {
                    internal static float DockReserve;
                    internal static void SetBottomRightHudTop(float height, float reserve = 0f) => DockReserve = reserve;
                }
            }

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    private readonly IModLifetime lifetime;
                    private readonly UiThemeScope? themeScope;
                    internal bool CanRecordLocalGallery { get; set; }

                    internal OwnerUiService(IModLifetime lifetime, UiThemeScope? themeScope)
                    {
                        this.lifetime = lifetime;
                        this.themeScope = themeScope;
                    }
                }
            }
            """;
    }
}
