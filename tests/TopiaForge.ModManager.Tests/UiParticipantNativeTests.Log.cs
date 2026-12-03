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
        internal static void RunLog()
        {
            var root = Program.FindRepoRoot();
            const string kit = "src/TopiaForge.Mods.UnityUi/";
            var sources = new[]
            {
                kit + "Widgets/TopiaForgeLogView.cs",
                kit + "Widgets/TopiaForgeLogView.Rows.cs",
                kit + "Widgets/TopiaForgeLogInput.cs",
                kit + "Widgets/TopiaForgeScroll.cs",
                kit + "Widgets/TopiaForgeControlFocus.cs",
                kit + "Widgets/TopiaForgeParticipantView.cs",
                kit + "Widgets/TopiaForgeParticipantView.Layout.cs",
                kit + "Widgets/TopiaForgeIdentitySwatch.cs",
                kit + "Rendering/TopiaForgeIdentityPatternGraphic.cs",
                kit + "Rendering/TopiaForgeRoundedImage.cs",
                kit + "Layout/TopiaForgeAnchors.cs",
                kit + "Core/TopiaForgeCorner.cs",
                kit + "Text/TopiaForgeTypography.cs",
                kit + "Text/TopiaForgeTypographyMetrics.cs",
                "tests/Shared/AllocationProbe.cs",
            };
            var commonBoundary = Boundaries
                .Replace("public class Component", "public partial class Component", StringComparison.Ordinal)
                .Replace("public sealed class GameObject", "public sealed partial class GameObject", StringComparison.Ordinal)
                .Replace("public readonly record struct Color(Color32 Bytes)", "public readonly partial record struct Color(Color32 Bytes)", StringComparison.Ordinal)
                .Replace("public class Image : MaskableGraphic", "public partial class Image : MaskableGraphic", StringComparison.Ordinal)
                .Replace("public sealed class TopiaForgeResolvedTheme", "public sealed partial class TopiaForgeResolvedTheme", StringComparison.Ordinal)
                .Replace("public class TopiaForgeContainer", "public partial class TopiaForgeWidget", StringComparison.Ordinal)
                .Replace("public TopiaForgeContainer(UiHost host", "public TopiaForgeWidget(UiHost host", StringComparison.Ordinal)
                .Replace("internal static class TopiaForgeTokens", "internal static partial class TopiaForgeTokens", StringComparison.Ordinal)
                .Replace("internal static class TopiaForgeSprites", "internal static partial class TopiaForgeSprites", StringComparison.Ordinal);
            var trees = sources.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file)), path: file))
                .Append(CSharpSyntaxTree.ParseText(commonBoundary, path: "LogCommonBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(LogBoundary, path: "LogUnityBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(LogScenarios, path: "LogNativeScenarios.cs"));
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
            var run = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.ModManager.LogNativeProbe", true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
            ((Action)run.CreateDelegate(typeof(Action)))();
        }
    }
}
