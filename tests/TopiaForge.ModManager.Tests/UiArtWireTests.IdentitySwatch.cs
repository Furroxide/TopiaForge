using System;
using System.Linq;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiArtWireTests
    {
        private static void IdentitySwatchWire()
        {
            var swatch = new UiIdentitySwatch(new UiIdentityRef("sky"), "choice");
            // Tag 87, the optional node identifier, then the bounded palette identifier.
            var exact = new byte[] { 87, 6, 99, 104, 111, 105, 99, 101, 3, 115, 107, 121 };
            var decoded = RoundTrip(swatch, exact);
            Check(decoded is { Id: "choice", Identity.Id: "sky" } &&
                Encode(decoded, Envelope).SequenceEqual(EnvelopeBytes.Concat(exact)) &&
                !UiWireCodec.Invoke(decoded, "choice", ""),
                "Both codec directions preserve tag 87, its exact strings and its lack of callbacks.");
            Check(RoundTrip(new UiIdentitySwatch(new UiIdentityRef(new string('a', 64))),
                SwatchPayload("", new string('a', 64))) is { Id: null, Identity.Id.Length: 64 },
                "The optional node id and maximum identity length use their canonical wire forms.");

            var nested = new UiColumn(new UiText("Legacy sibling"), new UiPadding(swatch, default));
            Check(UiWireCodec.RequiredContractVersion(nested) == 5 && UiWireCodec.NeedsEnvelope(nested),
                "An older sibling and a wrapper cannot hide the v5 requirement.");
            var writer = new WorldWireWriter();
            Throws<ArgumentException>(() => UiWireCodec.Write(writer, nested));
            Check(writer.Length == 0, "The unframed writer refuses a swatch before it writes any bytes.");
            Throws<ArgumentException>(() => Decode(exact));
            Throws<ArgumentException>(() => UiWireCodec.Read(Reader(Encode(swatch, Envelope)), Ignore));
            Throws<ArgumentNullException>(() => new UiIdentitySwatch(null!));

            foreach (var invalid in new[]
            {
                SwatchPayload("", ""), SwatchPayload("", "Sky"), SwatchPayload("", "topiaforge.reserved"),
                SwatchPayload("", new string('a', 65)), SwatchPayload(new string('a', 129), "sky"),
                SwatchPayload(" ", "sky"), new byte[] { 87, 0, 1, 0xFF },
                exact[..^1], exact.Concat(new byte[] { 0 }).ToArray(), new byte[] { 87, 0, 0x83, 0, 115, 107, 121 },
            })
                BadPayload(invalid);

            Check(Encode(new UiText("x"), envelope: null).SequenceEqual(new byte[] { 1, 1, 120, 0, 0 }),
                "Legacy text retains the exact previous bytes.");
            Console.WriteLine("K4 identity swatch preserves exact tag 87 under the authenticated v5 envelope.");
        }

        private static byte[] SwatchPayload(string id, string identity)
        {
            var writer = new WorldWireWriter();
            writer.WriteByte(87);
            writer.WriteString(id);
            writer.WriteString(identity);
            return writer.Segment.AsSpan().ToArray();
        }
    }
}
