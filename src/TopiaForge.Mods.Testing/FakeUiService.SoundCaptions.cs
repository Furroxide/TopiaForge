using System;
using System.Collections.Generic;
using System.Globalization;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService
    {
        private const int MaximumSoundCaptions = 3;
        private const long SoundCaptionMilliseconds = 2_000;

        private float StackSoundCaptions(ToastFrame frame, List<UiCapturedNode>? draws = null)
        {
            var bottom = frame.Bottom;
            var captions = soundViewer.Captions;
            if (!soundViewer.Settings.SoundCaptions || captions == null) return bottom;
            var overflow = soundViewer.ReadCaptionOverflow(MotionTime);
            for (var slot = 0; slot < captions.Length; slot++)
            {
                var caption = captions[slot];
                if (caption == null || caption.ExpiresAt <= MotionTime) continue;
                var size = caption.Measure(frame, overflow);
                overflow = 0;
                if (frame.Width <= 0f || size.Height > bottom) continue;
                var y = bottom - size.Height;
                if (draws != null) PaintSoundCaption(draws, slot, caption.PaintText, frame, size, y);
                bottom = y - ToastGap * frame.Scale;
            }
            return bottom;
        }

        private void PaintSoundCaption(List<UiCapturedNode> draws, int slot, string text, ToastFrame frame, ToastMeasure size, float y)
        {
            var theme = UiThemePackParser.Default;
            var colors = theme.SelectScheme(hud: true, Accessibility.HighContrast);
            var pair = colors.GetPair(UiPaintRole.Raised);
            var panel = new UiCaptureRect(toastViewport.Width - frame.Margin - frame.Width, y, frame.Width, size.Height);
            var bounds = new UiCaptureRect(panel.X + ToastInsetX * frame.Scale, y + (size.Height - size.Label.Height) / 2f,
                size.Label.Width, size.Label.Height);
            var path = "/sound-caption/" + slot.ToString(CultureInfo.InvariantCulture);
            draws.Add(new UiCapturedNode(path, null, "SoundCaption", panel,
                new UiCaptureNodeContent(string.Empty, text, 0f, 0f, UiCaptureNodeFlags.RequiresLabel),
                new UiCaptureNodePaint(null, pair.Fill, Math.Min(theme.Shape.Control * frame.Scale, size.Height * .5f),
                    (Accessibility.HighContrast ? 3f : 2f) * frame.Scale, 0f, 0f),
                theme.Id, false, true, false, false));

            var role = theme.GetText(UiTextStyle.Label);
            var expected = role.ReferenceSize * frame.ReadableScale;
            var observed = ResolveTextMetrics(theme, role.Font).PredictHeight(expected);
            var painted = role.IsUppercase ? size.Text.ToUpperInvariant() : size.Text;
            draws.Add(new UiCapturedNode(path + "/label", null, "SoundCaptionLabel", bounds,
                new UiCaptureNodeContent(painted, text, observed, expected, UiCaptureNodeFlags.RequiresLabel),
                new UiCaptureNodePaint(pair.On, pair.Fill), theme.Id, false, true, !panel.Contains(bounds), false));
        }

        private sealed partial class FakeSoundViewer
        {
            internal FakeSoundCaption?[]? Captions { get; private set; }
            private int overflowCount;
            private int overflowSlots;

            internal int ReadCaptionOverflow(long now)
            {
                if (overflowSlots == 0 || Captions is not { } captions) return 0;
                for (var slot = 0; slot < captions.Length; slot++)
                    if ((overflowSlots & (1 << slot)) != 0 && captions[slot] is { } caption && caption.ExpiresAt > now)
                        return overflowCount;
                return 0;
            }

            internal void ShowCaption(FakeUiThemePackage owner, UiSoundRef cue, string label, long now)
            {
                var captions = Captions ??= new FakeSoundCaption?[MaximumSoundCaptions];
                for (var slot = 0; slot < captions.Length; slot++)
                {
                    if (captions[slot] is not { } prior || prior.ExpiresAt > now) continue;
                    captions[slot] = null;
                    overflowSlots &= ~(1 << slot);
                }
                if (overflowSlots == 0) overflowCount = 0;
                var empty = -1;
                for (var slot = 0; slot < captions.Length; slot++)
                {
                    var entry = captions[slot];
                    if (entry == null)
                    {
                        if (empty < 0) empty = slot;
                        continue;
                    }
                    if (ReferenceEquals(owner, entry.Owner) && cue.Equals(entry.Cue))
                    {
                        entry.Extend(label, now);
                        return;
                    }
                }

                if (empty >= 0) captions[empty] = new FakeSoundCaption(owner, cue, label, now);
                else
                {
                    overflowSlots = (1 << MaximumSoundCaptions) - 1;
                    if (overflowCount < int.MaxValue) overflowCount++;
                }
            }

            internal void ClearCaptions()
            {
                if (Captions != null) Array.Clear(Captions, 0, Captions.Length);
                overflowCount = 0;
                overflowSlots = 0;
            }
        }

        private sealed class FakeSoundCaption
        {
            private ToastMeasure measured;
            private float scale, readableScale, width;
            private int repeat;
            private int measuredOverflow;

            internal FakeSoundCaption(FakeUiThemePackage owner, UiSoundRef cue, string label, long now)
            {
                Owner = owner;
                Cue = cue;
                Extend(label, now);
            }

            internal FakeUiThemePackage Owner { get; }
            internal UiSoundRef Cue { get; }
            private FakeToast Toast { get; set; } = null!;
            internal string PaintText { get; private set; } = string.Empty;
            internal long ExpiresAt { get; private set; }

            internal void Extend(string label, long now)
            {
                repeat = Math.Min(int.MaxValue - 1, repeat) + 1;
                var text = repeat == 1 ? "♪ " + label : "♪ " + label + " ×" + repeat.ToString(CultureInfo.InvariantCulture);
                Toast = new FakeToast(text, UiTone.Neutral);
                ExpiresAt = now > long.MaxValue - SoundCaptionMilliseconds ? long.MaxValue : now + SoundCaptionMilliseconds;
                scale = 0f;
            }

            internal ToastMeasure Measure(ToastFrame frame, int overflow)
            {
                if (scale == frame.Scale && readableScale == frame.ReadableScale && width == frame.Width &&
                    measuredOverflow == overflow) return measured;
                scale = frame.Scale;
                readableScale = frame.ReadableScale;
                width = frame.Width;
                measuredOverflow = overflow;
                PaintText = overflow == 0 ? Toast.Message : Toast.Message + " +" + overflow.ToString(CultureInfo.InvariantCulture);
                return measured = frame.Measure(overflow == 0 ? Toast : new FakeToast(PaintText, UiTone.Neutral));
            }
        }
    }
}
