using System;

namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        // The line and entity already belong to the speech frame. Only presentation data is appended.
        internal static void WriteRobotCaption(IUiWireWriter writer, UiWireEventEnvelope envelope, UiCaptionRequest request)
        {
            WriteEventEnvelope(writer, envelope);
            writer.WriteString(request.Speaker!.Name);
            writer.WriteString(request.Speaker.Identity?.Id ?? string.Empty);
            writer.WriteByte((byte)request.Tags.Count);
            foreach (var tag in request.Tags) writer.WriteString(tag);
        }

        internal static UiCaptionRequest ReadRobotCaption(IUiWireReader reader, string line, out UiWireEventEnvelope envelope)
        {
            envelope = ReadEventEnvelope(reader);
            if (!reader.TryReadString(UiSpeaker.MaximumNameLength * 3, out var name) ||
                !reader.TryReadString(64, out var identity)) throw Bad();

            var speaker = new UiSpeaker(name, identity.Length == 0 ? null : new UiIdentityRef(identity));
            var tagCount = Byte(reader, UiCaptionRequest.MaximumTags);
            var tags = tagCount == 0 ? Array.Empty<string>() : new string[tagCount];
            for (var index = 0; index < tagCount; index++)
            {
                if (!reader.TryReadString(UiCaptionRequest.MaximumTagLength * 3, out var tag) ||
                    tag.Length is 0 or > UiCaptionRequest.MaximumTagLength ||
                    !string.Equals(tag, UiPlainText.Sanitize(tag, UiCaptionRequest.MaximumTagLength), StringComparison.Ordinal))
                    throw Bad();
                tags[index] = tag;
            }
            End(reader);
            var request = new UiCaptionRequest(line, speaker);
            return tags.Length == 0 ? request : request.WithTags(tags);
        }
    }
}
