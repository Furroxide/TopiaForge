namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        private const byte LogTag = 62;

        private static void WriteLog(IUiWireWriter writer, UiLog log)
        {
            LayoutHeader(writer, LogTag, log);
            WriteDouble(writer, log.Origin);
            writer.WriteByte((byte)log.VisibleRows);
            Flag(writer, log.NewestFirst);
            writer.WriteVarUInt((ulong)log.Entries.Count);
            for (var index = 0; index < log.Entries.Count; index++)
            {
                var entry = log.Entries[index];
                Text(writer, entry.Id ?? string.Empty);
                WriteDouble(writer, entry.At);
                Text(writer, entry.Text);
                writer.WriteByte((byte)entry.Tone);
                Text(writer, entry.Speaker?.Name ?? string.Empty);
                Text(writer, entry.Speaker?.Identity?.Id ?? string.Empty);
                writer.WriteByte((byte)entry.Tags.Count);
                for (var tagIndex = 0; tagIndex < entry.Tags.Count; tagIndex++)
                {
                    var tag = entry.Tags[tagIndex];
                    Text(writer, tag.Label);
                    writer.WriteByte((byte)tag.Role);
                }
            }
        }

        private sealed partial class Decoder
        {
            private UiLog ReadLog()
            {
                var id = LayoutId();
                var origin = Double();
                var rows = Byte(r, UiLog.MaximumVisibleRows);
                if (rows == 0) throw Bad();
                var newestFirst = Present();
                var entries = new UiLogEntry[Count(UiLog.MaximumEntries)];
                for (var index = 0; index < entries.Length; index++) entries[index] = ReadLogEntry();
                return new UiLog(entries, origin, rows, newestFirst, id);
            }

            private UiLogEntry ReadLogEntry()
            {
                var id = LayoutId();
                var at = Double();
                var text = Text(r, UiLogEntry.MaximumTextLength);
                var tone = Tone();
                var name = Text(r, UiSpeaker.MaximumNameLength);
                var identity = AssetId();
                if (name.Length == 0 && identity.Length != 0) throw Bad();
                var speaker = name.Length == 0 ? null : new UiSpeaker(name, identity.Length == 0 ? null : new UiIdentityRef(identity));
                var tags = new UiLogTag[Byte(r, UiLogEntry.MaximumTags)];
                for (var index = 0; index < tags.Length; index++)
                    tags[index] = new UiLogTag(Text(r, UiLogTag.MaximumLabelLength), PaintRole());
                var entry = new UiLogEntry(at, text, speaker, tone, tags, id);
                if (entry.Text != text) throw Bad();
                return entry;
            }
        }
    }
}
