using System;
using System.Collections.Generic;
using System.Linq;

namespace TopiaForge.ModManager.Core
{
    /// <summary>What the main menu shows over Robotopia's own menu.</summary>
    public enum FrontDoorSurface
    {
        /// <summary>Robotopia's menu as it is, with a small tag: Safe Mode, or no mods loaded.</summary>
        Tag = 0,

        /// <summary>Robotopia's menu with one TopiaForge corner card: mods that run in Robotopia's own modes.</summary>
        CornerCard = 1,

        /// <summary>The TopiaForge front door in place of Robotopia's buttons: a profile with games of its own.</summary>
        FrontDoor = 2,

        /// <summary>The waiting card: this game follows someone else's session.</summary>
        Waiting = 3,
    }

    /// <summary>One game a profile can start, as the front door lists it.</summary>
    public sealed class FrontDoorGame
    {
        public FrontDoorGame(string id, string title, string description, string worldName, bool canPlay, bool canHost,
            string blockText, string packageId = "", string packageName = "")
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Title = string.IsNullOrWhiteSpace(title) ? id : title;
            Description = description ?? string.Empty;
            WorldName = worldName ?? string.Empty;
            CanPlay = canPlay;
            CanHost = canHost;
            BlockText = blockText ?? string.Empty;
            PackageId = packageId ?? string.Empty;
            PackageName = packageName ?? string.Empty;
        }

        public string Id { get; }
        public string Title { get; }
        public string Description { get; }

        /// <summary>The world it starts in, as players know it.</summary>
        public string WorldName { get; }

        /// <summary>Whether it can start now; <see cref="BlockText"/> says why not.</summary>
        public bool CanPlay { get; }

        /// <summary>Whether a hosted session can start with it: it replaces the scene.</summary>
        public bool CanHost { get; }

