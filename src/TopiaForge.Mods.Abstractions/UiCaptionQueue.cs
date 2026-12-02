using System;

namespace TopiaForge.Mods
{
    internal enum UiCaptionAdmission
    {
        Shown,
        Queued,
        Replaced,
        QueuedAfterDrop,
    }

    internal enum UiCaptionVisualKind { Line, Thinking, Listening }

    /// <summary>One delivered caption and its viewer-specific presentation state.</summary>
    internal sealed class UiCaptionCue<T> where T : notnull
    {
        internal UiCaptionCue(object owner, UiCaptionRequest request, UiCaptionPages pages, T presentation,
            object? replacementKey = null, bool holdForPlayback = false,
            UiCaptionVisualKind replacementKind = UiCaptionVisualKind.Line)
        {
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Request = request ?? throw new ArgumentNullException(nameof(request));
            Pages = pages ?? throw new ArgumentNullException(nameof(pages));
            if (!ReferenceEquals(pages.Request, request))
                throw new ArgumentException("The pages must be prepared from this caption.", nameof(pages));
            Presentation = presentation is null ? throw new ArgumentNullException(nameof(presentation)) : presentation;
            ReplacementKey = replacementKey;
            ReplacementKind = replacementKind;
            HoldForPlayback = holdForPlayback;
        }

        internal object Owner { get; }
        internal UiCaptionRequest Request { get; }
        internal UiCaptionPages Pages { get; }
        internal T Presentation { get; }
        internal object? ReplacementKey { get; }
        internal UiCaptionVisualKind ReplacementKind { get; }
        internal bool HoldForPlayback { get; }
    }

    /// <summary>A snapshot of a cue's current page in the caption band.</summary>
    internal readonly struct UiCaptionDisplay<T> where T : notnull
    {
        internal UiCaptionDisplay(UiCaptionCue<T> cue, UiCaptionPages pages, int pageIndex, double shownAt,
            double readingEndsAt, bool waitingForPlayback)
        {
            Cue = cue;
            PageCount = pages.Count;
            PageIndex = pageIndex;
            Page = pages[pageIndex];
            ShownAt = shownAt;
            ReadingEndsAt = readingEndsAt;
            WaitingForPlayback = waitingForPlayback;
        }

        internal UiCaptionCue<T> Cue { get; }
        internal int PageCount { get; }
        internal int PageIndex { get; }
        internal UiCaptionPage Page { get; }
        internal double ShownAt { get; }
        internal double ReadingEndsAt { get; }
        internal bool WaitingForPlayback { get; }
    }

    /// <summary>
    /// One viewer's caption band. Callers supply delivered cues, prepared page layouts and monotonic time.
    /// The optional retirement callback releases presentation state synchronously and must not reenter this queue.
    /// </summary>
    internal sealed class UiCaptionQueue<T> where T : notnull
    {
        internal const int MaximumShown = 2;
        internal const int MaximumWaiting = 8;

        private readonly Entry[] shown = new Entry[MaximumShown];
        private readonly Entry[] waiting = new Entry[MaximumWaiting];
        private readonly Action<UiCaptionCue<T>>? onRetired;
        private double currentTime;

        internal UiCaptionQueue(Action<UiCaptionCue<T>>? onRetired = null) => this.onRetired = onRetired;

        internal int ShownCount { get; private set; }
        internal int WaitingCount { get; private set; }

        /// <summary>Gets a visible caption in display order, oldest at the top.</summary>
        internal UiCaptionDisplay<T> GetShown(int index)
        {
            if ((uint)index >= (uint)ShownCount) throw new ArgumentOutOfRangeException(nameof(index));
            var entry = shown[index];
            return new UiCaptionDisplay<T>(entry.Cue, entry.Pages, entry.PageIndex, entry.ShownAt,
                entry.ReadingEndsAt, entry.WaitingForPlayback);
        }

