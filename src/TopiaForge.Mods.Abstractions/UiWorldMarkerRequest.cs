using System;

namespace TopiaForge.Mods
{
    /// <summary>Describes an immutable world marker at a fixed position or following an entity.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiWorldMarkerRequest
    {
        private static readonly Options Defaults = new Options
        {
            MaximumDistance = 250f,
            DistanceShown = true,
            EdgeArrow = true,
        };

        private readonly Options options;

        private UiWorldMarkerRequest(Vec3 position, IEntity? entity, string label, UiGlyph glyph, Options options)
        {
            Position = position;
            Entity = entity;
            Label = label;
            Glyph = glyph;
            this.options = options;
        }

        /// <summary>Creates a marker at a finite fixed point in the current world.</summary>
        /// <param name="position">The world anchor.</param>
        /// <param name="label">A single line of 1 to 32 UTF-16 units, shown as typed.</param>
        /// <param name="glyph">The built-in glyph shown when no mask is selected.</param>
        /// <exception cref="ArgumentNullException"><paramref name="label"/> is null.</exception>
        /// <exception cref="ArgumentException">The label is blank, too long, or contains invalid single-line text.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The position is not finite or the glyph is undefined.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public static UiWorldMarkerRequest At(Vec3 position, string label, UiGlyph glyph = UiGlyph.Flag)
        {
            ValidatePosition(position);
            ValidateLabel(label);
            UiGlyphLabels.Validate(glyph, nameof(glyph));
            return new UiWorldMarkerRequest(position, null, label, glyph, Defaults);
        }

        /// <summary>Creates a marker following an entity's head anchor until the entity despawns.</summary>
        /// <param name="entity">The entity handle in this world.</param>
        /// <param name="label">A single line of 1 to 32 UTF-16 units, shown as typed.</param>
        /// <param name="glyph">The built-in glyph shown when no mask is selected.</param>
        /// <exception cref="ArgumentNullException"><paramref name="entity"/> or <paramref name="label"/> is null.</exception>
        /// <exception cref="ArgumentException">The label is blank, too long, or contains invalid single-line text.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The glyph is undefined.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public static UiWorldMarkerRequest For(IEntity entity, string label, UiGlyph glyph = UiGlyph.Flag)
        {
            if (entity == null) throw new ArgumentNullException(nameof(entity));
            ValidateLabel(label);
            UiGlyphLabels.Validate(glyph, nameof(glyph));
            return new UiWorldMarkerRequest(Vec3.Zero, entity, label, glyph, Defaults);
        }

        /// <summary>Gets the fixed anchor position, which is ignored when following an entity.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public Vec3 Position { get; }

        /// <summary>Gets the followed entity, or null for a fixed anchor.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IEntity? Entity { get; }

        /// <summary>Gets the single-line plain-text label.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string Label { get; }

        /// <summary>Gets the glyph shown when no mask is selected.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiGlyph Glyph { get; }

        /// <summary>Gets the selected mask image, or null to use <see cref="Glyph"/>.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiImageRef? Image => options.Image;

        /// <summary>Gets the semantic tone for the icon and the label backplate edge.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiTone Tone => options.Tone;

        /// <summary>Gets the identity, if any, which supplies the icon colour, swatch ring and number badge in place of the tone.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiIdentityRef? Identity => options.Identity;

        /// <summary>Gets the maximum visible range in metres. It defaults to 250.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public float MaximumDistance => options.MaximumDistance;

        /// <summary>Gets whether to display a distance readout. It defaults to true.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool DistanceShown => options.DistanceShown;

        /// <summary>Gets whether to show an offscreen arrow for a non-player target. It defaults to true.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool EdgeArrow => options.EdgeArrow;

        /// <summary>Gets whether an onscreen non-player marker remains visible through solid geometry.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool ThroughWalls => options.ThroughWalls;

        /// <summary>Returns a copy with a package mask image, or null to restore the glyph.</summary>
        /// <remarks>The UI host verifies that the asset is an admitted mask.</remarks>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiWorldMarkerRequest WithImage(UiImageRef? mask)
        {
            var next = options;
            next.Image = mask;
            return Copy(next);
        }

        /// <summary>Returns a copy with the specified semantic icon and edge tone.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The tone is undefined.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiWorldMarkerRequest WithTone(UiTone tone)
        {
            UiWidgetValues.Tone(tone);
            var next = options;
            next.Tone = tone;
            return Copy(next);
        }

        /// <summary>Returns a copy with the specified effective-theme identity, or null to use its tone.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiWorldMarkerRequest WithIdentity(UiIdentityRef? identity)
        {
            var next = options;
            next.Identity = identity;
            return Copy(next);
        }

        /// <summary>Returns a copy with the maximum range, from 1 to 1,000 metres.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The range is outside 1 to 1,000 metres or is not finite.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiWorldMarkerRequest WithMaximumDistance(float meters)
        {
            if (!(meters >= 1f && meters <= 1000f)) throw new ArgumentOutOfRangeException(nameof(meters));
            var next = options;
            next.MaximumDistance = meters;
            return Copy(next);
        }

        /// <summary>Returns a copy with the distance readout shown or hidden.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiWorldMarkerRequest WithDistanceShown(bool shown)
        {
            var next = options;
            next.DistanceShown = shown;
            return Copy(next);
        }

        /// <summary>Returns a copy with the offscreen arrow enabled or disabled for non-player targets.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiWorldMarkerRequest WithEdgeArrow(bool shown)
        {
            var next = options;
            next.EdgeArrow = shown;
            return Copy(next);
        }

        /// <summary>Returns a copy that may show a non-player marker through solid geometry.</summary>
        /// <remarks>The UI host rejects through-wall requests that follow a player avatar.</remarks>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiWorldMarkerRequest WithThroughWalls(bool throughWalls)
        {
            var next = options;
            next.ThroughWalls = throughWalls;
            return Copy(next);
        }

        internal UiWorldMarkerRequest WithEntity(IEntity entity) =>
            new UiWorldMarkerRequest(Vec3.Zero, entity, Label, Glyph, options);

        internal UiWorldMarkerRequest WithPosition(Vec3 position)
        {
            ValidatePosition(position);
            return Entity == null && Position == position ? this : new UiWorldMarkerRequest(position, null, Label, Glyph, options);
        }

        private UiWorldMarkerRequest Copy(Options next) => new UiWorldMarkerRequest(Position, Entity, Label, Glyph, next);

        private static void ValidatePosition(Vec3 position)
        {
            if (!position.IsFinite) throw new ArgumentOutOfRangeException(nameof(position), "A world marker needs a finite position.");
        }

        private static void ValidateLabel(string label)
        {
            if (label == null) throw new ArgumentNullException(nameof(label));
            if (label.Length > 32 || !UiPlainText.IsSingleLine(label))
                throw new ArgumentException("A world marker label needs 1 to 32 units of single-line plain text.", nameof(label));
        }

        private struct Options
        {
            internal UiImageRef? Image;
            internal UiTone Tone;
            internal UiIdentityRef? Identity;
            internal float MaximumDistance;
            internal bool DistanceShown;
            internal bool EdgeArrow;
            internal bool ThroughWalls;
        }
    }
}
