using System;
using System.Collections.Generic;
using System.Linq;
using TopiaForge.ModManager;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

internal sealed class IdentityReportCapture
{
    private readonly UiThemeDescriptor descriptor = UiThemePackParser.Default;
    private readonly UiThemeScheme colors;
    private readonly float screenScale;
    private readonly bool high;
    private readonly UiCaptureRect viewport;
    private readonly UiCaptureRect frame;
    private readonly UiCaptureRect content;
    private readonly UiCaptureRect scrollClip;
    private readonly TopiaForgeContainer controls;
    private readonly TopiaForgeContainer body;
    private readonly TopiaForgeWindow window;
    private readonly float bodyHeight;

    internal IdentityReportCapture(TopiaForgeWindow window, int width, int height, int uiScale, bool high)
    {
        this.window = window;
        this.high = high;
        colors = descriptor.SelectScheme(window.Scheme == TopiaForgeScheme.Hud, high);
        screenScale = (float)Math.Sqrt(width / 1920d * (height / 1080d)) * uiScale;
        viewport = new UiCaptureRect(0, 0, width / screenScale, height / screenScale);
        var size = TopiaForgeWindowMath.ClampSize(window.Width, window.Height, viewport.Width, viewport.Height,
            TopiaForgeWindowMath.MinWidth, TopiaForgeWindowMath.MinHeight);
        frame = new UiCaptureRect((viewport.Width - size.Width) / 2f, (viewport.Height - size.Height) / 2f, size.Width, size.Height);
        var padding = window.Content.Padding;
        content = frame.Inset(padding, TopiaForgeTokens.TitleBarHeight + padding, padding, padding);
        controls = window.Content.Children[0];
        var scroll = (TopiaForgeScrollView)window.Content.Children[1];
        var top = Measure(controls).Height + window.Content.Gap;
        body = scroll.Content;
        bodyHeight = Measure(body).Height;
        var scrollHeight = scroll.VerticalFlex > 0f ? content.Height - top : Math.Min(content.Height - top, bodyHeight);
        scrollClip = new UiCaptureRect(content.X, content.Y + top, content.Width - TopiaForgeTokens.ScrollGutter, scrollHeight);
    }

    internal IEnumerable<UiTreeCapture> Read()
    {
        var maxOffset = Math.Max(0, bodyHeight - scrollClip.Height);
        var step = Math.Max(1f, scrollClip.Height * 0.72f);
        for (var offset = 0f; ; offset = Math.Min(offset + step, maxOffset))
        {
            yield return Snapshot(offset);
            if (offset >= maxOffset) yield break;
        }
    }

