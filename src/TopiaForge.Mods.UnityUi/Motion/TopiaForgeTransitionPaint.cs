using System;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>A measured aperture and its independently animated child paint.</summary>
    internal sealed class TopiaForgeTransitionPaint : MonoBehaviour, TopiaForgeTransitionTarget
    {
        internal const string ClipName = "Motion clip";
        internal const string PaintName = "Motion paint";

        private TopiaForgeContainer clip = null!;
        private TopiaForgeContainer paint = null!;
        private RectMask2D mask = null!;
        private CanvasGroup opacity = null!;
        private TopiaForgeContainer[]? followers;
        private TMP_Text? label;
        private int[]? reveal;
        private Action? retired;
        private UiTransitionSample current = UiTransitionSample.Visible;
        private float width;
        private float height;

        internal TopiaForgeContainer Child { get; private set; } = null!;
        internal bool Inert { get; private set; }
        internal bool IsRunning => !current.IsComplete;
        internal bool IsWaiting => current.Waiting;
        internal float Progress => current.Progress;
        internal int? VisibleCharacters { get; private set; }
        internal bool IsDrawn => paint.Go != null && paint.Go.activeInHierarchy && opacity.alpha > 0f;
        internal bool Contains(Transform child) => child.IsChildOf(clip.Rect);

        internal bool TryObserve(out UiTransitionSample? sample)
        {
            sample = null;
            if (!IsRunning) return !Inert;
            if (clip.Go == null || !mask.enabled || (Inert && (opacity.blocksRaycasts || opacity.interactable)) ||
                current.Waiting == paint.Go.activeSelf) return false;

            var visible = VisibleCharacters;
            if (visible.HasValue && (label == null || reveal == null ||
                label.maxVisibleCharacters != reveal[visible.Value])) return false;
            var position = paint.Rect.anchoredPosition;
            sample = new UiTransitionSample(current.Progress, opacity.alpha, paint.Rect.localScale.x,
                position.x - width * .5f, -position.y - height * .5f, visible, current.Waiting);
            return true;
        }

        internal bool IsWithinOutgoing()
        {
            for (var parent = clip.Rect.parent; parent != null; parent = parent.parent)
                if (parent.TryGetComponent<TopiaForgeTransitionPaint>(out var paint) && paint.Inert) return true;
            return false;
        }

        internal static TopiaForgeTransitionPaint Wrap(TopiaForgeContainer parent, TopiaForgeContainer child)
        {
            var sibling = child.Rect.GetSiblingIndex();
            var clip = parent.CreateChild(ClipName);
            clip.Rect.SetSiblingIndex(sibling);
            var paint = clip.CreateChild(PaintName);
            child.Rect.SetParent(paint.Rect, false);
            var view = clip.Go.AddComponent<TopiaForgeTransitionPaint>();
            view.clip = clip;
            view.paint = paint;
            view.Child = child;
            view.mask = clip.Go.AddComponent<RectMask2D>();
            view.mask.enabled = false;
            view.opacity = paint.EnsureCanvasGroup();
            return view;
        }

        internal void Place(UiLayoutRect bounds)
        {
            width = (float)bounds.Width;
            height = (float)bounds.Height;
            TopiaForgeAnchors.Place(clip.Rect, (float)bounds.X, (float)bounds.Y, width, height);
            TopiaForgeAnchors.Place(Child.Rect, 0f, 0f, width, height);
            paint.Rect.anchorMin = paint.Rect.anchorMax = new Vector2(0f, 1f);
            paint.Rect.pivot = new Vector2(.5f, .5f);
            paint.Rect.sizeDelta = new Vector2(width, height);
            ApplyOffset(current);
        }

        internal void Follow(TopiaForgeContainer[] children) => followers = children;

        // TMP counts rendered character records. One grapheme may span several records or UTF-16 units.
        internal int PrepareText(string literal)
        {
            label = Child.Go.GetComponentInChildren<TMP_Text>(includeInactive: true);
            if (label == null) return 0;
            label.ForceMeshUpdate(ignoreActiveState: true);
            var graphemes = new UiTypewriterText(literal);
            reveal = new int[graphemes.CharacterCount + 1];
            var textInfo = label.textInfo;
            var rendered = 0;
            for (var prefix = 1; prefix < reveal.Length; prefix++)
            {
                var limit = graphemes.VisibleEnd(prefix);
                while (rendered < textInfo.characterCount && textInfo.characterInfo[rendered].index < limit) rendered++;
                reveal[prefix] = rendered;
            }
            return graphemes.CharacterCount;
        }

        internal void MakeOutgoing(Action? release)
        {
            Inert = true;
            retired = release;
            opacity.blocksRaycasts = opacity.interactable = false;
            foreach (var group in paint.Go.GetComponentsInChildren<CanvasGroup>(includeInactive: true))
                group.ignoreParentGroups = false;
            foreach (var control in paint.Go.GetComponentsInChildren<MonoBehaviour>(includeInactive: true))
                if (control is IEventSystemHandler) control.enabled = false;
            foreach (var graphic in paint.Go.GetComponentsInChildren<Graphic>(includeInactive: true))
                graphic.raycastTarget = false;
            paint.ReleaseFocus();
            mask.enabled = true;
        }

        internal void DiscardRetirement() => retired = null;

        internal void MoveOutgoing(TopiaForgeContainer aperture)
        {
            clip.Rect.SetParent(aperture.Rect, false);
            clip.Rect.SetAsFirstSibling();
            TopiaForgeAnchors.Stretch(clip.Rect);
        }

        void TopiaForgeTransitionTarget.Apply(in UiTransitionSample sample)
        {
            if (paint.Go == null || (current.Waiting && sample.Waiting)) return;
            var visibilityChanged = current.Waiting != sample.Waiting;
            current = sample;
            mask.enabled = Inert || !sample.IsComplete;
            opacity.alpha = sample.Opacity;
            opacity.blocksRaycasts = opacity.interactable = !Inert && sample.Opacity > 0f;
            paint.Rect.localScale = new Vector3(sample.Scale, sample.Scale, 1f);
            ApplyOffset(sample);
            if (label != null && reveal != null && sample.VisibleCharacters.HasValue)
            {
                var visible = sample.IsComplete ? reveal.Length - 1 : (int)(sample.Progress * (double)(reveal.Length - 1));
                VisibleCharacters = sample.IsComplete ? null : visible;
                label.maxVisibleCharacters = sample.IsComplete ? int.MaxValue : reveal[visible];
            }
            if (visibilityChanged)
            {
                paint.SetShown(!sample.Waiting);
                if (followers != null)
                    foreach (var follower in followers) follower.SetShown(!sample.Waiting);
            }
        }

        void TopiaForgeTransitionTarget.Complete() => RetireOutgoing();

        internal void RetireOutgoing()
        {
            if (!Inert) return;
            if (clip.Go != null)
            {
                clip.SetShown(false);
                clip.Destroy();
            }
            ReleaseOutgoing();
        }

        private void OnDestroy() => ReleaseOutgoing();

        private void ReleaseOutgoing()
        {
            var release = retired;
            retired = null;
            release?.Invoke();
        }

        private void ApplyOffset(in UiTransitionSample sample) =>
            paint.Rect.anchoredPosition = new Vector2(width * .5f + sample.OffsetX, -height * .5f - sample.OffsetY);
    }
}
