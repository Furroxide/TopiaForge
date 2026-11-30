using System;

namespace TopiaForge.ModManager.Core
{
    /// <summary>One of Robotopia's own modes, as its main menu offers them.</summary>
    public enum NativeModeEntry
    {
        /// <summary>START DEMO.</summary>
        StartDemo = 0,

        /// <summary>LOAD LAST SAVE.</summary>
        LoadLastSave = 1,

        /// <summary>LEVEL SELECT.</summary>
        LevelSelect = 2,
    }

    /// <summary>What happens when one of Robotopia's own modes is about to start.</summary>
    public enum NativeModeVerdictKind
    {
        /// <summary>It starts.</summary>
        Allow = 0,

        /// <summary>The one-time notice asks first, then it starts on the player's word.</summary>
        AskFirst = 1,

        /// <summary>It does not start, and the player is told why.</summary>
        Refuse = 2,
    }

    /// <summary>The gate's answer, with the player-facing reason for a refusal.</summary>
    public sealed class NativeModeVerdict
    {
        public static readonly NativeModeVerdict Allow = new NativeModeVerdict(NativeModeVerdictKind.Allow, string.Empty);
        public static readonly NativeModeVerdict AskFirst = new NativeModeVerdict(NativeModeVerdictKind.AskFirst, string.Empty);

        private NativeModeVerdict(NativeModeVerdictKind kind, string message)
        {
            Kind = kind;
            Message = message;
        }

        public NativeModeVerdictKind Kind { get; }

        /// <summary>Why it was refused, in the player's words; empty otherwise.</summary>
        public string Message { get; }

        public static NativeModeVerdict Refuse(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) throw new ArgumentException("A refusal says why.", nameof(message));
            return new NativeModeVerdict(NativeModeVerdictKind.Refuse, message);
        }
    }

    /// <summary>What the game knows when one of Robotopia's own modes is about to start.</summary>
    public sealed class NativeModeAttempt
    {
        public NativeModeAttempt(NativeModesDecision decision) =>
            Decision = decision ?? throw new ArgumentNullException(nameof(decision));

        /// <summary>The loaded profile's decision.</summary>
        public NativeModesDecision Decision { get; }

        /// <summary>The front door started it, on the player's choice there.</summary>
        public bool FromFrontDoor { get; set; }

        /// <summary>The front door covers the game's own buttons, so a press on one of them leaked past it.</summary>
        public bool FrontDoorShowing { get; set; }

        /// <summary>
        /// The front door offers Robotopia's own modes. On a build where the guard misses one of them it offers none, so a
        /// refusal must not point the player there.
        /// </summary>
        public bool FrontDoorOffersModes { get; set; } = true;

        /// <summary>A game the launcher or the player chose is starting.</summary>
        public bool GameStarting { get; set; }

        /// <summary>This game waits in someone else's session, which it follows.</summary>
        public bool WaitingInSomeoneElsesGame { get; set; }

        /// <summary>The player already agreed to play Robotopia's own modes with this profile's mods.</summary>
        public bool Consented { get; set; }
    }

    /// <summary>
    /// The one rule for Robotopia's own modes, whatever route reaches them: the front door, the game's own buttons, a key or a
    /// controller. The guard on the game's buttons and the front door both ask it, so they can never disagree.
    /// </summary>
    public static class NativeModesGate
    {
        public static NativeModeVerdict Decide(NativeModeAttempt attempt)
        {
            if (attempt == null) throw new ArgumentNullException(nameof(attempt));

            // Starting a mode would leave the followed session, so the session decides first.
            if (attempt.WaitingInSomeoneElsesGame) return NativeModeVerdict.Refuse(FrontDoorText.RefuseWhileWaiting);
            if (attempt.GameStarting) return NativeModeVerdict.Refuse(FrontDoorText.RefuseWhileStarting);
            if (!attempt.Decision.AllowsNativeModes)
                return NativeModeVerdict.Refuse(FrontDoorText.ModesOffSentence(attempt.Decision));
            if (attempt.FrontDoorShowing && !attempt.FromFrontDoor)
                return NativeModeVerdict.Refuse(attempt.FrontDoorOffersModes ? FrontDoorText.UseTheFrontDoor : FrontDoorText.NativeModesUnavailable(true));
            if (attempt.Decision.Effect == NativeModesEffect.Modified && !attempt.Consented) return NativeModeVerdict.AskFirst;
            return NativeModeVerdict.Allow;
        }
    }
}
