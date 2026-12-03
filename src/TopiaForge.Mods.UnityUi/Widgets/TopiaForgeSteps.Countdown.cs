using System;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    internal sealed partial class TopiaForgeSteps
    {
        private sealed class StepCountdown
        {
            private static readonly string[] Cells = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", ":" };
            private readonly UiCountdown source;
            private readonly UiCountdownDisplay display;
            private readonly TMP_Text digits;
            private readonly Image? cue;
            private readonly int reservedCells;
            private TMP_FontAsset? measuredFont;
            private float measuredSize = -1f;
            private float measuredTracking;
            private float cellWidth;
            private float cellHeight;
            private UiThemeScheme? scheme;
            private UiPaintRole fill;

            internal StepCountdown(TopiaForgeContainer parent, UiCountdown source)
            {
                this.source = source;
                display = new UiCountdownDisplay(source);
                var caption = UiStepPresentation.CountdownLabel(source);
                if (caption.Length != 0)
                    Caption = CreateText(parent, "Step countdown label", caption, TopiaForgeTextStyle.Label, wrap: true);
                if (source.Thresholds != null)
                {
                    cue = CreateGraphic<Image>(parent, "Step countdown cue");
                    cue.enabled = false;
                }

                digits = CreateText(parent, "Step countdown digits", string.Empty, TopiaForgeTextStyle.Mono, wrap: false);
                digits.OnPreRenderText += AdvanceCells;
                reservedCells = UiCountdownFormatting.WriteDigits(int.MaxValue, source.Format, display.Digits);
                "0123456789::".AsSpan().CopyTo(display.Digits);
                digits.SetCharArray(display.Digits, 0, display.Digits.Length);
                digits.ForceMeshUpdate(ignoreActiveState: true);
            }

            internal TMP_Text? Caption { get; }
            internal UiLayoutExtent Extent => new UiLayoutExtent(cellWidth * reservedCells, cellHeight);

            internal void UseTypography(TopiaForgeResolvedTheme theme, float uiScale)
            {
                if (Caption != null) TopiaForgeTypography.ApplyControlText(Caption, theme, TopiaForgeTextStyle.Label, uiScale);
                TopiaForgeTypography.ApplyControlText(digits, theme, TopiaForgeTextStyle.Mono, uiScale);
                if (digits.font == measuredFont && digits.fontSize == measuredSize && digits.characterSpacing == measuredTracking)
                    return;

                measuredFont = digits.font;
                measuredSize = digits.fontSize;
                measuredTracking = digits.characterSpacing;
                cellWidth = 0f;
                cellHeight = 0f;
                foreach (var cell in Cells)
                {
                    var measured = digits.GetPreferredValues(cell);
                    cellWidth = Math.Max(cellWidth, measured.x);
                    cellHeight = Math.Max(cellHeight, measured.y);
                }
            }

            internal void Apply(UiStepPlacement placement, UiThemeScheme scheme, UiPaintRole fill)
            {
                this.scheme = scheme;
                this.fill = fill;
                if (Caption != null) Place(Caption.rectTransform, placement.CountdownLabel);
                Place(digits.rectTransform, placement.CountdownDigits);
                if (cue != null) Place(cue.rectTransform, placement.CountdownCue);
                PaintStatus();
            }

            internal void Refresh(double clock, string epoch)
            {
                var (digitsChanged, statusChanged) = display.Update(UiStepPresentation.Remaining(source, clock, epoch));
                if (digitsChanged) digits.SetCharArray(display.Digits, 0, display.Length);
                if (statusChanged) PaintStatus();
            }

            private void PaintStatus()
            {
                if (scheme == null) return;
                var ink = ToColor(scheme.ResolveForeground(display.Status.Tone, fill));
                if (Caption != null) Caption.color = ink;
                digits.color = ink;
                if (cue == null) return;
                var glyph = display.Status.Glyph;
                cue.enabled = glyph.HasValue;
                if (glyph is not { } symbol) return;
                cue.sprite = TopiaForgeSprites.Glyph(symbol);
                cue.color = ink;
            }

            private void AdvanceCells(TMP_TextInfo info)
            {
                var left = digits.rectTransform.rect.xMin;
                for (var index = 0; index < info.characterCount; index++)
                {
                    ref var character = ref info.characterInfo[index];
                    if (!character.isVisible) continue;
                    var origin = left + cellWidth * index;
                    var shift = origin - character.origin;
                    var vertices = info.meshInfo[character.materialReferenceIndex].vertices;
                    for (var vertex = character.vertexIndex; vertex < character.vertexIndex + 4; vertex++)
                        vertices[vertex].x += shift;
                    character.bottomLeft.x += shift;
                    character.bottomRight.x += shift;
                    character.topLeft.x += shift;
                    character.topRight.x += shift;
                    character.origin = origin;
                    character.xAdvance = origin + cellWidth;
                }
            }
        }
    }
}