        /// <summary>
        /// Adds a delivered cue. A matching owner, replacement key and kind supersede the previous occurrence.
        /// The overflow outcome allows callers to report a bounded diagnostic without logging caption content.
        /// </summary>
        internal UiCaptionAdmission Enqueue(UiCaptionCue<T> cue, double now)
        {
            if (cue == null) throw new ArgumentNullException(nameof(cue));
            Advance(now);
            var entry = new Entry(cue);
            var existing = FindReplacement(shown, ShownCount, cue);
            if (existing >= 0)
            {
                var previous = shown[existing].Cue;
                if (ReferenceEquals(cue, previous)) return UiCaptionAdmission.Replaced;
                RemoveShownAt(existing);
                Show(entry);
                onRetired?.Invoke(previous);
                return UiCaptionAdmission.Replaced;
            }

            existing = FindReplacement(waiting, WaitingCount, cue);
            if (existing >= 0)
            {
                var previous = waiting[existing].Cue;
                if (ReferenceEquals(cue, previous)) return UiCaptionAdmission.Replaced;
                RemoveWaitingAt(existing);
                waiting[WaitingCount++] = entry;
                onRetired?.Invoke(previous);
                return UiCaptionAdmission.Replaced;
            }

            if (ShownCount < shown.Length)
            {
                Show(entry);
                return UiCaptionAdmission.Shown;
            }

            if (WaitingCount < waiting.Length)
            {
                waiting[WaitingCount++] = entry;
                return UiCaptionAdmission.Queued;
            }

            var victim = 0;
            for (var index = 0; index < WaitingCount; index++)
            {
                if (waiting[index].Cue.Request.Kind != UiCaptionKind.Speech) continue;
                victim = index;
                break;
            }

            var dropped = waiting[victim].Cue;
            RemoveWaitingAt(victim);
            waiting[WaitingCount++] = entry;
            onRetired?.Invoke(dropped);
            return UiCaptionAdmission.QueuedAfterDrop;
        }

        /// <summary>Advances to the next page or cue, giving every newly shown page its full reading time.</summary>
        internal bool Advance(double now)
        {
            ObserveTime(now);
            return AdvanceCurrentTime();
        }

        private bool AdvanceCurrentTime()
        {
            var changed = false;
            for (var index = 0; index < ShownCount;)
            {
                ref var entry = ref shown[index];
                if (currentTime <= entry.ShownAt || currentTime < entry.ReadingEndsAt)
                {
                    index++;
                    continue;
                }

                if (entry.PageIndex + 1 < entry.Pages.Count)
                {
                    StartPage(ref entry, entry.PageIndex + 1);
                    index++;
                    changed = true;
                    continue;
                }

                if (entry.WaitingForPlayback)
                {
                    index++;
                    continue;
                }

                var expired = entry.Cue;
                RemoveShownAt(index);
                onRetired?.Invoke(expired);
                changed = true;
            }

            while (ShownCount < shown.Length && WaitingCount > 0)
            {
                var next = waiting[0];
                RemoveWaitingAt(0);
                Show(next);
                changed = true;
            }

            return changed;
        }

        /// <summary>Releases the playback hold only for this exact delivery, including a cue still in the queue.</summary>
        internal bool FinishPlayback(UiCaptionCue<T> cue, double now)
        {
            var index = FindCue(shown, ShownCount, cue);
            if (index >= 0 && shown[index].WaitingForPlayback)
            {
                ObserveTime(now);
                shown[index].WaitingForPlayback = false;
                AdvanceCurrentTime();
                return true;
            }

            index = FindCue(waiting, WaitingCount, cue);
            if (index < 0 || !waiting[index].WaitingForPlayback) return false;
            ObserveTime(now);
            waiting[index].WaitingForPlayback = false;
            AdvanceCurrentTime();
            return true;
        }

        /// <summary>Resolves a new layout at the current text anchor without replacing the delivered cue.</summary>
        internal bool Reflow(UiCaptionCue<T> cue, UiCaptionPages pages, double now)
        {
            if (cue == null) throw new ArgumentNullException(nameof(cue));
            if (pages == null) throw new ArgumentNullException(nameof(pages));
            if (!ReferenceEquals(pages.Request, cue.Request))
                throw new ArgumentException("The pages must be prepared from this caption.", nameof(pages));

            var index = FindCue(shown, ShownCount, cue);
            if (index < 0)
            {
                index = FindCue(waiting, WaitingCount, cue);
                if (index < 0 || ReferenceEquals(waiting[index].Pages, pages)) return false;
                ObserveTime(now);
                waiting[index].Pages = pages;
                return true;
            }

            ref var entry = ref shown[index];
            if (ReferenceEquals(entry.Pages, pages)) return false;
            ObserveTime(now);
            var previous = entry.Pages[entry.PageIndex];
            var oldDeadline = entry.ReadingEndsAt;
            entry.Pages = pages;
            var pageIndex = pages.PageAt(entry.AnchorElement);
            var current = pages[pageIndex];
            entry.PageIndex = pageIndex;
            if (current.FirstElement != previous.FirstElement || current.FirstLine != previous.FirstLine ||
                current.SecondLine != previous.SecondLine || current.DurationSeconds != previous.DurationSeconds)
            {
                RestartReading(ref entry);
                entry.ReadingEndsAt = Math.Max(entry.ReadingEndsAt, oldDeadline);
            }

            return true;
        }

