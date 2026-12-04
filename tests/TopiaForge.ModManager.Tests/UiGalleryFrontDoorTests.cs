using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TopiaForge.ModManager.Core;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The UI Gallery's FRONT DOOR page. It compiles the manager's own front door views and model, so the views must use the kit
    /// and their MenuLayer only and the model must name no manifest type; each of its states reaches the surface it names
    /// through the real model; it is registered, ticked and torn down where SESSIONS is; and its actions only toast.
    /// </summary>
    internal static class UiGalleryFrontDoorTests
    {
        private const int UiFileCap = 400;
        private const string Gallery = "mods/TopiaForge.UiGallery";
        private const string ManagerFrontDoor = "src/TopiaForge.ModManager/FrontDoor";

        private static readonly string[] Views =
        {
            "FrontDoorView.cs", "FrontDoorView.Lists.cs", "CornerCardView.cs", "LaunchCurtainView.cs", "NativeModesNotice.cs",
            "FittedPanels.cs",
        };

        private static readonly string[] CompiledIn =
        {
            "src/TopiaForge.ModManager/FrontDoor/FrontDoorView.cs",
            "src/TopiaForge.ModManager/FrontDoor/FrontDoorView.Lists.cs",
            "src/TopiaForge.ModManager/FrontDoor/FrontDoorRules.cs",
            "src/TopiaForge.ModManager/FrontDoor/CornerCardView.cs",
            "src/TopiaForge.ModManager/FrontDoor/LaunchCurtainView.cs",
            "src/TopiaForge.ModManager/FrontDoor/NativeModesNotice.cs",
            "src/TopiaForge.ModManager/FrontDoor/FittedPanels.cs",
            "src/TopiaForge.ModManager.Core/FrontDoor/FrontDoorModel.cs",
            "src/TopiaForge.ModManager.Core/FrontDoor/FrontDoorText.cs",
            "src/TopiaForge.ModManager.Core/FrontDoor/NativeModesGate.cs",
            "src/TopiaForge.ModManager.Core/NativeModesDecision.cs",
            "src/TopiaForge.ModManager.Core/PackageMonogram.cs",
            "src/TopiaForge.ModManager.Core/FrontDoorChannels.cs",
            "src/TopiaForge.ModManager.Core/LaunchContractValues.Tokens.cs",
        };

        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            TheGalleryCompilesTheViewsAndTheirModelOnly(root);
            TheViewsUseTheKitAndTheirMenuLayerOnly(root);
            TheModelItCompilesNamesNoManifestType(root);
            TheGalleryMenuLayerOffersTheManagersMembers(root);
            EveryStateReachesTheSurfaceItNames();
            EveryStateHasItsButton(root);
            ThePageIsRegisteredWhereSessionsIs(root);
            EveryDemoTakesItsViewsDown(root);
            ActionsOnlyToast(root);
            FilesStayWithinTheUiCap(root);
            Console.WriteLine("UiGalleryFrontDoorTests passed.");
        }

        private static void TheGalleryCompilesTheViewsAndTheirModelOnly(string root)
        {
            var project = XDocument.Load(Path.Combine(root, Gallery, "TopiaForge.UiGallery.csproj"));
            var included = project.Descendants("Compile")
                .Select(item => ((string?)item.Attribute("Include") ?? string.Empty).Replace('\\', '/'))
                .Where(path => path.Contains("/FrontDoor", StringComparison.Ordinal) || path.Contains("ModManager.Core", StringComparison.Ordinal))
                .Select(path => Path.GetRelativePath(root, Path.GetFullPath(Path.Combine(root, Gallery, path))).Replace('\\', '/'))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToList();
            That(included.SequenceEqual(CompiledIn.OrderBy(path => path, StringComparer.Ordinal)),
                "the gallery compiles the front door's views, their model and the types those name, and nothing else of it: "
                + string.Join(", ", included));
            That(included.All(path => File.Exists(Path.Combine(root, path))), "every front door file the gallery compiles exists");
        }

        /// <summary>The gallery has no Unity reference and no access to the kit's loader-only API, so the views must use neither.</summary>
        private static void TheViewsUseTheKitAndTheirMenuLayerOnly(string root)
        {
            var forbidden = new[]
            {
                new Regex(@"using\s+UnityEngine", RegexOptions.CultureInvariant),
                new Regex(@"\bUnityEngine\.", RegexOptions.CultureInvariant),
                new Regex(@"\.Go\b", RegexOptions.CultureInvariant),
                new Regex(@"\.Rect\b", RegexOptions.CultureInvariant),
                new Regex(@"\b(KitLayer|TrustLayer|TrustOverlay|TopiaForgeLayerPriority|LayerLost)\b", RegexOptions.CultureInvariant),
                new Regex(@"TopiaForgeDismissStack\.Push\(", RegexOptions.CultureInvariant),
                // No conditional compilation: the gallery draws exactly the code the manager runs.
                new Regex(@"^\s*#\s*if\b", RegexOptions.CultureInvariant | RegexOptions.Multiline),
            };
            foreach (var view in Views)
            {
                var source = File.ReadAllText(Path.Combine(root, ManagerFrontDoor, view));
                foreach (var pattern in forbidden)
                    That(!pattern.IsMatch(source), view + " uses the kit and its MenuLayer only, never " + pattern);
            }
        }

        private static void TheModelItCompilesNamesNoManifestType(string root)
        {
            var manifest = new Regex(@"\b(ModManifest|ModContributions|ManifestValidator|ManifestContributionValidator|VersionUtil|"
                + @"LaunchTargetPreview|LaunchBlock|UnityEngine)\b", RegexOptions.CultureInvariant);
            foreach (var path in CompiledIn.Where(path => path.Contains("ModManager.Core", StringComparison.Ordinal)))
            {
                var source = File.ReadAllText(Path.Combine(root, path));
                var named = manifest.Match(source);
                That(!named.Success, path + " names no manifest or Unity type, so the gallery compiles it alone (found " + named.Value + ")");
            }

            var policy = File.ReadAllText(Path.Combine(root, "src", "TopiaForge.ModManager.Core", "NativeModesPolicy.cs"));
            That(policy.Contains("return NativeModesDecision.RollUp(manifests.Select(Of));", StringComparison.Ordinal)
                    && !Regex.IsMatch(policy, @"\b(enum|class)\s+(NativeModesEffect|NativeModesSource|PackageNativeModes|NativeModesDecision)\b"),
                "the policy reads manifests and leaves the decision and its roll-up to their own file");
        }

        /// <summary>The gallery's stand-in offers every member the manager's does, and only Destroy besides.</summary>
        private static void TheGalleryMenuLayerOffersTheManagersMembers(string root)
        {
            var manager = Types(Path.Combine(root, ManagerFrontDoor, "MenuLayer.cs"));
            var gallery = Types(Path.Combine(root, Gallery, "Pages", "FrontDoorPage.MenuLayer.cs"));
            foreach (var name in new[] { "MenuLayers", "MenuLayer" })
            {
                var wanted = Members(manager[name]);
                // Only production takes a Unity texture resolver. The linked views use the same public-kit calls;
                // the Gallery draws monograms and deliberately has no Unity reference.
                var textureConstructor = name == "MenuLayers"
                    ? ".ctor(UiHost,Action<MenuLayer>,Func<string, Texture2D?>?)"
                    : ".ctor(TopiaForgeContainer,Func<string, Texture2D?>)";
                That(wanted.Remove(textureConstructor), "production texture constructor is explicit");
                wanted.Add(name == "MenuLayers" ? ".ctor(UiHost,Action<MenuLayer>)" : ".ctor(TopiaForgeContainer)");
                var offered = Members(gallery[name]);
                var missing = wanted.Except(offered).ToList();
                var extra = offered.Except(wanted).Where(member => member != "Destroy()").ToList();
                That(missing.Count == 0 && extra.Count == 0,
                    "the gallery's " + name + " has the manager's members (missing: " + string.Join(", ", missing) + "; extra: "
                    + string.Join(", ", extra) + ")");
            }
        }

        private static void EveryStateReachesTheSurfaceItNames()
        {
            FrontDoorModel Model(FrontDoorState state, bool launcher = true, bool live = true) =>
                FrontDoorModel.Build(FrontDoorFakes.For(state, launcher, live));

            var games = Model(FrontDoorState.Games);
            That(games.Surface == FrontDoorSurface.FrontDoor && games.Hero?.Game.Id == FrontDoorFakes.Zombies.Id && games.Hero.CanHost
                    && games.Hero.Eyebrow == FrontDoorText.ReadyToPlay, "PROFILE WITH GAMES offers Zombies first, with PLAY and HOST");
            That(games.MoreGames.Count == 3 && games.MoreGames.Count(game => !game.CanPlay && game.BlockText.Length != 0) == 1
                    && games.ShowsJoin, "with more games, one blocked by a missing package, and Join a game");
            That(games.NativeGroup.Effect == NativeModesEffect.Unaffected && games.NativeGroup.ShowModes,
                "with Robotopia's own modes as normal");
            var modded = Model(FrontDoorState.Modded).NativeGroup;
            That(modded.Effect == NativeModesEffect.Modified && modded.ShowModes && modded.Chip == FrontDoorText.ChangedBy(2)
                    && modded.Caption.Contains("Save copied ", StringComparison.Ordinal) && !modded.SaveAtRisk,
                "MODDED names the two mods and the copied save: " + modded.Caption);
            var off = Model(FrontDoorState.ModesOff);
            That(off.Surface == FrontDoorSurface.FrontDoor && off.NativeGroup.Effect == NativeModesEffect.Unsupported
                    && !off.NativeGroup.ShowModes && off.NativeGroup.ShowRestart, "MODES OFF offers Restart without mods instead");
            That(Model(FrontDoorState.PlayAgain).Hero?.Eyebrow == FrontDoorText.PlayAgain, "PLAY AGAIN offers the game just played");
            var finding = Model(FrontDoorState.FindingGames);
            That(finding.Surface == FrontDoorSurface.FrontDoor && finding.ShowsLoading, "FINDING GAMES says so");
            That(Model(FrontDoorState.FailedStart).Hero?.Failure == FrontDoorFakes.FailureText, "FAILED START keeps the failure on its card");
            var waiting = Model(FrontDoorState.Waiting);
            That(waiting.Surface == FrontDoorSurface.Waiting && waiting.WaitingLine == FrontDoorFakes.WaitingLine, "WAITING shows the waiting card");
            var unguarded = Model(FrontDoorState.Unguarded);
            That(unguarded.Surface == FrontDoorSurface.FrontDoor && unguarded.Hero != null && !unguarded.NativeGroup.ShowModes,
                "UNGUARDED offers none of Robotopia's own modes");
            var unsupported = Model(FrontDoorState.Unsupported);
            That(unsupported.Surface == FrontDoorSurface.FrontDoor && unsupported.ShowsNoGames && unsupported.NativeGroup.ShowRestart,
                "UNSUPPORTED opens the front door without games, with Restart without mods");
            That(!Model(FrontDoorState.Unsupported, launcher: false).NativeGroup.ShowRestart,
                "only a game the launcher started offers Restart without mods");
            var alone = Model(FrontDoorState.Games, live: false);
            That(!alone.Hero!.CanHost && !alone.ShowsJoin, "without live multiplayer, neither HOST nor Join a game shows");

            var unaffected = Model(FrontDoorState.CardUnaffected);
            That(unaffected.Surface == FrontDoorSurface.CornerCard && unaffected.NativeGroup.Effect == NativeModesEffect.Unaffected,
                "CHANGES NOTHING keeps Robotopia's menu with the corner card");
            // A save copy is the launcher's record, so these two show one even with Started by TopiaForge off.
            var copied = Model(FrontDoorState.CardSaveCopied, launcher: false);
            That(copied.Surface == FrontDoorSurface.CornerCard && copied.SaveLine.StartsWith("Save copied ", StringComparison.Ordinal)
                    && !copied.NativeGroup.SaveAtRisk && !copied.ButtonsUnchecked, "SAVE COPIED: " + copied.SaveLine);
            var copiesOff = Model(FrontDoorState.CardCopiesOff, launcher: false);
            That(copiesOff.SaveLine == "Save copies are off for this profile." && copiesOff.NativeGroup.SaveAtRisk, "COPIES OFF");
            That(Model(FrontDoorState.CardSomeUnchecked).UncheckedButtonsText == FrontDoorText.ButtonsUnchecked(2)
                    && Model(FrontDoorState.CardAllUnchecked).UncheckedButtonsText == FrontDoorText.ButtonsUnchecked(0)
                    && FrontDoorText.ButtonsUnchecked(2) != FrontDoorText.ButtonsUnchecked(0),
                "SOME UNCHECKED and ALL UNCHECKED warn about the game's own buttons, each in its words");
            var safe = Model(FrontDoorState.SafeMode);
            var none = Model(FrontDoorState.NoMods);
            That(safe.Surface == FrontDoorSurface.Tag && safe.TagText == FrontDoorText.SafeModeTag
                    && none.Surface == FrontDoorSurface.Tag && none.TagText == FrontDoorText.NoModsTag, "SAFE MODE and NO MODS show their tags");

            foreach (var atRisk in new[] { false, true })
            {
                foreach (var launcher in new[] { false, true })
                {
                    var facts = FrontDoorFakes.Notice(atRisk, launcher, liveMultiplayer: true);
                    var model = FrontDoorModel.Build(facts);
                    That(facts.Decision.Effect == NativeModesEffect.Modified && model.NativeGroup.SaveAtRisk == atRisk && model.SaveLine.Length != 0,
                        "the notice's save line is " + (atRisk ? "at risk" : "copied") + ": " + model.SaveLine);
                    That(facts.Decision.Reasons.All(reason => FrontDoorFakes.Descriptions.ContainsKey(reason.PackageId)),
                        "the notice describes each mod that changes the modes");
                }
            }
        }

        private static void EveryStateHasItsButton(string root)
        {
            var page = File.ReadAllText(Path.Combine(root, Gallery, "Pages", "FrontDoorPage.cs"));
            var shown = Regex.Matches(page, @"FrontDoorState\.(\w+)\);", RegexOptions.CultureInvariant).Select(match => match.Groups[1].Value)
                .ToList();
            var states = Enum.GetNames<FrontDoorState>();
            That(shown.Count == states.Length && states.All(shown.Contains), "every state has one button on the page: " + string.Join(", ", shown));
        }

        private static void ThePageIsRegisteredWhereSessionsIs(string root)
        {
            var window = Parse(Path.Combine(root, Gallery, "GalleryWindow.cs"));
            var tabs = window.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(call => call.Expression.ToString() == "column.Tabs")
                .ArgumentList.Arguments.Select(argument => ((LiteralExpressionSyntax)argument.Expression).Token.ValueText).ToList();
            var pages = window.DescendantNodes().OfType<ArrayCreationExpressionSyntax>()
                .Single(array => array.Type.ElementType.ToString() == "System.Action<TopiaForgeContainer>").Initializer!.Expressions;
            That(tabs.Count == pages.Count && tabs.IndexOf("DOOR") >= 0
                    && IsExactly(pages[tabs.IndexOf("DOOR")], "page => Pages.FrontDoorPage.Build(page, ui)"),
                "the DOOR tab builds the FRONT DOOR page, as the SESSIONS tab builds its page");

            var showPage = window.DescendantNodes().OfType<LocalFunctionStatementSyntax>().Single(function => function.Identifier.ValueText == "ShowPage")
                .Body!.Statements.ToList();
            var detach = showPage.FindIndex(statement => IsExactly(statement, "Pages.FrontDoorPage.Detach(pageHost.Content);"));
            var clear = showPage.FindIndex(statement => IsExactly(statement, "ui.Clear(pageHost.Content);"));
            That(detach >= 0 && clear > detach && showPage.Any(statement => IsExactly(statement, "Pages.SessionsPage.Detach(pageHost.Content);")),
                "the page's views come down before the gallery clears the page, as SESSIONS' do");
            That(Method(window, "Dispose").DescendantNodes().OfType<StatementSyntax>().Any(statement => IsExactly(statement, "Pages.FrontDoorPage.Reset();")),
                "closing the gallery takes every FRONT DOOR view down");
            That(Method(window, "Tick").DescendantNodes().OfType<StatementSyntax>().Any(statement => IsExactly(statement, "Pages.FrontDoorPage.Tick(deltaTime);")),
                "the gallery moves the made-up starts each frame");
        }

        private static void EveryDemoTakesItsViewsDown(string root)
        {
            var demo = Parse(Path.Combine(root, Gallery, "Pages", "FrontDoorPage.Demo.cs"));
            var dispose = Method(demo, "Dispose");
            var fields = demo.DescendantNodes().OfType<FieldDeclarationSyntax>()
                .SelectMany(field => field.Declaration.Variables.Select(variable => (Type: field.Declaration.Type.ToString(), Name: variable.Identifier.ValueText)))
                .ToList();
            foreach (var (type, name) in fields.Where(field => field.Type.EndsWith("View", StringComparison.Ordinal)))
                That(Has(dispose, name + ".Dispose();"), "a demo disposes its " + type + ", with its layers and its place on the dismiss stack");
            That(fields.Count(field => field.Type.EndsWith("View", StringComparison.Ordinal)) == 3 && Has(dispose, "notice.Close();")
                    && Has(dispose, "start.Stop();"), "a demo closes its notice and lifts its curtain");

            var page = Parse(Path.Combine(root, Gallery, "Pages", "FrontDoorPage.cs"));
            That(Has(Method(page, "Detach"), "demo.Dispose();") && Has(Method(page, "Detach"), "Demos.RemoveAt(index);"),
                "Detach takes down the views of the page it detaches");
            That(Has(Method(page, "Reset"), "Demos.Clear();") && Method(page, "Reset").DescendantNodes().OfType<ForEachStatementSyntax>()
                    .Any(loop => Has(loop.Statement, "demo.Dispose();")), "Reset takes down every page's views");

            var layers = Types(Path.Combine(root, Gallery, "Pages", "FrontDoorPage.MenuLayer.cs"));
            That(layers["MenuLayers"].Members.OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "Dispose")
                    .DescendantNodes().OfType<ForEachStatementSyntax>().Any(loop => Has(loop.Statement, "layer.Destroy();")),
                "a view's gallery layers are destroyed with it");
            That(Has(layers["MenuLayer"].Members.OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "Destroy"),
                "Root.Destroy();"), "a gallery layer destroys its canvas");
        }

        /// <summary>Every action the front door offers is answered, and nothing in the page could start, quit or relaunch anything.</summary>
        private static void ActionsOnlyToast(string root)
        {
            var actions = Types(Path.Combine(root, ManagerFrontDoor, "FrontDoorView.cs"))["FrontDoorActions"].Members
                .OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText)
                .OrderBy(name => name, StringComparer.Ordinal).ToList();
            var demo = Parse(Path.Combine(root, Gallery, "Pages", "FrontDoorPage.Demo.cs"));
            var answered = demo.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Single(creation => creation.Type.ToString() == "FrontDoorActions")
                .Initializer!.Expressions.OfType<AssignmentExpressionSyntax>().Select(assignment => assignment.Left.ToString())
                .OrderBy(name => name, StringComparer.Ordinal).ToList();
            That(actions.Count == 10 && answered.SequenceEqual(actions), "the page answers every front door action: " + string.Join(", ", answered));

            var harmful = new Regex(@"\b(Application\.|Process\.|SceneManager|LaunchTarget|ReturnToMainMenu|NativeStartMenu|nativeMenu|plugin\.|"
                + @"RelaunchRequest|File\.|Directory\.)", RegexOptions.CultureInvariant);
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, Gallery, "Pages"), "FrontDoorPage*.cs"))
            {
                var found = harmful.Match(File.ReadAllText(file));
                That(!found.Success, Path.GetFileName(file) + " starts, quits and relaunches nothing (found " + found.Value + ")");
            }
        }

        private static void FilesStayWithinTheUiCap(string root)
        {
            var files = Directory.EnumerateFiles(Path.Combine(root, Gallery, "Pages"), "FrontDoorPage*.cs")
                .Concat(Views.Append("MenuLayer.cs").Select(view => Path.Combine(root, ManagerFrontDoor, view)))
                .ToList();
            That(files.Count >= 10, "the cap covers the page and the views (" + files.Count + " files)");
            foreach (var file in files)
            {
                var lines = File.ReadLines(file).Count();
                That(lines <= UiFileCap, Path.GetFileName(file) + " stays within the " + UiFileCap + "-line UI cap (" + lines + ")");
            }
        }

        private static CompilationUnitSyntax Parse(string path) =>
            (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(File.ReadAllText(path), CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview))
                .GetRoot();

        private static Dictionary<string, TypeDeclarationSyntax> Types(string path) =>
            Parse(path).DescendantNodes().OfType<TypeDeclarationSyntax>().ToDictionary(type => type.Identifier.ValueText, StringComparer.Ordinal);

        /// <summary>A type's members other than private ones, as name(parameter types).</summary>
        private static HashSet<string> Members(TypeDeclarationSyntax type)
        {
            var members = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in type.Members)
            {
                if (member.Modifiers.Any(SyntaxKind.PrivateKeyword) || member.Modifiers.Count == 0) continue;
                members.Add(member switch
                {
                    MethodDeclarationSyntax method => method.Identifier.ValueText + Parameters(method.ParameterList),
                    ConstructorDeclarationSyntax constructor => ".ctor" + Parameters(constructor.ParameterList),
                    PropertyDeclarationSyntax property => property.Identifier.ValueText,
                    FieldDeclarationSyntax field => string.Join(",", field.Declaration.Variables.Select(variable => variable.Identifier.ValueText)),
                    _ => member.Kind().ToString(),
                });
            }

            return members;
        }

        private static string Parameters(ParameterListSyntax list) =>
            "(" + string.Join(",", list.Parameters.Select(parameter => parameter.Type?.ToString() ?? string.Empty)) + ")";

        private static SyntaxNode Method(SyntaxNode code, string name) =>
            code.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == name);

        private static bool Has(SyntaxNode code, string statement) =>
            code.DescendantNodesAndSelf().OfType<StatementSyntax>().Any(candidate => IsExactly(candidate, statement));

        private static bool IsExactly(SyntaxNode code, string expected)
        {
            var parsed = code is StatementSyntax ? (SyntaxNode)SyntaxFactory.ParseStatement(expected) : SyntaxFactory.ParseExpression(expected);
            return string.Concat(code.DescendantTokens().Select(token => token.ValueText))
                == string.Concat(parsed.DescendantTokens().Select(token => token.ValueText));
        }

        private static void That(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
