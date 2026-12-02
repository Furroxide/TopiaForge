using System;

namespace TopiaForge.Mods
{
    internal static partial class UiThemePackParser
    {
        internal static readonly string[] DecorationModes = { "frame", "band", "background" };
        internal static readonly string[] DecorationEdges = { "top", "bottom", "left", "right" };

        private static UiThemeDecoration? ReadDecoration(UiThemeJsonObject style, UiThemeTarget target, UiThemeImage[] images)
        {
            if (!style.Has("decoration")) return null;
            var value = style.Object("decoration");
            value.Allow("mode", "image", "edge", "thickness", "tone", "opacity");
            var mode = (UiThemeDecorationMode)ReadEnum(value, "mode", DecorationModes);
            if (target is not (UiThemeTarget.Card or UiThemeTarget.Box) &&
                (target != UiThemeTarget.Badge || mode != UiThemeDecorationMode.Frame))
                throw UiThemeDataException.Invalid(value.At("mode"), "This component does not support that decoration mode.");

            var imageId = UiThemeData.Id(value.RequiredString("image"), value.At("image"));
            var image = Array.Find(images, image => string.Equals(image.Id, imageId, StringComparison.Ordinal))
                ?? throw UiThemeDataException.Invalid(value.At("image"), "The decoration image must be declared in this pack.");
            var tone = value.OptionalString("tone") is string text
                ? (UiTone?)EnumIndex(text, value.At("tone"), ToneNames) : null;
            if (tone.HasValue && image.IsMask != true)
                throw UiThemeDataException.Invalid(value.At("tone"), "Only an Alpha8 mask can take a decoration tone.");

            if (mode != UiThemeDecorationMode.Band && (value.Has("edge") || value.Has("thickness")))
                throw UiThemeDataException.Invalid(value.Path, "Only a band can declare an edge or thickness.");
            if (mode != UiThemeDecorationMode.Background && value.Has("opacity"))
                throw UiThemeDataException.Invalid(value.At("opacity"), "Only a background can declare opacity.");

            switch (mode)
            {
                case UiThemeDecorationMode.Frame:
                    if (!image.Slice.HasValue)
                        throw UiThemeDataException.Invalid(value.At("image"), "A frame requires an image with declared slice borders.");
                    return new UiThemeDecoration(mode, image, null, 0f, tone, 0f);
                case UiThemeDecorationMode.Band:
                    var edge = (UiThemeDecorationEdge)ReadEnum(value, "edge", DecorationEdges);
                    var thickness = value.Number("thickness", 4d, 24d)
                        ?? throw UiThemeDataException.Invalid(value.At("thickness"), "A band requires a thickness from 4 to 24 reference units.");
                    return new UiThemeDecoration(mode, image, edge, thickness, tone, 0f);
                default:
                    if (image.IsMask != true)
                        throw UiThemeDataException.Invalid(value.At("image"), "A background requires an Alpha8 mask.");
                    return new UiThemeDecoration(mode, image, null, 0f, tone, value.Number("opacity", 0d, 0.15d) ?? 0.08f);
            }
        }

        private static void ValidateCardBackground(UiThemeDecoration background, UiPaintRole fill,
            UiThemeScheme paper, UiThemeScheme hud, string path)
        {
            if (!UiDecorationContrast.Readable(background, paper, fill, paper.GetPair(fill).On) ||
                !UiDecorationContrast.Readable(background, hud, fill, hud.GetPair(fill).On))
                throw UiThemeDataException.Invalid(path, "The role's text must read against both its plain and decorated fill.");
        }
    }
}
