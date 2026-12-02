using System;
using System.Collections.Generic;
using System.Linq;
using TopiaForge.ModManager;
using TopiaForge.Mods;

// A layout boundary for the exact controls the imperative Gallery report constructs.
// It uses kit reference typography and theme colors. TMP glyph extents, pointer dispatch,
// and native window paint and scrolling are verified at the visual gate.
namespace TopiaForge.Mods.UnityUi
{
    internal enum TopiaForgeScheme { Paper, Hud }
    internal enum TopiaForgeButtonStyle { Outline, Filled }
    internal enum ElementKind { Column, Row, Stack, Scroll, Section, Label, Button, Image }

    internal sealed class TopiaForgeTheme
    {
        internal static bool HighContrast { get; set; }
    }

    internal sealed class UiHost
    {
        internal UiHost(bool high) => AccessibilityProfile = new(highContrast: high);

        internal UiAccessibilityPreferences AccessibilityProfile { get; }
        internal TopiaForgeWindow? Report { get; private set; }

        internal TopiaForgeWindow Window(string id, string title, float width, float height, TopiaForgeScheme scheme, bool persistent) =>
            Report = new TopiaForgeWindow(id, title, width, height, scheme);
    }

    internal sealed class TopiaForgeWindow
    {
        internal TopiaForgeWindow(string id, string title, float width, float height, TopiaForgeScheme scheme)
        {
            Id = id;
            Title = title;
            Width = width;
            Height = height;
            Scheme = scheme;
        }

        internal string Id { get; }
        internal string Title { get; }
        internal float Width { get; }
        internal float Height { get; }
        internal TopiaForgeScheme Scheme { get; }
        internal TopiaForgeContainer Content { get; } =
            new(ElementKind.Column, gap: TopiaForgeGap.Md, padding: TopiaForgeGap.Lg);
        internal bool IsOpen { get; private set; }
        internal void Show() => IsOpen = true;
        internal void Close() => IsOpen = false;
    }

    internal class TopiaForgeContainer
    {
        internal TopiaForgeContainer(ElementKind kind, string label = "",
            TopiaForgeGap gap = TopiaForgeGap.None, TopiaForgeGap padding = TopiaForgeGap.None)
        {
            Kind = kind;
            Caption = label;
            Gap = (float)gap;
            Padding = (float)padding;
        }

        internal ElementKind Kind { get; }
        internal string Caption { get; }
        internal float Gap { get; }
        internal float Padding { get; }
        internal List<TopiaForgeContainer> Children { get; } = new();
        internal float? Width { get; private set; }
        internal float? Height { get; private set; }
        internal TopiaForgeTextStyle TextStyle { get; private set; }
        internal TopiaForgeButtonStyle ButtonStyle { get; private set; }
        internal Action? Activate { get; private set; }
        internal bool Wrapping { get; private set; } = true;

        internal TopiaForgeContainer Row(TopiaForgeGap gap) => Add(new TopiaForgeContainer(ElementKind.Row, gap: gap));
        internal TopiaForgeContainer Stack(string name) => Add(new TopiaForgeContainer(ElementKind.Stack, name));
        internal TopiaForgeScrollView Scroll(TopiaForgeGap gap, TopiaForgeGap padding) => Add(new TopiaForgeScrollView(gap, padding));
        internal TopiaForgeImage FreeImage(string name) => Add(new TopiaForgeImage(name));

        internal TopiaForgeContainer SectionHeader(string text) =>
            Add(new TopiaForgeContainer(ElementKind.Section, text) { TextStyle = TopiaForgeTextStyle.Heading });

        internal TopiaForgeContainer Label(string text, TopiaForgeTextStyle style) =>
            Add(new TopiaForgeContainer(ElementKind.Label, text) { TextStyle = style });

        internal TopiaForgeContainer Button(string text, Action action, TopiaForgeButtonStyle style) =>
            Add(new TopiaForgeContainer(ElementKind.Button, text)
            {
                Activate = action,
                ButtonStyle = style,
                TextStyle = TopiaForgeTextStyle.Label,
            });

        internal TopiaForgeContainer FixedWidth(float width)
        {
            Width = width;
            return this;
        }

        internal TopiaForgeContainer Fixed(float width, float height)
        {
            Height = height;
            return FixedWidth(width);
        }

        internal void NoWrap() => Wrapping = false;

        protected T Add<T>(T widget) where T : TopiaForgeContainer
        {
            Children.Add(widget);
            return widget;
        }
    }

    internal sealed class TopiaForgeScrollView : TopiaForgeContainer
    {
        internal TopiaForgeScrollView(TopiaForgeGap gap, TopiaForgeGap padding) : base(ElementKind.Scroll)
        {
            Content = Add(new TopiaForgeContainer(ElementKind.Column, gap: gap, padding: padding));
        }

        internal TopiaForgeContainer Content { get; }
        internal float VerticalFlex { get; private set; }
        internal void Flex(float horizontal, float vertical) => VerticalFlex = vertical;
    }

    internal sealed class TopiaForgeImage : TopiaForgeContainer
    {
        internal TopiaForgeImage(string name) : base(ElementKind.Image, name) { }

        internal object? Go { get; } = new();
        internal ImagePaint Image { get; } = new();
        internal UiCaptureRect Rectangle { get; private set; }
        internal void SetRect(float left, float top, float width, float height) => Rectangle = new(left, top, width, height);

        internal sealed class ImagePaint
        {
            internal UnityEngine.Color? AppliedColor { get; private set; }
            internal UnityEngine.Color color { set => AppliedColor = value; }
        }
    }
}

namespace UnityEngine
{
    internal record struct Color(byte R, byte G, byte B, byte A);
    internal record struct Color32(byte R, byte G, byte B, byte A)
    {
        public static implicit operator Color(Color32 value) => new(value.R, value.G, value.B, value.A);
    }
}
