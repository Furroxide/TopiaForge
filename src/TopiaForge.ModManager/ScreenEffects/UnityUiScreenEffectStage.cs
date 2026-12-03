using System;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Connects the process's viewer state to the final camera and the reserved effect band.</summary>
    internal sealed class UnityUiScreenEffectStage : IDisposable
    {
        private readonly UiScreenEffects effects;
        private readonly UiScreenEffectPlayerSettings preferences;
        private readonly Func<long> clock;
        private readonly Func<Camera?> findCamera;
        private readonly UnityUiScreenEffectView view;
        private UiScreenEffectSettings lastSettings;
        private bool painted;

        internal UnityUiScreenEffectStage(UiScreenEffects effects, UiScreenEffectPlayerSettings preferences,
            Func<long> clock, Func<Camera?> findCamera, Action<string> diagnostic)
        {
            this.effects = effects;
            this.preferences = preferences;
            this.clock = clock;
            this.findCamera = findCamera;
            view = new UnityUiScreenEffectView(diagnostic);
            lastSettings = UiScreenEffectSettings.Default;
            ApplySettings();
            preferences.Changed += ApplySettings;
            TopiaForgeTheme.Changed += ApplySettings;
        }

        internal void Draw()
        {
            var frame = effects.Current;
            var flash = effects.StrongestFlash();
            if (frame.Vignette.Strength > 0f || frame.Tint.Strength > 0f || frame.Desaturation > 0f ||
                frame.FadeOpacity > 0f || flash.Strength > 0f)
            {
                view.Apply(findCamera(), frame, flash);
                painted = true;
            }
            else if (painted)
            {
                view.Clear();
                painted = false;
            }
        }

        private void ApplySettings()
        {
            var viewer = preferences.Current;
            var next = new UiScreenEffectSettings(viewer.Mode, viewer.Flashing, viewer.Strength, TopiaForgeTheme.ReducedMotion);
            if (next.Mode == lastSettings.Mode && next.Flashing == lastSettings.Flashing &&
                next.Strength == lastSettings.Strength && next.ReducedMotion == lastSettings.ReducedMotion) return;
            effects.SetSettings(next, clock());
            lastSettings = next;
        }

        public void Dispose()
        {
            preferences.Changed -= ApplySettings;
            TopiaForgeTheme.Changed -= ApplySettings;
            view.Dispose();
        }
    }
}
