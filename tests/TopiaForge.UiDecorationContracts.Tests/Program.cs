using System.Runtime.CompilerServices;
using System.Text;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests;

internal static partial class Program
{
    private const string Artwork = """
        {"id":"panel","bundlePath":"ui/art/decorations.bundle","assetName":"panel","licensePath":"LICENSES/ui-decorations-cc0.txt",
         "pixelWidth":24,"pixelHeight":24,"isMask":true,"slice":{"left":4,"top":4,"right":4,"bottom":4}}
        """;
    private const string Band = """
        {"id":"band.diagonal","bundlePath":"ui/art/decorations.bundle","assetName":"band-diagonal","licensePath":"LICENSES/ui-decorations-cc0.txt",
         "pixelWidth":24,"pixelHeight":12,"isMask":true}
        """;
    private const string Dot = """
        {"id":"background.dots","bundlePath":"ui/art/decorations.bundle","assetName":"dots","licensePath":"LICENSES/ui-decorations-cc0.txt",
         "pixelWidth":16,"pixelHeight":16,"isMask":true}
        """;
    private const string FramedCard = """
        {"id":"frame","target":"card","radius":"small","decoration":{"mode":"frame","image":"panel"}}
        """;
    private const string FramedBadge = """
        {"id":"badge","target":"badge","radius":"none","border":"none","tilt":-15,"decoration":{"mode":"frame","image":"panel"}}
        """;
    private const string BandedCard = """
        {"id":"band","target":"card","radius":"small","decoration":{"mode":"band","image":"band.diagonal","edge":"top","thickness":10.5,"tone":"warning"}}
        """;
    private const string DottedCard = """
        {"id":"dots","target":"card","radius":"small","decoration":{"mode":"background","image":"background.dots"}}
        """;

    private static int Main(string[] args)
    {
        var seal = args.Length == 3 && args[0] == "--seal" ? (Art: args[1], Sound: args[2]) : default;
        (string Name, Action Run)[] tests =
        [
            (nameof(PreservesLegacyDigests), PreservesLegacyDigests),
            (nameof(ReadsStrictModesAndTargets), ReadsStrictModesAndTargets),
            (nameof(AuthenticatesEveryAuthoredField), AuthenticatesEveryAuthoredField),
            (nameof(AppliesApprovedPaddingAndHighContrast), AppliesApprovedPaddingAndHighContrast),
            (nameof(BoxArtworkFitsMeasuredBounds), BoxArtworkFitsMeasuredBounds),
            (nameof(RejectsTiltedInputAndUsesRotatedProtection), RejectsTiltedInputAndUsesRotatedProtection),
            (nameof(RejectsDecoratedContrast), RejectsDecoratedContrast),
            (nameof(ResolvesWithNoSettledAllocation), ResolvesWithNoSettledAllocation),
        ];
        var failures = 0;
        foreach (var (name, run) in tests)
            failures += Run(name, run);
        if (seal.Art != null)
            failures += Run(nameof(AdmitsSealedMixedPackage), () => AdmitsSealedMixedPackage(seal.Art, seal.Sound!));
        return failures == 0 ? 0 : 1;
    }

