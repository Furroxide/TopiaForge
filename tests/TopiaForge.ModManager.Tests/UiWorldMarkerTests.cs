using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using TopiaForge.Mods;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiWorldMarkerTests
    {
        private static readonly UiLayoutRect Screen = new UiLayoutRect(0, 0, 1920, 1080);
        private static readonly UiWorldMarkerViewport Viewport = UiWorldMarkerViewport.ForScreen(Screen, 1);
        private static readonly UiWorldMarkerCamera Camera = new UiWorldMarkerCamera(Vec3.Zero, 0, 0);
        private static readonly UiLayoutExtent Label = new UiLayoutExtent(112, 36);
        private static readonly UiWorldMarkerRequest Request = UiWorldMarkerRequest.At(Vec3.Zero, "Relay", UiGlyph.Signal);
        private static readonly UiIdentityRef Identity = new UiIdentityRef("sky");

        internal static void Run(bool report)
        {
            Contract();
            RangeAndPaint();
            Occlusion();
            Edges();
            Overlap();
            DistanceText();
            SteadyFrames(report);
            if (report) Console.WriteLine("World marker contract and shared projection passed.");
        }

        private static void Contract()
        {
            var entity = new FixtureEntity();
            var marker = UiWorldMarkerRequest.For(entity, "<b>Relay</b>");
            Check(marker.Label == "<b>Relay</b>" && ReferenceEquals(marker.Entity, entity) &&
                marker.Position == Vec3.Zero && marker.Glyph == UiGlyph.Flag && marker.Tone == UiTone.Neutral &&
                marker.MaximumDistance == 250f && marker.DistanceShown && marker.EdgeArrow && !marker.ThroughWalls &&
                marker.Image == null && marker.Identity == null, "A marker uses the approved defaults and keeps literal author text.");
            var mask = new UiImageRef("fixture", "mask");
            var configured = marker.WithImage(mask).WithTone(UiTone.Accent).WithIdentity(Identity).WithMaximumDistance(1000)
                .WithDistanceShown(false).WithEdgeArrow(false).WithThroughWalls(true);
            Check(ReferenceEquals(configured.Entity, entity) && configured.Position == Vec3.Zero &&
                configured.Label == marker.Label && configured.Glyph == marker.Glyph && Equals(configured.Image, mask) &&
                configured.Tone == UiTone.Accent && Equals(configured.Identity, Identity) && configured.MaximumDistance == 1000 &&
                !configured.DistanceShown && !configured.EdgeArrow && configured.ThroughWalls &&
                marker.MaximumDistance == 250 && marker.Image == null && marker.EdgeArrow && !marker.ThroughWalls,
                "Marker copy methods preserve the anchor and unrelated options without mutating the original.");
            var detached = configured.WithPosition(new Vec3(9, 2, 12));
            Check(detached.Entity == null && detached.Position == new Vec3(9, 2, 12) &&
                detached.Image == mask && detached.Identity == Identity && detached.Tone == UiTone.Accent &&
                detached.ThroughWalls && configured.Entity == entity && ReferenceEquals(detached, detached.WithPosition(detached.Position)),
                "Moving a followed marker detaches the entity and preserves the entire presentation.");
            Check(detached.WithImage(null).WithIdentity(null).Image == null &&
                detached.WithIdentity(null).Identity == null, "A copied marker can clear either optional visual reference.");
            Check(Request.WithMaximumDistance(1f).MaximumDistance == 1f &&
                UiWorldMarkerRequest.At(Vec3.Zero, new string('r', 32)).Label.Length == 32 &&
                UiWorldMarkerRequest.At(Vec3.Zero, "🛰").Label == "🛰", "The exact range and UTF-16 label boundaries are admitted.");
            foreach (var label in new[] { "", "  ", new string('x', 33), "two\nlines", "\u202Etext", "\uD800" })
                CheckThrows<ArgumentException>(() => UiWorldMarkerRequest.At(Vec3.Zero, label), "Unbounded or invalid single-line marker text is refused.");
            CheckThrows<ArgumentNullException>(() => UiWorldMarkerRequest.At(Vec3.Zero, null!), "Null marker text is refused.");
            CheckThrows<ArgumentNullException>(() => UiWorldMarkerRequest.For(null!, "Relay"), "A followed marker needs an entity.");
            CheckThrows<ArgumentOutOfRangeException>(() => UiWorldMarkerRequest.At(new Vec3(float.NaN, 0, 0), "Relay"),
                "A fixed anchor must be finite.");
            CheckThrows<ArgumentOutOfRangeException>(() => configured.WithPosition(new Vec3(float.PositiveInfinity, 1f, 0f)),
                "A detached anchor must also be finite.");
            CheckThrows<ArgumentOutOfRangeException>(() => Request.WithTone((UiTone)7), "Undefined marker tones are refused.");
            CheckThrows<ArgumentOutOfRangeException>(() => UiWorldMarkerRequest.At(Vec3.Zero, "Relay", (UiGlyph)255),
                "Undefined marker glyphs are refused.");
            foreach (var meters in new[] { 0f, 1000.01f, float.NaN, float.PositiveInfinity })
                CheckThrows<ArgumentOutOfRangeException>(() => Request.WithMaximumDistance(meters), "Marker range remains finite and bounded.");
            Check(UiWorldMarkerProjection.MaximumMarkers == 32, "The shared owner pool limit is 32.");

            var legacy = new OlderUi();
            var local = ((IUiService)legacy).Markers;
            var targeted = ((IPlayerUi)legacy).Markers;
            Check(ReferenceEquals(local, targeted) && local.Add(marker).ErrorCode == ModErrorCode.Unavailable &&
                ReferenceEquals(local.Add(marker), targeted.Add(marker)), "Older implementations share a cached unavailable marker service.");
            const BindingFlags publicContract = BindingFlags.Public | BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static;
            foreach (var type in new[] { typeof(UiWorldMarkerRequest), typeof(IUiWorldMarker), typeof(IUiWorldMarkers) })
            {
                Check(type.GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3,
                    "Each public marker type has the K3 capability gate.");
                foreach (var member in type.GetMembers(publicContract).Where(member => member is PropertyInfo or MethodInfo { IsSpecialName: false }))
                    Check(member.GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3 &&
                        (member is not PropertyInfo property || property.SetMethod == null), "Marker members are gated and request properties are get-only.");
            }
            Check(typeof(IUiService).GetProperty(nameof(IUiService.Markers))!.GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3 &&
                typeof(IPlayerUi).GetProperty(nameof(IPlayerUi.Markers))!.GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3,
                "Both marker service entry points carry the K3 capability gate.");
        }

        private static void RangeAndPaint()
        {
            var exact = Place(new Vec3(0, 0, 1.5f));
            var near = Place(new Vec3(0, 0, 1.499f));
            var full = Place(new Vec3(0, 0, 200));
            var faded = Place(new Vec3(0, 0, 225));
            var far = Place(new Vec3(0, 0, 250));
            Check(!near.Visible && near.HiddenReason == "too near" && exact.Visible && exact.Opacity == 1f,
                "Only anchors inside the 1.5-metre near radius hide.");
            Check(full is { Visible: true, Opacity: 1f } && faded is { Visible: true, Opacity: .5f } &&
                !far.Visible && far.HiddenReason == "too far" && far.Opacity == 0f,
                "Distance fades from full through 80 percent to zero at the range limit.");
            Check(exact.GlyphBounds.Width == 28 && faded.GlyphBounds.Width == 28 &&
                exact.LabelBounds.Height == Label.Height && faded.LabelBounds.Height == Label.Height &&
                exact.X == 960 && exact.Y == 540 && exact.Glyph == UiGlyph.Signal && Viewport.LabelSize == 18,
                "Distance changes opacity while preserving the exact fixed glyph and Label size.");
            var screen = new UiLayoutRect(0, 0, 2560, 1440);
            var scaled = UiWorldMarkerViewport.ForScreen(screen, 2);
            var doubled = UiWorldMarkerProjection.Place(Request, Camera.Project(new Vec3(0, 0, 225), screen), scaled,
                new UiLayoutExtent(210, 54), false, false);
            Check(doubled.Visible && Approx(doubled.GlyphBounds.Width, 28d * (4d / 3d) * 2d) && Approx(scaled.LabelSize, 48) &&
                doubled.Opacity == .5f, "Markers follow screen scale times accessibility scale at the same distance.");
            var belowBaseline = UiWorldMarkerViewport.ForScreen(Screen, .75f);
            Check(belowBaseline.LabelSize == 18 && belowBaseline.GlyphSize == 28,
                "Meaningful marker text and glyphs keep the readable kit floor below UI scale one.");
            var nearRight = new UiWorldMarkerAnchor(20, 1860, 540, true, 1, 0);
            var right = UiWorldMarkerProjection.Place(Request, nearRight, Viewport, Label, false, false);
            Check(right is { Visible: true, OnEdge: false, X: 1860 } && right.LabelBounds.Right < right.GlyphBounds.X,
                "An onscreen marker keeps its projected glyph by placing the label inward near the right edge.");
            var descriptor = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(
                "{\"schema\":1,\"id\":\"marker-chrome\",\"components\":{\"badge\":{\"radius\":\"pill\",\"border\":\"thin\",\"shadow\":\"small\"}}}")).Value!;
            var badge = UiWorldMarkerProjection.LabelDecoration(descriptor, Label, highContrast: false);
            var highContrast = UiWorldMarkerProjection.LabelDecoration(descriptor, Label, highContrast: true);
            Check(badge.CornerRadius == Label.Height * .5 && badge.BorderWidth == 1 && badge.ShadowY == 4 &&
                highContrast.BorderWidth == 3 && highContrast.ShadowY == 0,
                "Marker label chrome uses the pack's Badge target with high contrast enforced.");
        }

        private static void Occlusion()
        {
            var target = new Vec3(0, 0, 15);
            var through = Request.WithThroughWalls(true);
            var blocked = Place(target, blocked: true);
            Check(!blocked.Visible && blocked.HiddenReason == "blocked" && Place(target, through, blocked: true).Visible &&
                UiWorldMarkerProjection.IsValidTarget(through, playerAvatar: false) &&
                !UiWorldMarkerProjection.IsValidTarget(through, playerAvatar: true),
                "Only an object marker may be admitted through walls and ignore onscreen occlusion.");
            Check(!Place(target, through, player: true, blocked: true).Visible &&
                Place(target, player: true, blocked: true).HiddenReason == "blocked" &&
                Place(target, player: true).Visible, "Geometry always hides an onscreen player marker.");
            foreach (var point in new[] { new Vec3(100, 0, 15), new Vec3(0, 0, -15) })
            {
                var player = Place(point, player: true, blocked: true);
                Check(!player.Visible && !player.OnEdge && player.HiddenReason == "player off screen" &&
                    UiWorldMarkerProjection.IsValidTarget(Request, playerAvatar: true),
                    "Player markers never produce an offscreen or rear cue.");
                Check(Place(point, blocked: true) is { Visible: true, OnEdge: true, Glyph: UiGlyph.Next } &&
                    !Place(point, Request.WithEdgeArrow(false), blocked: true).Visible,
                    "An object edge arrow remains eligible without an offscreen occlusion test.");
            }
        }

        private static void Edges()
        {
            var left = Place(new Vec3(-100, 0, 20));
            var right = Place(new Vec3(100, 0, 20));
            var top = Place(new Vec3(0, 100, 20));
            var bottom = Place(new Vec3(0, -100, 20));
            var rear = Place(new Vec3(30, 10, -20));
            var directRear = Place(new Vec3(0, 0, -35));
            var safe = Viewport.SafeArea;
            Check(Approx(left.ArrowDegrees, 180) && Approx(right.ArrowDegrees, 0) &&
                Approx(top.ArrowDegrees, 270) && Approx(bottom.ArrowDegrees, 90),
                "Each cardinal edge arrow points in its true screen direction.");
            Check(Approx(rear.ArrowDegrees, 341.565051, .001) && rear.X > Screen.Width / 2 &&
                Approx(directRear.ArrowDegrees, 90) && Approx(directRear.LabelBounds.Bottom, safe.Bottom),
                "Behind-camera arrows preserve signed lateral bearing and a straight rear target uses the lower edge.");
            Check(Approx(left.GlyphBounds.X, safe.X) && Approx(right.GlyphBounds.Right, safe.Right) &&
                Approx(top.LabelBounds.Y, safe.Y) && Approx(bottom.LabelBounds.Bottom, safe.Bottom) &&
                right.LabelBounds.Right < right.GlyphBounds.X && safe.Bottom < Screen.Bottom * .88d,
                "All edge rows reserve room for the whole label and subtitles while keeping the arrow outward.");
            var obstacle = new UiLayoutRect(safe.Right - 150, right.LabelBounds.Y - 3, 150, right.LabelBounds.Height + 6);
            var anchor = Camera.Project(new Vec3(100, 0, 20), Screen);
            var shifted = UiWorldMarkerProjection.Place(Request, anchor, Viewport, Label, false, false, new[] { obstacle });
            Check(shifted is { Visible: true, OnEdge: true, ArrowDegrees: 0f } &&
                Approx(shifted.GlyphBounds.Right, safe.Right) && !Extent(shifted).Intersects(obstacle) &&
                Extent(right).Intersects(obstacle), "An edge row slides around a HUD reservation without losing its signed direction.");
            var wholeEdge = new UiLayoutRect(safe.Right - 160, safe.Y, 160, safe.Height);
            var alternative = UiWorldMarkerProjection.Place(Request.WithIdentity(Identity), anchor, Viewport, Label, false, false, new[] { wholeEdge });
            Check(alternative is { Visible: true, OnEdge: true } && alternative.IdentityBounds.HasArea &&
                safe.Contains(Extent(alternative)) && !Extent(alternative).Intersects(wholeEdge) &&
                (Approx(Extent(alternative).Y, safe.Y) || Approx(Extent(alternative).Bottom, safe.Bottom)),
                "An entirely reserved edge uses the closest available edge and keeps the identity number.");
            Check(!UiWorldMarkerProjection.Place(Request, anchor, Viewport, Label, false, false, new[] { safe }).Visible,
                "A viewport fully occupied by HUD chrome has no marker slot.");
            var offset = new UiLayoutRect(333, 123, 1280, 720);
            var turned = new UiWorldMarkerCamera(new Vec3(5, 4, 3), 90, 0, 60);
            var pitched = new UiWorldMarkerCamera(Vec3.Zero, 0, 45, 60);
            Check(Approx(turned.Project(new Vec3(25, 4, 3), offset).X, 973) &&
                Approx(turned.Project(new Vec3(25, 4, 3), offset).Y, 483) &&
                Approx(pitched.Project(new Vec3(0, -10, 10), offset).Y, 483),
                "Fake camera projection honors viewport origin, yaw and positive camera pitch.");
            CheckThrows<ArgumentOutOfRangeException>(() => new UiWorldMarkerCamera(Vec3.Zero, float.NaN, 0),
                "A capture camera refuses a nonfinite rotation.");
            CheckThrows<ArgumentOutOfRangeException>(() => new UiWorldMarkerCamera(Vec3.Zero, 0, 0, 180),
                "A perspective capture needs a field of view strictly between zero and 180 degrees.");
        }

        private static void Overlap()
        {
            var near = Request.WithIdentity(Identity).WithPosition(new Vec3(0, 0, 30));
            var distant = Request.WithIdentity(new UiIdentityRef("orange")).WithPosition(new Vec3(0, 0, 60));
            var placements = new[]
            {
                Place(distant.Position, distant),
                Place(near.Position, near),
                Place(new Vec3(0, 0, 300)),
            };
            Span<int> indexed = stackalloc int[3];
            var count = UiWorldMarkerProjection.ResolveOverlap(placements, indexed);
            Check(count == 2 && indexed[0] == 0 && indexed[1] == 1 &&
                placements[0].GlyphOnly && placements[0].IdentityBounds.HasArea &&
                placements[0].Glyph == UiGlyph.Signal && !placements[1].GlyphOnly,
                "Farther overlapping labels demote to their visible glyph and number, drawing before nearer markers.");
            var otherViewer = new UiWorldMarkerCamera(new Vec3(0, 0, 100), 180, 0);
            placements[0] = UiWorldMarkerProjection.Place(distant, otherViewer.Project(distant.Position, Screen), Viewport, Label, false, false);
            placements[1] = UiWorldMarkerProjection.Place(near, otherViewer.Project(near.Position, Screen), Viewport, Label, false, false);
            UiWorldMarkerProjection.ResolveOverlap(placements, indexed);
            Check(!placements[0].GlyphOnly && placements[1].GlyphOnly && indexed[0] == 1 && indexed[1] == 0,
                "The same world markers are prioritized independently by each viewer's distance.");
            placements[0] = PlaceAtX(320, 4);
            placements[1] = PlaceAtX(400, 6);
            placements[2] = PlaceAtX(480, 8);
            UiWorldMarkerProjection.ResolveOverlap(placements, indexed);
            Check(!placements[0].GlyphOnly && placements[1].GlyphOnly && !placements[2].GlyphOnly,
                "A demoted label cannot hide a farther label that no longer overlaps.");
            placements[1] = PlaceAtX(320, 4);
            UiWorldMarkerProjection.ResolveOverlap(placements, indexed);
            Check(!placements[0].GlyphOnly && placements[1].GlyphOnly && indexed[2] == 0,
                "Equal depth retains stable precedence with earlier markers drawn last.");

            static UiWorldMarkerPlacement PlaceAtX(double x, float distance) => UiWorldMarkerProjection.Place(
                Request, new UiWorldMarkerAnchor(distance, x, 500, true, 0, 0), Viewport, Label, false, false);
        }

        private static void DistanceText()
        {
            var formatter = new UiWorldMarkerDistanceText();
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                var meters = formatter.Format(999, false);
                Check(meters == "999 m" && ReferenceEquals(meters, formatter.Format(999.9f, false)) &&
                    formatter.Format(1000, false) == "1.0 km" && formatter.Format(1200, false) == "1.2 km",
                    "Distance formatting switches at 1,000 metres and uses invariant one-decimal kilometres.");
                Check(formatter.Format(18, true) == "18 M" && formatter.Format(1000, true) == "1.0 KM",
                    "Distance strings follow the viewer's Label case.");
            }
            finally { CultureInfo.CurrentCulture = culture; }
        }

        private static void SteadyFrames(bool report)
        {
            var edgePosition = new Vec3(180, 0, 120);
            var position = new Vec3(0, 0, 225);
            var request = Request.WithIdentity(Identity);
            var reservations = new[] { new UiLayoutRect(Viewport.SafeArea.Right - 130, 510, 130, 60) };
            var placements = new UiWorldMarkerPlacement[2];
            var draws = new int[placements.Length];
            var formatter = new UiWorldMarkerDistanceText();
            var expected = formatter.Format(225, false);
            var stable = false;
            var bytes = AllocationProbe.Measure("settled world marker camera, overlap, and distance", () =>
            {
                placements[0] = UiWorldMarkerProjection.Place(request, Camera.Project(edgePosition, Screen), Viewport, Label, false, false, reservations);
                placements[1] = UiWorldMarkerProjection.Place(request, Camera.Project(position, Screen), Viewport, Label, false, false, reservations);
                UiWorldMarkerProjection.ResolveOverlap(placements, draws);
                stable = ReferenceEquals(expected, formatter.Format(225, false));
            }, 10_000, 256);
            Check(bytes == 0 && stable && placements.All(marker => marker.Visible) && placements[0].OnEdge,
                "Settled placement, draw order and distance formatting allocate no memory.");
            if (report) Console.WriteLine("Settled world markers allocated " + bytes + " bytes over 10000 frames.");
        }

        private static UiLayoutRect Extent(UiWorldMarkerPlacement placement)
        {
            var glyph = placement.GlyphBounds;
            var label = placement.LabelBounds;
            var left = Math.Min(glyph.X, label.X);
            var top = Math.Min(glyph.Y, label.Y);
            return new UiLayoutRect(left, top, Math.Max(glyph.Right, label.Right) - left,
                Math.Max(glyph.Bottom, label.Bottom) - top);
        }

        private static UiWorldMarkerPlacement Place(Vec3 at, UiWorldMarkerRequest? request = null, bool player = false, bool blocked = false) =>
            UiWorldMarkerProjection.Place(request ?? Request, Camera.Project(at, Screen), Viewport, Label, player, blocked);

        private static bool Approx(double first, double second, double delta = .0001) => Math.Abs(first - second) <= delta;

        private static void Check(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException(message);
        }

        private static void CheckThrows<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException(message);
        }

        private sealed class OlderUi : IUiService, IPlayerUi
        {
            public UiAccessibilityPreferences Accessibility => throw new NotSupportedException();
            public OperationResult<UiAccessibilityPreferences> ApplyAccessibility(UiAccessibilityPreferences preferences) => throw new NotSupportedException();
            public OperationResult<IUiSurface> CreateSurface(UiSurfaceRequest request) => throw new NotSupportedException();
            public OperationResult<IUiModal> ShowModal(UiModalRequest request, Action<bool> completed) => throw new NotSupportedException();
            public OperationResult<bool> ShowToast(string message, UiTone tone) => throw new NotSupportedException();
        }

        private sealed class FixtureEntity : IEntity
        {
            public string Id => "entity";
            public string Name => "Relay";
            public bool IsAlive => true;
            public Vec3 Position => new Vec3(0, 0, 50);
        }
    }
}
