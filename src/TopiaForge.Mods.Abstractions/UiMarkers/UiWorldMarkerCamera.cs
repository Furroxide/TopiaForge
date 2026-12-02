using System;

namespace TopiaForge.Mods
{
    internal readonly struct UiWorldMarkerViewport
    {
        /// <summary>Defines the viewer's marker placement bounds and fixed-size readable scale.</summary>
        /// <param name="screen">The camera viewport in top-left physical pixels.</param>
        /// <param name="safeArea">The region available for marker rows.</param>
        /// <param name="pixelsPerUnit">The viewer's readable scale, with the kit's 1.0 accessibility floor.</param>
        internal UiWorldMarkerViewport(UiLayoutRect screen, UiLayoutRect safeArea, double pixelsPerUnit)
        {
            Screen = screen;
            SafeArea = screen.Intersect(safeArea);
            PixelsPerUnit = pixelsPerUnit;
        }

        internal UiLayoutRect Screen { get; }
        internal UiLayoutRect SafeArea { get; }
        internal double PixelsPerUnit { get; }
        internal double GlyphSize => UiWorldMarkerProjection.GlyphReferenceSize * PixelsPerUnit;
        internal double LabelSize => UiThemePackParser.Default.GetText(UiTextStyle.Label).ReferenceSize * PixelsPerUnit;

        internal static UiWorldMarkerViewport ForScreen(UiLayoutRect screen, float uiScale)
        {
            var scale = UiHudViewport.ScreenScale(screen.Width, screen.Height);
            return new UiWorldMarkerViewport(screen, UiHudViewport.SafeArea(screen, scale), scale * Math.Max(1f, uiScale));
        }
    }

    /// <summary>An anchor projected to top-left screen pixels, plus its signed lateral camera offsets.</summary>
    /// <remarks>Both lateral offsets use the same scale. X points right and Y points down, even behind the camera.</remarks>
    internal readonly struct UiWorldMarkerAnchor
    {
        internal UiWorldMarkerAnchor(float distance, double x, double y, bool inFront, double directionX, double directionY)
        {
            Distance = distance;
            X = x;
            Y = y;
            InFront = inFront;
            DirectionX = directionX;
            DirectionY = directionY;
        }

        internal float Distance { get; }
        internal double X { get; }
        internal double Y { get; }
        internal bool InFront { get; }
        internal double DirectionX { get; }
        internal double DirectionY { get; }

        internal bool IsOnScreen(UiLayoutRect screen) => InFront && screen.HasArea &&
            X >= screen.X && X <= screen.Right && Y >= screen.Y && Y <= screen.Bottom;
    }

    /// <summary>A perspective camera for deterministic captures. Positive yaw turns right and positive pitch tilts down.</summary>
    internal readonly struct UiWorldMarkerCamera
    {
        private const double Radians = Math.PI / 180d;
        private readonly Vec3 right;
        private readonly Vec3 up;
        private readonly Vec3 forward;
        private readonly double halfFovTangent;

        internal UiWorldMarkerCamera(Vec3 position, float yawDegrees, float pitchDegrees, float verticalFovDegrees = 60f)
        {
            if (!position.IsFinite) throw new ArgumentOutOfRangeException(nameof(position));
            if (!float.IsFinite(yawDegrees)) throw new ArgumentOutOfRangeException(nameof(yawDegrees));
            if (!float.IsFinite(pitchDegrees)) throw new ArgumentOutOfRangeException(nameof(pitchDegrees));
            if (!(verticalFovDegrees > 0f && verticalFovDegrees < 180f))
                throw new ArgumentOutOfRangeException(nameof(verticalFovDegrees));

            var yaw = (yawDegrees % 360f) * Radians;
            var pitch = (pitchDegrees % 360f) * Radians;
            var sinYaw = (float)Math.Sin(yaw);
            var cosYaw = (float)Math.Cos(yaw);
            var sinPitch = (float)Math.Sin(pitch);
            var cosPitch = (float)Math.Cos(pitch);
            right = new Vec3(cosYaw, 0f, -sinYaw);
            up = new Vec3(sinYaw * sinPitch, cosPitch, cosYaw * sinPitch);
            forward = new Vec3(sinYaw * cosPitch, -sinPitch, cosYaw * cosPitch);
            halfFovTangent = Math.Tan(verticalFovDegrees * Radians * .5d);
            Position = position;
        }

        internal Vec3 Position { get; }

        internal UiWorldMarkerAnchor Project(Vec3 anchor, UiLayoutRect viewport)
        {
            var delta = anchor - Position;
            var distance = delta.Length;
            var x = Vec3.Dot(delta, right);
            var y = -Vec3.Dot(delta, up);
            var depth = Vec3.Dot(delta, forward);
            if (!(depth > 0f) || halfFovTangent <= 0d)
                return new UiWorldMarkerAnchor(distance, 0d, 0d, false, x, y);

            var lens = viewport.Height * .5d / (depth * halfFovTangent);
            return new UiWorldMarkerAnchor(distance, viewport.X + viewport.Width * .5d + x * lens,
                viewport.Y + viewport.Height * .5d + y * lens, true, x, y);
        }
    }
}
