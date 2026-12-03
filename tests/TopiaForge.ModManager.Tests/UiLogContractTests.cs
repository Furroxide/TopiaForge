using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using TopiaForge.Mods;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiLogContractTests
    {
        internal static void Run(bool report)
        {
            ConstructionCopiesAndBoundsTheInput();
            PlainTextAndVersionMarkers();
            ElapsedLabelsStayInvariant();
            AppendAndEvictionRetainTheViewer();
            ReversalAndMissingAnchorsStayDeterministic();
            UnkeyedCopiesKeepAuthorPosition();
            HudAndSettledReadsAllocateNothing();
            if (report) Console.WriteLine("K3 UiLog passed immutable contracts, exact invariant times, retained anchors, HUD projection and 4,096 settled frames at 0 B.");
        }

        private static void ConstructionCopiesAndBoundsTheInput()
        {
            var tag = new UiLogTag("Ready", UiPaintRole.Success);
            var tags = new List<UiLogTag> { tag, new UiLogTag("<b>Literal</b>") };
            var speaker = new UiSpeaker("Sam", new UiIdentityRef("sky"));
            var entry = new UiLogEntry(-3.5d, "Ready", speaker, UiTone.Primary, tags, "Exact key");
            tags[0] = new UiLogTag("Changed");
            var source = new List<UiLogEntry> { entry, new UiLogEntry(-5d, "Earlier clock", id: "exact key") };
            var log = new UiLog(source, origin: -4d, visibleRows: 2, newestFirst: true, id: "log");
            source.Reverse();
            Check(log is { Id: "log", Origin: -4d, VisibleRows: 2, NewestFirst: true } &&
                ReferenceEquals(log.Entries[0], entry) && ReferenceEquals(entry.Tags[0], tag) &&
                ReferenceEquals(entry.Speaker, speaker) && entry.Tone == UiTone.Primary && entry.At == -3.5d &&
                entry.Id == "Exact key" && log.Entries[1].At == -5d,
                "Input lists are snapshotted and visual reversal never changes author order or exact IDs.");
            Throws<NotSupportedException>(() => ((IList<UiLogEntry>)log.Entries)[0] = source[0]);
            Throws<NotSupportedException>(() => ((IList<UiLogTag>)entry.Tags)[0] = tags[0]);

            var empty = new UiLog(Array.Empty<UiLogEntry>());
            Check(empty is { Entries.Count: 0, VisibleRows: 6, Origin: 0d, NewestFirst: false } &&
                new UiLogEntry(0d, "Ready") is { Tags.Count: 0, Id: null, Speaker: null, Tone: UiTone.Neutral },
                "Empty logs and optional entry fields use the approved defaults.");

            var same = new UiLogEntry(0d, "Same");
            var full = new UiLog(Enumerable.Repeat(same, 512), visibleRows: 20);
            Check(full.Entries.Count == 512 && full.VisibleRows == 20 &&
                new UiLogEntry(0d, "Exact", id: new string('a', 128)).Id!.Length == 128,
                "The full log, viewport, and entry ID bounds are inclusive.");
            var demanded = 0;
            IEnumerable<UiLogEntry> Unbounded()
            {
                while (true)
                {
                    demanded++;
                    yield return same;
                }
            }

            Throws<ArgumentOutOfRangeException>(() => new UiLog(Unbounded()));
            Check(demanded == 513, "An oversized sequence is refused after reading just one excess entry.");
            Throws<ArgumentNullException>(() => new UiLog(null!));
            Throws<ArgumentException>(() => new UiLog(new UiLogEntry[] { null! }));
            Throws<ArgumentException>(() => new UiLog(new[] { entry, new UiLogEntry(100d, "Changed", id: "Exact key") }));
            Throws<ArgumentException>(() => new UiLog(new[] { same }, id: " "));
            Throws<ArgumentOutOfRangeException>(() => new UiLog(new[] { same }, visibleRows: 0));
            Throws<ArgumentOutOfRangeException>(() => new UiLog(new[] { same }, visibleRows: 21));
            Throws<ArgumentOutOfRangeException>(() => new UiLogEntry(0d, "Too many tags", tags: new[] { tag, tag, tag }));
            Throws<ArgumentException>(() => new UiLogEntry(0d, "Null tag", tags: new UiLogTag[] { null! }));
            Throws<ArgumentException>(() => new UiLogEntry(0d, "Empty id", id: ""));
            Throws<ArgumentException>(() => new UiLogEntry(0d, "Long id", id: new string('a', 129)));
            Throws<ArgumentOutOfRangeException>(() => new UiLogEntry(0d, "Unknown tone", tone: (UiTone)7));
            foreach (var time in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity })
            {
                Throws<ArgumentOutOfRangeException>(() => new UiLogEntry(time, "Invalid time"));
                Throws<ArgumentOutOfRangeException>(() => new UiLog(new[] { same }, origin: time));
            }
        }

        private static void PlainTextAndVersionMarkers()
        {
            var text = new UiLogEntry(0d, "  <b>Ready</b>\r\n\t now\u202e   \uD800 ");
            Check(text.Text == "<b>Ready</b> now \uFFFD",
                "Log lines use chat sanitization and keep markup literal.");
            var clipped = new UiLogEntry(0d, new string('a', 254) + "\uD83D\uDE00z");
            Check(clipped.Text == new string('a', 254) + "\u2026",
                "A 256-unit log line clips with an ellipsis at a Unicode scalar boundary.");
            Throws<ArgumentNullException>(() => new UiLogEntry(0d, null!));
            Throws<ArgumentException>(() => new UiLogEntry(0d, " \t\r\n\u202e"));

            var literal = new UiLogTag("<b>Ready</b>", UiPaintRole.Accent);
            var identical = new UiLogTag("<b>Ready</b>", UiPaintRole.Accent);
            Check(literal.Equals(identical) && literal.Equals((object)identical) &&
                literal.GetHashCode() == identical.GetHashCode() && literal.Role == UiPaintRole.Accent &&
                !literal.Equals(new UiLogTag("<b>Ready</b>", UiPaintRole.Raised)) &&
                !literal.Equals(new UiLogTag("<b>ready</b>", UiPaintRole.Accent)) &&
                new UiLogTag(new string('a', 24)).Role == UiPaintRole.Surface,
                "Log tags compare ordinal literal text and semantic paint together.");
            Throws<ArgumentNullException>(() => new UiLogTag(null!));
            Throws<ArgumentException>(() => new UiLogTag(new string('a', 25)));
            Throws<ArgumentException>(() => new UiLogTag(" 	 "));
            Throws<ArgumentException>(() => new UiLogTag("Ready\nNext"));
            Throws<ArgumentOutOfRangeException>(() => new UiLogTag("Unknown role", (UiPaintRole)9));

            foreach (var type in new[] { typeof(UiLogTag), typeof(UiLogEntry), typeof(UiLog) })
            {
                Check(K3(type) && type.GetConstructors().Length == 1 && K3(type.GetConstructors()[0]),
                    "Each approved log type and its constructor carry the K3 marker.");
                foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    Check(K3(property) && property.SetMethod == null, "Every new log property is marked K3 and immutable.");
            }
            Check(typeof(UiLogTag).GetProperties().Length == 0 && K3(typeof(UiLogTag).GetMethod(nameof(UiLogTag.Equals),
                new[] { typeof(UiLogTag) })!), "Tag value access stays internal while equality is part of the K3 public contract.");
        }

        private static void ElapsedLabelsStayInvariant()
        {
            var before = CultureInfo.CurrentCulture;
            var culture = (CultureInfo)CultureInfo.GetCultureInfo("ar-SA").Clone();
            culture.DateTimeFormat.TimeSeparator = ".";
            try
            {
                CultureInfo.CurrentCulture = culture;
                var normal = new UiLog(new[]
                {
                    new UiLogEntry(-1d, "Before origin"),
                    new UiLogEntry(9.875d, "Just before one second"),
                    new UiLogEntry(68.75d, "Just before a minute"),
                    new UiLogEntry(69d, "At a minute"),
                    new UiLogEntry(3608.99d, "Just before an hour"),
                    new UiLogEntry(3609d, "At an hour"),
                    new UiLogEntry(3669d, "One minute after an hour"),
                }, origin: 9d);
                var expected = new[] { "0:00", "0:00", "0:59", "1:00", "59:59", "1:00:00", "1:01:00" };
                for (var index = 0; index < expected.Length; index++)
                    Check(normal.ElapsedAt(index) == expected[index], "Elapsed labels floor seconds and switch format on the hour.");

                const double exactLarge = 9007199254740992d;
                var high = new UiLog(new[] { new UiLogEntry(exactLarge, "Large") }, origin: -1d);
                Check(ParseElapsed(high.ElapsedAt(0)) == (BigInteger.One << 53) + 1,
                    "A large finite label retains the low second lost by direct double subtraction.");
                var fraction = new UiLog(new[] { new UiLogEntry(exactLarge, "Borrow") }, origin: 0.25d);
                Check(ParseElapsed(fraction.ElapsedAt(0)) == (BigInteger.One << 53) - 1,
                    "A fractional origin borrows one second from a large integer duration.");
                var extremes = new UiLog(new[] { new UiLogEntry(double.MaxValue, "Extremes") }, origin: -double.MaxValue);
                var max = (BigInteger.One << 1024) - (BigInteger.One << 971);
                Check(ParseElapsed(extremes.ElapsedAt(0)) == 2 * max &&
                    UiLogFormatting.Elapsed(-double.MaxValue, double.MaxValue) == "0:00",
                    "Opposing finite extremes produce bounded invariant text and floor negative time to zero.");

                var saved = normal.ElapsedAt(6);
                UiClockBinding.Bind(normal, "first");
                UiClockBinding.Bind(normal, "next");
                Check(UiClockBinding.IsCurrent(normal, "next") && ReferenceEquals(saved, normal.ElapsedAt(6)),
                    "A log timestamp stays an unbound static label across epochs.");
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        }

        private static void AppendAndEvictionRetainTheViewer()
        {
            var old = MakeLog(0, 8);
            var grown = MakeLog(0, 10);
            var rolling = MakeLog(2, 8, namePrefix: "Revised");
            Check(UiLogScroll.Replace(null, old, -1d) == 5d && UiLogScroll.Replace(old, grown, 5d) == 7d &&
                UiLogScroll.Replace(old, rolling, 5d) == 5d,
                "The newest edge follows appends, including a full log that evicts earlier entries.");
            Check(UiLogScroll.Replace(old, grown, 2.25d) == 2.25d &&
                UiLogScroll.Replace(old, rolling, 2.25d) == .25d,
                "Retained stable IDs preserve fractional scroll despite eviction and changed text.");
            var reversed = MakeLog(0, 8, newestFirst: true);
            var reversedGrown = MakeLog(0, 10, newestFirst: true);
            Check(UiLogScroll.Replace(reversed, reversedGrown, 0d) == 0d &&
                UiLogScroll.Replace(reversed, reversedGrown, 2.25d) == 4.25d,
                "Reverse display follows additions at the top while a reader above older entries stays anchored.");
            Check(UiLogScroll.Replace(old, grown, 4.99999d) == 7d && UiLogScroll.Replace(old, grown, 4.99d) == 4.99d,
                "Native float rounding at the newest edge preserves the pin without following an actual scroll away.");
        }

        private static void ReversalAndMissingAnchorsStayDeterministic()
        {
            var old = MakeLog(0, 8);
            var missingFirst = new UiLog(old.Entries.Where(entry => entry.Id != "2"), visibleRows: 3);
            var lost = MakeLog(30, 5, visibleRows: 4);
            var flipped = MakeLog(0, 8, newestFirst: true);
            Check(UiLogScroll.Replace(old, missingFirst, 2.25d) == 1.25d &&
                UiLogScroll.Replace(old, lost, 2.25d) == 1d,
                "A removed first row keeps the next visible anchor at the same position or clamps the prior offset.");
            Check(UiLogScroll.Replace(old, flipped, 2.25d) == 2.75d &&
                UiLogScroll.Replace(old, flipped, 5d) == 0d,
                "Reversing the visual order mirrors the same visible entries and fractional positioning.");
            Check(UiLogScroll.Visible(old, 2.25d) == (2, 4) &&
                UiLogScroll.Visible(old, double.PositiveInfinity) == (5, 3) &&
                UiLogScroll.Visible(old, double.NegativeInfinity) == (0, 3) &&
                UiLogScroll.Visible(old, double.NaN) == (5, 3),
                "Viewport ranges cover partial rows and bound transient scroll positions.");
        }

        private static void UnkeyedCopiesKeepAuthorPosition()
        {
            UiLog Unkeyed(int count) => new UiLog(Enumerable.Range(0, count)
                .Select(index => new UiLogEntry(index, "Entry " + index, new UiSpeaker("Sam"),
                    tags: new[] { new UiLogTag("Status", UiPaintRole.Raised) })), visibleRows: 3, newestFirst: true);
            Check(UiLogScroll.Replace(Unkeyed(8), Unkeyed(10), 2.25d) == 4.25d,
                "Re-decoded unkeyed content reuses its author position across an ordinary append.");

            var first = new UiLogEntry(1d, "Same content");
            var second = new UiLogEntry(1d, "Same content");
            var original = new UiLog(new[] { first, second, new UiLogEntry(2d, "End") }, visibleRows: 1);
            var reordered = new UiLog(new[] { second, first, original.Entries[2] }, visibleRows: 1);
            Check(UiLogScroll.Replace(original, reordered, 1d) == 0d,
                "An unchanged immutable entry is preferred over a duplicate unkeyed display value.");
        }

        private static void HudAndSettledReadsAllocateNothing()
        {
            var full = MakeLog(0, 512, visibleRows: 20);
            var reversed = MakeLog(0, 512, newestFirst: true, visibleRows: 20);
            var replacement = MakeLog(0, 512, visibleRows: 20, namePrefix: "Updated");
            Check(UiLogScroll.Visible(full, 18d, hud: true) == (492, 20) &&
                UiLogScroll.Visible(reversed, 18d, hud: true) == (0, 20) &&
                UiLogScroll.EntryIndex(reversed, 0) == 511 &&
                UiLogScroll.EntryIndex(reversed, 19) == 492 &&
                UiLogScroll.Replace(full, reversed, 18d, hud: true) == 0d,
                "HUD logs reveal just the newest rows in either orientation and ignore scroll input.");
            var hud = new UiSurfaceRequest("log", "Log", "", UiSurfaceKind.Hud, 480f, 340f, full);
            Check(ReferenceEquals(hud.Content, full), "A presentation-only log is admissible in a HUD.");

            var elapsed = replacement.ElapsedAt(313);
            var bytes = AllocationProbe.Measure("settled UiLog viewport, anchor and time label", () =>
            {
                var offset = UiLogScroll.Replace(full, replacement, 313.5d);
                var visible = UiLogScroll.Visible(replacement, offset);
                var index = UiLogScroll.EntryIndex(replacement, visible.First);
                Check(offset == 313.5d && visible == (313, 21) &&
                    ReferenceEquals(replacement.ElapsedAt(index), elapsed) &&
                    UiLogScroll.Replace(replacement, replacement, offset) == offset,
                    "A settled viewport keeps its anchor and returns the cached timestamp string.");
            }, frames: 4096, warmups: 128);
            Check(bytes == 0, "Retained anchors and labels allocate zero bytes at rest.");
        }

        private static UiLog MakeLog(int first, int count, bool newestFirst = false, int visibleRows = 3, string namePrefix = "Entry") =>
            new UiLog(Enumerable.Range(first, count).Select(index =>
                new UiLogEntry(index, namePrefix + " " + index, id: index.ToString(CultureInfo.InvariantCulture))),
                visibleRows: visibleRows, newestFirst: newestFirst);

        private static BigInteger ParseElapsed(string value)
        {
            var fields = value.Split(':');
            Check(fields.Length == 3 && fields[1].Length == 2 && fields[2].Length == 2 &&
                fields.All(field => field.Length > 0 && field.All(c => c is >= '0' and <= '9')),
                "Long elapsed labels use invariant digits and separate two-digit minute and second fields.");
            return BigInteger.Parse(fields[0], CultureInfo.InvariantCulture) * 3600 +
                int.Parse(fields[1], CultureInfo.InvariantCulture) * 60 + int.Parse(fields[2], CultureInfo.InvariantCulture);
        }

        private static bool K3(MemberInfo member) =>
            member.GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3;

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
        }
    }
}
