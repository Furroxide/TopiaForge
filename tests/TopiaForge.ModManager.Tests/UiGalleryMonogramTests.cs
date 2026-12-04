using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryMonogramTests
    {
        private const string GoldenPath = "tests/fixtures/ui-kit/monogram-native-captures.json";

        internal static void Run()
        {
            var actual = Manifest();
            var expected = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), GoldenPath));
            if (actual != expected) throw new InvalidOperationException("Native monogram paint, geometry, typography or case coverage changed; review its observed capture before updating the golden.");
            Console.WriteLine("Native monogram Gallery passed real-widget paint, sizes, typography, accessibility, transitions and capture boundaries.");
        }

        internal static void WriteGoldenManifest(string path) => File.WriteAllText(path, Manifest(), new UTF8Encoding(false));

        private static string Manifest()
        {
            var root = Program.FindRepoRoot();
            var shell = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, "mods/TopiaForge.UiGallery/GalleryWindow.cs"))).GetCompilationUnitRoot();
            var tabs = shell.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(call =>
                call.Expression is MemberAccessExpressionSyntax member && member.Name.Identifier.Text == "Tabs").ArgumentList.Arguments;
            var pageBuilders = shell.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(variable => variable.Identifier.Text == "pages")
                .DescendantNodes().OfType<InitializerExpressionSyntax>().Single().Expressions;
            var tab = tabs.Select((value, index) => (value, index)).Single(item => item.value.ToString() == "\"MONOGRAMS\"").index;
            if (pageBuilders[tab].ToString() != "Pages.MonogramsPage.Build")
                throw new InvalidOperationException("The MONOGRAMS tab must build the shipped sample in the existing page registry.");
            var capture = "src/TopiaForge.ModManager/UiGalleryRecorder/";
            var source = new[]
            {
                capture + "UiGalleryNativeTree.Monograms.cs", capture + "UiGalleryCaptureClip.cs",
                capture + "UiGalleryCaptureJson.cs", "mods/TopiaForge.UiGallery/Pages/MonogramsPage.cs",
            }.Select(path => Path.Combine(root, path));
            var captureTypes = new[] { "UiCapturedNode.cs", "UiCaptureViewport.cs", "UiTreeCapture.cs" }
                .Select(file => "#define TOPIAFORGE_NATIVE_CAPTURE\n" + File.ReadAllText(Path.Combine(root, "src/TopiaForge.Mods.Testing", file)));
            var assembly = FrontDoorViewKitTests.CompileMonogramFixture(source,
                captureTypes.Append(RecorderCore(root)).Append(NetRealmType(root)).Append(NativeBoundary).Append(Cases).ToArray());
            var scenario = assembly.GetType("TopiaForge.Mods.UnityUi.MonogramCaptureScenario", true)!;
            var theme = File.ReadAllText(Path.Combine(root, "mods/TopiaForge.UiGallery/ui/themes/survival.json"));
            Dictionary<string, string> snapshots;
            try { snapshots = (Dictionary<string, string>)scenario.GetMethod("Run")!.Invoke(null, new object[] { theme })!; }
            catch (TargetInvocationException error) { throw error.InnerException!; }
            var cases = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in snapshots)
            {
                var observed = JsonNode.Parse(item.Value)!.AsObject();
                observed.Remove("sdkVersion"); // Build provenance changes per commit; observed paint and geometry do not.
                var digest = SHA256.HashData(Encoding.UTF8.GetBytes(observed.ToJsonString()));
                cases.Add(item.Key, Convert.ToHexString(digest).ToLowerInvariant());
            }
            return JsonSerializer.Serialize(new { source = "Actual monogram widget and native recorder; headless engine metrics", cases },
                new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" }) + "\n";
        }

        // Keep the production observation/serialization pipeline. Omit only the other widget visitors,
        // whose unrelated engine surface is covered by their own native capture fixtures.
        private static string RecorderCore(string root)
        {
            var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root,
                "src/TopiaForge.ModManager/UiGalleryRecorder/UiGalleryNativeTree.cs"))).GetCompilationUnitRoot();
            var type = syntax.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(node => node.Identifier.Text == "UiGalleryNativeTree");
            var methods = new HashSet<string>(StringComparer.Ordinal)
            {
                "CompleteCapture", "Add", "Observe", "RegisterGroup", "Union", "Clip", "PaddedMaskBounds", "AncestorFill",
                "Bounds", "ScreenPoint", "VerticalScale", "AtPoints", "ClipContains", "EffectiveColor", "ToRgb", "State",
            };
            var members = type.Members.Where(member => member is FieldDeclarationSyntax or PropertyDeclarationSyntax
                or ConstructorDeclarationSyntax or StructDeclarationSyntax || member is MethodDeclarationSyntax method && methods.Contains(method.Identifier.Text));
            var font = syntax.DescendantNodes().OfType<StructDeclarationSyntax>().Single(node => node.Identifier.Text == "UiGalleryFontFact");
            return string.Join("\n", syntax.Usings) + "\nnamespace TopiaForge.ModManager { internal sealed partial class UiGalleryNativeTree {\n"
                + string.Join("\n", members) + "\n private bool? usesDeclaredStingerFaces; private string? announcement; private float? scrimOpacity;"
                + "internal int? PresentationOrder => null; internal bool? PresentationTakesInput => null;"
                + "internal bool? OverlayDismissible => null; internal bool? OverlayCovered => null; }\n" + font + "\n}";
        }

        private static string NetRealmType(string root)
        {
            var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root,
                "src/TopiaForge.ModManager.Core/Multiplayer/NetRealm.cs"))).GetCompilationUnitRoot();
            var type = syntax.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(node => node.Identifier.Text == "NetRealm");
            return "namespace TopiaForge.ModManager.Core.Multiplayer { " + type + " }";
        }
    }
}
