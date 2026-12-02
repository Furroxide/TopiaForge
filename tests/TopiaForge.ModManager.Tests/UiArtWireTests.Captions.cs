using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiArtWireTests
    {
        private static void CaptionWire()
        {
            var digest = Enumerable.Repeat((byte)17, 32).ToArray();
            var themeDigest = Enumerable.Repeat((byte)41, 32).ToArray();
            var envelope = new UiWireEventEnvelope("example.ui", digest, "selected-theme", themeDigest);
            var speaker = new UiSpeaker("<b>Guide</b>", new UiIdentityRef("sky"));
            var source = new FakeEntity("replica", "Guide", Vec3.Zero);
            var reference = new InternalNetRef(InternalNetRefKind.Entity, "replica");
            var request = new UiCaptionRequest("Door\topen", speaker).WithTags(new[] { "Route", "Ready" })
                .WithMinimumDuration(4.5).WithSource(source);

            var writer = new WorldWireWriter();
            UiWireCodec.WriteCaptionShow(writer, envelope, request, reference);
            var expected = CaptionPayload();
            Check(writer.Segment.AsSpan().SequenceEqual(expected), "CaptionShow writes the exact event fields and optional encoded reference.");
            var read = UiWireCodec.ReadCaptionShow(Reader(expected), out var decodedEnvelope, out var decodedReference);
            Check(decodedEnvelope.OwnerPackageId == envelope.OwnerPackageId &&
                decodedEnvelope.PackageDigest.Span.SequenceEqual(digest) && decodedEnvelope.ThemeId == envelope.ThemeId &&
                decodedEnvelope.DescriptorDigest.Span.SequenceEqual(themeDigest) && decodedReference.Equals(reference) &&
                read is { Kind: UiCaptionKind.Speech, Source: null, Text: "Door open", MinimumDuration: 4.5 } &&
                Equals(read.Speaker, speaker) && read.Tags.SequenceEqual(request.Tags),
                "The reader preserves literal speech, owner, theme, tags and source reference without building a native handle.");

            var soundText = new string('界', UiCaptionRequest.MaximumTextLength);
            var sound = new UiCaptionRequest(soundText, kind: UiCaptionKind.Sound);
            var bare = new WorldWireWriter();
            var defaultEnvelope = new UiWireEventEnvelope("example.ui", digest, null, new byte[32]);
            UiWireCodec.WriteCaptionShow(bare, defaultEnvelope, sound, default);
            var decodedSound = UiWireCodec.ReadCaptionShow(Reader(bare.Segment.AsSpan().ToArray()), out var optional, out var noSource);
            Check(decodedSound is { Kind: UiCaptionKind.Sound, Speaker: null, MinimumDuration: 0 } &&
                decodedSound.Text == soundText && decodedSound.Tags.Count == 0 && !noSource.IsSpecified && optional.ThemeId == null,
                "A sound uses the full UTF-16 text bound with all optional caption fields absent.");

            var largest = new UiCaptionRequest(soundText,
                new UiSpeaker(new string('界', UiSpeaker.MaximumNameLength), new UiIdentityRef(new string('i', 64))))
                .WithTags(new[] { new string('界', UiCaptionRequest.MaximumTagLength), new string('界', UiCaptionRequest.MaximumTagLength) })
                .WithSource(source).WithMinimumDuration(UiCaptionRequest.MaximumMinimumDuration);
            var largestEnvelope = new UiWireEventEnvelope(new string('p', 128), digest, new string('t', 64), themeDigest);
            var largestFrame = new WorldWireWriter();
            largestFrame.WriteString(new string('a', 128));
            UiWireCodec.WriteCaptionShow(largestFrame, largestEnvelope, largest,
                new InternalNetRef(InternalNetRefKind.Entity, new string('r', 128)));
            Check(largestFrame.Length > 2304 && largestFrame.Length <= UiCaptionDelivery.MaximumPayloadBytes,
                "The admitted audience and every optional field fit with their exact widest UTF-8 representation.");
            var largestReader = Reader(largestFrame.Segment.AsSpan().ToArray());
            Check(largestReader.TryReadString(128, out var audience) && audience.Length == 128 &&
                UiWireCodec.ReadCaptionShow(largestReader, out _, out _).Text == soundText,
                "The longest addressed event decodes without text truncation.");

            _ = UiWireCodec.ReadCaptionShow(Reader(CaptionPayload(sourceKind: 2)), out _, out var avatar);
            Check(avatar.Kind == InternalNetRefKind.Player && avatar.Value == "replica",
                "A player entity is an explicit reference kind.");

            var empty = new WorldWireWriter();
            Throws<ArgumentException>(() => UiWireCodec.WriteCaptionShow(empty, envelope, request, default));
            Throws<ArgumentException>(() => UiWireCodec.WriteCaptionShow(empty, envelope, sound, reference));
            Check(empty.Length == 0, "A mismatched source is refused before the producer writes any bytes.");

            foreach (var invalid in new[]
            {
                CaptionPayload(name: ""), CaptionPayload(name: new string('n', 33)), CaptionPayload(identity: "Invalid"),
                CaptionPayload(kind: 2), CaptionPayload(text: ""), CaptionPayload(text: new string('x', 513)),
                CaptionPayload(text: "Door\nopen"), CaptionPayload(text: " Door open"),
                CaptionPayload(tagCount: 3), CaptionPayload(firstTag: new string('x', 25)), CaptionPayload(firstTag: "two\ttags"),
                CaptionPayload(sourceKind: 3), CaptionPayload(sourceId: ""), CaptionPayload(sourceId: new string('x', 129)),
                CaptionPayload(minimum: double.NaN), CaptionPayload(minimum: double.PositiveInfinity),
                CaptionPayload(minimum: -0.1), CaptionPayload(minimum: 15.1), expected[..^1], expected.Concat(new byte[] { 0 }).ToArray(),
            })
                Throws<ArgumentException>(() => UiWireCodec.ReadCaptionShow(Reader(invalid), out _, out _));

            Console.WriteLine("K3 CaptionShow passed exact frames, both source kinds, literal bounds and optional fields.");
        }

        private static byte[] CaptionPayload(
            string name = "<b>Guide</b>", string identity = "sky", byte kind = 0, string text = "Door open",
            byte tagCount = 2, string firstTag = "Route", byte sourceKind = 1, string sourceId = "replica", double minimum = 4.5)
        {
            var writer = new WorldWireWriter();
            writer.WriteString("example.ui");
            for (var index = 0; index < 32; index++) writer.WriteByte(17);
            writer.WriteString("selected-theme");
            for (var index = 0; index < 32; index++) writer.WriteByte(41);
            writer.WriteString(name);
            writer.WriteString(identity);
            writer.WriteByte(kind);
            writer.WriteString(text);
            writer.WriteByte(tagCount);
            writer.WriteString(firstTag);
            writer.WriteString("Ready");
            writer.WriteByte(sourceKind);
            writer.WriteString(sourceId);
            writer.WriteUInt64(unchecked((ulong)BitConverter.DoubleToInt64Bits(minimum)));
            return writer.Segment.AsSpan().ToArray();
        }
    }
}
