using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed class UnityCaptionScope : IUiCaptions, IUiCaptionSink, IDisposable
    {
        internal static readonly OperationResult<bool> Closed =
            OperationResult<bool>.Failure(ModErrorCode.Cancelled, "The caption scope has ended.");

        private static readonly OperationResult<bool> RateLimited =
            OperationResult<bool>.Failure(ModErrorCode.RateLimited, "This package has used its caption allowance.");
        private readonly UnityCaptionHub hub;
        private readonly Func<UiThemeScope?> theme;
        private bool disposed;

        internal UnityCaptionScope(UnityCaptionHub hub, string packageId, IModLifetime lifetime, Func<UiThemeScope?> theme)
        {
            this.hub = hub;
            PackageId = packageId;
            Lifetime = lifetime;
            this.theme = theme;
        }

        internal string PackageId { get; }
        internal IModLifetime Lifetime { get; }
        internal bool IsAlive => !disposed && !Lifetime.IsStopping && !hub.IsDisposed;

        internal UiThemeDescriptor LocalPalette
        {
            get
            {
                var scope = theme();
                return scope != null && scope.TryDescribe((UiThemeRef?)null, out var descriptor) && descriptor != null
                    ? descriptor : UiThemePackParser.Default;
            }
        }

        public OperationResult<bool> Show(UiCaptionRequest request)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!IsAlive) return Closed;
            return hub.TakeLocalAllowance(PackageId)
                ? hub.Offer(this, request, UiCaptionVisualKind.Line, null, false, null, false, out _)
                : RateLimited;
        }

        public OperationResult<bool> ReceiveCaption(UiCaptionRequest request, UiThemeDescriptor? identityPalette) =>
            hub.Offer(this, request, UiCaptionVisualKind.Line, null, false, identityPalette, true, out _);

        public IDisposable? BeginRobotCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette = null) =>
            Begin(request, UiCaptionVisualKind.Line, replacementKey, identityPalette);

        public IDisposable? BeginThinkingCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette = null) =>
            hub.BeginThinking(this, request, replacementKey, identityPalette);

        public IInternalListeningCaption? BeginListeningCaption() => hub.BeginListening(this);

        private UnityCaptionHandle? Begin(UiCaptionRequest request, UiCaptionVisualKind kind,
            object key, UiThemeDescriptor? identityPalette)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            var added = hub.Offer(this, request, kind, key, true, identityPalette, identityPalette != null, out var cue);
            return added.Succeeded && cue != null ? new UnityCaptionHandle(hub, cue) : null;
        }

        public void Dispose()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed) return;
            disposed = true;
            hub.EndOwner(this);
        }
    }

    internal sealed class UnityCaptionHandle : IInternalListeningCaption
    {
        private UnityCaptionHub? hub;
        private readonly UiCaptionCue<UnityCaptionPaint> cue;

        internal UnityCaptionHandle(UnityCaptionHub hub, UiCaptionCue<UnityCaptionPaint> cue)
        {
            this.hub = hub;
            this.cue = cue;
        }

        public void Complete(string? transcript)
        {
            var active = hub;
            if (active == null || cue.Presentation.Kind != UiCaptionVisualKind.Listening) return;
            UnityMainThreadGuard.AssertCurrent();
            hub = null;
            active.CompleteListening(cue, transcript);
        }

        public void Dispose()
        {
            var active = hub;
            if (active == null) return;
            UnityMainThreadGuard.AssertCurrent();
            hub = null;
            active.End(cue);
        }
    }
}
