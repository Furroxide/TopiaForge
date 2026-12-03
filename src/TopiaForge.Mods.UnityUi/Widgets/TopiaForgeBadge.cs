using TMPro;
using UnityEngine;
using UImage = UnityEngine.UI.Image;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>
    /// Status chip (ENABLED / RESTART / LOADED...). On Paper a chip-radius wash of its tone with
    /// a matching ring, on the HUD solid in its tone, with a label that reads on it in every tone;
    /// Set() dirty-checks both text and tone.
    /// </summary>
    public sealed partial class TopiaForgeBadge : TopiaForgeWidget, ITopiaForgeThemeAware
    {
        private readonly TopiaForgeRoundedImage fill;
        private readonly TopiaForgeRoundedImage ring;
        private readonly TextMeshProUGUI label;
        private string lastText;
        private TopiaForgeTone tone;
        private bool useLabelRole;

        internal TopiaForgeBadge(TopiaForgeContainer parent, string text, TopiaForgeTone initialTone)
            : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Badge"))
        {
            tone = initialTone;
            fill = Go.AddComponent<TopiaForgeRoundedImage>();
            fill.sprite = TopiaForgeSprites.Fill(TopiaForgeRadius.Chip);
            fill.type = UImage.Type.Sliced;
            fill.raycastTarget = false;

            var ringGo = new GameObject("Ring", typeof(RectTransform));
            ringGo.transform.SetParent(Go.transform, false);
            ring = ringGo.AddComponent<TopiaForgeRoundedImage>();
            ring.sprite = TopiaForgeSprites.Ring(TopiaForgeRadius.Chip, TopiaForgeTokens.BorderStandard);
            ring.type = UImage.Type.Sliced;
            ring.raycastTarget = false;
            TopiaForgeAnchors.Stretch((RectTransform)ringGo.transform);

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(Go.transform, false);
            label = TopiaForgeTmp.Create(labelGo);
            label.fontSize = TopiaForgeTokens.CaptionSize;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            var font = TopiaForgeFonts.For(TopiaForgeTextStyle.Label);
            if (font != null)
            {
                label.font = font;
            }

            if (TopiaForgeFonts.UseFauxBold)
            {
                label.fontStyle = FontStyles.Bold;
            }

            lastText = text;
            label.text = text;
            TopiaForgeAnchors.Stretch((RectTransform)labelGo.transform, 8f, 2f, 8f, 2f);

            this.FixedHeight(22f);
            FitWidth();
            ApplyTheme(Theme);
        }

        /// <summary>
        /// Shows the badge text exactly as given: rich-text tags and escape sequences are not
        /// interpreted, so player-supplied text cannot restyle the badge or the row around it.
        /// </summary>
        public TopiaForgeBadge PlainText()
        {
            label.richText = false;
            label.parseCtrlCharacters = false;
            FitWidth();
            return this;
        }

        internal void UseLabelRole()
        {
            useLabelRole = true;
            ApplyTheme(Theme);
        }

        /// <summary>Dirty-checked text + tone update.</summary>
        public void Set(string text, TopiaForgeTone value)
        {
            var changed = false;
            if (!string.Equals(lastText, text, System.StringComparison.Ordinal))
            {
                lastText = text;
                if (!declarativeRow)
                {
                    label.text = text;
                    if (!useLabelRole) FitWidth();
                }
                changed = true;
            }

            if (value != tone)
            {
                tone = value;
                changed = true;
            }

            if (changed)
            {
                ApplyTheme(Theme);
            }
        }

        /// <summary>Applies the resolved theme to this UI element.</summary>
        public void ApplyTheme(TopiaForgeResolvedTheme theme)
        {
            if (declarativeRow)
            {
                ApplyDeclarativeRowTheme(theme);
                return;
            }

            if (useLabelRole)
            {
                TopiaForgeTypography.Apply(label, theme, TopiaForgeTextStyle.Label, Host.EffectiveUiScale);
                FitWidth();
            }
            theme.ChipColors(tone, overPicture: false, out var background, out var outline, out var text);
            fill.color = background;
            ring.color = outline;
            label.color = text;
        }

        private void FitWidth()
        {
            var preferred = label.GetPreferredValues(lastText);
            var width = preferred.x + 18f;
            if (useLabelRole) this.FixedHeight(Mathf.Max(22f, preferred.y + 4f));
            var layout = EnsureLayoutElement();
            layout.minWidth = width;
            layout.preferredWidth = width;
        }
    }
}
