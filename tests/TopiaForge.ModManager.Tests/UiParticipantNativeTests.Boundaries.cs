namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        private const string Boundaries = """"
            using System;
            using System.Collections.Generic;
            using TopiaForge.Mods;
            using UnityEngine;
            using UnityEngine.UI;
            using TMPro;

            namespace UnityEngine
            {
                public class Component
                {
                    public GameObject gameObject = null!;
                    public RectTransform transform => gameObject.transform;
                }
                public class Transform : Component
                {
                    internal Transform? parent;
                    internal readonly List<GameObject> Children = new List<GameObject>();
                    public void SetParent(Transform value, bool worldPositionStays)
                    {
                        parent?.Children.Remove(gameObject);
                        parent = value;
                        value.Children.Add(gameObject);
                    }
                }
                public sealed class RectTransform : Transform
                {
                    public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta, offsetMin, offsetMax;
                    public Quaternion localRotation;
                }
                public sealed class GameObject
                {
                    private readonly List<Component> components = new List<Component>();
                    public GameObject(string name)
                    {
                        Name = name;
                        transform = new RectTransform { gameObject = this };
                    }
                    internal string Name { get; }
                    public RectTransform transform { get; }
                    public bool activeSelf { get; private set; } = true;
                    public void SetActive(bool visible) => activeSelf = visible;
                    public T AddComponent<T>() where T : Component
                    {
                        var component = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
                        component.gameObject = this;
                        components.Add(component);
                        return component;
                    }
                    public T GetComponent<T>() where T : Component
                    {
                        foreach (var component in components)
                            if (component is T matched) return matched;
                        throw new InvalidOperationException(Name + " has no " + typeof(T).Name + ".");
                    }
                    internal GameObject Find(string name)
                    {
                        foreach (var child in transform.Children)
                            if (child.Name == name) return child;
                        throw new InvalidOperationException(Name + " has no child " + name + ".");
                    }
                }
                public readonly record struct Vector2(float x, float y)
                {
                    public static Vector2 zero => default;
                    public static Vector2 one => new(1f, 1f);
                }
                public readonly record struct Quaternion(float Z)
                {
                    public static Quaternion Euler(float x, float y, float z) => new(z);
                }
                public readonly record struct Rect(float xMin, float yMin, float width, float height)
                {
                    public float xMax => xMin + width;
                    public float yMax => yMin + height;
                    public Vector2 center => new(xMin + .5f * width, yMin + .5f * height);
                    public static Rect MinMaxRect(float x1, float y1, float x2, float y2) => new(x1, y1, x2 - x1, y2 - y1);
                }
                public readonly record struct Color(Color32 Bytes)
                {
                    public static implicit operator Color(Color32 value) => new(value);
                    public static explicit operator Color32(Color value) => value.Bytes;
                }
                public readonly record struct Color32(byte r, byte g, byte b, byte a);
                public class Texture { }
                public sealed class Texture2D : Texture { public static readonly Texture2D whiteTexture = new Texture2D(); }
                public sealed record Sprite(UiGlyph Glyph);
                public static class Mathf
                {
                    public const float PI = MathF.PI;
                    public static float Sin(float angle) => MathF.Sin(angle);
                    public static float Cos(float angle) => MathF.Cos(angle);
                    public static float Min(float first, float second) => MathF.Min(first, second);
                    public static float Max(float first, float second) => MathF.Max(first, second);
                }
            }

            namespace UnityEngine.UI
            {
                public class Graphic : Component
                {
                    public bool raycastTarget = true;
                    public bool enabled = true;
                    public Color color;
                    public RectTransform rectTransform => transform;
                    public virtual Texture mainTexture => Texture2D.whiteTexture;
                    protected virtual void OnPopulateMesh(VertexHelper helper) { }
                    internal void Draw(VertexHelper helper) => OnPopulateMesh(helper);
                    protected void SetVerticesDirty() { }
                    protected void SetMaterialDirty() { }
                    protected Rect GetPixelAdjustedRect()
                    {
                        var rect = rectTransform;
                        var own = rect.sizeDelta;
                        var parent = rect.parent as RectTransform;
                        var width = own.x + (parent?.sizeDelta.x ?? 0f) * (rect.anchorMax.x - rect.anchorMin.x);
                        var height = own.y + (parent?.sizeDelta.y ?? 0f) * (rect.anchorMax.y - rect.anchorMin.y);
                        width += rect.offsetMax.x - rect.offsetMin.x;
                        height += rect.offsetMax.y - rect.offsetMin.y;
                        return new Rect(0f, 0f, width, height);
                    }
                }
                public class MaskableGraphic : Graphic { }
                public class Image : MaskableGraphic { public Sprite? sprite; }
                public sealed class VertexHelper
                {
                    internal readonly List<(Vector2 Position, Color32 Ink)> Vertices = new List<(Vector2, Color32)>();
                    internal readonly List<int> Indices = new List<int>();
                    public int currentVertCount => Vertices.Count;
                    public void AddVert(Vector2 position, Color32 ink, Vector2 uv) => Vertices.Add((position, ink));
                    public void AddTriangle(int first, int second, int third)
                    {
                        Indices.Add(first);
                        Indices.Add(second);
                        Indices.Add(third);
                    }
                    public void Clear() { Vertices.Clear(); Indices.Clear(); }
                }
            }

            namespace TMPro
            {
                using System.Globalization;
                [Flags] public enum FontStyles { Normal = 0, Bold = 1, UpperCase = 2 }
                public enum TextAlignmentOptions { Left, MidlineLeft, Center }
                public enum TextWrappingModes { NoWrap }
                public enum TextOverflowModes { Overflow, Ellipsis }
                public sealed class TMP_FontAsset
                {
                    public FaceInfo faceInfo = new(18f, 18f, 0f, 1f);
                }
                public readonly record struct FaceInfo(float pointSize, float ascentLine, float descentLine, float scale);
                public class TMP_Text : MaskableGraphic
                {
                    internal static int LayoutRequests;
                    public float fontSize, characterSpacing;
                    public TMP_FontAsset? font;
                    public FontStyles fontStyle;
                    public bool richText, parseCtrlCharacters;
                    public TextWrappingModes textWrappingMode;
                    public TextOverflowModes overflowMode;
                    public TextAlignmentOptions alignment;
                    // A dynamically added Unity TMP label has no text before its first assignment.
                    public string text = null!;
                    public Vector2 GetPreferredValues(string value, float width, float height)
                    {
                        LayoutRequests++;
                        return new Vector2(new StringInfo(value).LengthInTextElements * (fontSize * .5f + characterSpacing), fontSize);
                    }
                }
                public sealed class TextMeshProUGUI : TMP_Text { }
            }

            namespace TopiaForge.Mods.UnityUi
            {
                public enum TopiaForgeScheme { Paper, Hud }
                public enum TopiaForgeTextStyle { Body, Banner, Display, Title, Heading, Label, Caption, Numeral, Mono }
                public interface ITopiaForgeThemeAware { void ApplyTheme(TopiaForgeResolvedTheme theme); }
                public sealed class TopiaForgeResolvedTheme
                {
                    internal TopiaForgeResolvedTheme(UiThemeDescriptor descriptor, TopiaForgeScheme scheme, bool highContrast)
                    {
                        Descriptor = descriptor;
                        Scheme = scheme;
                        HighContrast = highContrast;
                    }
                    internal UiThemeDescriptor Descriptor { get; }
                    internal TopiaForgeScheme Scheme { get; }
                    internal bool HighContrast { get; }
                    internal Color Shadow => new Color32(0, 0, 0, 100);
                    internal Func<UiTextStyle, TMP_FontAsset?>? RegisteredFont { get; set; }
                    internal Color BoundaryOn(UiPaintRole role) => ColorOf(Descriptor.SelectScheme(Scheme == TopiaForgeScheme.Hud,
                        HighContrast).ResolveBoundary(role));
                    internal static Color ColorOf(UiThemeColor value) => new Color32(value.R, value.G, value.B, 255);
                }
                public sealed class UiHost
                {
                    internal UiHost(TopiaForgeResolvedTheme theme, float scale) { Theme = theme; EffectiveUiScale = scale; }
                    internal TopiaForgeResolvedTheme Theme { get; set; }
                    internal float EffectiveUiScale { get; set; }
                }
                public class TopiaForgeContainer
                {
                    public TopiaForgeContainer(UiHost host, TopiaForgeScheme scheme, GameObject go)
                    {
                        Host = host;
                        Scheme = scheme;
                        Go = go;
                    }
                    public UiHost Host { get; }
                    public TopiaForgeScheme Scheme { get; }
                    public GameObject Go { get; }
                    public RectTransform Rect => Go.transform;
                    internal TopiaForgeResolvedTheme ResolvedTheme => Host.Theme;
                    internal GameObject CreateChildGameObject(string name)
                    {
                        var child = new GameObject(name);
                        child.transform.SetParent(Go.transform, false);
                        return child;
                    }
                    public void SetShown(bool visible) => Go.SetActive(visible);
                }
                internal static class TopiaForgeTmp
                {
                    internal static TextMeshProUGUI Create(GameObject target) => target.AddComponent<TextMeshProUGUI>();
                }
                internal static class TopiaForgeFonts
                {
                    private static readonly TMP_FontAsset Default = new TMP_FontAsset();
                    internal static bool UseFauxBold => true;
                    internal static TMP_FontAsset For(TopiaForgeTextStyle style) => Default;
                    internal static TMP_FontAsset ForThemeRole(string role, TopiaForgeTextStyle style) => Default;
                }
                internal static class TopiaForgeTokens { internal const float SafeMargin = 18f, LabelSize = 18f; }
                internal static class TopiaForgeSprites
                {
                    internal static Sprite Glyph(UiGlyph value) => new Sprite(value);
                }
            }
            """";
    }
}
