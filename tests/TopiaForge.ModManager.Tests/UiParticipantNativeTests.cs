using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            const string kit = "src/TopiaForge.Mods.UnityUi/";
            var sources = new[]
            {
                kit + "Widgets/TopiaForgeParticipantView.cs",
                kit + "Widgets/TopiaForgeParticipantView.Layout.cs",
                kit + "Widgets/TopiaForgeIdentitySwatch.cs",
                kit + "Widgets/TopiaForgeIdentitySwatchView.cs",
                kit + "Rendering/TopiaForgeIdentityPatternGraphic.cs",
                kit + "Rendering/TopiaForgeRoundedImage.cs",
                kit + "Layout/TopiaForgeAnchors.cs",
                kit + "Core/TopiaForgeCorner.cs",
                kit + "Text/TopiaForgeTypography.cs",
                kit + "Text/TopiaForgeTypographyMetrics.cs",
                "tests/Shared/AllocationProbe.cs",
            };
            var trees = sources.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file)), path: file))
                .Append(CSharpSyntaxTree.ParseText(Boundaries, path: "ParticipantNativeBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(WidgetScenarios, path: "ParticipantNativeScenarios.cs"))
                .Append(CSharpSyntaxTree.ParseText(StandaloneSwatchScenarios, path: "StandaloneSwatchScenarios.cs"));
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("UnityEngine", StringComparison.Ordinal) &&
                    Path.GetFileName(path) != "TopiaForge.Mods.UnityUi.dll")
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.Mods.UnityUi", trees, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var emit = compilation.Emit(bytes);
            if (!emit.Success)
                throw new InvalidOperationException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
            var run = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.ModManager.ParticipantNativeProbe", true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
            ((Action)run.CreateDelegate(typeof(Action)))();
        }
    }
}
