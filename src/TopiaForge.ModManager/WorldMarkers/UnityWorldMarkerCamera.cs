using System;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Reads the viewer's final camera and converts its pixel rectangle to the kit's top-left coordinates.</summary>
    internal sealed class UnityWorldMarkerCamera
    {
        private Camera? previous;
        private Camera[] cameras = Array.Empty<Camera>();

        internal bool TryRead(out UnityWorldMarkerFrame frame)
        {
            frame = default;
            var camera = ResolveCamera();
            if (camera == null || Screen.width <= 0 || Screen.height <= 0) return false;
            var viewport = Pixels(camera.pixelRect);
            if (!viewport.HasArea) return false;
            var screen = new UiLayoutRect(0d, 0d, Screen.width, Screen.height);
            var referenceScale = UiHudViewport.ScreenScale(screen.Width, screen.Height);
            var safe = UiHudViewport.SafeArea(screen, referenceScale).Intersect(Pixels(Screen.safeArea));
            frame = new UnityWorldMarkerFrame(camera, viewport, safe, referenceScale);
            return true;
        }

        internal static UiLayoutRect Pixels(Rect rect) => new UiLayoutRect(rect.xMin, Screen.height - rect.yMax, rect.width, rect.height);

        internal Camera? ResolveCamera()
        {
            var main = Camera.main;
            if (CanView(main)) return previous = main;
            if (CanView(previous)) return previous;
            previous = null;
            var count = Camera.allCamerasCount;
            if (count <= 0) return null;
            if (cameras.Length < count) cameras = new Camera[count];
            count = Camera.GetAllCameras(cameras);
            for (var index = 0; index < count; index++)
                if (CanView(cameras[index])) { previous = cameras[index]; break; }
            Array.Clear(cameras, 0, count);
            return previous;
        }

        private static bool CanView(Camera? camera) => camera != null && camera.isActiveAndEnabled &&
            camera.targetTexture == null && camera.targetDisplay == 0;
    }

    internal readonly struct UnityWorldMarkerFrame
    {
        private readonly Camera camera;
        private readonly Vec3 right;
        private readonly Vec3 up;
        private readonly float minimumDepth;

        internal UnityWorldMarkerFrame(Camera camera, UiLayoutRect viewport, UiLayoutRect safeArea, float referenceScale)
        {
            this.camera = camera;
            var transform = camera.transform;
            Position = UnityPhysicsBackend.FromUnity(transform.position);
            right = UnityPhysicsBackend.FromUnity(transform.right);
            up = UnityPhysicsBackend.FromUnity(transform.up);
            minimumDepth = Math.Max(0f, camera.nearClipPlane);
            Viewport = viewport;
            SafeArea = safeArea;
            ReferenceScale = referenceScale;
        }

        internal Vec3 Position { get; }
        internal UiLayoutRect Viewport { get; }
        internal UiLayoutRect SafeArea { get; }
        internal float ReferenceScale { get; }

        internal UiWorldMarkerViewport ForViewer(float uiScale) =>
            new UiWorldMarkerViewport(Viewport, SafeArea, ReferenceScale * Math.Max(1f, uiScale));

        internal UiWorldMarkerAnchor Project(Vec3 anchor)
        {
            var point = camera.WorldToScreenPoint(new Vector3(anchor.X, anchor.Y, anchor.Z));
            var delta = anchor - Position;
            // Screen projection divides by signed depth. Keep lateral world offsets for an unmirrored rear bearing.
            return new UiWorldMarkerAnchor(delta.Length, point.x, Screen.height - point.y,
                point.z > minimumDepth, Vec3.Dot(delta, right), -Vec3.Dot(delta, up));
        }
    }
}
