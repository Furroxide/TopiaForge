using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionNativeTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            var paths = new[]
            {
                "src/TopiaForge.Mods.UnityUi/Core/TopiaForgeEasing.cs",
                "src/TopiaForge.Mods.UnityUi/Motion/TopiaForgeTween.cs",
                "src/TopiaForge.Mods.UnityUi/Motion/TopiaForgeTransitionGroup.cs",
                "src/TopiaForge.Mods.UnityUi/Motion/TopiaForgeTransitionPaint.cs",
                "src/TopiaForge.Mods.UnityUi/Motion/TopiaForgeSurfaceMotion.cs",
                "src/TopiaForge.Mods.UnityUi/Motion/TopiaForgeSurfaceMotion.Observation.cs",
                "src/TopiaForge.ModManager/UnityUiLayoutRenderer.Motion.cs",
                "src/TopiaForge.ModManager/UnityUiSurface.Motion.cs",
                "src/TopiaForge.ModManager/UiGalleryRecorder/UiGalleryNativeTree.Motion.cs",
                "src/TopiaForge.ModManager/UiGalleryRecorder/UiGalleryNativeTree.MotionHud.cs",
                "src/TopiaForge.ModManager/UiGalleryRecorder/UnityUiGalleryCaptureDriver.cs",
                "src/TopiaForge.Mods.Testing/UiCaptureViewport.cs",
                "src/TopiaForge.Mods.Testing/UiCapturedNode.cs",
                "src/TopiaForge.Mods.Testing/UiTreeCapture.cs",
                "mods/TopiaForge.UiGallery/Pages/MotionGalleryPages.cs",
            };
            var options = new CSharpParseOptions(preprocessorSymbols: new[] { "TOPIAFORGE_NATIVE_CAPTURE" });
            var sources = paths.Select(path => File.ReadAllText(Path.Combine(root, path)))
                .Concat(new[] { UnityBoundary, KitBoundary, Scenarios, StaggerScenarios, RecorderBoundary, HudRecorderBoundary })
                .Select(source => CSharpSyntaxTree.ParseText(source, options));
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Append(typeof(UiNode).Assembly.Location).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", sources, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var assembly = new MemoryStream();
            var result = compilation.Emit(assembly);
            if (!result.Success)
                throw new InvalidOperationException("The motion renderer did not compile at its Unity boundary. " +
                    string.Join("\n", result.Diagnostics.Where(item => item.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var probe = Assembly.Load(assembly.ToArray());
            foreach (var (name, method) in new[] { ("OwnerUiService", "Prove"), ("OwnerUiService", "ProveHudLifecycle"),
                ("UiGalleryNativeTree", "Prove"),
                ("UiGalleryNativeTree", "ProveHudPaint") })
            {
                var test = probe.GetType("TopiaForge.ModManager." + name)!.GetMethod(method)!;
                try { test.Invoke(null, null); }
                catch (TargetInvocationException failure) { throw failure.InnerException!; }
            }
            RunFixturePolicy(root);
            Console.WriteLine("UiMotionNativeTests passed: committed motion, typewriter semantics, inert clipping, viewer settings, exact Gallery policy and native observations, and 0 bytes per 10,000 active and idle frames.");
        }
    }
}
