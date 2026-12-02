using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class RobotKitListeningCaptionTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            const string inputPath = "mods/TopiaForge.RobotKit/PlayerDialogueInputService.cs";
            const string modPath = "mods/TopiaForge.RobotKit/RobotKitMod.cs";
            var voice = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, inputPath)), path: inputPath);
            var loader = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, modPath)), path: modPath);
            var creation = loader.GetRoot().DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
                .Single(node => node.Type.ToString() == "PlayerDialogueInputService");
            var factory = $$"""
                using TopiaForge.Mods;
                using TopiaForge.Mods.Internal;

                namespace TopiaForge.RobotKit
                {
                    internal static class ListeningFactory
                    {
                        internal static PlayerDialogueInputService Create(IModLogger logger, CaptureContext Context) =>
                            {{creation.ToFullString()}};
                    }
                }
                """;
            var syntax = new[]
            {
                voice,
                CSharpSyntaxTree.ParseText(factory, path: modPath + " constructor"),
                CSharpSyntaxTree.ParseText(Boundary, path: "RobotKitListeningBoundary.cs"),
                CSharpSyntaxTree.ParseText(Scenarios, path: "RobotKitListeningScenarios.cs"),
            };
            var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
            var references = platform.Append(typeof(IPlayerDialogueInputService).Assembly.Location)
                .Where(path =>
                {
                    var name = Path.GetFileName(path);
                    return !name.StartsWith("Unity", StringComparison.Ordinal) &&
                        name is not "TopiaForge.RobotKit.dll" and not "TopiaForge.ModManager.Tests.dll";
                })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", syntax, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var binary = new MemoryStream();
            var emit = compilation.Emit(binary);
            if (!emit.Success)
                throw new InvalidOperationException(string.Join("\n", emit.Diagnostics.Where(d =>
                    d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var run = Assembly.Load(binary.ToArray()).GetType("TopiaForge.RobotKit.ListeningCaptionProbe", throwOnError: true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
            run.CreateDelegate<Action>()();
        }
    }
}
