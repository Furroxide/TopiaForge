using System;
using System.Collections.Generic;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakePlayerDirectory
    {
        private static readonly OperationResult<IViewLease> NametagsHostOnly = OperationResult<IViewLease>.Failure(
            ModErrorCode.NotAuthoritative, "Only the host can change name tags for a viewer.");
        private static readonly OperationResult<IViewLease> NametagsCancelled = OperationResult<IViewLease>.Failure(
            ModErrorCode.Cancelled, "The name-tag scope has ended.");
        private static readonly OperationResult<IViewLease> NametagsUnavailable = OperationResult<IViewLease>.Failure(
            ModErrorCode.Unavailable, "An addressed viewer does not support these name-tag controls.");
        private static readonly OperationResult<IViewLease> NametagsMissing = OperationResult<IViewLease>.Failure(
            ModErrorCode.NotFound, "A name-tag viewer or target has left the session.");
        private static readonly OperationResult<IViewLease> NametagLeaseLimit = OperationResult<IViewLease>.Failure(
            ModErrorCode.RateLimited, "A viewer supports at most 256 live name-tag leases of each kind.");

        private OperationResult<IViewLease> AddNametagLease(IReadOnlyList<ParticipantId> viewers, IReadOnlyList<ParticipantId>? targets,
            ParticipantId? target, NametagDecoration? decoration)
        {
            if (disposed || lifetime.IsStopping) return NametagsCancelled;
            if (!IsAuthoritative || FakeGuestOrigin.IsActiveFor(Environment.CurrentManagedThreadId)) return NametagsHostOnly;
            foreach (var viewer in viewers)
            {
                if (!states.TryGetValue(viewer, out var state)) return NametagsMissing;
                if (viewer.Value != "local" && state.UiContractVersion < RequiredNametagUiVersion) return NametagsUnavailable;
                if (nametagViewers.TryGetValue(viewer, out var existing) &&
                    (decoration == null ? existing.HidesByLease.Count : existing.Decorations.Count) >= NametagLimits.MaximumLeasesPerViewer)
                    return NametagLeaseLimit;
            }

            FakePlayerState? decoratedTarget = null;
            if (target.HasValue && !states.TryGetValue(target.Value, out decoratedTarget)) return NametagsMissing;
            HashSet<FakePlayerState>? capturedTargets = null;
            if (targets != null)
            {
                capturedTargets = new HashSet<FakePlayerState>();
                foreach (var candidate in targets)
                {
                    if (!states.TryGetValue(candidate, out var captured)) return NametagsMissing;
                    capturedTargets.Add(captured);
                }
            }

            UiIdentityEntry? identity = null;
            if (decoration?.Identity is { } authored)
            {
                var palette = states[new ParticipantId("local")].Ui.DeclaredTheme(null, null) ?? UiThemePackParser.Default;
                identity = UiIdentityPresentation.Resolve(authored, palette);
            }

            var audience = new List<NametagViewer>(viewers.Count);
            foreach (var viewer in viewers) audience.Add(NametagViewerFor(viewer));
            var lease = new NametagLease(audience, capturedTargets, decoratedTarget, decoration, identity);
            return lifetime.TrackResult<IViewLease>(lease, lease.Attach, "The name-tag scope has ended.");
        }

        private sealed partial class Backend : IInternalPlayerNametagBackend
        {
            public OperationResult<IViewLease> HideNametags(IReadOnlyList<ParticipantId> viewers, IReadOnlyList<ParticipantId>? targets) =>
                owner.AddNametagLease(viewers, targets, null, null);

            public OperationResult<IViewLease> DecorateNametags(IReadOnlyList<ParticipantId> viewers, ParticipantId target, NametagDecoration decoration) =>
                owner.AddNametagLease(viewers, null, target, decoration);
        }

        private sealed class NametagLease : IViewLease
        {
            private readonly List<NametagViewer> viewers;
            private IDisposable? tracked;
            internal readonly HashSet<FakePlayerState>? Targets;
            internal readonly FakePlayerState? DecoratedTarget;
            internal readonly NametagDecoration? Decoration;
            internal readonly UiIdentityEntry? Identity;

            internal NametagLease(List<NametagViewer> viewers, HashSet<FakePlayerState>? targets,
                FakePlayerState? decoratedTarget, NametagDecoration? decoration, UiIdentityEntry? identity)
            {
                this.viewers = viewers;
                Targets = targets;
                DecoratedTarget = decoratedTarget;
                Decoration = decoration;
                Identity = identity;
                foreach (var viewer in viewers) LeasesFor(viewer).Add(this);
            }

            public bool IsActive => viewers.Count != 0;

            internal void Attach(IDisposable scope)
            {
                if (IsActive) tracked = scope;
                else scope.Dispose();
            }

            internal void RetireViewer(NametagViewer viewer)
            {
                viewers.Remove(viewer);
                if (!IsActive) ReleaseScope();
            }

            public void Dispose()
            {
                foreach (var viewer in viewers) LeasesFor(viewer).Remove(this);
                viewers.Clear();
                ReleaseScope();
            }

            private List<NametagLease> LeasesFor(NametagViewer viewer) =>
                Decoration == null ? viewer.HidesByLease : viewer.Decorations;

            private void ReleaseScope()
            {
                var scope = tracked;
                tracked = null;
                scope?.Dispose();
            }
        }
    }
}
