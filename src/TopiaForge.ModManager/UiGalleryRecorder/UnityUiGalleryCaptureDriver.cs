using System;
using System.Diagnostics;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Samples only after a Gallery request and releases the hotkey with its canvas.</summary>
    internal sealed class UnityUiGalleryCaptureDriver : MonoBehaviour
    {
        private const int FrameLimit = 120;
        private const int MotionSeconds = 4;
        private Func<bool, bool>? capture;
        private Action<string>? warn;
        private Action<UiWireEnvelope?>? committed;
        private Action? released;
        private Action? requested;
        private object? hotkey;
        private int requestedFrame;
        private bool pending;
        private bool watchDevice;
        private bool watchMotion;
        private long requestedAt;
        private UiInputDevice lastDevice;

        private void Awake() => enabled = false;

        internal void Initialize(Func<bool, bool> capture, Action<string> warn, Action<UiWireEnvelope?>? committed,
            bool watchDevice = false, Action? released = null, bool watchMotion = false, Action? requested = null)
        {
            this.capture = capture;
            this.warn = warn;
            this.committed = committed;
            this.released = released;
            this.requested = requested;
            this.watchDevice = watchDevice;
            this.watchMotion = watchMotion;
            lastDevice = TopiaForgeInputOwnership.LastViewerDevice;
            hotkey = TopiaForgeHotkeys.Register(UiGalleryCaptureFixture.Owner, TopiaForgeKey.F11, Request);
            Request();
        }

        internal void ObserveCommit(UiWireEnvelope? envelope) => committed?.Invoke(envelope);

        internal void Request()
        {
            requestedFrame = Time.frameCount;
            if (watchMotion) requestedAt = Stopwatch.GetTimestamp();
            requested?.Invoke();
            pending = true;
            enabled = true;
        }

        private void LateUpdate()
        {
            if (watchDevice && lastDevice != TopiaForgeInputOwnership.LastViewerDevice)
            {
                lastDevice = TopiaForgeInputOwnership.LastViewerDevice;
                Request();
            }
            var elapsed = unchecked(Time.frameCount - requestedFrame);
            if (!pending || (!watchMotion && elapsed < 2) || capture == null) return;
            var lastFrame = watchMotion ? Stopwatch.GetTimestamp() - requestedAt >= MotionSeconds * Stopwatch.Frequency :
                elapsed >= FrameLimit;
            try
            {
                if (capture(lastFrame)) CompleteRequest();
                else if (lastFrame)
                {
                    CompleteRequest();
                    warn?.Invoke(watchMotion ? "Gallery motion capture did not reach its settled fixture within four seconds." :
                        "Gallery capture did not reach a visible, settled fixture within 120 frames.");
                }
            }
            catch (Exception error)
            {
                CompleteRequest();
                warn?.Invoke("Gallery capture failed (" + error.GetType().Name + ").");
            }
        }

        private void CompleteRequest()
        {
            pending = false;
            enabled = watchDevice;
        }

        private void OnDestroy() => Release();

        internal void Release()
        {
            if (hotkey != null) TopiaForgeHotkeys.Unregister(hotkey);
            hotkey = null;
            capture = null;
            warn = null;
            committed = null;
            requested = null;
            watchDevice = false;
            watchMotion = false;
            pending = false;
            enabled = false;
            var cleanup = released;
            released = null;
            cleanup?.Invoke();
        }
    }
}
