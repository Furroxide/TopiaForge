using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TopiaForge.ModManager.Core
{
    /// <summary>
    /// Every word the front door, the corner card, the launch curtain and the one-time notice show, in one place, so the
    /// copy stays consistent and the tests can hold it. Robotopia's own buttons keep their own names: the demo, the saved
    /// game and level select.
    /// </summary>
    public static class FrontDoorText
    {
        public const string Brand = "TOPIAFORGE";
        public const string PlayAgain = "PLAY AGAIN";
        public const string ReadyToPlay = "READY TO PLAY";
        public const string Play = "PLAY";
        public const string Host = "HOST";
        public const string PlayRow = "Play";
        public const string JoinAGame = "Join a game";
        public const string Settings = "Settings";
        public const string Audio = "Audio";
        public const string Quit = "Quit";
        public const string Cancel = "Cancel";
        public const string Mods = "Mods";
        public const string Multiplayer = "Multiplayer";
        public const string NativeGroupTitle = "Robotopia's own modes";
        public const string StartDemo = "Start demo";
        public const string LoadLastSave = "Load last save";
        public const string LevelSelect = "Level select";
        public const string RestartWithoutMods = "Restart without mods";
        public const string TryAgain = "Try again";
        public const string LeaveGame = "Leave game";
        public const string PlaysAsNormal = "Plays as normal";
        public const string OffInThisProfile = "Off in this profile";
        public const string Modded = "Modded";
        public const string OnlyInTheirOwnGames = "Your mods only run inside their own games.";
        public const string NoGameplayChange = "Your mods don't change them.";
        public const string SafeModeTag = "TopiaForge safe mode · no mods loaded";
        public const string NoModsTag = "TopiaForge · no mods loaded";
        public const string QuitTitle = "Quit Robotopia?";
        public const string QuitBody = "TopiaForge unloads your mods first.";
        public const string WaitingEyebrow = "IN SOMEONE ELSE'S GAME";
        public const string WaitingTitle = "Waiting for the host";
        public const string WaitingFallback = "You join the host's next world.";
        public const string NoGamesTitle = "No game in this profile can start";
        public const string Starting = "STARTING";
        public const string CurtainCancelNote = "Cancel returns to the main menu.";
        public const string CurtainTip = "Press F10 any time to open TopiaForge.";
        public const string ModsReady = "Mods ready";
        public const string DontAskAgain = "Don't ask again for this profile";
        public const string StartAnyway = "Start anyway";
        public const string GameScreenUnavailable = "That screen can't open from here on this game build. Open it from the game's pause menu.";
        public const string RestartElsewhere = "To play without mods, quit and choose Launch Safe in TopiaForge.";
        public const string RestartingWithoutMods = "Closing Robotopia. TopiaForge starts it again without mods.";
        public const string RefuseWhileWaiting = "You're waiting in someone else's game. Leave it first to play Robotopia's own modes.";
        public const string RefuseWhileStarting = "A game is starting. Wait for it, or cancel it first.";
        public const string UseTheFrontDoor = "Pick Robotopia's own modes from the TopiaForge menu.";
        public const string StartupFailedFallback = "It could not start. TopiaForge's log has the details.";
        public const string CancelFailed = "The start couldn't be cancelled. Try Cancel again in a moment.";
        public const string ReturnFailed = "TopiaForge couldn't return to the main menu. Press F10 to open TopiaForge.";

        /// <summary>
        /// The eyebrow of the curtain that stays up after a start ended short of running: the game is stopping while the
        /// menu is still up, and goes back to the main menu once it is not.
        /// </summary>
        public static string ReturningEyebrow(bool atMenu) => atMenu ? "STOPPING" : "BACK TO THE MAIN MENU";

        /// <summary>
        /// The line under the game's name on that curtain, by how the start ended and whether the menu is still up. It
        /// mentions the way back only when there is one to take.
        /// </summary>
        public static string ReturningLine(bool cancelled, bool atMenu)
        {
            if (atMenu) return cancelled ? "Cancelled. Stopping it…" : "It didn't start. Stopping it…";
            return cancelled ? "Cancelled. Returning to the main menu…" : "It didn't start. Returning to the main menu, where its card says why…";
        }

        /// <summary>
        /// Why the front door offers none of Robotopia's own modes on a build without the guard. With Restart without mods on
        /// offer, that button is the way out; otherwise the line says how, in the launcher's own words.
        /// </summary>
        public static string NativeModesUnavailable(bool canRestartWithoutMods) => canRestartWithoutMods
            ? "TopiaForge can't start Robotopia's own modes on this game build."
            : "TopiaForge can't start Robotopia's own modes on this game build. To play them, quit and choose Launch Safe in TopiaForge.";

        /// <summary>
        /// The corner card's warning for a build where the guard covers <paramref name="guardedModes"/> of the game's three
        /// buttons; empty when it covers all three.
        /// </summary>
        public static string ButtonsUnchecked(int guardedModes)
        {
            if (guardedModes >= 3) return string.Empty;
            return guardedModes <= 0
                ? "On this game build, TopiaForge can't check the game's own buttons, so they start these modes without asking."
                : "On this game build, TopiaForge can't check every one of the game's own buttons, so some may start these modes "
                    + "without asking.";
        }

        /// <summary>"1 mod" or "14 mods".</summary>
        public static string ModCount(int count) => count == 1 ? "1 mod" : count.ToString(CultureInfo.InvariantCulture) + " mods";

        /// <summary>The Mods button: "Mods · 14".</summary>
        public static string ModsButton(int count) => Mods + " · " + count.ToString(CultureInfo.InvariantCulture);

        /// <summary>"Changed by 1 mod" or "Changed by 2 mods".</summary>
        public static string ChangedBy(int count) => "Changed by " + ModCount(count);

        /// <summary>"MORE IN THIS PROFILE".</summary>
        public static string MoreGames => "MORE IN THIS PROFILE";

        /// <summary>The way back from a list the front door opened from its folded row.</summary>
        public const string Back = "‹ Back";

        /// <summary>The folded list of more games: "More in this profile · 1 game ›" or "· 2 games ›".</summary>
        public static string MoreFolded(int count) =>
            "More in this profile · " + (count == 1 ? "1 game" : count.ToString(CultureInfo.InvariantCulture) + " games") + " ›";

        /// <summary>The folded group of Robotopia's own modes, with its chip: "Robotopia's own modes · Changed by 2 mods ›".</summary>
        public static string NativeFolded(string chip) => NativeGroupTitle + " · " + chip + " ›";

        public static string FindingGames(int modCount) => "Finding the games in your " + ModCount(modCount) + "…";

        /// <summary>A list of names a person would say: "A", "A and B", "A, B and C", "A, B and 2 more".</summary>
        public static string Names(IReadOnlyList<string> names)
        {
            if (names == null || names.Count == 0) return string.Empty;
            if (names.Count == 1) return names[0];
            if (names.Count == 2) return names[0] + " and " + names[1];
            if (names.Count == 3) return names[0] + ", " + names[1] + " and " + names[2];
            return names[0] + ", " + names[1] + " and " + (names.Count - 2).ToString(CultureInfo.InvariantCulture) + " more";
        }

        public static string Names(IEnumerable<PackageNativeModes> packages) =>
            Names(packages.Select(package => package.DisplayName).ToList());

        /// <summary>Why Robotopia's own modes are off, naming the packages behind it.</summary>
        public static string ModesOffSentence(NativeModesDecision decision) =>
            "Robotopia's own modes are off in this profile: " + Names(decision.Reasons) + " can't run in them.";

        /// <summary>The line under the group title: what this profile does to Robotopia's own modes.</summary>
        public static string GroupCaption(NativeModesDecision decision, bool hasGames, string saveLine)
        {
            switch (decision.Effect)
            {
                case NativeModesEffect.Unsupported:
                    return Names(decision.Reasons) + " can't run in them. Your save stays untouched.";
                case NativeModesEffect.Modified:
                    return Join(Names(decision.Reasons) + (decision.Reasons.Count == 1 ? " changes them." : " change them."), saveLine);
                default:
                    return hasGames ? OnlyInTheirOwnGames : NoGameplayChange;
            }
        }

        /// <summary>The corner card's sentence for a profile that keeps Robotopia's menu.</summary>
        public static string CornerSentence(NativeModesDecision decision)
        {
            switch (decision.Effect)
            {
                case NativeModesEffect.Modified:
                    return Names(decision.Reasons) + (decision.Reasons.Count == 1 ? " changes" : " change")
                        + " the demo, your save and every level.";
                case NativeModesEffect.Unsupported:
                    return ModesOffSentence(decision);
                default:
                    return "Robotopia's own modes play as normal.";
            }
        }

        /// <summary>
        /// What the launcher did with the save before this launch, in the player's words, or empty when there is nothing to
        /// say: a profile that leaves the modes as they are, or no save to protect yet.
        /// </summary>
        public static string SaveLine(SaveCopyRecord? record, bool startedByLauncher, DateTime nowLocal, Func<DateTime, DateTime> toLocal)
        {
            if (toLocal == null) throw new ArgumentNullException(nameof(toLocal));
            if (record == null)
            {
                return startedByLauncher
                    ? "TopiaForge didn't copy your save before this launch."
                    : "Your save isn't copied: this game wasn't started from TopiaForge.";
            }

            switch (record.Status)
            {
                case SaveCopyStatus.Copied:
                case SaveCopyStatus.Unchanged:
                    return "Save copied " + When(toLocal(record.CopiedAtUtc!.Value), nowLocal) + ". Put it back from TopiaForge.";
                case SaveCopyStatus.NoSave:
                    return string.Empty;
                case SaveCopyStatus.Off:
                    return "Save copies are off for this profile.";
                case SaveCopyStatus.Unsupported:
                    return "TopiaForge can't copy your save on this computer.";
                default:
                    return "TopiaForge couldn't copy your save before this launch.";
            }
        }

        /// <summary>Whether the save line is a warning: the save is at risk and no copy protects it.</summary>
        public static bool SaveAtRisk(SaveCopyRecord? record) =>
            record == null || (!record.CopyExists && record.Status != SaveCopyStatus.NoSave);

        /// <summary>"today at 18:02", "yesterday at 07:00" or "on 29 Nov at 07:00".</summary>
        public static string When(DateTime local, DateTime nowLocal)
        {
            var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (local.Date == nowLocal.Date) return "today at " + time;
            if (local.Date == nowLocal.Date.AddDays(-1)) return "yesterday at " + time;
            return "on " + local.ToString("d MMM", CultureInfo.InvariantCulture) + " at " + time;
        }

        public static string NoticeTitle(NativeModeEntry entry)
        {
            switch (entry)
            {
                case NativeModeEntry.LoadLastSave: return "Load your last save with mods?";
                case NativeModeEntry.LevelSelect: return "Open level select with mods?";
                default: return "Start the demo with mods?";
            }
        }

        public static string NoticeConfirm(NativeModeEntry entry)
        {
            switch (entry)
            {
                case NativeModeEntry.LoadLastSave: return "Load with mods";
                case NativeModeEntry.LevelSelect: return "Continue with mods";
                default: return "Start with mods";
            }
        }

        public static string NoticeIntro(NativeModesDecision decision) =>
            (decision.Reasons.Count == 1 ? "One mod" : ModCountWord(decision.Reasons.Count) + " mods")
            + " in this profile " + (decision.Reasons.Count == 1 ? "changes" : "change") + " how Robotopia plays:";

        /// <summary>The first sentence of a package description, for the notice; empty when there is none.</summary>
        public static string FirstSentence(string? description)
        {
            if (string.IsNullOrWhiteSpace(description)) return string.Empty;
            var text = description!.Trim();
            var end = text.IndexOf(". ", StringComparison.Ordinal);
            var sentence = end < 0 ? text : text.Substring(0, end + 1);
            return sentence.Length <= 140 ? sentence : sentence.Substring(0, 139).TrimEnd() + "…";
        }

        public static string StartingStep(string worldName) => "Loading " + worldName;

        public static string StartStep(string title) => "Starting " + title;

        public static string GameDidNotStart(string title) => title + " didn't start.";

        private static string ModCountWord(int count)
        {
            switch (count)
            {
                case 2: return "Two";
                case 3: return "Three";
                case 4: return "Four";
                default: return count.ToString(CultureInfo.InvariantCulture);
            }
        }

        private static string Join(string first, string second) =>
            string.IsNullOrEmpty(second) ? first : first + " " + second;
    }
}
