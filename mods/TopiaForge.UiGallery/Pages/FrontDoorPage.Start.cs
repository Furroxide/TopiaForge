using System;
using TopiaForge.ModManager;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>How a made-up start under the curtain came out.</summary>
    internal enum FakeStartEnd
    {
        /// <summary>It reached its game: the game would be running now.</summary>
        Ran,

        /// <summary>The player cancelled it, and the game went back to the menu.</summary>
        Cancelled,

        /// <summary>It did not start, and the game went back to the menu.</summary>
        Failed,
    }

    /// <summary>
    /// A made-up start under the real launch curtain. It walks the curtain through Preparing, Loading world and Starting mode,
    /// or holds it on one of them, and once cancelled or failed it keeps the curtain up on the way back to the menu for a
    /// moment, as the game does while it stops. It starts nothing: only the curtain moves.
    /// </summary>
    internal sealed class FakeStart
    {
        private const float PhaseSeconds = 1.8f;
        private const float ReturnSeconds = 3f;

        private static readonly WorldSessionPhase[] Phases =
        {
            WorldSessionPhase.Preparing, WorldSessionPhase.LoadingWorld, WorldSessionPhase.StartingMode,
        };

        private readonly LaunchCurtainView curtain;
        private readonly Action<FakeStartEnd, string> ended;
        private string title = string.Empty;
        private string world = string.Empty;
        private int mods;
        private int step = -1;
        private bool holding;
        private bool returning;
        private bool cancelled;
        private float timer;

        internal FakeStart(LaunchCurtainView curtain, Action<FakeStartEnd, string> ended)
        {
            this.curtain = curtain;
            this.ended = ended;
        }

        /// <summary>The curtain is up for a start or for the way back from one.</summary>
        internal bool Active => step >= 0 || returning;

        /// <summary>Starts walking the curtain through its three phases; it lifts once the last one is done.</summary>
        internal void Walk(string gameTitle, string worldName, int loadedMods) => Begin(gameTitle, worldName, loadedMods, 0, hold: false);

        /// <summary>Shows the curtain held at phase <paramref name="phase"/> (0 to 2) until it is cancelled.</summary>
        internal void Hold(string gameTitle, string worldName, int loadedMods, int phase) =>
            Begin(gameTitle, worldName, loadedMods, Math.Max(0, Math.Min(phase, Phases.Length - 1)), hold: true);

        /// <summary>Shows the way back to the menu after a start that was cancelled or did not start.</summary>
        internal void Return(string gameTitle, bool wasCancelled, bool atMenu)
        {
            title = gameTitle;
            GoBack(wasCancelled, atMenu);
        }

        /// <summary>
        /// The curtain's Cancel, or Back: a start that has not left the menu stops there, a later one goes back to it.
        /// On the way back there is nothing left to cancel.
        /// </summary>
        internal void Cancel()
        {
            if (step < 0) return;
            GoBack(wasCancelled: true, atMenu: Phases[step] == WorldSessionPhase.Preparing);
        }

        /// <summary>Lifts the curtain at once, whatever it showed.</summary>
        internal void Stop()
        {
            step = -1;
            holding = false;
            returning = false;
            timer = 0f;
            curtain.Hide();
        }

        internal void Tick(float deltaTime)
        {
            if (!Active) return;
            timer += deltaTime;
            if (returning)
            {
                if (timer < ReturnSeconds) return;
                var how = cancelled ? FakeStartEnd.Cancelled : FakeStartEnd.Failed;
                Stop();
                ended(how, title);
                return;
            }

            if (holding || timer < PhaseSeconds) return;
            timer = 0f;
            if (step + 1 < Phases.Length)
            {
                step++;
                curtain.Show(title, world, mods, Phases[step]);
                return;
            }

            Stop();
            ended(FakeStartEnd.Ran, title);
        }

        private void Begin(string gameTitle, string worldName, int loadedMods, int phase, bool hold)
        {
            title = gameTitle;
            world = worldName;
            mods = loadedMods;
            step = phase;
            holding = hold;
            returning = false;
            timer = 0f;
            curtain.Show(title, world, mods, Phases[step]);
        }

        private void GoBack(bool wasCancelled, bool atMenu)
        {
            step = -1;
            holding = false;
            returning = true;
            cancelled = wasCancelled;
            timer = 0f;
            curtain.ShowReturning(title, wasCancelled, atMenu);
        }
    }
}
