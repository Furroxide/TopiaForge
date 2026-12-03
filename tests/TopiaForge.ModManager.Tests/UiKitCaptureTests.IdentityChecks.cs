using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private static void VerifyParticipantBoard(UiTreeCapture capture, bool guest)
        {
            var states = new[]
            {
                UiParticipantTalkState.Idle, guest ? UiParticipantTalkState.Idle : UiParticipantTalkState.Talking,
                UiParticipantTalkState.MutedByYou, guest ? UiParticipantTalkState.Idle : UiParticipantTalkState.MutedByHost,
                guest ? UiParticipantTalkState.Idle : UiParticipantTalkState.VoiceOff,
                UiParticipantTalkState.Left, UiParticipantTalkState.Unknown,
            };
            foreach (var style in IdentityParticipantStyles)
                for (var index = 0; index < states.Length; index++)
                {
                    var state = states[index];
                    var id = IdentityGalleryPages.ParticipantIdFor(style, index);
                    var node = Row(capture, id);
                    var word = state switch
                    {
                        UiParticipantTalkState.Idle => style == UiParticipantStyle.Row ? "Idle" : null,
                        UiParticipantTalkState.Talking => "Talking",
                        UiParticipantTalkState.MutedByYou => "Muted",
                        UiParticipantTalkState.MutedByHost => "Muted by host",
                        UiParticipantTalkState.VoiceOff => "Voice off",
                        UiParticipantTalkState.Left => "Left",
                        UiParticipantTalkState.Unknown => "Unknown player",
                        _ => throw new InvalidOperationException("Unexpected fixture state."),
                    };
                    Check(node.Kind == nameof(UiParticipant) && node.State == state.ToString() && node.StateText == word,
                        "Each participant slot resolves its state from the capturing viewer.");
                    if (word != null)
                    {
                        Check(Child(capture, id, "ParticipantState").Text == word &&
                            Child(capture, id, "ParticipantStateGlyph").ContrastRatio >= 3f,
                            "Every visible state has a readable word and glyph across participant styles.");
                    }

                    if (style == UiParticipantStyle.Compact)
                        Check(!capture.Nodes.Any(child => child.Kind == "ParticipantName" &&
                            child.Path.StartsWith(node.Path + "/", StringComparison.Ordinal)),
                            "Compact keeps the participant name in its semantic label.");
                    if (index == 0)
                    {
                        Check(node.SemanticLabel.StartsWith(ParticipantMarkup, StringComparison.Ordinal) &&
                            (style == UiParticipantStyle.Compact || Child(capture, id, "ParticipantName").Text == ParticipantMarkup),
                            "Participant markup appears literally in the visible and semantic name.");
                    }
                    if (index == 1)
                    {
                        Check(node.SemanticLabel == LongParticipantName, "Ellipsis preserves the full semantic name.");
                        if (style != UiParticipantStyle.Compact)
                            Check(Child(capture, id, "ParticipantName").Text.EndsWith("…", StringComparison.Ordinal),
                                "A long painted name ends in an ellipsis.");
                    }
                    if (index == 5) Check(node.SemanticLabel == "Riley", "Left keeps the last observed name.");
                    if (index == 6) Check(node.SemanticLabel == "Unknown player", "Unknown keeps the viewer's opaque ID private.");
                }
            var ownChip = IdentityGalleryPages.ParticipantIdFor(UiParticipantStyle.Chip, guest ? 0 : 4);
            Check(Child(capture, ownChip, "ParticipantSelf").Text == "(you)",
                "The local Chip shows its own visible (you) suffix.");
        }

        private static void VerifyIdentitySwatches(UiTreeCapture capture, UiThemeDescriptor palette, bool high, float scale)
        {
            foreach (var entry in palette.Identities.Entries)
            {
                var id = "palette-" + entry.Id;
                var swatch = Row(capture, id);
                Check(swatch.Identity == entry.Id && swatch.IdentityNumber == entry.Number && swatch.StateText == null &&
                    swatch.IdentityPattern == UiThemePackParser.IdentityPatternName(entry.Pattern) && !swatch.UsedFallback,
                    "Every palette entry exposes its authored pattern and number with talk state hidden.");
                Check(Child(capture, id, "IdentitySwatch").FillColor == entry.Color.ToString() &&
                    Child(capture, id, "IdentityNumber").Text == entry.Number.ToString(CultureInfo.InvariantCulture),
                    "Swatches keep the exact authored color and a separate number.");
                var paintedPattern = capture.Nodes.FirstOrDefault(node => node.Kind == "IdentityPattern" &&
                    node.Path.StartsWith(swatch.Path + "/", StringComparison.Ordinal));
                Check(entry.Pattern == UiIdentityPattern.Solid ? paintedPattern == null :
                    paintedPattern != null && paintedPattern.InkColor == entry.PatternInk.ToString() &&
                        paintedPattern.ContrastRatio >= (high ? 4.5f : 3f),
                    "Only marked swatches paint a pattern, and its ink meets the contrast floor.");
                var edge = Child(capture, id, "IdentityBoundary");
                Check(edge.BorderWidthPixels is { } stroke && Math.Abs(stroke - (high ? 3f : 2f) * scale) < 0.02f,
                    "High contrast thickens the actual swatch boundary.");
            }

            var first = palette.Identities.Entries[0];
            var mask = IdentityGalleryPages.MaskId;
            Check(Row(capture, mask).Identity == first.Id && Child(capture, mask, "ImageSprite").InkColor == first.Color.ToString(),
                "The admitted mask uses the identity's exact color.");
            Check(Child(capture, mask, "IdentityImageBadge").IsRendered &&
                Child(capture, mask, "IdentityNumber").Text == first.Number.ToString(CultureInfo.InvariantCulture),
                "The admitted identity mask paints a separate number badge.");
        }

        private static void VerifyIdentityPaletteReport(UiThemeDescriptor descriptor, IdentityGalleryPalette report)
        {
            Check(report.Entries.Count == descriptor.Identities.Entries.Count && report.Pairs.Count == descriptor.Identities.Pairs.Count,
                "The Gallery report contains every swatch and every pair.");
            for (var index = 0; index < report.Entries.Count; index++)
            {
                var display = report.Entries[index];
                var entry = descriptor.Identities.Entries[index];
                Check(display.Id == entry.Id && display.Name == entry.Name && display.Number == entry.Number &&
                    display.Normal == Rgb(entry.Color) && display.Protanopia == Rgb(entry.GetColor(UiIdentityVision.Protanopia)) &&
                    display.Deuteranopia == Rgb(entry.GetColor(UiIdentityVision.Deuteranopia)) &&
                    display.Tritanopia == Rgb(entry.GetColor(UiIdentityVision.Tritanopia)),
                    "Every painted Gallery simulation RGB matches the registered palette report.");
            }
            for (var index = 0; index < report.Pairs.Count; index++)
            {
                var display = report.Pairs[index];
                var pair = descriptor.Identities.Pairs[index];
                Check(display.FirstId == pair.FirstId && display.SecondId == pair.SecondId &&
                    display.Normal == Math.Round(pair.Normal, 2) && display.Protanopia == Math.Round(pair.Protanopia, 2) &&
                    display.Deuteranopia == Math.Round(pair.Deuteranopia, 2) && display.Tritanopia == Math.Round(pair.Tritanopia, 2) &&
                    display.IsWeak == pair.IsWeak,
                    "Every displayed separation and weak-pair cue matches the registered palette report.");
            }

            static int Rgb(UiThemeColor color) => color.R << 16 | color.G << 8 | color.B;
        }

        private static object PaletteReport(UiThemeDescriptor theme) => new
        {
            theme.Id,
            canonicalSha256 = Convert.ToHexString(theme.Digest.Span),
            entries = theme.Identities.Entries.Select(entry => new
            {
                entry.Id,
                entry.Name,
                entry.Number,
                pattern = UiThemePackParser.IdentityPatternName(entry.Pattern),
                normal = entry.Color.ToString(),
                protanopia = entry.GetColor(UiIdentityVision.Protanopia).ToString(),
                deuteranopia = entry.GetColor(UiIdentityVision.Deuteranopia).ToString(),
                tritanopia = entry.GetColor(UiIdentityVision.Tritanopia).ToString(),
            }),
            pairs = theme.Identities.Pairs.Select(pair => new
            {
                pair.FirstId,
                pair.SecondId,
                normal = Math.Round(pair.Normal, 6),
                protanopia = Math.Round(pair.Protanopia, 6),
                deuteranopia = Math.Round(pair.Deuteranopia, 6),
                tritanopia = Math.Round(pair.Tritanopia, 6),
                pair.IsWeak,
            }),
        };

        private static object GoldenIdentityNode(UiCapturedNode node) => new
        {
            paint = GoldenNode(node),
            node.State,
            node.StateText,
            node.Identity,
            node.IdentityNumber,
            node.IdentityPattern,
        };
    }
}
