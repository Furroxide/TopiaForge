using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiWorldMarkerNativeTests
    {
        internal static string CaptionUnityBoundary => UnityBoundary;
        internal static string CaptionHostBoundary => HostBoundary;
    }

    internal static partial class UiCaptionNativeTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            const string manager = "src/TopiaForge.ModManager/";
            const string captions = manager + "Captions/";
            const string kit = "src/TopiaForge.Mods.UnityUi/";
            var files = new[]
            {
                captions + "IUiCaptionSink.cs",
                captions + "UiCaptionPlayerSettings.cs",
                captions + "UnityCaptionHub.cs",
                captions + "UnityCaptionHub.Render.cs",
                captions + "UnityCaptionHub.Voice.cs",
                captions + "UnityCaptionIngress.cs",
                captions + "UnityCaptionPaint.cs",
                captions + "UnityCaptionScope.cs",
                captions + "UnityUiService.Captions.cs",
                captions + "UnityUiService.GalleryCaptions.cs",
                captions + "UnityUiHudPlacement.Captions.cs",
                manager + "Multiplayer/Presentation/UiCaptionDelivery.cs",
                manager + "WorldMarkers/UnityWorldMarkerCamera.cs",
                manager + "WorldMarkers/UnityWorldMarkerScene.cs",
                manager + "WorldMarkers/UnityUiHudPlacement.Markers.cs",
                manager + "UnityUiHudPlacement.cs",
                manager + "UnityUiHudPlacement.Viewport.cs",
                manager + "UiHudAnchors.cs",
                "src/TopiaForge.ModManager.Core/Multiplayer/TokenBucket.cs",
                kit + "Core/TopiaForgeLayerBands.cs",
                kit + "Core/TopiaForgeTokens.cs",
                kit + "Layout/TopiaForgeAnchors.cs",
                kit + "Core/TopiaForgeHudLayout.cs",
                kit + "Core/TopiaForgeCorner.cs",
                kit + "Text/TopiaForgeTypographyMetrics.cs",
                kit + "Widgets/TopiaForgeIdentitySwatch.cs",
                kit + "Widgets/TopiaForgeCaptionView.cs",
                kit + "Widgets/TopiaForgeCaptionView.Layout.cs",
                kit + "Runtime/UiGalleryCaptionSamples.cs",
                "tests/Shared/AllocationProbe.cs",
            };
            var syntax = files.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, path)), path: path))
                .Append(CSharpSyntaxTree.ParseText(ExtendUnity(), path: "CaptionUnityBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(ExtendHost(), path: "CaptionHostBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(AdditionalHost, path: "CaptionAdditionalBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(Scenarios, path: "CaptionNativeScenarios.cs"))
                .Append(CSharpSyntaxTree.ParseText(PlacementScenarios, path: "CaptionNativePlacementScenarios.cs"))
                .Append(CSharpSyntaxTree.ParseText(PrivateVoiceScenarios, path: "CaptionPrivateVoiceScenarios.cs"));
            var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
            var references = platform.Append(typeof(UiNode).Assembly.Location).Append(typeof(JsonUtil).Assembly.Location)
                .Where(path =>
                {
                    var name = Path.GetFileName(path);
                    return !name.StartsWith("Unity", StringComparison.Ordinal) &&
                        name is not "TopiaForge.ModManager.dll" and not "TopiaForge.Mods.UnityUi.dll" and not "TopiaForge.ModManager.Tests.dll";
                })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", syntax, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var emit = compilation.Emit(bytes);
            if (!emit.Success)
                throw new InvalidOperationException(string.Join("\n", emit.Diagnostics.Where(d =>
                    d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var run = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.ModManager.CaptionNativeProbe", throwOnError: true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
            run.CreateDelegate<Action<string>>()(root);
        }
    }
}
