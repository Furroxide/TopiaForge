using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private static void ExactMarkerFrames()
    {
        const string owner = "io.example.markers";
        const string audience = "peer";
        var ownerDigest = Enumerable.Repeat((byte)0x73, 32).ToArray();
        var themeDigest = Enumerable.Repeat((byte)0x24, 32).ToArray();
        var maskDigest = Enumerable.Repeat((byte)0xec, 32).ToArray();
        var theme = new UiWireEventEnvelope(owner, ownerDigest, "survey", themeDigest);
        var position = new Vec3(-2.25f, 20f, 64f);
        var fixedRequest = UiWorldMarkerRequest.At(position, "<b>Relay</b>", UiGlyph.Signal).WithTone(UiTone.Warning)
            .WithIdentity(new UiIdentityRef("sky")).WithMaximumDistance(894f).WithDistanceShown(false).WithThroughWalls(true);
        var fixedFrame = MarkerFrame(audience, theme, 130, fixedRequest).Segment.AsSpan().ToArray();
        var expected = ExpectedHeader(36, 130);
        expected.WriteByte(0);
        expected.WriteSingle(-2.25f);
        expected.WriteSingle(20f);
        expected.WriteSingle(64f);
        expected.WriteString("<b>Relay</b>");
        expected.WriteByte(0);
        expected.WriteByte((byte)UiGlyph.Signal);
        expected.WriteByte((byte)UiTone.Warning);
        expected.WriteString("sky");
        expected.WriteSingle(894f);
        expected.WriteByte(0);
        expected.WriteByte(1);
        expected.WriteByte(1);
        That(fixedFrame.AsSpan().SequenceEqual(expected.Segment.AsSpan()),
            "Tag 36 and the fixed-anchor fields use precisely the documented order and encoding.");
        var fixedDecoded = UiWireCodec.ReadMarkerUpsert(Payload(fixedFrame, 36), out var fixedEnvelope,
            out var fixedId, out var fixedTarget, out var fixedMask);
        That(fixedId == 130 && fixedEnvelope.OwnerPackageId == owner && fixedEnvelope.ThemeId == "survey" &&
            fixedEnvelope.PackageDigest.Span.SequenceEqual(ownerDigest) && fixedEnvelope.DescriptorDigest.Span.SequenceEqual(themeDigest) &&
            !fixedTarget.IsSpecified && fixedMask.IsEmpty && fixedDecoded.Position == position &&
            fixedDecoded is
            {
                Label: "<b>Relay</b>", Glyph: UiGlyph.Signal, Tone: UiTone.Warning, Identity.Id: "sky",
                MaximumDistance: 894f, DistanceShown: false, EdgeArrow: true, ThroughWalls: true
            },
            "The fixed anchor, literal label and each independent presentation field round-trip.");

        var avatar = new MarkerEntity();
        var reference = new InternalNetRef(InternalNetRefKind.Player, "a" + new string('é', 127));
        var withMask = UiWorldMarkerRequest.For(avatar, "Beacon").WithImage(new UiImageRef("mask-pack", "arrow"))
            .WithEdgeArrow(false);
        var maskFrame = MarkerFrame(audience, theme, 131, withMask, reference, maskDigest).Segment.AsSpan().ToArray();
        var maskDecoded = UiWireCodec.ReadMarkerUpsert(Payload(maskFrame, 36), out _, out var maskId, out var maskTarget, out var imageDigest);
        That(maskId == 131 && maskTarget.Equals(reference) && imageDigest.Span.SequenceEqual(maskDigest) &&
            maskDecoded is { Entity: null, Image.PackId: "mask-pack", Image.ImageId: "arrow", EdgeArrow: false, ThroughWalls: false } &&
            MarkerFrame(audience, theme, 131, maskDecoded.WithEntity(avatar), maskTarget, imageDigest.Span).Segment
                .AsSpan().SequenceEqual(maskFrame),
            "The full reference character bound and exact independent mask digest round-trip without a native handle.");

        var removal = MarkerFrame(audience, theme, 130, null).Segment.AsSpan().ToArray();
        That(removal.AsSpan().SequenceEqual(ExpectedHeader(37, 130).Segment.AsSpan()) &&
            UiWireCodec.ReadMarkerRemove(Payload(removal, 37), out var closedEnvelope) == 130 &&
            closedEnvelope.ThemeId == "survey", "Tag 37 carries the same event authority with only the marker id.");

        Refuse(() => MarkerFrame(audience, theme, 0, null), "Zero is not an allocated marker id.");
        Refuse(() => MarkerFrame(audience, theme, 131, withMask, reference, new byte[32]), "A mask needs a real pack digest.");
        Refuse(() => MarkerFrame(audience, theme, 131, withMask.WithThroughWalls(true), reference, maskDigest),
            "The sender cannot encode a through-wall avatar marker.");
        maskFrame[^1] = 1;
        Refuse(() => UiWireCodec.ReadMarkerUpsert(Payload(maskFrame, 36), out _, out _, out _, out _),
            "The receiver independently refuses the through-wall avatar flag.");
        fixedFrame[^2] = 2;
        Refuse(() => UiWireCodec.ReadMarkerUpsert(Payload(fixedFrame, 36), out _, out _, out _, out _),
            "Noncanonical boolean encodings are refused.");
        Refuse(() => UiWireCodec.ReadMarkerRemove(Payload(removal.Append((byte)0).ToArray(), 37), out _),
            "Trailing bytes after a marker removal are refused.");

        WorldWireWriter ExpectedHeader(byte kind, ulong marker)
        {
            var writer = new WorldWireWriter(2304);
            writer.Begin(kind);
            writer.WriteString(string.Empty);
            writer.WriteString(audience);
            writer.WriteString(owner);
            for (var i = 0; i < 4; i++) writer.WriteUInt64(0x7373737373737373UL);
            writer.WriteString("survey");
            for (var i = 0; i < 4; i++) writer.WriteUInt64(0x2424242424242424UL);
            writer.WriteVarUInt(marker);
            return writer;
        }

        WorldWireReader Payload(byte[] bytes, byte expectedKind)
        {
            var reader = new WorldWireReader();
            reader.Reset(bytes);
            That(reader.TryReadHeader(out var kind) && kind == expectedKind &&
                reader.TryReadString(128, out var route) && route.Length == 0 &&
                reader.TryReadString(512, out var key) && key == audience, "This is the expected Players marker frame.");
            return reader;
        }

        static void Refuse(Action action, string detail)
        {
            try { action(); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException(detail);
        }
    }
}
