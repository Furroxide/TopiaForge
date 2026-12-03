using System;
using System.Linq;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiStepsWireTests
    {
        private const string Epoch = "e";
        private const string NextEpoch = "n";
        private const string Owner = "example.steps";
        private static readonly UiWireEnvelope Envelope = new UiWireEnvelope(Owner, new byte[32], 1, null, new byte[32]);

        internal static void Run()
        {
            ExactTypedFixtures();
            RefusesMalformedSteps();
            Console.WriteLine("K3 Steps wire passed exact absent, live and permanently expired fields, binding, framing and bounds.");
        }

        private static void ExactTypedFixtures()
        {
            var legacy = new UiCountdown(1.5d, "L", UiTone.Success, "legacy");
            var enhanced = new UiCountdown(2.5d, "E", UiTone.Accent, "tinted");
            var formatted = UiCountdown.WithFormat(3.5d, "T", UiCountdownFormat.HoursMinutesSeconds,
                new UiThresholds(10d, 5d), UiTone.Primary, "formatted");
            var steps = new UiSteps(new[]
            {
                new UiStep("A"),
                new UiStep("B", UiStepStatus.Active, "B detail", legacy),
                new UiStep("C", UiStepStatus.Done, countdown: enhanced),
                new UiStep("D", UiStepStatus.Failed, countdown: formatted),
            }, UiAxis.Vertical, "steps");

            Check(UiWireCodec.RequiredContractVersion(new UiColumn(new UiCard(steps))) == 4,
                "Nested tag 61 requires v4 and its authenticated envelope.");
            var golden = Golden(Epoch, expired: false);
            Check(UiWireCodec.Measure(steps, Epoch, golden.Length, envelope: Envelope) == golden.Length &&
                legacy.ClockEpoch == null && enhanced.ClockEpoch == null && formatted.ClockEpoch == null,
                "Measuring Steps at the exact byte budget leaves all authored deadlines unbound.");
            Refused(() => UiWireCodec.Write(new WorldWireWriter(), steps, Epoch), "Steps require the ownership envelope on send.");
            Refused(() => Read(Golden(Epoch, expired: false, includeEnvelope: false)), "Steps require the ownership envelope on read.");
            Check(Encode(steps, Epoch, retained: false).SequenceEqual(golden), "Live Steps use exact bytes and each oldest countdown tag.");
            var decoded = (UiSteps)Read(golden);
            Check(decoded is { Id: "steps", Direction: UiAxis.Vertical, Steps.Count: 4 } &&
                decoded.Steps[0] is { Label: "A", Status: UiStepStatus.Pending, Countdown: null, Detail: null } &&
                decoded.Steps[1] is
                {
                    Label: "B", Status: UiStepStatus.Active, Detail: "B detail",
                    Countdown: { Id: "legacy", Label: "L", Tone: UiTone.Success, EndsAt: 1.5d, ClockEpoch: Epoch, IsPermanentlyExpired: false },
                } && decoded.Steps[2].Countdown is { Id: "tinted", Tone: UiTone.Accent, EndsAt: 2.5d } &&
                decoded.Steps[3].Countdown is
                {
                    Id: "formatted", EndsAt: 3.5d, Format: UiCountdownFormat.HoursMinutesSeconds,
                    Thresholds.Critical: 5d, Tone: UiTone.Primary
                } &&
                Encode(decoded, Epoch, retained: false).SequenceEqual(golden),
                "Decoded live Steps preserve metadata, timer types, authored deadlines and exact round-trip bytes.");

            var stale = Golden(NextEpoch, expired: true);
            Check(UiWireCodec.Measure(steps, NextEpoch, stale.Length, retained: true, envelope: Envelope) == stale.Length &&
                Encode(steps, NextEpoch, retained: true).SequenceEqual(stale), "Expired Steps write fixed positive-zero deadlines and the new epoch.");
            Refused(() => Encode(steps, NextEpoch, retained: false), "A new composition cannot author an ended-epoch step timer.");
            Refused(() => Read(golden, NextEpoch), "The decoder still refuses stale live marker 1.");
            Refused(() => Read(stale), "The decoder still checks the current epoch of expired marker 2.");
            var expired = (UiSteps)Read(stale, NextEpoch);
            var timer = expired.Steps[3].Countdown!;
            var remaining = UiStepPresentation.Remaining(timer, 0d, NextEpoch);
            Check(expired.Steps.Skip(1).All(step => step.Countdown is { EndsAt: 0d, ClockEpoch: NextEpoch, IsPermanentlyExpired: true }) &&
                timer is { Label: "T", Tone: UiTone.Primary, Format: UiCountdownFormat.HoursMinutesSeconds, Thresholds.Critical: 5d } &&
                UiCountdownFormatting.Digits(UiCountdownFormatting.WholeSeconds(remaining), timer.Format) == "0:00:00" &&
                UiStatusPresentation.For(timer, remaining) is { Tone: UiTone.Danger, Glyph: UiGlyph.Cross },
                "Marker 2 is permanently expired, retaining typed formatting, authored tone, and the rendered zero cue.");
            Check(legacy.EndsAt == 1.5d && enhanced.EndsAt == 2.5d && formatted.EndsAt == 3.5d &&
                UiClockBinding.IsCurrent(steps, Epoch) && Encode(expired, NextEpoch, retained: true).SequenceEqual(stale),
                "Replay preserves the sticky receiver form and leaves the original author's epoch and deadline intact.");
            Check(!UiWireCodec.Invoke(expired, "formatted", ""), "A step timer offers no callback.");
        }

        private static void RefusesMalformedSteps()
        {
            Refused(() => Read(SingleStep(marker: 3)), "An unknown marker is refused before a countdown is read.");
            Refused(() => Read(SingleStep(count: 0)), "A zero-step frame is refused.");
            Refused(() => Read(SingleStep(count: 13)), "More than 12 steps are refused.");
            Refused(() => Read(SingleStep(direction: 2)), "An unknown direction is refused.");
            Refused(() => Read(SingleStep(status: 5)), "An unknown status is refused.");
            Refused(() => Read(SingleStep(label: new string('a', 33))), "A label exceeds its authored bound.");
            Refused(() => Read(SingleStep(detail: new string('a', 65))), "A detail exceeds its authored bound.");
            Refused(() => Read(SingleStep(label: "a\nb")), "A step with a multi-line label is refused.");
            Refused(() => Read(SingleStep(tag: 1)), "The nested form can contain countdown tags only.");
            Refused(() => Read(SingleStep(marker: 2, deadlineBits: 1)), "Expired frames require a fixed deadline bit pattern.");
            Refused(() => Read(SingleStep(marker: 2, deadlineBits: 0x8000000000000000UL)), "Expired frames refuse negative zero.");
            Refused(() => Read(SingleStep(tag: 34)), "An ordinary tone must use its oldest applicable countdown tag.");
            Refused(() => Read(SingleStep(tag: 43)), "An unformatted countdown must use its oldest applicable countdown tag.");
            var valid = SingleStep(marker: 0, count: 12, label: new string('x', 32), detail: new string('y', 64));
            Check(Read(valid) is UiSteps { Steps.Count: 12 } bounded && bounded.Steps.All(step => step.Countdown == null),
                "The absent form accepts exactly twelve rows at the character bounds.");
            Refused(() => Read(valid[..^1]), "Truncated marker is refused.");
            Refused(() => Read(valid.Append((byte)0).ToArray()), "Trailing data is refused.");
            Refused(() => Read(SingleStep(status: (byte)UiStepStatus.Active, count: 2, marker: 0)),
                "The canonical writer and decoder both forbid duplicate active steps.");
        }

        private static byte[] Golden(string epoch, bool expired, bool includeEnvelope = true) => Raw(writer =>
        {
            writer.WriteByte(61);
            writer.WriteString("steps");
            writer.WriteByte(1);
            writer.WriteByte(4);
            Step("A", 0, "");
            writer.WriteByte(0);
            Step("B", 1, "B detail");
            Timer(13, "legacy", 0x3FF8000000000000UL, "L", 1);
            Step("C", 2, "");
            Timer(34, "tinted", 0x4004000000000000UL, "E", 6);
            Step("D", 3, "");
            Timer(43, "formatted", 0x400C000000000000UL, "T", 5);

            void Step(string label, byte status, string detail)
            {
                writer.WriteString(label);
                writer.WriteByte(status);
                writer.WriteString(detail);
            }

            void Timer(byte tag, string id, ulong deadline, string label, byte tone)
            {
                writer.WriteByte(expired ? (byte)2 : (byte)1);
                writer.WriteByte(tag);
                if (tag == 13) writer.WriteByte(1);
                writer.WriteString(id);
                writer.WriteUInt64(expired ? 0UL : deadline);
                if (tag != 34) writer.WriteString(epoch);
                writer.WriteString(label);
                if (tag == 43)
                {
                    writer.WriteByte(2);
                    writer.WriteByte(1);
                    writer.WriteUInt64(0x4024000000000000UL);
                    writer.WriteUInt64(0x4014000000000000UL);
                    writer.WriteByte(0);
                }
                writer.WriteByte(tone);
                if (tag == 34) writer.WriteString(epoch);
            }
        }, includeEnvelope);

        private static byte[] SingleStep(byte marker = 1, byte count = 1, byte direction = 0, byte status = 0,
            byte tag = 13, ulong deadlineBits = 0, string label = "A", string detail = "") => Raw(writer =>
        {
            writer.WriteByte(61);
            writer.WriteString("");
            writer.WriteByte(direction);
            writer.WriteByte(count);
            for (var index = 0; index < count; index++)
            {
                writer.WriteString(label);
                writer.WriteByte(status);
                writer.WriteString(detail);
                writer.WriteByte(marker);
                if (marker == 0) continue;
                writer.WriteByte(tag);
                if (tag == 13) writer.WriteByte(1);
                writer.WriteString("");
                writer.WriteUInt64(deadlineBits);
                if (tag != 34) writer.WriteString(Epoch);
                writer.WriteString("T");
                if (tag == 43)
                {
                    writer.WriteByte(0);
                    writer.WriteByte(0);
                }
                writer.WriteByte(0);
                if (tag == 34) writer.WriteString(Epoch);
            }
        });

        private static byte[] Raw(Action<WorldWireWriter> body, bool includeEnvelope = true)
        {
            var writer = new WorldWireWriter();
            if (includeEnvelope)
            {
                writer.WriteByte(14);
                writer.WriteByte(1);
                writer.WriteString(Owner);
                for (var index = 0; index < 4; index++) writer.WriteUInt64(0);
                writer.WriteVarUInt(1);
                writer.WriteString("");
                for (var index = 0; index < 4; index++) writer.WriteUInt64(0);
            }
            body(writer);
            return writer.Segment.ToArray();
        }

        private static byte[] Encode(UiSteps steps, string epoch, bool retained)
        {
            var writer = new WorldWireWriter();
            var timed = retained ? UiWireCodec.WriteRetained(writer, steps, epoch, Envelope) :
                UiWireCodec.Write(writer, steps, epoch, Envelope);
            Check(timed, "Typed countdowns keep the payload epoch-bound even when permanently expired.");
            return writer.Segment.ToArray();
        }

        private static UiNode Read(byte[] bytes, string epoch = Epoch)
        {
            var reader = new WorldWireReader();
            reader.Reset(bytes);
            var node = UiWireCodec.ReadWithEnvelope(reader, static (_, _) => { }, epoch, out _);
            UiWireCodec.End(reader);
            return node ?? throw new InvalidOperationException("Expected a nonempty composition.");
        }

        private static void Refused(Action work, string message)
        {
            try { work(); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
