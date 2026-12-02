using System;
#if TOPIAFORGE_NATIVE_CAPTURE
using TopiaForge.Mods;

namespace TopiaForge.ModManager
#else
namespace TopiaForge.Mods.Testing
#endif
{
    /// <summary>Captures one semantic or paint group in a resolved UI tree.</summary>
#if TOPIAFORGE_NATIVE_CAPTURE
    internal
#else
    [RequiresTopiaForge(UiKitRelease.K1)]
    public
#endif
    sealed partial class UiCapturedNode
    {
        internal UiCapturedNode(string path, string? id, string kind, UiCaptureRect bounds,
            UiCaptureNodeContent content, UiCaptureNodePaint paint, string themeId, bool usedFallback,
            bool isRendered, bool clipped, bool occluded, string? announcement = null, float? fillOpacity = null,
            UiCaptureMotion? motion = null)
        {
            Path = path;
            Id = id;
            Kind = kind;
            Text = content.Text;
            SemanticLabel = motion?.Inert == true ? string.Empty : content.SemanticLabel;
            Motion = motion;
            Decorative = (content.Flags & UiCaptureNodeFlags.Decorative) != 0;
            Disabled = (content.Flags & UiCaptureNodeFlags.Disabled) != 0;
            Selected = (content.Flags & UiCaptureNodeFlags.Selected) != 0;
            X = bounds.X;
            Y = bounds.Y;
            Width = bounds.Width;
            Height = bounds.Height;
            TextHeightPixels = content.TextHeight;
            InkColor = paint.Ink?.ToString();
            FillColor = paint.Fill?.ToString();
            ContrastRatio = paint.Ink.HasValue && paint.Fill.HasValue
                ? (float)UiThemeColors.Contrast(paint.Ink.Value, paint.Fill.Value)
                : 0f;
            ThemeId = themeId;
            StyleId = paint.StyleId;
            RequestedStyleId = paint.RequestedStyleId;
            RequestedPaintRole = paint.RequestedPaintRole;
            EffectivePaintRole = paint.EffectivePaintRole;
            TiltDegrees = paint.TiltDegrees == 0f ? null : paint.TiltDegrees;
            DecorationMode = paint.Artwork?.Mode switch
            {
                UiThemeDecorationMode.Frame => "frame",
                UiThemeDecorationMode.Band => "band",
                UiThemeDecorationMode.Background => "background",
                _ => null,
            };
            DecorationImageId = paint.Artwork?.Image.Id;
            State = content.State;
            StateText = content.StateText;
            Identity = content.Identity;
            IdentityNumber = content.IdentityNumber;
            IdentityPattern = content.IdentityPattern;
            KeyLabel = content.KeyLabel;
            Announcement = announcement;
            FillOpacity = fillOpacity;
            RemainingSeconds = content.RemainingSeconds;
            Fraction = content.Fraction;
            CornerRadiusPixels = paint.CornerRadius;
            BorderWidthPixels = paint.BorderWidth;
            ShadowOffsetXPixels = paint.ShadowX;
            ShadowOffsetYPixels = paint.ShadowY;
            UsedFallback = usedFallback;
            IsRendered = isRendered;
            Clipped = clipped;
            Occluded = occluded;
            Flags = content.Flags;
            ExpectedTextHeight = content.ExpectedTextHeight;
        }

        /// <summary>Gets the stable tree index path with the node id, when present.</summary>
        public string Path { get; }
        /// <summary>Gets the authored id, when present.</summary>
        public string? Id { get; }
        /// <summary>Gets the kind of semantic or paint group.</summary>
        public string Kind { get; }
        /// <summary>Gets the resolved plain text, including the complete text of an active reveal.</summary>
        public string Text { get; }
        /// <summary>Gets the original accessible label, including its authored case.</summary>
        public string SemanticLabel { get; }
        /// <summary>Gets whether the group is decorative.</summary>
        public bool Decorative { get; }
        /// <summary>Gets whether the group is disabled.</summary>
        public bool Disabled { get; }
        /// <summary>Gets whether the group is selected.</summary>
        public bool Selected { get; }
        /// <summary>Gets the left edge in screen pixels.</summary>
        public float X { get; }
        /// <summary>Gets the top edge in screen pixels.</summary>
        public float Y { get; }
        /// <summary>Gets the width in screen pixels.</summary>
        public float Width { get; }
        /// <summary>Gets the height in screen pixels.</summary>
        public float Height { get; }
        /// <summary>Gets the resolved text height in screen pixels, or zero for groups without text.</summary>
        public float TextHeightPixels { get; }
        /// <summary>Gets the contrast ratio of the resolved ink and fill, or zero without a semantic pair.</summary>
        public float ContrastRatio { get; }
        /// <summary>Gets the applied theme id.</summary>
        public string ThemeId { get; }
        /// <summary>Gets the effective named style id, when present.</summary>
        public string? StyleId { get; }
        /// <summary>Gets the named style requested by a badge or pip group, when present.</summary>
        public string? RequestedStyleId { get; }
        /// <summary>Gets the authored paint role of a badge or pip group.</summary>
        public UiPaintRole? RequestedPaintRole { get; }
        /// <summary>Gets the effective paint role used for a badge or pip group.</summary>
        public UiPaintRole? EffectivePaintRole { get; }
        /// <summary>Gets the resolved control state when the captured group exposes one.</summary>
        [RequiresTopiaForge(UiKitRelease.K2)]
        public string? State { get; }
        /// <summary>Gets the visible state word for a participant or step, when applicable.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? StateText { get; }
        /// <summary>Gets the palette identity associated with this capture group, when present.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? Identity { get; }
        /// <summary>Gets the resolved number shown for its palette identity, when present.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public int? IdentityNumber { get; }
        /// <summary>Gets the visible palette pattern, when present.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? IdentityPattern { get; }
        /// <summary>Gets the captured group's remaining time in seconds, when applicable.</summary>
        [RequiresTopiaForge(UiKitRelease.K2)]
        public double? RemainingSeconds { get; }
        /// <summary>Gets the captured group's rendered fraction, when applicable.</summary>
        [RequiresTopiaForge(UiKitRelease.K2)]
        public float? Fraction { get; }
        /// <summary>Gets the visible input binding label when the group represents an action.</summary>
        [RequiresTopiaForge(UiKitRelease.K2)]
        public string? KeyLabel { get; }
        /// <summary>Gets the announced text when the group represents a stinger.</summary>
        [RequiresTopiaForge(UiKitRelease.K2)]
        public string? Announcement { get; }
        /// <summary>Gets the resolved ink as <c>#RRGGBB</c>, when applicable.</summary>
        public string? InkColor { get; }
        /// <summary>Gets the resolved fill as <c>#RRGGBB</c>, when applicable.</summary>
        public string? FillColor { get; }
        /// <summary>Gets the resolved component radius in pixels, when applicable.</summary>
        public float? CornerRadiusPixels { get; }
        /// <summary>Gets the resolved component border width in pixels, when applicable.</summary>
        public float? BorderWidthPixels { get; }
        /// <summary>Gets the horizontal hard-shadow offset in pixels, when applicable.</summary>
        public float? ShadowOffsetXPixels { get; }
        /// <summary>Gets the vertical hard-shadow offset in pixels, when applicable.</summary>
        public float? ShadowOffsetYPixels { get; }
        /// <summary>Gets whether the group used a fallback.</summary>
        public bool UsedFallback { get; }
        /// <summary>Gets whether the group is visible in this capture.</summary>
        public bool IsRendered { get; }
        /// <summary>Gets whether the group crosses its visible bounds.</summary>
        public bool Clipped { get; }
        /// <summary>Gets whether a later paint covers the group.</summary>
        public bool Occluded { get; }

        /// <summary>Gets the current entering or exiting phase, or null when settled.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string? TransitionPhase => Motion is { } phase ? phase.Inert ? "exiting" : "entering" : null;

        /// <summary>Gets normalized elapsed progress from zero to one, or null when settled.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float? TransitionProgress => Motion?.Sample.Progress;

        /// <summary>Gets whether this transition row is an inert outgoing copy, or null when settled.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool? IsInert => Motion?.Inert;

        /// <summary>Gets the grapheme count visible in an active typed reveal. The captured text remains whole.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public int? VisibleCharacters => Motion?.Sample.VisibleCharacters;

        /// <summary>Gets this group's applied clockwise tilt in degrees, or null when untilted.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float? TiltDegrees { get; }

        /// <summary>Gets the applied frame, band, or background mode, or null without decoration.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string? DecorationMode { get; }

        /// <summary>Gets the applied decoration's image identifier, or null without decoration.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string? DecorationImageId { get; }

        internal UiCaptureMotion? Motion { get; }

        internal UiCaptureNodeFlags Flags { get; }
        internal float ExpectedTextHeight { get; }
        internal float? FillOpacity { get; }
    }

    internal readonly struct UiCaptureMotion
    {
        internal UiCaptureMotion(UiTransitionSample sample, bool inert)
        {
            Sample = sample;
            Inert = inert;
        }

        internal UiTransitionSample Sample { get; }
        internal bool Inert { get; }
    }

    [Flags]
    internal enum UiCaptureNodeFlags
    {
        None = 0,
        Decorative = 1,
        Disabled = 2,
        Selected = 4,
        RequiresLabel = 8,
        RequiresNonColorCue = 16,
        HasNonColorCue = 32,
        SemanticMark = 64,
        MissingAsset = 128,
        IncorrectTrustTheme = 256,
        InvalidLayout = 512,
        ScrollableClip = 1024,
        HitTarget = 2048,
        FocusIndicator = 4096,
        LayoutDiagnostic = 8192,
        BoundaryMark = 16384,
        TiltedControl = 32768,
        DecorationContrast = 65536,
    }

    internal readonly struct UiCaptureNodeContent
    {
        internal UiCaptureNodeContent(string text, string label, float textHeight, float expectedTextHeight,
            UiCaptureNodeFlags flags, string? state = null, string? keyLabel = null,
            double? remainingSeconds = null, float? fraction = null, string? stateText = null,
            string? identity = null, int? identityNumber = null, string? identityPattern = null)
        {
            Text = text;
            SemanticLabel = label;
            TextHeight = textHeight;
            ExpectedTextHeight = expectedTextHeight;
            Flags = flags;
            State = state;
            KeyLabel = keyLabel;
            RemainingSeconds = remainingSeconds;
            Fraction = fraction;
            StateText = stateText;
            Identity = identity;
            IdentityNumber = identityNumber;
            IdentityPattern = identityPattern;
        }

        internal string Text { get; }
        internal string SemanticLabel { get; }
        internal float TextHeight { get; }
        internal float ExpectedTextHeight { get; }
        internal UiCaptureNodeFlags Flags { get; }
        internal string? State { get; }
        internal string? KeyLabel { get; }
        internal double? RemainingSeconds { get; }
        internal float? Fraction { get; }
        internal string? StateText { get; }
        internal string? Identity { get; }
        internal int? IdentityNumber { get; }
        internal string? IdentityPattern { get; }

        internal UiCaptureNodeContent WithFlags(UiCaptureNodeFlags flags) =>
            new UiCaptureNodeContent(Text, SemanticLabel, TextHeight, ExpectedTextHeight, flags, State, KeyLabel,
                RemainingSeconds, Fraction, StateText, Identity, IdentityNumber, IdentityPattern);

        internal UiCaptureNodeContent WithStatus(string state, double? remainingSeconds = null, float? fraction = null) =>
            new UiCaptureNodeContent(Text, SemanticLabel, TextHeight, ExpectedTextHeight, Flags, state, KeyLabel,
                remainingSeconds, fraction, StateText, Identity, IdentityNumber, IdentityPattern);
    }

    internal readonly struct UiCaptureNodePaint
    {
        internal UiCaptureNodePaint(UiThemeColor? ink, UiThemeColor? fill, float? cornerRadius = null,
            float? borderWidth = null, float? shadowX = null, float? shadowY = null, string? styleId = null,
            UiThemeDecoration? artwork = null, float tiltDegrees = 0f, string? requestedStyleId = null,
            UiPaintRole? requestedPaintRole = null, UiPaintRole? effectivePaintRole = null)
        {
            Ink = ink;
            Fill = fill;
            CornerRadius = cornerRadius;
            BorderWidth = borderWidth;
            ShadowX = shadowX;
            ShadowY = shadowY;
            StyleId = styleId;
            RequestedStyleId = requestedStyleId;
            RequestedPaintRole = requestedPaintRole;
            EffectivePaintRole = effectivePaintRole;
            Artwork = artwork;
            TiltDegrees = tiltDegrees;
        }

        internal UiThemeColor? Ink { get; }
        internal UiThemeColor? Fill { get; }
        internal float? CornerRadius { get; }
        internal float? BorderWidth { get; }
        internal float? ShadowX { get; }
        internal float? ShadowY { get; }
        internal string? StyleId { get; }
        internal string? RequestedStyleId { get; }
        internal UiPaintRole? RequestedPaintRole { get; }
        internal UiPaintRole? EffectivePaintRole { get; }
        internal UiThemeDecoration? Artwork { get; }
        internal float TiltDegrees { get; }
    }
}
