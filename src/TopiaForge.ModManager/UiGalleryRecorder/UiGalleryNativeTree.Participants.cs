using System;
using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.Samples.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        private const string ParticipantEllipsis = "…";
        private const string ParticipantLocalSuffix = " (you)";
        private const float Opaque = .999f;

        internal static bool IsIdentityFixture(string id) =>
            id is "gallery-identity-palette" or "gallery-participants" or "gallery-identity-fallback" or "gallery-participant-pair";

        private void SelectParticipantRows(string fixtureId) =>
            identityFixture = participantReadout != null &&
                (IsIdentityFixture(fixtureId) || fixtureId == ExampleLobbyLayout.SurfaceId);

        private bool CaptureParticipant(UiParticipant participant, RectTransform native, string path, UiThemeColor? backdrop)
        {
            if (participantReadout == null || native.name != "Participant" ||
                ChildGraphic<TopiaForgeRoundedImage>(native, "Participant fill") is not { } plate) return false;
            var readout = participantReadout(participant);
            if (readout.Name == participant.Participant) return false;
            var word = readout.State == UiParticipantTalkState.Unknown ? readout.Name : readout.StateLabel ?? string.Empty;
            var name = participant.Style == UiParticipantStyle.Compact || readout.State == UiParticipantTalkState.Unknown
                ? string.Empty : readout.Name;
            var local = name.Length != 0 && participant.Style == UiParticipantStyle.Chip &&
                readout.DisplayName.Length - name.Length == ParticipantLocalSuffix.Length &&
                readout.DisplayName.StartsWith(name, StringComparison.Ordinal) &&
                readout.DisplayName.EndsWith(ParticipantLocalSuffix, StringComparison.Ordinal);
            var self = local ? "(you)" : string.Empty;
            var nameLabel = ChildGraphic<TMP_Text>(native, "Participant name");
            var selfLabel = ChildGraphic<TMP_Text>(native, "Participant self");
            var stateLabel = ChildGraphic<TMP_Text>(native, "Participant state");
            if (!ReadParticipantName(nameLabel, name, out var shownName) ||
                !MatchesLiteralLabel(selfLabel, self) || self.Length != 0 && !Painted(selfLabel) ||
                !MatchesLiteralLabel(stateLabel, word)) return false;

            var identity = UiIdentityPresentation.Resolve(participant.Identity, Descriptor);
            var identityFallback = participant.Identity != null && !identity.HasValue;
            var number = identity?.Number.ToString(CultureInfo.InvariantCulture) ??
                (identityFallback ? UiIdentityPresentation.UnknownNumber : string.Empty);
            var numberLabel = ChildGraphic<TMP_Text>(native, "Identity number");
            if (!MatchesLiteralLabel(numberLabel, number)) return false;
            var swatch = native.Find("Identity swatch") as RectTransform;
            if (participant.Identity == null && swatch?.gameObject.activeInHierarchy == true) return false;

            var fill = Over(plate, backdrop);
            var glyph = ChildGraphic<Image>(native, "Participant state glyph");
            var slash = ChildGraphic<Image>(glyph?.rectTransform, "Participant mute stroke");
            var clearance = ChildGraphic<Image>(glyph?.rectTransform, "Participant mute clearance");
            var crossed = readout.State == UiParticipantTalkState.MutedByYou;
            var (expectedGlyph, _) = UiIdentityPresentation.StateAppearance(readout.State);
            if (word.Length == 0 && (Painted(glyph) || Painted(slash))) return false;
            var stateCue = word.Length != 0 && Painted(stateLabel) && Painted(glyph) &&
                glyph!.sprite == TopiaForgeSprites.Glyph(expectedGlyph) &&
                (crossed ? Painted(slash) && Painted(clearance) &&
                    Mathf.Approximately(slash!.rectTransform.localRotation.eulerAngles.z, 45f) : !Painted(slash));

            var swatchFill = ChildGraphic<TopiaForgeRoundedImage>(swatch, "Identity fill");
            var pattern = ChildGraphic<TopiaForgeIdentityPatternGraphic>(swatch, "Identity pattern");
            var numberPainted = number.Length != 0 && Painted(numberLabel);
            var swatchPainted = Painted(swatchFill);
            var patternPainted = pattern != null && (pattern.Pattern == UiIdentityPattern.Solid || Painted(pattern));
            var expectedPattern = identity?.Pattern ?? UiIdentityPattern.Solid;
            var numberOverSwatch = numberPainted && swatchPainted && Bounds(numberLabel!.rectTransform).Overlaps(Bounds(swatchFill!.rectTransform));
            var identityCue = numberPainted && swatchPainted && !numberOverSwatch && patternPainted && pattern!.Pattern == expectedPattern;

            var flags = CueFlags(UiCaptureNodeFlags.RequiresLabel, word.Length != 0 || number.Length != 0,
                (word.Length == 0 || stateCue) && (number.Length == 0 || identityCue));
            if (numberOverSwatch) flags |= UiCaptureNodeFlags.InvalidLayout;
            var content = new UiCaptureNodeContent(string.Empty, readout.DisplayName, 0f, 0f, flags,
                state: readout.State.ToString(), stateText: Painted(stateLabel) ? word : null, identity: participant.Identity?.Id,
                identityNumber: numberPainted ? identity?.Number : null,
                identityPattern: identity.HasValue && patternPainted ? UiThemePackParser.IdentityPatternName(pattern!.Pattern) : null);
            var decoration = Decoration(native, plate, "Participant boundary", "Participant shadow");
            Add(path, participant.Id, nameof(UiParticipant), plate.rectTransform, content,
                new UiCaptureNodePaint(null, fill, decoration.CornerRadius, decoration.BorderWidth, decoration.ShadowX, decoration.ShadowY),
                localFallback: identityFallback);
            if (ChildGraphic<TopiaForgeRoundedImage>(native, "Participant boundary") is { isActiveAndEnabled: true } edge)
                Add(path + "/edge", null, "ParticipantBoundary", edge.rectTransform, backdrop.HasValue ? ArtEdge : ArtDecoration,
                    ArtPaint(edge, backdrop), localFallback: identityFallback);
            if (swatchPainted) CaptureSwatch(path, swatch!, swatchFill!, pattern, fill, identityFallback);
            if (stateCue)
            {
                var glyphName = crossed ? "CrossedVolume" : expectedGlyph.ToString();
                Add(path + "/state-glyph:" + glyphName, null, "ParticipantStateGlyph", glyph!.rectTransform,
                    State(UiCaptureNodeFlags.SemanticMark, glyphName), ArtPaint(glyph, fill));
                if (crossed)
                    Add(path + "/state-glyph:" + glyphName + "/stroke", null, "ParticipantMuteStroke",
                        slash!.rectTransform, ArtMark, ArtPaint(slash, Over(clearance, fill)));
            }

            return ParticipantText(path + "/number", "IdentityNumber", numberLabel, number, number, fill, identityFallback) &&
                ParticipantText(path + "/name", "ParticipantName", nameLabel, shownName, name, fill, identityFallback) &&
                ParticipantText(path + "/self", "ParticipantSelf", selfLabel, self, self, fill, identityFallback) &&
                ParticipantText(path + "/state", "ParticipantState", stateLabel, word, word, fill, identityFallback);
        }

        private void CaptureSwatch(string path, RectTransform swatch, TopiaForgeRoundedImage plate,
            TopiaForgeIdentityPatternGraphic? pattern, UiThemeColor? backdrop, bool identityFallback)
        {
            var box = path + "/swatch";
            var fill = Over(plate, backdrop);
            var edge = ChildGraphic<TopiaForgeRoundedImage>(swatch, "Identity edge");
            var edgePainted = Painted(edge);
            var validEdge = edgePainted && edge!.ResolvedBorderWidth == UiIdentityPresentation.SwatchEdge(Accessibility.HighContrast);
            var swatchFlags = UiCaptureNodeFlags.Decorative | (validEdge ? 0 : UiCaptureNodeFlags.InvalidLayout);
            Add(box, null, "IdentitySwatch", plate.rectTransform, State(swatchFlags),
                new UiCaptureNodePaint(null, fill, plate.ResolvedCornerRadius * VerticalScale(plate.rectTransform)),
                localFallback: identityFallback);
            if (pattern != null && pattern.Pattern != UiIdentityPattern.Solid && Painted(pattern))
                Add(box + "/pattern", null, "IdentityPattern", pattern.rectTransform, ArtMark,
                    ArtPaint(pattern, fill), localFallback: identityFallback);
            if (!edgePainted) return;
            Add(box + "/edge", null, "IdentityBoundary", edge!.rectTransform, ArtEdge,
                ArtPaint(edge, backdrop), localFallback: identityFallback);
        }

        private bool ParticipantText(string path, string kind, TMP_Text? label, string text, string semantic,
            UiThemeColor? fill, bool isFallback) =>
            text.Length == 0 || label is not { isActiveAndEnabled: true } ||
            Text(path, null, kind, label, text, UiTextStyle.Label, fill, UiCaptureNodeFlags.RequiresLabel,
                localFallback: isFallback, semanticLabel: semantic);

        private static bool ReadParticipantName(TMP_Text? label, string expected, out string shown)
        {
            shown = string.Empty;
            if (expected.Length == 0) return label is not { isActiveAndEnabled: true };
            if (label is not { isActiveAndEnabled: true } || !IsLiteralLabel(label)) return false;
            if (label.text == expected)
            {
                shown = expected;
                return true;
            }
            if (!label.text.EndsWith(ParticipantEllipsis, StringComparison.Ordinal)) return false;
            var prefix = label.text.AsSpan(0, label.text.Length - ParticipantEllipsis.Length);
            if (prefix.Length >= expected.Length || !expected.AsSpan(0, prefix.Length).SequenceEqual(prefix) ||
                Array.BinarySearch(StringInfo.ParseCombiningCharacters(expected), prefix.Length) < 0) return false;
            shown = label.text;
            return true;
        }

        private bool Painted(Graphic? graphic)
        {
            if (graphic is not { isActiveAndEnabled: true } || graphic.canvasRenderer.cull || EffectiveColor(graphic).a < Opaque)
                return false;
            var bounds = Bounds(graphic.rectTransform);
            return Clip(graphic.rectTransform, bounds).HasVisibleArea;
        }

        private static bool IsLiteralLabel(TMP_Text label) =>
            !label.richText && !label.parseCtrlCharacters && (label.fontStyle & FontStyles.UpperCase) == 0;

        private static bool MatchesLiteralLabel(TMP_Text? label, string value) =>
            label is not { isActiveAndEnabled: true } || value.Length != 0 && label.text == value && IsLiteralLabel(label);

        private static T? ChildGraphic<T>(RectTransform? parent, string name) where T : Graphic =>
            parent?.Find(name)?.GetComponent<T>();

        private static UiCaptureNodeFlags CueFlags(UiCaptureNodeFlags flags, bool required, bool observed) =>
            required ? flags | UiCaptureNodeFlags.RequiresNonColorCue | (observed ? UiCaptureNodeFlags.HasNonColorCue : 0) : flags;
    }
}
