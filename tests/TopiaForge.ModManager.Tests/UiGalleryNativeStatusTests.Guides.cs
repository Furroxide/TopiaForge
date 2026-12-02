namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryNativeStatusTests
    {
        private const string NativeGuideCases = """
            using System;
            using System.Linq;
            using TMPro;
            using TopiaForge.ModManager;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.UI;

            public static partial class NativeStatusCases
            {
                public static void RunGuides()
                {
                    ReadStep();
                    ReadLog();
                    HorizontalScrollIsReachable();
                    Console.WriteLine("Native Steps and Log recorder preserved current marks, literal fields and only the painted log rows.");
                }

                private static void ReadStep()
                {
                    var deadline = UiCountdown.WithFormat(60d, "Window", UiCountdownFormat.MinutesSeconds,
                        new UiThresholds(10d, 3d), id: "step-clock");
                    var sequence = new UiSteps(new[] { new UiStep("Relay", UiStepStatus.Active, countdown: deadline) },
                        id: "sequence");
                    UiClockBinding.Bind(sequence, Epoch);
                    var stage = new Stage(sequence, "", direct: true);
                    var row = new RectTransform(stage.Widget, "Step 1", 106, 110, 380, 70);
                    var pair = Scheme.GetPair(UiPaintRole.Surface);
                    Plate(row, "Step fill", pair.Fill, 106, 110, 380, 70);
                    Plate(row, "Step active ring", pair.On, 110, 118, 28, 28);
                    var number = Label(row, "Step number", "1", UiTextStyle.Label, pair.On, 115, 122, 20);
                    Label(row, "Step label", "Relay", UiTextStyle.Label, pair.On, 148, 119, 95);
                    Label(row, "Step status", "Active", UiTextStyle.Caption, pair.On, 248, 119, 100);
                    var signal = Scheme.ResolveForeground(UiTone.Warning, UiPaintRole.Surface);
                    Label(row, "Step countdown label", "Window", UiTextStyle.Label, signal, 148, 150, 90);
                    var digits = Label(row, "Step countdown digits", "0:08", UiTextStyle.Mono, signal, 260, 150, 80);
                    var cue = new RectTransform(row, "Step countdown cue", 240, 150, 18, 18)
                        .Attach(new Image { color = new Color(signal), sprite = TopiaForgeSprites.Glyph(UiGlyph.Warning) });

                    Check(stage.Read(out var captured, out _) &&
                        captured!.Nodes.Any(node => node is { Kind: nameof(UiStep), StateText: "Active" }) &&
                        captured.Nodes.Any(node => node is { Kind: "StepNumber", Text: "1" }) &&
                        captured.Nodes.Any(node => node is { Kind: "StepCountdownDigits", Text: "0:08", RemainingSeconds: 8 }) &&
                        captured.Nodes.Any(node => node.Kind == "StepActiveRing") && captured.CheckAccessibility().Count == 0,
                        "The recorder observes the active word, numbered cue, ring and current countdown in the actual layout branch.");
                    number.enabled = false;
                    Check(!stage.Read(out _, out _), "An absent active number cannot count as a recorded cue.");
                    number.enabled = true;
                    digits.text = "0:07";
                    Check(!stage.Read(out _, out _), "Stale countdown digits do not arm a capture.");
                    var critical = Scheme.ResolveForeground(UiTone.Danger, UiPaintRole.Surface);
                    digits.text = "0:00";
                    digits.color = cue.color = new Color(critical);
                    cue.sprite = TopiaForgeSprites.Glyph(UiGlyph.Cross);
                    Check(stage.Read(out var stale, out _, clockEpoch: "later") &&
                        stale!.Nodes.Any(node => node is { Kind: "StepCountdownDigits", RemainingSeconds: 0, Text: "0:00" }),
                        "The same observed Step captures zero after its bound epoch changes.");
                }

                private static void ReadLog()
                {
                    var entry = new UiLogEntry(70d, "<b>Gate</b> clear", new UiSpeaker("Ivo"),
                        tags: new[] { new UiLogTag("Warning", UiPaintRole.Warning) }, id: "gate");
                    var log = new UiLog(new[] { new UiLogEntry(61d, "Old", id: "old"), entry,
                        new UiLogEntry(80d, "Relay heard", id: "relay") }, 60d, visibleRows: 2, id: "events");
                    var stage = new Stage(log, "Log", direct: true);
                    var pair = Scheme.GetPair(UiPaintRole.Surface);
                    Plate(stage.Widget, "Log fill", pair.Fill, 100, 100, 400, 100);
                    var rows = new RectTransform(stage.Widget, "Log rows", 106, 106, 380, 88);
                    var gate = new RectTransform(rows, "Log row", 106, 108, 380, 40);
                    var relay = new RectTransform(rows, "Log row", 106, 149, 380, 40) { anchoredPosition = new Vector2(0f, -40f) };
                    Label(gate, "Log time", "0:10", UiTextStyle.Label, pair.On, 109, 115, 64);
                    Label(gate, "Log speaker", "Ivo:", UiTextStyle.Label, pair.On, 175, 115, 52);
                    var literal = Label(gate, "Log text", entry.Text, UiTextStyle.Body, pair.On, 229, 115, 130);
                    var roles = Scheme.GetPair(UiPaintRole.Warning);
                    var tag = new RectTransform(gate, "Log tag", 362, 111, 116, 34);
                    Plate(tag, "Log tag fill", roles.Fill, 362, 111, 116, 34);
                    Label(tag, "Log tag label", "Warning", UiTextStyle.Label, roles.On, 366, 115, 106);
                    Label(relay, "Log time", "0:20", UiTextStyle.Label, pair.On, 110, 156, 62);
                    Label(relay, "Log text", "Relay heard", UiTextStyle.Body, pair.On, 172, 156, 160);

                    Check(stage.Read(out var captured, out _) && captured!.Nodes.Where(node => node.Kind == nameof(UiLogEntry))
                        .Select(node => node.Id).SequenceEqual(new[] { "gate", "relay" }) &&
                        captured.Nodes.Any(node => node is { Kind: "LogText", Text: "<b>Gate</b> clear" }) &&
                        captured.Nodes.Any(node => node is { Kind: "LogTag", Text: "Warning" }) &&
                        captured.Nodes.All(node => node.Kind != "LogViewport") && captured.CheckAccessibility().Count == 0,
                        "The static HUD captures only the latest pooled rows with literal text, elapsed time and contrast-checked tags.");
                    literal.richText = true;
                    Check(!stage.Read(out _, out _), "A rich-text toggle cannot pass as a literal log entry.");
                    literal.richText = false;
                    literal.overflowMode = TextOverflowModes.Ellipsis;
                    literal.truncation = 7;
                    Check(stage.Read(out var shortened, out _) && shortened!.Nodes.Any(node =>
                        node.Kind == "LogText" && node.Text == "<b>Gate…" && node.SemanticLabel == entry.Text &&
                        node.TextHeightPixels >= 20f) && shortened.CheckAccessibility().Count == 0,
                        "Native HUD capture observes the ellipsized paint and preserves the full semantic label at the readable size.");
                    relay.anchoredPosition = default;
                    Check(!stage.Read(out _, out _), "Duplicate native row positions cannot claim two distinct entries.");
                }

                private static void HorizontalScrollIsReachable()
                {
                    var aperture = new UiCaptureRect(100f, 100f, 350f, 80f);
                    var scrollBody = new UiCaptureRect(100f, 100f, 1150f, 80f);
                    var longLine = new UiCaptureRect(140f, 110f, 1090f, 40f);
                    var reveal = new UiGalleryCaptureClip(longLine);
                    reveal.Apply(aperture, aperture, scrollBody, horizontalScroll: true);
                    reveal.Apply(new UiCaptureRect(0f, 0f, 1920f, 1080f));
                    Check(reveal.HasVisibleArea && reveal.ScrollClipped && !reveal.FixedClipped,
                        "The actual recorder distinguishes a fully reachable horizontal line from fixed clipping.");
                    var fixedMask = new UiGalleryCaptureClip(longLine);
                    fixedMask.Apply(aperture, aperture, scrollBody);
                    Check(fixedMask.FixedClipped && !fixedMask.ScrollClipped,
                        "The same horizontal geometry without a scroll path remains a clipping error.");
                }

                private static void Plate(RectTransform parent, string name, UiThemeColor fill, float x, float y, float w, float h) =>
                    new RectTransform(parent, name, x, y, w, h).Attach(new TopiaForgeRoundedImage { color = new Color(fill) });
            }
            """;
    }
}
