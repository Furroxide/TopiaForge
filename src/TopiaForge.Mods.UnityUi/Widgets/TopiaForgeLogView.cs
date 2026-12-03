using System;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Owns the bounded row pool and viewport of a declarative log.</summary>
    internal sealed partial class TopiaForgeLogView : TopiaForgeContainer, ITopiaForgeThemeAware
    {
        private const float FramePadding = (float)TopiaForgeGap.Sm;
        private const float MinimumHitSize = 40f;

        private readonly bool hud;
        private readonly TopiaForgeContainer rows;
        private readonly TopiaForgeScrollView? scroll;
        private readonly ScrollRect? scrollRect;
        private readonly TopiaForgeLogInput? input;
        private readonly TopiaForgeRoundedImage shadow;
        private readonly TopiaForgeRoundedImage fill;
        private readonly TopiaForgeRoundedImage edge;
        private readonly TextMeshProUGUI labelProbe;
        private readonly TextMeshProUGUI bodyProbe;
        private UiPaintRole backdrop;
        private Metrics? measured;
        private Metrics? applied;
        private RowView[] pool = Array.Empty<RowView>();
        private float appliedWidth;
        private float appliedHeight;
        private int firstPainted = -1;
        private int paintedCount;

        internal TopiaForgeLogView(TopiaForgeContainer parent, UiLog content, bool hud, UiPaintRole backdrop = UiPaintRole.Surface)
            : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Log"))
        {
            Content = content;
            this.hud = hud;
            this.backdrop = backdrop;
            TopiaForgeAnchors.Stretch(Rect);
            shadow = Plate("Log shadow");
            fill = Plate("Log fill");
            edge = Plate("Log boundary");

            if (hud)
            {
                rows = CreateChild("Log rows");
            }
            else
            {
                scroll = Scroll(TopiaForgeGap.None, TopiaForgeGap.None).Free();
                scrollRect = scroll.Go.GetComponent<ScrollRect>();
                scrollRect.inertia = false;
                rows = scroll.Content;
                rows.Go.GetComponent<VerticalLayoutGroup>().enabled = false;
                rows.Go.GetComponent<ContentSizeFitter>().enabled = false;

                var scrollbar = scrollRect.verticalScrollbar;
                var navigation = scrollbar.navigation;
                navigation.mode = Navigation.Mode.None;
                scrollbar.navigation = navigation;
                input = scroll.Go.AddComponent<TopiaForgeLogInput>();
                input.Initialize(this, scrollRect.viewport.GetComponent<Image>());
                TopiaForgeControlFocus.Install(this, input);
            }

            var probe = CreateChild("Log metrics");
            probe.SetShown(false);
            labelProbe = Label(probe, "Label");
            bodyProbe = Label(probe, "Body");
        }

        internal UiLog Content { get; }

        internal double RowOffset => scrollRect == null || applied == null
            ? UiLogScroll.NewestOffset(Content)
            : UiLogScroll.Clamp(Content, (double)rows.Rect.anchoredPosition.y / applied.RowHeight);

        internal float HorizontalOffset => scrollRect is { horizontal: true }
            ? Math.Clamp(-rows.Rect.anchoredPosition.x, 0f, HorizontalExtent) : 0f;

        private float ViewportWidth => appliedWidth - 2f * FramePadding - (hud ? 0f : TopiaForgeTokens.ScrollGutter);
        private float HorizontalExtent => Math.Max(0f, (applied?.FullLineWidth ?? 0f) - ViewportWidth);

        internal UiLayoutExtent Measure(float availableWidth)
        {
            var metrics = GetMetrics();
            var width = Math.Max(metrics.MinimumWidth, Math.Min(metrics.Size.Width, availableWidth));
            return new UiLayoutExtent(width, metrics.Size.Height);
        }

        internal UiLayoutDecoration Decoration(float width, float height)
        {
            var theme = ResolvedTheme;
            return UiLayoutDecoration.ResolveComponent(theme.Descriptor ?? UiThemePackParser.Default, UiThemeTarget.Log,
                new UiLayoutExtent(width, height), theme.HighContrast);
        }

        internal void SetBackdrop(UiPaintRole role)
        {
            if (backdrop == role) return;
            backdrop = role;
            if (applied != null) edge.color = applied.Theme.BoundaryOn(role);
        }

        internal bool Apply(float width, float height, TopiaForgeLogView? previous = null)
        {
            var metrics = GetMetrics();
            if (!float.IsFinite(width) || !float.IsFinite(height) || width < metrics.MinimumWidth || height < metrics.Size.Height)
                return false;
            if (ReferenceEquals(applied, metrics) && appliedWidth == width && appliedHeight == height)
                return true;

            var prior = applied == null ? previous : this;
            var offset = UiLogScroll.Replace(prior?.Content, Content, prior?.RowOffset ?? 0d, hud);
            var horizontal = prior?.HorizontalOffset ?? 0f;
            applied = metrics;
            appliedWidth = width;
            appliedHeight = height;
            ApplyFrame(width, height, metrics);
            EnsurePool();
            firstPainted = -1;
            PositionRows(offset, horizontal);
            return true;
        }

        internal void SetRowOffset(double rowOffset)
        {
            if (scrollRect == null || applied == null) return;
            PositionRows(UiLogScroll.Clamp(Content, rowOffset), HorizontalOffset);
        }

        internal bool MoveRows(int direction)
        {
            if (scrollRect == null || applied == null) return false;
            var offset = RowOffset;
            var next = UiLogScroll.Clamp(Content, offset + direction);
            // Native offsets are floats. At a clamped edge the conversion back into rows can leave a fraction of a pixel.
            if (Math.Abs(next - offset) * applied.RowHeight < .01d) return false;
            PositionRows(next, HorizontalOffset);
            return true;
        }

        internal bool MoveColumns(int direction)
        {
            if (scrollRect is not { horizontal: true }) return false;
            var offset = HorizontalOffset;
            var next = Math.Clamp(offset + direction * (ViewportWidth * .8f), 0f, HorizontalExtent);
            if (Math.Abs(next - offset) < .01f) return false;
            rows.Rect.anchoredPosition = new Vector2(-next, rows.Rect.anchoredPosition.y);
            return true;
        }

        internal void UpdateViewport()
        {
            if (applied != null) PaintVisible(RowOffset);
        }

        void ITopiaForgeThemeAware.ApplyTheme(TopiaForgeResolvedTheme theme)
        {
            if (applied != null) Apply(appliedWidth, appliedHeight);
        }

        private void EnsurePool()
        {
            if (pool.Length != 0) return;
            var capacity = Math.Min(Content.Entries.Count, Content.VisibleRows + (hud ? 0 : 1));
            if (capacity == 0) return;
            pool = new RowView[capacity];
            for (var index = 0; index < capacity; index++) pool[index] = new RowView(rows);
        }

        private void PositionRows(double offset, float horizontal)
        {
            if (scrollRect != null)
            {
                var position = new Vector2(-Math.Clamp(horizontal, 0f, HorizontalExtent), (float)(offset * applied!.RowHeight));
                if (rows.Rect.anchoredPosition != position) rows.Rect.anchoredPosition = position;
            }
            PaintVisible(RowOffset);
        }

        private void PaintVisible(double offset)
        {
            var (first, count) = UiLogScroll.Visible(Content, offset, hud);
            if (firstPainted == first && paintedCount == count) return;

            var metrics = applied!;
            var viewport = ViewportWidth;
            var visibleEnd = first + count;
            var firstSlot = pool.Length == 0 ? 0 : first % pool.Length;
            for (var slot = 0; slot < pool.Length; slot++)
            {
                var visual = first + (slot - firstSlot + pool.Length) % pool.Length;
                if (visual >= visibleEnd)
                {
                    pool[slot].Root.SetShown(false);
                    continue;
                }

                var author = UiLogScroll.EntryIndex(Content, visual);
                var y = (hud ? visual - first : visual) * metrics.RowHeight;
                var row = metrics.Row(author);
                var width = hud ? viewport : Math.Max(viewport, row.FixedWidth(metrics.SwatchSize) + row.Columns(metrics.TimeWidth).Total);
                pool[slot].Paint(author, y, width, row, Content.Entries[author], metrics, hud);
            }

            firstPainted = first;
            paintedCount = count;
        }

        private void ApplyFrame(float width, float height, Metrics metrics)
        {
            var theme = metrics.Theme;
            var decoration = Decoration(width, height);
            fill.color = ColorOf(metrics.Scheme.GetPair(UiPaintRole.Surface).Fill);
            fill.SetShape((float)decoration.CornerRadius);
            edge.color = theme.BoundaryOn(backdrop);
            edge.enabled = decoration.BorderWidth > 0d;
            edge.SetShape((float)decoration.CornerRadius, (float)decoration.BorderWidth);
            shadow.color = theme.Shadow;
            shadow.enabled = decoration.ShadowX != 0d || decoration.ShadowY != 0d;
            shadow.SetShape((float)decoration.CornerRadius);
            shadow.rectTransform.anchoredPosition = new Vector2((float)decoration.ShadowX, (float)-decoration.ShadowY);

            if (scroll == null)
            {
                TopiaForgeAnchors.Stretch(rows.Rect, FramePadding, FramePadding, FramePadding, FramePadding);
                return;
            }

            var apertureHeight = (float)metrics.Size.Height - 2f * FramePadding;
            TopiaForgeAnchors.Stretch(scroll.Rect, FramePadding, FramePadding, FramePadding, height - FramePadding - apertureHeight);
            TopiaForgeAnchors.Place(rows.Rect, 0f, 0f, Math.Max(ViewportWidth, metrics.FullLineWidth),
                Math.Max(apertureHeight, Content.Entries.Count * metrics.RowHeight));
            scrollRect!.horizontal = HorizontalExtent > .01f;
            scrollRect.StopMovement();
            input!.interactable = scrollRect.horizontal || Content.Entries.Count > Content.VisibleRows;
        }

        private TopiaForgeRoundedImage Plate(string name)
        {
            var image = CreateChildGameObject(name).AddComponent<TopiaForgeRoundedImage>();
            image.raycastTarget = false;
            TopiaForgeAnchors.Stretch(image.rectTransform);
            return image;
        }
    }
}