    private UiTreeCapture Snapshot(float offset)
    {
        var nodes = new List<UiCapturedNode>();
        var titleBar = new UiCaptureRect(frame.X, frame.Y, frame.Width, TopiaForgeTokens.TitleBarHeight);
        var bar = colors.GetPair(UiPaintRole.Raised);
        var surface = colors.GetPair(UiPaintRole.Surface);
        var border = colors.ResolveBoundary(UiPaintRole.Surface);
        AddPlain("/window", "Window", window.Id, "", frame, viewport, null, surface.Fill);
        AddPlain("/window/border", "WindowBoundary", "", "", frame, viewport, border, surface.Fill, UiCaptureNodeFlags.BoundaryMark);
        Add("/window/title", "Title", window.Title, Text(titleBar.Inset(16f, 0, TopiaForgeTokens.ControlHeight + 8f, 0),
            window.Title, TopiaForgeTextStyle.Heading, wrap: false), titleBar, bar.On, bar.Fill, UiCaptureNodeFlags.RequiresLabel);
        var close = new UiCaptureRect(titleBar.Right - TopiaForgeTokens.ControlHeight,
            titleBar.Y + (titleBar.Height - TopiaForgeTokens.ControlHeight) / 2f,
            TopiaForgeTokens.ControlHeight, TopiaForgeTokens.ControlHeight);
        AddPlain("/window/close", "CloseButton", "Close", "", close, titleBar,
            colors.ResolveForeground(UiTone.Primary, UiPaintRole.Raised), bar.Fill,
            UiCaptureNodeFlags.HitTarget | UiCaptureNodeFlags.SemanticMark | UiCaptureNodeFlags.RequiresLabel);
        Paint(controls, "/window/controls", new UiCaptureRect(content.X, content.Y, content.Width, Measure(controls).Height), content, false);
        AddPlain("/window/scroll", "ScrollViewport", "", "", scrollClip, content, null, surface.Fill);
        Paint(body, "/window/scroll/body", new UiCaptureRect(scrollClip.X, scrollClip.Y - offset, scrollClip.Width, bodyHeight),
            scrollClip, true);
        return new UiTreeCapture(nodes, high, TopiaForgeTokens.ControlHeight * screenScale);

        void Paint(TopiaForgeContainer element, string path, UiCaptureRect within, UiCaptureRect clip, bool scrolling)
        {
            var textFlags = UiCaptureNodeFlags.RequiresLabel;
            switch (element.Kind)
            {
                case ElementKind.Section:
                case ElementKind.Label:
                    Add(path, element.Kind.ToString(), element.Caption,
                        Text(within, element.Caption, element.TextStyle, element.Wrapping), clip, surface.On, surface.Fill,
                        textFlags, scrolling);
                    return;
                case ElementKind.Button:
                    var outline = element.ButtonStyle == TopiaForgeButtonStyle.Outline;
                    var paint = outline ? surface : colors.GetPair(UiPaintRole.Primary);
                    AddPlain(path, "Button", element.Caption, "", within, clip, outline ? border : null, paint.Fill,
                        textFlags | UiCaptureNodeFlags.HitTarget | (outline ? UiCaptureNodeFlags.BoundaryMark : UiCaptureNodeFlags.None));
                    Add(path + "/label", "ButtonLabel", element.Caption,
                        Text(within.Inset(14, 4, 14, 4), element.Caption, element.TextStyle, wrap: false),
                        clip, paint.On, paint.Fill, textFlags);
                    return;
                case ElementKind.Image:
                    var image = (TopiaForgeImage)element;
                    var rect = image.Rectangle;
                    var bounds = new UiCaptureRect(within.X + rect.X, within.Y + rect.Y, rect.Width, rect.Height);
                    var isBoundary = image.Caption == "Swatch boundary";
                    var appliedColor = image.Image.AppliedColor;
                    if (image.Caption == "Compared color" && appliedColor is not { A: byte.MaxValue })
                        throw new InvalidOperationException(window.Id + " paints a non-opaque compared color at " + path + ".");
                    var fill = appliedColor is { } color ? new UiThemeColor(color.R, color.G, color.B) : surface.On;
                    var flags = UiCaptureNodeFlags.Decorative;
                    if (isBoundary) flags |= UiCaptureNodeFlags.BoundaryMark;
                    if (!within.Contains(bounds) || bounds.Width <= 0 || bounds.Height <= 0)
                        flags |= UiCaptureNodeFlags.InvalidLayout;
                    AddPlain(path, "Image", image.Caption, "", bounds, clip, isBoundary ? fill : null,
                        isBoundary ? surface.Fill : fill, flags, scrolling);
                    return;
            }

            var available = within.Inset(element.Padding, element.Padding, element.Padding, element.Padding);
            var x = available.X;
            var y = available.Y;
            for (var index = 0; index < element.Children.Count; index++)
            {
                var child = element.Children[index];
                var size = Measure(child);
                var childBounds = element.Kind switch
                {
                    ElementKind.Row => new UiCaptureRect(x, available.Y + (available.Height - size.Height) / 2f, size.Width, size.Height),
                    ElementKind.Column => new UiCaptureRect(available.X, y, available.Width, size.Height),
                    _ => available,
                };
                Paint(child, path + "/" + index, childBounds, clip, scrolling);
                if (element.Kind == ElementKind.Row) x += size.Width + element.Gap;
                if (element.Kind == ElementKind.Column) y += size.Height + element.Gap;
            }
        }

        void Add(string path, string kind, string semantic, (string Text, UiCaptureRect Bounds, float Size, bool Truncated) text,
            UiCaptureRect clip, UiThemeColor ink, UiThemeColor fill, UiCaptureNodeFlags flags, bool scrolling = false)
        {
            if (text.Truncated) flags |= UiCaptureNodeFlags.LayoutDiagnostic;
            AddNode(path, kind, semantic, text.Text, text.Bounds, clip, ink, fill, flags, scrolling, text.Size, text.Truncated);
        }

        void AddPlain(string path, string kind, string semantic, string text, UiCaptureRect bounds, UiCaptureRect clip,
            UiThemeColor? ink, UiThemeColor? fill, UiCaptureNodeFlags flags = UiCaptureNodeFlags.None, bool scrolling = false) =>
            AddNode(path, kind, semantic, text, bounds, clip, ink, fill, flags, scrolling, 0f, false);

        void AddNode(string path, string kind, string semantic, string text, UiCaptureRect bounds, UiCaptureRect clip,
            UiThemeColor? ink, UiThemeColor? fill, UiCaptureNodeFlags flags, bool scrolling, float textSize, bool truncated)
        {
            // Only the vertical viewport may hide reachable content. A bad horizontal fit still fails while off-screen.
            if (scrolling && !truncated && bounds.X >= clip.X - 0.001f && bounds.Right <= clip.Right + 0.001f)
                flags |= UiCaptureNodeFlags.ScrollableClip;
            var pixels = new UiCaptureRect(bounds.X * screenScale, bounds.Y * screenScale,
                bounds.Width * screenScale, bounds.Height * screenScale);
            nodes.Add(new UiCapturedNode(path, null, kind, pixels,
                new UiCaptureNodeContent(text, semantic, textSize * screenScale, textSize * screenScale, flags),
                new UiCaptureNodePaint(ink, fill), descriptor.Id, usedFallback: false,
                isRendered: clip.Overlaps(bounds), clipped: truncated || !clip.Contains(bounds), occluded: false));
        }
    }

