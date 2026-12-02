using System;
using System.Linq;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiArtWireTests
    {
        private static void IdentityWire()
        {
            ExactParticipantAndIdentityImagePayloads();
            IdentityNodesRequireTheEnvelope();
            IdentityNegotiationVisitsTheWholeTree();
            IdentityWireBoundsAreStrict();
            IdentityFramesMeasureBeforeWriting();
            Console.WriteLine("K3 identity wire passed for exact tags 60 and 63, nested capability, envelope, bounds and full framing.");
        }

        private static void ExactParticipantAndIdentityImagePayloads()
        {
            const string opaque = "Relay:Sam-\u00C9 7 ";
            var identity = new UiIdentityRef("sky");
            var node = UiParticipants.For(new ParticipantId(opaque), identity, UiParticipantStyle.Compact,
                showTalkState: false, id: "row");
            var participantBody = ParticipantPayload(opaque, "row", "sky", style: 2, showTalkState: 0);
            var decoded = RoundTrip(node, participantBody);
            Check(decoded is { Id: "row", Style: UiParticipantStyle.Compact, ShowTalkState: false, Identity.Id: "sky" } &&
                decoded.Participant == opaque && Encode(decoded, Envelope).SequenceEqual(EnvelopeBytes.Concat(participantBody)) &&
                !UiWireCodec.Invoke(decoded, "row", ""),
                "The participant carries its exact opaque id and display options without a callback.");
            var unnamed = new string('\u00E9', 64);
            var ordinary = RoundTrip(UiParticipants.For(new ParticipantId(unnamed)), ParticipantPayload(unnamed));
            Check(ordinary is { Id: null, Identity: null, Style: UiParticipantStyle.Chip, ShowTalkState: true } &&
                ordinary.Participant == unnamed, "The full 128 UTF-8 byte participant id survives and optional fields stay absent.");

            var imageRef = new UiImageRef("asset-pack", "emblem");
            var image = UiImage.IdentityTinted(imageRef, "Station emblem", identity, fit: UiImageFit.Cover, id: "art")
                .WithWireMetadata(120f, 64f, AssetDigest);
            var identityBody = IdentityImagePayload();
            var painted = RoundTrip(image, identityBody);
            Check(painted is { Id: "art", Fit: UiImageFit.Cover, Width: 120f, Height: 64f, Tint: null, IdentityTint.Id: "sky" } &&
                painted.Image.Equals(imageRef) && painted.PackDescriptorDigest.Span.SequenceEqual(AssetDigest) &&
                Encode(painted, Envelope).SequenceEqual(EnvelopeBytes.Concat(identityBody)),
                "Identity artwork retains its own pack digest and uses the required identity in place of tone tint.");
            var longest = new string('a', 64);
            var decorative = UiImage.IdentityTinted(imageRef, "", new UiIdentityRef(longest), decorative: true)
                .WithWireMetadata(36f, 36f, AssetDigest);
            Check(RoundTrip(decorative, IdentityImagePayload("", "", 36, 36, 0, longest, 1)) is
                { Id: null, Decorative: true, IdentityTint.Id.Length: 64 }, "The full identity bound fits at the minimum normalized size.");

            var legacy = new UiImage(imageRef, "Station emblem", fit: UiImageFit.Cover, tint: UiTone.Primary, id: "art")
                .WithWireMetadata(120f, 64f, AssetDigest);
            Check(UiWireCodec.RequiredContractVersion(legacy) == 2 && RoundTrip(legacy, ImagePayload()) is
                { IdentityTint: null, Tint: UiTone.Primary }, "Ordinary tag 28 keeps its exact K1 bytes and capability.");
        }

        private static void IdentityNodesRequireTheEnvelope()
        {
            var image = UiImage.IdentityTinted(new UiImageRef("asset-pack", "emblem"), "Station emblem", new UiIdentityRef("sky"))
                .WithWireMetadata(36f, 36f, AssetDigest);
            foreach (var node in new UiNode[] { UiParticipants.For(new ParticipantId("member")), image })
            {
                Check(UiWireCodec.RequiredContractVersion(node) == 4 && UiWireCodec.NeedsEnvelope(node),
                    "Each identity leaf needs the v4 contract under the root envelope.");
                var unframed = new WorldWireWriter();
                Throws<ArgumentException>(() => UiWireCodec.Write(unframed, node));
                Check(unframed.Length == 0, "Refusal without an envelope writes no data.");
                var frame = Encode(node, Envelope);
                Throws<ArgumentException>(() => Decode(frame[EnvelopeBytes.Length..]));
                Throws<ArgumentException>(() => UiWireCodec.Read(Reader(frame), Ignore));
                BadPayload(new byte[] { 2, 1 }.Concat(frame).ToArray());
            }
        }

        private static void IdentityNegotiationVisitsTheWholeTree()
        {
            var identity = UiParticipants.For(new ParticipantId("member"), id: "identity");
            var tabs = new UiTabs("tabs", new[]
            {
                new UiTab("home", "Home", new UiText("Ready")),
                new UiTab("crew", "Crew", new UiTooltip(identity, "Identity")),
            }, "home");
            var withEarlierControls = new UiColumn(new UiCheckbox("confirm", "Ready", false, _ => { }), identity);
            Check(UiWireCodec.RequiredContractVersion(tabs) == 4,
                "A K2 tab root checks even its inactive children for a newer contract.");
            Check(UiWireCodec.RequiredContractVersion(withEarlierControls) == 4,
                "A v3 sibling cannot stop version traversal before a v4 node.");
            Check(Decode(Encode(tabs, Envelope)) is UiTabs decoded &&
                ((UiTooltip)decoded.Tabs[1].Child).Child is UiParticipant { Participant: "member" },
                "A participant in a hidden tab remains a real node in the received tree.");
            Check(UiWireCodec.RequiredContractVersion(new UiText("Old")) == 1 &&
                UiWireCodec.RequiredContractVersion(new UiText("Foundation", UiTextStyle.Label)) == 2 &&
                UiWireCodec.RequiredContractVersion(new UiTooltip(new UiText("Help"), "Details")) == 3,
                "Identity support keeps the oldest contract for v1, v2 and v3 compositions.");
        }

        private static void IdentityWireBoundsAreStrict()
        {
            var tooLong = new string('\u00E9', 64) + "a";
            foreach (var invalid in new[] { "", " ", "Member\u0000", tooLong })
                BadPayload(ParticipantPayload(invalid));
            BadPayload(ParticipantPayload("member", style: 3));
            BadPayload(ParticipantPayload("member", showTalkState: 2));
            BadPayload(ParticipantPayload("member", identity: "Invalid"));
            BadPayload(ParticipantPayload("member", identity: new string('a', 65)));
            BadPayload(new byte[] { 60, 0, 1, 0xff, 0, 0, 1 });
            BadPayload(new byte[] { 60, 0, 0x81, 0, (byte)'a', 0, 0, 1 });
            BadPayload(ParticipantPayload("member").Concat(new byte[] { 0 }).ToArray());

            BadPayload(IdentityImagePayload(identity: ""));
            BadPayload(IdentityImagePayload(identity: "Invalid"));
            BadPayload(IdentityImagePayload(identity: new string('a', 65)));
            BadPayload(IdentityImagePayload(width: 35.99f));
            BadPayload(IdentityImagePayload(height: 35f));
            BadPayload(IdentityImagePayload(width: float.NaN));
            BadPayload(IdentityImagePayload(fit: 2));
            BadPayload(IdentityImagePayload(decorative: 2));
            BadPayload(IdentityImagePayload()[..^1]);
            BadPayload(IdentityImagePayload().Concat(new byte[] { 0 }).ToArray());

            var candidate = new UiCountdown(60, "Timer");
            foreach (var malformed in new UiNode[]
            {
                UiParticipants.For(new ParticipantId(tooLong)),
                UiParticipants.For(new ParticipantId("Broken\uD800")),
                UiImage.IdentityTinted(new UiImageRef("asset-pack", "emblem"), "Panel", new UiIdentityRef("sky")),
                UiImage.IdentityTinted(new UiImageRef("asset-pack", "emblem"), "Panel", new UiIdentityRef("sky"))
                    .WithWireMetadata(36f, 35f, AssetDigest),
            })
            {
                var tree = new UiColumn(candidate, malformed);
                var writer = new WorldWireWriter();
                Throws<ArgumentException>(() => UiWireCodec.Write(writer, tree, "pending", Envelope));
                Throws<ArgumentException>(() => UiWireCodec.Measure(tree, "pending", 32768, envelope: Envelope));
                Check(writer.Length == 0 && candidate.ClockEpoch == null,
                    "Invalid identity content is rejected before any encoding or clock commit.");
            }
        }

        private static void IdentityFramesMeasureBeforeWriting()
        {
            var image = UiImage.IdentityTinted(new UiImageRef("asset-pack", "emblem"), "Station emblem", new UiIdentityRef("sky"))
                .WithWireMetadata(96f, 48f, AssetDigest);
            var tree = new UiColumn(UiParticipants.For(new ParticipantId(new string('\u00E9', 64))), image);
            var actual = Encode(tree, Envelope);
            Check(UiWireCodec.Measure(tree, "", actual.Length, envelope: Envelope) == actual.Length,
                "Both K3 leaves count their exact bytes under the old envelope.");
            Throws<InvalidOperationException>(() => UiWireCodec.Measure(tree, "", actual.Length - 1, envelope: Envelope));

            var request = new UiSurfaceRequest("identity", "Identity", "", content: tree);
            var writer = new WorldWireWriter(32 * 1024);
            writer.Begin(10);
            writer.WriteString("example.ui");
            writer.WriteString("guest");
            writer.WriteVarUInt(128);
            writer.WriteVarUInt(16384);
            UiWireCodec.WriteTargetedSurfaceBody(writer, request, "", true, tree, "", retained: true, Envelope);
            Check(UiWireCodec.MeasureTargetedSurface("example.ui", "guest", 128, 16384, request, "", true,
                tree, "", retained: true, envelope: Envelope) == writer.Length,
                "K3 measurement includes the complete addressed frame.");
        }

        private static byte[] ParticipantPayload(string participant, string id = "", string identity = "",
            byte style = 0, byte showTalkState = 1) => Payload(writer =>
        {
            writer.WriteByte(60);
            writer.WriteString(id);
            writer.WriteString(participant);
            writer.WriteString(identity);
            writer.WriteByte(style);
            writer.WriteByte(showTalkState);
        });

        private static byte[] IdentityImagePayload(string id = "art", string label = "Station emblem",
            float width = 120f, float height = 64f, byte fit = 1, string identity = "sky", byte decorative = 0) => Payload(writer =>
        {
            writer.WriteByte(63);
            writer.WriteString(id);
            writer.WriteString("asset-pack");
            foreach (var value in AssetDigest) writer.WriteByte(value);
            writer.WriteString("emblem");
            writer.WriteString(label);
            writer.WriteSingle(width);
            writer.WriteSingle(height);
            writer.WriteByte(fit);
            writer.WriteString(identity);
            writer.WriteByte(decorative);
        });
    }
}
