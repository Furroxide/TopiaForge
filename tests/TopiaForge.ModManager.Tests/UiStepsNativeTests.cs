using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiStepsNativeTests
    {
        internal static void Run()
        {
            var widgets = Path.Combine(Program.FindRepoRoot(), "src/TopiaForge.Mods.UnityUi/Widgets");
            var sources = new[] { "TopiaForgeSteps.cs", "TopiaForgeSteps.Countdown.cs" }
                .Select(path => File.ReadAllText(Path.Combine(widgets, path)))
                .Concat(new[] { Boundary, Scenarios }).Select(text => CSharpSyntaxTree.ParseText(text));
            var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
            var references = platform.Append(typeof(UiStep).Assembly.Location).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(path => !Path.GetFileName(path).StartsWith("Unity", StringComparison.Ordinal) &&
                    Path.GetFileName(path) != "TopiaForge.Mods.UnityUi.dll")
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", sources, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var result = compilation.Emit(bytes);
            if (!result.Success)
                throw new InvalidOperationException("The Steps widget failed to compile against the native boundary. " +
                    string.Join("\n", result.Diagnostics.Where(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var proof = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.ModManager.Tests.NativeStepsProof", true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
            try { proof.Invoke(null, null); }
            catch (TargetInvocationException failure) when (failure.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(failure.InnerException).Throw();
            }
            Console.WriteLine("Native Steps passed measured wrapping, all status marks, epoch timers and 8,192 allocation-free frame updates.");
        }

        private const string Scenarios = """
            using System;
            using System.Globalization;
            using System.Linq;
            using System.Text;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager.Tests
            {
                internal static class NativeStepsProof
                {
                    internal static void Run()
                    {
                        WrapsTwelveMeasuredSteps();
                        StacksAndPaintsTheResolvedComponent();
                        TimerUsesTheAdmittedEpochAndTabularDigits();
                        ReducedMotionAndSettledUpdatesAreStable();
                    }

                    private static void WrapsTwelveMeasuredSteps()
                    {
                        var entries = Enumerable.Range(1, 12).Select(number =>
                            new UiStep("Gate " + number.ToString(CultureInfo.InvariantCulture))).ToArray();
                        var node = new UiSteps(entries);
                        var wide = new Board(node, UiThemePackParser.Default, scale: 1f);
                        var constrained = new Board(node, UiThemePackParser.Default, scale: 2f);
                        wide.Layout(1700d);
                        var bounds = constrained.Layout(820d);
                        Check(wide.Root.Children.Select(card => card.Rect.Bounds.Y).Distinct().Count() == 1 &&
                            constrained.Root.Children.Select(card => card.Rect.Bounds.Y).Distinct().Count() == 2,
                            "Twelve measured horizontal steps must wrap before a label loses room at scale two.");
                        Check(constrained.Root.Children.Count == 12 && constrained.Root.Children.All(card =>
                            bounds.Contains(card.Rect.Bounds) && card.Part("Step label").Observe<TMP_Text>().fontSize == 18f),
                            "Every wrapped step keeps its box and the readable Label size.");
                        for (var index = 0; index < entries.Length; index++)
                        {
                            var card = constrained.Root.Children[index];
                            var text = card.Part("Step label").Observe<TMP_Text>();
                            Check(card.Name == "Step " + (index + 1).ToString(CultureInfo.InvariantCulture) &&
                                text.text == entries[index].Label && text.rectTransform.Bounds.Width >= text.GetPreferredValues(text.text).x,
                                "Wrapping preserves the authored order and the full measured label width.");
                        }

                        try
                        {
                            constrained.Layout(28d);
                        }
                        catch (UiLayoutException failure) when (failure.Failure == UiLayoutFailure.ClippedContent) { return; }
                        throw new InvalidOperationException("An impossibly narrow step must fail protected composition measurement.");
                    }

                    private static void StacksAndPaintsTheResolvedComponent()
                    {
                        const string authored = "{\"schema\":1,\"id\":\"steps-paint\",\"components\":{\"steps\":{\"radius\":\"pill\",\"border\":\"standard\",\"shadow\":\"card\"}}}";
                        var descriptor = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(authored)).Value!;
                        var steps = new UiSteps(new[]
                        {
                            new UiStep("Long sequence entry needs wrap", detail: "<b>Check the pump</b>"),
                            new UiStep("Read", UiStepStatus.Active),
                            new UiStep("Set", UiStepStatus.Done),
                            new UiStep("Test", UiStepStatus.Failed),
                            new UiStep("Record", UiStepStatus.Skipped),
                        }, UiAxis.Vertical);
                        foreach (var high in new[] { false, true })
                        foreach (var hud in new[] { false, true })
                        {
                            var board = new Board(steps, descriptor, scale: 0.75f, high: high, hud: hud);
                            var bounds = board.Layout(198d);
                            var cues = new[] { "Step number", "Step number", "Step glyph", "Step glyph", "Step dash" };
                            var words = new[] { "Pending", "Active", "Done", "Failed", "Skipped" };
                            var previousBottom = 0d;
                            for (var index = 0; index < words.Length; index++)
                            {
                                var card = board.Root.Children[index];
                                var frame = card.Rect.Bounds;
                                var status = card.Part("Step status").Observe<TMP_Text>();
                                var mark = card.Part(cues[index]).Observe<Graphic>();
                                var border = card.Part("Step boundary").Observe<TopiaForgeRoundedImage>();
                                var shadow = card.Part("Step shadow").Observe<TopiaForgeRoundedImage>();
                                Check(frame.Y >= previousBottom && bounds.Contains(frame),
                                    "Vertical steps stack in order and reserve their shadow area.");
                                previousBottom = frame.Bottom + (high ? 0d : 8d);
                                Check(status.text == words[index] && mark.enabled && !mark.raycastTarget &&
                                    UiThemeColors.Contrast(status.color.Kit, board.Scheme.GetPair(UiPaintRole.Surface).Fill) >= (high ? 7 : 4.5),
                                    "Every step status paints its word and an independent readable mark.");
                                Check(border.enabled && border.Stroke == (high ? 3f : 2f) &&
                                    Near(border.Radius, Math.Min(frame.Width, frame.Height) / 2) &&
                                    border.color.Kit.Equals(board.Scheme.ResolveBoundary(UiPaintRole.Raised)) && shadow.enabled == !high,
                                    "The Steps theme target controls the actual radius, border and high-contrast shadow.");
                            }
                            Check(board.Root.Part("Step 1").Part("Step number").Observe<TMP_Text>().text == "1" &&
                                board.Root.Part("Step 2").Part("Step number").Observe<TMP_Text>().text == "2" &&
                                board.Root.Part("Step 3").Part("Step glyph").Observe<Image>().sprite == UiGlyph.Check &&
                                board.Root.Part("Step 4").Part("Step glyph").Observe<Image>().sprite == UiGlyph.Cross,
                                "Pending and active are numbered, Done is Check and Failed is Cross.");

                            var label = board.Root.Part("Step 1").Part("Step label").Observe<TMP_Text>();
                            var detail = board.Root.Part("Step 1").Part("Step detail").Observe<TMP_Text>();
                            Check(label.rectTransform.Bounds.Height > label.fontSize && Near(label.fontSize * .75, 18d) &&
                                label.textWrappingMode == TextWrappingModes.Normal,
                                "A constrained step wraps a long name at its readable size.");
                            Check(!detail.richText && !detail.parseCtrlCharacters && detail.text == "<b>Check the pump</b>",
                                "Step detail is laid out as literal plain text.");
                        }
                    }

                    private static void TimerUsesTheAdmittedEpochAndTabularDigits()
                    {
                        var cases = new[]
                        {
                            (UiCountdownFormat.Seconds, "62", "10", "5", "0"),
                            (UiCountdownFormat.MinutesSeconds, "1:02", "0:10", "0:05", "0:00"),
                            (UiCountdownFormat.HoursMinutesSeconds, "0:01:02", "0:00:10", "0:00:05", "0:00:00"),
                        };
                        foreach (var (format, start, warning, critical, zero) in cases)
                        {
                            var countdown = UiCountdown.WithFormat(62.8d, "Window", format, new UiThresholds(10, 5));
                            UiClockBinding.Bind(countdown, "initial");
                            var node = new UiSteps(new[] { new UiStep("Gate", UiStepStatus.Active, countdown: countdown) });
                            var board = new Board(node, UiThemePackParser.Default);
                            board.Clock = 1.4d;
                            board.Layout(320d);
                            var card = board.Root.Part("Step 1");
                            var digits = card.Part("Step countdown digits").Observe<TMP_Text>();
                            var caption = card.Part("Step countdown label").Observe<TMP_Text>();
                            var cue = card.Part("Step countdown cue").Observe<Image>();
                            Check(digits.Digits == start && digits.Role == TopiaForgeTextStyle.Mono &&
                                caption.Role == TopiaForgeTextStyle.Label && !cue.enabled &&
                                caption.rectTransform.Bounds.Bottom <= digits.rectTransform.Bounds.Y,
                                "The step paints the K2 format and distinct readable Label and Mono roles.");
                            digits.Render();
                            var cell = digits.GetPreferredValues("0").x;
                            for (var i = 0; i < digits.Mesh.characterCount; i++)
                                Check(Near(digits.Mesh.characterInfo[i].origin, i * cell) &&
                                    Near(digits.Mesh.meshInfo[0].vertices[i * 4].x, i * cell),
                                    "Step countdown digits use stable tabular cells in the actual mesh callback.");

                            var atRest = digits.DigitWrites;
                            board.Clock = 1.41d;
                            board.Driver.Pump();
                            Check(digits.DigitWrites == atRest, "The countdown rewrites digits only on a whole-second change.");
                            board.Clock = 52.85d;
                            board.Driver.Pump();
                            Check(digits.Digits == warning && cue.enabled && cue.sprite == UiGlyph.Warning &&
                                digits.color.Kit.Equals(board.Scheme.ResolveForeground(UiTone.Warning, UiPaintRole.Surface)),
                                "The countdown warning uses an actual glyph and readable ink.");
                            board.Clock = 57.85d;
                            board.Driver.Pump();
                            Check(digits.Digits == critical && cue.sprite == UiGlyph.Cross,
                                "The countdown reaches the danger cue on the exact remaining-time threshold.");
                            board.Epoch = "replacement";
                            board.Clock = 0d;
                            board.Driver.Pump();
                            Check(digits.Digits == zero && ReferenceEquals(node.Steps[0].Countdown, countdown),
                                "An ended step epoch renders the original format at zero on its retained tree.");
                        }
                    }

                    private static void ReducedMotionAndSettledUpdatesAreStable()
                    {
                        var cutoff = UiCountdown.WithFormat(40d, "Window", UiCountdownFormat.MinutesSeconds);
                        var steps = new UiSteps(new[] { new UiStep("Gate", UiStepStatus.Active, countdown: cutoff) });
                        var board = new Board(steps, UiThemePackParser.Default);
                        Time.unscaledTimeAsDouble = 0d;
                        board.Layout(320d);
                        var card = board.Root.Part("Step 1");
                        var ring = card.Part("Step active ring").Observe<TopiaForgeRoundedImage>();
                        var first = ring.Stroke;
                        var color = ring.color;
                        Time.unscaledTimeAsDouble = .75d;
                        board.Driver.Pump();
                        Check(ring.enabled && ring.Stroke > first && ring.color == color && color.A == 255,
                            "The active ring breathes without fading or affecting layout.");
                        board.Host.EffectiveMotion = 0f;
                        board.Driver.Pump();
                        Check(!ring.enabled && card.Part("Step number").Observe<TMP_Text>().text == "1" &&
                            card.Part("Step status").Observe<TMP_Text>().text == "Active",
                            "Reduced motion hides the breathing ring and keeps the Active cues.");
                        var digits = card.Part("Step countdown digits").Observe<TMP_Text>();
                        var bufferWrites = digits.DigitWrites;
                        var visibilityWrites = ring.VisibilityWrites;
                        for (var i = 0; i < 512; i++) board.Driver.Pump();
                        var before = GC.GetAllocatedBytesForCurrentThread();
                        for (var i = 0; i < 4096; i++) board.Driver.Pump();
                        var settled = GC.GetAllocatedBytesForCurrentThread() - before;
                        Check(settled == 0 && digits.DigitWrites == bufferWrites && ring.VisibilityWrites == visibilityWrites,
                            "Settled native Steps frames allocate 0 bytes and make no repeated paint writes.");

                        board.Host.EffectiveMotion = 1f;
                        before = GC.GetAllocatedBytesForCurrentThread();
                        for (var i = 0; i < 4096; i++)
                        {
                            Time.unscaledTimeAsDouble = i * 0.016d;
                            board.Driver.Pump();
                        }
                        var animated = GC.GetAllocatedBytesForCurrentThread() - before;
                        Check(animated == 0, "The active ring animates without managed allocation.");
                        board.Driver.Destroy();
                        board.Clock = 39d;
                        board.Driver.Pump();
                        Check(digits.DigitWrites == bufferWrites, "A destroyed driver releases its step updates.");
                    }

                    private sealed class Board
                    {
                        private readonly UiSteps source;
                        private readonly UiThemeDescriptor descriptor;
                        private readonly TopiaForgeResolvedTheme theme;
                        private readonly TopiaForgeSteps view;
                        private TopiaForgeStepsDriver? driver;

                        internal Board(UiSteps source, UiThemeDescriptor descriptor, float scale = 1f, bool high = false, bool hud = false)
                        {
                            this.source = source;
                            this.descriptor = descriptor;
                            theme = new TopiaForgeResolvedTheme(descriptor, high);
                            Host = new UiHost(scale);
                            var parent = new TopiaForgeContainer(Host, Root);
                            Scheme = descriptor.SelectScheme(hud, high);
                            view = new TopiaForgeSteps(parent, source, () => Clock, () => Epoch);
                        }

                        internal GameObject Root { get; } = new GameObject("Steps");
                        internal UiHost Host { get; }
                        internal UiThemeScheme Scheme { get; }
                        internal double Clock { get; set; }
                        internal string Epoch { get; set; } = "initial";
                        internal TopiaForgeStepsDriver Driver => driver ??= Root.Observe<TopiaForgeStepsDriver>();

                        internal UiLayoutRect Layout(double maximumWidth)
                        {
                            var result = UiLayoutEngine.Arrange(source, UiLayoutConstraints.Loose(maximumWidth, double.PositiveInfinity),
                                (_, limits, _) => view.Measure(limits, theme, descriptor));
                            var bounds = result.Placements[0].Bounds;
                            view.Apply(bounds, UiPaintRole.Raised, Scheme, theme, descriptor);
                            return bounds;
                        }
                    }

                    private static bool Near(double actual, double expected) => Math.Abs(actual - expected) < .001d;
                    private static void Check(bool condition, string message)
                    {
                        if (!condition) throw new InvalidOperationException(message);
                    }
                }
            }
            """;
    }
}
