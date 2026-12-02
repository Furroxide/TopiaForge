namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryNativeIdentityTests
    {
        internal static void Run() => UiGalleryNativeStatusTests.CaptureNativeStatusChildren(identity: true);

        internal const string NativeCases = """
            using System;
            using System.IO;
            using System.Linq;
            using System.Reflection;
            using System.Text.Json;
            using TMPro;
            using TopiaForge.ModManager;
            using TopiaForge.Mods;
            using TopiaForge.Mods.Internal;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.Samples.Ui;
            using TopiaForge.TestSupport;
            using UnityEngine;
            using UnityEngine.UI;

            public static partial class NativeIdentityCases
            {
                private const string ParticipantKey = "opaque-test-roster-key";
                private const string PairFixture = "gallery-participant-pair";
                private static readonly UiThemeDescriptor Theme = UiThemePackParser.Default;
                private static readonly UiThemeColor PlateInk = new(243, 245, 249);
                private static readonly UiThemeColor PlateFill = new(20, 24, 30);
                private static readonly UiThemeColor SwatchFill = new(86, 180, 233);
                private static readonly UiThemeColor ActualMaskTint = new(6, 80, 110);

                public static void Run()
                {
                    Participant();
                    ViewerPair();
                    LobbyRows();
                    UnknownCompact();
                    IdentityMask();
                    StandaloneSwatch();
                    LegacyJson();
                    IdleRecorder();
                    Console.WriteLine("Native identity hierarchy passed for scoped readouts, paint, literal text, clipping, optional JSON, and settled capture.");
                }

                private static void LobbyRows()
                {
                    var row = new UiParticipant(ParticipantKey, null, UiParticipantStyle.Row, false, "lobby.participant.1");
                    var readout = new UiParticipantReadout("Fixture player", "Fixture player", true, UiParticipantTalkState.Idle, null);
                    foreach (var kind in new[] { UiSurfaceKind.Window, UiSurfaceKind.Overlay })
                    {
                        var stage = new Stage(row, kind);
                        var widget = Chip(stage.Node, "Participant", 62);
                        Text(widget, "Participant name", "Fixture player", 120, 76, 190, 28);
                        Check(stage.Read(ExampleLobbyLayout.SurfaceId, _ => readout, out var tree, out _) &&
                            tree!.Nodes.Single(node => node.Kind == nameof(UiParticipant)).SemanticLabel == "Fixture player",
                            "The native Example Lobby records its approved viewer-local participant rows through both shell paths.");
                        Check(!stage.Read("unrelated-fixture", _ => readout, out _, out _),
                            "Providing a viewer readout does not enable participant recording for unrelated fixtures.");
                    }
                }

                private static void Participant()
                {
                    const string name = "A\u0301 example name";
                    const string displayName = name + " (you)";
                    var participant = new UiParticipant(ParticipantKey, new UiIdentityRef("sky"), UiParticipantStyle.Chip, true, "fixture-chip");
                    var readout = new UiParticipantReadout(name, displayName, true, UiParticipantTalkState.MutedByYou, "Muted");
                    var stage = new Stage(participant);
                    var widget = Chip(stage.Node, "Participant", 62);
                    var marks = Swatch(widget, "2", SwatchFill, UiIdentityPattern.Stripes, 62);
                    var nameLabel = Text(widget, "Participant name", "A\u0301…", 120, 76, 145, 28);
                    Text(widget, "Participant self", "(you)", 277, 76, 50, 28);
                    var glyph = Cue(widget, UiGlyph.Volume, 334, 79);
                    Paint(glyph.rectTransform, "Participant mute clearance", PlateFill, 334, 82, 20, 6);
                    var stroke = Paint(glyph.rectTransform, "Participant mute stroke", PlateInk, 334, 83, 20, 3);
                    stroke.rectTransform.localRotation = new Quaternion(new Vector3(0, 0, 45));
                    Text(widget, "Participant state", "Muted", 365, 76, 100, 28);

                    Check(stage.Read("gallery-participants", _ => readout, out var tree, out var recorder),
                        "A single native Participant child is selected even without a generic Widget wrapper.");
                    var row = tree!.Nodes.Single(node => node.Kind == nameof(UiParticipant));
                    Check(row is { Identity: "sky", IdentityNumber: 2, IdentityPattern: "stripes", State: "MutedByYou",
                            StateText: "Muted", SemanticLabel: displayName, BorderWidthPixels: 2, ShadowOffsetYPixels: 3 } &&
                        row.FillColor == PlateFill.ToString() &&
                        tree.Nodes.Single(node => node.Kind == "IdentitySwatch").FillColor == SwatchFill.ToString() &&
                        tree.Nodes.Single(node => node.Kind == "IdentityPattern").InkColor == PlateFill.ToString() &&
                        tree.Nodes.Single(node => node.Kind == "IdentityNumber") is { Text: "2", X: 96 } &&
                        tree.Nodes.Single(node => node.Kind == "ParticipantName") is { Text: "A\u0301…", SemanticLabel: name } &&
                        tree.Nodes.Single(node => node.Kind == "ParticipantStateGlyph").SemanticLabel == "CrossedVolume",
                        "The native recorder observes the exact name, number, pattern ink, plate and visible muted cue.");
                    Check(tree.CheckAccessibility().Count == 0, "The complete native chip meets the accessibility capture checks.");
                    VerifyJson("gallery-participants", tree, recorder, null, json =>
                    {
                        var node = json.GetProperty("nodes").EnumerateArray()
                            .Single(item => item.GetProperty("kind").GetString() == nameof(UiParticipant));
                        Check(node.GetProperty("stateText").GetString() == "Muted" &&
                            node.GetProperty("identity").GetString() == "sky" &&
                            node.GetProperty("identityNumber").GetInt32() == 2 &&
                            node.GetProperty("identityPattern").GetString() == "stripes" &&
                            !json.GetRawText().Contains(ParticipantKey, StringComparison.Ordinal),
                            "Identity evidence contains the four observed metadata fields and no roster key.");
                    });

                    stroke.enabled = false;
                    Check(stage.Read("gallery-participants", _ => readout, out tree, out _) &&
                        HasIssue(tree!, UiAccessibilityIssueKind.ColorOnly) &&
                        tree!.Nodes.All(node => node.Kind != "ParticipantStateGlyph"),
                        "A volume sprite without its actual mute stroke cannot satisfy the muted cue.");
                    stroke.enabled = true;
                    marks.Pattern = UiIdentityPattern.Dots;
                    Check(stage.Read("gallery-participants", _ => readout, out tree, out _) &&
                        HasIssue(tree!, UiAccessibilityIssueKind.ColorOnly) &&
                        tree!.Nodes.Single(node => node.Kind == nameof(UiParticipant)).IdentityPattern == "dots",
                        "Identity evidence reports the observed wrong pattern and flags the missing authored cue.");
                    marks.Pattern = UiIdentityPattern.Stripes;
                    var edge = widget.Find("Identity swatch")!.Find("Identity edge")!.GetComponent<TopiaForgeRoundedImage>()!;
                    Check(stage.Read("gallery-participants", _ => readout, out tree, out _, highContrast: true) &&
                        HasIssue(tree!, UiAccessibilityIssueKind.InvalidLayout),
                        "A two-unit native edge fails the high-contrast swatch boundary policy.");
                    edge.ResolvedBorderWidth = 3;
                    Check(stage.Read("gallery-participants", _ => readout, out tree, out _, highContrast: true) &&
                        !HasIssue(tree!, UiAccessibilityIssueKind.InvalidLayout) &&
                        tree!.Nodes.Single(node => node.Kind == "IdentityBoundary").BorderWidthPixels == 3,
                        "The high-contrast capture reads the actual thicker swatch edge.");
                    edge.ResolvedBorderWidth = 2;

                    var number = widget.Find("Identity number")!.GetComponent<TMP_Text>()!;
                    var originalBounds = number.rectTransform.Frame;
                    number.rectTransform.Frame = new UiCaptureRect(65, 78, 16, 24);
                    Check(stage.Read("gallery-participants", _ => readout, out tree, out _) &&
                        HasIssue(tree!, UiAccessibilityIssueKind.InvalidLayout),
                        "A numeric cue drawn over its pattern fails the separate-swatch contract.");
                    number.rectTransform.Frame = originalBounds;
                    foreach (var unexpected in new[] { "Unlisted guest name", "A…", name + "…" })
                    {
                        nameLabel.text = unexpected;
                        Check(!stage.Read("gallery-participants", _ => readout, out tree, out _) && tree == null,
                            "Only the authorized full name or a proper grapheme-boundary prefix can be captured.");
                    }
                    nameLabel.text = "A\u0301…";
                    nameLabel.richText = true;
                    Check(!stage.Read("gallery-participants", _ => readout, out tree, out _) && tree == null,
                        "An unauthorized TMP interpretation of an ordinary label fails closed.");
                    nameLabel.richText = false;
                    var reads = 0;
                    Check(!stage.Read("gallery-unlisted", _ => { reads++; return readout; }, out tree, out _) &&
                        !stage.Read("gallery-participants", null, out tree, out _) && reads == 0,
                        "A readout callback alone cannot arm an unrelated fixture, and an eligible fixture needs its scoped callback.");
                    var wrongHierarchy = new Stage(participant);
                    Chip(wrongHierarchy.Node, "Wrapper", 62);
                    Check(!wrongHierarchy.Read("gallery-participants", _ => { reads++; return readout; }, out _, out _) && reads == 0,
                        "The recorder never scans an unrelated control hierarchy for a participant.");
                    var unsafeId = new Stage(new UiParticipant(ParticipantKey, null, UiParticipantStyle.Compact, false, ParticipantKey));
                    Chip(unsafeId.Node, "Participant", 62);
                    Check(!unsafeId.Read(PairFixture, _ => { reads++; return readout; }, out _, out _) && reads == 0,
                        "An authored path cannot serialize a roster key as its node ID.");
                    var opaqueName = new Stage(new UiParticipant(ParticipantKey, null, UiParticipantStyle.Compact, false, "compact"));
                    Chip(opaqueName.Node, "Participant", 62);
                    Check(!opaqueName.Read(PairFixture, _ => new UiParticipantReadout(ParticipantKey, ParticipantKey, false,
                        UiParticipantTalkState.Idle, null), out _, out _),
                        "A raw roster key cannot be written as a fallback semantic name.");
                }

                private static void ViewerPair()
                {
                    const string firstKey = "test-roster-first";
                    const string secondKey = "test-roster-second";
                    var first = new UiParticipant(firstKey, null, UiParticipantStyle.Chip, true, "first-seat");
                    var second = new UiParticipant(secondKey, null, UiParticipantStyle.Chip, true, "second-seat");
                    var stage = new Stage(new UiColumn(first, second));
                    var top = Chip(Rect(stage.Node, first.Id!, 50, 62, 470, 50), "Participant", 62);
                    var bottom = Chip(Rect(stage.Node, second.Id!, 50, 128, 470, 50), "Participant", 128);
                    Text(top, "Participant name", "Fixture host", 102, 76, 120, 28);
                    Text(bottom, "Participant name", "Fixture guest", 102, 142, 120, 28);
                    Text(bottom, "Participant self", "(you)", 231, 142, 52, 28);
                    Text(bottom, "Participant state", "Talking", 322, 142, 108, 28);
                    Cue(bottom, UiGlyph.Volume, 291, 145);
                    var calls = 0;
                    Check(stage.Read(PairFixture, participant =>
                    {
                        calls++;
                        return participant.Participant == firstKey
                            ? new UiParticipantReadout("Fixture host", "Fixture host", false, UiParticipantTalkState.Idle, null)
                            : new UiParticipantReadout("Fixture guest", "Fixture guest (you)", true, UiParticipantTalkState.Talking, "Talking");
                    }, out var tree, out var recorder) && calls == 2,
                        "An admitted pair resolves each participant through the supplied viewer exactly once.");
                    var rows = tree!.Nodes.Where(node => node.Kind == nameof(UiParticipant)).ToArray();
                    Check(rows[0] is { Id: "first-seat", SemanticLabel: "Fixture host", StateText: null } &&
                        rows[1] is { Id: "second-seat", SemanticLabel: "Fixture guest (you)", StateText: "Talking" } &&
                        rows.All(node => node.Identity == null), "Native pair evidence keeps viewer-local cues and stable authored IDs.");
                    var envelope = new UiWireEnvelope("dev.topiaforge.multiplayer-acceptance", new byte[32], 1UL, null, new byte[32]);
                    VerifyJson(PairFixture, tree, recorder, envelope, json =>
                    {
                        var bytes = json.GetRawText();
                        Check(json.GetProperty("viewer").GetString() == "remote-guest" &&
                            json.GetProperty("delivery").GetString() == "authenticated-remote" &&
                            !bytes.Contains(firstKey, StringComparison.Ordinal) && !bytes.Contains(secondKey, StringComparison.Ordinal),
                            "The authenticated pair retains viewer attribution without publishing either roster key.");
                    });
                }

                private static void UnknownCompact()
                {
                    var participant = new UiParticipant(ParticipantKey, new UiIdentityRef("missing-fixture"), UiParticipantStyle.Compact, false, "compact-fixture");
                    var stage = new Stage(participant);
                    var widget = Chip(stage.Node, "Participant", 62);
                    Swatch(widget, "?", new UiThemeColor(95, 99, 104), UiIdentityPattern.Solid, 62);
                    Cue(widget, UiGlyph.Info, 335, 79);
                    Text(widget, "Participant state", "Unknown player", 366, 76, 130, 28);
                    var readout = new UiParticipantReadout("Unknown player", "Unknown player", false, UiParticipantTalkState.Unknown, null);
                    Check(stage.Read("gallery-identity-fallback", _ => readout, out var tree, out _) &&
                        tree!.Nodes.Single(node => node.Kind == nameof(UiParticipant)) is
                            { UsedFallback: true, IdentityNumber: null, IdentityPattern: null, StateText: "Unknown player" } &&
                        tree.Nodes.Any(node => node.Kind == "IdentityNumber" && node.Text == "?") &&
                        tree.Nodes.Any(node => node.Kind == "ParticipantStateGlyph" && node.SemanticLabel == "Info") &&
                        tree.Nodes.All(node => node.Kind != "ParticipantName"),
                        "Compact fallback speaks the authorized unknown name and keeps its neutral question mark and state cue.");
                }

                private static void IdentityMask()
                {
                    var image = UiImage.IdentityTinted(new UiImageRef("fixture-art", "mask"), "Fixture mask", new UiIdentityRef("sky"),
                        width: 48, height: 52, fit: UiImageFit.Cover, id: "identity-mask");
                    var stage = new Stage(image);
                    var art = Rect(stage.Node, "Artwork", 410, 220, 48, 52);
                    var frame = Rect(art, "Image frame", 410, 220, 48, 52);
                    var mask = frame.Attach(new RectMask2D());
                    Rect(frame, "Sprite", 399, 220, 70, 52).Attach(new Image { sprite = UiGlyph.Flag, color = new Color(ActualMaskTint) });
                    var badge = Rounded(frame, "Identity image badge", PlateFill, 431, 247, 26, 24, 6);
                    var number = Text(badge.rectTransform, "Identity image number", "2", 438, 249, 12, 22);
                    Func<UiParticipant, UiParticipantReadout> noRoster = _ => throw new InvalidOperationException("Mask capture must not read the roster.");
                    Check(stage.Read("gallery-identity-palette", noRoster, out var tree, out var recorder) &&
                        tree!.Nodes.Single(node => node.Kind == nameof(UiImage)) is
                            { Identity: "sky", IdentityNumber: 2, IdentityPattern: "stripes" } &&
                        tree.Nodes.Single(node => node.Kind == "ImageSprite") is { X: 410, Width: 48, Clipped: false } sprite &&
                        (sprite.InkColor == ActualMaskTint.ToString() || sprite.FillColor == ActualMaskTint.ToString()) &&
                        tree.Nodes.Single(node => node.Kind == "IdentityImageBadge") is { X: 431, Y: 247, Width: 26, Height: 24 } plate &&
                        plate.FillColor == PlateFill.ToString() &&
                        tree.Nodes.Single(node => node.Kind == "IdentityNumber").Text == "2",
                        "Identity Cover uses actual masked sprite tint and the separately painted bottom-right number badge.");
                    VerifyJson("gallery-identity-palette", tree!, recorder, null, json =>
                        Check(json.GetProperty("nodes").EnumerateArray()
                            .Any(node => node.TryGetProperty("identityNumber", out var observed) && observed.GetInt32() == 2),
                            "The image badge's observed number survives the JSON writer."));
                    badge.enabled = false;
                    Check(stage.Read("gallery-identity-palette", noRoster, out tree, out _) &&
                        tree!.Nodes.Single(node => node.Kind == nameof(UiImage)).IdentityNumber == null &&
                        HasIssue(tree, UiAccessibilityIssueKind.ColorOnly),
                        "An identity image cannot claim a missing badge as its non-color cue.");
                    badge.enabled = true;
                    var numberBounds = number.rectTransform.Frame;
                    badge.rectTransform.Frame = new UiCaptureRect(410, 220, 26, 24);
                    number.rectTransform.Frame = new UiCaptureRect(417, 222, 12, 22);
                    Check(stage.Read("gallery-identity-palette", noRoster, out tree, out _) &&
                        HasIssue(tree!, UiAccessibilityIssueKind.InvalidLayout),
                        "The mask badge must occupy its readable bottom-right bounds.");
                    badge.rectTransform.Frame = new UiCaptureRect(431, 247, 26, 24);
                    number.rectTransform.Frame = new UiCaptureRect(411, 247, 12, 22);
                    Check(stage.Read("gallery-identity-palette", noRoster, out tree, out _) &&
                        tree!.Nodes.Single(node => node.Kind == nameof(UiImage)).IdentityNumber == null &&
                        HasIssue(tree, UiAccessibilityIssueKind.InvalidLayout),
                        "A painted number outside the actual badge cannot satisfy the image cue.");
                    number.rectTransform.Frame = numberBounds;
                    number.text = "3";
                    Check(!stage.Read("gallery-identity-palette", noRoster, out _, out _) &&
                        !stage.Read("gallery-unlisted", noRoster, out _, out _),
                        "Identity masks redact a number that differs from the referenced palette and require exact fixture scope.");
                    number.text = "2";
                    mask.enabled = false;
                    Check(!stage.Read("gallery-identity-palette", noRoster, out _, out _),
                        "An unmasked Cover cannot produce an accepted identity image capture.");
                }

                private static void LegacyJson()
                {
                    var stage = new Stage(new UiText("Legacy authored text"));
                    var widget = Rect(stage.Node, "Widget", 50, 62, 470, 50);
                    Text(widget, "Label", "Legacy authored text", 65, 76, 150, 28);
                    Check(stage.Read("gallery-legacy-fixture", null, out var tree, out var recorder), "A pre-identity tree still captures.");
                    VerifyJson("gallery-legacy-fixture", tree!, recorder, null, json =>
                    {
                        foreach (var node in json.GetProperty("nodes").EnumerateArray())
                            Check(!node.TryGetProperty("identity", out _) && !node.TryGetProperty("identityNumber", out _) &&
                                !node.TryGetProperty("identityPattern", out _) && !node.TryGetProperty("stateText", out _),
                                "Older captures keep their existing JSON fields.");
                    });
                }

                private static void IdleRecorder()
                {
                    var driver = Rect(null, "Capture driver", 0, 0, 0, 0).Attach(new UnityUiGalleryCaptureDriver());
                    var tick = typeof(UnityUiGalleryCaptureDriver)
                        .GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Action>(driver);
                    var captures = 0;
                    Time.frameCount = 0;
                    driver.Initialize(_ => { captures++; return true; }, _ => throw new InvalidOperationException("Unexpected recorder error."), null);
                    Time.frameCount = 1;
                    tick();
                    Check(captures == 0, "The recorder waits for a settled frame.");
                    Time.frameCount = 2;
                    tick();
                    Check(captures == 1 && !driver.enabled, "An ordinary capture retires its update after sampling.");
                    var bytes = AllocationProbe.Measure("settled native identity capture", () => { Time.frameCount++; tick(); }, 10_000, 256);
                    Check(bytes == 0 && captures == 1, "The settled recorder makes no further readouts or allocations.");
                    Console.WriteLine("Settled native identity capture allocated " + bytes + " bytes over 10000 frames.");
                    driver.Request();
                    Time.frameCount += 2;
                    tick();
                    Check(captures == 2, "An explicit repeat samples a new settled fixture.");
                    driver.Release();
                    Time.frameCount += 2;
                    tick();
                    Check(captures == 2 && !driver.enabled, "Unloading releases native observation.");
                }

                private static RectTransform Chip(RectTransform parent, string name, float y)
                {
                    var chip = Rect(parent, name, 50, y, 470, 50);
                    Rounded(chip, "Participant shadow", PlateFill, 50, y + 3, 470, 50, 12);
                    Rounded(chip, "Participant fill", PlateFill, 50, y, 470, 50, 12);
                    Rounded(chip, "Participant boundary", PlateInk, 50, y, 470, 50, 12, 2);
                    return chip;
                }

                private static TopiaForgeIdentityPatternGraphic Swatch(RectTransform parent, string number, UiThemeColor fill,
                    UiIdentityPattern pattern, float y)
                {
                    var swatch = Rect(parent, "Identity swatch", 63, y + 13, 24, 24);
                    Rounded(swatch, "Identity fill", fill, 63, y + 13, 24, 24, 5);
                    var marks = Rect(swatch, "Identity pattern", 65, y + 15, 20, 20)
                        .Attach(new TopiaForgeIdentityPatternGraphic { Pattern = pattern, color = new Color(PlateFill) });
                    Rounded(swatch, "Identity edge", PlateInk, 63, y + 13, 24, 24, 5, 2);
                    Text(parent, "Identity number", number, 96, y + 14, 16, 28);
                    return marks;
                }

                private static RectTransform Rect(Transform? parent, string name, float x, float y, float width, float height) =>
                    new(parent, name, x, y, width, height);

                private static TMP_Text Text(RectTransform parent, string name, string value, float x, float y, float width, float height) =>
                    Rect(parent, name, x, y, width, height).Attach(new TMP_Text
                    {
                        text = value, fontSize = 18, font = new TMP_FontAsset("Fixture literal"), color = new Color(PlateInk),
                    });

                private static Image Paint(RectTransform parent, string name, UiThemeColor color, float x, float y, float width, float height) =>
                    Rect(parent, name, x, y, width, height).Attach(new Image { color = new Color(color) });

                private static Image Cue(RectTransform parent, UiGlyph glyph, float x, float y) =>
                    Rect(parent, "Participant state glyph", x, y, 20, 20).Attach(new Image { sprite = glyph, color = new Color(PlateInk) });

                private static TopiaForgeRoundedImage Rounded(RectTransform parent, string name, UiThemeColor color,
                    float x, float y, float width, float height, float radius, float edge = 0f) =>
                    Rect(parent, name, x, y, width, height).Attach(new TopiaForgeRoundedImage
                    {
                        color = new Color(color), ResolvedCornerRadius = radius, ResolvedBorderWidth = edge,
                    });

                private sealed class Stage
                {
                    private readonly Canvas canvas;
                    private readonly RectTransform surface;
                    private readonly RectTransform composition;
                    private readonly UiNode content;
                    private readonly UiSurfaceKind kind;
                    private readonly TopiaForgeOverlay? overlay;
                    private readonly TMP_Text? body;
                    internal RectTransform Node { get; }

                    internal Stage(UiNode content, UiSurfaceKind kind = UiSurfaceKind.Hud)
                    {
                        this.content = content;
                        this.kind = kind;
                        var root = Rect(null, "Canvas", 0, 0, 1920, 1080);
                        canvas = root.Attach(new Canvas());
                        surface = Rect(root, "Fixture surface", 35, 42, 570, 330);
                        Paint(surface, "Fill", PlateFill, 35, 42, 570, 330);
                        var parent = surface;
                        if (kind == UiSurfaceKind.Window)
                        {
                            var title = Paint(surface, "TitleBar", PlateFill, 35, 42, 570, 35);
                            Text(title.rectTransform, "Title", "Fixture", 44, 46, 225, 32);
                        }
                        else if (kind == UiSurfaceKind.Overlay)
                        {
                            var scrim = Paint(surface, "Overlay scrim", PlateFill, 35, 42, 570, 330);
                            scrim.rectTransform.Attach(new CanvasGroup());
                            var panel = Rect(surface, "Overlay panel", 35, 0, 570, 330);
                            Paint(panel, "Surface", PlateFill, 35, 42, 570, 330);
                            parent = Rect(panel, "Overlay content", 44, 55, 550, 305);
                            var title = Text(parent, "Title", "Fixture", 44, 46, 225, 32);
                            body = Text(parent, "Body", string.Empty, 44, 55, 225, 32);
                            overlay = new TopiaForgeOverlay(surface, parent, title.rectTransform, dismissible: true);
                        }
                        composition = Rect(parent, "Composition", 44, 55, 550, 305);
                        Node = Rect(composition, content.Id ?? content.GetType().Name, 50, 62, 510, 280);
                    }

                    internal bool Read(string id, Func<UiParticipant, UiParticipantReadout>? readout, out UiTreeCapture? tree,
                        out UiGalleryNativeTree recorder, bool highContrast = false)
                    {
                        recorder = new UiGalleryNativeTree(canvas, new TopiaForgeResolvedTheme(Theme, highContrast),
                            new TopiaForgeEffectiveAccessibility(1, highContrast), false, 0, "fixture-epoch", participantReadout: readout);
                        var request = new UiSurfaceRequest(id, "Fixture", string.Empty, kind, content: content);
                        return overlay == null ? recorder.TryCapture(request, surface, composition, null, out tree) :
                            recorder.TryCaptureOverlay(request, overlay, composition, body, out tree);
                    }
                }

                private static void VerifyJson(string id, UiTreeCapture tree, UiGalleryNativeTree recorder, UiWireEnvelope? envelope,
                    Action<JsonElement> check)
                {
                    var folder = Directory.CreateTempSubdirectory("TopiaForgeNativeIdentity-");
                    try
                    {
                        UiGalleryCaptureJson.Save(folder.FullName, id, envelope == null ? "guest-local" : "remote-guest", tree, recorder, envelope);
                        var path = Directory.EnumerateFiles(folder.FullName, "*.json", SearchOption.AllDirectories).Single();
                        using var json = JsonDocument.Parse(File.ReadAllText(path));
                        check(json.RootElement);
                    }
                    finally { folder.Delete(recursive: true); }
                }

                private static bool HasIssue(UiTreeCapture tree, UiAccessibilityIssueKind kind) =>
                    tree.CheckAccessibility().Any(issue => issue.Kind == kind);

                private static void Check(bool passed, string detail)
                {
                    if (!passed) throw new InvalidOperationException(detail);
                }
            }
            """;
    }
}
