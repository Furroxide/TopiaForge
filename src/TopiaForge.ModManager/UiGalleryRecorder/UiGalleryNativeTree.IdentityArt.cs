using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        private bool CaptureIdentitySwatch(UiIdentitySwatch node, RectTransform native, string path, UiThemeColor? backdrop)
        {
            if (native.Find("Standalone identity") is not RectTransform widget ||
                widget.Find("Identity swatch") is not RectTransform swatch) return false;
            var fill = ChildGraphic<TopiaForgeRoundedImage>(swatch, "Identity fill");
            var pattern = ChildGraphic<TopiaForgeIdentityPatternGraphic>(swatch, "Identity pattern");
            var edge = ChildGraphic<TopiaForgeRoundedImage>(swatch, "Identity edge");
            var badge = ChildGraphic<TopiaForgeRoundedImage>(widget, "Identity number badge");
            var number = ChildGraphic<TMP_Text>(badge?.rectTransform, "Identity number");
            var identity = UiIdentityPresentation.Resolve(node.Identity, Descriptor);
            var fallback = !identity.HasValue;
            var text = UiIdentityPresentation.StandaloneNumber(identity);
            if (!MatchesLiteralLabel(number, text)) return false;

            var expectedPattern = identity?.Pattern ?? UiIdentityPattern.Solid;
            var box = Bounds(widget);
            var size = UiIdentityPresentation.StandaloneSwatchSize * VerticalScale(widget);
            var patternPresent = Painted(pattern) && pattern!.Pattern == expectedPattern;
            var badgePresent = Painted(badge) && ClipContains(box, Bounds(badge!.rectTransform));
            var numberPresent = badgePresent && Painted(number) && number!.font != null &&
                ClipContains(Bounds(badge!.rectTransform), Bounds(number.rectTransform));
            var flags = CueFlags(UiCaptureNodeFlags.RequiresLabel, required: true, observed: numberPresent);
            if (Mathf.Abs(box.Width - size) > 1f || Mathf.Abs(box.Height - size) > 1f ||
                !patternPresent || !Painted(fill) || !Painted(edge) || !badgePresent)
                flags |= UiCaptureNodeFlags.InvalidLayout;

            var backing = native.Find("Identity backing")?.GetComponent<Graphic>();
            var behind = Over(backing, backdrop);
            var semantic = UiIdentityPresentation.StandaloneLabel(identity, text);
            var start = observations.Count;
            Add(path, node.Id, nameof(UiIdentitySwatch), widget,
                new UiCaptureNodeContent(string.Empty, semantic, 0f, 0f, flags, identity: node.Identity.Id,
                    identityNumber: numberPresent ? identity?.Number : null,
                    identityPattern: patternPresent ? UiIdentityPresentation.PatternName(identity) : null),
                default, localFallback: fallback);
            if (Painted(fill)) CaptureSwatch(path, swatch, fill!, pattern, behind, fallback);
            if (badgePresent)
            {
                var badgeFill = Over(badge, Over(fill, behind));
                Add(path + "/badge", null, "IdentityNumberBadge", badge!.rectTransform, ArtDecoration,
                    new UiCaptureNodePaint(null, badgeFill, badge.ResolvedCornerRadius * VerticalScale(badge.rectTransform)),
                    localFallback: fallback);
                if (!Text(path + "/number", null, "IdentityNumber", number, text, UiTextStyle.Label, badgeFill,
                    UiCaptureNodeFlags.RequiresLabel, localFallback: fallback, semanticLabel: semantic)) return false;
            }
            RegisterGroup(start);
            return true;
        }

        private bool CaptureIdentityImage(UiImage image, RectTransform frame, Image sprite, string path, UiThemeColor? backdrop,
            bool cover)
        {
            var identity = UiIdentityPresentation.Resolve(image.IdentityTint, Descriptor);
            var isFallback = !identity.HasValue;
            var number = identity?.Number.ToString(CultureInfo.InvariantCulture) ?? UiIdentityPresentation.UnknownNumber;
            var badge = ChildGraphic<TopiaForgeRoundedImage>(frame, "Identity image badge");
            var label = ChildGraphic<TMP_Text>(badge?.rectTransform, "Identity image number");
            if (!MatchesLiteralLabel(label, number)) return false;
            var bounds = Bounds(frame);
            var pixels = VerticalScale(frame);
            var readableScale = pixels * Mathf.Max(1f, Accessibility.UiScale) / Accessibility.UiScale;
            var minEdge = UiImageFrame.MinimumIdentityDimension * pixels;
            var badgePainted = Painted(badge);
            var badgeBounds = badgePainted ? Bounds(badge!.rectTransform) : default;
            var numberPainted = Painted(label);
            var numberOutsideBadge = badgePainted && numberPainted && !ClipContains(badgeBounds, Bounds(label!.rectTransform));
            var hasNumber = badgePainted && numberPainted && !numberOutsideBadge && label!.font != null;
            var flags = image.Decorative
                ? UiCaptureNodeFlags.Decorative | (hasNumber ? 0 : UiCaptureNodeFlags.InvalidLayout)
                : CueFlags(UiCaptureNodeFlags.RequiresLabel, required: true, observed: hasNumber);
            var spritePainted = Painted(sprite);
            if (bounds.Width + .001f < minEdge || bounds.Height + .001f < minEdge ||
                badgePainted && !AtIdentityBadgePosition(bounds, badgeBounds, readableScale) || numberOutsideBadge ||
                !spritePainted && Clip(frame, bounds).HasVisibleArea)
                flags |= UiCaptureNodeFlags.InvalidLayout;
            Add(path, image.Id, nameof(UiImage), frame, new UiCaptureNodeContent(string.Empty, image.SemanticLabel, 0f, 0f,
                flags, identity: image.IdentityTint!.Id, identityNumber: hasNumber ? identity?.Number : null,
                identityPattern: hasNumber ? UiIdentityPresentation.PatternName(identity) : null), default, localFallback: isFallback);
            Add(path + "/sprite", null, "ImageSprite", sprite.rectTransform,
                ArtDecoration, ArtPaint(sprite, backdrop), visible: spritePainted,
                localFallback: isFallback, authoredFrame: cover ? frame : null);
            if (cover)
                Add(path + "/source", null, "ImageSourceProjection", sprite.rectTransform, ArtDecoration, default, visible: false);
            if (!badgePainted) return true;

            var badgePath = path + "/badge";
            var fill = Over(badge, backdrop);
            Add(badgePath, null, "IdentityImageBadge", badge!.rectTransform, ArtDecoration,
                new UiCaptureNodePaint(null, fill, badge.ResolvedCornerRadius * VerticalScale(badge.rectTransform)),
                localFallback: isFallback);
            return ParticipantText(badgePath + "/number", "IdentityNumber", label, number, number, fill, isFallback);
        }

        private static bool AtIdentityBadgePosition(UiCaptureRect frame, UiCaptureRect observed, float readableScale)
        {
            const float rasterTolerance = 1f;
            var inset = UiIdentityPresentation.ImageBadge(frame.Width, frame.Height, readableScale);
            return Mathf.Abs(observed.X - frame.X - (float)inset.X) <= rasterTolerance &&
                Mathf.Abs(observed.Y - frame.Y - (float)inset.Y) <= rasterTolerance &&
                Mathf.Abs(observed.Width - (float)inset.Width) <= rasterTolerance &&
                Mathf.Abs(observed.Height - (float)inset.Height) <= rasterTolerance;
        }
    }
}
