using System;
using UnityEngine;

namespace TopiaForge.Mods.UnityUi
{
    public static partial class TopiaForgeToasts
    {
        internal const int MaximumSoundCaptions = 3;
        private static readonly ToastView?[] SoundViews = new ToastView?[MaximumSoundCaptions];

        /// <summary>Replaces the viewer's independently timed sound captions in the existing toast stack.</summary>
        internal static void SetSoundCaptions(ReadOnlySpan<string?> captions)
        {
            var changed = false;
            for (var slot = 0; slot < SoundViews.Length; slot++)
            {
                var text = slot < captions.Length ? captions[slot] : null;
                var view = SoundViews[slot];
                if (view?.Content.Text == text) continue;
                changed = true;
                if (text == null)
                {
                    view!.Content = default;
                    view.Root!.Go.SetActive(false);
                    continue;
                }

                if (layer == null)
                {
                    TopiaForgeRuntime.Ensure();
                    EnsureLayer();
                }

                view ??= SoundViews[slot] = new ToastView();
                Stage(view, new Pending { Text = text, Tone = TopiaForgeTone.Neutral, Plain = true }, "Sound caption");
            }
            if (changed) Pump();
        }

        private static bool MeasureSoundCaptions(bool themeChanged)
        {
            var changed = false;
            foreach (var view in SoundViews)
            {
                if (view?.Content.Text == null) continue;
                var settings = ViewerSettings(view);
                if (!themeChanged && MatchesMeasurements(view, settings)) continue;
                ApplyAppearance(view, settings);
                changed = true;
            }
            return changed;
        }

        private static void FitSoundCaptions(in ToastViewport viewport)
        {
            var column = new ToastColumn();
            foreach (var view in SoundViews)
            {
                if (view?.Content.Text == null) continue;
                var proposed = column;
                proposed.Append(view);
                var fits = viewport.Fits(proposed);
                if (fits) column = proposed;
                if (view.Root!.Go.activeSelf != fits) view.Root.Go.SetActive(fits);
            }
        }

        private static ToastColumn SoundCaptionColumn()
        {
            var column = new ToastColumn();
            foreach (var view in SoundViews)
                if (view?.Root?.Go.activeSelf == true) column.Append(view);
            return column;
        }

        private static void PlaceSoundCaptions(float bottom)
        {
            foreach (var view in SoundViews)
            {
                var root = view?.Root;
                if (root?.Go.activeSelf != true) continue;
                var position = new Vector2(-TopiaForgeTokens.SafeMargin * view!.Scale, bottom);
                if (root.Rect.anchoredPosition != position) root.Rect.anchoredPosition = position;
                bottom += MeasuredHeight(view) + StackGap * view.Scale;
            }
        }
    }
}
