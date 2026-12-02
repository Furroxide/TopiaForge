using System;
using TMPro;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        internal static bool GalleryCaptureEnabled { get; } =
            string.Equals(Environment.GetEnvironmentVariable("TOPIAFORGE_UI_GALLERY_CAPTURE"), "1", StringComparison.Ordinal);
        private readonly string galleryCaptureDirectory;
        private Func<NetRealm>? galleryViewer;

        internal bool CanRecordLocalGallery => GalleryCaptureEnabled &&
            UiGalleryCaptureFixture.MatchesOwner(host.OwnerId, remote: false, authenticatedOwner: null);

        internal void FollowGalleryViewer(Func<NetRealm> view) => galleryViewer = view;

        private void ObserveGalleryFixture(UnityUiSurface surface, UiSurfaceRequest request, UiRemoteThemeSelection? remote,
            UiThemeDescriptor? declared, GalleryPreviewPalette? preview)
        {
            if (!GalleryCaptureEnabled) return;
            try
            {
                var envelope = remote?.Envelope;
                // The private preview stage is fed only a source-owned fixture. Other callers must pass the matcher.
                var fixture = preview.HasValue ? request :
                    UiGalleryCaptureFixture.Match(host.OwnerId, remote.HasValue, envelope, request, declared);
                if (fixture == null) return;
                surface.ObserveGalleryFixture(fixture, request.Content!, host.OwnerId, galleryCaptureDirectory, declared, envelope,
                    galleryViewer, logger);
            }
            catch (Exception error)
            {
                try { logger.Warn("Gallery capture could not attach (" + error.GetType().Name + ")."); }
                catch { }
            }
        }

        private sealed partial class UnityUiSurface
        {
            private UnityUiGalleryCaptureDriver? galleryMotionHud;

            partial void ObserveHudMotionStart()
            {
                if (galleryMotionHud != null) galleryMotionHud.Request();
            }

            partial void ObserveGalleryCommit(UiWireEnvelope? envelope)
            {
                if (!GalleryCaptureEnabled || CanvasRoot == null || envelope == null && usesRemoteTheme) return;
                try { CanvasRoot.GetComponent<UnityUiGalleryCaptureDriver>()?.ObserveCommit(envelope); }
                catch (Exception error)
                {
                    try { logger.Warn("Gallery capture could not follow the committed revision (" + error.GetType().Name + ")."); }
                    catch { }
                }
            }

            internal void ObserveGalleryFixture(UiSurfaceRequest fixture, UiNode original, string owner, string directory, UiThemeDescriptor? declared,
                UiWireEnvelope? envelope, Func<NetRealm>? viewer, IModLogger captureLogger)
            {
                var canvas = CanvasRoot.GetComponent<Canvas>();
                if (canvas == null || CanvasRoot.GetComponent<UnityUiGalleryCaptureDriver>() != null) return;
                var capture = CanvasRoot.AddComponent<UnityUiGalleryCaptureDriver>();
                var observed = original;
                var selected = fixture;
                var selectedEnvelope = envelope;
                var latestGeneration = envelope?.Generation ?? 0;
                var eligible = true;
                var action = fixture.Id is "gallery-key-glyphs" or "gallery-action-slots";
                var status = fixture.Id is "gallery-countdowns" or "gallery-status";
                var stepsLog = UiGalleryCaptureFixture.IsStepsLogFixture(fixture.Id);
                var watchLog = envelope == null && fixture.Id is (StepsLogGalleryPages.OldestLogId or StepsLogGalleryPages.NewestLogId);
                var identity = UiGalleryNativeTree.IsIdentityFixture(fixture.Id);
                var identityFallback = fixture.Id == IdentityGalleryPages.FallbackId;
                var watchLobby = UiGalleryCaptureFixture.IsLobbyFixture(fixture.Id);
                var watchBallot = UiGalleryCaptureFixture.IsBallotFixture(fixture.Id);
                Func<UiParticipant, UiParticipantReadout>? participantReadout = identity || watchLobby ? Read : null;
                var presentationHud = fixture.Id == UiGalleryCaptureFixture.PresentationHudId;
                var isOverlay = fixture.Kind == UiSurfaceKind.Overlay;
                var watchMotion = envelope == null && UiGalleryCaptureFixture.IsMotionFixture(fixture.Id);
                var watchMotionHud = UiGalleryCaptureFixture.IsMotionHudFixture(fixture.Id);
                if (watchMotionHud) galleryMotionHud = capture;
                var motionHistory = watchMotion ? new UiGalleryMotionHistory(selected.Content) : null;
                var sampledMotion = false;
                var watchRetained = presentationHud || watchLog || watchMotion || watchMotionHud || watchLobby || watchBallot ||
                    envelope != null && fixture.Id == "gallery-countdowns";
                var toastArm = UiGalleryToastArm.Arm(envelope?.OwnerPackageId ?? owner, envelope != null, fixture.Id,
                    directory, viewer, ToastEligible);
                capture.Initialize(Collect, captureLogger.Warn, watchRetained ? ObserveRetained : null, watchDevice: action,
                    released: toastArm == null ? null : toastArm.Dispose, watchMotion: watchMotion || watchMotionHud,
                    requested: watchMotion || watchMotionHud ? () => sampledMotion = false : null);

                bool ToastEligible() => eligible && !lifetime.IsStopping && presence.IsLive && IsVisible &&
                    ReferenceEquals(observed, admitted) && UiGalleryCaptureFixture.MatchesCommittedBody(fixture, sentBody, fixture) &&
                    UiGalleryCaptureFixture.MatchesPresentationTheme(declared, declaredTheme, selectedEnvelope) &&
                    (!presentationHud || selected.Content is UiText { Text: "Signal clear." });

                void ObserveRetained(UiWireEnvelope? latest)
                {
                    if (ReferenceEquals(observed, admitted) && ReferenceEquals(selectedEnvelope, latest)) return;
                    var wasEligible = eligible;
                    eligible = false;
                    if (watchMotionHud)
                    {
                        eligible = wasEligible && UiGalleryCaptureFixture.MatchesRetainedMotionHud(
                            fixture, admitted, declared, declaredTheme, envelope, latest);
                        if (eligible)
                        {
                            observed = admitted!;
                            selectedEnvelope = latest;
                        }
                        return;
                    }
                    if (watchMotion && (!wasEligible || latest != null)) return;
                    if ((watchLobby || watchBallot) && !wasEligible) return;
                    var next = watchLobby
                        ? UiGalleryCaptureFixture.MatchRetainedLobby(owner, fixture, admitted, sentBody, declared, declaredTheme, envelope, latest)
                        : watchBallot
                        ? UiGalleryCaptureFixture.MatchRetainedBallot(owner, fixture, admitted, sentBody, declared, declaredTheme, envelope, latest)
                        : presentationHud
                        ? UiGalleryCaptureFixture.MatchRetainedPresentation(fixture, admitted, declared, declaredTheme,
                            envelope, latest, ref latestGeneration)
                        : watchLog
                            ? UiGalleryCaptureFixture.MatchAppendedLog(fixture, admitted, declaredTheme)
                            : watchMotion
                                ? UiGalleryCaptureFixture.MatchRetainedMotion(fixture, admitted, declared, declaredTheme)
                        : UiGalleryCaptureFixture.MatchRetainedStatus(fixture, admitted, envelope!, latest,
                            ref latestGeneration, callbacks.ClockEpoch());
                    motionHistory?.Commit(next?.Content);
                    if (next == null) return;
                    var needsCapture = presentationHud || watchLog || watchMotion || watchLobby || watchBallot || !wasEligible || ReferenceEquals(selected, fixture) ||
                        selectedEnvelope?.Generation != latestGeneration;
                    selected = next;
                    observed = admitted!;
                    selectedEnvelope = latest;
                    eligible = true;
                    if (needsCapture) capture.Request();
                }

                bool Collect(bool permitFallback)
                {
                    if (watchLobby && layoutRenderer?.HasActiveMotion == true) return false;
                    var tree = compositionRoot;
                    var view = widget;
                    var exitingHud = watchMotionHud && hudLeaving;
                    var activeMotion = watchMotion && layoutRenderer?.HasActiveMotion == true ||
                        watchMotionHud && hudMotion?.IsMoving == true;
                    if (!eligible || !ReferenceEquals(observed, admitted) || tree == null || view == null || !presence.IsLive ||
                        (action || status || stepsLog || isOverlay || presentationHud || watchMotion || watchMotionHud || watchLobby || watchBallot) &&
                            !UiGalleryCaptureFixture.MatchesCommittedBody(fixture, sentBody, selected) ||
                        (isOverlay || presentationHud || stepsLog || watchMotion || watchMotionHud || watchLobby || watchBallot) &&
                            !UiGalleryCaptureFixture.MatchesPresentationTheme(declared, declaredTheme, selectedEnvelope) ||
                        identity && !UiGalleryCaptureFixture.MatchesCommittedIdentity(fixture, sentBody, selected, declaredTheme))
                        return true;
                    if (watchMotionHud && !IsVisible && !exitingHud) return true;
                    if (watchMotionHud && hudMotion == null) return false;
                    if (activeMotion && sampledMotion) return false;
                    var notice = layoutProblem != null ? layoutFallback : null;
                    var imageNotice = notice == null ? layoutFallback?.Rect : null;
                    var motionNotice = notice?.Rect ?? imageNotice;
                    var paintedMotionNotice = watchMotionHud && motionNotice != null && !hudNoticeOverflowing;
                    if ((!IsVisible && !exitingHud) || (notice == null && imageNotice == null && (!tree.Go.activeInHierarchy ||
                            tree.Rect.rect.width <= 0 || tree.Rect.rect.height <= 0)) || !canvas.isActiveAndEnabled ||
                        Screen.width <= 0 || Screen.height <= 0 || canvas.scaleFactor <= 0 ||
                        !Mathf.Approximately(view.Rect.localScale.x, 1f) || !Mathf.Approximately(view.Rect.localScale.y, 1f))
                        return false;
                    var visibility = view.Go.GetComponent<CanvasGroup>();
                    var scroll = tree.Go.GetComponentInParent<ScrollRect>();
                    if (visibility != null && visibility.alpha < 0.999f ||
                        scroll != null && scroll.velocity.sqrMagnitude > 0.01f)
                        return false;
                    var nativeTheme = (notice ?? tree).ResolvedTheme;
                    var effective = nativeTheme.Descriptor ?? UiThemePackParser.Default;
                    var selectedDescriptor = identityFallback ? declaredTheme : declared;
                    var requestedId = selectedEnvelope?.ThemeId ?? selectedDescriptor?.Id;
                    var requestedDigest = selectedEnvelope?.DescriptorDigest ?? selectedDescriptor?.Digest;
                    var fallback = notice != null || (requestedId != null && (effective.Id != requestedId || !requestedDigest.HasValue ||
                        !requestedDigest.Value.Span.SequenceEqual(effective.Digest.Span)));
                    if (!permitFallback && !paintedMotionNotice && (fallback || artwork?.HasPendingDemand() == true)) return false;

                    var recorder = new UiGalleryNativeTree(canvas, nativeTheme, tree.Host.EffectiveAccessibility, fallback,
                        callbacks.Clock(), callbacks.ClockEpoch(), participantReadout: participantReadout);
                    var queuedNotice = hudNoticeOverflowing ? overflowToast : null;
                    recorder.ObserveMotionFrom(motionHistory?.Outgoing);
                    UiTreeCapture? resolved;
                    var captured = watchMotionHud && motionNotice != null
                        ? recorder.TryCaptureMotionHudNotice(selected, view.Rect, tree.Rect, motionNotice, layoutProblem,
                            queuedNotice, hudMotion!, exitingHud, out resolved)
                        : watchMotionHud
                        ? recorder.TryCaptureMotionHud(selected, view.Rect, tree.Rect, hudTitle?.Go.GetComponent<TMP_Text>(),
                            hudMotion!, exitingHud, out resolved)
                        : isOverlay && overlay != null
                        ? recorder.TryCaptureOverlay(selected, overlay, tree.Rect, body?.Go.GetComponent<TMP_Text>(), out resolved)
                        : notice != null
                            ? recorder.TryCaptureLayoutNotice(selected, view.Rect, notice.Rect, layoutProblem!, out resolved, queuedNotice)
                            : recorder.TryCapture(selected, view.Rect, tree.Rect, imageNotice, out resolved, graphConnections, queuedNotice,
                                presentationHud ? hudTitle?.Go.GetComponent<TMP_Text>() : null);
                    if (!captured) return false;
                    var who = UiGalleryCaptureJson.Viewer(viewer, selectedEnvelope != null);
                    UiGalleryCaptureJson.Save(directory, selected.Id, who, resolved!, recorder, selectedEnvelope);
                    captureLogger.Info("Captured the native Gallery fixture '" + selected.Id + "'.");
                    if (activeMotion && !exitingHud && !permitFallback)
                    {
                        sampledMotion = true;
                        return false;
                    }
                    return true;
                }
            }
        }
    }
}