        public string BlockText { get; }
        public string PackageId { get; }
        public string PackageName { get; }
    }

    /// <summary>Everything the main menu needs to decide what to show. Gathered by the runtime each time it changes.</summary>
    public sealed class FrontDoorFacts
    {
        public FrontDoorFacts(NativeModesDecision decision) =>
            Decision = decision ?? throw new ArgumentNullException(nameof(decision));

        public NativeModesDecision Decision { get; }
        public bool SafeMode { get; set; }
        public int LoadedModCount { get; set; }
        public IReadOnlyList<FrontDoorGame> Games { get; set; } = Array.Empty<FrontDoorGame>();

        /// <summary>World discovery has not finished, so the list of games is not final yet.</summary>
        public bool FindingGames { get; set; }

        /// <summary>A loaded package declares a launch target, so the profile has games to find.</summary>
        public bool DeclaresGames { get; set; }

        /// <summary>
        /// How many of Robotopia's three own modes the guard covers on this build. Short of all three, the front door cannot
        /// start them, and the game's own buttons the guard misses start them unchecked.
        /// </summary>
        public int GuardedModes { get; set; } = 3;

        /// <summary>The guard covers all three of Robotopia's own modes.</summary>
        public bool NativeModesGuarded => GuardedModes >= 3;

        /// <summary>A launcher started this game, so it owed the game a save-copy record.</summary>
        public bool StartedByLauncher { get; set; }

        /// <summary>The game to offer first: the one just played, or the one the launcher or the player picked.</summary>
        public string? PreferredGameId { get; set; }

        /// <summary>The preferred game is the one just played, so the front door offers it again.</summary>
        public bool PreferredIsReplay { get; set; }

        /// <summary>A game that failed to start from the front door, and why.</summary>
        public string? FailedGameId { get; set; }
        public string FailureText { get; set; } = string.Empty;

        public SaveCopyRecord? SaveCopy { get; set; }
        public DateTime NowLocal { get; set; } = DateTime.Now;
        public Func<DateTime, DateTime> ToLocal { get; set; } = utc => utc.ToLocalTime();

        /// <summary>Live multiplayer is on, so hosting and joining are offered.</summary>
        public bool MultiplayerAvailable { get; set; }

        /// <summary>This game waits in someone else's session.</summary>
        public bool WaitingInSomeoneElsesGame { get; set; }

        /// <summary>The runtime's own line for why it waits, when it has one.</summary>
        public string WaitingLine { get; set; } = string.Empty;

        /// <summary>The launcher that started this game can start it again without mods.</summary>
        public bool CanRestartWithoutMods { get; set; }
    }

    /// <summary>The front door's hero card: the profile's game, offered first.</summary>
    public sealed class FrontDoorHero
    {
        internal FrontDoorHero(FrontDoorGame game, string eyebrow, bool canHost, string failure)
        {
            Game = game;
            Eyebrow = eyebrow;
            CanHost = canHost;
            Failure = failure;
        }

        public FrontDoorGame Game { get; }
        public string Eyebrow { get; }
        public bool CanHost { get; }

        /// <summary>Why the last start failed, shown on the card; empty when it did not.</summary>
        public string Failure { get; }
    }

    /// <summary>The "Robotopia's own modes" group, or the corner card's state.</summary>
    public sealed class FrontDoorNativeGroup
    {
        internal FrontDoorNativeGroup(NativeModesEffect effect, string chip, string caption, bool showModes, bool showRestart,
            bool saveAtRisk)
        {
            Effect = effect;
            Chip = chip;
            Caption = caption;
            ShowModes = showModes;
            ShowRestart = showRestart;
            SaveAtRisk = saveAtRisk;
        }

        public NativeModesEffect Effect { get; }
        public string Chip { get; }
        public string Caption { get; }

        /// <summary>Start demo, Load last save and Level select are offered.</summary>
        public bool ShowModes { get; }

        /// <summary>Restart without mods is offered.</summary>
        public bool ShowRestart { get; }

        public bool SaveAtRisk { get; }
    }

    /// <summary>What the main menu shows, decided from <see cref="FrontDoorFacts"/>.</summary>
    public sealed class FrontDoorModel
    {
        private FrontDoorModel(FrontDoorSurface surface, FrontDoorFacts facts)
        {
            Surface = surface;
            Facts = facts;
        }

        public FrontDoorSurface Surface { get; }
        public FrontDoorFacts Facts { get; }
        public FrontDoorHero? Hero { get; private set; }
        public IReadOnlyList<FrontDoorGame> MoreGames { get; private set; } = Array.Empty<FrontDoorGame>();
        public FrontDoorNativeGroup NativeGroup { get; private set; } = null!;
        public string ModsButton => FrontDoorText.ModsButton(Facts.LoadedModCount);
        public string TagText => Facts.SafeMode ? FrontDoorText.SafeModeTag : FrontDoorText.NoModsTag;
        public string CornerSentence => FrontDoorText.CornerSentence(Facts.Decision);

        /// <summary>
        /// The corner card's warning that some or all of the game's own buttons start Robotopia's own modes unchecked, for a
        /// profile whose mods change them; empty when every button is checked or nothing is at stake.
        /// </summary>
        public string UncheckedButtonsText => Facts.Decision.Effect == NativeModesEffect.Modified
            ? FrontDoorText.ButtonsUnchecked(Facts.GuardedModes)
            : string.Empty;

        public bool ButtonsUnchecked => UncheckedButtonsText.Length != 0;
        public string SaveLine => FrontDoorText.SaveLine(Facts.SaveCopy, Facts.StartedByLauncher, Facts.NowLocal, Facts.ToLocal);
        public string WaitingLine => Facts.WaitingLine.Length != 0 ? Facts.WaitingLine : FrontDoorText.WaitingFallback;
        public string LoadingText => FrontDoorText.FindingGames(Facts.LoadedModCount);

        /// <summary>The front door shows the games still being found, rather than an empty panel.</summary>
        public bool ShowsLoading => Hero == null && Facts.FindingGames;

        /// <summary>The front door has no game to offer and says why.</summary>
        public bool ShowsNoGames => Hero == null && !Facts.FindingGames && Surface == FrontDoorSurface.FrontDoor;

        /// <summary>The reasons no game can start, one per game.</summary>
        public IReadOnlyList<string> NoGameReasons => Facts.Games.Select(game => game.Title + ": " + game.BlockText).ToList();

        public bool ShowsJoin => Facts.MultiplayerAvailable;

        public static FrontDoorModel Build(FrontDoorFacts facts)
        {
            if (facts == null) throw new ArgumentNullException(nameof(facts));
            var model = new FrontDoorModel(SurfaceFor(facts), facts);
            model.NativeGroup = GroupFor(facts);
            if (model.Surface != FrontDoorSurface.FrontDoor) return model;

            var hero = facts.Games.FirstOrDefault(game => game.CanPlay && Same(game.Id, facts.PreferredGameId))
                ?? facts.Games.FirstOrDefault(game => game.CanPlay);
            if (hero != null)
            {
                var replay = facts.PreferredIsReplay && Same(hero.Id, facts.PreferredGameId);
                model.Hero = new FrontDoorHero(hero, replay ? FrontDoorText.PlayAgain : FrontDoorText.ReadyToPlay,
                    hero.CanHost && facts.MultiplayerAvailable,
                    Same(hero.Id, facts.FailedGameId) ? facts.FailureText : string.Empty);
                model.MoreGames = facts.Games.Where(game => !ReferenceEquals(game, hero)).ToList();
            }

            return model;
        }

        private static FrontDoorSurface SurfaceFor(FrontDoorFacts facts)
        {
            if (facts.WaitingInSomeoneElsesGame) return FrontDoorSurface.Waiting;
            if (facts.SafeMode || facts.LoadedModCount == 0) return FrontDoorSurface.Tag;
            // A profile whose mods turn Robotopia's own modes off needs the front door even without games, so the game's
            // buttons are never the way in.
            if (!facts.Decision.AllowsNativeModes) return FrontDoorSurface.FrontDoor;
            return facts.Games.Count != 0 || (facts.FindingGames && facts.DeclaresGames)
                ? FrontDoorSurface.FrontDoor
                : FrontDoorSurface.CornerCard;
        }

        private static FrontDoorNativeGroup GroupFor(FrontDoorFacts facts)
        {
            var decision = facts.Decision;
            var saveLine = decision.Effect == NativeModesEffect.Modified
                ? FrontDoorText.SaveLine(facts.SaveCopy, facts.StartedByLauncher, facts.NowLocal, facts.ToLocal)
                : string.Empty;
            // Without the guard the front door can no more start these modes than check them, so it offers none of them.
            var startable = decision.AllowsNativeModes && facts.NativeModesGuarded;
            var chip = decision.Effect switch
            {
                NativeModesEffect.Unsupported => FrontDoorText.OffInThisProfile,
                NativeModesEffect.Modified => FrontDoorText.ChangedBy(decision.Reasons.Count),
                _ => FrontDoorText.PlaysAsNormal,
            };
            var caption = decision.AllowsNativeModes && !startable
                ? FrontDoorText.NativeModesUnavailable(facts.CanRestartWithoutMods)
                : FrontDoorText.GroupCaption(decision, facts.Games.Count != 0, saveLine);
            // Restart without mods is the way out whenever the front door cannot start Robotopia's own modes.
            var showRestart = !startable && facts.CanRestartWithoutMods;
            return new FrontDoorNativeGroup(decision.Effect, chip, caption, showModes: startable, showRestart: showRestart,
                saveAtRisk: decision.Effect == NativeModesEffect.Modified && FrontDoorText.SaveAtRisk(facts.SaveCopy));
        }

        private static bool Same(string? left, string? right) =>
            left != null && right != null && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }
}
