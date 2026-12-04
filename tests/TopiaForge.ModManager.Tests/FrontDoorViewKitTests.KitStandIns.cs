namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        /// <summary>
        /// The kit widgets the views only build with. The container's structure calls (columns, rows, spacers, panels, images,
        /// dividers) and the scroll view's viewport and fitted content column are the kit's own, line for line. Leaves size
        /// themselves as the kit's do: a button is a control's height and as wide as its label plus 14 either side, a badge 22
        /// high and its label plus 9 either side, a label as its text. The text stand-in has a fixed advance per character
        /// instead of the font's metrics. A checkbox and a phase stepper are approximate: a checkbox is a small control's
        /// height and its label plus a box, and a stepper takes no room. The gallery page's toggles and section headers are
        /// bare children. Unity's EventSystem is reduced to its selection, which a button's Focus sets and the dismiss stack
        /// reads as the kit does, and Back is a key a scenario holds and lets go of.
        /// </summary>
        private const string KitStandIns = """
            using System;
            using System.Collections.Generic;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.Mods.UnityUi
            {
                public interface ITopiaForgeStateStore { }
                internal sealed class TopiaForgeMemoryStateStore : ITopiaForgeStateStore { }
                internal sealed class TopiaForgeFileStateStore(string path) : ITopiaForgeStateStore { }
                internal sealed class TopiaForgePlainTextRoot : MonoBehaviour { }
                public enum TopiaForgeButtonStyle { Filled, Outline, Ghost, Danger }
                public enum TopiaForgeKey { }

                /// <summary>
                /// A label's layout without TextMeshPro: 0.52 of the font size per character, word wrap approximated by width, and a
                /// line 1.25 times the font size. Empty text takes no room.
                /// </summary>
                internal sealed class TextLayout : MonoBehaviour, ILayoutElement
                {
                    internal string Text = string.Empty;
                    internal float FontSize = TopiaForgeTokens.BodySize;
                    internal static float WidthOf(string text, float fontSize) => text.Length * fontSize * 0.52f;
                    internal float LineHeight => FontSize * 1.25f;
                    internal int Lines(float width) =>
                        Text.Length == 0 ? 0 : width <= 0f ? 1 : Math.Max(1, (int)Math.Ceiling(WidthOf(Text, FontSize) / width - 0.001f));
                    public float minWidth => 0f;
                    public float preferredWidth => WidthOf(Text, FontSize);
                    public float flexibleWidth => -1f;
                    public float minHeight => 0f;
                    public float preferredHeight => Lines(((RectTransform)transform).Bounds().Width) * LineHeight;
                    public float flexibleHeight => -1f;
                    public int layoutPriority => 0;
                    public void CalculateLayoutInputHorizontal() { }
                    public void CalculateLayoutInputVertical() { }
                }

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

                    public TopiaForgeContainer Stack(string name = "Stack") => CreateChild(name).Stretch();

                    /* SHIPPED_TOPIAFORGE_CONTAINER_MONOGRAM */

                    public TopiaForgeWidget Spacer(float flex = 1f) => CreateChild("Spacer").Flex(flex, flex);
                    public TopiaForgePanel Panel(TopiaForgePanelStyle style = TopiaForgePanelStyle.Plain) => new TopiaForgePanel(this, style);
                    public TopiaForgeImage FreeImage(string name = "Image") => new TopiaForgeImage(this, name, free: true);

                    public TopiaForgeImage Divider()
                    {
                        var divider = new TopiaForgeImage(this, "Divider", free: false);
                        divider.FixedHeight(TopiaForgeTokens.BorderHairline);
                        return divider;
                    }

                    public TopiaForgeLabel Label(string text, TopiaForgeTextStyle style = TopiaForgeTextStyle.Body) => new TopiaForgeLabel(this, text, style);
                    public TopiaForgeButton Button(string text, Action onClick, TopiaForgeButtonStyle style = TopiaForgeButtonStyle.Filled) =>
                        new TopiaForgeButton(this, text, onClick);
                    public TopiaForgeBadge Badge(string text, TopiaForgeTone tone = TopiaForgeTone.Neutral) => new TopiaForgeBadge(this, text);
                    public TopiaForgeToggle Checkbox(string label, bool value, Action<bool> onChanged) => new TopiaForgeToggle(this, label);
                    public TopiaForgeToggle Toggle(string label, bool value, Action<bool> onChanged) => new TopiaForgeToggle(this, label);
                    public TopiaForgeWidget SectionHeader(string title) => CreateChild("SectionHeader");
                    public TopiaForgeScrollView Scroll(TopiaForgeGap contentGap = TopiaForgeGap.Sm, TopiaForgeGap contentPadding = TopiaForgeGap.None) =>
                        new TopiaForgeScrollView(this, contentGap, contentPadding);
                    public TopiaForgePhaseStepper PhaseStepper(params string[] labels) => new TopiaForgePhaseStepper(this);

                    internal TopiaForgeContainer CreateChild(string name) => new TopiaForgeContainer(Host, Scheme, CreateChildGameObject(name));

                    internal GameObject CreateChildGameObject(string name)
                    {
                        var go = new GameObject(name, typeof(RectTransform));
                        go.transform.SetParent(Go.transform, false);
                        return go;
                    }
                }

                public sealed class TopiaForgeButton : TopiaForgeWidget
                {
                    internal static readonly List<TopiaForgeButton> Made = new();

                    private readonly Action onClick;

                    internal TopiaForgeButton(TopiaForgeContainer parent, string text, Action onClick)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Button"))
                    {
                        Text = text;
                        this.onClick = onClick;
                        Made.Add(this);
                        var width = TextLayout.WidthOf(text, TopiaForgeTokens.LabelSize) + 28f;
                        var layout = EnsureLayoutElement();
                        layout.minWidth = width;
                        layout.preferredWidth = width;
                        this.FixedHeight(TopiaForgeTokens.ControlHeight);
                    }

                    internal string Text { get; }
                    public void Focus() => TopiaForgeInputOwnership.Selected = Go;
                    public void SetEnabled(bool value) => Enabled = value;
                    internal bool Enabled { get; private set; } = true;

                    /// <summary>A click or a submit: an enabled button calls what it was made with.</summary>
                    internal void Click()
                    {
                        if (Enabled) onClick();
                    }
                }

                public sealed class TopiaForgeBadge : TopiaForgeWidget
                {
                    internal TopiaForgeBadge(TopiaForgeContainer parent, string text) : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Badge"))
                    {
                        var width = TextLayout.WidthOf(text, TopiaForgeTokens.CaptionSize) + 18f;
                        var layout = EnsureLayoutElement();
                        layout.minWidth = width;
                        layout.preferredWidth = width;
                        this.FixedHeight(22f);
                    }

                    public TopiaForgeBadge PlainText() => this;
                }

                public sealed class TopiaForgeToggle : TopiaForgeWidget
                {
                    internal TopiaForgeToggle(TopiaForgeContainer parent, string label) : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Toggle"))
                    {
                        var width = TextLayout.WidthOf(label, TopiaForgeTokens.BodySize) + 36f;
                        var layout = EnsureLayoutElement();
                        layout.minWidth = width;
                        layout.preferredWidth = width;
                        this.FixedHeight(TopiaForgeTokens.ControlSmHeight);
                    }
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
                    public TopiaForgeImage Sprite(Sprite sprite, bool sliced = false) { Image.sprite = sprite; return this; }
                    public void SetColor(Color color) => Image.color = color;
                }

                public sealed class TopiaForgeScrollView : TopiaForgeWidget
                {
                    internal TopiaForgeScrollView(TopiaForgeContainer parent, TopiaForgeGap contentGap, TopiaForgeGap contentPadding)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Scroll"))
                    {
                        Go.AddComponent<ScrollRect>();
                        var viewport = new GameObject("Viewport", typeof(RectTransform));
                        viewport.transform.SetParent(Go.transform, false);
                        TopiaForgeAnchors.Stretch((RectTransform)viewport.transform, 0f, 0f, TopiaForgeTokens.ScrollGutter, 0f);
                        var content = new GameObject("Content", typeof(RectTransform));
                        content.transform.SetParent(viewport.transform, false);
                        var rect = (RectTransform)content.transform;
                        rect.anchorMin = new Vector2(0f, 1f);
                        rect.anchorMax = new Vector2(1f, 1f);
                        rect.pivot = new Vector2(0.5f, 1f);
                        rect.offsetMin = Vector2.zero;
                        rect.offsetMax = Vector2.zero;
                        TopiaForgeLayout.ApplyColumn(content, contentGap, contentPadding);
                        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                        Content = new TopiaForgeContainer(parent.Host, parent.Scheme, content);
                    }

                    public TopiaForgeContainer Content { get; }
                    public void ScrollToTop() { }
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

                internal static class TopiaForgeFonts
                {
                    internal const string ResolvedTier = "headless";
                    internal static bool UseFauxBold => false;
                    internal static bool UseFauxDisplay => false;
                    internal static readonly TMPro.TMP_FontAsset Font = new();
                    internal static TMPro.TMP_FontAsset For(TopiaForgeTextStyle style) => Font;
                    internal static TMPro.TMP_FontAsset ForThemeRole(string role, TopiaForgeTextStyle style) => Font;
                }
                internal static class TopiaForgeTmp
                {
                    internal static TMPro.TextMeshProUGUI Create(GameObject go)
                    {
                        go.AddComponent<TextLayout>();
                        var text = go.AddComponent<TMPro.TextMeshProUGUI>();
                        text.raycastTarget = false;
                        return text;
                    }
                }

                internal static class TopiaForgeInput
                {
                    internal const bool LegacyAvailable = false;
                    /// <summary>Whether Back (Escape or B) is held: a scenario presses it, as a player would.</summary>
                    internal static bool BackDown;
                    internal static bool BackHeld() => BackDown;
                    internal static bool BackPressedThisFrame() => false;
                }

                internal static class TopiaForgeInputOwnership
                {
                    /// <summary>The EventSystem's selection, which a button's Focus sets.</summary>
                    internal static GameObject? Selected;
                    internal static bool IsLiveRoot(object root) => root is GameObject go && go && go.activeInHierarchy;
                    internal static bool HoldsSelection(object root) => root is GameObject go && go && Selected is { } selected && selected
                        && selected.activeInHierarchy && selected.transform.IsChildOf(go.transform);
                }

                internal static class TopiaForgeUi { internal static void OnHostDisposed(UiHost host) { } }

                internal static class TopiaForgeHotkeys
                {
                    internal static object Register(string id, TopiaForgeKey key, Action action) => new object();
                    internal static void Unregister(object key) { }
                }

                internal static class TopiaForgeIntent { internal static IDisposable? PlayerAction(string? owner) => null; }

                internal static class TopiaForgeMotion
                {
                    internal static void WindowIn(TopiaForgeWidget window) { }
                    internal static void ModalIn(TopiaForgeContainer dialog) { }
                    internal static void ModalOut(TopiaForgeContainer dialog, Action finished) => finished();
                }

                internal static class TopiaForgeTween { internal static void Cancel(TopiaForgeWidget widget) { } }
                internal static class TopiaForgeToasts { internal static void Show(string text, TopiaForgeTone tone) { } }
                internal static class TopiaForgeFocus { internal static void Release(GameObject root) { } }

                internal static class TopiaForgeSprites
                {
                    private static readonly Dictionary<TopiaForgeRadius, Sprite> Fills = new();
                    private static readonly Dictionary<(TopiaForgeRadius, float), Sprite> Rings = new();
                    internal static Sprite Fill(TopiaForgeRadius radius)
                    {
                        if (!Fills.TryGetValue(radius, out var sprite)) Fills.Add(radius, sprite = new() { Radius = (int)radius });
                        return sprite;
                    }
                    internal static Sprite Ring(TopiaForgeRadius radius, float width)
                    {
                        if (!Rings.TryGetValue((radius, width), out var sprite)) Rings.Add((radius, width), sprite = new() { Radius = (int)radius, Thickness = width });
                        return sprite;
                    }
                }
            }
            """;
    }
}
