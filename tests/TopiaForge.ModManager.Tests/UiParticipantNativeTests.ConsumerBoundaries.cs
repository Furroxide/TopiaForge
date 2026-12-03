namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        private const string ConsumerBoundaries = """
            using System;
            using System.Collections.Generic;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;

            namespace UnityEngine
            {
                public partial class Transform : Component
                {
                    public bool TryGetComponent<T>(out T component) where T : Component => gameObject.TryGetComponent(out component);
                }

                public sealed partial class RectTransform
                {
                    public Rect rect => new Rect(0f, 0f, sizeDelta.x != 0f ? sizeDelta.x : (parent as RectTransform)?.rect.width ?? 0f,
                        sizeDelta.y != 0f ? sizeDelta.y : (parent as RectTransform)?.rect.height ?? 0f);
                }

                public sealed partial class GameObject
                {
                    internal TopiaForgeContainer Widget = null!;
                    public bool activeInHierarchy => activeSelf && (transform.parent?.gameObject.activeInHierarchy ?? true);
                    internal bool TryGetComponent<T>(out T component) where T : Component
                    {
                        foreach (var item in components)
                            if (item is T match) { component = match; return true; }
                        component = null!;
                        return false;
                    }
                }

                public sealed class CanvasGroup : Component { public float alpha = 1f; public bool enabled = true; }
            }

            namespace TopiaForge.Mods.UnityUi
            {
                public enum TopiaForgeGap { Xs = 4, Sm = 8 }
                public enum TopiaForgeTone { Primary }
                public enum TopiaForgeButtonStyle { Outline, Danger, Ghost }
                public enum TopiaForgeTalkState { Idle, Talking, Muted }

                internal static partial class TopiaForgeTokens { internal const float ControlHeight = 40f, ListRowHeight = 38f; }

                public sealed partial class UiHost
                {
                    internal int Clears { get; private set; }
                    public void Clear(TopiaForgeContainer container)
                    {
                        Clears++;
                        foreach (var child in container.Rect.Children) child.SetActive(false);
                        container.Rect.Children.Clear();
                    }
                }

                public partial class TopiaForgeContainer
                {
                    internal bool Visible { get; private set; } = true;
                    public void SetVisible(bool visible) => Visible = visible;
                    public TopiaForgeContainer Row(TopiaForgeGap gap) => Child("Row");
                    public TopiaForgeContainer Column(TopiaForgeGap gap) => Child("Column");
                    public TopiaForgeContainer Spacer() => Child("Spacer");
                    public void SectionHeader(string name) => Label(name, TopiaForgeTextStyle.Label);
                    public void Badge(string name, TopiaForgeTone tone) => Child(name);
                    public TopiaForgeLabel Label(string name, TopiaForgeTextStyle style) => new TopiaForgeLabel(this, name);
                    public TopiaForgeButton Button(string name, Action pressed, TopiaForgeButtonStyle style) =>
                        new TopiaForgeButton(this, name, pressed);
                    public TopiaForgeTalkIndicator TalkIndicator() => new TopiaForgeTalkIndicator(this);
                    public TopiaForgeSignalBars SignalBars() => new TopiaForgeSignalBars(this);
                    public TopiaForgeTableView<T> TableView<T>(IReadOnlyList<TopiaForgeTableColumn<T>> columns, float rowHeight) =>
                        new TopiaForgeTableView<T>(this, columns, rowHeight);

                    internal TopiaForgeContainer Child(string name) =>
                        new TopiaForgeContainer(Host, Scheme, CreateChildGameObject(name));
                }

                internal static class ConsumerLayout
                {
                    internal static T FixedHeight<T>(this T view, float height) where T : TopiaForgeContainer
                    {
                        view.Rect.sizeDelta = new Vector2(view.Rect.sizeDelta.x, height);
                        return view;
                    }

                    internal static T Flex<T>(this T view, float width, float height) where T : TopiaForgeContainer => view;
                }

                public sealed class TopiaForgeLabel : TopiaForgeContainer
                {
                    internal TopiaForgeLabel(TopiaForgeContainer parent, string text)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Label")) => Text = text;
                    internal string Text { get; private set; }
                    internal bool IsPlain { get; private set; }
                    public TopiaForgeLabel PlainText() { IsPlain = true; return this; }
                    public TopiaForgeLabel Ellipsis() => this;
                    public void SetText(string text) => Text = text;
                    public void SetText(string prefix, int value) => Text = prefix + value;
                }

                public sealed class TopiaForgeButton : TopiaForgeContainer
                {
                    private readonly Action pressed;
                    internal TopiaForgeButton(TopiaForgeContainer parent, string name, Action pressed)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject(name))
                    {
                        Text = name;
                        this.pressed = pressed;
                    }
                    internal string Text { get; private set; }
                    internal bool Enabled { get; private set; } = true;
                    public void SetEnabled(bool enabled) => Enabled = enabled;
                    public void SetText(string text) => Text = text;
                    internal void Press() { if (Enabled) pressed(); }
                }

                public sealed class TopiaForgeTalkIndicator : TopiaForgeContainer
                {
                    internal TopiaForgeTalkIndicator(TopiaForgeContainer parent)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Talk indicator")) { }
                    public void SetState(TopiaForgeTalkState state) { }
                }

                public sealed class TopiaForgeSignalBars : TopiaForgeContainer
                {
                    internal TopiaForgeSignalBars(TopiaForgeContainer parent)
                        : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Signal")) { }
                    internal int? Ping { get; private set; }
                    public TopiaForgeSignalBars ShowMilliseconds() => this;
                    public void SetPing(int value) => Ping = value;
                    public void SetUnknown() => Ping = null;
                }

                public sealed class TopiaForgeTableView<T>
                {
                    private readonly IReadOnlyList<TopiaForgeTableColumn<T>> columns;
                    private IReadOnlyList<T> items = Array.Empty<T>();
                    private readonly object[] cells;
                    private readonly CanvasGroup visibility;
                    private Func<T, string>? key;
                    private Action<int>? onSelected;
                    private string? selected;
                    private int shown;
                    internal static TopiaForgeTableView<T>? Latest { get; private set; }

                    internal TopiaForgeTableView(TopiaForgeContainer parent, IReadOnlyList<TopiaForgeTableColumn<T>> columns, float rowHeight)
                    {
                        Latest = this;
                        RowHeight = rowHeight;
                        this.columns = columns;
                        var row = parent.Child("Table row").FixedHeight(rowHeight - 2f * (int)TopiaForgeGap.Sm);
                        visibility = row.Go.AddComponent<CanvasGroup>();
                        var cell = row.Child("Name");
                        cell.Rect.sizeDelta = new Vector2(260f, 0f);
                        NameCell = cell;
                        cells = new object[columns.Count];
                        for (var index = 0; index < columns.Count; index++)
                            cells[index] = columns[index].CreateCell(index == 0 ? cell : row.Child(columns[index].Header));
                    }

                    internal float RowHeight { get; }
                    internal TopiaForgeContainer NameCell { get; }
                    internal IReadOnlyList<TopiaForgeTableColumn<T>> Columns => columns;
                    internal int Replacements { get; private set; }
                    internal T? SelectedItem { get; private set; }
                    internal TWidget Cell<TWidget>(int index) where TWidget : class => (TWidget)cells[index];
                    public TopiaForgeTableView<T> Keyed(Func<T, string> selector) { key = selector; return this; }
                    public TopiaForgeTableView<T> EmptyText(string text) => this;
                    public void OnSelected(Action<int> handler) => onSelected = handler;

                    public void SetItems(IReadOnlyList<T> value)
                    {
                        Replacements++;
                        items = value;
                        for (var index = 0; index < value.Count; index++)
                        {
                            if (selected == null || key?.Invoke(value[index]) != selected) continue;
                            SelectedItem = value[index];
                            break;
                        }
                        if (value.Count != 0) Show(Math.Min(shown, value.Count - 1));
                        else Hide();
                    }

                    internal void Show(int index)
                    {
                        shown = index;
                        visibility.alpha = 1f;
                        for (var column = 0; column < columns.Count; column++)
                            columns[column].BindCell(cells[column], items[index]);
                    }

                    internal void Hide() => visibility.alpha = 0f;

                    internal void Select(int sourceIndex)
                    {
                        SelectedItem = items[sourceIndex];
                        selected = key?.Invoke(items[sourceIndex]);
                        onSelected?.Invoke(sourceIndex);
                    }
                }
            }

            namespace TopiaForge.ModManager.Sessions
            {
                internal interface IMultiplayerSubView { void Tick(); }

                internal static class MultiplayerViewKit
                {
                    internal static TopiaForgeLabel Note(TopiaForgeContainer parent, string text) =>
                        parent.Label(text, TopiaForgeTextStyle.Caption).PlainText();
                }
            }
            """;
    }
}
