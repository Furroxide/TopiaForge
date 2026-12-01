namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        /// <summary>
        /// Unity as the kit meets it, and the kit widgets the views only build with. Objects compare equal to null once
        /// destroyed, destroying an object destroys and unparents its children, a RectTransform made by script starts 100 by
        /// 100 and records whether anything gave it a size, and components are found and added as Unity finds and adds them.
        /// The container's structure calls mirror the kit's; labels, buttons, badges, images, scroll views and steppers only
        /// record what the views ask of them.
        /// </summary>
        private const string Boundaries = """
            using System;
            using System.Collections.Generic;
            using System.Runtime.CompilerServices;
            using UnityEngine;
            using UnityEngine.UI;

            namespace UnityEngine
            {
                public record struct Color(float r, float g, float b, float a)
                {
                    public static Color clear => default;
                    public static Color white => new(1, 1, 1, 1);
                }

                public readonly record struct Color32(byte r, byte g, byte b, byte a)
                {
                    public static explicit operator Color32(Color color) =>
                        new Color32(Channel(color.r), Channel(color.g), Channel(color.b), Channel(color.a));

                    private static byte Channel(float value) => (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
                }

                public readonly record struct Vector2(float x, float y)
                {
                    public static Vector2 zero => default;
                    public static Vector2 one => new(1, 1);
                }

                public readonly record struct Rect(float width, float height);
                public sealed class Sprite { }
                public enum RenderMode { ScreenSpaceOverlay }
                public enum TextAnchor { UpperLeft, MiddleLeft }
                public static class Application { public static event Action? quitting; }

                public class Object
                {
                    private bool destroyed;

                    public static void Destroy(Object target) => target.Release();

                    public static void DontDestroyOnLoad(Object target) { }

                    public static bool operator ==(Object? left, Object? right) =>
                        Live(left) ? Live(right) && ReferenceEquals(left, right) : !Live(right);

                    public static bool operator !=(Object? left, Object? right) => !(left == right);

                    public static implicit operator bool(Object? value) => Live(value);

                    public override bool Equals(object? other) => ReferenceEquals(this, other);

                    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);

                    internal virtual bool Gone => destroyed;

                    internal virtual void Release() => destroyed = true;

                    private static bool Live(Object? value) => value is not null && !value.Gone;
                }

                public class Component : Object
                {
                    public GameObject gameObject { get; internal set; } = null!;
                    public Transform transform => gameObject.transform;
                    internal override bool Gone => gameObject.Gone;
                    public T? GetComponent<T>() where T : class => gameObject.GetComponent<T>();
                }

                public class Behaviour : Component { public bool enabled = true; }
                public class MonoBehaviour : Behaviour { }

                public sealed class Canvas : Behaviour
                {
                    public RenderMode renderMode;
                    public int sortingOrder;
                }

                public sealed class CanvasGroup : Behaviour
                {
                    public float alpha = 1f;
                    public bool interactable = true;
                    public bool blocksRaycasts = true;
                }

                public class Transform : Component
                {
                    private readonly List<Transform> children = new();
                    internal Transform? Parent { get; private set; }
                    public int childCount => children.Count;
                    public Transform GetChild(int index) => children[index];
                    public void SetParent(Transform value, bool worldPositionStays)
                    {
                        Parent?.children.Remove(this);
                        Parent = value;
                        value.children.Add(this);
                    }
                    public bool IsChildOf(Transform other) => ReferenceEquals(this, other) || (Parent?.IsChildOf(other) ?? false);
                    internal void Detach()
                    {
                        Parent?.children.Remove(this);
                        Parent = null;
                    }
                }

                public sealed class RectTransform : Transform
                {
                    private Vector2 size = new(100f, 100f);
                    private Vector2 lower;
                    private Vector2 upper;
                    public Vector2 anchorMin = new(0.5f, 0.5f);
                    public Vector2 anchorMax = new(0.5f, 0.5f);
                    public Vector2 pivot = new(0.5f, 0.5f);
                    public Vector2 anchoredPosition;
                    public Rect rect;
                    public Vector2 sizeDelta { get => size; set { size = value; Sized = true; } }
                    public Vector2 offsetMin { get => lower; set { lower = value; Sized = true; } }
                    public Vector2 offsetMax { get => upper; set { upper = value; Sized = true; } }

                    /// <summary>Whether anything gave the rect a size, directly or through its offsets.</summary>
                    internal bool Sized { get; private set; }
                }

                public sealed class GameObject : Object
                {
                    private readonly List<Component> components = new();

                    public GameObject(string name, params Type[] types)
                    {
                        this.name = name;
                        transform = new RectTransform { gameObject = this };
                    }

                    public string name;
                    public Transform transform { get; }
                    public bool activeSelf { get; private set; } = true;
                    public void SetActive(bool value) => activeSelf = value;

                    public T AddComponent<T>() where T : Component
                    {
                        var component = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
                        component.gameObject = this;
                        components.Add(component);
                        return component;
                    }

                    public T? GetComponent<T>() where T : class
                    {
                        if (transform is T own) return own;
                        foreach (var component in components)
                            if (component is T match) return match;
                        return null;
                    }

                    public T? GetComponentInParent<T>(bool includeInactive) where T : class
                    {
                        for (var at = transform; at is not null; at = at.Parent)
                            if (at.gameObject.GetComponent<T>() is { } found) return found;
                        return null;
                    }

                    internal override void Release()
                    {
                        base.Release();
                        for (var index = transform.childCount - 1; index >= 0; index--) transform.GetChild(index).gameObject.Release();
                        transform.Detach();
                    }
                }
            }

            namespace TMPro
            {
                public sealed class TMP_FontAsset { }
            }

            namespace UnityEngine.UI
            {
                public sealed class CanvasScaler : Behaviour
                {
                    public enum ScaleMode { ScaleWithScreenSize }
                    public ScaleMode uiScaleMode;
                    public Vector2 referenceResolution;
                    public float matchWidthOrHeight;
                }

                public sealed class GraphicRaycaster : Behaviour { }

                public sealed class ContentSizeFitter : Behaviour
                {
                    public enum FitMode { Unconstrained, MinSize, PreferredSize }
                    public FitMode horizontalFit, verticalFit;
                }

                public sealed class LayoutElement : Behaviour
                {
                    public bool ignoreLayout;
                    public float minWidth = -1f, minHeight = -1f, preferredWidth = -1f, preferredHeight = -1f;
                    public float flexibleWidth = -1f, flexibleHeight = -1f;
                    public int layoutPriority = 1;
                }

                public sealed class RectOffset
                {
                    public RectOffset() { }
                    public RectOffset(int left, int right, int top, int bottom) { this.left = left; this.right = right; this.top = top; this.bottom = bottom; }
                    public int left, right, top, bottom;
                }

                public abstract class LayoutGroup : Behaviour
                {
                    public RectOffset padding = new();
                    public TextAnchor childAlignment;
                }

                public abstract class HorizontalOrVerticalLayoutGroup : LayoutGroup
                {
                    public float spacing;
                    public bool childForceExpandWidth = true, childForceExpandHeight = true, childControlWidth = true, childControlHeight = true;
                }

                public sealed class VerticalLayoutGroup : HorizontalOrVerticalLayoutGroup { }
                public sealed class HorizontalLayoutGroup : HorizontalOrVerticalLayoutGroup { }

                public sealed class GridLayoutGroup : LayoutGroup
                {
                    public Vector2 cellSize;
                    public Vector2 spacing;
                }

                public class Graphic : Behaviour
                {
                    public Color color = Color.white;
                    public bool raycastTarget = true;
                    public RectTransform rectTransform => (RectTransform)transform;
                }

                public sealed class Image : Graphic
                {
                    public enum Type { Simple, Sliced }
                    public Type type;
                    public Sprite? sprite;
                }

                public struct ColorBlock
                {
                    public Color normalColor, disabledColor, highlightedColor, selectedColor, pressedColor;
                    public float colorMultiplier;
                }
            }

            namespace TopiaForge.Mods.UnityUi
            {
                public interface ITopiaForgeStateStore { }
                internal sealed class TopiaForgeMemoryStateStore : ITopiaForgeStateStore { }
                internal sealed class TopiaForgeFileStateStore(string path) : ITopiaForgeStateStore { }
                internal sealed class TopiaForgePlainTextRoot : MonoBehaviour { }
                public enum TopiaForgeButtonStyle { Filled, Outline, Ghost, Danger }
                public enum TopiaForgeKey { }

                /// <summary>The kit container's structure calls, as the kit makes them; its other widgets only record their use.</summary>
                public class TopiaForgeContainer : TopiaForgeWidget
                {
                    public TopiaForgeContainer(UiHost host, TopiaForgeScheme scheme, GameObject go) : base(host, scheme, go) { }

                    public TopiaForgeContainer Column(TopiaForgeGap gap = TopiaForgeGap.Sm, TopiaForgeGap padding = TopiaForgeGap.None, bool expandChildWidth = true)
                    {
                        var child = CreateChild("Column");
                        TopiaForgeLayout.ApplyColumn(child.Go, gap, padding, expandChildWidth);
                        return child;
                    }

                    public TopiaForgeContainer Row(TopiaForgeGap gap = TopiaForgeGap.Sm, TopiaForgeGap padding = TopiaForgeGap.None, bool expandChildWidth = false)
                    {
                        var child = CreateChild("Row");
                        TopiaForgeLayout.ApplyRow(child.Go, gap, padding, expandChildWidth);
                        return child;
                    }

                    public TopiaForgeWidget Spacer(float flex = 1f) => CreateChild("Spacer").Flex(flex, flex);
                    public TopiaForgePanel Panel(TopiaForgePanelStyle style = TopiaForgePanelStyle.Plain) => new TopiaForgePanel(this, style);
                    public TopiaForgeImage FreeImage(string name = "Image") => new TopiaForgeImage(this, name, free: true);
                    public TopiaForgeImage Divider() => new TopiaForgeImage(this, "Divider", free: false);
                    public TopiaForgeLabel Label(string text, TopiaForgeTextStyle style = TopiaForgeTextStyle.Body) => new TopiaForgeLabel(this, text);
                    public TopiaForgeButton Button(string text, Action onClick, TopiaForgeButtonStyle style = TopiaForgeButtonStyle.Filled) =>
                        new TopiaForgeButton(this, text);
                    public TopiaForgeBadge Badge(string text, TopiaForgeTone tone = TopiaForgeTone.Neutral) => new TopiaForgeBadge(this, text);
                    public TopiaForgeScrollView Scroll(TopiaForgeGap contentGap = TopiaForgeGap.Sm, TopiaForgeGap contentPadding = TopiaForgeGap.None) =>
                        new TopiaForgeScrollView(this);
                    public TopiaForgePhaseStepper PhaseStepper(params string[] labels) => new TopiaForgePhaseStepper(this);

                    internal TopiaForgeContainer CreateChild(string name) => new TopiaForgeContainer(Host, Scheme, CreateChildGameObject(name));

                    internal GameObject CreateChildGameObject(string name)
                    {
                        var go = new GameObject(name, typeof(RectTransform));
                        go.transform.SetParent(Go.transform, false);
                        return go;
                    }
                }

                public sealed class TopiaForgeLabel : TopiaForgeWidget
                {
                    internal static readonly List<TopiaForgeLabel> Made = new();

                    internal TopiaForgeLabel(TopiaForgeContainer parent, string text)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Label"))
                    {
                        Text = text;
                        Made.Add(this);
                    }

                    internal string Text { get; private set; }
                    internal bool Centred { get; private set; }
                    public TopiaForgeLabel Tone(TopiaForgeTone tone) => this;
                    public TopiaForgeLabel PlainText() => this;
                    public TopiaForgeLabel AlignCenter() { Centred = true; return this; }
                    public void SetText(string text) => Text = text;
                }

                public sealed class TopiaForgeButton : TopiaForgeWidget
                {
                    internal TopiaForgeButton(TopiaForgeContainer parent, string text)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Button")) => Text = text;
                    internal string Text { get; }
                    public void Focus() { }
                    public void SetEnabled(bool value) { }
                }

                public sealed class TopiaForgeBadge : TopiaForgeWidget
                {
                    internal TopiaForgeBadge(TopiaForgeContainer parent, string text) : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Badge")) { }
                    public TopiaForgeBadge PlainText() => this;
                }

                public sealed class TopiaForgeImage : TopiaForgeWidget
                {
                    internal TopiaForgeImage(TopiaForgeContainer parent, string name, bool free)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject(name))
                    {
                        Image = Go.AddComponent<Image>();
                        Image.raycastTarget = false;
                        if (free) this.Free();
                    }
                    public Image Image { get; }
                    public void SetColor(Color color) => Image.color = color;
                }

                public sealed class TopiaForgeScrollView : TopiaForgeWidget
                {
                    internal TopiaForgeScrollView(TopiaForgeContainer parent) : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Scroll"))
                    {
                        var content = new GameObject("Content", typeof(RectTransform));
                        content.transform.SetParent(Go.transform, false);
                        Content = new TopiaForgeContainer(parent.Host, parent.Scheme, content);
                    }

                    public TopiaForgeContainer Content { get; }
                }

                public sealed class TopiaForgePhaseStepper : TopiaForgeWidget
                {
                    internal TopiaForgePhaseStepper(TopiaForgeContainer parent) : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Stepper")) { }
                    public bool Start() => true;
                    public bool MoveTo(int index) => true;
                    public void SetLabel(int index, string label) { }
                }

                public sealed class TopiaForgeHudLayer(UiHost host, TopiaForgeContainer root) : TopiaForgeWidget(host, root.Scheme, root.Go) { }

                public sealed class TopiaForgeWindow(UiHost host, TopiaForgeContainer layer, string id, string title, float width, float height)
                    : TopiaForgeWidget(host, layer.Scheme, layer.Go)
                {
                    public GameObject CanvasRoot => Go;
                    public void Teardown() { }
                    public Action? Lose() => null;
                }

                public sealed class TopiaForgeFullscreenTool(UiHost host, TopiaForgeContainer layer, string title)
                    : TopiaForgeWidget(host, layer.Scheme, layer.Go)
                {
                    public GameObject CanvasRoot => Go;
                    public void Teardown() { }
                    public Action? Lose() => null;
                }

                public sealed class TopiaForgeOverlay(UiHost host, TopiaForgeContainer layer) : TopiaForgeWidget(host, layer.Scheme, layer.Go)
                {
                    public GameObject CanvasRoot => Go;
                    public void Teardown() { }
                }

                public sealed class TopiaForgeModals
                {
                    internal TopiaForgeModals(UiHost host) { }
                }

                public sealed class TopiaForgeModalInstance : ITopiaForgeDismissable
                {
                    internal GameObject CanvasRoot => null!;
                    internal bool IsTrust => false;
                    internal string OwnerId => string.Empty;
                    internal void Lose() { }
                    internal void Teardown() { }
                    internal void RefreshChrome() { }
                    TopiaForgeLayerBand ITopiaForgeDismissable.Band => TopiaForgeLayerBand.Modal;
                    void ITopiaForgeDismissable.Dismiss() { }
                }

                internal static class TopiaForgeOverlayStack { internal static void RefreshCoveredFocus() { } }
                internal static class TopiaForgeRuntime { internal static void Ensure() { } }

                internal static class TopiaForgeEventSystems
                {
                    internal static void Track(GraphicRaycaster raycaster) { }
                    internal static void EnsureEventSystem() { }
                }

                internal static class TopiaForgeCallbacks
                {
                    internal static void Invoke(Action? callback, string reason) => callback?.Invoke();
                }

                internal static class TopiaForgeLog
                {
                    internal static void Info(string message) { }
                    internal static void Warn(string message) => throw new InvalidOperationException(message);
                    internal static void Error(Exception error, string message) => throw new InvalidOperationException(message, error);
                }

                internal static class TopiaForgeFonts { internal const string ResolvedTier = "headless"; }

                internal static class TopiaForgeInput
                {
                    internal const bool LegacyAvailable = false;
                    internal static bool BackHeld() => false;
                    internal static bool BackPressedThisFrame() => false;
                }

                internal static class TopiaForgeInputOwnership
                {
                    internal static bool IsLiveRoot(object root) => root is GameObject go && go && go.activeSelf;
                    internal static bool HoldsSelection(object root) => false;
                }

                internal static class TopiaForgeUi { internal static void OnHostDisposed(UiHost host) { } }

                internal static class TopiaForgeHotkeys
                {
                    internal static object Register(string id, TopiaForgeKey key, Action action) => new object();
                    internal static void Unregister(object key) { }
                }

                internal static class TopiaForgeIntent { internal static IDisposable? PlayerAction(string? owner) => null; }
                internal static class TopiaForgeMotion { internal static void WindowIn(TopiaForgeWidget window) { } }
                internal static class TopiaForgeTween { internal static void Cancel(TopiaForgeWidget widget) { } }
                internal static class TopiaForgeToasts { internal static void Show(string text, TopiaForgeTone tone) { } }
                internal static class TopiaForgeFocus { internal static void Release(GameObject root) { } }

                internal static class TopiaForgeSprites
                {
                    internal static Sprite Fill(TopiaForgeRadius radius) => new();
                    internal static Sprite Ring(TopiaForgeRadius radius, float width) => new();
                }
            }
            """;
    }
}
