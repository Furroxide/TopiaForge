using UnityEngine;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>
    /// A widget that hosts children and exposes the authoring factories, so consumer
    /// code reads top-down: create a container, then col.Label(...), row.Button(...).
    /// </summary>
    public class TopiaForgeContainer : TopiaForgeWidget
    {
        /// <summary>Creates a container.</summary>
        public TopiaForgeContainer(UiHost host, TopiaForgeScheme scheme, GameObject go)
            : base(host, scheme, go)
        {
        }

        // ---- structure ----

        /// <summary>Vertical stack with token gap/padding.</summary>
        public TopiaForgeContainer Column(TopiaForgeGap gap = TopiaForgeGap.Sm, TopiaForgeGap padding = TopiaForgeGap.None, bool expandChildWidth = true)
        {
            var child = CreateChild("Column");
            TopiaForgeLayout.ApplyColumn(child.Go, gap, padding, expandChildWidth);
            return child;
        }

        /// <summary>Horizontal row with token gap/padding.</summary>
        public TopiaForgeContainer Row(TopiaForgeGap gap = TopiaForgeGap.Sm, TopiaForgeGap padding = TopiaForgeGap.None, bool expandChildWidth = false)
        {
            var child = CreateChild("Row");
            TopiaForgeLayout.ApplyRow(child.Go, gap, padding, expandChildWidth);
            return child;
        }

        /// <summary>No layout management — children place themselves (HUD free rects).</summary>
        public TopiaForgeContainer Stack(string name = "Stack")
        {
            var child = CreateChild(name);
            TopiaForgeAnchors.Stretch(child.Rect);
            return child;
        }

        /// <summary>Fixed-cell grid.</summary>
        public TopiaForgeContainer Grid(float cellWidth, float cellHeight, TopiaForgeGap gap = TopiaForgeGap.Sm, TopiaForgeGap padding = TopiaForgeGap.None)
        {
            var child = CreateChild("Grid");
            TopiaForgeLayout.ApplyGrid(child.Go, cellWidth, cellHeight, gap, padding);
            return child;
        }

        /// <summary>Flexible empty space inside a Row/Column.</summary>
        public TopiaForgeWidget Spacer(float flex = 1f)
        {
            var child = CreateChild("Spacer");
            return child.Flex(flex, flex);
        }

        // ---- widgets ----

        /// <summary>Adds a fixed square containing one centered, plain-text Heading glyph with no hit target.</summary>
        /// <param name="letter">One literal ASCII letter, digit or question mark; its case is preserved.</param>
        /// <param name="size">Finite square size in logical UI points, at least 36. The heading uses half this size.</param>
        /// <param name="tile">Opaque tile color with finite RGB channels from zero to one.</param>
        /// <param name="ink">Opaque glyph color with finite RGB channels from zero to one.</param>
        /// <returns>A fixed-content widget with the usual placement and visibility controls.</returns>
        /// <remarks>High contrast and inadequate color pairs use accessible scheme paint. Theme changes reapply paint and typography.</remarks>
        /// <exception cref="System.ArgumentNullException"><paramref name="letter"/> is null.</exception>
        /// <exception cref="System.ArgumentException"><paramref name="letter"/> is not one supported glyph.</exception>
        /// <exception cref="System.ArgumentOutOfRangeException">The size or either color is invalid.</exception>
        public TopiaForgeWidget Monogram(string letter, float size, TopiaForgeRgba tile, TopiaForgeRgba ink) =>
            TopiaForgeMonogram.Create(this, letter, size, tile, ink);

        /// <summary>Creates and adds a label child element.</summary>
        public TopiaForgeLabel Label(string text, TopiaForgeTextStyle style = TopiaForgeTextStyle.Body)
        {
            return new TopiaForgeLabel(this, text, style);
        }

        /// <summary>Creates and adds a label child element.</summary>
        public TopiaForgeLabel Label(TopiaForgeTextStyle style)
        {
            return new TopiaForgeLabel(this, string.Empty, style);
        }

        /// <summary>Creates and adds a button child element.</summary>
        public TopiaForgeButton Button(string text, System.Action onClick, TopiaForgeButtonStyle style = TopiaForgeButtonStyle.Filled)
        {
            return new TopiaForgeButton(this, text, onClick, style);
        }

        /// <summary>Creates and adds a button containing a semantic icon.</summary>
        public TopiaForgeButton IconButton(TopiaForgeIcon icon, System.Action onClick, TopiaForgeButtonStyle style = TopiaForgeButtonStyle.Ghost)
        {
            return new TopiaForgeButton(this, icon, onClick, style);
        }

        /// <summary>Creates and adds a panel child element.</summary>
        public TopiaForgePanel Panel(TopiaForgePanelStyle style = TopiaForgePanelStyle.Plain)
        {
            return new TopiaForgePanel(this, style);
        }

        /// <summary>Free-placed raw image (reticles, vignettes, flashes). Not layout-managed.</summary>
        public TopiaForgeImage FreeImage(string name = "Image")
        {
            return new TopiaForgeImage(this, name, free: true);
        }

        /// <summary>Layout-managed raw image.</summary>
        public TopiaForgeImage Image(string name = "Image")
        {
            return new TopiaForgeImage(this, name, free: false);
        }

        /// <summary>1px brand divider line.</summary>
        public TopiaForgeImage Divider()
        {
            var divider = new TopiaForgeImage(this, "Divider", free: false);
            divider.FixedHeight(TopiaForgeTokens.BorderHairline);
            divider.SetColor(Theme.Tint);
            return divider;
        }

        /// <summary>Toggles this UI element between open and closed.</summary>
        public TopiaForgeToggle Toggle(string label, bool value, System.Action<bool> onChanged)
        {
            return new TopiaForgeToggle(this, label, value, onChanged, asCheckbox: false);
        }

        /// <summary>Creates and adds a checkbox child element.</summary>
        public TopiaForgeToggle Checkbox(string label, bool value, System.Action<bool> onChanged)
        {
            return new TopiaForgeToggle(this, label, value, onChanged, asCheckbox: true);
        }

        /// <summary>Creates and adds a slider child element.</summary>
        public TopiaForgeSlider Slider(string label, float min, float max, float value, System.Action<float> onChanged)
        {
            return new TopiaForgeSlider(this, label, min, max, value, onChanged);
        }

        /// <summary>Creates and adds a tabs child element.</summary>
        public TopiaForgeTabs Tabs(params string[] labels)
        {
            return new TopiaForgeTabs(this, labels, navRail: false);
        }

        /// <summary>Creates and adds a nav rail child element.</summary>
        public TopiaForgeTabs NavRail(params string[] labels)
        {
            return new TopiaForgeTabs(this, labels, navRail: true);
        }

        /// <summary>Creates and adds a text input child element.</summary>
        public TopiaForgeInputField Input(string placeholder, string value, System.Action<string> onChanged)
        {
            return new TopiaForgeInputField(this, placeholder, value, onChanged);
        }

        /// <summary>Creates and adds a search input child element.</summary>
        public TopiaForgeInputField SearchInput(string placeholder, System.Action<string> onChanged)
        {
            return new TopiaForgeInputField(this, placeholder, string.Empty, onChanged).Search();
        }

        /// <summary>Creates and adds a badge child element.</summary>
        public TopiaForgeBadge Badge(string text, TopiaForgeTone tone = TopiaForgeTone.Neutral)
        {
            return new TopiaForgeBadge(this, text, tone);
        }

        /// <summary>Creates and adds a scroll child element.</summary>
        public TopiaForgeScrollView Scroll(TopiaForgeGap contentGap = TopiaForgeGap.Sm, TopiaForgeGap contentPadding = TopiaForgeGap.None)
        {
            return new TopiaForgeScrollView(this, contentGap, contentPadding);
        }

        /// <summary>Creates and adds a section header child element.</summary>
        public TopiaForgeSectionHeader SectionHeader(string title)
        {
            return new TopiaForgeSectionHeader(this, title);
        }

        /// <summary>Creates and adds a key value row child element.</summary>
        public TopiaForgeKeyValueRow KeyValueRow(string key, string value)
        {
            return new TopiaForgeKeyValueRow(this, key, value);
        }

        /// <summary>Creates and adds a list row child element.</summary>
        public TopiaForgeListRow ListRow()
        {
            return new TopiaForgeListRow(this);
        }

        /// <summary>Creates and adds a progress bar child element.</summary>
        public TopiaForgeProgressBar ProgressBar()
        {
            return new TopiaForgeProgressBar(this, "Progress");
        }

        /// <summary>Creates and adds a stat bar child element.</summary>
        public TopiaForgeStatBar StatBar(string title)
        {
            return new TopiaForgeStatBar(this, title);
        }

        /// <summary>Creates and adds a pip row child element.</summary>
        public TopiaForgePipRow PipRow()
        {
            return new TopiaForgePipRow(this);
        }

        /// <summary>Creates and adds a keybind child element.</summary>
        public TopiaForgeKeybindField Keybind(string label, TopiaForgeKey value, System.Action<TopiaForgeKey> onChanged)
        {
            return new TopiaForgeKeybindField(this, label, value, onChanged);
        }

        /// <summary>Creates and adds a dropdown child element.</summary>
        public TopiaForgeDropdown Dropdown(System.Collections.Generic.IReadOnlyList<string> options, int selected, System.Action<int> onChanged)
        {
            return new TopiaForgeDropdown(this, options, selected, onChanged);
        }

        /// <summary>
        /// Clickable preview card (thumbnail + caption + optional badge) for grids and
        /// galleries. See TopiaForgeCard for the grid-pooling SetActive caveat.
        /// </summary>
        public TopiaForgeCard Card(string title, System.Action onClick)
        {
            return new TopiaForgeCard(this, title, onClick);
        }

        /// <summary>Creates and adds a virtualized list view.</summary>
        public TopiaForgeListView<T> ListView<T>(float rowHeight = TopiaForgeTokens.ListRowHeight)
        {
            return new TopiaForgeListView<T>(this, rowHeight);
        }

        /// <summary>Creates and adds a bounded, pooled node-graph canvas.</summary>
        public TopiaForgeGraphCanvas GraphCanvas(TopiaForge.Mods.UiGraphCanvas graph)
        {
            return new TopiaForgeGraphCanvas(this, graph);
        }

        /// <summary>Creates and adds a sortable, virtualized table with the given columns.</summary>
        public TopiaForgeTableView<T> TableView<T>(System.Collections.Generic.IReadOnlyList<TopiaForgeTableColumn<T>> columns, float rowHeight = TopiaForgeTokens.ListRowHeight)
        {
            return new TopiaForgeTableView<T>(this, columns, rowHeight);
        }

        /// <summary>Creates and adds a connection-quality glyph (0-4 bars or unknown).</summary>
        public TopiaForgeSignalBars SignalBars()
        {
            return new TopiaForgeSignalBars(this);
        }

        /// <summary>Creates and adds a horizontal phase stepper.</summary>
        public TopiaForgePhaseStepper PhaseStepper(params string[] labels)
        {
            return new TopiaForgePhaseStepper(this, labels, verticalRail: false);
        }

        /// <summary>Creates and adds a vertical phase stepper.</summary>
        public TopiaForgePhaseStepper VerticalPhaseStepper(params string[] labels)
        {
            return new TopiaForgePhaseStepper(this, labels, verticalRail: true);
        }

        /// <summary>Creates and adds a bounded chat log that fades while closed.</summary>
        public TopiaForgeChatLog ChatLog(int capacity = TopiaForgeChatLogModel.DefaultCapacity, int maxLineChars = TopiaForgeChatLogModel.DefaultMaxLineChars)
        {
            return new TopiaForgeChatLog(this, capacity, maxLineChars);
        }

        /// <summary>Creates and adds a talking glyph (idle, talking, muted, muted by host, mic busy, no mic).</summary>
        public TopiaForgeTalkIndicator TalkIndicator(float size = 20f)
        {
            return new TopiaForgeTalkIndicator(this, size);
        }

        /// <summary>Creates and adds a microphone input level meter.</summary>
        public TopiaForgeLevelMeter LevelMeter()
        {
            return new TopiaForgeLevelMeter(this);
        }

        internal TopiaForgeContainer CreateChild(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(Go.transform, false);
            return new TopiaForgeContainer(Host, Scheme, go);
        }

        internal GameObject CreateChildGameObject(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(Go.transform, false);
            return go;
        }
    }
}
