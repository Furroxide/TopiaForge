using System;
using System.Collections.Generic;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>
    /// The main menu's own views with fake facts: the front door, the corner card and its tags, the launch curtain and the
    /// one-time notice. The buttons switch them through the states the front door's design lists. The views are the manager's
    /// own source, compiled in here; only the facts behind them are made up, and nothing here starts, quits or relaunches
    /// anything.
    /// </summary>
    internal static class FrontDoorPage
    {
        private static readonly List<FrontDoorDemo> Demos = new List<FrontDoorDemo>();

        public static void Build(TopiaForgeContainer page, UiHost host)
        {
            var demo = new FrontDoorDemo(page, host);
            Demos.Add(demo);
            page.SectionHeader("FRONT DOOR");
            page.Label(
                "The main menu's own views over made-up facts. Nothing here starts, quits or relaunches anything: each action shows a toast. "
                + "At the gallery's UI scale 1.5 or more, the front door folds its two lists into rows that open them.",
                TopiaForgeTextStyle.Caption).Tone(TopiaForgeTone.Muted);
            var options = page.Row(TopiaForgeGap.Sm);
            options.Toggle("Started by TopiaForge", demo.StartedByLauncher, on => { demo.StartedByLauncher = on; demo.Redraw(); });
            options.Toggle("Live multiplayer", demo.LiveMultiplayer, on => { demo.LiveMultiplayer = on; demo.Redraw(); });
            options.Button("HIDE ALL", () => demo.HideAll(), TopiaForgeButtonStyle.Ghost);

            var profile = page.Row(TopiaForgeGap.Sm);
            State(profile, demo, "PROFILE WITH GAMES", FrontDoorState.Games);
            State(profile, demo, "MODDED", FrontDoorState.Modded);
            State(profile, demo, "MODES OFF", FrontDoorState.ModesOff);
            State(profile, demo, "PLAY AGAIN", FrontDoorState.PlayAgain);
            var states = page.Row(TopiaForgeGap.Sm);
            State(states, demo, "FINDING GAMES", FrontDoorState.FindingGames);
            State(states, demo, "FAILED START", FrontDoorState.FailedStart);
            State(states, demo, "WAITING", FrontDoorState.Waiting);
            State(states, demo, "UNGUARDED", FrontDoorState.Unguarded);
            State(states, demo, "UNSUPPORTED", FrontDoorState.Unsupported);

            page.SectionHeader("CORNER CARD AND TAGS");
            var card = page.Row(TopiaForgeGap.Sm);
            State(card, demo, "CHANGES NOTHING", FrontDoorState.CardUnaffected);
            State(card, demo, "SAVE COPIED", FrontDoorState.CardSaveCopied);
            State(card, demo, "COPIES OFF", FrontDoorState.CardCopiesOff);
            var tags = page.Row(TopiaForgeGap.Sm);
            State(tags, demo, "SOME UNCHECKED", FrontDoorState.CardSomeUnchecked);
            State(tags, demo, "ALL UNCHECKED", FrontDoorState.CardAllUnchecked);
            State(tags, demo, "SAFE MODE", FrontDoorState.SafeMode);
            State(tags, demo, "NO MODS", FrontDoorState.NoMods);

            page.SectionHeader("LAUNCH CURTAIN");
            var phases = page.Row(TopiaForgeGap.Sm);
            phases.Button("START", () => Use(demo).Walk(), TopiaForgeButtonStyle.Outline);
            phases.Button("PREPARING", () => Use(demo).Hold(0), TopiaForgeButtonStyle.Ghost);
            phases.Button("LOADING WORLD", () => Use(demo).Hold(1), TopiaForgeButtonStyle.Ghost);
            phases.Button("STARTING MODE", () => Use(demo).Hold(2), TopiaForgeButtonStyle.Ghost);
            var atMenu = page.Row(TopiaForgeGap.Sm);
            atMenu.Button("CANCELLED AT MENU", () => Use(demo).Return(cancelled: true, atMenu: true), TopiaForgeButtonStyle.Ghost);
            atMenu.Button("FAILED AT MENU", () => Use(demo).Return(cancelled: false, atMenu: true), TopiaForgeButtonStyle.Ghost);
            var inWorld = page.Row(TopiaForgeGap.Sm);
            inWorld.Button("CANCELLED IN A WORLD", () => Use(demo).Return(cancelled: true, atMenu: false), TopiaForgeButtonStyle.Ghost);
            inWorld.Button("FAILED IN A WORLD", () => Use(demo).Return(cancelled: false, atMenu: false), TopiaForgeButtonStyle.Ghost);

            page.SectionHeader("ONE-TIME NOTICE");
            var notices = page.Row(TopiaForgeGap.Sm);
            notices.Button("SAVE COPIED", () => Use(demo).ShowNotice(NativeModeEntry.StartDemo, atRisk: false), TopiaForgeButtonStyle.Outline);
            notices.Button("SAVE AT RISK", () => Use(demo).ShowNotice(NativeModeEntry.LoadLastSave, atRisk: true), TopiaForgeButtonStyle.Outline);
            page.Label(
                "The front door and the corner card sit under this window: close the gallery with F8 to see them alone. As in the "
                + "game, Back does nothing on the front door and cancels a start on the curtain, and neither lets a later Back through "
                + "while it shows, so F8 is the way out. Here keys and a controller reach a view only while one of its controls has "
                + "the focus: the curtain's Cancel takes it as the curtain opens, where the game's first press selects it.",
                TopiaForgeTextStyle.Caption).Tone(TopiaForgeTone.Muted);
        }

        /// <summary>Advances the made-up starts under the curtain; called once per frame by the gallery.</summary>
        public static void Tick(float deltaTime)
        {
            var dt = float.IsNaN(deltaTime) || deltaTime < 0f ? 0f : Math.Min(deltaTime, 0.25f);
            for (var index = 0; index < Demos.Count; index++) Demos[index].Tick(dt);
        }

        /// <summary>Takes down the views of a page the gallery is about to clear: their layers, notice and dismiss-stack places.</summary>
        public static void Detach(TopiaForgeContainer page)
        {
            for (var index = Demos.Count - 1; index >= 0; index--)
            {
                var demo = Demos[index];
                if (!ReferenceEquals(demo.Page, page)) continue;
                Demos.RemoveAt(index);
                demo.Dispose();
            }
        }

        public static void Reset()
        {
            var demos = Demos.ToArray();
            Demos.Clear();
            foreach (var demo in demos) demo.Dispose();
        }

        private static void State(TopiaForgeContainer row, FrontDoorDemo demo, string label, FrontDoorState state) =>
            row.Button(label, () => Use(demo).Show(state), TopiaForgeButtonStyle.Outline);

        /// <summary>One page's views show at a time: the other gallery window's FRONT DOOR page hides its own first.</summary>
        private static FrontDoorDemo Use(FrontDoorDemo demo)
        {
            foreach (var other in Demos)
            {
                if (!ReferenceEquals(other, demo)) other.HideAll();
            }

            return demo;
        }
    }
}
