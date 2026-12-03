using System;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        internal static void WriteCaptionShow(IUiWireWriter writer, UiWireEventEnvelope envelope,
            UiCaptionRequest request, InternalNetRef source)
        {
            if (source.IsSpecified != (request.Source != null)) throw Bad();

            WriteEventEnvelope(writer, envelope);
            writer.WriteString(request.Speaker?.Name ?? string.Empty);
            writer.WriteString(request.Speaker?.Identity?.Id ?? string.Empty);
            writer.WriteByte((byte)request.Kind);
            writer.WriteString(request.Text);
            writer.WriteByte((byte)request.Tags.Count);
            foreach (var tag in request.Tags) writer.WriteString(tag);
            writer.WriteByte((byte)source.Kind);
            if (source.IsSpecified) writer.WriteString(source.Value!);
            WriteDouble(writer, request.MinimumDuration);
        }

        internal static UiCaptionRequest ReadCaptionShow(IUiWireReader reader, out UiWireEventEnvelope envelope,
            out InternalNetRef source)
        {
            envelope = ReadEventEnvelope(reader);
            var speakerName = Text(reader, UiSpeaker.MaximumNameLength * 3);
            var identityId = Text(reader, 64);
            if (speakerName.Length == 0 && identityId.Length != 0) throw Bad();

            var kind = (UiCaptionKind)Byte(reader, (byte)UiCaptionKind.Sound);
            var text = ReadCaptionParagraph(reader, UiCaptionRequest.MaximumTextLength);
            var tagCount = Byte(reader, UiCaptionRequest.MaximumTags);
            var tags = tagCount == 0 ? Array.Empty<string>() : new string[tagCount];
            for (var index = 0; index < tagCount; index++)
                tags[index] = ReadCaptionParagraph(reader, UiCaptionRequest.MaximumTagLength);

            var sourceKind = (InternalNetRefKind)Byte(reader, (byte)InternalNetRefKind.Player);
            source = sourceKind == InternalNetRefKind.None
                ? default
                : new InternalNetRef(sourceKind, Text(reader, InternalReplicationLimits.MaximumReferenceLength));
            if (!reader.TryReadUInt64(out var minimumDuration)) throw Bad();
            End(reader);

            var speaker = speakerName.Length == 0 ? null
                : new UiSpeaker(speakerName, identityId.Length == 0 ? null : new UiIdentityRef(identityId));
            // The receiver attaches the viewer's own replica after admitting the complete event.
            var request = new UiCaptionRequest(text, speaker, kind)
                .WithMinimumDuration(BitConverter.Int64BitsToDouble(unchecked((long)minimumDuration)));
            return tags.Length == 0 ? request : request.WithTags(tags);
        }

        private static string ReadCaptionParagraph(IUiWireReader reader, int maximumUnits)
        {
            var text = Text(reader, maximumUnits * 3);
            if (text.Length == 0 || text.Length > maximumUnits ||
                !string.Equals(text, UiPlainText.Sanitize(text, maximumUnits), StringComparison.Ordinal)) throw Bad();
            return text;
        }
    }
}
