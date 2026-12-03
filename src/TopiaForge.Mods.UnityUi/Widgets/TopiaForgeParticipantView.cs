using System;
using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Draws a participant from a caller's viewer-local roster and voice readout.</summary>
    internal sealed partial class TopiaForgeParticipantView : TopiaForgeContainer, ITopiaForgeThemeAware
    {
        private const string LocalSuffix = " (you)";
        private readonly UiParticipantStyle style;
        private readonly bool showTalkState;
        private readonly UiIdentityRef? identityRef;
        private readonly TopiaForgeRoundedImage shadow;
        private readonly TopiaForgeRoundedImage fill;
        private readonly TopiaForgeRoundedImage edge;
        private readonly TopiaForgeIdentitySwatch swatch;
        private readonly TextMeshProUGUI numberText;
        private readonly TextMeshProUGUI nameText;
        private readonly TextMeshProUGUI selfText;
        private readonly TextMeshProUGUI stateText;
        private readonly Image stateIcon;
        private readonly Image muteBackground;
        private readonly Image muteStroke;
        private UiPaintRole backdrop;
        private TopiaForgeResolvedTheme? paintedTheme;
        private float uiScale;
        private string rawName = string.Empty;
        private string displayName = string.Empty;
        private string stateLabel = string.Empty;
        private string displayNameBody = string.Empty;
        private string selfLabel = string.Empty;

        internal TopiaForgeParticipantView(TopiaForgeContainer parent, UiParticipant node, UiPaintRole backdrop)
            : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Participant"))
        {
            style = node.Style;
            showTalkState = node.ShowTalkState;
            identityRef = node.Identity;
            this.backdrop = backdrop;
            TopiaForgeAnchors.Stretch(Rect);
            shadow = Plate("Participant shadow");
            fill = Plate("Participant fill");
            edge = Plate("Participant boundary");
            swatch = new TopiaForgeIdentitySwatch(this);
            numberText = CreateLabel("Identity number");
            nameText = CreateLabel("Participant name");
            nameText.overflowMode = TextOverflowModes.Ellipsis;
            selfText = CreateLabel("Participant self");
            stateIcon = Graphic<Image>("Participant state glyph");
            muteBackground = Strike("Participant mute clearance");
            muteStroke = Strike("Participant mute stroke");
            stateText = CreateLabel("Participant state");
            RefreshTheme(ResolvedTheme);
        }

        internal string SemanticName => displayName;
        internal string VisibleName => nameText.gameObject.activeSelf ? nameText.text : string.Empty;
        internal string VisibleSelfLabel => selfText.gameObject.activeSelf ? selfText.text : string.Empty;
        internal string VisibleNumber => numberText.gameObject.activeSelf ? numberText.text : string.Empty;
        internal string VisibleStateLabel => stateText.gameObject.activeSelf ? stateText.text : string.Empty;
        internal UiIdentityEntry? Identity { get; private set; }
        internal bool UsedFallback => identityRef != null && !Identity.HasValue;
        internal UiParticipantTalkState TalkState { get; private set; }
        internal UiGlyph? StateGlyph { get; private set; }
        internal bool ShowsCrossedSpeaker => StateGlyph.HasValue && TalkState == UiParticipantTalkState.MutedByYou;

        internal bool Update(string name, string displayName, string stateLabel, UiParticipantTalkState state)
        {
            var themeChanged = RefreshTheme(ResolvedTheme);
            if (rawName == name && this.displayName == displayName && this.stateLabel == stateLabel && TalkState == state)
                return themeChanged;

            rawName = name;
            this.displayName = displayName;
            this.stateLabel = stateLabel;
            TalkState = state;

            var showsState = state is UiParticipantTalkState.Left or UiParticipantTalkState.Unknown ||
                showTalkState && (state != UiParticipantTalkState.Idle || style == UiParticipantStyle.Row);
            stateText.text = showsState ? stateLabel : string.Empty;
            var showsName = style != UiParticipantStyle.Compact &&
                (state != UiParticipantTalkState.Unknown || displayName != stateText.text);
            var hasSelf = showsName && style == UiParticipantStyle.Chip && displayName.Length - name.Length == LocalSuffix.Length &&
                displayName.StartsWith(name, StringComparison.Ordinal) && displayName.EndsWith(LocalSuffix, StringComparison.Ordinal);
            displayNameBody = showsName ? (hasSelf ? name : displayName) : string.Empty;
            selfLabel = hasSelf ? "(you)" : string.Empty;
            selfText.text = selfLabel;
            PaintState();
            RefreshMetrics();
            return true;
        }

        internal void SetBackdrop(UiPaintRole role)
        {
            if (backdrop == role) return;
            backdrop = role;
            edge.color = paintedTheme!.BoundaryOn(backdrop);
        }

        internal UiLayoutDecoration Decoration(float width, float height) =>
            UiLayoutDecoration.ResolveComponent(paintedTheme!.Descriptor ?? UiThemePackParser.Default, UiThemeTarget.Participant,
                new UiLayoutExtent(width, height), paintedTheme.HighContrast);

        void ITopiaForgeThemeAware.ApplyTheme(TopiaForgeResolvedTheme theme)
        {
            if (RefreshTheme(theme) && lastWidth > 0f && lastHeight > 0f) Arrange(lastWidth, lastHeight);
        }

        private bool RefreshTheme(TopiaForgeResolvedTheme theme)
        {
            var scale = Host.EffectiveUiScale;
            if (ReferenceEquals(paintedTheme, theme) && uiScale == scale) return false;
            paintedTheme = theme;
            uiScale = scale;
            var descriptor = theme.Descriptor ?? UiThemePackParser.Default;
            Identity = UiIdentityPresentation.Resolve(identityRef, descriptor);
            numberText.text = Identity is { } assigned ? assigned.Number.ToString(CultureInfo.InvariantCulture)
                : UsedFallback ? UiIdentityPresentation.UnknownNumber : string.Empty;

            var scheme = descriptor.SelectScheme(Scheme == TopiaForgeScheme.Hud, theme.HighContrast);
            var surface = scheme.GetPair(UiPaintRole.Surface);
            fill.color = ToColor(surface.Fill);
            shadow.color = theme.Shadow;
            edge.color = theme.BoundaryOn(backdrop);
            var ink = ToColor(surface.On);
            swatch.Paint(Identity, ink, theme.HighContrast);
            nameText.color = numberText.color = selfText.color = ink;
            ApplyTypography(numberText, theme, scale);
            ApplyTypography(nameText, theme, scale);
            ApplyTypography(selfText, theme, scale);
            ApplyTypography(stateText, theme, scale);
            PaintState();
            RefreshMetrics();
            return true;
        }

        private void PaintState()
        {
            if (stateText.text.Length == 0)
            {
                StateGlyph = null;
                stateIcon.sprite = null;
                return;
            }

            var (glyph, tone) = UiIdentityPresentation.StateAppearance(TalkState);
            StateGlyph = glyph;
            stateIcon.sprite = TopiaForgeSprites.Glyph(glyph);
            var theme = paintedTheme!;
            var scheme = (theme.Descriptor ?? UiThemePackParser.Default).SelectScheme(Scheme == TopiaForgeScheme.Hud, theme.HighContrast);
            stateIcon.color = stateText.color = muteStroke.color = ToColor(scheme.ResolveForeground(tone, UiPaintRole.Surface));
            muteBackground.color = fill.color;
        }

        private TopiaForgeRoundedImage Plate(string name)
        {
            var image = Graphic<TopiaForgeRoundedImage>(name);
            TopiaForgeAnchors.Stretch(image.rectTransform);
            return image;
        }

        private T Graphic<T>(string name) where T : Graphic
        {
            var graphic = CreateChildGameObject(name).AddComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }

        private Image Strike(string name)
        {
            var strike = Graphic<Image>(name);
            var rect = strike.rectTransform;
            rect.SetParent(stateIcon.rectTransform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
            return strike;
        }

        private TextMeshProUGUI CreateLabel(string name)
        {
            var label = TopiaForgeTmp.Create(CreateChildGameObject(name));
            label.text = string.Empty;
            label.raycastTarget = false;
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.alignment = TextAlignmentOptions.Left;
            return label;
        }

        private static void ApplyTypography(TMP_Text label, TopiaForgeResolvedTheme theme, float scale)
        {
            label.fontSize = TopiaForgeTokens.LabelSize * (Math.Max(1f, scale) / scale);
            if (TopiaForgeFonts.For(TopiaForgeTextStyle.Label) is { } fallback) label.font = fallback;
            label.fontStyle = TopiaForgeFonts.UseFauxBold ? FontStyles.Bold : FontStyles.Normal;
            // The name is literal across theme changes, including styles authored with uppercase enabled.
            TopiaForgeTypography.Apply(label, theme, TopiaForgeTextStyle.Label, scale);
        }

        private static Color ToColor(UiThemeColor color) => new Color32(color.R, color.G, color.B, 255);
    }
}
