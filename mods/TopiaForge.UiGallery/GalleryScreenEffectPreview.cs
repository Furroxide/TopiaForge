using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.UiGallery
{
    internal sealed class GalleryScreenEffectPreview : IDisposable
    {
        internal const string SurfaceId = "gallery-screen-effects";
        private static readonly UiChoice[] Effects = { new UiChoice("Vignette", "Vignette"), new UiChoice("Tint", "Tint"),
            new UiChoice("Flash", "Flash"), new UiChoice("Fade", "Fade") };
        private static readonly UiChoice[] Tones = { new UiChoice("Neutral", "Neutral"), new UiChoice("Accent", "Accent"),
            new UiChoice("Primary", "Primary"), new UiChoice("Success", "Success"), new UiChoice("Warning", "Warning"),
            new UiChoice("Danger", "Danger"), new UiChoice("Muted", "Muted") };
        private static readonly UiScreenEffect BurstFlash = UiScreenEffect.Flash(UiTone.Neutral, .22f);

        private readonly IUiService ui;
        private readonly IViewControls? view;
        private readonly float[] amounts = { .5f, .2f, .3f, .8f };
        private readonly UiTone[] tones = { UiTone.Danger, UiTone.Accent, UiTone.Neutral, UiTone.Neutral };
        private readonly IViewLease?[] held = new IViewLease?[4];
        private readonly List<IViewLease> flashes = new List<IViewLease>();
        private IUiSurface? surface;
        private UiScreenEffectKind kind;
        private float desaturation;
        private int fadeMs = 240;
        private bool pulse;
        private string status = "Choose an effect and apply it.";

        internal GalleryScreenEffectPreview(IUiService ui, IViewControls? view)
        {
            this.ui = ui;
            this.view = view;
        }

        internal UiSurfaceRequest Request(UiThemeRef? theme) =>
            new UiSurfaceRequest(SurfaceId, "Screen effects", "", width: 640f, height: 580f, content: Content()).WithTheme(theme);

        internal void Follow(IUiSurface? shown) => surface = shown;

        private UiNode Content()
        {
            var slot = (int)kind;
            var nodes = new List<UiNode>
            {
                new UiDropdown("effect-kind", "Effect", Effects, kind.ToString(), value =>
                {
                    kind = Enum.Parse<UiScreenEffectKind>(value);
                    Refresh();
                }),
                new UiSlider("effect-amount", kind == UiScreenEffectKind.Fade ? "Opacity" : "Strength",
                    0f, kind is UiScreenEffectKind.Flash or UiScreenEffectKind.Tint ? .5f : 1f,
                    amounts[slot], value => amounts[slot] = value),
            };
            if (kind != UiScreenEffectKind.Fade)
                nodes.Add(new UiDropdown("effect-tone", "Tone", Tones, tones[slot].ToString(),
                    value => tones[slot] = Enum.Parse<UiTone>(value)));
            if (kind == UiScreenEffectKind.Vignette) nodes.Add(new UiToggle("effect-pulse", "Pulse", pulse, value => pulse = value));
            if (kind == UiScreenEffectKind.Tint)
                nodes.Add(new UiSlider("effect-desaturation", "Desaturation", 0f, 1f, desaturation, value => desaturation = value));
            if (kind == UiScreenEffectKind.Fade)
                nodes.Add(new UiSlider("effect-duration", "Fade duration (ms)", 0f, 2000f, fadeMs, value => fadeMs = (int)value));
            nodes.Add(new UiButton("effect-apply", "Apply effect", Apply));
            nodes.Add(new UiButton("effect-clear", "Clear effects", Clear));
            nodes.Add(new UiButton("effect-burst", "Request five flashes", Burst, UiButtonStyle.Secondary));
            nodes.Add(new UiButton("effect-settings", "Viewer settings", Settings, UiButtonStyle.Secondary));
            nodes.Add(new UiText(status, UiTextStyle.Body, id: "effect-status"));
            return new UiColumn(nodes);
        }

        private void Apply()
        {
            var slot = (int)kind;
            var amount = amounts[slot];
            var tone = tones[slot];
            var effect = kind switch
            {
                UiScreenEffectKind.Vignette => UiScreenEffect.Vignette(tone, amount, pulse),
                UiScreenEffectKind.Tint => UiScreenEffect.Tint(tone, amount, desaturation),
                UiScreenEffectKind.Flash => UiScreenEffect.Flash(tone, amount),
                _ => UiScreenEffect.Fade(amount, fadeMs),
            };
            var result = view?.Effect(effect);
            if (result?.TryGetValue(out var lease) == true)
            {
                if (kind == UiScreenEffectKind.Flash) TrackFlash(lease);
                else
                {
                    held[slot]?.Dispose();
                    held[slot] = lease;
                }
                status = kind == UiScreenEffectKind.Flash ? "Flash requested." : kind + " is held until cleared.";
            }
            else status = result?.ErrorMessage ?? "A local gameplay view is unavailable.";
            Refresh();
        }

        private void Burst()
        {
            if (view == null)
            {
                status = "A local gameplay view is unavailable.";
                Refresh();
                return;
            }
            var accepted = 0;
            for (var index = 0; index < 5; index++)
            {
                var result = view.Effect(BurstFlash);
                if (!result.TryGetValue(out var lease)) continue;
                TrackFlash(lease);
                accepted++;
            }
            status = accepted == 5 ? "Five flashes requested. The viewer can start up to three per second."
                : accepted + " of five requests accepted by the view.";
            Refresh();
        }

        private void TrackFlash(IViewLease flash)
        {
            for (var index = flashes.Count - 1; index >= 0; index--)
                if (!flashes[index].IsActive) flashes.RemoveAt(index);
            flashes.Add(flash);
        }

        private void Clear()
        {
            Release();
            status = "Effects cleared.";
            Refresh();
        }

        private void Release()
        {
            for (var index = 0; index < held.Length; index++)
            {
                held[index]?.Dispose();
                held[index] = null;
            }
            foreach (var flash in flashes) flash.Dispose();
            flashes.Clear();
        }

        private void Settings() => (ui as IUiGalleryScreenEffectSettings)?.OpenScreenEffectSettings();
        private void Refresh() => surface?.SetContent(Content());

        public void Dispose()
        {
            surface = null;
            Release();
        }
    }
}
