namespace TopiaForge.Mods.Testing
{
    /// <summary>Defines one viewer's perspective for deterministic world marker captures.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiCaptureCamera
    {
        /// <summary>Creates a camera with a finite world position, rotation and vertical field of view.</summary>
        /// <param name="position">The viewpoint in world coordinates.</param>
        /// <param name="yawDegrees">The horizontal turn in degrees, positive to the right.</param>
        /// <param name="pitchDegrees">The vertical tilt in degrees, positive down.</param>
        /// <param name="verticalFovDegrees">The vertical field of view in degrees, strictly between zero and 180.</param>
        /// <exception cref="System.ArgumentOutOfRangeException">A component is nonfinite or the field of view is outside its range.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptureCamera(Vec3 position, float yawDegrees, float pitchDegrees, float verticalFovDegrees = 60)
        {
            Camera = new UiWorldMarkerCamera(position, yawDegrees, pitchDegrees, verticalFovDegrees);
        }

        internal UiWorldMarkerCamera Camera { get; }
    }

    /// <summary>An immutable observation of one world marker as seen by a fake viewer.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiCapturedMarker
    {
        internal UiCapturedMarker(UiWorldMarkerRequest request, in UiWorldMarkerPlacement placement, string? distanceText, int? identityNumber)
        {
            Label = request.Label;
            Visible = placement.Visible;
            HiddenReason = placement.HiddenReason;
            OnEdge = placement.OnEdge;
            ArrowDegrees = placement.ArrowDegrees;
            Opacity = placement.Opacity;
            DistanceText = Visible && !placement.GlyphOnly ? distanceText : null;
            GlyphOnly = placement.GlyphOnly;
            X = (float)placement.X;
            Y = (float)placement.Y;
            Identity = request.Identity?.Id;
            IdentityNumber = Visible ? identityNumber : null;
        }

        /// <summary>Gets the authored label, even when its paint is suppressed.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string Label { get; }

        /// <summary>Gets whether this viewer can see the marker.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool Visible { get; }

        /// <summary>Gets the applicable range, occlusion or offscreen-player reason, if any.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? HiddenReason { get; }

        /// <summary>Gets whether the marker has an offscreen edge arrow.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool OnEdge { get; }

        /// <summary>Gets the arrow's degrees clockwise from the right.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public float ArrowDegrees { get; }

        /// <summary>Gets the resolved distance opacity, from zero to one.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public float Opacity { get; }

        /// <summary>Gets the painted distance in the viewer's Label case, or null when hidden.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? DistanceText { get; }

        /// <summary>Gets whether overlap suppresses the label and distance while retaining the glyph and any identity cue.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool GlyphOnly { get; }

        /// <summary>Gets the glyph's horizontal screen centre in pixels.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public float X { get; }

        /// <summary>Gets the glyph's vertical screen centre in pixels from the top.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public float Y { get; }

        /// <summary>Gets the requested identity's palette id, if any.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? Identity { get; }

        /// <summary>Gets the visible palette number, or null when no number is painted.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public int? IdentityNumber { get; }
    }
}
