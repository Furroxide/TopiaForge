namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        /// <summary>
        /// A small layout solver for the stand-ins, written from Unity's documented auto-layout behaviour; no Unity source.
        /// It models what the kit uses: layout elements and their priorities, vertical and horizontal layout groups with child
        /// control, forced expansion, padding, spacing and alignment, and content size fitters, solved as Unity rebuilds a
        /// layout: sizes measured from the children up, then set from the parents down, widths before heights.
        /// It does not model grid layout groups, child scale, reversed arrangement, rotation, aspect ratio fitters, masks and
        /// scrolling (a scroll view's content is laid out at its full height), pixel snapping, or the canvas scaler (the screen
        /// is the reference resolution at scale 1). Images report no size, where Unity's report their sprite's, and text has no
        /// font: the label stand-in has a fixed advance per character, wraps by width, and has a line 1.25 times its font size.
        /// Unity rebuilds only what is dirty and skips subtrees with no layout component; this solves the whole tree once per
        /// axis, as if every layout root were rebuilt once, from the top down.
        /// </summary>
        private const string Layout = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using UnityEngine;

            namespace UnityEngine.UI
            {
                public interface ILayoutElement
                {
                    float minWidth { get; }
                    float preferredWidth { get; }
                    float flexibleWidth { get; }
                    float minHeight { get; }
                    float preferredHeight { get; }
                    float flexibleHeight { get; }
                    int layoutPriority { get; }
                    void CalculateLayoutInputHorizontal();
                    void CalculateLayoutInputVertical();
                }

                public interface ILayoutController
                {
                    void SetLayoutHorizontal();
                    void SetLayoutVertical();
                }

                public interface ILayoutSelfController : ILayoutController { }
                public interface ILayoutGroup : ILayoutController { }

                public sealed class LayoutElement : Behaviour, ILayoutElement
                {
                    public bool ignoreLayout;
                    public float minWidth = -1f, minHeight = -1f, preferredWidth = -1f, preferredHeight = -1f;
                    public float flexibleWidth = -1f, flexibleHeight = -1f;
                    public int layoutPriority = 1;
                    float ILayoutElement.minWidth => minWidth;
                    float ILayoutElement.preferredWidth => preferredWidth;
                    float ILayoutElement.flexibleWidth => flexibleWidth;
                    float ILayoutElement.minHeight => minHeight;
                    float ILayoutElement.preferredHeight => preferredHeight;
                    float ILayoutElement.flexibleHeight => flexibleHeight;
                    int ILayoutElement.layoutPriority => layoutPriority;
                    public void CalculateLayoutInputHorizontal() { }
                    public void CalculateLayoutInputVertical() { }
                }

                public sealed class RectOffset
                {
                    public RectOffset() { }
                    public RectOffset(int left, int right, int top, int bottom) { this.left = left; this.right = right; this.top = top; this.bottom = bottom; }
                    public int left, right, top, bottom;
                    public int horizontal => left + right;
                    public int vertical => top + bottom;
                }

                public sealed class ContentSizeFitter : Behaviour, ILayoutSelfController
                {
                    public enum FitMode { Unconstrained, MinSize, PreferredSize }
                    public FitMode horizontalFit, verticalFit;
                    public void SetLayoutHorizontal() => Fit(0, horizontalFit);
                    public void SetLayoutVertical() => Fit(1, verticalFit);

                    private void Fit(int axis, FitMode mode)
                    {
                        if (mode == FitMode.Unconstrained) return;
                        var rect = (RectTransform)transform;
                        rect.SetSize(axis, mode == FitMode.MinSize ? LayoutUtility.GetMinSize(rect, axis) : LayoutUtility.GetPreferredSize(rect, axis));
                    }
                }

                public abstract class LayoutGroup : Behaviour, ILayoutElement, ILayoutGroup
                {
                    protected readonly List<RectTransform> rectChildren = new();
                    private readonly float[] lowest = new float[2], wanted = new float[2], spare = new float[2];
                    public RectOffset padding = new();
                    public TextAnchor childAlignment;
                    public bool NeedsLayout;

                    public float minWidth => lowest[0];
                    public float preferredWidth => wanted[0];
                    public float flexibleWidth => spare[0];
                    public float minHeight => lowest[1];
                    public float preferredHeight => wanted[1];
                    public float flexibleHeight => spare[1];
                    public int layoutPriority => 0;

                    /// <summary>The children it lays out: active, and not ignoring layout.</summary>
                    public virtual void CalculateLayoutInputHorizontal()
                    {
                        rectChildren.Clear();
                        for (var index = 0; index < transform.childCount; index++)
                        {
                            if (transform.GetChild(index) is RectTransform child && child.gameObject.activeSelf
                                && child.gameObject.GetComponent<LayoutElement>() is not { ignoreLayout: true }) rectChildren.Add(child);
                        }
                    }

                    public abstract void CalculateLayoutInputVertical();
                    public abstract void SetLayoutHorizontal();
                    public abstract void SetLayoutVertical();
                    protected virtual void OnRectTransformDimensionsChange() { }
                    protected void SetDirty() => NeedsLayout = true;

                    protected void SetLayoutInputForAxis(float min, float preferred, float flexible, int axis)
                    {
                        lowest[axis] = min;
                        wanted[axis] = preferred;
                        spare[axis] = flexible;
                    }

                    protected float TotalMin(int axis) => lowest[axis];
                    protected float TotalPreferred(int axis) => wanted[axis];
                    protected float TotalFlexible(int axis) => spare[axis];
                    protected float Padding(int axis) => axis == 0 ? padding.horizontal : padding.vertical;
                    protected float Alignment(int axis) => axis == 0 ? (int)childAlignment % 3 * 0.5f : (int)childAlignment / 3 * 0.5f;
                    protected float Size(int axis) => axis == 0 ? ((RectTransform)transform).Bounds().Width : ((RectTransform)transform).Bounds().Height;

                    /// <summary>Where content needing <paramref name="needed"/> starts, after the padding, by the alignment.</summary>
                    protected float StartOffset(int axis, float needed)
                    {
                        var surplus = Size(axis) - needed - Padding(axis);
                        return (axis == 0 ? padding.left : padding.top) + surplus * Alignment(axis);
                    }

                    /// <summary>Places a child from the top left corner along an axis, as a layout group drives it.</summary>
                    protected static void Place(RectTransform child, int axis, float position, float? size)
                    {
                        child.anchorMin = new Vector2(0f, 1f);
                        child.anchorMax = new Vector2(0f, 1f);
                        var span = size ?? (axis == 0 ? child.sizeDelta.x : child.sizeDelta.y);
                        if (size.HasValue) child.SetSize(axis, span);
                        child.anchoredPosition = axis == 0
                            ? new Vector2(position + span * child.pivot.x, child.anchoredPosition.y)
                            : new Vector2(child.anchoredPosition.x, -position - span * (1f - child.pivot.y));
                    }
                }

                public abstract class HorizontalOrVerticalLayoutGroup : LayoutGroup
                {
                    public float spacing;
                    public bool childForceExpandWidth = true, childForceExpandHeight = true, childControlWidth = true, childControlHeight = true;

                    private bool Controls(int axis) => axis == 0 ? childControlWidth : childControlHeight;
                    private bool Expands(int axis) => axis == 0 ? childForceExpandWidth : childForceExpandHeight;

                    /// <summary>A child's sizes on an axis: its own when the group controls that size, and at least 1 flexible when it expands it.</summary>
                    private (float Min, float Preferred, float Flexible) ChildSizes(RectTransform child, int axis)
                    {
                        var current = axis == 0 ? child.sizeDelta.x : child.sizeDelta.y;
                        var sizes = Controls(axis)
                            ? (LayoutUtility.GetMinSize(child, axis), LayoutUtility.GetPreferredSize(child, axis), LayoutUtility.GetFlexibleSize(child, axis))
                            : (current, current, 0f);
                        return Expands(axis) ? (sizes.Item1, sizes.Item2, Math.Max(sizes.Item3, 1f)) : sizes;
                    }

                    /// <summary>Along the group's direction sizes add up with the spacing; across it the largest child, padding included, wins.</summary>
                    protected void Measure(int axis, bool vertical)
                    {
                        var across = vertical == (axis == 0);
                        var min = Padding(axis);
                        var preferred = Padding(axis);
                        var flexible = 0f;
                        foreach (var child in rectChildren)
                        {
                            var sizes = ChildSizes(child, axis);
                            if (across)
                            {
                                min = Math.Max(min, sizes.Min + Padding(axis));
                                preferred = Math.Max(preferred, sizes.Preferred + Padding(axis));
                                flexible = Math.Max(flexible, sizes.Flexible);
                            }
                            else
                            {
                                min += sizes.Min;
                                preferred += sizes.Preferred;
                                flexible += sizes.Flexible;
                            }
                        }

                        if (!across && rectChildren.Count > 1)
                        {
                            min += spacing * (rectChildren.Count - 1);
                            preferred += spacing * (rectChildren.Count - 1);
                        }

                        SetLayoutInputForAxis(min, Math.Max(min, preferred), flexible, axis);
                    }

                    /// <summary>Held between two bounds, the lower winning when they cross, as Unity's clamp does.</summary>
                    private static float Clamp(float value, float low, float high) => value < low ? low : value > high ? high : value;

                    /// <summary>
                    /// Across the group's direction a child gets the inner size, held between its minimum and, unless it is flexible,
                    /// its preferred size. Along it, children share the size between minimum and preferred, then any surplus by
                    /// their flexible sizes; with no flexible child the run is placed by the alignment.
                    /// </summary>
                    protected void Arrange(int axis, bool vertical)
                    {
                        var across = vertical == (axis == 0);
                        var size = Size(axis);
                        if (across)
                        {
                            var inner = size - Padding(axis);
                            foreach (var child in rectChildren)
                            {
                                var sizes = ChildSizes(child, axis);
                                var needed = Clamp(inner, sizes.Min, sizes.Flexible > 0f ? size : sizes.Preferred);
                                var start = StartOffset(axis, needed);
                                if (Controls(axis)) Place(child, axis, start, needed);
                                else Place(child, axis, start + (needed - (axis == 0 ? child.sizeDelta.x : child.sizeDelta.y)) * Alignment(axis), null);
                            }

                            return;
                        }

                        var position = axis == 0 ? (float)padding.left : padding.top;
                        var perFlexible = 0f;
                        var surplus = size - TotalPreferred(axis);
                        if (surplus > 0f)
                        {
                            if (TotalFlexible(axis) == 0f) position = StartOffset(axis, TotalPreferred(axis) - Padding(axis));
                            else perFlexible = surplus / TotalFlexible(axis);
                        }

                        var between = TotalMin(axis) == TotalPreferred(axis)
                            ? 0f
                            : Math.Clamp((size - TotalMin(axis)) / (TotalPreferred(axis) - TotalMin(axis)), 0f, 1f);
                        foreach (var child in rectChildren)
                        {
                            var sizes = ChildSizes(child, axis);
                            var span = sizes.Min + (sizes.Preferred - sizes.Min) * between + sizes.Flexible * perFlexible;
                            if (Controls(axis)) Place(child, axis, position, span);
                            else Place(child, axis, position + (span - (axis == 0 ? child.sizeDelta.x : child.sizeDelta.y)) * Alignment(axis), null);
                            position += span + spacing;
                        }
                    }
                }

                public class VerticalLayoutGroup : HorizontalOrVerticalLayoutGroup
                {
                    public override void CalculateLayoutInputHorizontal()
                    {
                        base.CalculateLayoutInputHorizontal();
                        Measure(0, vertical: true);
                    }

                    public override void CalculateLayoutInputVertical() => Measure(1, vertical: true);
                    public override void SetLayoutHorizontal() => Arrange(0, vertical: true);
                    public override void SetLayoutVertical() => Arrange(1, vertical: true);
                }

                public class HorizontalLayoutGroup : HorizontalOrVerticalLayoutGroup
                {
                    public override void CalculateLayoutInputHorizontal()
                    {
                        base.CalculateLayoutInputHorizontal();
                        Measure(0, vertical: false);
                    }

                    public override void CalculateLayoutInputVertical() => Measure(1, vertical: false);
                    public override void SetLayoutHorizontal() => Arrange(0, vertical: false);
                    public override void SetLayoutVertical() => Arrange(1, vertical: false);
                }

                /// <summary>Not solved: its fields only, for the kit's grid factory.</summary>
                public sealed class GridLayoutGroup : Behaviour
                {
                    public RectOffset padding = new();
                    public Vector2 cellSize;
                    public Vector2 spacing;
                }

                public static class LayoutUtility
                {
                    public static float GetMinSize(RectTransform rect, int axis) => Property(rect, element => axis == 0 ? element.minWidth : element.minHeight);

                    public static float GetPreferredSize(RectTransform rect, int axis) =>
                        Math.Max(GetMinSize(rect, axis), Property(rect, element => axis == 0 ? element.preferredWidth : element.preferredHeight));

                    public static float GetFlexibleSize(RectTransform rect, int axis) =>
                        Property(rect, element => axis == 0 ? element.flexibleWidth : element.flexibleHeight);

                    public static float GetPreferredHeight(RectTransform rect) => GetPreferredSize(rect, 1);

                    /// <summary>
                    /// Among the values the element's components set (zero or more), the highest priority wins, a tie the larger;
                    /// none gives 0. An inactive object's components are not active and enabled, so it reports nothing.
                    /// </summary>
                    private static float Property(RectTransform rect, Func<ILayoutElement, float> read)
                    {
                        var found = 0f;
                        if (!rect.gameObject.activeInHierarchy) return found;
                        var priority = int.MinValue;
                        foreach (var element in rect.gameObject.Enabled<ILayoutElement>())
                        {
                            var value = read(element);
                            if (value < 0f || element.layoutPriority < priority) continue;
                            found = element.layoutPriority > priority ? value : Math.Max(found, value);
                            priority = element.layoutPriority;
                        }

                        return found;
                    }
                }

                /// <summary>Lays out a tree as Unity's layout rebuild does: measure up, then arrange down, widths before heights.</summary>
                public static class LayoutPass
                {
                    public static void Solve(GameObject root)
                    {
                        foreach (var horizontal in new[] { true, false })
                        {
                            Measure(root.transform, horizontal);
                            Arrange(root.transform, horizontal);
                        }
                    }

                    private static void Measure(Transform at, bool horizontal)
                    {
                        if (!at.gameObject.activeSelf) return;
                        for (var index = 0; index < at.childCount; index++) Measure(at.GetChild(index), horizontal);
                        foreach (var element in at.gameObject.Enabled<ILayoutElement>())
                        {
                            if (horizontal) element.CalculateLayoutInputHorizontal();
                            else element.CalculateLayoutInputVertical();
                        }
                    }

                    private static void Arrange(Transform at, bool horizontal)
                    {
                        if (!at.gameObject.activeSelf) return;
                        var controllers = at.gameObject.Enabled<ILayoutController>().ToList();
                        foreach (var controller in controllers.Where(item => item is ILayoutSelfController).Concat(controllers.Where(item => item is not ILayoutSelfController)))
                        {
                            if (horizontal) controller.SetLayoutHorizontal();
                            else controller.SetLayoutVertical();
                        }

                        for (var index = 0; index < at.childCount; index++) Arrange(at.GetChild(index), horizontal);
                    }
                }
            }
            """;
    }
}
