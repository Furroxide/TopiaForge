using System;
using System.Collections.Generic;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>The current player's single caption band and world-space bubbles.</summary>
    internal sealed partial class UnityCaptionHub : IDisposable
    {


        private const double FallbackBodyWidth = UiCaptionViewport.MaximumWidth - 2d * UiCaptionViewport.PaddingX;
        private static readonly OperationResult<bool> Accepted = OperationResult<bool>.Success(true);
        private static readonly OperationResult<bool> Unavailable = OperationResult<bool>.Failure(
            ModErrorCode.Unavailable, "The caption viewer is unavailable.");

        private readonly UiCaptionPlayerSettings settings;
        private readonly UnityUiHudPlacement hud;
        private readonly UnityWorldMarkerScene world;
        private readonly UnityWorldMarkerCamera camera = new UnityWorldMarkerCamera();
        private readonly Action<string> warn;
        private readonly UiCaptionQueue<UnityCaptionPaint> queue;
        private readonly List<UiCaptionCue<UnityCaptionPaint>> entries = new List<UiCaptionCue<UnityCaptionPaint>>(10);
        private readonly Dictionary<string, TokenBucket> localAllowances = new Dictionary<string, TokenBucket>(StringComparer.Ordinal);
        private bool reportedOverflow;
        private double lastWidth;
        private bool lastLarge;

        internal UnityCaptionHub(UiCaptionPlayerSettings settings, UnityUiHudPlacement hud, UnityWorldMarkerScene world,
            Action<string> warn)
        {
            this.settings = settings;
            this.hud = hud;
            this.world = world;
            this.warn = warn;
            queue = new UiCaptionQueue<UnityCaptionPaint>(cue => entries.Remove(cue));
        }

        internal bool IsDisposed { get; private set; }

        private static double Now => Time.realtimeSinceStartupAsDouble;

        internal bool TakeLocalAllowance(string ownerPackageId)
        {
            var now = (long)(Now * TokenBucket.MicroTokensPerToken);
            if (!localAllowances.TryGetValue(ownerPackageId, out var bucket))
                localAllowances.Add(ownerPackageId, bucket = new TokenBucket(UiCaptionDelivery.Burst, UiCaptionDelivery.PerSecond, now));
            return bucket.TryTake(now);
        }

        internal IDisposable? BeginThinking(UnityCaptionScope owner, UiCaptionRequest request, object key,
            UiThemeDescriptor? identityPalette)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (!owner.IsAlive) return null;

            var now = Now;
            ExpireControls(now);
            foreach (var entry in entries)
                if (ReferenceEquals(entry.Owner, owner) && ReferenceEquals(entry.ReplacementKey, key) &&
                    entry.Presentation.Thinking is { } active)
                    return active.Begin(now);

            var thinking = new UiThinkingOccurrences();
            var occurrence = thinking.Begin(now);
            return Offer(owner, request, UiCaptionVisualKind.Thinking, key, true, identityPalette,
                identityPalette != null, out var cue, thinking: thinking).Succeeded && cue != null ? occurrence : null;
        }

        internal OperationResult<bool> Offer(UnityCaptionScope owner, UiCaptionRequest request, UiCaptionVisualKind kind,
            object? replacementKey, bool hold, UiThemeDescriptor? identityPalette, bool exactPalette,
            out UiCaptionCue<UnityCaptionPaint>? cue, UiThinkingOccurrences? thinking = null)
        {
            UnityMainThreadGuard.AssertCurrent();
            cue = null;
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!owner.IsAlive) return UnityCaptionScope.Closed;

            try
            {
                EnsureCaptionLayers();
                var viewport = ReadViewport(bandCanvas);
                var local = settings.Current;
                ResizePages(viewport, local.Large, Now);

                if (!UiCaptionPages.TryCreate(request, lastWidth, measureLine!, out var pages)) return Unavailable;
                var now = Now;
                var source = world.Bind(request.Source, default, owner.Lifetime, false);
                var paint = new UnityCaptionPaint(owner, request, kind, source, identityPalette, exactPalette, thinking);
                var candidate = new UiCaptionCue<UnityCaptionPaint>(owner, request, pages, paint,
                    replacementKey, hold, kind);
                entries.Add(candidate);
                var admission = queue.Enqueue(candidate, now);
                cue = candidate;
                if (admission == UiCaptionAdmission.QueuedAfterDrop && !reportedOverflow)
                {
                    reportedOverflow = true;
                    warn("Caption queue full. A queued caption was dropped.");
                }
                return Accepted;
            }
            catch (Exception)
            {
                // Caption content and source identifiers must never enter diagnostics.
                return cue != null ? Accepted : Unavailable;
            }
        }

        private void ResizePages(in UiCaptionViewport viewport, bool large, double now)
        {
            var ratio = viewport.IsUsable ? viewport.NativePerUnit : 1f;
            ConfigureMeasure(large, ratio);
            var width = viewport.IsUsable ? viewport.BodyWidth : FallbackBodyWidth;
            if (lastWidth == width && lastLarge == large) return;
            lastWidth = width;
            lastLarge = large;
            foreach (var cue in entries)
                if (UiCaptionPages.TryCreate(cue.Request, width, measureLine!, out var pages))
                    queue.Reflow(cue, pages, now);
            if (voice.TryGet(out var privateDisplay) &&
                UiCaptionPages.TryCreate(privateDisplay.Cue.Request, width, measureLine!, out var privatePages))
                voice.Reflow(privatePages, now);
        }

        internal void EndOwner(UnityCaptionScope owner)
        {
            if (IsDisposed) return;
            queue.RemoveOwner(owner, Now);
            if (voice.TryGet(out var display) && ReferenceEquals(display.Cue.Owner, owner)) voice.Clear();
        }

        internal void End(UiCaptionCue<UnityCaptionPaint> cue)
        {
            if (IsDisposed) return;
            if (cue.ReplacementKind == UiCaptionVisualKind.Listening)
            {
                if (voice.Contains(cue)) voice.Clear();
            }
            else if (cue.Presentation.Kind == UiCaptionVisualKind.Line) queue.FinishPlayback(cue, Now);
            else queue.Remove(cue, Now);
        }

        private void ExpireControls(double now)
        {
            for (var index = entries.Count - 1; index >= 0; index--)
            {
                if (index >= entries.Count) continue;
                var entry = entries[index];
                var paint = entry.Presentation;
                if (!paint.Owner.IsAlive || (paint.Thinking is { } thinking &&
                    (!thinking.IsActive(now) || entry.Request.Source is { IsAlive: false })))
                    queue.Remove(entry, now);
            }
        }

        public void Dispose()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (IsDisposed) return;
            IsDisposed = true;
            queue.Clear();
            voice.Clear();
            localAllowances.Clear();
            hud.SetCaptionReservation(default);
            DestroyCaptionLayers();
        }
    }
}
