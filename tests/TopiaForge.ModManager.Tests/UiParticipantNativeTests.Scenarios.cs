namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        private const string WidgetScenarios = """"
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Text;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal static partial class ParticipantNativeProbe
                {
                    private const string CustomPalette = """
                        {"schema":1,"id":"participant-night",
                         "typography":{"label":{"case":"upper"}},
                         "components":{"participant":{"radius":"small","border":"strong","shadow":"card"}},
                         "identities":[{"id":"harbor","name":"Harbor","number":92,"color":"#114466","pattern":"diamonds"}]}
                        """;

                    internal static void Run()
                    {
                        PaintsThemeAndRetainedFallback();
                        PreservesLiteralNamesAndLocalSuffix();
                        ShowsViewerStateWithNonColorCues();
                        PaintsAllTwelvePatterns();
                        SettledParticipantAllocatesNothing();
                        StandaloneSwatchPaint();
                        Console.WriteLine("Native participant passed identity paint, retained fallback, literal names, all styles and state cues.");
                    }

                    private static void PaintsThemeAndRetainedFallback()
                    {
                        var descriptor = Parse(CustomPalette);
                        foreach (var scheme in new[] { TopiaForgeScheme.Paper, TopiaForgeScheme.Hud })
                        {
                            var view = Create(UiParticipantStyle.Chip, "harbor", scheme: scheme, descriptor: descriptor);
                            var name = "Harbor <b>keeper</b>";
                            view.Update(name, name, "", UiParticipantTalkState.Idle);
                            Arrange(view);
                            var swatch = view.Go.Find("Identity swatch");
                            var swatchFill = swatch.Find("Identity fill").GetComponent<TopiaForgeRoundedImage>();
                            var mark = swatch.Find("Identity pattern").GetComponent<TopiaForgeIdentityPatternGraphic>();
                            var swatchEdge = swatch.Find("Identity edge").GetComponent<TopiaForgeRoundedImage>();
                            var number = Label(view, "Identity number");
                            var nameLabel = Label(view, "Participant name");
                            var fill = view.Go.Find("Participant fill").GetComponent<TopiaForgeRoundedImage>();
                            var edge = view.Go.Find("Participant boundary").GetComponent<TopiaForgeRoundedImage>();
                            var shadow = view.Go.Find("Participant shadow").GetComponent<TopiaForgeRoundedImage>();
                            var surface = descriptor.SelectScheme(scheme == TopiaForgeScheme.Hud, false).GetPair(UiPaintRole.Surface);
                            Check(view.VisibleNumber == "92" && view.Identity is { Id: "harbor", Pattern: UiIdentityPattern.Diamonds } &&
                                swatch.transform.sizeDelta == new Vector2(24f, 24f) &&
                                number.rectTransform.anchoredPosition.x >= swatch.transform.anchoredPosition.x + 24f + 4f &&
                                number.color == ColorOf(surface.On) && fill.color == ColorOf(surface.Fill) && fill.color != swatchFill.color,
                                "The actual number uses theme ink next to the identity and the identity is never its text background.");
                            Check(ViewColor(swatchFill).Equals(new UiThemeColor(0x11, 0x44, 0x66)) && mark.Pattern == UiIdentityPattern.Diamonds &&
                                ViewColor(mark).Equals(new UiThemeColor(255, 255, 255)) && UiThemeColors.Contrast(ViewColor(mark), ViewColor(swatchFill)) >= 4.5 &&
                                swatchEdge.ResolvedBorderWidth == 2f && swatchEdge.color == ColorOf(surface.On),
                                "The swatch paints the declared pattern in the higher-contrast ink, with a 2-unit text-color edge.");
                            Check(fill.ResolvedCornerRadius == descriptor.Shape.Small && edge.ResolvedBorderWidth == 3f &&
                                shadow.enabled && shadow.rectTransform.anchoredPosition == new Vector2(-4f, -8f),
                                "The participant plate uses its authored radius, boundary and shadow.");
                            Check(view.VisibleName == name && !nameLabel.richText && !nameLabel.parseCtrlCharacters &&
                                (nameLabel.fontStyle & FontStyles.UpperCase) == 0,
                                "Viewer names preserve literal markup and case even in an uppercase Label theme.");

                            view.SetBackdrop(UiPaintRole.Primary);
                            Check(edge.color == ColorOf(descriptor.SelectScheme(scheme == TopiaForgeScheme.Hud, false)
                                .ResolveBoundary(UiPaintRole.Primary)), "The participant border stays readable over a different surrounding role.");
                            view.Host.Theme = new TopiaForgeResolvedTheme(descriptor, scheme, true);
                            ((ITopiaForgeThemeAware)view).ApplyTheme(view.Host.Theme);
                            Check(swatchEdge.ResolvedBorderWidth == 3f && !shadow.enabled &&
                                ViewColor(swatchFill).Equals(new UiThemeColor(0x11, 0x44, 0x66)),
                                "High contrast thickens the actual swatch edge and preserves palette colors.");

                            view.Host.Theme = new TopiaForgeResolvedTheme(UiThemePackParser.Default, scheme, false);
                            ((ITopiaForgeThemeAware)view).ApplyTheme(view.Host.Theme);
                            Check(view.UsedFallback && view.Identity == null && view.VisibleNumber == "?" && swatch.activeSelf &&
                                ViewColor(swatchFill).Equals(new UiThemeColor(127, 127, 127)) && mark.Pattern == UiIdentityPattern.Solid &&
                                view.SemanticName == name, "A retained missing identity shows the neutral swatch and question mark.");
                            view.Host.Theme = new TopiaForgeResolvedTheme(descriptor, scheme, false);
                            ((ITopiaForgeThemeAware)view).ApplyTheme(view.Host.Theme);
                            Check(!view.UsedFallback && view.VisibleNumber == "92", "Restoring the palette repaints the same view.");
                        }

                        var noIdentity = Create(UiParticipantStyle.Chip, null);
                        noIdentity.Update("Pat", "Pat", "", UiParticipantTalkState.Idle);
                        Arrange(noIdentity);
                        Check(!noIdentity.Go.Find("Identity swatch").activeSelf && !noIdentity.UsedFallback &&
                            noIdentity.VisibleNumber.Length == 0, "A participant without a requested identity receives no swatch or number.");
                    }

                    private static void PreservesLiteralNamesAndLocalSuffix()
                    {
                        const string Name = "Q\u0301🌍 <b>A long roster name</b>";
                        const string Local = Name + " (you)";
                        var view = Create(UiParticipantStyle.Chip, "orange", scale: 2f);
                        view.Update(Name, Local, "Talking", UiParticipantTalkState.Talking);
                        var natural = view.Measure(float.PositiveInfinity);
                        var min = view.Measure(1f);
                        var tight = view.Measure((float)min.Width + 10f);
                        Check(natural.Width > tight.Width && tight.Height == 32f && !view.Arrange((float)min.Width - 1f, (float)min.Height),
                            "A narrow chip can shorten the name, while an undersized fixed cue layout is refused.");
                        Check(view.Arrange((float)tight.Width, (float)tight.Height) && view.VisibleName == "Q\u0301…" &&
                            view.VisibleSelfLabel == "(you)" && view.SemanticName == Local && view.VisibleNumber == "1" &&
                            view.VisibleStateLabel == "Talking",
                            "A one-line name retains a complete combining sequence, an ellipsis, and full local semantics.");
                        Check(view.Arrange((float)natural.Width, (float)natural.Height) && view.VisibleName == Name,
                            "Widening the same view restores the literal roster text.");

                        var scaled = Create(UiParticipantStyle.Row, null, scale: .75f);
                        scaled.Update("Pat", "Pat", "Idle", UiParticipantTalkState.Idle);
                        var size = scaled.Measure(float.PositiveInfinity);
                        Check(scaled.Arrange((float)size.Width, (float)size.Height) && Math.Abs(size.Height * .75f - 32d) < .001d &&
                            Math.Abs(Label(scaled, "Participant name").fontSize * .75f - 18f) < .001f,
                            "The row preserves the readable geometry and type floor at 0.75 UI scale.");
                    }

                    private static void ShowsViewerStateWithNonColorCues()
                    {
                        var states = new[]
                        {
                            (UiParticipantTalkState.Idle, "Idle", UiGlyph.Player),
                            (UiParticipantTalkState.Talking, "Talking", UiGlyph.Volume),
                            (UiParticipantTalkState.MutedByYou, "Muted", UiGlyph.Volume),
                            (UiParticipantTalkState.MutedByHost, "Muted by host", UiGlyph.Lock),
                            (UiParticipantTalkState.VoiceOff, "Voice off", UiGlyph.MicrophoneOff),
                            (UiParticipantTalkState.Left, "Left", UiGlyph.Leave),
                            (UiParticipantTalkState.Unknown, "Unknown player", UiGlyph.Info),
                        };
                        foreach (var style in Enum.GetValues<UiParticipantStyle>())
                        foreach (var showTalkState in new[] { true, false })
                        {
                            var view = Create(style, "orange", showTalkState);
                            var glyphRoot = view.Go.Find("Participant state glyph");
                            var glyph = glyphRoot.GetComponent<Image>();
                            var cross = glyphRoot.Find("Participant mute stroke").GetComponent<Image>();
                            foreach (var (state, word, icon) in states)
                            {
                                var name = state == UiParticipantTalkState.Unknown ? word : "Casey";
                                Check(view.Update(name, name, word, state), "Each changed viewer state invalidates the native layout.");
                                Arrange(view);
                                var expected = state is UiParticipantTalkState.Left or UiParticipantTalkState.Unknown ||
                                    showTalkState && (state != UiParticipantTalkState.Idle || style == UiParticipantStyle.Row);
                                Check(view.TalkState == state && glyphRoot.activeSelf == expected && !glyph.raycastTarget &&
                                    glyph.sprite?.Glyph == (expected ? icon : (UiGlyph?)null) &&
                                    view.VisibleStateLabel == (expected ? word : ""),
                                    "The actual glyph and word follow the viewer state, style, and presence-only setting.");
                                Check(view.VisibleName == (style == UiParticipantStyle.Compact || state == UiParticipantTalkState.Unknown ? "" : name) &&
                                    view.SemanticName == name, "Compact and Unknown preserve the semantic name without duplicate visible roster text.");
                                var strikeVisible = state == UiParticipantTalkState.MutedByYou && expected;
                                Check(cross.enabled == strikeVisible && (!strikeVisible || cross.transform.localRotation.Z == 45f &&
                                    cross.transform.sizeDelta.y > 0f && !cross.raycastTarget && view.ShowsCrossedSpeaker),
                                    "Muted by you draws an independent diagonal stroke through the speaker.");
                            }
                        }
                    }

                    private static void PaintsAllTwelvePatterns()
                    {
                        var host = new GameObject("pattern proof");
                        var pattern = host.AddComponent<TopiaForgeIdentityPatternGraphic>();
                        host.transform.sizeDelta = new Vector2(18f, 18f);
                        var geometry = new HashSet<string>(StringComparer.Ordinal);
                        var mesh = new VertexHelper();
                        foreach (var kind in Enum.GetValues<UiIdentityPattern>())
                        {
                            var ink = new Color32(255, 255, 255, 255);
                            pattern.SetPattern(kind, ink);
                            pattern.Draw(mesh);
                            Check((kind == UiIdentityPattern.Solid) == (mesh.currentVertCount == 0) &&
                                mesh.Vertices.All(vertex => vertex.Ink == ink && vertex.Position.x >= 0f &&
                                    vertex.Position.y >= 0f && vertex.Position.x <= 18f && vertex.Position.y <= 18f) &&
                                mesh.Indices.All(index => index >= 0 && index < mesh.currentVertCount),
                                "Each actual pattern fits entirely inside the swatch and uses the selected mark ink.");
                            var fingerprint = string.Join("|", mesh.Vertices.Select(vertex => vertex.Position));
                            Check(geometry.Add(fingerprint), "Every identity pattern has distinct native mesh geometry.");
                        }
                        Check(geometry.Count == 12, "There are twelve code-native patterns including the unmarked solid.");
                    }

                    private static void SettledParticipantAllocatesNothing()
                    {
                        var view = Create(UiParticipantStyle.Chip, "orange");
                        const string Name = "A settled roster identity with an ellipsized name";
                        const string Display = Name + " (you)";
                        view.Update(Name, Display, "Muted", UiParticipantTalkState.MutedByYou);
                        var size = view.Measure(270f);
                        Check(view.Arrange((float)size.Width, (float)size.Height) && view.VisibleName.EndsWith("…", StringComparison.Ordinal),
                            "The settled view includes an already measured ellipsis.");
                        var requests = TMP_Text.LayoutRequests;
                        var bytes = AllocationProbe.Measure("native settled participant", () =>
                        {
                            if (view.Update(Name, Display, "Muted", UiParticipantTalkState.MutedByYou))
                                throw new InvalidOperationException("Unchanged viewer input must not invalidate layout.");
                            var measured = view.Measure(270f);
                            view.Arrange((float)measured.Width, (float)measured.Height);
                        }, frames: 10_000, warmups: 128);
                        Check(bytes == 0 && requests == TMP_Text.LayoutRequests, "The settled viewer performs no allocation or fresh TMP measurement.");
                        Console.WriteLine("Native participant: " + bytes + " bytes across 10,000 settled updates, measures and arrangements.");
                    }

                    private static TopiaForgeParticipantView Create(UiParticipantStyle style, string? identity,
                        bool showTalkState = true, float scale = 1f, TopiaForgeScheme scheme = TopiaForgeScheme.Hud,
                        UiThemeDescriptor? descriptor = null)
                    {
                        var host = new UiHost(new TopiaForgeResolvedTheme(descriptor ?? UiThemePackParser.Default, scheme, false), scale);
                        var parent = new TopiaForgeContainer(host, scheme, new GameObject("Participant test root"));
                        return new TopiaForgeParticipantView(parent, new UiParticipant("local-fixture",
                            identity == null ? null : new UiIdentityRef(identity), style, showTalkState, null), UiPaintRole.Surface);
                    }

                    private static void Arrange(TopiaForgeParticipantView view)
                    {
                        var measured = view.Measure(float.PositiveInfinity);
                        Check(view.Arrange((float)measured.Width, (float)measured.Height), "The measured native participant fits its own geometry.");
                    }

                    private static TMP_Text Label(TopiaForgeParticipantView view, string name) => view.Go.Find(name).GetComponent<TMP_Text>();
                    private static UiThemeDescriptor Parse(string json)
                    {
                        var parsed = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(json));
                        if (!parsed.TryGetValue(out var descriptor)) throw new InvalidOperationException(parsed.ErrorMessage);
                        return descriptor;
                    }

                    private static Color ColorOf(UiThemeColor value) => TopiaForgeResolvedTheme.ColorOf(value);
                    private static UiThemeColor ViewColor(Graphic value) => new(value.color.Bytes.r, value.color.Bytes.g, value.color.Bytes.b);
                    private static void Check(bool condition, string message)
                    {
                        if (!condition) throw new InvalidOperationException(message);
                    }
                }
            }
            """";
    }
}
