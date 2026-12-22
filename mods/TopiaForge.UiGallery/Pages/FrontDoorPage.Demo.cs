using System;
using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>
    /// One FRONT DOOR page's views: the manager's own front door, corner card, launch curtain and one-time notice, drawn from
    /// made-up facts through the real model, and asking the real gate before Robotopia's own modes would start. Every action
    /// shows what the game would do as a toast: nothing starts, quits or relaunches. Dispose takes every view down, with its
    /// layers and its places on the dismiss stack.
    /// </summary>
    internal sealed class FrontDoorDemo : IDisposable
    {
        private readonly UiHost host;
        private readonly FrontDoorView frontDoor;
        private readonly CornerCardView cornerCard;
        private readonly LaunchCurtainView curtain;
        private readonly NativeModesNotice notice;
        private readonly FakeStart start;
        private FrontDoorState state = FrontDoorState.Games;
        private FrontDoorFacts? facts;
        private FrontDoorModel? model;
        private string? walking;
        private string? played;
        private bool menuShown;
        private bool consented;
        private bool disposed;

        internal FrontDoorDemo(TopiaForgeContainer page, UiHost host)
        {
            Page = page;
            this.host = host;
            frontDoor = new FrontDoorView(host, new FrontDoorActions
            {
                Play = Play,
                Host = game => Say("HOST would open TopiaForge's HOST screen for " + game.Title + "."),
                StartNative = StartNative,
                OpenMods = () => Say("Mods would open TopiaForge's mod list."),
                Join = () => Say("Join a game would open TopiaForge's Multiplayer tab."),
                Settings = () => Say("Settings would open Robotopia's own settings."),
                Audio = () => Say("Audio would open Robotopia's own audio setup."),
                Quit = () => Say("Quit would ask \"" + FrontDoorText.QuitTitle + "\" first. The gallery quits nothing."),
                RestartWithoutMods = RestartWithoutMods,
                OpenSession = () => Say("Leave game would open TopiaForge's SESSION screen."),
            });
            cornerCard = new CornerCardView(host, () => Say("Mods would open TopiaForge's mod list."),
                () => Say("Multiplayer would open TopiaForge's Multiplayer tab."));
            curtain = new LaunchCurtainView(host, CancelStart);
            notice = new NativeModesNotice(host);
            start = new FakeStart(curtain, Ended);
        }

        internal TopiaForgeContainer Page { get; }

        /// <summary>Whether the launcher started this game: it decides the save line and Restart without mods.</summary>
        internal bool StartedByLauncher { get; set; } = true;

        /// <summary>Whether live multiplayer is on: HOST, Join a game and the corner card's Multiplayer.</summary>
        internal bool LiveMultiplayer { get; set; } = true;

        /// <summary>Shows <paramref name="next"/> on the front door, the corner card or the tag, as the main menu would.</summary>
        internal void Show(FrontDoorState next)
        {
            if (disposed) return;
            start.Stop();
            notice.Close();
            state = next;
            played = null;
            // Each state is a profile of its own, so the notice asks again, as it would for a new profile.
            consented = false;
            menuShown = true;
            Draw();
        }

        /// <summary>Draws the state again after a toggle changed a fact, unless a start covers the menu.</summary>
        internal void Redraw()
        {
            if (!disposed && menuShown && !start.Active) Draw();
        }

        /// <summary>Walks the curtain through a start of Zombies, as PLAY does.</summary>
        internal void Walk() => Play(FrontDoorFakes.Zombies);

        /// <summary>Holds the curtain at one of its three phases until it is cancelled.</summary>
        internal void Hold(int phase)
        {
            if (disposed) return;
            Cover(FrontDoorFakes.Zombies.Id);
            start.Hold(FrontDoorFakes.Zombies.Title, FrontDoorFakes.Zombies.WorldName, ModCount(), phase);
        }

        /// <summary>Shows the curtain on the way back to the menu after a start that was cancelled or did not start.</summary>
        internal void Return(bool cancelled, bool atMenu)
        {
            if (disposed) return;
            Cover(FrontDoorFakes.Zombies.Id);
            start.Return(FrontDoorFakes.Zombies.Title, cancelled, atMenu);
        }

        /// <summary>Opens the one-time notice before Robotopia's own modes start in a modded profile.</summary>
        internal void ShowNotice(NativeModeEntry entry, bool atRisk)
        {
            if (disposed) return;
            Ask(entry, FrontDoorFakes.Notice(atRisk, StartedByLauncher, LiveMultiplayer), remember => Say(WouldStart(entry, remember)));
        }

        internal void HideAll()
        {
            if (disposed) return;
            menuShown = false;
            start.Stop();
            notice.Close();
            frontDoor.Hide();
            cornerCard.Hide();
        }

        internal void Tick(float deltaTime)
        {
            if (disposed) return;
            start.Tick(deltaTime);
            // The front door follows the gallery's UI scale: at 1.5 or more it folds its lists.
            frontDoor.Tick();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            start.Stop();
            notice.Close();
            frontDoor.Dispose();
            cornerCard.Dispose();
            curtain.Dispose();
        }

        private void Draw()
        {
            facts = FrontDoorFakes.For(state, StartedByLauncher, LiveMultiplayer);
            if (played != null) facts.PreferredGameId = played;
            model = FrontDoorModel.Build(facts);
            // The manager's own rule for which view shows which surface.
            if (model.Surface == FrontDoorSurface.FrontDoor || model.Surface == FrontDoorSurface.Waiting) frontDoor.Show(model);
            else frontDoor.Hide();
            if (model.Surface == FrontDoorSurface.CornerCard || model.Surface == FrontDoorSurface.Tag)
                cornerCard.Show(model, LiveMultiplayer);
            else cornerCard.Hide();
        }

        /// <summary>A start covers the menu: the curtain takes the screen, as in the game.</summary>
        private void Cover(string gameId)
        {
            walking = gameId;
            notice.Close();
            frontDoor.Hide();
            cornerCard.Hide();
        }

        private void Play(FrontDoorGame game)
        {
            if (disposed) return;
            Cover(game.Id);
            start.Walk(game.Title, game.WorldName, ModCount());
        }

        /// <summary>The curtain's Cancel, or Back on it.</summary>
        private void CancelStart() => start.Cancel();

        private void Ended(FakeStartEnd how, string title)
        {
            if (disposed) return;
            switch (how)
            {
                case FakeStartEnd.Ran:
                    Say(title + " would be running now. When it ends, the front door offers it again.", TopiaForgeTone.Success);
                    state = FrontDoorState.PlayAgain;
                    break;
                case FakeStartEnd.Failed:
                    state = FrontDoorState.FailedStart;
                    break;
            }

            played = how == FakeStartEnd.Ran ? walking : null;
            menuShown = true;
            Draw();
        }

        private void StartNative(NativeModeEntry entry)
        {
            if (facts == null) return;
            var verdict = Verdict(entry);
            if (verdict.Kind == NativeModeVerdictKind.Refuse) Say(verdict.Message, TopiaForgeTone.Warning);
            else if (verdict.Kind == NativeModeVerdictKind.AskFirst) Ask(entry, facts, remember => Confirmed(entry, remember));
            else Say(WouldStart(entry, remember: false));
        }

        /// <summary>What the gate says, with the facts on screen, as the manager asks it.</summary>
        private NativeModeVerdict Verdict(NativeModeEntry entry) => NativeModesGate.Decide(new NativeModeAttempt(facts!.Decision)
        {
            FromFrontDoor = true,
            FrontDoorShowing = frontDoor.IsShown,
            FrontDoorOffersModes = model?.NativeGroup.ShowModes ?? false,
            GameStarting = start.Active,
            WaitingInSomeoneElsesGame = facts.WaitingInSomeoneElsesGame,
            Consented = consented,
        });

        private void Ask(NativeModeEntry entry, FrontDoorFacts asked, Action<bool> confirm)
        {
            var shown = FrontDoorModel.Build(asked);
            notice.Show(entry, asked.Decision, FrontDoorFakes.Descriptions, shown.SaveLine, shown.NativeGroup.SaveAtRisk,
                asked.CanRestartWithoutMods, confirm, RestartWithoutMods);
        }

        /// <summary>The player agreed on the notice. Like the manager, the gate is asked again before anything would start.</summary>
        private void Confirmed(NativeModeEntry entry, bool remember)
        {
            consented = true;
            var verdict = Verdict(entry);
            if (verdict.Kind == NativeModeVerdictKind.Refuse) Say(verdict.Message, TopiaForgeTone.Warning);
            else Say(WouldStart(entry, remember));
        }

        private void RestartWithoutMods() =>
            Say("Restart without mods would close Robotopia for TopiaForge to start it again. The gallery restarts nothing.");

        private int ModCount() => facts?.LoadedModCount ?? FrontDoorFakes.For(FrontDoorState.Games, StartedByLauncher, LiveMultiplayer).LoadedModCount;

        private void Say(string text, TopiaForgeTone tone = TopiaForgeTone.Neutral) => host.Toast(text, tone);

        private static string WouldStart(NativeModeEntry entry, bool remember) =>
            Name(entry) + " would start now" + (remember ? ", and this profile would not ask again." : ".") + " The gallery starts nothing.";

        private static string Name(NativeModeEntry entry) => entry switch
        {
            NativeModeEntry.LoadLastSave => FrontDoorText.LoadLastSave,
            NativeModeEntry.LevelSelect => FrontDoorText.LevelSelect,
            _ => FrontDoorText.StartDemo,
        };
    }
}
