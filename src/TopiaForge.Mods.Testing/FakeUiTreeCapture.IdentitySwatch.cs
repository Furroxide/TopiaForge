namespace TopiaForge.Mods.Testing
{
    internal sealed partial class FakeUiTreeCapture
    {
        private void PaintIdentitySwatch(UiIdentitySwatch node, string path, UiCaptureRect bounds, UiCaptureRect clip)
        {
            var size = UiIdentityPresentation.StandaloneSwatchSize * layoutScale;
            var box = new UiCaptureRect(bounds.X, bounds.Y, size, size);
            var identity = UiIdentityPresentation.Resolve(node.Identity, theme.Descriptor);
            var fallback = !identity.HasValue;
            var number = UiIdentityPresentation.StandaloneNumber(identity);
            var semantic = UiIdentityPresentation.StandaloneLabel(identity, number);
            var flags = ArtFlags(false) | UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue;
            Add(path, node.Id, nameof(UiIdentitySwatch), box, clip,
                new UiCaptureNodeContent(string.Empty, semantic, 0f, 0f, flags, identity: node.Identity.Id,
                    identityNumber: identity?.Number, identityPattern: UiIdentityPresentation.PatternName(identity)),
                default, usedFallback: fallback);

            var behind = scheme.GetPair(backdrop).Fill;
            PaintParticipantSwatch(path, box, clip, identity, new UiThemePair(behind, scheme.ResolveBoundary(backdrop)), fallback);
            var area = UiIdentityPresentation.StandaloneNumberBadge(readableScale / layoutScale);
            var badge = new UiCaptureRect(box.X + (float)area.X * layoutScale, box.Y + (float)area.Y * layoutScale,
                (float)area.Width * layoutScale, (float)area.Height * layoutScale);
            var pair = scheme.GetPair(UiPaintRole.Surface);
            var radius = UiIdentityPresentation.SwatchRadius * layoutScale;
            Add(path + "/badge", null, "IdentityNumberBadge", badge, clip, DecorativeArt,
                new UiCaptureNodePaint(null, pair.Fill, radius), usedFallback: fallback);
            var fontSize = UiThemePackParser.Default.GetText(UiTextStyle.Label).ReferenceSize * readableScale;
            Add(path + "/number", null, "IdentityNumber", badge, clip,
                new UiCaptureNodeContent(number, semantic, fontSize, fontSize, ArtFlags(false)),
                new UiCaptureNodePaint(pair.On, pair.Fill), usedFallback: fallback);
        }
    }
}
