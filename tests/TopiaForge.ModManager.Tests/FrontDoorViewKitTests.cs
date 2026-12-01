using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The front door's views on the kit's own code, with no Unity player. The shipped UiHost, panel, widget chainers,
    /// anchors and layout calls run against GameObject and component stand-ins that parent, destroy and look components up
    /// as Unity does. The scenario first shows what the kit does with the calls the views make: Clear destroys a panel's own
    /// fill, ring and shadow with its content, and neither FixedWidth nor Dock gives a free element a size. Then it shows the
    /// views keep their decoration over a second Show, the corner card is laid out 600 wide around its content, and the
    /// curtain's tip is one centred line.
    /// </summary>
    internal static partial class FrontDoorViewKitTests
    {
        private static readonly string[] Kit =
        {
            "UiHost.cs", "UiHost.Accessibility.cs", "UiHost.Lifetime.cs", "TopiaForgeUiOptions.cs", "Runtime/TopiaForgeLayerSlot.cs",
            "Runtime/TopiaForgeLayers.cs", "Runtime/TopiaForgeDismissStack.cs", "Runtime/TopiaForgeComponents.cs", "Layout/TopiaForgeAnchors.cs",
            "Layout/TopiaForgeLayout.cs", "Widgets/TopiaForgeWidget.cs", "Widgets/TopiaForgePanel.cs", "Theme/TopiaForgeTheme.cs",
            "Theme/TopiaForgeResolvedTheme.cs", "Theme/TopiaForgeResolvedTheme.Packs.cs",
        };

        private static readonly string[] Views = { "MenuLayer.cs", "FrontDoorView.cs", "CornerCardView.cs", "LaunchCurtainView.cs" };

        private static readonly string[] Model =
        {
            "FrontDoor/FrontDoorModel.cs", "FrontDoor/FrontDoorText.cs", "FrontDoor/NativeModesGate.cs", "NativeModesDecision.cs",
            "FrontDoorChannels.cs", "LaunchContractValues.Tokens.cs",
        };

        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            var kit = Path.Combine(root, "src", "TopiaForge.Mods.UnityUi");
            var paths = Kit.Select(file => Path.Combine(kit, file))
                .Concat(Directory.EnumerateFiles(Path.Combine(kit, "Core"), "*.cs"))
                .Concat(Views.Select(file => Path.Combine(root, "src", "TopiaForge.ModManager", "FrontDoor", file)))
                .Concat(Model.Select(file => Path.Combine(root, "src", "TopiaForge.ModManager.Core", file)));
            var trees = paths.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path))
                .Append(CSharpSyntaxTree.ParseText(Boundaries, path: "FrontDoorKitBoundaries.cs"))
                .Append(CSharpSyntaxTree.ParseText(Scenario, path: "FrontDoorKitScenario.cs"));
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
            Console.WriteLine("FrontDoorViewKitTests passed: " + run());
        }
    }
}