    private (string Text, UiCaptureRect Bounds, float Size, bool Truncated) Text(UiCaptureRect within, string text,
        TopiaForgeTextStyle style, bool wrap)
    {
        var (display, preferred, height) = Typography(text, style);
        // Width is measured before truncation. Report labels intentionally use fixed columns.
        var wrapped = wrap && preferred > within.Width;
        var needed = wrapped ? MathF.Ceiling(preferred / Math.Max(within.Width, 1f)) * height : height;
        return (display, new UiCaptureRect(within.X, within.Y, Math.Min(preferred, within.Width), needed), height,
            (!wrap && preferred > within.Width + 0.001f) || needed > within.Height + 0.001f);
    }

    private (float Width, float Height) Measure(TopiaForgeContainer element)
    {
        var width = 0f;
        var height = 0f;
        switch (element.Kind)
        {
            case ElementKind.Label:
            case ElementKind.Section:
            case ElementKind.Button:
                (_, width, height) = Typography(element.Caption, element.TextStyle);
                if (element.Kind == ElementKind.Section) height = TopiaForgeTokens.HeadingSize + 12f;
                if (element.Kind == ElementKind.Button)
                {
                    width += 28f;
                    height = TopiaForgeTokens.ControlHeight;
                }
                break;
            case ElementKind.Row:
            case ElementKind.Column:
                var children = element.Children.Select(Measure).ToArray();
                if (children.Length == 0) break;
                var spacing = element.Gap * (children.Length - 1);
                width = element.Kind == ElementKind.Row ? children.Sum(item => item.Width) + spacing : children.Max(item => item.Width);
                height = element.Kind == ElementKind.Row ? children.Max(item => item.Height) : children.Sum(item => item.Height) + spacing;
                break;
        }

        return (element.Width ?? width + element.Padding * 2f, element.Height ?? height + element.Padding * 2f);
    }

    private (string Text, float Width, float Height) Typography(string text, TopiaForgeTextStyle style)
    {
        var role = descriptor.GetText(style switch
        {
            TopiaForgeTextStyle.Heading => UiTextStyle.Heading,
            TopiaForgeTextStyle.Mono => UiTextStyle.Mono,
            _ => UiTextStyle.Label,
        });
        var display = role.IsUppercase ? text.ToUpperInvariant() : text;
        // The same reference advances as FakeUiTreeCapture.Measure, in unscaled kit units.
        var advances = display.Sum(character => role.TrackingEm + (style == TopiaForgeTextStyle.Mono ? 0.6f
            : character is 'i' or 'l' or 'I' || char.IsWhiteSpace(character) ? 0.32f
            : char.IsUpper(character) ? 0.65f : 0.55f));
        return (display, advances * role.ReferenceSize, role.ReferenceSize);
    }
}
