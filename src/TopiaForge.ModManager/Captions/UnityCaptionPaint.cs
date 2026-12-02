using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed class UnityCaptionPaint
    {
        private readonly UiThemeDescriptor? identityPalette;
        private readonly bool exactPalette;
        private readonly string? speakerName;

        internal UnityCaptionPaint(UnityCaptionScope owner, UiCaptionRequest request, UiCaptionVisualKind kind,
            UnityWorldMarkerTarget source, UiThemeDescriptor? identityPalette, bool exactPalette,
            UiThinkingOccurrences? thinking)
        {
            Owner = owner;
            Kind = kind;
            Source = source;
            this.identityPalette = identityPalette;
            this.exactPalette = exactPalette;
            Thinking = thinking;
            if (request.Kind == UiCaptionKind.Speech && request.Speaker != null)
                speakerName = request.Speaker.Name + ":";
        }

        internal UnityCaptionScope Owner { get; }
        internal UiCaptionVisualKind Kind { get; }
        internal UnityWorldMarkerTarget Source { get; }
        internal UiThinkingOccurrences? Thinking { get; }

        internal TopiaForgeCaptionContent Content(in UiCaptionDisplay<UnityCaptionPaint> entry, bool showNames,
            UiCaptionBearing bearing, bool animate)
        {
            var caption = entry.Cue.Request;
            var speaker = showNames ? speakerName : null;
            var identity = speaker == null ? null : caption.Speaker?.Identity;
            var palette = identity == null ? null : exactPalette ? identityPalette : Owner.LocalPalette;
            var thinking = Kind == UiCaptionVisualKind.Thinking;
            return new TopiaForgeCaptionContent(thinking ? animate ? "Thinking" : "… Thinking" : entry.Page.FirstLine,
                thinking ? null : entry.Page.SecondLine, speaker, identity, palette, caption.Tags, Kind, bearing,
                thinking && animate);
        }
    }
}
