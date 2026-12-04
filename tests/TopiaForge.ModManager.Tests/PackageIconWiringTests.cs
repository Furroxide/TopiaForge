using System;
using System.IO;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Linq;

namespace TopiaForge.ModManager.Tests
{
    internal static class PackageIconWiringTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            string Source(string name) => File.ReadAllText(Path.Combine(root, "src", "TopiaForge.ModManager", name));
            var coordinator = Source("FrontDoor/MenuFrontDoor.cs");
            var tree = CSharpSyntaxTree.ParseText(coordinator).GetRoot();
            var dispose = tree.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "Dispose");
            Check(dispose.DescendantNodes().OfType<FinallyClauseSyntax>().Any(f => f.ToString().Contains("packageIcons.Dispose();", StringComparison.Ordinal)), "texture cache released in finally");
            Check(coordinator.Contains("lost => new MenuLayers(host, lost, packageIcons.Get)", StringComparison.Ordinal), "texture cache reaches view");
            Check(coordinator.Contains("plugin.TryGetPackageRoot(id, out var root)", StringComparison.Ordinal)
                && coordinator.Contains("plugin.IconPathOf(id)", StringComparison.Ordinal), "loaded package locator");
            var plugin = Source("TopiaForgeModManagerPlugin.FrontDoor.cs");
            Check(plugin.Contains("var package = runtime?.LoadedPackageIcon(packageId);", StringComparison.Ordinal)
                && plugin.Contains("package?.Root", StringComparison.Ordinal)
                && plugin.Contains("runtime?.LoadedPackageIcon(packageId)?.Icon", StringComparison.Ordinal), "loaded owner lookup");
            var reader = File.ReadAllText(Path.Combine(root, "src", "TopiaForge.ModManager.Core", "PackageIconFile.cs"));
            Check(reader.Contains("ReadOpened(IconNativeNode.OpenRoot(packageRoot), iconPath!)", StringComparison.Ordinal) && reader.Contains("current.OpenChild(found, directory)", StringComparison.Ordinal)
                && reader.Contains("ReadStream(current)", StringComparison.Ordinal) && !reader.Contains("new FileStream", StringComparison.Ordinal), "native same-handle reader wiring");
            var check = reader.IndexOf("if (!header.IsValid)", StringComparison.Ordinal);
            Check(check > 0 && check < reader.IndexOf("var bytes = new byte[(int)length]", StringComparison.Ordinal), "header before whole allocation");
            Check(reader.Contains("PackageIcon.Check(bytes)", StringComparison.Ordinal), "whole-byte validation");
            Console.WriteLine("PackageIconWiringTests passed.");
        }
        private static void Check(bool value, string what) { if (!value) throw new InvalidOperationException(what); }
    }
}
