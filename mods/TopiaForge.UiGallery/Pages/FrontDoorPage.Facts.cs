using System;
using System.Collections.Generic;
using System.Linq;
using TopiaForge.ModManager.Core;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>What the FRONT DOOR page shows on the front door, the corner card or the tag.</summary>
    internal enum FrontDoorState
    {
        Games,
        Modded,
        ModesOff,
        PlayAgain,
        FindingGames,
        FailedStart,
        Waiting,
        Unguarded,
        Unsupported,
        CardUnaffected,
        CardSaveCopied,
        CardCopiesOff,
        CardSomeUnchecked,
        CardAllUnchecked,
        SafeMode,
        NoMods,
    }

    /// <summary>
    /// Made-up facts for the FRONT DOOR page: first-party packages and games, an example package that turns Robotopia's own
    /// modes off, and a save copied a few minutes ago. Each state is rolled up and drawn through the real decision and
    /// model, exactly as the manager draws its own facts.
    /// </summary>
    internal static class FrontDoorFakes
    {
        internal const string WaitingLine = "The host is at the main menu. You join their next world.";
        internal const string FailureText = "Open Sandbox didn't finish loading. TopiaForge's log has the details.";

        internal static readonly FrontDoorGame Zombies = new FrontDoorGame("io.github.furroxide.topiaforge.zombies.menu", "Zombies",
            "Survive escalating waves of infected robots with a built-in zapper.", "Open Sandbox", canPlay: true, canHost: true,
            blockText: string.Empty, packageId: "io.github.furroxide.topiaforge.zombies", packageName: "Zombies");

        private static readonly FrontDoorGame Sandbox = new FrontDoorGame("io.github.furroxide.topiaforge.sandbox.creator.menu",
            "Sandbox", "Freeform creator sandbox: an open arena with a spawn menu for props and robots.", "Open Sandbox",
            canPlay: true, canHost: true, blockText: string.Empty, packageId: "io.github.furroxide.topiaforge.sandbox", packageName: "Sandbox");

        private static readonly FrontDoorGame FreePlay = new FrontDoorGame("io.github.furroxide.topiaforge.worlds.freeplay.menu",
            "Free Play", "Explore a world with no gameplay rules.", "Open Sandbox", canPlay: true, canHost: true,
            blockText: string.Empty, packageId: "io.github.furroxide.topiaforge.worlds", packageName: "TopiaForge Worlds");

        private static readonly FrontDoorGame Siege = new FrontDoorGame("example.clockwork-siege.menu", "Clockwork Siege",
            "Hold the clock tower against wind-up robots.", "Clockwork Tower", canPlay: true, canHost: false, blockText: string.Empty, packageId: "example.clockwork-siege", packageName: "Clockwork Siege");

        private static readonly FrontDoorGame SiegeBlocked = new FrontDoorGame("example.clockwork-siege.menu", "Clockwork Siege",
            "Hold the clock tower against wind-up robots.", "Clockwork Tower", canPlay: false, canHost: false,
            blockText: "Install the required package or choose another target: example.clockwork-siege 1.2.0.", packageId: "example.clockwork-siege", packageName: "Clockwork Siege");

        private static readonly PackageNativeModes[] Frameworks =
        {
            Declared("io.github.furroxide.topiaforge.chronos", "TopiaForge Chronos", NativeModesEffect.Unaffected),
            Declared("io.github.furroxide.topiaforge.creatorcontent", "TopiaForge Creator Content", NativeModesEffect.Unaffected),
            Declared("io.github.furroxide.topiaforge.multiplayer", "TopiaForge Multiplayer", NativeModesEffect.Unaffected),
            Declared("io.github.furroxide.topiaforge.prompts", "TopiaForge Prompts", NativeModesEffect.Unaffected),
            Declared("io.github.furroxide.topiaforge.robotkit", "TopiaForge RobotKit", NativeModesEffect.Unaffected),
            Declared("io.github.furroxide.topiaforge.performance", "TopiaForge Performance", NativeModesEffect.Unaffected),
        };

        private static readonly PackageNativeModes[] GamePackages =
        {
            Contributes("io.github.furroxide.topiaforge.worlds", "TopiaForge Worlds"),
            Contributes("io.github.furroxide.topiaforge.zombies", "Zombies"),
            Contributes("io.github.furroxide.topiaforge.sandbox", "Sandbox"),
        };

        private static readonly PackageNativeModes[] Changers =
        {
            Declared("io.github.furroxide.topiaforge.gravitygun", "Gravity Gun", NativeModesEffect.Modified),
            Declared("io.github.furroxide.topiaforge.opposite-day", "Opposite Day", NativeModesEffect.Modified),
        };

        private static readonly PackageNativeModes[] Blocker =
        {
            Declared("example.clockwork-siege", "Clockwork Siege", NativeModesEffect.Unsupported),
        };

        /// <summary>The first sentence of each changing package's description, as the manager reads them for the notice.</summary>
        internal static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["io.github.furroxide.topiaforge.gravitygun"] = FrontDoorText.FirstSentence(
                "Grab, hold, pull, and throw dynamic physics objects through TopiaForge's safe gameplay SDK."),
            ["io.github.furroxide.topiaforge.opposite-day"] = FrontDoorText.FirstSentence(
                "Makes supported robots privately choose the practical opposite of their dominant actionable instruction while "
                + "preserving valid actions, grounded world facts, and output contracts."),
        };

        /// <summary>
        /// The facts behind <paramref name="state"/>, for a game the launcher started or not, with live multiplayer or not. A
        /// save copy is the launcher's record, so the states that show one are always started by it.
        /// </summary>
        internal static FrontDoorFacts For(FrontDoorState state, bool startedByLauncher, bool liveMultiplayer)
        {
            var playable = new[] { Zombies, Sandbox, FreePlay };
            startedByLauncher |= state is FrontDoorState.CardSaveCopied or FrontDoorState.CardCopiesOff;
            switch (state)
            {
                case FrontDoorState.Modded:
                    return Facts(Frameworks.Concat(GamePackages).Concat(Changers), playable, startedByLauncher, liveMultiplayer);
                case FrontDoorState.ModesOff:
                    return Facts(Frameworks.Concat(GamePackages).Concat(Blocker), playable.Append(Siege), startedByLauncher, liveMultiplayer);
                case FrontDoorState.Unsupported:
                    return Facts(Frameworks.Concat(Blocker), Array.Empty<FrontDoorGame>(), startedByLauncher, liveMultiplayer);
                case FrontDoorState.CardUnaffected:
                    return Facts(Frameworks, Array.Empty<FrontDoorGame>(), startedByLauncher, liveMultiplayer);
                case FrontDoorState.CardSaveCopied:
                    return Facts(Frameworks.Concat(Changers), Array.Empty<FrontDoorGame>(), startedByLauncher, liveMultiplayer);
                case FrontDoorState.CardCopiesOff:
                    return Facts(Frameworks.Concat(Changers), Array.Empty<FrontDoorGame>(), startedByLauncher, liveMultiplayer,
                        SaveCopyStatus.Off);
                case FrontDoorState.CardSomeUnchecked:
                case FrontDoorState.CardAllUnchecked:
                    var card = Facts(Frameworks.Concat(Changers), Array.Empty<FrontDoorGame>(), startedByLauncher, liveMultiplayer);
                    card.GuardedModes = state == FrontDoorState.CardSomeUnchecked ? 2 : 0;
                    return card;
                case FrontDoorState.SafeMode:
                case FrontDoorState.NoMods:
                    return new FrontDoorFacts(NativeModesDecision.None)
                    {
                        SafeMode = state == FrontDoorState.SafeMode,
                        StartedByLauncher = startedByLauncher,
                        CanRestartWithoutMods = startedByLauncher,
                        MultiplayerAvailable = liveMultiplayer,
                    };
            }

            var facts = Facts(Frameworks.Concat(GamePackages), playable.Append(SiegeBlocked), startedByLauncher, liveMultiplayer);
            switch (state)
            {
                case FrontDoorState.PlayAgain:
                    facts.PreferredIsReplay = true;
                    break;
                case FrontDoorState.FindingGames:
                    facts.Games = Array.Empty<FrontDoorGame>();
                    facts.FindingGames = true;
                    break;
                case FrontDoorState.FailedStart:
                    facts.FailedGameId = Zombies.Id;
                    facts.FailureText = FailureText;
                    break;
                case FrontDoorState.Waiting:
                    facts.WaitingInSomeoneElsesGame = true;
                    facts.WaitingLine = WaitingLine;
                    break;
                case FrontDoorState.Unguarded:
                    facts.GuardedModes = 0;
                    break;
            }

            return facts;
        }

        /// <summary>
        /// The facts behind the one-time notice: a modded profile whose save the launcher copied, or one whose save is at risk
        /// because the launcher could not copy it or did not start the game.
        /// </summary>
        internal static FrontDoorFacts Notice(bool atRisk, bool startedByLauncher, bool liveMultiplayer) =>
            Facts(Frameworks.Concat(GamePackages).Concat(Changers), new[] { Zombies, Sandbox, FreePlay }, startedByLauncher || !atRisk,
                liveMultiplayer, atRisk ? SaveCopyStatus.Failed : SaveCopyStatus.Copied);

        private static FrontDoorFacts Facts(IEnumerable<PackageNativeModes> packages, IEnumerable<FrontDoorGame> games,
            bool startedByLauncher, bool liveMultiplayer, SaveCopyStatus copy = SaveCopyStatus.Copied)
        {
            var decision = NativeModesDecision.RollUp(packages);
            var listed = games.ToList();
            return new FrontDoorFacts(decision)
            {
                LoadedModCount = decision.Packages.Count,
                Games = listed,
                DeclaresGames = decision.Packages.Any(package => package.Source == NativeModesSource.Contributions),
                StartedByLauncher = startedByLauncher,
                CanRestartWithoutMods = startedByLauncher,
                PreferredGameId = Zombies.Id,
                // The launcher writes a save-copy record only for a launch that changes Robotopia's own modes.
                SaveCopy = startedByLauncher && decision.Effect == NativeModesEffect.Modified ? Copy(copy) : null,
                MultiplayerAvailable = liveMultiplayer,
            };
        }

        private static SaveCopyRecord Copy(SaveCopyStatus status) =>
            new SaveCopyRecord("gallery-launch", status,
                status == SaveCopyStatus.Copied || status == SaveCopyStatus.Unchanged ? DateTime.UtcNow.AddMinutes(-42) : (DateTime?)null);

        private static PackageNativeModes Declared(string id, string name, NativeModesEffect effect) =>
            new PackageNativeModes(id, name, effect, NativeModesSource.Declared);

        private static PackageNativeModes Contributes(string id, string name) =>
            new PackageNativeModes(id, name, NativeModesEffect.Unaffected, NativeModesSource.Contributions);
    }
}
