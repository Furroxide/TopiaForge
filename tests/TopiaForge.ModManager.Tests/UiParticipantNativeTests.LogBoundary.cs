namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        private const string LogBoundary = """"
            using System;
            using TopiaForge.Mods;
            using UnityEngine;
            using UnityEngine.EventSystems;
            using UnityEngine.UI;

            namespace UnityEngine
            {
                public partial class Component
                {
                    public T GetComponent<T>() where T : Component => gameObject.TryGet<T>()!;
                }

                public sealed partial class GameObject
                {
                    public GameObject(string name, Type _) : this(name) { }

                    public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
                    {
                        var matches = new System.Collections.Generic.List<T>();
                        Collect(this);
                        return matches.ToArray();

                        void Collect(GameObject go)
                        {
                            if (!includeInactive && !go.activeSelf) return;
                            foreach (var component in go.components)
                                if (component is T match) matches.Add(match);
                            foreach (var child in go.transform.Children) Collect(child);
                        }
                    }

                    internal T? TryGet<T>() where T : Component
                    {
                        foreach (var component in components)
                            if (component is T matched) return matched;
                        return null;
                    }
                }

                public readonly partial record struct Color
                {
                    public static Color clear => default;
                }

                public class MonoBehaviour : Component { }
                public static class Canvas { public static void ForceUpdateCanvases() { } }
            }

            namespace UnityEngine.EventSystems
            {
                public class BaseEventData
                {
                    public bool used { get; private set; }
                    public void Use() => used = true;
                }

                public enum MoveDirection { Left, Up, Right, Down, None }
                public sealed class AxisEventData : BaseEventData { public MoveDirection moveDir; }
                public interface ISelectHandler { void OnSelect(BaseEventData data); }
                public interface IDeselectHandler { void OnDeselect(BaseEventData data); }
            }

            namespace UnityEngine.UI
            {
                public partial class Image { public enum Type { Sliced } public Type type; }
                public sealed class RectMask2D : Component { }
                public sealed class LayoutElement : Component { public bool ignoreLayout; }
                public sealed class VerticalLayoutGroup : Component { public bool enabled = true; }

                public sealed class ContentSizeFitter : Component
                {
                    public enum FitMode { PreferredSize }
                    public FitMode verticalFit;
                    public bool enabled = true;
                }

                public struct Navigation
                {
                    public enum Mode { None, Automatic }
                    public Mode mode;
                }

                public class Selectable : MonoBehaviour
                {
                    public enum Transition { None }
                    public Graphic targetGraphic = null!;
                    public Navigation navigation = new Navigation { mode = Navigation.Mode.Automatic };
                    public Transition transition;
                    public bool interactable = true;
                    internal int BaseMoves { get; private set; }
                    public bool IsInteractable() => interactable;
                    public virtual void OnMove(AxisEventData eventData) => BaseMoves++;
                }

                public sealed class Scrollbar : Selectable
                {
                    public enum Direction { BottomToTop }
                    public Direction direction;
                    public RectTransform handleRect = null!;
                }

                public sealed class ScrollRect : Component
                {
                    public enum MovementType { Clamped }
                    public enum ScrollbarVisibility { AutoHide }
                    public RectTransform viewport = null!, content = null!;
                    public bool horizontal, vertical, inertia = true;
                    public float scrollSensitivity, verticalNormalizedPosition;
                    public MovementType movementType;
                    public Scrollbar verticalScrollbar = null!;
                    public ScrollbarVisibility verticalScrollbarVisibility;
                    internal int MovementStops { get; private set; }
                    public void StopMovement() => MovementStops++;
                }
            }

            namespace TopiaForge.Mods.UnityUi
            {
                public enum TopiaForgeGap { None = 0, Xs = 4, Sm = 8 }
                public enum TopiaForgeRadius { Bar = 6, Control = 18 }

                internal static class TopiaForgeInputOwnership
                {
                    internal static bool SharedKeysReachTheGame { get; set; }
                    internal static float TakenX { get; set; }
                    internal static float TakenY { get; set; }
                    internal static void Direction(out float x, out float y) { x = TakenX; y = TakenY; }
                }

                public partial class TopiaForgeWidget
                {
                    protected TopiaForgeResolvedTheme Theme => ResolvedTheme;
                }

                public class TopiaForgeContainer : TopiaForgeWidget
                {
                    public TopiaForgeContainer(UiHost host, TopiaForgeScheme scheme, GameObject go) : base(host, scheme, go) { }
                    internal TopiaForgeContainer CreateChild(string name) => new TopiaForgeContainer(Host, Scheme, CreateChildGameObject(name));
                    internal TopiaForgeScrollView Scroll(TopiaForgeGap gap, TopiaForgeGap padding) => new TopiaForgeScrollView(this, gap, padding);
                }

                public sealed partial class TopiaForgeResolvedTheme
                {
                    internal Color Tint => ColorOf(Descriptor.SelectScheme(Scheme == TopiaForgeScheme.Hud, HighContrast)
                        .ResolveForeground(UiTone.Primary, UiPaintRole.Surface));
                    internal Color SurfaceSunken => ColorOf(Descriptor.SelectScheme(Scheme == TopiaForgeScheme.Hud, HighContrast)
                        .GetPair(UiPaintRole.Sunken).Fill);
                    internal Color FocusOn(UiPaintRole role) => BoundaryOn(role);
                }

                internal static partial class TopiaForgeTokens
                {
                    internal const float BodySize = 20f, ScrollGutter = 12f;
                    internal static float SizeOf(TopiaForgeTextStyle style) => style == TopiaForgeTextStyle.Label ? LabelSize : BodySize;
                }

                internal static partial class TopiaForgeSprites
                {
                    internal static Sprite Fill(TopiaForgeRadius radius) => new Sprite(UiGlyph.Info);
                    internal static Sprite Ring(TopiaForgeRadius radius, float stroke) => new Sprite(UiGlyph.Info);
                }

                internal static class TopiaForgeLayout
                {
                    internal static void ApplyColumn(GameObject go, TopiaForgeGap gap, TopiaForgeGap padding) =>
                        go.AddComponent<VerticalLayoutGroup>();
                }

                internal static class WidgetExtensions
                {
                    internal static T Free<T>(this T widget) where T : TopiaForgeWidget => widget;
                    internal static T Flex<T>(this T widget, float width, float height) where T : TopiaForgeWidget => widget;
                }
            }
            """";
    }
}