    private static int Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAIL " + name + ": " + error.Message);
            return 1;
        }
    }

    private static void PreservesLegacyDigests()
    {
        var stock = Convert.ToHexString(UiThemePackParser.Default.Digest.Span);
        Check(stock == "4602CE2902CF9C95898AEA57EDFD9E9293DD563941CBF191240C299393D89E3A");
        Console.WriteLine("Current stock descriptor " + stock);
        foreach (var (fixture, expected) in new[]
        {
            (DecorationDigestFixtures.Legacy, "1B351D8936AB75DE91A9CE14C8FEAC8DE12E8188AEA701CC51451F3CD3FB4734"),
            (DecorationDigestFixtures.OldImage, "91D1FFDF3E72C8B64433576D69F858BAC03A2CC381A25B08348B1D55294C64FB"),
            (DecorationDigestFixtures.Identities, "8A1E311ABDED08BB194ECCF5897DED32621149E4B4848319999B66B11CD55AF3"),
            (DecorationDigestFixtures.Sound, "9D6DD428C47A7F28C2EBDBB929C6D1622DBE6E865E857F487F7A03286121CA25"),
        })
        {
            var descriptor = Parse(fixture);
            var digest = Digest(descriptor);
            Check(digest == expected, "Legacy digest changed for " + descriptor.Id);
            Console.WriteLine("Current " + descriptor.Id + " descriptor " + digest);
        }
    }

    private static void ReadsStrictModesAndTargets()
    {
        var theme = Parse(Theme($"{FramedCard},{FramedBadge},{BandedCard},{DottedCard}"));
        Check(theme.MinimumWireVersion == 5);
        var band = theme.Styles["band"].Decoration!;
        Check(band.Mode == UiThemeDecorationMode.Band && band.Edge == UiThemeDecorationEdge.Top && band.Thickness == 10.5f &&
            band.Tone == UiTone.Warning && band.Image.Id == "band.diagonal");
        Check(theme.Styles["dots"].Decoration!.Opacity == 0.08f && theme.Styles["badge"].TiltDegrees == -15f);
        Check(theme.Styles["frame"].Decoration!.Image.Slice!.Value.Equals(new UiThemeSlice(4, 4, 4, 4)));

        Reject(Theme(BandedCard.Replace("10.5", "24.001")), "thickness");
        Reject(Theme(BandedCard.Replace("10.5", "3.999")), "thickness");
        Reject(Theme(BandedCard.Replace("\"edge\":\"top\",", "")), "edge");
        Reject(Theme(BandedCard.Replace("\"tone\":\"warning\"", "\"opacity\":0.1")), "opacity");
        Reject(Theme(BandedCard.Replace("\"target\":\"card\"", "\"target\":\"badge\"")), "mode");
        Reject(Theme(FramedCard.Replace("\"target\":\"card\"", "\"target\":\"pips\"")), "mode");
        Reject(Theme(FramedCard.Replace("\"image\":\"panel\"", "\"image\":\"band.diagonal\"")), "slice");
        Reject(Theme(FramedCard.Replace("\"image\":\"panel\"", "\"image\":\"foreign\"")), "this pack");
        Reject(Theme(DottedCard, images: Artwork + "," + Dot.Replace("true", "false")), "Alpha8");
        Reject(Theme(BandedCard, images: Artwork + "," + Band.Replace("true", "false")), "tone");
        Reject(Theme(FramedBadge.Replace("-15", "-15.001")), "tilt");
        Reject(Theme(FramedCard, images: Artwork.Replace("\"left\":4", "\"left\":20")), "positive sprite interior");
        Reject(Theme(FramedCard, images: Artwork.Replace("\"top\":4", "\"top\":4.5")), "top");
        Check(Parse(Theme(FramedCard.Replace("\"target\":\"card\"", "\"target\":\"box\"")))
            .Styles["frame"].Decoration!.Mode == UiThemeDecorationMode.Frame);
        Check(Parse(Theme(FramedCard, images: Artwork.Replace("true", "false"))).Images[0].IsMask == false);
        Check(Parse(Theme(DottedCard.Replace("\"background.dots\"}", "\"background.dots\",\"opacity\":0.15}")))
            .Styles["dots"].Decoration!.Opacity == 0.15f);
        var zeroTilt = Parse(DecorationDigestFixtures.Legacy.Replace("\"radius\":\"small\"", "\"radius\":\"small\",\"tilt\":0"));
        Check(zeroTilt.MinimumWireVersion == 5 && zeroTilt.Styles["old.card"].Tilt == 0f);
        Check(Digest(zeroTilt) != Digest(Parse(DecorationDigestFixtures.Legacy)));
    }

    private static void AuthenticatesEveryAuthoredField()
    {
        var styles = $"{FramedCard},{FramedBadge},{BandedCard},{DottedCard}";
        var baseline = Digest(Parse(Theme(styles)));
        var reorder = Digest(Parse(Theme($"{DottedCard},{BandedCard},{FramedBadge},{FramedCard}",
            images: $"{Dot},{Band},{Artwork}")));
        Check(baseline == reorder);
        foreach (var changed in new[]
        {
            Theme(styles.Replace("\"edge\":\"top\"", "\"edge\":\"left\"")),
            Theme(styles.Replace("10.5", "10.25")),
            Theme(styles.Replace("\"tone\":\"warning\"", "\"tone\":\"danger\"")),
            Theme(styles.Replace("-15", "-14")),
            Theme(styles.Replace("\"background.dots\"}", "\"background.dots\",\"opacity\":0.02}")),
            Theme(styles.Replace("\"mode\":\"background\",\"image\":\"background.dots\"", "\"mode\":\"frame\",\"image\":\"panel\"")),
            Theme(styles.Replace("\"mode\":\"background\",\"image\":\"background.dots\"", "\"mode\":\"background\",\"image\":\"band.diagonal\"")),
            Theme(styles, images: $"{Artwork.Replace("\"top\":4", "\"top\":5")},{Band},{Dot}"),
        })
            Check(Digest(Parse(changed)) != baseline, changed);
        var explicitDefault = Theme(styles.Replace("\"background.dots\"}", "\"background.dots\",\"opacity\":0.08}"));
        Check(Digest(Parse(explicitDefault)) == baseline);
    }

    private static void AppliesApprovedPaddingAndHighContrast()
    {
        var theme = Parse(Theme($"{FramedCard},{FramedBadge},{BandedCard},{DottedCard}"));
        var limits = UiLayoutConstraints.Loose(200, 200);
        var card = new UiCard(new UiText("Band"), style: new UiStyleRef("band"), padding: new UiInsets(UiSpace.Sm));
        var normal = Arrange(card, limits, theme);
        var high = Arrange(card, limits, theme, highContrast: true);
        Check(normal.Placements[0].Artwork?.Mode == UiThemeDecorationMode.Band && normal.Placements[1].Bounds.Y == 18.5);
        Check(high.Placements[0].Artwork == null && high.Placements[1].Bounds.Y == 8d);
        Check(normal.Size.Height == high.Size.Height + 10.5d && normal.Size.Width == high.Size.Width);
        foreach (var (edge, x, y, width, height) in new[]
        {
            ("left", 18.5d, 8d, 66.5d, 36d),
            ("right", 8d, 8d, 66.5d, 36d),
            ("bottom", 8d, 8d, 56d, 46.5d),
        })
        {
            var themed = Parse(Theme(BandedCard.Replace("\"top\"", "\"" + edge + "\"")));
            var arranged = Arrange(card, limits, themed);
            Check(arranged.Placements[1].Bounds.X == x && arranged.Placements[1].Bounds.Y == y &&
                arranged.Size.Width == width && arranged.Size.Height == height, "Band padding stays on the " + edge + " edge.");
        }
        var fallback = UiLayoutEngine.Arrange(card, limits, Measure, decorations:
            new UiDecorationLayoutContext(UiThemePackParser.Default, theme, hud: true));
        Check(fallback.Placements[0].Artwork == null && fallback.Placements[1].Bounds.Y == 8d);

        var bad = new UiCard(new UiText("Too near"), style: new UiStyleRef("frame"), padding: default(UiInsets));
        LayoutReject(() => Arrange(bad, limits, theme), UiLayoutFailure.InvalidLayout, "four borders");
        LayoutReject(() => Arrange(bad, limits, theme, highContrast: true), UiLayoutFailure.InvalidLayout, "four borders");
        var good = new UiCard(new UiText("Inset"), style: new UiStyleRef("frame"), padding: new UiInsets(UiSpace.Xs));
        Check(Arrange(good, limits, theme).Placements[1].Bounds.Y == 4d);

        var badge = new UiBadge("Frame", style: new UiStyleRef("badge"));
        var normalBadge = UiLayoutDecoration.Resolve(badge, theme, theme, new UiLayoutExtent(56, 28), false);
        var highBadge = UiLayoutDecoration.Resolve(badge, theme, theme, new UiLayoutExtent(56, 28), true);
        Check(normalBadge.Artwork != null && normalBadge.BorderWidth == 0d && normalBadge.TiltDegrees == -15f);
        Check(highBadge.Artwork == null && highBadge.BorderWidth == 3d && highBadge.TiltDegrees == 0f);
        Check(UiDecorationGeometry.FrameFits(new UiThemeSlice(4, 4, 4, 4), new UiLayoutOutsets(8, 8, 8, 8)));
    }

    private static void RejectsTiltedInputAndUsesRotatedProtection()
    {
        var tiltedCard = FramedCard.Replace("\"radius\":\"small\"", "\"radius\":\"small\",\"tilt\":14");
        var theme = Parse(Theme($"{FramedBadge},{tiltedCard}"));
        var limits = UiLayoutConstraints.Loose(200, 160);
        var cardWithButton = new UiCard(new UiColumn(new UiButton("go", "Go", () => { })), style: new UiStyleRef("frame"));
        var action = new UiStack([new UiPositioned(cardWithButton, 40, 34)], width: 200, height: 160);
        LayoutReject(() => Arrange(action, limits, theme), UiLayoutFailure.TiltedControl, "presentation-only");
        LayoutReject(() => Arrange(action, limits, theme, highContrast: true), UiLayoutFailure.TiltedControl, "presentation-only");
        var scroll = new UiCard(new UiScroll(new UiText("Log")), style: new UiStyleRef("frame"));
        LayoutReject(() => Arrange(scroll, limits, theme), UiLayoutFailure.TiltedControl, "presentation-only");

        var badge = new UiBadge("Tilt", style: new UiStyleRef("badge"));
        var onlyBadge = new UiStack([new UiPositioned(badge, 91, 40)], width: 200, height: 160);
        var placement = Arrange(onlyBadge, limits, theme).Placements.Single(item => ReferenceEquals(item.Node, badge));
        Check(placement.Bounds.X == 91d && placement.Bounds.Width == 50d && placement.PaintBounds.X < 90d);
        var protectedEarlier = new UiStack([new UiPositioned(new UiText("Caption"), 50, 42), new UiPositioned(badge, 91, 40)],
            width: 200, height: 160);
        LayoutReject(() => Arrange(protectedEarlier, limits, theme), UiLayoutFailure.OccludedContent, "protected group");
        Check(Arrange(protectedEarlier, limits, theme, highContrast: true).Placements
            .Single(item => ReferenceEquals(item.Node, badge)).PaintBounds.X == 91d);

        var labels = new UiRow(new[] { new UiText("One"), new UiText("Two") },
            new UiFlexLayout(spacing: UiSpace.None));
        var pair = new UiCard(labels, style: new UiStyleRef("frame"), padding: new UiInsets(UiSpace.Sm));
        var samePose = new UiStack([new UiPositioned(pair, 35, 40)], width: 200, height: 160);
        var siblings = Arrange(samePose, limits, theme).Placements.Where(item => item.Node is UiText).ToArray();
        Check(siblings.Length == 2 && siblings[0].PaintBounds.Intersects(siblings[1].PaintBounds),
            "Co-rotated sibling boxes may overlap while the actual text groups stay separate.");
    }

    private static void RejectsDecoratedContrast()
    {
        var weakHud = """
            ,"hud":{"colors":{"surface":{"fill":"#10141B","on":"#909090"}}}
            """;
        Check(Parse(Theme("", fields: weakHud)).Id == "decor");
        Reject(Theme(DottedCard, fields: weakHud), "plain and decorated fill");
        var theme = Parse(Theme(DottedCard));
        Check(Arrange(new UiCard(new UiText("Safe"), style: new UiStyleRef("dots")),
            UiLayoutConstraints.Loose(200, 200), theme).Placements.Count == 2);
        var danger = new UiCard(new UiText("Unsafe", tone: UiTone.Danger), style: new UiStyleRef("dots"));
        LayoutReject(() => Arrange(danger, UiLayoutConstraints.Loose(200, 200), theme),
            UiLayoutFailure.DecorationContrast, "plain and decorated fill");
        var nested = new UiCard(new UiCard(new UiText("Own opaque fill", tone: UiTone.Danger)), style: new UiStyleRef("dots"));
        Check(Arrange(nested, UiLayoutConstraints.Loose(240, 240), theme).Placements.Count == 3);

        var limits = UiLayoutConstraints.Loose(240, 240);
        var style = new UiStyleRef("dots");
        var thresholds = new UiThresholds(0.5d, 0.2d);
        var progress = UiProgress.WithThresholds(0.1f, string.Empty, thresholds, tone: UiTone.Neutral);
        Check(progress.DisplayLabel == "10%" && UiStatusPresentation.For(progress).Tone == UiTone.Danger);
        LayoutReject(() => Arrange(new UiCard(progress, style: style), limits, theme),
            UiLayoutFailure.DecorationContrast, "plain and decorated fill");
        var legacyUnlabelled = new UiProgress(0.1f, string.Empty, tone: UiTone.Danger);
        Check(Arrange(new UiCard(legacyUnlabelled, style: style), limits, theme).Placements.Count == 2);

        var countdown = UiCountdown.WithFormat(60d, string.Empty, UiCountdownFormat.MinutesSeconds,
            new UiThresholds(8d, 2d), tone: UiTone.Neutral);
        LayoutReject(() => Arrange(new UiCard(countdown, style: style), limits, theme),
            UiLayoutFailure.DecorationContrast, "plain and decorated fill");
        var warningOnly = UiCountdown.WithFormat(60d, string.Empty, UiCountdownFormat.MinutesSeconds,
            new UiThresholds(8d, -1d), tone: UiTone.Neutral);
        LayoutReject(() => Arrange(new UiCard(warningOnly, style: style), limits, theme),
            UiLayoutFailure.DecorationContrast, "plain and decorated fill");
        var unreachable = UiCountdown.WithFormat(60d, string.Empty, UiCountdownFormat.MinutesSeconds,
            new UiThresholds(-1d, -2d), tone: UiTone.Neutral);
        Check(Arrange(new UiCard(unreachable, style: style), limits, theme).Placements.Count == 2);

        var ghost = new UiButton("ghost", "Ghost", () => { }, style: UiButtonStyle.Ghost);
        LayoutReject(() => Arrange(new UiCard(ghost, style: style), limits, theme),
            UiLayoutFailure.DecorationContrast, "plain and decorated fill");
        var filled = new UiButton("filled", "Filled", () => { });
        Check(Arrange(new UiCard(filled, style: style), limits, theme).Placements.Count == 2);
        var slider = new UiSlider("value", "Slider", 0f, 1f, .5f, _ => { });
        LayoutReject(() => Arrange(new UiCard(slider, style: style), limits, theme),
            UiLayoutFailure.DecorationContrast, "plain and decorated fill");
    }

    private static void ResolvesWithNoSettledAllocation()
    {
        var theme = Parse(Theme($"{FramedBadge},{DottedCard}"));
        var badge = new UiBadge("Known", style: new UiStyleRef("badge"));
        var placement = new UiLayoutRect(21, 18, 50, 24);
        var size = new UiLayoutExtent(placement.Width, placement.Height);
        for (var index = 0; index < 512; index++) UiLayoutDecoration.Resolve(badge, theme, theme, size, false);
        var start = GC.GetAllocatedBytesForCurrentThread();
        var width = 0d;
        for (var index = 0; index < 4_096; index++)
        {
            var art = UiLayoutDecoration.Resolve(badge, theme, theme, size, highContrast: false);
            width += UiDecorationGeometry.RotatedBounds(placement, placement, art.TiltDegrees).Width;
        }
        var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(width > placement.Width * 4_096 && bytes == 0);
        Console.WriteLine("Settled decoration resolve and bounds 0 B / 4,096 calls");
    }

    private static string Theme(string styles, string? images = null, string fields = "") =>
        "{\"schema\":1,\"id\":\"decor\",\"images\":[" + (images ?? $"{Artwork},{Band},{Dot}") + "],\"styles\":[" + styles + "]" + fields + "}";

    private static UiThemeDescriptor Parse(string json)
    {
        var result = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(json));
        return result.Value ?? throw new InvalidOperationException(result.ErrorMessage);
    }

    private static string Digest(UiThemeDescriptor theme) => Convert.ToHexString(theme.Digest.Span);

    private static void Reject(string json, string diagnostic)
    {
        var result = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(json));
        Check(result.ErrorCode == ModErrorCode.InvalidArgument && result.ErrorMessage.Contains(diagnostic, StringComparison.OrdinalIgnoreCase),
            "Expected " + diagnostic + ". Got " + result.ErrorMessage);
    }

    private static UiLayoutResult Arrange(UiNode node, UiLayoutConstraints limits, UiThemeDescriptor theme, bool highContrast = false) =>
        UiLayoutEngine.Arrange(node, limits, Measure, highContrast: highContrast,
            decorations: new UiDecorationLayoutContext(theme, theme, hud: true));

    private static UiLayoutLeafMeasurement Measure(UiNode node, UiLayoutConstraints constraints, bool disabled) =>
        node is UiCard or UiBox ? new UiLayoutLeafMeasurement(default, UiLayoutPaintKind.Painter)
        : new UiLayoutLeafMeasurement(node is UiBadge ? new UiLayoutExtent(50, 24) : new UiLayoutExtent(40, 20), UiLayoutPaintKind.Protected);

    private static void LayoutReject(Action action, UiLayoutFailure failure, string detail)
    {
        try { action(); }
        catch (UiLayoutException error) when (error.Failure == failure && error.Message.Contains(detail, StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidOperationException("Expected layout to reject " + detail);
    }

    private static void Check(bool value, [CallerArgumentExpression(nameof(value))] string? expected = null)
    {
        if (!value) throw new InvalidOperationException(expected);
    }
}
