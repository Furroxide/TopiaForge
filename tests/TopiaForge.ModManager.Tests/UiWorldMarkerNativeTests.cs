using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiWorldMarkerNativeTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            const string native = "src/TopiaForge.ModManager/WorldMarkers/";
            const string kit = "src/TopiaForge.Mods.UnityUi/";
            var files = new[]
            {
                native + "UnityWorldMarkerCamera.cs",
                native + "UnityWorldMarkerScene.cs",
                native + "UnityWorldMarkerAppearance.cs",
                native + "UnityWorldMarkerScope.cs",
                native + "UnityWorldMarkerLease.cs",
                native + "UnityWorldMarkerHub.cs",
                native + "UnityUiHudPlacement.Markers.cs",
                native + "MultiplayerPresence.WorldMarkers.cs",
                "src/TopiaForge.ModManager/Multiplayer/Presentation/UiMarkerDelivery.cs",
                kit + "Core/TopiaForgeLayerBands.cs",
                kit + "Text/TopiaForgeTypographyMetrics.cs",
                kit + "Widgets/TopiaForgeWorldMarkerView.cs",
                kit + "Widgets/TopiaForgeWorldMarkerView.Layout.cs",
                "tests/Shared/AllocationProbe.cs",
            };
            var syntax = files.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file)), path: file))
                .Append(CSharpSyntaxTree.ParseText(UnityBoundary, path: "MarkerUnityBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(HostBoundary, path: "MarkerHostBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(Scenarios, path: "MarkerNativeScenarios.cs"));
            var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
            var references = platform.Append(typeof(UiNode).Assembly.Location)
                .Where(path =>
                {
                    var name = Path.GetFileName(path);
                    return !name.StartsWith("Unity", StringComparison.Ordinal) && name is not "Unity.TextMeshPro.dll"
                        and not "TopiaForge.ModManager.dll" and not "TopiaForge.ModManager.Core.dll"
                        and not "TopiaForge.Mods.UnityUi.dll" and not "TopiaForge.ModManager.Tests.dll";
                })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", syntax, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var emit = compilation.Emit(bytes);
            if (!emit.Success)
                throw new InvalidOperationException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var run = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.ModManager.MarkerNativeProbe", throwOnError: true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
            run.CreateDelegate<Action>()();
        }
    }
}
