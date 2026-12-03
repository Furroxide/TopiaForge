using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiStepsNativeTests
    {
        internal static void RunConnectionConsumer(string root)
        {
            var native = CSharpParseOptions.Default.WithPreprocessorSymbols("TOPIAFORGE_LOADER_TRUST_DIALOGS");
            var screens = Path.Combine(root, "src/TopiaForge.ModManager/Multiplayer/Screens");
            var overlay = Path.Combine(root, "src/TopiaForge.ModManager/Overlay/Multiplayer");
            var widgets = Path.Combine(root, "src/TopiaForge.Mods.UnityUi/Widgets");
            var screensSource = File.ReadAllText(Path.Combine(screens, "IMultiplayerScreens.cs"));
            var port = CSharpSyntaxTree.ParseText(screensSource).GetRoot().DescendantNodes()
                .OfType<InterfaceDeclarationSyntax>().Single(declaration => declaration.Identifier.ValueText == "IConnectingScreen");
            var trustedOverlay = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(overlay, "ConnectingOverlay.cs")), native);
            var height = trustedOverlay.GetRoot().DescendantNodes().OfType<VariableDeclaratorSyntax>()
                .Single(field => field.Identifier.ValueText == "PreferredScrollHeight").Initializer!.Value;
            var geometry = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(widgets, "TopiaForgeOverlay.cs")));
            var width = geometry.GetRoot().DescendantNodes().OfType<PropertyDeclarationSyntax>()
                .Single(property => property.Identifier.ValueText == "TrustedScrollContentWidth");
            var sources = new[]
            {
                Path.Combine(screens, "ConnectingSteps.cs"),
                Path.Combine(screens, "ConnectingStepProgress.cs"),
                Path.Combine(overlay, "ConnectingOverlaySteps.cs"),
                Path.Combine(widgets, "TopiaForgeSteps.cs"),
                Path.Combine(widgets, "TopiaForgeSteps.Countdown.cs"),
            }.Select(File.ReadAllText).Concat(new[]
            {
                Boundary,
                "using System.Collections.Generic; namespace TopiaForge.ModManager.Sessions { " + port + " }",
                NativeConnectionScenario
                    .Replace("PREFERRED_SCROLL_HEIGHT", height.ToString(), StringComparison.Ordinal)
                    .Replace("TRUSTED_SCROLL_WIDTH_PROPERTY", width.ToString(), StringComparison.Ordinal),
            }).Select(text => CSharpSyntaxTree.ParseText(text, native));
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
                throw new InvalidOperationException("The connection Steps did not compile against the kit boundary. " +
                    string.Join("\n", result.Diagnostics.Where(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var proof = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.ModManager.Tests.ConnectionStepsProof", true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
            try { proof.Invoke(null, null); }
            catch (TargetInvocationException failure) when (failure.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(failure.InnerException).Throw();
            }
            Console.WriteLine("Connection Steps passed scroll geometry, late progress, theme repaint and 4,096 allocation-free retained binds.");
        }

        private const string NativeConnectionScenario = """
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Linq;
            using TMPro;
            using TopiaForge.ModManager.Sessions;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;

            namespace TopiaForge.ModManager.Tests
            {
                internal static class ConnectionStepsProof
                {
                    internal static void Run()
                    {
                        var host = new UiHost(1f);
                        var parent = new TopiaForgeContainer(host, new GameObject("Scroll content"));
                        var status = parent.CreateChild("Existing status");
                        var view = new ConnectingOverlaySteps(parent);
                        var screen = new Screen();
                        var theme = new TopiaForgeResolvedTheme(UiThemePackParser.Default, high: false);
                        var wide = new Viewport(1920d, 1080d).TrustedScrollContentWidth;
                        view.Bind(screen, wide, theme);
                        var slot = parent.Go.Part("Connection steps");
                        var first = slot.Part("Progress");
                        if (first.Children.Count != ConnectingSteps.Count ||
                            first.Children.Select(card => card.Rect.Bounds.Y).Distinct().Count() != ConnectingSteps.Count ||
                            first.Children.Any(card => card.Rect.Bounds.Right > 620d || card.Rect.Bounds.Width != 620d))
                            throw new InvalidOperationException("Every connection step uses a complete vertical row within the padded scroll width.");
                        // The remaining body height covers the existing status and password controls.
                        if (slot.Rect.Bounds.Height + 134d > PREFERRED_SCROLL_HEIGHT)
                            throw new InvalidOperationException("A roomy connection scroll body leaves room below the seven steps.");
                        if (Text(first, ConnectingStep.LoadingWorld, "status") != "Skipped" ||
                            Text(first, ConnectingStep.Synchronizing, "status") != "Active" ||
                            Text(first, ConnectingStep.Synchronizing, "detail") != "Receiving the world")
                            throw new InvalidOperationException("The native connection stepper exposes the real loading and synchronization statuses.");

                        screen.Details[(int)ConnectingStep.Synchronizing] = "3/7";
                        view.Bind(screen, wide, theme);
                        var updated = slot.Part("Progress");
                        if (ReferenceEquals(first, updated) || Text(updated, ConnectingStep.Synchronizing, "detail") != "3/7" ||
                            parent.Go.Part("Existing status") != status.Go)
                            throw new InvalidOperationException("A late progress detail replaces only the stepper subtree.");
                        var roomy = new Viewport(1920d, 1080d);
                        for (var i = 0; i < 64; i++) view.Bind(screen, roomy.TrustedScrollContentWidth, theme);
                        var before = GC.GetAllocatedBytesForCurrentThread();
                        for (var i = 0; i < 4096; i++) view.Bind(screen, roomy.TrustedScrollContentWidth, theme);
                        if (GC.GetAllocatedBytesForCurrentThread() - before != 0 || !ReferenceEquals(updated, slot.Part("Progress")))
                            throw new InvalidOperationException("A settled native connection bind retains the same subtree and allocates zero bytes.");

                        var shortViewport = new Viewport(596d, 230d);
                        if (new Viewport(36d, 230d).TrustedScrollContentWidth != 0f ||
                            new Viewport(596d, 230d, trusted: false).TrustedScrollContentWidth != 0f ||
                            new Viewport(596d, 230d, padding: 52).TrustedScrollContentWidth != 496f)
                            throw new InvalidOperationException("Trusted scroll width clamps to zero and uses the actual panel padding.");
                        var high = new TopiaForgeResolvedTheme(UiThemePackParser.Default, high: true);
                        view.Bind(screen, shortViewport.TrustedScrollContentWidth, high);
                        if (!ReferenceEquals(updated, slot.Part("Progress")) ||
                            updated.Children.Any(card => card.Rect.Bounds.Width != 500d))
                            throw new InvalidOperationException("A narrower high-contrast viewport remeasures the current connection steps.");
                        view.Bind(screen, new Viewport(106d, 230d).TrustedScrollContentWidth, high);
                        if (ContainerBoundary.IsShown(slot))
                            throw new InvalidOperationException("An unfit stepper must leave the status and actions visible.");
                        view.Bind(screen, wide, high);
                        if (!ContainerBoundary.IsShown(slot) || !ReferenceEquals(updated, slot.Part("Progress")))
                            throw new InvalidOperationException("A wider viewport restores the same connection steps.");
                    }

                    private static string Text(GameObject progress, ConnectingStep step, string part) =>
                        progress.Part("Step " + ((int)step + 1).ToString(CultureInfo.InvariantCulture))
                            .Part("Step " + part).Observe<TMP_Text>().text;

                    private sealed class Viewport
                    {
                        private readonly Column? trustedLayout;
                        private readonly UiLayoutExtent panelSize;

                        internal Viewport(double width, double height, int padding = 48, bool trusted = true)
                        {
                            panelSize = UiOverlayLayout.Clamp(new UiLayoutExtent(680d, float.MaxValue),
                                new UiLayoutExtent(width, height), 18f);
                            trustedLayout = trusted ? new Column(new Padding(padding)) : null;
                        }

                        TRUSTED_SCROLL_WIDTH_PROPERTY

                        private sealed record Column(Padding padding);
                        private sealed record Padding(int horizontal);
                    }

                    private sealed class Screen : IConnectingScreen
                    {
                        internal readonly string[] Details =
                            { "Finding the host", "Relay", "", "", "", "Receiving the world", "" };
                        public IReadOnlyList<string> StepLabels { get; } =
                            new[] { "RESOLVING", "CONNECTING", "AUTHENTICATING", "VERIFYING MODS", "LOADING WORLD", "SYNCHRONIZING", "SPAWNING" };
                        public ConnectingSteps Steps => new(1, (int)ConnectingStep.Synchronizing, -1, false, 1 << (int)ConnectingStep.LoadingWorld);
                        public string DetailOf(int step) => Details[step];
                        public bool IsVisible => true;
                        public string Title => string.Empty;
                        public string StatusText => string.Empty;
                        public bool NeedsPassword => false;
                        public string PasswordError => string.Empty;
                        public void SubmitPassword(string value) { }
                        public bool HasFailed => false;
                        public string FailureTitle => string.Empty;
                        public string FailureMessage => string.Empty;
                        public IReadOnlyList<string> FailureLines => Array.Empty<string>();
                        public string HostSays => string.Empty;
                        public bool CanRetry => false;
                        public void Retry() { }
                        public bool CanOpenLauncher => false;
                        public void OpenLauncher() { }
                        public bool CanCopyDetails => false;
                        public void CopyDetails() { }
                        public bool CanTrust => false;
                        public void Trust() { }
                        public bool CanCancel => true;
                        public void Cancel() { }
                        public void Dismiss() { }
                    }
                }
            }

            namespace TopiaForge.Mods.UnityUi
            {
                internal static class ContainerBoundary
                {
                    private static readonly Dictionary<GameObject, GameObject> Parents = new();
                    private static readonly HashSet<GameObject> Hidden = new();

                    internal static TopiaForgeContainer Stack(this TopiaForgeContainer parent, string name)
                    {
                        var child = parent.CreateChild(name);
                        Parents.Add(child.Go, parent.Go);
                        return child;
                    }
                    internal static void SetShown(this TopiaForgeContainer view, bool shown)
                    {
                        if (shown) Hidden.Remove(view.Go);
                        else Hidden.Add(view.Go);
                    }
                    internal static bool IsShown(GameObject view) => !Hidden.Contains(view);
                    internal static void Destroy(this TopiaForgeContainer view)
                    {
                        Parents[view.Go].Children.Remove(view.Go);
                        Parents.Remove(view.Go);
                        Hidden.Remove(view.Go);
                    }
                    internal static void FixedHeight(this TopiaForgeContainer view, float height) =>
                        view.Rect.Bounds = new UiLayoutRect(0, 0, 0, height);
                }
            }
            """;
    }
}
