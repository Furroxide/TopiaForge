using System;

namespace TopiaForge.Mods
{
    public sealed partial class UiSurfaceRequest
    {
        // The implicit overlay preset has a separate scrim and a different travel distance.
        internal (UiTransition Enter, UiTransition Exit)? ExplicitTransition { get; private set; }
        internal bool StartsHidden { get; private set; }

        internal UiSurfaceRequest StartHidden() => new UiSurfaceRequest(this, HudAnchor, HudVisibility, Theme)
        {
            StartsHidden = true,
        };

        /// <summary>Gets the surface entrance preset.</summary>
        /// <remarks>An implicit overlay reports <see cref="UiTransition.SlideUp"/> and uses the kit's overlay entrance.</remarks>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiTransition Enter => ExplicitTransition?.Enter ??
            (Kind == UiSurfaceKind.Overlay ? UiTransition.SlideUp : UiTransition.None);

        /// <summary>Gets the surface exit preset.</summary>
        /// <remarks>An implicit overlay reports <see cref="UiTransition.Fade"/> and uses the kit's overlay exit.</remarks>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiTransition Exit => ExplicitTransition?.Exit ??
            (Kind == UiSurfaceKind.Overlay ? UiTransition.Fade : UiTransition.None);

        /// <summary>Returns a copy with authored transitions for a HUD or overlay.</summary>
        /// <param name="enter">The entrance preset from None through Pop.</param>
        /// <param name="exit">The exit preset, or null to use the entrance preset's exit form.</param>
        /// <returns>A new request with the same content, theme and surface options.</returns>
        /// <exception cref="InvalidOperationException">The request is neither a HUD nor an overlay.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Either preset is outside the surface range.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiSurfaceRequest WithTransition(UiTransition enter, UiTransition? exit = null)
        {
            if (Kind is not (UiSurfaceKind.Hud or UiSurfaceKind.Overlay))
                throw new InvalidOperationException("Surface transitions apply to HUDs and overlays.");
            var exitPreset = exit ?? enter;
            UiMotionInput.CheckPreset(enter, nameof(enter), UiTransition.Pop);
            UiMotionInput.CheckPreset(exitPreset, nameof(exit), UiTransition.Pop);
            return new UiSurfaceRequest(this, HudAnchor, HudVisibility, Theme)
            {
                ExplicitTransition = Kind == UiSurfaceKind.Hud && enter == UiTransition.None && exitPreset == UiTransition.None
                    ? null : (enter, exitPreset),
            };
        }
    }
}
