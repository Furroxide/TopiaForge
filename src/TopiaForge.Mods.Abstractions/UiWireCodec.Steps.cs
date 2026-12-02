using System;

namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        private const byte StepsTag = 61;
        private const byte StepCountdownAbsent = 0;
        private const byte StepCountdownLive = 1;
        private const byte StepCountdownExpired = 2;

        private static void WriteSteps(IUiWireWriter writer, UiSteps steps, string clockEpoch, bool retained, ref bool timed)
        {
            LayoutHeader(writer, StepsTag, steps);
            writer.WriteByte((byte)steps.Direction);
            writer.WriteByte((byte)steps.Steps.Count);
            for (var index = 0; index < steps.Steps.Count; index++)
            {
                var step = steps.Steps[index];
                Text(writer, step.Label);
                writer.WriteByte((byte)step.Status);
                Text(writer, step.Detail ?? string.Empty);
                if (step.Countdown is not { } countdown)
                {
                    writer.WriteByte(StepCountdownAbsent);
                    continue;
                }

                var expired = retained && (countdown.IsPermanentlyExpired ||
                    countdown.ClockEpoch is { } bound && !StringComparer.Ordinal.Equals(bound, clockEpoch));
                writer.WriteByte(expired ? StepCountdownExpired : StepCountdownLive);
                WriteCountdown(writer, countdown, clockEpoch, expired ? 0d : countdown.EndsAt);
                // Both forms carry the current epoch in the typed payload.
                timed = true;
            }
        }

        private sealed partial class Decoder
        {
            private UiSteps ReadSteps(int depth)
            {
                var id = LayoutId();
                var direction = (UiAxis)Byte(r, (byte)UiAxis.Vertical);
                var count = Byte(r, UiSteps.MaximumSteps);
                if (count == 0) throw Bad();
                var steps = new UiStep[count];
                for (var index = 0; index < steps.Length; index++)
                {
                    var label = Text(r, UiStep.MaximumLabelLength);
                    var status = (UiStepStatus)Byte(r, (byte)UiStepStatus.Skipped);
                    var detail = Text(r, UiStep.MaximumDetailLength);
                    steps[index] = new UiStep(label, status, detail, ReadStepCountdown(depth));
                }
                return new UiSteps(steps, direction, id);
            }

            private UiCountdown? ReadStepCountdown(int depth)
            {
                var marker = Byte(r, StepCountdownExpired);
                if (marker == StepCountdownAbsent) return null;
                CountNode(depth + 1);
                var tag = Byte(r);
                if (tag is not (LegacyCountdownTag or EnhancedCountdownTag or FormattedCountdownTag)) throw Bad();
                var countdown = ReadCountdown(tag, expired: marker == StepCountdownExpired);
                if (tag != CountdownTag(countdown)) throw Bad();
                return countdown;
            }
        }
    }
}
