using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiSoundSchedulerTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            var files = new[]
            {
                "src/TopiaForge.ModManager/UiSounds/UiSoundPlayback.cs",
                "src/TopiaForge.ModManager/UiSounds/UiSoundScheduler.cs",
                "src/TopiaForge.ModManager/UiSounds/UiSoundScheduler.Captions.cs",
            };
            var sources = files.Select(file => File.ReadAllText(Path.Combine(root, file)))
                .Concat(new[] { PlaybackCases, PreferenceCases }).Select(source => CSharpSyntaxTree.ParseText(source));
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Append(typeof(UiSoundRef).Assembly.Location).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", sources, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var image = new MemoryStream();
            var result = compilation.Emit(image);
            if (!result.Success)
                throw new InvalidOperationException("The sound scheduler did not compile at its playback boundary. " +
                    string.Join("\n", result.Diagnostics.Where(item => item.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var test = Assembly.Load(image.ToArray()).GetType("TopiaForge.ModManager.SoundScheduleCases")!.GetMethod("Prove")!;
            try { test.Invoke(null, null); }
            catch (TargetInvocationException failure) { throw failure.InnerException!; }
            Console.WriteLine("UiSoundSchedulerTests passed: exact deadline, rate and voice limits, admission, gain, captions, package retirement and 0 bytes across 10,000 active and idle frames.");
        }
    }
}
