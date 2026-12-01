using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The front door's views on the kit's own code, with no Unity player. The shipped UiHost, panel, modal, widget chainers,
    /// anchors and layout calls run against GameObject and component stand-ins that parent, destroy and look components up
    /// as Unity does, with a small layout solver written from Unity's documented auto-layout behaviour (see Layout for what
    /// it leaves out). The scenario first shows what the kit does with the calls the views make: Clear destroys a panel's own
    /// fill, ring and shadow with its content, neither FixedWidth nor Dock gives a free element a size, a panel in a column
    /// takes no height, and FixedWidth leaves a column flexible. Then it solves every surface the four views build and checks
    /// the rects: panels hold their content, nothing overlaps, the corner card is 600 wide at (40, 40), and the curtain's tip
    /// is one line.
    /// </summary>
    internal static partial class FrontDoorViewKitTests
    {
        private static readonly string[] Kit =
        {
            "UiHost.cs", "UiHost.Accessibility.cs", "UiHost.Lifetime.cs", "TopiaForgeUiOptions.cs", "Runtime/TopiaForgeLayerSlot.cs",
            "Runtime/TopiaForgeLayers.cs", "Runtime/TopiaForgeDismissStack.cs", "Runtime/TopiaForgeComponents.cs", "Layout/TopiaForgeAnchors.cs",
            "Layout/TopiaForgeLayout.cs", "Layout/TopiaForgeModalColumn.cs", "Widgets/TopiaForgeWidget.cs", "Widgets/TopiaForgePanel.cs",
            "Widgets/TopiaForgeModal.cs", "Theme/TopiaForgeTheme.cs", "Theme/TopiaForgeResolvedTheme.cs", "Theme/TopiaForgeResolvedTheme.Packs.cs",
        };

        private static readonly string[] Views =
        {
            "MenuLayer.cs", "FittedPanels.cs", "FrontDoorView.cs", "CornerCardView.cs", "LaunchCurtainView.cs", "NativeModesNotice.cs",
        };

        private static readonly string[] Model =
        {
            "FrontDoor/FrontDoorModel.cs", "FrontDoor/FrontDoorText.cs", "FrontDoor/NativeModesGate.cs", "NativeModesDecision.cs",
            "FrontDoorChannels.cs", "LaunchContractValues.Tokens.cs",
        };

        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            var kit = Path.Combine(root, "src", "TopiaForge.Mods.UnityUi");
            var views = Path.Combine(root, "src", "TopiaForge.ModManager", "FrontDoor");
            var paths = Kit.Select(file => Path.Combine(kit, file))
                .Concat(Directory.EnumerateFiles(Path.Combine(kit, "Core"), "*.cs"))
                .Concat(Views.Select(file => Path.Combine(views, file)))
                .Concat(Model.Select(file => Path.Combine(root, "src", "TopiaForge.ModManager.Core", file)));
            var trees = paths.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path))
                .Append(CSharpSyntaxTree.ParseText(Boundaries, path: "FrontDoorKitBoundaries.cs"))
                .Append(CSharpSyntaxTree.ParseText(Layout, path: "FrontDoorKitLayout.cs"))
                .Append(CSharpSyntaxTree.ParseText(KitStandIns, path: "FrontDoorKitStandIns.cs"))
                .Append(CSharpSyntaxTree.ParseText(Scenario, path: "FrontDoorKitScenario.cs"))
                .Append(CSharpSyntaxTree.ParseText(ScenarioChecks, path: "FrontDoorKitScenario.Checks.cs"));
            // The kit, the views and their model come from source; Unity is the stand-ins above.
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("Unity", StringComparison.Ordinal)
                    && Path.GetFileName(path) is not ("TopiaForge.Mods.UnityUi.dll" or "TopiaForge.ModManager.dll" or "TopiaForge.ModManager.Core.dll"))
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.Mods.UnityUi", trees, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                    optimizationLevel: OptimizationLevel.Release, nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var emit = compilation.Emit(bytes);
            if (!emit.Success)
                throw new InvalidOperationException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
            var scenario = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.Mods.UnityUi.FrontDoorKitScenario", throwOnError: true)!;
            var run = (Func<string>)scenario.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.CreateDelegate(typeof(Func<string>));
            var outcome = run();

            // The scenario solves every surface the views build today; a panel added later must be fitted as well.
            foreach (var view in Views.Where(view => view is not ("MenuLayer.cs" or "FittedPanels.cs")))
            {
                if (File.ReadAllText(Path.Combine(views, view)).Contains(".Panel(", StringComparison.Ordinal))
                    throw new InvalidOperationException(view + " builds a panel without FittedPanel; a bare panel takes no height in a column.");
            }

            Console.WriteLine("FrontDoorViewKitTests passed: " + outcome);
        }
    }
}
