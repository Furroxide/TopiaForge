using System;

namespace TopiaForge.Mods
{
    internal readonly struct UiLayoutDecoration
    {
        private UiLayoutDecoration(string? styleId, UiPaintRole fill, double radius, double border, double shadowX,
            double shadowY, UiThemeDecoration? artwork, float tiltDegrees)
        {
            StyleId = styleId;
            Fill = fill;
            CornerRadius = radius;
            BorderWidth = border;
            ShadowX = shadowX;
            ShadowY = shadowY;
            Artwork = artwork;
            TiltDegrees = tiltDegrees;
        }

        internal string? StyleId { get; }
        internal UiPaintRole Fill { get; }
        internal double CornerRadius { get; }
        internal double BorderWidth { get; }
        internal double ShadowX { get; }
        internal double ShadowY { get; }
        internal UiThemeDecoration? Artwork { get; }
        internal float TiltDegrees { get; }
        internal UiLayoutOutsets ShadowOutsets => new UiLayoutOutsets(
            Math.Max(0, -ShadowX), Math.Max(0, -ShadowY), Math.Max(0, ShadowX), Math.Max(0, ShadowY));

        internal static bool AdmitsNamedStyles(UiNode? node, UiThemeDescriptor descriptor)
        {
            if (node == null) return true;
            (UiStyleRef? Style, UiThemeTarget Target, UiPaintRole? FixedRole) named = node switch
            {
                UiCard card => (card.Style, UiThemeTarget.Card, null),
                UiBox box => (box.Style, UiThemeTarget.Box, null),
                UiBadge badge => (badge.Style, UiThemeTarget.Badge, badge.Role),
                UiPips pips => (pips.Style, UiThemeTarget.Pips, pips.Role),
                UiActionSlot slot => (slot.Style, UiThemeTarget.ActionSlot, null),
                _ => (null, default, null),
            };
            var (style, target, fixedRole) = named;
            if (style != null && (!descriptor.Styles.TryGetValue(style.Id, out var definition) || definition.Target != target ||
                fixedRole.HasValue && definition.Fill.HasValue && definition.Fill.Value != fixedRole.Value)) return false;
            var children = UiNodeChildren.Of(node);
            for (var index = 0; index < children.Count; index++)
            {
                if (!AdmitsNamedStyles(children[index], descriptor)) return false;
            }
            return true;
        }

        /// <summary>Resolves component paint after validating the named style against its admitted descriptor.</summary>
        /// <remarks>The declared descriptor can be absent for an authenticated remote fallback. A local kit-default
        /// surface supplies the kit descriptor for both arguments.</remarks>
        internal static UiLayoutDecoration Resolve(UiNode node, UiThemeDescriptor effective, UiThemeDescriptor? declared,
            UiLayoutExtent size, bool highContrast)
        {
            var (target, style, fill, selected, fixedRole) = node switch
            {
                UiCard card => (UiThemeTarget.Card, card.Style, UiPaintRole.Surface, card.Selected, false),
                UiBox box => (UiThemeTarget.Box, box.Style, box.Fill, false, false),
                UiBadge badge => (UiThemeTarget.Badge, badge.Style, badge.Role, false, true),
                UiPips pips => (UiThemeTarget.Pips, pips.Style, pips.Role, false, true),
                UiStatBar => (UiThemeTarget.StatBar, null, UiPaintRole.Sunken, false, true),
                UiActionSlot slot => (UiThemeTarget.ActionSlot, slot.Style, UiPaintRole.Surface, false, false),
                UiKeyGlyph => (UiThemeTarget.KeyGlyph, null, UiPaintRole.Sunken, false, true),
                _ => throw new ArgumentException("The node has no theme component decoration.", nameof(node)),
            };
            return Resolve(target, style, fill, selected, fixedRole, effective, declared, size, highContrast);
        }

        internal static UiLayoutDecoration ResolveKeyGlyph(UiThemeDescriptor effective, UiLayoutExtent size, bool highContrast) =>
            Resolve(UiThemeTarget.KeyGlyph, null, UiPaintRole.Sunken, false, true, effective, null, size, highContrast);

        private static UiLayoutDecoration Resolve(UiThemeTarget target, UiStyleRef? style, UiPaintRole fill,
            bool selected, bool fixedRole, UiThemeDescriptor effective, UiThemeDescriptor? declared,
            UiLayoutExtent size, bool highContrast)
        {
            string? styleId = null;
            var component = effective.Components[target];
            UiThemeDecoration? artwork = null;
            var tilt = 0f;
            if (style != null && declared != null)
            {
                if (!declared.Styles.TryGetValue(style.Id, out var definition) || definition.Target != target)
                    throw new ArgumentException("The named style must be declared for this component.", "node");
                if (fixedRole && definition.Fill.HasValue && definition.Fill.Value != fill)
                    throw new ArgumentException("The named status style must preserve the requested paint role.", "node");

                if (effective.Digest.Span.SequenceEqual(declared.Digest.Span) &&
                    effective.Styles.TryGetValue(style.Id, out var applied) && applied.Target == target)
                {
                    styleId = style.Id;
                    component = applied.Component;
                    artwork = applied.Decoration;
                    tilt = applied.TiltDegrees;
                    if (!fixedRole) fill = applied.Fill ?? UiPaintRole.Surface;
                }
            }

            return ResolveComponent(effective, component, size, highContrast, styleId, fill, selected, artwork, tilt,
                strongBoxFallback: target == UiThemeTarget.Box && artwork != null);
        }

        internal static UiLayoutDecoration ResolveComponent(UiThemeDescriptor effective, UiThemeTarget target,
            UiLayoutExtent size, bool highContrast) =>
            ResolveComponent(effective, effective.Components[target], size, highContrast, null, UiPaintRole.Surface, false);

        internal static bool AdmitsStingerStyle(UiStingerRequest request, UiThemeDescriptor descriptor) =>
            request.Style == null || descriptor.Styles.TryGetValue(request.Style.Id, out var style) &&
            style.Target == UiThemeTarget.Stinger && (!style.Fill.HasValue || style.Fill.Value == request.Role);

        internal static UiLayoutDecoration ResolveStinger(UiStingerRequest request, UiThemeDescriptor effective,
            UiThemeDescriptor? declared, UiLayoutExtent size, bool highContrast)
        {
            var component = ResolveStingerComponent(request, effective, declared, out var styleId);
            var tilt = styleId != null ? effective.Styles[styleId].TiltDegrees : 0f;
            return ResolveComponent(effective, component, size, highContrast, styleId, request.Role, false, tilt: tilt);
        }

        internal static UiThemeComponent ResolveStingerComponent(UiStingerRequest request, UiThemeDescriptor effective,
            UiThemeDescriptor? declared, out string? styleId)
        {
            styleId = null;
            if (request.Style != null && declared != null && effective.Digest.Span.SequenceEqual(declared.Digest.Span) &&
                effective.Styles.TryGetValue(request.Style.Id, out var style) && style.Target == UiThemeTarget.Stinger)
            {
                styleId = request.Style.Id;
                return style.Component;
            }

            return effective.Components[UiThemeTarget.Stinger];
        }

        private static UiLayoutDecoration ResolveComponent(UiThemeDescriptor effective, UiThemeComponent component,
            UiLayoutExtent size, bool highContrast, string? styleId, UiPaintRole fill, bool selected,
            UiThemeDecoration? artwork = null, float tilt = 0f, bool strongBoxFallback = false)
        {
            var radius = effective.Shape.Resolve(component.Radius, (float)size.Width, (float)size.Height);
            var halfShortEdge = Math.Min(size.Width, size.Height) / 2d;
            var border = (double)component.Border;
            if (selected) border = Math.Max(2d, border);
            if (highContrast && border > 0) border = Math.Max(3d, border);
            if (artwork is { Mode: UiThemeDecorationMode.Frame }) border = highContrast ? UiDecorationGeometry.StrongFrameStroke : 0d;
            if (highContrast && strongBoxFallback) border = Math.Max(border, UiDecorationGeometry.StrongFrameStroke);
            var shadow = highContrast ? UiThemeShadow.None : component.Shadow;
            var (shadowX, shadowY) = ShadowOffset(shadow);
            return new UiLayoutDecoration(styleId, fill, Math.Min(radius, halfShortEdge), border, shadowX, shadowY,
                highContrast ? null : artwork, highContrast ? 0f : tilt);
        }

        internal static (double X, double Y) ShadowOffset(UiThemeShadow shadow) => shadow switch
        {
            UiThemeShadow.Small => (-3d, 4d),
            UiThemeShadow.Card => (-4d, 8d),
            _ => (0d, 0d),
        };
    }
}
