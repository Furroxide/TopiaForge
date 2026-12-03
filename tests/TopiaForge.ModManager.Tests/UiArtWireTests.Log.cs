using System;
using System.Linq;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiArtWireTests
    {
        private static void LogWire()
        {
            var entries = new[]
            {
                new UiLogEntry(-2.5, "Status\tready", new UiSpeaker("<b>Guide</b>", new UiIdentityRef("sky")),
                    UiTone.Accent, new[] { new UiLogTag("Route", UiPaintRole.Raised), new UiLogTag("Ready", UiPaintRole.Success) }, "entry"),
                new UiLogEntry(3700, "Complete"),
            };
            var log = new UiLog(entries, origin: -3.5, visibleRows: 2, newestFirst: true, id: "trace");
            var body = LogPayload();
            var received = RoundTrip(log, body);
            Check(received is { Id: "trace", Origin: -3.5, VisibleRows: 2, NewestFirst: true } &&
                received.Entries[0] is { At: -2.5, Text: "Status ready", Tone: UiTone.Accent, Speaker.Name: "<b>Guide</b>", Speaker.Identity.Id: "sky" } &&
                received.Entries[0].Tags[0].Equals(entries[0].Tags[0]) && received.Entries[0].Tags[1].Equals(entries[0].Tags[1]) &&
                received.Entries[1] is { Id: null, Speaker: null } && received.ElapsedAt(1) == "1:01:43" &&
                !UiWireCodec.Invoke(received, "trace", "1"),
                "The exact v4 log payload preserves row order, snapshots, roles, optional fields and static time labels.");

            var withLegacy = new UiColumn(new UiCheckbox("known", "Known", false, _ => { }), log);
            var bare = new WorldWireWriter();
            Throws<ArgumentException>(() => UiWireCodec.Write(bare, withLegacy));
            Check(bare.Length == 0 && UiWireCodec.RequiredContractVersion(withLegacy) == 4 && !UiComposition.ContainsInteractive(log),
                "A v3 sibling does not hide the v4 log, and scrolling has no forwarded callback.");
            Throws<ArgumentException>(() => Decode(body));
            var retained = new WorldWireWriter();
            var timed = UiWireCodec.WriteRetained(retained, log, "a later epoch", Envelope);
            Check(!timed && retained.Segment.AsSpan().SequenceEqual(Encode(log, Envelope)),
                "Log timestamps are labels and their exact packet is independent of the clock epoch.");

            BadPayload(LogPayload(rows: 0));
            BadPayload(LogPayload(rows: 21));
            BadPayload(LogPayload(newest: 2));
            BadPayload(LogPayload(origin: double.PositiveInfinity));
            BadPayload(LogPayload(at: double.NaN));
            BadPayload(LogPayload(entries: 513));
            BadPayload(LogPayload(tagCount: 3));
            BadPayload(LogPayload(role: 9));
            BadPayload(LogPayload(tone: 7));
            BadPayload(LogPayload(name: string.Empty));
            BadPayload(LogPayload(identity: "Invalid"));
            BadPayload(LogPayload(text: "Status\nready"));
            BadPayload(LogPayload(text: new string('w', 257)));
            BadPayload(LogPayload(tagLabel: new string('w', 25)));
            BadPayload(LogPayload(secondId: "entry"));
            BadPayload(body[..^1]);
            BadPayload(body.Concat(new byte[] { 0 }).ToArray());

            var invalid = new UiLog(new[] { new UiLogEntry(1, "Bound route", id: "invalid\uD800") });
            Throws<ArgumentException>(() => UiWireCodec.Write(bare, invalid, envelope: Envelope));
            Check(bare.Length == 0, "A malformed log address fails before the envelope or retained state changes.");

            var large = new UiLog(Enumerable.Range(0, 512).Select(index =>
                new UiLogEntry(index, new string('\u00E9', UiLogEntry.MaximumTextLength), id: index.ToString(System.Globalization.CultureInfo.InvariantCulture))));
            Throws<InvalidOperationException>(() => UiWireCodec.Measure(large, "", 32 * 1024, envelope: Envelope));
            var encoded = Encode(log, Envelope);
            Check(UiWireCodec.Measure(log, "", encoded.Length, envelope: Envelope) == encoded.Length,
                "Measured and emitted log payload sizes agree exactly.");
            Throws<InvalidOperationException>(() => UiWireCodec.Measure(log, "", encoded.Length - 1, envelope: Envelope));
            Console.WriteLine("K3 log wire passed exact tag 62, bounded fields, static timestamps and byte budgets.");
        }

        private static byte[] LogPayload(byte rows = 2, byte newest = 1, double origin = -3.5, double at = -2.5,
            ulong entries = 2, byte tagCount = 2, byte role = 1, byte tone = 6, string name = "<b>Guide</b>",
            string identity = "sky", string text = "Status ready", string tagLabel = "Route", string secondId = "")
        {
            var writer = new WorldWireWriter();
            writer.WriteByte(62);
            writer.WriteString("trace");
            writer.WriteUInt64(unchecked((ulong)BitConverter.DoubleToInt64Bits(origin)));
            writer.WriteByte(rows);
            writer.WriteByte(newest);
            writer.WriteVarUInt(entries);
            writer.WriteString("entry");
            writer.WriteUInt64(unchecked((ulong)BitConverter.DoubleToInt64Bits(at)));
            writer.WriteString(text);
            writer.WriteByte(tone);
            writer.WriteString(name);
            writer.WriteString(identity);
            writer.WriteByte(tagCount);
            writer.WriteString(tagLabel);
            writer.WriteByte(role);
            writer.WriteString("Ready");
            writer.WriteByte(6);
            writer.WriteString(secondId);
            writer.WriteUInt64(unchecked((ulong)BitConverter.DoubleToInt64Bits(3700)));
            writer.WriteString("Complete");
            writer.WriteByte(0);
            writer.WriteString("");
            writer.WriteString("");
            writer.WriteByte(0);
            return writer.Segment.AsSpan().ToArray();
        }
    }
}
