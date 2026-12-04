using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The front door's failure paths: a build without the guard, a consent file that cannot be written or keeps too many
    /// choices, games read from launch previews, and a startup game that stays on its way until its dispatch ends.
    /// </summary>
    internal static partial class FrontDoorTests
    {
        private static void GateRefusesALeakedPressBeforeAskingAboutModdedModes()
        {
            var modded = Decision(("example.jetpack", "Jetpack", null));
            Expect(NativeModesGate.Decide(Attempt(modded, frontDoorShowing: true)), NativeModeVerdictKind.Refuse,
                FrontDoorText.UseTheFrontDoor, "a press that leaked past the front door is refused, never turned into the notice");
            Expect(NativeModesGate.Decide(Attempt(modded, frontDoorShowing: true, fromFrontDoor: true)), NativeModeVerdictKind.AskFirst,
                string.Empty, "the front door's own choice still asks first");
        }

        private static void UnguardedBuildsOfferNoNativeModes()
        {
            var modded = Decision(("a.gun", "Gravity Gun", "modified"));
            var guarded = Model(new FrontDoorFacts(modded) { LoadedModCount = 1, Games = Games(1) });
            That(guarded.NativeGroup.ShowModes && !guarded.ButtonsUnchecked, "a guarded build offers the modes on the front door");

            foreach (var guardedModes in new[] { 0, 2 })
            {
                var unguarded = Model(new FrontDoorFacts(modded) { LoadedModCount = 1, Games = Games(1), GuardedModes = guardedModes });
                That(!unguarded.NativeGroup.ShowModes && !unguarded.NativeGroup.ShowRestart
                        && unguarded.NativeGroup.Caption == FrontDoorText.NativeModesUnavailable(false),
                    "short of the full guard (" + guardedModes + " of 3), the front door offers none of Robotopia's own modes and says why");
                var restartable = Model(new FrontDoorFacts(modded)
                {
                    LoadedModCount = 1,
                    Games = Games(1),
                    GuardedModes = guardedModes,
                    CanRestartWithoutMods = true,
                });
                That(restartable.NativeGroup.ShowRestart && restartable.NativeGroup.Caption == FrontDoorText.NativeModesUnavailable(true),
                    "with Restart without mods on offer, that button is the way out and the line says less");
            }

            That(FrontDoorText.NativeModesUnavailable(false).EndsWith("quit and choose Launch Safe in TopiaForge.", StringComparison.Ordinal)
                    && FrontDoorText.RestartElsewhere.EndsWith("quit and choose Launch Safe in TopiaForge.", StringComparison.Ordinal),
                "the way out by hand uses the launcher's own words, as the other line does");
            var normal = Model(new FrontDoorFacts(Decision()) { LoadedModCount = 1, Games = Games(1), GuardedModes = 0 });
            That(!normal.NativeGroup.ShowModes && !normal.ButtonsUnchecked,
                "not even modes that play as normal: the front door could not start them");

            var none = Model(new FrontDoorFacts(modded) { LoadedModCount = 1, GuardedModes = 0 });
            That(none.Surface == FrontDoorSurface.CornerCard && none.ButtonsUnchecked
                    && none.UncheckedButtonsText == FrontDoorText.ButtonsUnchecked(0) && none.UncheckedButtonsText.Contains("so they start", StringComparison.Ordinal),
                "with no button checked, the corner card says the game's buttons start modded modes unchecked");
            var some = Model(new FrontDoorFacts(modded) { LoadedModCount = 1, GuardedModes = 2 });
            That(some.ButtonsUnchecked && some.UncheckedButtonsText.Contains("can't check every one", StringComparison.Ordinal)
                    && some.UncheckedButtonsText.Contains("some may start", StringComparison.Ordinal),
                "with one button unchecked, it says only some may start them without asking");
            That(FrontDoorText.ButtonsUnchecked(3).Length == 0 && !Model(new FrontDoorFacts(modded) { LoadedModCount = 1 }).ButtonsUnchecked,
                "with every button checked there is nothing to warn about");
            That(!Model(new FrontDoorFacts(Decision()) { LoadedModCount = 1, GuardedModes = 0 }).ButtonsUnchecked,
                "modes that play as normal need no warning");

            var off = Model(new FrontDoorFacts(Decision(("x.siege", "Clockwork Siege", "unsupported")))
            {
                LoadedModCount = 1,
                GuardedModes = 0,
                CanRestartWithoutMods = true,
            });
            That(off.Surface == FrontDoorSurface.FrontDoor && !off.NativeGroup.ShowModes && off.NativeGroup.ShowRestart
                    && off.NativeGroup.Caption != FrontDoorText.NativeModesUnavailable(true),
                "a profile that turns the modes off still gets the front door, with Restart without mods, guard or not");
        }

        private static void FindingGamesNeedsAPackageWithGames()
        {
            var corner = Model(new FrontDoorFacts(Decision(("example.jetpack", "Jetpack", null))) { LoadedModCount = 3, FindingGames = true });
            That(corner.Surface == FrontDoorSurface.CornerCard,
                "a profile that declares no games keeps Robotopia's menu while discovery runs, rather than flashing the front door");
        }

        private static void SaveLineKnowsWhoStartedTheGame()
        {
            var now = new DateTime(2026, 11, 30, 19, 0, 0);
            That(FrontDoorText.SaveLine(null, startedByLauncher: true, now, utc => utc) == "TopiaForge didn't copy your save before this launch.",
                "a launcher start without a record does not claim the game was started elsewhere");
            That(FrontDoorText.SaveLine(null, startedByLauncher: false, now, utc => utc)
                    == "Your save isn't copied: this game wasn't started from TopiaForge.",
                "a direct start says so");
            var group = Model(new FrontDoorFacts(Decision(("a.gun", "Gravity Gun", "modified")))
            {
                LoadedModCount = 1,
                Games = Games(1),
                StartedByLauncher = true,
            }).NativeGroup;
            That(group.SaveAtRisk && group.Caption == "Gravity Gun changes them. TopiaForge didn't copy your save before this launch.",
                "the group says the launcher made no copy, got: " + group.Caption);
        }

        private static void GamesComeFromTheLaunchPreviews()
        {
            using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(Program.FindRepoRoot(), "tests", "fixtures", "gamemode-v6",
                "resolution", "player-choice-honours-an-offered-transition.json")));
            var manifest = ModManifestJson.Deserialize(fixture.RootElement.GetProperty("profile").GetProperty("packages")[0]
                .GetProperty("manifest").GetRawText());
            var target = manifest.Contributions!.LaunchTargets[0];
            var world = manifest.Contributions.Worlds[0];
            IReadOnlyList<LaunchTargetPreview> Previews() => LaunchTargetPreviewBuilder.Build(
                new EffectiveProfile("front-door", 2, new[] { new ResolvedPackage(manifest.Id, manifest.Version, manifest) }));
            var names = new Dictionary<string, string>(StringComparer.Ordinal) { [world.Id] = "Open Sandbox" };

            manifest.Name = "Package display name";
            target.Title = "A different target title";
            var owned = Previews().Single();
            That(owned.OwnerPackageId == manifest.Id && owned.OwnerPackageName == manifest.Name, "preview keeps the declaring package identity");
            manifest.Name = " ";
            That(Previews().Single().OwnerPackageName == manifest.Id, "blank package name falls back to id");
            manifest.Name = "Package display name";
            target.Transition = ModTransitions.SceneReplacement;
            var replacing = FrontDoorGames.From(Previews(), names).Single();
            That(replacing.PackageId == manifest.Id && replacing.PackageName == manifest.Name, "front door carries package identity, not target title");
            That(replacing.CanPlay && replacing.CanHost && replacing.WorldName == "Open Sandbox" && replacing.BlockText.Length == 0,
                "a scene-replacing game can be played and hosted, in its world's name");

            target.Transition = ModTransitions.AdditiveArena;
            var additive = FrontDoorGames.From(Previews(), new Dictionary<string, string>(StringComparer.Ordinal)).Single();
            That(additive.CanPlay && !additive.CanHost, "a game that adds an arena cannot be hosted from the menu");
            That(additive.WorldName == world.Id, "a world without a known name falls back to its id");

            target.Transition = ModTransitions.SceneReplacement;
            world.OpenToAnyCompatible = null;
            var preview = Previews().Single();
            var blocked = FrontDoorGames.From(new[] { preview }, names).Single();
            That(!blocked.CanPlay && !blocked.CanHost && preview.Declared.Blocks.Count != 0
                    && blocked.BlockText == LaunchBlockText.Describe(preview.Declared.Blocks[0]),
                "a game that cannot start says why, in its first block's words");
        }

        private static void ConsentBelongsToTheModsThatChangeTheModes()
        {
            var gun = Decision(("a.gun", "Gravity Gun", "modified"));
            var both = Decision(("a.gun", "Gravity Gun", "modified"), ("b.day", "Opposite Day", "modified"));
            var shuffled = Decision(("B.DAY", "Opposite Day", "modified"), ("a.gun", "Gravity Gun", "modified"));
            That(NativeModesConsentStore.KeyFor("p", gun) != NativeModesConsentStore.KeyFor("p", both),
                "a mod that joins the reasons changes the key");
            That(NativeModesConsentStore.KeyFor("p", both) == NativeModesConsentStore.KeyFor("p", shuffled),
                "neither the order nor the case of package ids changes it");
            That(NativeModesConsentStore.KeyFor("p", gun) != NativeModesConsentStore.KeyFor("q", gun), "each profile has its own");
            That(NativeModesConsentStore.KeyFor(" ", gun) == NativeModesConsentStore.KeyFor(NativeModesConsentStore.DirectStartProfile, gun),
                "a direct start is the direct-game profile");

            WithFolder("TopiaForgeConsentKey-", folder =>
            {
                var store = new NativeModesConsentStore(folder);
                store.Remember("p", gun);
                That(store.HasConsented("p", gun) && !store.HasConsented("p", both),
                    "after Opposite Day joins a profile that said Don't ask again for Gravity Gun, the notice asks again");
            });
        }

        private static void ConsentSurvivesAFailedWriteForThisRunOnly()
        {
            var gun = Decision(("a.gun", "Gravity Gun", "modified"));
            WithFolder("TopiaForgeConsentFail-", folder =>
            {
                // A folder where the file belongs makes every save fail.
                Directory.CreateDirectory(Path.Combine(folder, NativeModesConsentStore.FileName));
                var store = new NativeModesConsentStore(folder);
                var failure = store.Remember("p", gun);
                That(failure != null && failure.StartsWith("The choice could not be saved", StringComparison.Ordinal),
                    "a failed save is reported for the log, got: " + failure);
                That(store.HasConsented("p", gun), "the choice still holds for this run");
                That(!new NativeModesConsentStore(folder).HasConsented("p", gun), "and the next run asks again");
            });
        }

        private static void ConsentKeepsTheNewestChoicesPastTheCap()
        {
            var gun = Decision(("a.gun", "Gravity Gun", "modified"));
            WithFolder("TopiaForgeConsentCap-", folder =>
            {
                var store = new NativeModesConsentStore(folder);
                for (var index = 0; index <= NativeModesConsentStore.MaxChoices; index++)
                    That(store.Remember("profile-" + index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture), gun) == null,
                        "choice " + index + " is saved");
                var reread = new NativeModesConsentStore(folder);
                That(reread.HasConsented("profile-" + NativeModesConsentStore.MaxChoices.ToString("D4", System.Globalization.CultureInfo.InvariantCulture), gun),
                    "the choice just made is always kept");
                That(!reread.HasConsented("profile-0000", gun) && reread.HasConsented("profile-0001", gun),
                    "past the cap, only the oldest choice goes");
            });
        }

        /// <summary>
        /// The plugin is a MonoBehaviour this harness cannot run, so its startup wiring is checked in its source: the startup
        /// game counts as pending while its dispatch runs, the dispatch ends that in a finally, and a superseding command does
        /// too.
        /// </summary>
        private static void StartupGameStaysPendingUntilItsDispatchEnds()
        {
            var members = PluginMembers();
            var pending = members.OfType<PropertyDeclarationSyntax>().Single(property => property.Identifier.ValueText == "StartupGamePending");
            That(pending.ExpressionBody != null && IsExactly(pending.ExpressionBody.Expression,
                    "FrontDoorRules.StartupPending(pendingStartupLaunch, startupGameDispatching, StartupCommandStartsAGame)"),
                "the startup game is pending by the tested rule: armed or dispatching, and a game");

            var update = Method(members, "UpdatePendingWorldLaunch");
            var statements = update.Body!.Statements;
            var marks = statements.Select((statement, at) => (statement, at))
                .Where(item => Assigns(item.statement, "startupGameDispatching", SyntaxKind.TrueLiteralExpression)).Select(item => item.at).ToArray();
            var dispatch = statements.Select((statement, at) => (statement, at))
                .Where(item => item.statement.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Any(call => call.Expression is IdentifierNameSyntax name && name.Identifier.ValueText == "DispatchStartupAsync"))
                .Select(item => item.at).ToArray();
            That(marks.Length == 1 && dispatch.Length == 1 && marks[0] < dispatch[0],
                "the dispatch is marked as running before it is handed the startup command");

            var run = Method(members, "DispatchStartupAsync");
            That(run.DescendantNodes().OfType<FinallyClauseSyntax>()
                    .Any(clause => Assigns(clause, "startupGameDispatching", SyntaxKind.FalseLiteralExpression)),
                "the dispatch stops counting as pending in a finally, whether it ran, failed or threw");
            That(Assigns(Method(members, "CancelPendingStartup"), "startupGameDispatching", SyntaxKind.FalseLiteralExpression),
                "a command that supersedes the startup game ends it at once");
        }

        /// <summary>
        /// Packages cancel too (a scoped lifetime ending, a package stop, a world owner stopping), so the plugin records every
        /// startup failure; only the coordinator knows when a cancel was the player's.
        /// </summary>
        private static void EveryStartupFailureIsRecorded()
        {
            var members = PluginMembers();
            foreach (var name in new[] { "DispatchStartupAsync", "RecordStartupFailure" })
            {
                foreach (var method in members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == name))
                {
                    That(!method.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(access =>
                            access.Name.Identifier.ValueText == "Cancelled"
                            && access.Expression.ToString().EndsWith("ModErrorCode", StringComparison.Ordinal)),
                        name + " never drops a cancelled start as if the player had cancelled it");
                }
            }

            That(members.OfType<MethodDeclarationSyntax>().Count(method => method.Identifier.ValueText == "RecordStartupFailure") == 1,
                "one way to record a startup failure, with its message");
        }

        private static IReadOnlyList<MemberDeclarationSyntax> PluginMembers()
        {
            var folder = Path.Combine(Program.FindRepoRoot(), "src", "TopiaForge.ModManager");
            var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
            return Directory.GetFiles(folder, "TopiaForgeModManagerPlugin*.cs")
                .SelectMany(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), options).GetRoot().DescendantNodes()
                    .OfType<ClassDeclarationSyntax>().Where(type => type.Identifier.ValueText == "TopiaForgeModManagerPlugin")
                    .SelectMany(type => type.Members))
                .ToList();
        }

        private static MethodDeclarationSyntax Method(IReadOnlyList<MemberDeclarationSyntax> members, string name) =>
            members.OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == name);

        private static bool Assigns(SyntaxNode code, string field, SyntaxKind literal) =>
            code.DescendantNodesAndSelf().OfType<AssignmentExpressionSyntax>().Any(assignment =>
                assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                && (assignment.Left is IdentifierNameSyntax name && name.Identifier.ValueText == field
                    || assignment.Left is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access
                        && access.Name.Identifier.ValueText == field)
                && assignment.Right.IsKind(literal));

        private static void WithFolder(string prefix, Action<string> test)
        {
            var folder = Directory.CreateTempSubdirectory(prefix);
            try
            {
                test(folder.FullName);
            }
            finally
            {
                try { folder.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