        /// <summary>Retires only this exact delivery, for example when a transient status ends.</summary>
        internal bool Remove(UiCaptionCue<T> cue, double now)
        {
            var index = FindCue(shown, ShownCount, cue);
            if (index >= 0)
            {
                ObserveTime(now);
                RemoveShownAt(index);
            }
            else
            {
                index = FindCue(waiting, WaitingCount, cue);
                if (index < 0) return false;

                ObserveTime(now);
                RemoveWaitingAt(index);
            }

            onRetired?.Invoke(cue);
            AdvanceCurrentTime();
            return true;
        }

        /// <summary>Retires the active and waiting captions of an ending owner before promoting other cues.</summary>
        internal void RemoveOwner(object owner, double now)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            ObserveTime(now);
            for (var index = WaitingCount - 1; index >= 0; index--)
            {
                var cue = waiting[index].Cue;
                if (!ReferenceEquals(cue.Owner, owner)) continue;
                RemoveWaitingAt(index);
                onRetired?.Invoke(cue);
            }

            for (var index = ShownCount - 1; index >= 0; index--)
            {
                var cue = shown[index].Cue;
                if (!ReferenceEquals(cue.Owner, owner)) continue;
                RemoveShownAt(index);
                onRetired?.Invoke(cue);
            }

            AdvanceCurrentTime();
        }

        /// <summary>Retires every cue when the viewer or its presentation epoch ends.</summary>
        internal void Clear()
        {
            while (WaitingCount > 0)
            {
                var cue = waiting[WaitingCount - 1].Cue;
                RemoveWaitingAt(WaitingCount - 1);
                onRetired?.Invoke(cue);
            }

            while (ShownCount > 0)
            {
                var cue = shown[ShownCount - 1].Cue;
                RemoveShownAt(ShownCount - 1);
                onRetired?.Invoke(cue);
            }

            currentTime = 0d;
        }

        private void ObserveTime(double now)
        {
            if (!double.IsFinite(now) || now < 0d) throw new ArgumentOutOfRangeException(nameof(now));
            currentTime = Math.Max(currentTime, now);
        }

        private void Show(Entry entry)
        {
            StartPage(ref entry, 0);
            shown[ShownCount++] = entry;
        }

        private void StartPage(ref Entry entry, int page)
        {
            entry.PageIndex = page;
            entry.AnchorElement = entry.Pages[page].FirstElement;
            RestartReading(ref entry);
        }

        private void RestartReading(ref Entry entry)
        {
            entry.ShownAt = currentTime;
            entry.ReadingEndsAt = currentTime + entry.Pages[entry.PageIndex].DurationSeconds;
        }

        private void RemoveShownAt(int index)
        {
            ShownCount--;
            if (index < ShownCount)
                Array.Copy(shown, index + 1, shown, index, ShownCount - index);
            shown[ShownCount] = default;
        }

        private void RemoveWaitingAt(int index)
        {
            WaitingCount--;
            if (index < WaitingCount)
                Array.Copy(waiting, index + 1, waiting, index, WaitingCount - index);
            waiting[WaitingCount] = default;
        }

        private static int FindReplacement(Entry[] entries, int count, UiCaptionCue<T> cue)
        {
            if (cue.ReplacementKey == null) return FindCue(entries, count, cue);
            for (var index = 0; index < count; index++)
            {
                var previous = entries[index].Cue;
                if (ReferenceEquals(previous.Owner, cue.Owner) &&
                    ReferenceEquals(previous.ReplacementKey, cue.ReplacementKey) &&
                    previous.ReplacementKind == cue.ReplacementKind)
                    return index;
            }

            return -1;
        }

        private static int FindCue(Entry[] entries, int count, UiCaptionCue<T> cue)
        {
            for (var index = 0; index < count; index++)
                if (ReferenceEquals(entries[index].Cue, cue))
                    return index;
            return -1;
        }

        private struct Entry
        {
            internal Entry(UiCaptionCue<T> cue)
            {
                Cue = cue;
                Pages = cue.Pages;
                WaitingForPlayback = cue.HoldForPlayback;
                PageIndex = 0;
                AnchorElement = 0;
                ShownAt = 0d;
                ReadingEndsAt = 0d;
            }

            internal UiCaptionCue<T> Cue { get; }
            internal UiCaptionPages Pages { get; set; }
            internal double ShownAt { get; set; }
            internal double ReadingEndsAt { get; set; }
            internal int PageIndex { get; set; }
            internal int AnchorElement { get; set; }
            internal bool WaitingForPlayback { get; set; }
        }
    }
}
