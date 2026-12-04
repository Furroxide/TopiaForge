using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>The actual plugin lookup, successful-load record and runtime lookup over a changing registry selection.</summary>
    internal static class PackageIconOwnerTests
    {
        internal static void Run()
        {
            var root = Path.Combine(Program.FindRepoRoot(), "src", "TopiaForge.ModManager");
            SyntaxNode Source(string file) => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file))).GetRoot();
            string Methods(string file, params string[] names) => string.Join("\n", Source(file).DescendantNodes()
                .OfType<MethodDeclarationSyntax>().Where(method => names.Contains(method.Identifier.ValueText)).Select(method => method.ToFullString()));
            var record = Source("ModRuntime.Entrypoints.cs").DescendantNodes().OfType<ClassDeclarationSyntax>()
                .Single(type => type.Identifier.ValueText == "LoadedMod").ToFullString();
            var add = Source("ModRuntime.Loading.cs").DescendantNodes().OfType<ExpressionStatementSyntax>()
                .Single(statement => statement.Expression is InvocationExpressionSyntax invocation
                    && invocation.Expression.ToString() == "loadedMods.Add").ToFullString();
            var remove = Source("ModRuntime.Loading.cs").DescendantNodes().OfType<ExpressionStatementSyntax>()
                .Single(statement => statement.Expression is InvocationExpressionSyntax invocation
                    && invocation.Expression.ToString() == "loadedMods.RemoveAll").ToFullString();
            var clear = Source("ModRuntime.Shutdown.cs").DescendantNodes().OfType<ExpressionStatementSyntax>()
                .Single(statement => statement.Expression is InvocationExpressionSyntax invocation
                    && invocation.Expression.ToString() == "loadedMods.Clear").ToFullString();
            var source = Scenario.Replace("/* RECORD */", record, StringComparison.Ordinal)
                .Replace("/* RUNTIME */", Methods("ModRuntime.PackageIcons.cs", "LoadedPackageIcon") + Methods("ModRuntime.cs", "IsLoaded"), StringComparison.Ordinal)
                .Replace("/* PLUGIN */", Methods("TopiaForgeModManagerPlugin.FrontDoor.cs", "TryGetPackageRoot", "IconPathOf", "LoadedPackage"), StringComparison.Ordinal)
                .Replace("/* ADD */", add, StringComparison.Ordinal).Replace("/* REMOVE */", remove, StringComparison.Ordinal)
                .Replace("/* CLEAR */", clear, StringComparison.Ordinal);
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("Unity", StringComparison.Ordinal)
                    && Path.GetFileName(path) != "TopiaForge.ModManager.dll")
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("PackageIconOwnerProbe", new[] { CSharpSyntaxTree.ParseText(source) }, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var stream = new MemoryStream();
            var result = compilation.Emit(stream);
            if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics));
            var assembly = Assembly.Load(stream.ToArray());
            assembly.GetType("TopiaForge.ModManager.OwnerProbe")!.GetMethod("Run")!.Invoke(null, null);
            Console.WriteLine("PackageIconOwnerTests passed (loaded version, refresh, failed load, unload and restart).");
        }

        private const string Scenario = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using TopiaForge.ModManager.Core;
            namespace TopiaForge.ModManager
            {
                public sealed class ModRuntime
                {
                    private readonly List<LoadedMod> loadedMods = new();
                    private interface IModEntrypoint { }
                    private sealed class ModContext { }
                    /* RECORD */
                    /* RUNTIME */
                    internal void LoadForProbe(ModPackage package, bool failAfterRecord = false)
                    {
                        var manifest = package.Manifest!;
                        IModEntrypoint instance = null!;
                        var context = new ModContext();
                        /* ADD */
                        if (failAfterRecord) { /* REMOVE */ }
                    }
                    internal void UnloadForProbe() { /* CLEAR */ }
                }
                public sealed class TopiaForgeModManagerPlugin
                {
                    private ModRuntime? runtime;
                    private IReadOnlyList<ModPackage> packages = Array.Empty<ModPackage>();
                    /* PLUGIN */
                    internal void SetRuntime(ModRuntime value) => runtime = value;
                    internal void Select(ModPackage value) => packages = new[] { value };
                }
                public static class OwnerProbe
                {
                    public static void Run()
                    {
                        ModPackage Package(string root, string version, string? icon) => new ModPackage(root,
                            new ModManifest { Id = "example.owner", Version = version, Icon = icon },
                            new InstalledModState { Enabled = true }, Array.Empty<string>());
                        var old = Package("v1", "1.0.0", "assets/v1.png");
                        var next = Package("v2", "2.0.0", "assets/v2.png");
                        var runtime = new ModRuntime();
                        var plugin = new TopiaForgeModManagerPlugin();
                        plugin.Select(old);
                        Absent(plugin, "before runtime exists");
                        plugin.SetRuntime(runtime);
                        Absent(plugin, "selected does not mean loaded");
                        runtime.LoadForProbe(old);
                        // Deliberately do not look the icon up until after an install selects a newer version.
                        plugin.Select(next);
                        Present(plugin, "v1", "assets/v1.png", "first icon lookup after update keeps loaded v1");
                        old.Manifest!.Icon = "changed-after-load.png";
                        Present(plugin, "v1", "assets/v1.png", "loaded declaration is a frozen string");
                        Check(!plugin.TryGetPackageRoot("example.other", out var missing) && missing == string.Empty
                            && plugin.IconPathOf("example.other") == null, "unloaded id is absent");
                        runtime.UnloadForProbe();
                        Absent(plugin, "unload withdraws loaded facts");
                        runtime.LoadForProbe(next, failAfterRecord: true);
                        Absent(plugin, "failed load removes its partial record");
                        var restarted = new ModRuntime();
                        plugin.SetRuntime(restarted);
                        Absent(plugin, "restart has no loaded package before load");
                        restarted.LoadForProbe(next);
                        Present(plugin, "v2", "assets/v2.png", "restart uses the newly loaded selection");
                        restarted.UnloadForProbe();
                        restarted.LoadForProbe(Package("v3", "3.0.0", null));
                        Present(plugin, "v3", null, "loaded package may declare no icon");
                    }
                    private static void Present(TopiaForgeModManagerPlugin plugin, string root, string? icon, string what)
                    {
                        Check(plugin.TryGetPackageRoot("EXAMPLE.OWNER", out var found) && found == root
                            && plugin.IconPathOf("EXAMPLE.OWNER") == icon, what);
                    }
                    private static void Absent(TopiaForgeModManagerPlugin plugin, string what) =>
                        Check(!plugin.TryGetPackageRoot("example.owner", out var root) && root == string.Empty
                            && plugin.IconPathOf("example.owner") == null, what);
                    private static void Check(bool value, string what) { if (!value) throw new InvalidOperationException(what); }
                }
            }
            """;
    }
}
