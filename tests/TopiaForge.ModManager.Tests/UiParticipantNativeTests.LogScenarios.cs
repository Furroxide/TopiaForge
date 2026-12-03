namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        private const string LogScenarios = """"
            using System;
            using System.Globalization;
            using System.Linq;
            using System.Reflection;
            using System.Text;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using UnityEngine;
            using UnityEngine.EventSystems;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal static class LogNativeProbe
                {
                    private const string Palette = """
                        {"schema":1,"id":"log-test",
                         "typography":{"label":{"case":"upper"},"body":{"case":"upper"}},
                         "components":{"log":{"radius":"small","border":"strong","shadow":"card"}},
                         "identities":[{"id":"harbor","name":"Harbor","number":92,"color":"#114466","pattern":"diamonds"}]}
                        """;

                    internal static void Run()
                    {
                        HudOnlyPaintsNewest();
                        PaintsLiteralTimeSpeakerAndTags();
                        WindowReusesRowsAndScrollsFromOwnInput();
                        LongRowsKeepReadableTextAndEveryCue();
                        ReplacementKeepsAnchorAndPriorTree();
                        ResizingKeepsTheSameRowAnchor();
                        SettledWindowAllocatesNothing();
                        Console.WriteLine("Native log passed 7 scenarios, including single-line Window reveal and HUD cues at scale 2.0.");
                    }

                    private static void PaintsLiteralTimeSpeakerAndTags()
                    {
                        var oldCulture = CultureInfo.CurrentCulture;
                        try
                        {
                            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
                            var descriptor = Parse(Palette);
                            foreach (var scheme in new[] { TopiaForgeScheme.Paper, TopiaForgeScheme.Hud })
                            foreach (var contrast in new[] { false, true })
                            foreach (var scale in new[] { 1f, 2f })
                            {
                                var entries = new[]
                                {
                                    new UiLogEntry(3661d, "<b>kept</b>", new UiSpeaker("MiXeD <b>", new UiIdentityRef("harbor")),
                                        UiTone.Warning, new[] { new UiLogTag("PhAsE", UiPaintRole.Accent), new UiLogTag("ArRiVeD", UiPaintRole.Success) }),
                                    new UiLogEntry(100d, "fallback", new UiSpeaker("Same", new UiIdentityRef("missing"))),
                                    new UiLogEntry(0d, "anonymous"),
                                };
                                var view = Create(new UiLog(entries, visibleRows: 3), scheme == TopiaForgeScheme.Hud,
                                    descriptor: descriptor, contrast: contrast, scale: scale);
                                Fit(view);
                                var colors = descriptor.SelectScheme(scheme == TopiaForgeScheme.Hud, contrast);
                                var row = VisibleRows(view, scheme == TopiaForgeScheme.Hud)[0];
                                var time = Label(row, "Log time");
                                var speaker = Label(row, "Log speaker");
                                var text = Label(row, "Log text");
                                Check(time.text == "1:01:01" && time.fontSize * scale >= 18f * scale &&
                                    speaker.text == "MiXeD <b>:" && speaker.fontSize == time.fontSize &&
                                    text.text == "<b>kept</b>" && text.fontSize > speaker.fontSize &&
                                    !speaker.richText && !speaker.parseCtrlCharacters && !text.richText && !text.parseCtrlCharacters &&
                                    (speaker.fontStyle & FontStyles.UpperCase) == 0 && (text.fontStyle & FontStyles.UpperCase) == 0,
                                    "The actual Label and Body handles preserve invariant time and literal speaker, message and type sizes.");
                                Check(time.rectTransform.sizeDelta.x > 0f && speaker.rectTransform.anchoredPosition.x > time.rectTransform.sizeDelta.x &&
                                    text.rectTransform.anchoredPosition.x > speaker.rectTransform.anchoredPosition.x + speaker.rectTransform.sizeDelta.x &&
                                    text.color == ColorOf(colors.ResolveForeground(UiTone.Warning, UiPaintRole.Surface)),
                                    "The timestamp, speaker and message are arranged in readable columns with the resolved body tone.");

                                var swatch = row.Find("Identity swatch");
                                var painted = swatch.Find("Identity pattern").GetComponent<TopiaForgeIdentityPatternGraphic>();
                                var number = Label(row, "Identity number");
                                Check(swatch.activeSelf && painted.Pattern == UiIdentityPattern.Diamonds && number.text == "92" &&
                                    number.rectTransform.anchoredPosition.x >= swatch.transform.anchoredPosition.x + swatch.transform.sizeDelta.x &&
                                    number.color == ColorOf(colors.GetPair(UiPaintRole.Surface).On),
                                    "The speaker swatch uses the resolved pattern and a separate contrasting identity number.");
                                var other = VisibleRows(view, scheme == TopiaForgeScheme.Hud)[1];
                                Check(Label(other, "Identity number").text == "?" && Label(other, "Log time").text == "1:40",
                                    "The retained unknown identity is visible with a number fallback and short invariant time.");

                                var tags = row.transform.Children.Where(child => child.Name == "Log tag" && child.activeSelf).ToArray();
                                Check(tags.Length == 2, "Both declared tags are painted.");
                                Tag(tags[0], "PhAsE", colors.GetPair(UiPaintRole.Accent));
                                Tag(tags[1], "ArRiVeD", colors.GetPair(UiPaintRole.Success));
                                Check(tags[0].transform.anchoredPosition.x > text.rectTransform.anchoredPosition.x + text.rectTransform.sizeDelta.x &&
                                    tags[1].transform.anchoredPosition.x > tags[0].transform.anchoredPosition.x + tags[0].transform.sizeDelta.x,
                                    "The message and complete tags never overlap in the admitted row.");
                                var last = VisibleRows(view, scheme == TopiaForgeScheme.Hud)[2];
                                Check(!last.Find("Identity swatch").activeSelf && !Label(last, "Log speaker").gameObject.activeSelf &&
                                    last.transform.Children.Where(child => child.Name == "Log tag").All(child => !child.activeSelf),
                                    "A reused row omits absent speaker, swatch and tags.");

                                var fill = view.Go.Find("Log fill").GetComponent<TopiaForgeRoundedImage>();
                                var boundary = view.Go.Find("Log boundary").GetComponent<TopiaForgeRoundedImage>();
                                var shadow = view.Go.Find("Log shadow").GetComponent<TopiaForgeRoundedImage>();
                                Check(fill.ResolvedCornerRadius == descriptor.Shape.Small && boundary.ResolvedBorderWidth == 3f &&
                                    shadow.enabled == !contrast && boundary.color == ColorOf(colors.ResolveBoundary(UiPaintRole.Raised)),
                                    "The authored Log component frame remains contrast-correct against the resolved backdrop.");
                            }
                        }
                        finally { CultureInfo.CurrentCulture = oldCulture; }
                    }

                    private static void WindowReusesRowsAndScrollsFromOwnInput()
                    {
                        var view = Create(new UiLog(Entries(0, 512), visibleRows: 4));
                        var size = Fit(view);
                        var scroll = view.Go.Find("Scroll");
                        var input = scroll.GetComponent<TopiaForgeLogInput>();
                        var clip = scroll.GetComponent<ScrollRect>();
                        var content = clip.content.gameObject;
                        var pool = content.transform.Children.ToArray();
                        Check(view.RowOffset == 508d && pool.Length == 5 && Texts(view, false).SequenceEqual(Names(508, 4)),
                            "A 512-entry window allocates only its four visible row views and one partial row.");
                        Check(clip.viewport.gameObject.TryGet<RectMask2D>() != null &&
                            !clip.horizontal && clip.vertical && !clip.inertia && input.interactable &&
                            clip.verticalScrollbar.navigation.mode == Navigation.Mode.None &&
                            !content.GetComponent<VerticalLayoutGroup>().enabled && !content.GetComponent<ContentSizeFitter>().enabled,
                            "The actual kit scroll view provides the clip and has one keyboard target without scroll inertia.");

                        var ring = scroll.Find("Focus ring");
                        var focus = input.GetComponent<TopiaForgeControlFocusEvents>();
                        focus.OnSelect(new BaseEventData());
                        Check(ring.activeSelf, "The focused log paints the normal kit focus ring.");
                        focus.OnDeselect(new BaseEventData());
                        Check(!ring.activeSelf, "The log clears the ring when focus moves away.");

                        var step = new AxisEventData { moveDir = MoveDirection.Up };
                        input.OnMove(step);
                        Check(step.used && view.RowOffset == 507d && input.BaseMoves == 0 &&
                            Texts(view, false).SequenceEqual(Names(507, 4)), "A key move scrolls one row and keeps focus inside the log.");
                        view.SetRowOffset(0d);
                        step = new AxisEventData { moveDir = MoveDirection.Up };
                        input.OnMove(step);
                        Check(!step.used && input.BaseMoves == 1 && view.RowOffset == 0d, "At the scroll edge focus can continue to its next control.");
                        TopiaForgeInputOwnership.SharedKeysReachTheGame = true;
                        try
                        {
                            step = new AxisEventData { moveDir = MoveDirection.Down };
                            input.OnMove(step);
                            Check(!step.used && view.RowOffset == 0d, "A shared move that gameplay owns does not scroll the log.");
                            TopiaForgeInputOwnership.TakenY = -1f;
                            input.OnMove(step);
                            Check(step.used && view.RowOffset == 1d, "The window still scrolls on keyboard input that the kit owns.");
                        }
                        finally
                        {
                            TopiaForgeInputOwnership.TakenY = 0f;
                            TopiaForgeInputOwnership.SharedKeysReachTheGame = false;
                        }

                        var rowHeight = ((float)size.Height - 16f) / 4f;
                        var update = Tick(input);
                        clip.content.anchoredPosition = new Vector2(0f, 150.25f * rowHeight);
                        update();
                        Check(Math.Abs(view.RowOffset - 150.25d) < .0001d &&
                            Texts(view, false).SequenceEqual(Names(150, 5)) && pool.SequenceEqual(clip.content.Children),
                            "Fractional wheel or scrollbar positions rebind the bounded row pool without remaking it.");
                    }

                    private static void LongRowsKeepReadableTextAndEveryCue()
                    {
                        var descriptor = Parse(Palette);
                        var longEntry = new UiLogEntry(3_600_000_009d, new string('W', 256),
                            new UiSpeaker(new string('N', 32), new UiIdentityRef("harbor")),
                            tags: new[] { new UiLogTag(new string('A', 24)), new UiLogTag(new string('B', 24), UiPaintRole.Accent) },
                            id: "long");
                        var entries = new[] { new UiLogEntry(0d, "Earlier", id: "earlier"), longEntry,
                            new UiLogEntry(3_600_000_010d, "Later", id: "later") };
                        var log = new UiLog(entries, visibleRows: 2);
                        var window = Create(log, descriptor: descriptor, scale: 2f);
                        var fit = window.Measure(360f);
                        Check(fit.Width == 360f && window.Apply(360f, (float)fit.Height),
                            "A long window locates its native viewport within the available width.");
                        var scroll = window.Go.Find("Scroll");
                        var clip = scroll.GetComponent<ScrollRect>();
                        var input = scroll.GetComponent<TopiaForgeLogInput>();
                        var row = VisibleRows(window, false)[0];
                        var message = Label(row, "Log text");
                        var fontSize = message.fontSize;
                        Check(clip.horizontal && clip.vertical && message.text == longEntry.Text && fontSize >= 20f &&
                            message.textWrappingMode == TextWrappingModes.NoWrap && message.overflowMode == TextOverflowModes.Overflow &&
                            message.rectTransform.sizeDelta.x > 360f && input.interactable,
                            "A two-axis native scroller keeps the complete long line at the original readable body size.");

                        TopiaForgeInputOwnership.SharedKeysReachTheGame = true;
                        try
                        {
                            var step = new AxisEventData { moveDir = MoveDirection.Right };
                            input.OnMove(step);
                            Check(!step.used && window.HorizontalOffset == 0f, "A shared right arrow owned by gameplay cannot scroll the log.");
                            TopiaForgeInputOwnership.TakenX = 1f;
                            step = new AxisEventData { moveDir = MoveDirection.Right };
                            input.OnMove(step);
                            Check(step.used && window.HorizontalOffset > 0f,
                                "A right arrow taken for the viewer's log reveals the rest of the line.");
                        }
                        finally
                        {
                            TopiaForgeInputOwnership.TakenX = 0f;
                            TopiaForgeInputOwnership.SharedKeysReachTheGame = false;
                        }
                        for (var index = 0; index < 40 && window.MoveColumns(1); index++) { }
                        var lastTag = row.transform.Children.Last(child => child.Name == "Log tag");
                        var lastEdge = lastTag.transform.anchoredPosition.x + lastTag.transform.sizeDelta.x - window.HorizontalOffset;
                        Check(lastEdge <= 332.01f && lastEdge - lastTag.transform.sizeDelta.x >= 0f &&
                            Label(lastTag, "Log tag label").text == longEntry.Tags[1].Label,
                            "The horizontal endpoint reveals the full trailing tag.");

                        window.SetRowOffset(.25d);
                        var oldHorizontal = window.HorizontalOffset;
                        var replacement = Create(new UiLog(entries.Append(new UiLogEntry(3_600_000_011d, "Appended", id: "next")),
                            visibleRows: 2), descriptor: descriptor, scale: 2f);
                        Check(replacement.Apply(360f, (float)fit.Height, window) && replacement.RowOffset == .25d &&
                            replacement.HorizontalOffset == oldHorizontal,
                            "Append preserves the fractional vertical anchor and the independent horizontal position.");
                        var layoutRequests = TMP_Text.LayoutRequests;
                        var bytes = AllocationProbe.Measure("settled horizontal log", () =>
                        {
                            replacement.UpdateViewport();
                            replacement.Apply(360f, (float)fit.Height);
                        }, 4096, 32);
                        Check(bytes == 0 && TMP_Text.LayoutRequests == layoutRequests,
                            "An overwide log remains allocation-free and avoids new measurements while settled.");

                        var hud = Create(log, hud: true, descriptor: descriptor, contrast: true, scale: 2f);
                        var height = (float)hud.Measure(240f).Height;
                        Check(hud.Apply(240f, height) && !hud.MoveColumns(1), "A narrow HUD reserves its cues and has no scroll action.");
                        row = VisibleRows(hud, true)[0];
                        message = Label(row, "Log text");
                        var speaker = Label(row, "Log speaker");
                        var time = Label(row, "Log time");
                        var number = Label(row, "Identity number");
                        var tags = row.transform.Children.Where(child => child.Name == "Log tag" && child.activeSelf).ToArray();
                        Check(message.fontSize == fontSize && message.text == longEntry.Text &&
                            message.overflowMode == TextOverflowModes.Ellipsis && speaker.overflowMode == TextOverflowModes.Ellipsis &&
                            time.overflowMode == TextOverflowModes.Ellipsis &&
                            speaker.text == longEntry.Speaker!.Name + ":" && time.text == log.ElapsedAt(1),
                            "The HUD ellipsizes long body, speaker and time at readable size and retains their full labels.");
                        Check(row.Find("Identity swatch").activeSelf && number.text == "92" &&
                            number.overflowMode == TextOverflowModes.Overflow && tags.Length == 2 &&
                            tags.Select(tag => Label(tag, "Log tag label").text).SequenceEqual(longEntry.Tags.Select(tag => tag.Label)) &&
                            tags.All(tag => Label(tag, "Log tag label") is { overflowMode: TextOverflowModes.Ellipsis } label &&
                                label.rectTransform.sizeDelta.x > 0f),
                            "The HUD keeps its full identity cue and reserves space for both authored tag cues.");
                        Check(!hud.Apply(70f, height) && ReferenceEquals(VisibleRows(hud, true)[0], row) &&
                            message.text == longEntry.Text, "A HUD too narrow for its cues leaves the admitted paint intact.");
                    }

                    private static void ReplacementKeepsAnchorAndPriorTree()
                    {
                        var old = Create(new UiLog(Entries(0, 9), visibleRows: 3));
                        Fit(old);
                        Check(old.RowOffset == 6d, "Initial windows start at the newest edge.");
                        old.SetRowOffset(2.25d);
                        var oldView = VisibleRows(old, false);
                        var next = Create(new UiLog(Entries(1, 10), visibleRows: 3));
                        var nextSize = next.Measure(800f);
                        Check(!next.Apply(800f, (float)nextSize.Height - 1f, old) && Rows(next, false).transform.Children.Count == 0 &&
                            old.RowOffset == 2.25d && oldView.SequenceEqual(VisibleRows(old, false)),
                            "A non-fitting candidate neither builds live rows nor mutates the admitted viewport.");
                        Check(next.Apply(800f, (float)nextSize.Height, old) && next.RowOffset == 1.25d &&
                            Texts(next, false).SequenceEqual(Names(2, 4)) && oldView.SequenceEqual(VisibleRows(old, false)),
                            "Staging a replacement anchors the first stable id and its fractional row position.");
                        old.SetRowOffset(double.PositiveInfinity);
                        var appended = Create(new UiLog(Entries(0, 10), visibleRows: 3));
                        Fit(appended, old);
                        Check(appended.RowOffset == 7d && Texts(appended, false).SequenceEqual(Names(7, 3)),
                            "A reader at the newest edge follows appended entries.");

                        var reverse = Create(new UiLog(Entries(0, 10), visibleRows: 3, newestFirst: true));
                        Fit(reverse);
                        var latest = Create(new UiLog(Entries(0, 12), visibleRows: 3, newestFirst: true));
                        Fit(latest, reverse);
                        Check(latest.RowOffset == 0d && Texts(latest, false).SequenceEqual(Names(9, 3).Reverse()),
                            "Reversed logs follow the newest visual edge when appended.");
                        var offscreen = Create(new UiLog(new[] { new UiLogEntry(0d, new string('W', 70)) }.Concat(Entries(1, 7)), visibleRows: 3));
                        Check(offscreen.Measure(800f).Width > next.Measure(800f).Width,
                            "Admission measures reachable offscreen rows with their actual text style.");
                    }

                    private static void ResizingKeepsTheSameRowAnchor()
                    {
                        var entries = Entries(0, 13);
                        entries[1] = new UiLogEntry(1d, "Pilot report", new UiSpeaker("Pilot", new UiIdentityRef("harbor")),
                            tags: new[] { new UiLogTag("Ready", UiPaintRole.Success) }, id: "r1");
                        var descriptor = Parse(Palette);
                        var view = Create(new UiLog(entries, visibleRows: 3), descriptor: descriptor);
                        var originalSize = Fit(view);
                        view.SetRowOffset(1.5d);
                        var rows = VisibleRows(view, false);
                        var number = Label(rows[0], "Identity number");
                        var sizeBefore = number.fontSize;
                        view.Host.EffectiveUiScale = .75f;
                        var wideFace = new TMP_FontAsset { faceInfo = new FaceInfo(36f, 18f, 0f, 1f) };
                        view.Host.Theme = new TopiaForgeResolvedTheme(descriptor, TopiaForgeScheme.Paper, true)
                        {
                            RegisteredFont = _ => wideFace,
                        };
                        var changedSize = view.Measure((float)originalSize.Width);
                        Check(changedSize.Height > originalSize.Height &&
                            !view.Apply((float)originalSize.Width, (float)originalSize.Height) && sizeBefore == number.fontSize &&
                            view.RowOffset == 1.5d, "A changed theme cannot reflow the admitted viewport until the new rows fit.");
                        Fit(view);
                        Check(view.RowOffset == 1.5d && rows.SequenceEqual(VisibleRows(view, false)) &&
                            number.fontSize > sizeBefore && !view.Go.Find("Log shadow").GetComponent<TopiaForgeRoundedImage>().enabled,
                            "Theme and readable-scale reflow reuse the same native rows and preserve the fractional anchor.");
                    }

                    private static void HudOnlyPaintsNewest()
                    {
                        foreach (var newestFirst in new[] { false, true })
                        {
                            var view = Create(new UiLog(Entries(0, 12), visibleRows: 3, newestFirst: newestFirst), hud: true);
                            Fit(view);
                            view.SetRowOffset(newestFirst ? double.PositiveInfinity : 0d);
                            Check(!view.Go.transform.Children.Any(child => child.Name == "Scroll") &&
                                Rows(view, true).transform.Children.Count == 3 && Texts(view, true).SequenceEqual(
                                    newestFirst ? Names(9, 3).Reverse() : Names(9, 3)), "A passive HUD always preserves its latest three rows and has no scroll path.");
                        }

                        var empty = Create(new UiLog(Array.Empty<UiLogEntry>()));
                        Fit(empty);
                        Check(Rows(empty, false).transform.Children.Count == 0 && !empty.Go.Find("Scroll").GetComponent<TopiaForgeLogInput>().interactable,
                            "An empty log is safe and has no focusable scroll action.");
                    }

                    private static void SettledWindowAllocatesNothing()
                    {
                        var view = Create(new UiLog(Entries(0, 40), visibleRows: 4));
                        var size = Fit(view);
                        var input = view.Go.Find("Scroll").GetComponent<TopiaForgeLogInput>();
                        var update = Tick(input);
                        view.SetRowOffset(14.5d);
                        var requests = TMP_Text.LayoutRequests;
                        var stops = input.GetComponent<ScrollRect>().MovementStops;
                        var bytes = AllocationProbe.Measure("native log", () =>
                        {
                            view.Measure((float)size.Width);
                            view.Apply((float)size.Width, (float)size.Height);
                            view.SetRowOffset(14.5d);
                            update();
                        }, 4_096, 32);
                        Check(bytes == 0 && requests == TMP_Text.LayoutRequests && stops == input.GetComponent<ScrollRect>().MovementStops,
                            "A settled log performs no allocation, fresh TMP measurement or scroll rebuild.");
                        Console.WriteLine("Native log: " + bytes + " bytes across 4,096 settled measures, reapplies and actual viewport ticks.");
                    }

                    private static TopiaForgeLogView Create(UiLog log, bool hud = false, UiThemeDescriptor? descriptor = null,
                        bool contrast = false, float scale = 1f)
                    {
                        var scheme = hud ? TopiaForgeScheme.Hud : TopiaForgeScheme.Paper;
                        var theme = new TopiaForgeResolvedTheme(descriptor ?? UiThemePackParser.Default, scheme, contrast);
                        var root = new TopiaForgeContainer(new UiHost(theme, scale), scheme, new GameObject("Log test"));
                        return new TopiaForgeLogView(root, log, hud, UiPaintRole.Raised);
                    }

                    private static UiLayoutExtent Fit(TopiaForgeLogView view, TopiaForgeLogView? previous = null)
                    {
                        var extent = view.Measure(800f);
                        var width = Math.Max(800f, (float)extent.Width);
                        Check(view.Apply(width, (float)extent.Height, previous), "The measured log fits its exact native arrangement.");
                        return new UiLayoutExtent(width, extent.Height);
                    }

                    private static GameObject Rows(TopiaForgeLogView log, bool hud) =>
                        hud ? log.Go.Find("Log rows") : log.Go.Find("Scroll").GetComponent<ScrollRect>().content.gameObject;
                    private static GameObject[] VisibleRows(TopiaForgeLogView log, bool hud) =>
                        Rows(log, hud).transform.Children.Where(row => row.activeSelf)
                            .OrderByDescending(row => row.transform.anchoredPosition.y).ToArray();
                    private static string[] Texts(TopiaForgeLogView log, bool hud) =>
                        VisibleRows(log, hud).Select(row => Label(row, "Log text").text).ToArray();
                    private static string[] Names(int first, int count) => Enumerable.Range(first, count)
                        .Select(i => "Row " + i.ToString(CultureInfo.InvariantCulture)).ToArray();
                    private static UiLogEntry[] Entries(int first, int count) => Enumerable.Range(first, count)
                        .Select(i => new UiLogEntry(i, "Row " + i.ToString(CultureInfo.InvariantCulture), id: "r" + i.ToString(CultureInfo.InvariantCulture)))
                        .ToArray();

                    private static TMP_Text Label(GameObject node, string name) => node.Find(name).GetComponent<TMP_Text>();
                    private static Color ColorOf(UiThemeColor value) => TopiaForgeResolvedTheme.ColorOf(value);
                    private static Action Tick(TopiaForgeLogInput input) =>
                        (Action)typeof(TopiaForgeLogInput).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance)!
                            .CreateDelegate(typeof(Action), input);
                    private static UiThemeDescriptor Parse(string json)
                    {
                        var parsed = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(json));
                        if (!parsed.TryGetValue(out var descriptor)) throw new InvalidOperationException(parsed.ErrorMessage);
                        return descriptor;
                    }

                    private static void Tag(GameObject view, string text, UiThemePair style)
                    {
                        var label = Label(view, "Log tag label");
                        var fill = view.Find("Log tag fill").GetComponent<TopiaForgeRoundedImage>();
                        Check(label.text == text && !label.richText && label.color == ColorOf(style.On) && fill.color == ColorOf(style.Fill),
                            "Each tag paints its own semantic fill and on-role with the original label.");
                    }

                    private static void Check(bool condition, string message)
                    {
                        if (!condition) throw new InvalidOperationException(message);
                    }
                }
            }
            """";
    }
}
