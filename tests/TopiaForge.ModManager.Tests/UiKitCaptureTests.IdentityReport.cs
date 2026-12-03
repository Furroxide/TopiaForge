using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private static SortedDictionary<string, GoldenCase> CaptureIdentityReport()
        {
            var root = Program.FindRepoRoot();
            const string shared = "src/TopiaForge.Mods.Testing/";
            const string toolkit = "src/TopiaForge.Mods.UnityUi/";
            var files = new[]
            {
                "mods/TopiaForge.UiGallery/IdentityGalleryReport.cs",
                "mods/TopiaForge.UiGallery/Pages/IdentityGalleryPalette.cs",
                toolkit + "Core/TopiaForgeTokens.cs",
                toolkit + "Core/TopiaForgeWindowMath.cs",
                shared + "UiCapturedNode.cs",
                shared + "UiCaptureViewport.cs",
                shared + "UiTreeCapture.cs",
                "tests/fixtures/ui-kit/identity-report/ToolkitBoundary.cs",
                "tests/fixtures/ui-kit/identity-report/ReferenceCapture.cs",
                "tests/fixtures/ui-kit/identity-report/CaptureCases.cs",
            };
            var options = new CSharpParseOptions(preprocessorSymbols: new[] { "TOPIAFORGE_NATIVE_CAPTURE" });
            var sources = files.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, path)), options, path));
            var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
            var references = platform.Append(typeof(UiNode).Assembly.Location)
                .Where(path =>
                {
                    var name = Path.GetFileName(path);
                    return !name.StartsWith("UnityEngine", StringComparison.Ordinal) &&
                        name != "TopiaForge.Mods.UnityUi.dll" &&
                        name != "TopiaForge.ModManager.Tests.dll";
                })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", sources, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var image = new MemoryStream();
            var emit = compilation.Emit(image);
            Check(emit.Success, "The real imperative Gallery report compiles against the headless toolkit boundary. " +
                string.Join("\n", emit.Diagnostics.Where(item => item.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var run = Assembly.Load(image.ToArray()).GetType("IdentityReportCaptureCases", throwOnError: true)!.GetMethod("Run")!;
            try
            {
                var observed = (SortedDictionary<string, (int Snapshots, int VisibleGroups, string TreeSha256)>)run.Invoke(null, null)!;
                var reports = new SortedDictionary<string, GoldenCase>(StringComparer.Ordinal);
                foreach (var (key, capture) in observed)
                    reports.Add(key, new GoldenCase(capture.Snapshots, capture.VisibleGroups, capture.TreeSha256));
                return reports;
            }
            catch (TargetInvocationException failure) { throw failure.InnerException!; }
        }
    }
}
