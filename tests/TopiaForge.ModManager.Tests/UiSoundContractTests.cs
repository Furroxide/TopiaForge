using System;
using System.Linq;
using System.Text;
using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiSoundContractTests
    {
        private const string Horn = """
            {"id":"wave.start","bundlePath":"ui/audio/wave-start.bundle","assetName":"horn",
             "licensePath":"LICENSES/cues.txt","category":"notification","label":"horn"}
            """;
        private const string Style = """
            {"id":"wave","target":"stinger","radius":"card","cue":"wave.start"}
            """;
        private static readonly byte[] Package = Enumerable.Repeat((byte)9, 32).ToArray();
        private static readonly byte[] Fingerprint = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

        internal static void Run()
        {
            PackGrammarAndDigest();
            ExactOneShotWire();
            AudioClipLimitsAndReceipt();
            Console.WriteLine("K4 sound contracts passed for exact delivery fields, theme grammar and hash-bound AudioClip metadata.");
        }

        private static void PackGrammarAndDigest()
        {
            var empty = UiThemePackParser.Parse("""{"schema":1,"id":"sound-pack"}"""u8).Value!;
            var explicitEmpty = UiThemePackParser.Parse("""{"schema":1,"id":"sound-pack","sounds":[]}"""u8).Value!;
            var baseline = Theme(Horn, Style).Value!;
            var explicitGain = Theme(Horn.Replace("\"label\":\"horn\"", "\"label\":\"horn\",\"volume\":1", StringComparison.Ordinal), Style).Value!;
            var quieter = Theme(Horn.Replace("\"label\":\"horn\"", "\"label\":\"horn\",\"volume\":0.8", StringComparison.Ordinal), Style).Value!;
            var alternate = Theme(Horn.Replace("\"notification\"", "\"alert\"", StringComparison.Ordinal), Style).Value!;
            var namedOnly = Theme(Horn, string.Empty).Value!;
            Check(baseline.MinimumWireVersion == UiWireCodec.PolishContractVersion &&
                baseline.FindSound("wave.start") is { Category: UiSoundCategory.Notification, Label: "horn", Volume: 1f } &&
                baseline.Styles["wave"].Component.Cue == "wave.start" &&
                baseline.Digest.Span.SequenceEqual(explicitGain.Digest.Span) &&
                !baseline.Digest.Span.SequenceEqual(quieter.Digest.Span) &&
                !baseline.Digest.Span.SequenceEqual(alternate.Digest.Span) &&
                !baseline.Digest.Span.SequenceEqual(namedOnly.Digest.Span) &&
                empty.MinimumWireVersion == UiWireCodec.FoundationContractVersion &&
                empty.Digest.Span.SequenceEqual(explicitEmpty.Digest.Span),
                "Effective audio fields are hashed, explicit default gain is stable, and empty declarations retain the old digest.");

            var component = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(
                "{\"schema\":1,\"id\":\"sounds\",\"sounds\":[" + Horn + "],\"components\":{\"stinger\":{" +
                "\"radius\":\"card\",\"border\":\"strong\",\"shadow\":\"card\",\"cue\":\"wave.start\"}}}"));
            Check(component.Value?.Components[UiThemeTarget.Stinger].Cue == "wave.start",
                "The pack-level default stinger can bind its own declared cue.");
            Check(!Theme(Horn, Style.Replace("wave.start", "unknown", StringComparison.Ordinal)).Succeeded &&
                !Theme(Horn, Style.Replace("stinger", "card", StringComparison.Ordinal)).Succeeded &&
                !Theme(Horn.Replace("notification", "feedback", StringComparison.Ordinal), Style).Succeeded &&
                !Theme(Horn.Replace("notification", "Notification", StringComparison.Ordinal), "").Succeeded &&
                !Theme(Horn + "," + Horn, "").Succeeded &&
                !Theme(Horn.Replace("\"label\":\"horn\"", "\"label\":\"\\nf Horn\"", StringComparison.Ordinal), "").Succeeded &&
                !Theme(Horn.Replace("\"label\":\"horn\"", "\"label\":\"" + new string('a', 49) + "\"", StringComparison.Ordinal), "").Succeeded &&
                !Theme(Horn.Replace("\"label\":\"horn\"", "\"label\":\"horn\",\"volume\":1.01", StringComparison.Ordinal), "").Succeeded,
                "Duplicate IDs and invalid cue ownership, category, label and gain fail normalization.");
            var entries = Enumerable.Range(0, 33).Select(i => Horn.Replace("wave.start", "cue." + i, StringComparison.Ordinal));
            Check(!Theme(string.Join(",", entries), "").Succeeded, "A pack cannot declare a 33rd sound.");
        }

        private static OperationResult<UiThemeDescriptor> Theme(string sounds, string style) =>
            UiThemePackParser.Parse(Encoding.UTF8.GetBytes(
                "{\"schema\":1,\"id\":\"sound-pack\",\"sounds\":[" + sounds + "],\"styles\":[" + style + "]}"));

        private static void ExactOneShotWire()
        {
            var envelope = new UiWireEventEnvelope("example.sound", Package, null, new byte[32]);
            var expected = new WorldWireWriter();
            expected.WriteString("example.sound");
            foreach (var octet in Package) expected.WriteByte(octet);
            expected.WriteString(string.Empty);
            for (var index = 0; index < 32; index++) expected.WriteByte(0);
            expected.WriteString("survival");
            foreach (var octet in Fingerprint) expected.WriteByte(octet);
            expected.WriteString("wave.start");
            var actual = new WorldWireWriter();
            var cue = new UiSoundRef("survival", "wave.start", Fingerprint);
            UiWireCodec.WriteSoundCue(actual, envelope, cue);
            Check(actual.Segment.AsSpan().SequenceEqual(expected.Segment.AsSpan()), "SoundCue frames the pack, 32 digest bytes and cue ID in order.");

            var read = new WorldWireReader();
            read.Reset(actual.Segment.AsSpan().ToArray());
            var recovered = UiWireCodec.ReadSoundCue(read, out var recoveredEnvelope);
            Check(recovered.Equals(cue) && recovered.DescriptorDigest.Span.SequenceEqual(Fingerprint) &&
                recoveredEnvelope.OwnerPackageId == envelope.OwnerPackageId &&
                recoveredEnvelope.PackageDigest.Span.SequenceEqual(Package),
                "The event admits the exact package and reference fingerprint.");
            var fresh = new WorldWireWriter();
            Refused(() => UiWireCodec.WriteSoundCue(fresh, envelope, new UiSoundRef("survival", "wave.start")));
            Check(fresh.Length == 0, "An unprepared cue fails before the event writer changes.");
            var bytes = actual.Segment.AsSpan().ToArray();
            read.Reset(bytes[..^1]);
            Refused(() => UiWireCodec.ReadSoundCue(read, out _));
            read.Reset(bytes.Concat(new byte[] { 0 }).ToArray());
            Refused(() => UiWireCodec.ReadSoundCue(read, out _));
        }

        private static void AudioClipLimitsAndReceipt()
        {
            Check(UiSoundClipInfo.TryCreate(176400, 1, 22050, out var eightSeconds) && eightSeconds.DecodedBytes == 705600 &&
                UiSoundClipInfo.TryCreate(196608, 2, 48000, out var maximum) && maximum.DecodedBytes == 1572864 &&
                !UiSoundClipInfo.TryCreate(176401, 1, 22050, out _) &&
                !UiSoundClipInfo.TryCreate(196609, 2, 48000, out _) &&
                !UiSoundClipInfo.TryCreate(10, 3, 44100, out _) &&
                !UiSoundClipInfo.TryCreate(10, 1, 22049, out _) &&
                !UiSoundClipInfo.TryCreate(10, 1, 48001, out _),
                "Duration, decoded memory, channel count and sample rate are independently bounded.");
            var hash = new string('A', 64);
            var valid = Receipt(hash, sampleCount: 27600, decodedBytes: 110400);
            var admitted = UiBundleReceipt.Parse(valid, hash);
            Check(admitted.DecodedSoundBytes == 110400 && admitted.TryGetSound("horn", out var record) &&
                record.Clip is { SampleCount: 27600, SampleRate: 48000, Channels: 1 } &&
                record.LicenseSha256 == hash && !admitted.TryGetFont("horn", out _),
                "The receipt resolves the actual AudioClip and keeps the signed notice and observed PCM dimensions.");
            Refused(() => UiBundleReceipt.Parse(Receipt(hash, sampleCount: 27600, decodedBytes: 110399), hash));
            Refused(() => UiBundleReceipt.Parse(valid, new string('B', 64)));
        }

        private static byte[] Receipt(string digest, int sampleCount, int decodedBytes) =>
            Encoding.UTF8.GetBytes($$"""
                {
                  "schema": 1, "bundleSha256": "{{digest}}", "editorVersion": "6000.0.23f1",
                  "textures": [], "sprites": [], "fonts": [],
                  "sounds": [{"assetName":"horn","sampleCount":{{sampleCount}},"channels":1,"sampleRate":48000,
                      "decodedBytes":{{decodedBytes}},"sourceSha256":"{{digest}}","license":"CC0-1.0","licenseSha256":"{{digest}}"}]
                }
                """);

        private static void Refused(Action action)
        {
            try { action(); }
            catch (Exception error) when (error is UiThemeDataException or InvalidOperationException or ArgumentException)
            {
                return;
            }
            throw new InvalidOperationException("Expected strict sound admission to refuse the supplied bytes.");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
