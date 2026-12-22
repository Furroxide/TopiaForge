using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The front door's Unity-free rules: the gate every route into Robotopia's own modes asks, what the main menu shows,
    /// and the words it uses. The views only draw what these decide.
    /// </summary>
    internal static partial class FrontDoorTests
    {
        public static void Run()
        {
            GateRefusesWhileWaitingInSomeoneElsesGame();
            GateRefusesWhileAGameStarts();
            GateRefusesWhenAModTurnsTheModesOff();
            GateRefusesAPressThatLeakedPastTheFrontDoor();
            GateAsksOnceForModdedModes();
            GateAllowsModesThatPlayAsNormal();
            TagForSafeModeAndNoMods();
            WaitingCardWins();
            FrontDoorForProfilesWithGames();
            FrontDoorWhenModesAreOffEvenWithoutGames();
            CornerCardForModsWithoutGames();
            HeroPrefersTheChosenPlayableGame();
            HeroOffersTheGameJustPlayedAgain();
            HeroCarriesItsOwnFailure();
            HostNeedsLiveMultiplayerAndASceneReplacingGame();
            LoadingAndNoGamesStates();
            NativeGroupSaysWhatTheProfileDoes();
            TextFormatsNamesTimesAndSaves();
            ConsentIsRememberedPerProfile();
            GateRefusesALeakedPressBeforeAskingAboutModdedModes();
            UnguardedBuildsOfferNoNativeModes();
            FindingGamesNeedsAPackageWithGames();
            SaveLineKnowsWhoStartedTheGame();
            GamesComeFromTheLaunchPreviews();
            ConsentBelongsToTheModsThatChangeTheModes();
            ConsentSurvivesAFailedWriteForThisRunOnly();
            ConsentKeepsTheNewestChoicesPastTheCap();
            StartupGameStaysPendingUntilItsDispatchEnds();
            ViewsLetGoOfALayerTheSceneDestroyed();
            TheMenuLayerKeepsTheViewsOwnCalls();
            TheNoticeAsksAgainAndClosesWhenItsQuestionGoes();
            DisposeRemovesTheGuardWhateverTheViewsDo();
            CancelGoesThroughTheRule();
            CancelStopsAStartingSessionThroughItsHandle();
            StartupPendingNeedsAGameAndAnArmedOrRunningDispatch();
            CurtainShowsForStartsAndNeverWhileWaiting();
            NoticeClosesWhenItsQuestionGoes();
            AStartThatEndsShortOfRunningFindsItsWayBack();
            OnlyAFailureThePlayerDidNotCauseShowsOnItsCard();
            ALeakedPressIsNeverSentToModesTheFrontDoorLacks();
            AnEndedStartIsWiredBackToTheMenu();
            ACancelIsNeverShownAsAFailure();
            TheGateKnowsWhatTheFrontDoorOffers();
            EveryStartupFailureIsRecorded();
            TheCurtainNeverWaitsForever();
            TheReturningCurtainSaysWhereThePlayerIs();
            ListsFoldAtUiScaleOneAndAHalfOrWhereTheyHaveNoRoom();
            TheFrontDoorRefitsEachFrameAtTheMenu();
            Console.WriteLine("FrontDoorTests passed.");
        }

        private static void GateRefusesWhileWaitingInSomeoneElsesGame()
        {
            var attempt = Attempt(Decision(), waiting: true, starting: true, fromFrontDoor: true);
            Expect(NativeModesGate.Decide(attempt), NativeModeVerdictKind.Refuse, FrontDoorText.RefuseWhileWaiting,
                "a followed session decides first: starting a mode would leave it");
        }

        private static void GateRefusesWhileAGameStarts()
        {
            Expect(NativeModesGate.Decide(Attempt(Decision(), starting: true, fromFrontDoor: true)), NativeModeVerdictKind.Refuse,
                FrontDoorText.RefuseWhileStarting, "a starting game keeps the menu's own modes closed");
        }

        private static void GateRefusesWhenAModTurnsTheModesOff()
        {
            var decision = Decision(("example.siege", "Clockwork Siege", "unsupported"), ("example.jetpack", "Jetpack", null));
            var verdict = NativeModesGate.Decide(Attempt(decision, fromFrontDoor: true, consented: true));
            Expect(verdict, NativeModeVerdictKind.Refuse,
                "Robotopia's own modes are off in this profile: Clockwork Siege can't run in them.",
                "an unsupported package refuses whatever else agreed, naming only itself");
        }

        private static void GateRefusesAPressThatLeakedPastTheFrontDoor()
        {
            Expect(NativeModesGate.Decide(Attempt(Decision(), frontDoorShowing: true)), NativeModeVerdictKind.Refuse,
                FrontDoorText.UseTheFrontDoor, "a press on the game's own buttons beneath the front door is refused");
            Expect(NativeModesGate.Decide(Attempt(Decision(), frontDoorShowing: true, fromFrontDoor: true)),
                NativeModeVerdictKind.Allow, string.Empty, "the front door's own choice goes ahead");
        }

        private static void GateAsksOnceForModdedModes()
        {
            var modded = Decision(("example.jetpack", "Jetpack", null));
            Expect(NativeModesGate.Decide(Attempt(modded)), NativeModeVerdictKind.AskFirst, string.Empty,
                "a profile that changes the modes asks before the first start");
            Expect(NativeModesGate.Decide(Attempt(modded, consented: true)), NativeModeVerdictKind.Allow, string.Empty,
                "and never again once the player agreed");
        }

        private static void GateAllowsModesThatPlayAsNormal()
        {
            Expect(NativeModesGate.Decide(Attempt(Decision(("example.fps", "Frame Counter", "unaffected")))),
                NativeModeVerdictKind.Allow, string.Empty, "modes that play as normal start without a question");
            Expect(NativeModesGate.Decide(Attempt(NativeModesDecision.None)), NativeModeVerdictKind.Allow, string.Empty,
                "no packages, no question");
        }

        private static void TagForSafeModeAndNoMods()
        {
            var safe = Model(new FrontDoorFacts(NativeModesDecision.None) { SafeMode = true, LoadedModCount = 0, Games = Games(1) });
            That(safe.Surface == FrontDoorSurface.Tag && safe.TagText == FrontDoorText.SafeModeTag, "Safe Mode leaves Robotopia's menu");
            var none = Model(new FrontDoorFacts(NativeModesDecision.None) { LoadedModCount = 0 });
            That(none.Surface == FrontDoorSurface.Tag && none.TagText == FrontDoorText.NoModsTag, "no mods leaves Robotopia's menu");
        }

        private static void WaitingCardWins()
        {
            var model = Model(new FrontDoorFacts(Decision()) { LoadedModCount = 3, Games = Games(2), WaitingInSomeoneElsesGame = true });
            That(model.Surface == FrontDoorSurface.Waiting, "waiting in a session replaces the front door");
            That(model.WaitingLine == FrontDoorText.WaitingFallback, "without the runtime's own line, the card says what happens next");
            var withLine = Model(new FrontDoorFacts(Decision())
            {
                LoadedModCount = 3,
                WaitingInSomeoneElsesGame = true,
                WaitingLine = "The host is at the main menu. You join their next world."
            });
            That(withLine.WaitingLine == "The host is at the main menu. You join their next world.", "the runtime's own line is used");
        }

        private static void FrontDoorForProfilesWithGames()
        {
            var model = Model(new FrontDoorFacts(Decision()) { LoadedModCount = 14, Games = Games(3) });
            That(model.Surface == FrontDoorSurface.FrontDoor, "a profile with games opens on the front door");
            That(model.ModsButton == "Mods · 14", "the Mods button counts the loaded mods");
        }

        private static void FrontDoorWhenModesAreOffEvenWithoutGames()
        {
            var model = Model(new FrontDoorFacts(Decision(("example.siege", "Clockwork Siege", "unsupported"))) { LoadedModCount = 1 });
            That(model.Surface == FrontDoorSurface.FrontDoor && model.ShowsNoGames,
                "modes that are off take the game's buttons away even without games");
            That(!model.NativeGroup.ShowModes, "and none of Robotopia's own modes is offered");
        }

        private static void CornerCardForModsWithoutGames()
        {
            var model = Model(new FrontDoorFacts(Decision(("example.jetpack", "Jetpack", null))) { LoadedModCount = 3 });
            That(model.Surface == FrontDoorSurface.CornerCard, "mods that change Robotopia's own modes keep its menu");
            That(model.CornerSentence == "Jetpack changes the demo, your save and every level.", "the corner card names what changes");
        }

        private static void HeroPrefersTheChosenPlayableGame()
        {
            var games = new[] { Game("a", playable: true), Game("b", playable: true), Game("c", playable: false) };
            var chosen = Model(new FrontDoorFacts(Decision()) { LoadedModCount = 3, Games = games, PreferredGameId = "B" });
            That(chosen.Hero!.Game.Id == "b" && chosen.Hero.Eyebrow == FrontDoorText.ReadyToPlay, "the chosen game comes first");
            That(chosen.MoreGames.Select(game => game.Id).SequenceEqual(new[] { "a", "c" }), "the rest follow in order, the hero left out");
            var blocked = Model(new FrontDoorFacts(Decision()) { LoadedModCount = 3, Games = games, PreferredGameId = "c" });
            That(blocked.Hero!.Game.Id == "a", "a chosen game that cannot start yields to the first that can");
        }

        private static void HeroOffersTheGameJustPlayedAgain()
        {
            var model = Model(new FrontDoorFacts(Decision())
            {
                LoadedModCount = 3,
                Games = Games(2),
                PreferredGameId = "game-1",
                PreferredIsReplay = true
            });
            That(model.Hero!.Game.Id == "game-1" && model.Hero.Eyebrow == FrontDoorText.PlayAgain, "the game just played is offered again");
        }

        private static void HeroCarriesItsOwnFailure()
        {
            var model = Model(new FrontDoorFacts(Decision())
            {
                LoadedModCount = 3,
                Games = Games(2),
                PreferredGameId = "game-0",
                FailedGameId = "game-0",
                FailureText = "Open Sandbox couldn't find a spawn point."
            });
            That(model.Hero!.Failure == "Open Sandbox couldn't find a spawn point.", "the failure stays on the card that failed");
            var other = Model(new FrontDoorFacts(Decision())
            {
                LoadedModCount = 3,
                Games = Games(2),
                PreferredGameId = "game-0",
                FailedGameId = "game-1",
                FailureText = "x"
            });
            That(other.Hero!.Failure.Length == 0, "another game's failure is not this card's");
        }

        private static void HostNeedsLiveMultiplayerAndASceneReplacingGame()
        {
            var hostable = new[] { Game("arena", playable: true, host: true) };
            That(!Model(new FrontDoorFacts(Decision()) { LoadedModCount = 1, Games = hostable }).Hero!.CanHost,
                "HOST needs live multiplayer");
            That(Model(new FrontDoorFacts(Decision()) { LoadedModCount = 1, Games = hostable, MultiplayerAvailable = true }).Hero!.CanHost,
                "with live multiplayer, a scene-replacing game is hosted");
            var additive = new[] { Game("arena", playable: true, host: false) };
            That(!Model(new FrontDoorFacts(Decision()) { LoadedModCount = 1, Games = additive, MultiplayerAvailable = true }).Hero!.CanHost,
                "a game that adds an arena to a running one cannot be hosted from the menu");
        }

        private static void LoadingAndNoGamesStates()
        {
            var finding = Model(new FrontDoorFacts(Decision()) { LoadedModCount = 14, FindingGames = true, DeclaresGames = true });
            That(finding.Surface == FrontDoorSurface.FrontDoor && finding.ShowsLoading && !finding.ShowsNoGames,
                "while games are found the front door says so");
            That(finding.LoadingText == "Finding the games in your 14 mods…", "naming how many mods it looks through");
            var blocked = Model(new FrontDoorFacts(Decision()) { LoadedModCount = 2, Games = new[] { Game("z", playable: false) } });
            That(blocked.ShowsNoGames && blocked.NoGameReasons.Single() == "Game z: needs a package",
                "games that cannot start say why, one each");
        }

        private static void NativeGroupSaysWhatTheProfileDoes()
        {
            var normal = Model(new FrontDoorFacts(Decision()) { LoadedModCount = 3, Games = Games(1) }).NativeGroup;
            That(normal.Chip == FrontDoorText.PlaysAsNormal && normal.Caption == FrontDoorText.OnlyInTheirOwnGames && normal.ShowModes,
                "modes that play as normal are offered plainly");

            var now = new DateTime(2026, 11, 30, 19, 0, 0);
            var copy = new SaveCopyRecord("request-1", SaveCopyStatus.Copied, new DateTime(2026, 11, 30, 18, 2, 0, DateTimeKind.Utc));
            var modded = Model(new FrontDoorFacts(Decision(("a.gun", "Gravity Gun", "modified"), ("b.day", "Opposite Day", "modified")))
            { LoadedModCount = 3, Games = Games(1), SaveCopy = copy, NowLocal = now, ToLocal = utc => utc }).NativeGroup;
            That(modded.Chip == "Changed by 2 mods", "the chip counts the mods that change them");
            That(modded.Caption == "Gravity Gun and Opposite Day change them. Save copied today at 18:02. Put it back from TopiaForge.",
                "the caption names them and says when the save was copied, got: " + modded.Caption);
            That(!modded.SaveAtRisk, "a copied save is not at risk");

            var uncopied = Model(new FrontDoorFacts(Decision(("a.gun", "Gravity Gun", "modified"))) { LoadedModCount = 1, Games = Games(1) })
                .NativeGroup;
            That(uncopied.SaveAtRisk && uncopied.Caption.EndsWith("this game wasn't started from TopiaForge.", StringComparison.Ordinal),
                "a direct start says the save is not copied");

            var off = Model(new FrontDoorFacts(Decision(("x.siege", "Clockwork Siege", "unsupported")))
            {
                LoadedModCount = 1,
                CanRestartWithoutMods = true
            }).NativeGroup;
            That(off.Chip == FrontDoorText.OffInThisProfile && !off.ShowModes && off.ShowRestart,
                "modes that are off offer Restart without mods instead");
            var offElsewhere = Model(new FrontDoorFacts(Decision(("x.siege", "Clockwork Siege", "unsupported"))) { LoadedModCount = 1 })
                .NativeGroup;
            That(!offElsewhere.ShowRestart, "only a game the launcher started can be restarted by it");
        }

        private static void TextFormatsNamesTimesAndSaves()
        {
            That(FrontDoorText.Names(new[] { "A" }) == "A" && FrontDoorText.Names(new[] { "A", "B" }) == "A and B"
                && FrontDoorText.Names(new[] { "A", "B", "C" }) == "A, B and C"
                && FrontDoorText.Names(new[] { "A", "B", "C", "D", "E" }) == "A, B and 3 more", "names read as a person says them");
            var now = new DateTime(2026, 11, 30, 19, 0, 0);
            That(FrontDoorText.When(new DateTime(2026, 11, 30, 7, 5, 0), now) == "today at 07:05", "today");
            That(FrontDoorText.When(new DateTime(2026, 11, 29, 23, 59, 0), now) == "yesterday at 23:59", "yesterday");
            That(FrontDoorText.When(new DateTime(2026, 11, 2, 18, 2, 0), now) == "on 2 Nov at 18:02", "an older day");
            That(FrontDoorText.SaveLine(new SaveCopyRecord("r", SaveCopyStatus.NoSave, null), true, now, utc => utc).Length == 0,
                "there is nothing to say when there is no save yet");
            That(!FrontDoorText.SaveAtRisk(new SaveCopyRecord("r", SaveCopyStatus.NoSave, null)), "and nothing is at risk");
            foreach (var status in new[] { SaveCopyStatus.Off, SaveCopyStatus.Unsupported, SaveCopyStatus.Failed })
                That(FrontDoorText.SaveAtRisk(new SaveCopyRecord("r", status, null))
                    && FrontDoorText.SaveLine(new SaveCopyRecord("r", status, null), true, now, utc => utc).Length > 0,
                    status + " says the save is not copied");
            That(FrontDoorText.NoticeIntro(Decision(("a", "A", "modified"))) == "One mod in this profile changes how Robotopia plays:",
                "one mod");
            That(FrontDoorText.NoticeIntro(Decision(("a", "A", "modified"), ("b", "B", "modified")))
                == "Two mods in this profile change how Robotopia plays:", "two mods");
            That(FrontDoorText.FirstSentence("Grab and throw props. Hold E to pull.") == "Grab and throw props.", "first sentence");
            That(FrontDoorText.FirstSentence(new string('x', 200)).Length == 140, "a long description is cut to 140 characters");
        }

        private static void ConsentIsRememberedPerProfile()
        {
            var gun = Decision(("a.gun", "Gravity Gun", "modified"));
            var folder = Directory.CreateTempSubdirectory("TopiaForgeConsent-");
            try
            {
                var store = new NativeModesConsentStore(folder.FullName);
                That(!store.HasConsented("profile-1", gun), "nothing is consented at first");
                That(store.Remember("profile-1", gun) == null, "the choice is saved");
                That(new NativeModesConsentStore(folder.FullName).HasConsented("profile-1", gun), "and read back by the next run");
                That(!new NativeModesConsentStore(folder.FullName).HasConsented("profile-2", gun), "for that profile only");
                store.Remember(string.Empty, gun);
                That(new NativeModesConsentStore(folder.FullName).HasConsented(NativeModesConsentStore.DirectStartProfile, gun),
                    "a direct start is a profile of its own");
                File.WriteAllText(Path.Combine(folder.FullName, NativeModesConsentStore.FileName), "{\"schemaVersion\":1,\"profiles\":7}");
                That(new NativeModesConsentStore(folder.FullName).HasConsented("profile-1", gun),
                    "a damaged file falls back to the copy its last save kept");
            }
            finally
            {
                try { folder.Delete(recursive: true); } catch (IOException) { }
            }

            var damaged = Directory.CreateTempSubdirectory("TopiaForgeConsentDamaged-");
            try
            {
                File.WriteAllText(Path.Combine(damaged.FullName, NativeModesConsentStore.FileName), "{\"schemaVersion\":1,\"profiles\":7}");
                That(!new NativeModesConsentStore(damaged.FullName).HasConsented("profile-1", Decision(("a.gun", "Gravity Gun", "modified"))),
                    "an unreadable choice with nothing to fall back to asks again");
            }
            finally
            {
                try { damaged.Delete(recursive: true); } catch (IOException) { }
            }
        }

        private static FrontDoorModel Model(FrontDoorFacts facts) => FrontDoorModel.Build(facts);

        private static NativeModeAttempt Attempt(NativeModesDecision decision, bool waiting = false, bool starting = false,
            bool frontDoorShowing = false, bool fromFrontDoor = false, bool consented = false) =>
            new NativeModeAttempt(decision)
            {
                WaitingInSomeoneElsesGame = waiting,
                GameStarting = starting,
                FrontDoorShowing = frontDoorShowing,
                FromFrontDoor = fromFrontDoor,
                Consented = consented,
            };

        /// <summary>A decision from packages given as (id, display name, declared nativeModes or null for inferred).</summary>
        private static NativeModesDecision Decision(params (string Id, string Name, string? NativeModes)[] packages) =>
            NativeModesPolicy.Resolve(packages.Select(package => new ModManifest
            {
                SchemaVersion = 6,
                Id = package.Id,
                Name = package.Name,
                Version = "1.0.0",
                NativeModes = package.NativeModes,
            }));

        private static IReadOnlyList<FrontDoorGame> Games(int count) =>
            Enumerable.Range(0, count).Select(index => Game("game-" + index, playable: true)).ToList();

        private static FrontDoorGame Game(string id, bool playable, bool host = true) =>
            new FrontDoorGame(id, "Game " + id, "A game.", "Open Sandbox", playable, host, playable ? string.Empty : "needs a package");

        private static void Expect(NativeModeVerdict verdict, NativeModeVerdictKind kind, string message, string what) =>
            That(verdict.Kind == kind && verdict.Message == message, what + " (got " + verdict.Kind + ": " + verdict.Message + ")");

        private static void That(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
