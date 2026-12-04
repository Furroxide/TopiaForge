using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The front door's views on the kit's own code, with no Unity player. The shipped UiHost, panel, modal, cursor lease,
    /// dismiss stack, widget chainers, anchors and layout calls run against GameObject and component stand-ins that parent,
    /// destroy and look components up as Unity does, with a small layout solver written from Unity's documented auto-layout
    /// behaviour (see Layout for what it leaves out). The scenario first shows what the kit does with the calls the views
    /// make: Clear destroys a panel's own fill, ring and shadow with its content, neither FixedWidth nor Dock gives a free
    /// element a size, a panel in a column takes no height, and FixedWidth leaves a column flexible. Then it solves every
    /// surface the four views build and checks the rects: panels hold their content, nothing overlaps, the corner card is
    /// 600 wide at (40, 40), and the curtain's tip is one line. The same views then run on the UI Gallery's FRONT DOOR page
    /// and its MenuLayer stand-in (see Gallery).
    /// </summary>
    internal static partial class FrontDoorViewKitTests
    {
        private static readonly string[] Kit =
        {
            "UiHost.cs", "UiHost.Accessibility.cs", "UiHost.Lifetime.cs", "TopiaForgeUiOptions.cs", "Runtime/TopiaForgeLayerSlot.cs",
            "Runtime/TopiaForgeLayers.cs", "Runtime/TopiaForgeDismissStack.cs", "Runtime/TopiaForgeComponents.cs", "Runtime/TopiaForgeCursor.cs",
            "Layout/TopiaForgeAnchors.cs", "Layout/TopiaForgeLayout.cs", "Layout/TopiaForgeModalColumn.cs", "Widgets/TopiaForgeWidget.cs",
            "Widgets/TopiaForgePanel.cs", "Widgets/TopiaForgeModal.cs", "Theme/TopiaForgeTheme.cs", "Theme/TopiaForgeResolvedTheme.cs",
            "Theme/TopiaForgeResolvedTheme.Packs.cs", "Widgets/TopiaForgeMonogram.cs", "Widgets/TopiaForgeLabel.cs",
            "Text/TopiaForgeTypography.cs", "Text/TopiaForgeTypographyMetrics.cs",
        };

        /// <summary>
        /// The views, the helper and the fold rule they share. Each run adds a MenuLayer: the manager's, or the gallery's
        /// stand-in.
        /// </summary>
        private static readonly string[] Views =
        {
            "FittedPanels.cs", "FrontDoorRules.cs", "FrontDoorView.cs", "FrontDoorView.Lists.cs", "CornerCardView.cs",
            "LaunchCurtainView.cs", "NativeModesNotice.cs",
        };

        private static readonly string[] Model =
        {
            "FrontDoor/FrontDoorModel.cs", "FrontDoor/FrontDoorText.cs", "FrontDoor/NativeModesGate.cs", "NativeModesDecision.cs",
            "FrontDoorChannels.cs", "LaunchContractValues.Tokens.cs", "PackageMonogram.cs",
        };

        /// <summary>The gallery's FRONT DOOR page: its MenuLayer stand-in, the page and its demo, the made-up start and the facts.</summary>
        private static readonly string[] GalleryPage =
        {
            "FrontDoorPage.MenuLayer.cs", "FrontDoorPage.cs", "FrontDoorPage.Demo.cs", "FrontDoorPage.Start.cs", "FrontDoorPage.Facts.cs",
        };

        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            var kit = Path.Combine(root, "src", "TopiaForge.Mods.UnityUi");
            var views = Path.Combine(root, "src", "TopiaForge.ModManager", "FrontDoor");
            var shared = Kit.Select(file => Path.Combine(kit, file))
                .Concat(Directory.EnumerateFiles(Path.Combine(kit, "Core"), "*.cs"))
                .Concat(Views.Select(file => Path.Combine(views, file)))
                .Concat(Model.Select(file => Path.Combine(root, "src", "TopiaForge.ModManager.Core", file)))
                .ToList();
            var page = Path.Combine(root, "mods", "TopiaForge.UiGallery", "Pages");
            // The manager's run draws every state from the gallery's made-up facts, which name no gallery type.
            var game = Run(Load(shared.Append(Path.Combine(views, "MenuLayer.cs")).Append(Path.Combine(page, "FrontDoorPage.Facts.cs")),
                Scenario, ScenarioFits, ScenarioIcons), "Run");
            var gallery = Run(Load(shared.Concat(GalleryPage.Select(file => Path.Combine(page, file))), GalleryScenario, ScenarioIcons), "RunGallery");

            // The scenario solves every surface the views build today; a panel added later must be fitted as well.
            foreach (var view in Views.Where(view => view is not ("FittedPanels.cs" or "FrontDoorRules.cs")))
            {
                if (File.ReadAllText(Path.Combine(views, view)).Contains(".Panel(", StringComparison.Ordinal))
                    throw new InvalidOperationException(view + " builds a panel without FittedPanel; a bare panel takes no height in a column.");
            }

            Console.WriteLine("FrontDoorViewKitTests passed: " + game + " " + gallery);
        }

        // The native capture tests share these engine boundaries, not a second implementation of the widget.
        internal static Assembly CompileMonogramFixture(IEnumerable<string> extraSources, params string[] scenarios)
        {
            var root = Program.FindRepoRoot();
            var kit = Path.Combine(root, "src", "TopiaForge.Mods.UnityUi");
            var paths = Kit.Select(file => Path.Combine(kit, file))
                .Concat(Directory.EnumerateFiles(Path.Combine(kit, "Core"), "*.cs"))
                .Concat(Views.Select(file => Path.Combine(root, "src", "TopiaForge.ModManager", "FrontDoor", file)))
                .Concat(Model.Select(file => Path.Combine(root, "src", "TopiaForge.ModManager.Core", file)))
                .Append(Path.Combine(root, "src", "TopiaForge.ModManager", "FrontDoor", "MenuLayer.cs"))
                .Append(Path.Combine(root, "mods", "TopiaForge.UiGallery", "Pages", "FrontDoorPage.Facts.cs"));
            return Load(paths.Concat(extraSources), scenarios);
        }

        /// <summary>Compiles the kit, the views and their model from source with the stand-ins and a scenario; Unity is the stand-ins.</summary>
        private static Assembly Load(IEnumerable<string> paths, params string[] scenario)
        {
            var trees = paths.Select(path => CSharpSyntaxTree.ParseText(Instrument(path), path: path))
                .Append(CSharpSyntaxTree.ParseText(Boundaries, path: "FrontDoorKitBoundaries.cs"))
                .Append(CSharpSyntaxTree.ParseText(Layout, path: "FrontDoorKitLayout.cs"))
                .Append(CSharpSyntaxTree.ParseText(ShippedContainerMembers(), path: "FrontDoorKitStandIns.cs"))
                .Append(CSharpSyntaxTree.ParseText(LabelProbe, path: "MonogramLabelProbe.cs"))
                .Append(CSharpSyntaxTree.ParseText(ScenarioChecks, path: "FrontDoorKitScenario.Checks.cs"))
                .Concat(scenario.Select((part, index) => CSharpSyntaxTree.ParseText(part, path: "FrontDoorKitScenario." + index + ".cs")));
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("Unity", StringComparison.Ordinal)
                    && Path.GetFileName(path) is not ("TopiaForge.Mods.UnityUi.dll" or "TopiaForge.ModManager.dll" or "TopiaForge.ModManager.Core.dll"))
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.Mods.UnityUi", trees, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                    optimizationLevel: OptimizationLevel.Release, nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var emit = compilation.Emit(bytes);
            if (!emit.Success)
                throw new InvalidOperationException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
            return Assembly.Load(bytes.ToArray());
        }

        private static string ShippedContainerMembers()
        {
            const string anchor = "/* SHIPPED_TOPIAFORGE_CONTAINER_MONOGRAM */";
            var first = KitStandIns.IndexOf(anchor, StringComparison.Ordinal);
            if (first < 0 || first != KitStandIns.LastIndexOf(anchor, StringComparison.Ordinal))
                throw new InvalidOperationException("The shipped Monogram member needs one unique boundary anchor.");
            var path = Path.Combine(Program.FindRepoRoot(), "src", "TopiaForge.Mods.UnityUi", "Widgets", "TopiaForgeContainer.cs");
            var source = CSharpSyntaxTree.ParseText(File.ReadAllText(path));
            var container = source.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>()
                .Single(type => type.Identifier.ValueText == "TopiaForgeContainer");
            var member = container.Members.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>()
                .Single(method => method.Identifier.ValueText == "Monogram");
            return KitStandIns.Replace(anchor, member.ToFullString(), StringComparison.Ordinal);
        }

        private static string Instrument(string path)
        {
            var text = File.ReadAllText(path);
            if (Path.GetFileName(path) == "TopiaForgeLabel.cs")
                return text.Replace("public sealed class TopiaForgeLabel", "public sealed partial class TopiaForgeLabel", StringComparison.Ordinal)
                    .Replace("lastText = initialText;", "Made.Add(this); lastText = initialText;", StringComparison.Ordinal);
            return text;
        }

        private static string Run(Assembly assembly, string name)
        {
            var scenario = assembly.GetType("TopiaForge.Mods.UnityUi.FrontDoorKitScenario", throwOnError: true)!;
            return ((Func<string>)scenario.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.CreateDelegate(typeof(Func<string>)))();
        }
    }
}
