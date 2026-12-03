namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiActionNativeRenderingTests
    {
        private const string ActionBoundary = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Reflection;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    private const bool GalleryCaptureEnabled = false;
                    private sealed class UiCallbackGate
                    {
                        internal Func<double> Clock = () => 0d;
                        internal Func<string> ClockEpoch = () => "first";
                    }
                    private sealed partial class UnityUiLayoutRenderer
                    {
                        private UiSurfaceInputContext? input;
                        private UiSurfaceArtwork? artwork;
                        private sealed class NativeNode
                        {
                            internal NativeNode(TopiaForgeContainer container) { Container = container; }
                            internal TopiaForgeContainer Container { get; }
                            internal NativeKeyGlyph? KeyGlyph { get; set; }
                            internal NativeActionSlot? ActionSlot { get; set; }
                            internal TopiaForgeRoundedImage? Shadow { get; set; }
                            internal TopiaForgeRoundedImage? Fill { get; set; }
                            internal TopiaForgeRoundedImage? Border { get; set; }
                            internal Image? Mark { get; set; }
                            internal NativeDecorationPaint? DecorationPaint;
                            internal float TiltDegrees { get; set; }
                        }

                        private readonly record struct NativePlacement(NativeNode View, UiLayoutPlacement Placement,
                            UiLayoutRect Bounds, UiPaintRole Backdrop, UiLayoutDecoration Decoration);

                        private sealed class NodeIdentity : IEqualityComparer<UiNode>
                        {
                            internal static readonly NodeIdentity Instance = new();
                            public bool Equals(UiNode? a, UiNode? b) => ReferenceEquals(a, b);
                            public int GetHashCode(UiNode node) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(node);
                        }

                        /* layout paint */
                    }

                    private sealed partial class UnityUiSurface
                    {
                        private bool remoteComposition;
                        private TopiaForge.ModManager.Core.AdmittedUiCatalogue? remoteCatalogue;
                        private UiThemeAcquisitions? remoteAcquisitions;
                        private UiThemeScope? localThemeScope;
                        private UiSurfaceArtwork? artwork;
                        private readonly (bool IsLive, int _) presence = (true, 0);
                        private int artworkVersion;
                        private readonly Log logger = new();
                        private sealed class Log { internal void Error(Exception error, string message) => throw new InvalidOperationException(message, error); }
                    }
                }

                internal sealed class UiSurfaceInputContext
                {
                    private readonly IInputAction? action;
                    internal UiSurfaceInputContext(IInputAction? action, string owner) { this.action = action; }
                    internal UiNativeActionBinding BindAction(string name, IReadOnlyList<UiInputBindingHint> fallback) =>
                        new UiNativeActionBinding(() => action?.Name == name ? action : null, fallback);
                }
                internal sealed class UiThemeScope
                {
                    internal void TryDescribe(string pack, out UiThemeDescriptor? descriptor) => throw new NotSupportedException();
                    internal UiThemeDemand? DemandSurface(UiThemeDescriptor pack, Action<OperationResult<bool>> settled, bool retryFailed) =>
                        throw new NotSupportedException();
                }
                internal sealed class UiThemeAcquisitions
                {
                    internal Sprite? Sprite { get; set; }
                    internal int Demands { get; private set; }
                    internal UiThemeDemand Demand(UiThemeDescriptor pack, Action<OperationResult<bool>> settled, bool retryFailed)
                    {
                        Demands++;
                        return new UiThemeDemand(this);
                    }
                }
                internal sealed class UiThemeDemand : IDisposable
                {
                    private readonly UiThemeAcquisitions source;
                    internal UiThemeDemand(UiThemeAcquisitions source) { this.source = source; }
                    internal UiThemeDemand? Registration => source.Sprite == null ? null : this;
                    internal OperationResult<bool>? Outcome => null;
                    internal T? Image<T>(string asset) where T : class => source.Sprite as T;
                    public void Dispose() { }
                }
            }

            namespace UnityEngine
            {
                internal readonly record struct Vector2(float x, float y)
                {
                    public static Vector2 operator +(Vector2 left, Vector2 right) => new(left.x + right.x, left.y + right.y);
                }
                internal readonly record struct Vector3(float x, float y, float z);
                internal readonly record struct Vector4(float x, float y, float z, float w);
                internal readonly record struct Rect(float xMin, float yMin, float width, float height)
                {
                    internal float yMax => yMin + height;
                }
                internal readonly record struct Quaternion(float Degrees)
                {
                    internal static Quaternion identity => default;
                    internal static Quaternion Euler(float x, float y, float z) => new(z);
                }
                internal static class Mathf
                {
                    internal static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
                }
                internal sealed record Texture(int width, int height);
                internal record struct Color(float r, float g, float b, float a)
                {
                    internal static Color white => new(1f, 1f, 1f, 1f);
                }
                internal record struct Color32(byte R, byte G, byte B, byte A)
                {
                    internal byte a { get => A; set => A = value; }
                    public static implicit operator Color(Color32 value) =>
                        new Color(value.R / 255f, value.G / 255f, value.B / 255f, value.A / 255f);
                    public static implicit operator Color32(Color value) => new(
                        (byte)MathF.Round(value.r * 255f), (byte)MathF.Round(value.g * 255f),
                        (byte)MathF.Round(value.b * 255f), (byte)MathF.Round(value.a * 255f));
                }
                internal sealed record Sprite(string Id)
                {
                    internal Texture texture { get; init; } = new Texture(64, 64);
                    internal Rect rect => new Rect(0f, 0f, 24f, 24f);
                    internal Vector4 border { get; init; }
                    internal Vector4 Uv { get; init; } = new Vector4(2f / 64f, 18f / 64f, 26f / 64f, 42f / 64f);
                }
                internal sealed class RectTransform(GameObject owner)
                {
                    internal GameObject Owner { get; } = owner;
                    internal RectTransform? parent { get; private set; }
                    internal Vector2 pivot, anchoredPosition, sizeDelta;
                    internal Quaternion localRotation;
                    internal Vector3 localScale = new(1f, 1f, 1f);
                    internal bool Stretched;
                    internal Rect rect
                    {
                        get
                        {
                            var width = (float)(Stretched ? parent?.rect.width ?? Width : Width);
                            var height = (float)(Stretched ? parent?.rect.height ?? Height : Height);
                            return new Rect(-width * pivot.x, -height * pivot.y, width, height);
                        }
                    }
                    internal int GetSiblingIndex() => parent?.Owner.Children.IndexOf(Owner) ?? 0;
                    internal void SetSiblingIndex(int index)
                    {
                        if (parent == null) return;
                        var siblings = parent.Owner.Children;
                        siblings.Remove(Owner);
                        siblings.Insert(Math.Min(index, siblings.Count), Owner);
                    }
                    internal void SetParent(RectTransform? value, bool worldPositionStays)
                    {
                        if (ReferenceEquals(value, parent)) return;
                        parent?.Owner.Children.Remove(Owner);
                        parent = value;
                        parent?.Owner.Children.Add(Owner);
                    }

                    internal UiLayoutRect Bounds;
                    internal int Writes;
                    internal double X => Bounds.X;
                    internal double Y => Bounds.Y;
                    internal double Width => Bounds.Width;
                    internal double Height => Bounds.Height;
                    internal double Right => Bounds.Right;
                    internal double Bottom => Bounds.Bottom;
                }
                internal class Component { internal GameObject gameObject = null!; }
                internal class MonoBehaviour : Component
                {
                    private Action? lateUpdate;
                    internal void BindFrame() =>
                        lateUpdate = GetType().GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)?.CreateDelegate<Action>(this);
                    internal void TickTest() => lateUpdate?.Invoke();
                }
                internal sealed class GameObject
                {
                    private readonly List<Component> components = new();
                    internal readonly List<GameObject> Children = new();
                    internal string name;
                    internal bool Active = true;
                    internal void SetActive(bool active) => Active = active;
                    internal RectTransform Rect { get; }
                    internal GameObject(string name) { this.name = name; Rect = new RectTransform(this); }
                    internal GameObject Child(string name)
                    {
                        var child = new GameObject(name);
                        child.Rect.SetParent(Rect, worldPositionStays: false);
                        return child;
                    }
                    internal IEnumerable<GameObject> Parts(string name) => Children.Where(child => child.name == name);
                    internal GameObject Part(string name, int index = 0) => Parts(name).ElementAt(index);
                    internal IEnumerable<Graphic> AllGraphics() => components.OfType<Graphic>().Concat(Children.SelectMany(child => child.AllGraphics()));
                    internal T AddComponent<T>() where T : Component
                    {
                        var component = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
                        component.gameObject = this;
                        components.Add(component);
                        if (component is MonoBehaviour frame) frame.BindFrame();
                        return component;
                    }
                    internal T GetComponent<T>() where T : Component
                    {
                        for (var index = 0; index < components.Count; index++)
                            if (components[index] is T result) return result;
                        return null!;
                    }
                }
            }

            namespace UnityEngine.Sprites
            {
                internal static class DataUtility
                {
                    internal static Vector4 GetOuterUV(Sprite sprite) => sprite.Uv;
                }
            }

            namespace UnityEngine.UI
            {
                internal class Graphic : Component
                {
                    internal RectTransform rectTransform => gameObject.Rect;
                    internal bool enabled = true;
                    internal bool raycastTarget = true;
                    internal Color color;
                }
                internal class MaskableGraphic : Graphic
                {
                    private static readonly Texture White = new Texture(1, 1);
                    public virtual Texture mainTexture => White;
                    protected virtual void OnPopulateMesh(VertexHelper mesh) { }
                    protected void SetMaterialDirty() { }
                    protected void SetVerticesDirty() { }
                    internal void Draw(VertexHelper mesh) => OnPopulateMesh(mesh);
                }
                internal sealed class VertexHelper
                {
                    internal readonly List<(Vector2 Position, Color32 Ink, Vector2 Uv)> Vertices = new();
                    internal int currentVertCount => Vertices.Count;
                    internal void Clear() => Vertices.Clear();
                    internal void AddVert(Vector2 position, Color32 ink, Vector2 uv) => Vertices.Add((position, ink, uv));
                    internal void AddTriangle(int first, int second, int third) { }
                }
                internal class Image : Graphic { internal Sprite? sprite; internal bool preserveAspect; }
                internal sealed class RectMask2D : Component { }
                internal sealed class Mask : Component { internal bool enabled, showMaskGraphic; }
            }

            namespace TMPro
            {
                internal enum TextWrappingModes { NoWrap }
                internal enum TextAlignmentOptions { Center }
                internal enum FontStyles { Normal, Bold }
                internal sealed class TMP_Text : Graphic
                {
                    internal bool richText;
                    internal bool parseCtrlCharacters;
                    internal TextWrappingModes textWrappingMode;
                    internal TextAlignmentOptions alignment;
                    internal object? font;
                    internal FontStyles fontStyle;
                    internal float fontSize;
                    private readonly char[] buffer = new char[256];
                    private int length;
                    private bool formatted;
                    private string raw = "";
                    internal int Writes { get; private set; }
                    internal Func<float> FontHeight = () => 18f;
                    internal string Text => formatted ? new string(buffer, 0, length) : raw;
                    internal string text
                    {
                        get => Text;
                        set { raw = value; formatted = false; Writes++; }
                    }
                    internal void SetCharArray(char[] source, int start, int count)
                    {
                        source.AsSpan(start, count).CopyTo(buffer);
                        length = count;
                        formatted = true;
                        Writes++;
                    }
                    internal Vector2 GetPreferredValues(string value, float width, float maxHeight = 0f)
                    {
                        if (value.Length == 0) return default;
                        var height = FontHeight();
                        var widest = 0f;
                        var line = 0f;
                        var lines = 1;
                        foreach (var character in value)
                        {
                            var advance = height * (char.IsWhiteSpace(character) ? .3f : .5f);
                            if (character == '\n' || line > 0f && line + advance > width)
                            {
                                widest = Math.Max(widest, line);
                                lines++;
                                line = 0f;
                                if (character == '\n') continue;
                            }
                            line += advance;
                        }
                        return new Vector2(Math.Max(widest, line), lines * height);
                    }
                }
            }

            namespace TopiaForge.Mods.UnityUi
            {
                internal enum TopiaForgeScheme { Hud }
                internal enum TopiaForgeTextStyle { Body, Label, Caption }
                internal sealed class TopiaForgeResolvedTheme
                {
                    internal bool HighContrast { get; set; }
                    internal UiThemeDescriptor? Descriptor { get; set; }
                    internal TopiaForgeScheme Scheme => TopiaForgeScheme.Hud;
                    internal Color Shadow => new Color(0f, 0f, 0f, .25f);
                }
                internal sealed class FixtureHost
                {
                    internal bool EffectiveReducedMotion { get; set; }
                    internal float EffectiveUiScale { get; set; } = 1f;
                }
                internal sealed class TopiaForgeContainer
                {
                    internal TopiaForgeContainer(TopiaForgeResolvedTheme theme, float scale, bool reduced) :
                        this(new GameObject("Surface"), new FixtureHost { EffectiveUiScale = scale, EffectiveReducedMotion = reduced }, theme) { }
                    private TopiaForgeContainer(GameObject go, FixtureHost host, TopiaForgeResolvedTheme theme)
                    { Go = go; Host = host; ResolvedTheme = theme; }
                    internal GameObject Go { get; }
                    internal FixtureHost Host { get; }
                    internal TopiaForgeResolvedTheme ResolvedTheme { get; }
                    internal RectTransform Rect => Go.Rect;
                    internal TopiaForgeContainer CreateChild(string name) => new TopiaForgeContainer(Go.Child(name), Host, ResolvedTheme);
                    internal GameObject CreateChildGameObject(string name) => Go.Child(name);
                    internal void SetShown(bool shown) => Go.Active = shown;
                    internal TopiaForgeLabel Label(string value, TopiaForgeTextStyle style)
                    {
                        var descriptor = ResolvedTheme.Descriptor ?? UiThemePackParser.Default;
                        var role = descriptor.GetText(style == TopiaForgeTextStyle.Label ? UiTextStyle.Label :
                            style == TopiaForgeTextStyle.Caption ? UiTextStyle.Caption : UiTextStyle.Body);
                        return new TopiaForgeLabel(Go.Child("Label"), value,
                            () => role.ReferenceSize * Math.Max(1f, Host.EffectiveUiScale) / Host.EffectiveUiScale);
                    }
                }
                internal sealed class TopiaForgeLabel
                {
                    private readonly TMP_Text label;
                    private string value;
                    internal TopiaForgeLabel(GameObject go, string value, Func<float> height)
                    {
                        Go = go;
                        this.value = value;
                        label = go.AddComponent<TMP_Text>();
                        label.raycastTarget = false;
                        label.text = value;
                        label.FontHeight = height;
                    }
                    internal GameObject Go { get; }
                    internal RectTransform Rect => Go.Rect;
                    internal TopiaForgeLabel PlainText() => this;
                    internal TopiaForgeLabel AlignTopLeft() => this;
                    internal void SetText(string next)
                    {
                        if (value == next) return;
                        value = next;
                        label.text = next;
                    }
                    internal void SetResolvedInk(Color color) => label.color = color;
                    internal void SetShown(bool visible) => Go.Active = visible;
                }
                internal sealed class TopiaForgeRoundedImage : Image
                {
                    internal float? Radius { get; private set; }
                    internal float Stroke { get; private set; }
                    internal void SetShape(float? radius, float stroke = 0f) { Radius = radius; Stroke = stroke; }
                }
                internal static class TopiaForgeTmp
                {
                    internal static TMP_Text Create(GameObject go) => go.AddComponent<TMP_Text>();
                }
                internal static class TopiaForgeFonts
                {
                    internal static bool UseFauxBold => false;
                    internal static object For(TopiaForgeTextStyle style) => typeof(TopiaForgeFonts);
                }
                internal static class TopiaForgeTokens
                {
                    internal const int LabelSize = 18;
                }
                internal enum TopiaForgeIcon { Check }
                internal static class TopiaForgeSprites
                {
                    internal static Sprite Icon(TopiaForgeIcon icon) => new Sprite("check");
                    private static readonly Dictionary<UiGlyph, Sprite> Glyphs = Enum.GetValues<UiGlyph>()
                        .ToDictionary(glyph => glyph, glyph => new Sprite(glyph.ToString()));
                    internal static Sprite Glyph(UiGlyph glyph) => Glyphs[glyph];
                }
                internal static class TopiaForgeInputOwnership
                {
                    internal static UiInputDevice LastViewerDevice => UiInputDevice.KeyboardMouse;
                }
                internal static class TopiaForgeAnchors
                {
                    internal static void Place(RectTransform rect, float x, float y, float width, float height)
                    {
                        rect.Bounds = new UiLayoutRect(x, y, width, height);
                        rect.anchoredPosition = new Vector2(x, -y);
                        rect.pivot = new Vector2(0f, 1f);
                        rect.sizeDelta = new Vector2(width, height);
                        rect.Stretched = false;
                        rect.Writes++;
                    }
                    internal static void Stretch(RectTransform rect) => rect.Stretched = true;
                }
            }
            """;
    }
}
