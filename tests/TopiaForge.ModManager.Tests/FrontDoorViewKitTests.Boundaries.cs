namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        /// <summary>
        /// Unity as the kit meets it. Destroy takes effect at the end of the frame, as Unity's does: until a scenario ends the
        /// frame, the object stays, active and parented, and layouts still count it. Then it and its children are destroyed,
        /// compare equal to null, and leave their parent. Components are found and added as Unity finds and adds them, and a
        /// RectTransform keeps Unity's geometry: anchors, pivot, anchored position and size delta, with the offsets derived
        /// from them as Unity defines them. A RectTransform made by script starts 100 by 100 and records whether anything gave
        /// it a size. A canvas with no parent fills the screen, which a scenario sizes, in the units its CanvasScaler gives it:
        /// Scale With Screen Size, the width and height matched in log space as Unity documents it. Forcing the canvases to
        /// update solves every live canvas's layout. The cursor is two fields a kit lease writes. The layout components and
        /// their solver are in Layout.
        /// </summary>
        private const string Boundaries = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Runtime.CompilerServices;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TMPro
            {
                [Flags] public enum FontStyles { Normal = 0, Bold = 1, UpperCase = 2 }
                public enum TextWrappingModes { Normal, NoWrap }
                public enum TextOverflowModes { Overflow, Ellipsis }
                public enum TextAlignmentOptions { Left, Center, Right, TopLeft }
                public partial class TMP_Text : Graphic
                {
                    public float fontSize { get => gameObject.GetComponent<TopiaForge.Mods.UnityUi.TextLayout>().FontSize;
                        set => gameObject.GetComponent<TopiaForge.Mods.UnityUi.TextLayout>().FontSize = value; }
                    public string text { get => gameObject.GetComponent<TopiaForge.Mods.UnityUi.TextLayout>().Text;
                        set => gameObject.GetComponent<TopiaForge.Mods.UnityUi.TextLayout>().Text = value; }
                    public bool enableAutoSizing, richText = true, parseCtrlCharacters = true;
                    public TMP_FontAsset? font;
                    public FontStyles fontStyle;
                    public float characterSpacing;
                    public TextWrappingModes textWrappingMode;
                    public TextOverflowModes overflowMode;
                    public TextAlignmentOptions alignment;
                    public void ForceMeshUpdate() { UpdateMesh(); }
                    partial void UpdateMesh();
                    public Vector2 GetPreferredValues(string value, float width, float height) => new(width,
                        gameObject.GetComponent<TopiaForge.Mods.UnityUi.TextLayout>().preferredHeight);
                }
                public sealed class TextMeshProUGUI : TMP_Text { }
            }

            namespace UnityEngine
            {
                public partial record struct Color(float r, float g, float b, float a)
                {
                    public static Color clear => default;
                    public static Color white => new(1, 1, 1, 1);
                }

                public readonly partial record struct Color32(byte r, byte g, byte b, byte a)
                {
                    public static explicit operator Color32(Color color) =>
                        new Color32(Channel(color.r), Channel(color.g), Channel(color.b), Channel(color.a));

                    private static byte Channel(float value) => (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
                }

                public readonly partial record struct Vector2(float x, float y)
                {
                    public static Vector2 zero => default;
                    public static Vector2 one => new(1, 1);
                }

                public readonly partial record struct Rect(float x, float y, float width, float height);
                public sealed class Sprite { public int Radius; public float Thickness; }
                public sealed class Texture2D : Object { }
                public enum RenderMode { ScreenSpaceOverlay }
                public enum CursorLockMode { None, Locked, Confined }

                /// <summary>The cursor a running world locks and hides, and a kit cursor lease frees.</summary>
                public static class Cursor
                {
                    public static CursorLockMode lockState;
                    public static bool visible = true;
                }
                public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }
                public static class Application { public static event Action? quitting; }

                public class Object
                {
                    private static readonly List<Object> Doomed = new();
                    private bool destroyed;

                    /// <summary>Marks the object for destruction at the end of the frame; until then nothing about it changes.</summary>
                    public static void Destroy(Object target)
                    {
                        if (!Doomed.Contains(target)) Doomed.Add(target);
                    }

                    /// <summary>The end of a frame: Unity destroys, and detaches, everything Destroy was called on during it.</summary>
                    internal static void EndOfFrame()
                    {
                        var due = Doomed.ToArray();
                        Doomed.Clear();
                        foreach (var target in due)
                            if (!target.Gone) target.Release();
                    }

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

                public partial class Behaviour : Component { public bool enabled = true; }
                public class MonoBehaviour : Behaviour { }

                public sealed partial class Canvas : Behaviour
                {
                    public RenderMode renderMode;
                    public int sortingOrder;

                    /// <summary>Lays out every live canvas now, as Unity's forced update runs the layout rebuilds it has queued.</summary>
                    public static void ForceUpdateCanvases()
                    {
                        GameObject.Made.RemoveAll(made => made.Gone);
                        foreach (var root in GameObject.Made.Where(made => made.transform is RectTransform { Parent: null }
                            && made.GetComponent<Canvas>() != null).ToList())
                            LayoutPass.Solve(root);
                    }
                }

                /// <summary>The screen, in pixels: 1920 by 1080 unless a scenario says otherwise.</summary>
                public static class Screen
                {
                    public static int width = 1920;
                    public static int height = 1080;
                }

                public sealed class CanvasGroup : Behaviour
                {
                    public float alpha = 1f;
                    public bool interactable = true;
                    public bool blocksRaycasts = true;
                }

                public partial class Transform : Component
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

                public sealed partial class RectTransform : Transform
                {
                    private Vector2 size = new(100f, 100f);
                    public Vector2 anchorMin = new(0.5f, 0.5f);
                    public Vector2 anchorMax = new(0.5f, 0.5f);
                    public Vector2 pivot = new(0.5f, 0.5f);
                    public Vector2 anchoredPosition;

                    public Vector2 sizeDelta { get => size; set { size = value; Sized = true; } }

                    /// <summary>The lower left corner from the lower left anchor: the anchored position less the pivot's share of the size delta.</summary>
                    public Vector2 offsetMin
                    {
                        get => new(anchoredPosition.x - size.x * pivot.x, anchoredPosition.y - size.y * pivot.y);
                        set
                        {
                            var upper = offsetMax;
                            size = new(upper.x - value.x, upper.y - value.y);
                            anchoredPosition = new(value.x + size.x * pivot.x, value.y + size.y * pivot.y);
                            Sized = true;
                        }
                    }

                    /// <summary>The upper right corner from the upper right anchor.</summary>
                    public Vector2 offsetMax
                    {
                        get => new(anchoredPosition.x + size.x * (1f - pivot.x), anchoredPosition.y + size.y * (1f - pivot.y));
                        set
                        {
                            var lower = offsetMin;
                            size = new(value.x - lower.x, value.y - lower.y);
                            anchoredPosition = new(lower.x + size.x * pivot.x, lower.y + size.y * pivot.y);
                            Sized = true;
                        }
                    }

                    /// <summary>The rect around its pivot, as Unity reports it.</summary>
                    public Rect rect
                    {
                        get
                        {
                            var bounds = Bounds();
                            return new Rect(-pivot.x * bounds.Width, -pivot.y * bounds.Height, bounds.Width, bounds.Height);
                        }
                    }

                    /// <summary>Whether anything gave the rect a size, directly or through its offsets.</summary>
                    internal bool Sized { get; private set; }

                    /// <summary>Left, top, width and height on the screen, measured from its top left.</summary>
                    internal (float Left, float Top, float Width, float Height) Bounds()
                    {
                        if (Parent is not RectTransform parent)
                        {
                            var scaler = gameObject.GetComponent<CanvasScaler>();
                            float screenWidth = Screen.width, screenHeight = Screen.height;
                            if (scaler == null || scaler.referenceResolution.x <= 0f || scaler.referenceResolution.y <= 0f)
                                return (0f, 0f, screenWidth, screenHeight);
                            var match = scaler.matchWidthOrHeight;
                            var scale = MathF.Pow(screenWidth / scaler.referenceResolution.x, 1f - match)
                                * MathF.Pow(screenHeight / scaler.referenceResolution.y, match);
                            return (0f, 0f, screenWidth / scale, screenHeight / scale);
                        }

                        var (left, top, width, height) = parent.Bounds();
                        var (lowX, lowY, highX, highY) = (width * anchorMin.x, height * anchorMin.y, width * anchorMax.x, height * anchorMax.y);
                        var (spanX, spanY) = (highX - lowX + size.x, highY - lowY + size.y);
                        var pivotX = lowX + (highX - lowX) * pivot.x + anchoredPosition.x;
                        var pivotY = lowY + (highY - lowY) * pivot.y + anchoredPosition.y;
                        var (minX, minY) = (pivotX - spanX * pivot.x, pivotY - spanY * pivot.y);
                        return (left + minX, top + height - (minY + spanY), spanX, spanY);
                    }

                    /// <summary>Gives the rect a size on one axis with its anchors as they are, as a size fitter or layout group does.</summary>
                    internal void SetSize(int axis, float value)
                    {
                        var parent = Parent as RectTransform;
                        var parentSize = parent == null ? 0f : axis == 0 ? parent.Bounds().Width : parent.Bounds().Height;
                        sizeDelta = axis == 0
                            ? new Vector2(value - parentSize * (anchorMax.x - anchorMin.x), size.y)
                            : new Vector2(size.x, value - parentSize * (anchorMax.y - anchorMin.y));
                    }
                }

                public sealed class GameObject : Object
                {
                    private readonly List<Component> components = new();

                    /// <summary>Every object made, so a forced update can find the canvases.</summary>
                    internal static readonly List<GameObject> Made = new();

                    public GameObject(string name, params Type[] types)
                    {
                        this.name = name;
                        transform = new RectTransform { gameObject = this };
                        foreach (var type in types.Where(type => !typeof(Transform).IsAssignableFrom(type)))
                        {
                            var component = (Component)Activator.CreateInstance(type, nonPublic: true)!;
                            component.gameObject = this;
                            components.Add(component);
                        }
                        Made.Add(this);
                    }

                    public string name;
                    public Transform transform { get; }
                    public bool activeSelf { get; private set; } = true;
                    public bool activeInHierarchy => activeSelf && (transform.Parent?.gameObject.activeInHierarchy ?? true);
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

                    /// <summary>Its components of a kind, leaving out disabled behaviours, as Unity's layout does.</summary>
                    internal IEnumerable<T> Enabled<T>() where T : class =>
                        components.Where(component => component is not Behaviour { enabled: false }).OfType<T>();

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
                public sealed partial class TMP_FontAsset
                {
                    public Face faceInfo = new(1f, 1f, 0f, 1f);
                    public readonly partial record struct Face(float pointSize, float ascentLine, float descentLine, float scale);
                }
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
                public sealed partial class ScrollRect : Behaviour { }

                public partial class Graphic : Behaviour
                {
                    public Color color = Color.white;
                    public bool raycastTarget = true;
                    public RectTransform rectTransform => (RectTransform)transform;
                }

                public sealed class RawImage : Graphic { public Texture2D? texture; }
                public sealed class Mask : MonoBehaviour { public bool showMaskGraphic; }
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
            """;
    }
}
