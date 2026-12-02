using System;
using System.Collections.Generic;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiWorldMarkerGalleryTests
    {
        private static void CheckBoard(WorldMarkerGalleryPage page, IReadOnlyList<UiCapturedMarker> observations, bool survival)
        {
            UiCapturedMarker Find(string label) => observations.Single(marker => marker.Label == label);
            switch (page)
            {
                case WorldMarkerGalleryPage.Survey:
                    Check(Find(WorldMarkerGalleryPages.SurveyRelay) is { Visible: true, Opacity: 1f, GlyphOnly: false } relay &&
                        relay.DistanceText?.EndsWith(survival ? " M" : " m", StringComparison.Ordinal) == true &&
                        relay.IdentityNumber == (survival ? 4 : 2),
                        "The survey relay keeps its distance and the current palette's number badge.");
                    Check(Find(WorldMarkerGalleryPages.FadingBeacon) is { Visible: true, Opacity: > .41f and < .60f, GlyphOnly: false },
                        "The fading beacon dims by distance without losing its text.");
                    Check(Find(WorldMarkerGalleryPages.NearPoint) is { Visible: false, HiddenReason: "too near" } &&
                        Find(WorldMarkerGalleryPages.OutOfRange) is { Visible: false, HiddenReason: "too far" },
                        "The marker preview checks both distance cutoffs.");
                    Check(Find(WorldMarkerGalleryPages.PrimaryRelay) is { Visible: true, GlyphOnly: false } &&
                        Find(WorldMarkerGalleryPages.ReserveRelay) is { Visible: true, GlyphOnly: true } reserve &&
                        reserve.IdentityNumber == (survival ? 4 : 2),
                        "The farther overlapping relay keeps the glyph and number while its label yields.");
                    break;
                case WorldMarkerGalleryPage.Directions:
                    Direction(WorldMarkerGalleryPages.LeftArrow, 180f);
                    Direction(WorldMarkerGalleryPages.RightArrow, 0f);
                    Direction(WorldMarkerGalleryPages.TopArrow, 270f);
                    Direction(WorldMarkerGalleryPages.BottomArrow, 90f);
                    Direction(WorldMarkerGalleryPages.RearArrow, 305.218f);
                    break;
                case WorldMarkerGalleryPage.Walls:
                    Check(Find(WorldMarkerGalleryPages.Obscured) is { Visible: false, HiddenReason: "blocked" } &&
                        Find(WorldMarkerGalleryPages.Clear) is { Visible: true, OnEdge: false, DistanceText.Length: > 0 },
                        "The wall hides the ordinary beacon while the authorized object marker stays visible.");
                    break;
                case WorldMarkerGalleryPage.Palette:
                    Check(observations.Single() is { Visible: true } identity && identity.IdentityNumber == (survival ? 4 : 2),
                        "The retained marker starts with the authored palette number before the fallback switch.");
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(page));
            }

            void Direction(string label, float expected)
            {
                var direction = Find(label);
                var error = MathF.Abs(direction.ArrowDegrees - expected);
                Check(direction is { Visible: true, OnEdge: true, DistanceText.Length: > 0 } && MathF.Min(error, 360f - error) < 8f,
                    label + " points toward the authored anchor and retains its distance.");
            }
        }

        private static void AvatarChecks(FakeUiService ui, bool guest, Func<string, IReadOnlyList<UiCapturedMarker>> record)
        {
            var avatar = new FakeEntity("private-synthetic-id", "Private fixture display name", Origin + Forward * 18f);
            FollowMarkerAvatars(ui, target => ReferenceEquals(target, avatar));
            ui.SetLineOfSight((_, _) => !guest);
            var request = WorldMarkerGalleryPages.FollowAvatar(avatar);
            var pool = ((IUiService)ui).Markers;
            Check(pool.Add(request.WithThroughWalls(true)).ErrorCode == ModErrorCode.InvalidArgument && ui.Markers.Count == 0,
                "Player marker admission refuses through-wall requests for each fixture viewer.");
            using var lease = pool.Add(request).Value!;
            Check(lease.Update(request.WithThroughWalls(true)).ErrorCode == ModErrorCode.InvalidArgument,
                "Updating a retained player marker cannot grant through-wall permission.");
            var lineOfSight = record("avatar-view").Single();
            Check(lineOfSight.Label == WorldMarkerGalleryPages.AvatarMarker &&
                (guest ? lineOfSight.Visible && !lineOfSight.OnEdge : !lineOfSight.Visible && lineOfSight.HiddenReason == "blocked"),
                "The same player fixture resolves the viewer's own line of sight and contains only the authored label.");
            avatar.Position = Origin + new Vec3(50, 0, 10);
            HiddenPlayer("avatar-offscreen");
            avatar.Position = Origin + new Vec3(5, 0, -20);
            HiddenPlayer("avatar-rear");

            void HiddenPlayer(string id)
            {
                Check(record(id).Single() is { Visible: false, OnEdge: false, HiddenReason: "player off screen" },
                    "A player outside the view supplies no edge or rear cue.");
            }
        }

        private static object MarkerPaint(UiThemeDescriptor descriptor, bool high)
        {
            var colors = descriptor.SelectScheme(hud: true, highContrast: high).GetPair(UiPaintRole.Surface);
            return new
            {
                Label = colors.On.ToString(),
                Plate = colors.Fill.ToString(),
                LabelUnits = descriptor.GetText(UiTextStyle.Label).ReferenceSize,
                GlyphUnits = UiWorldMarkerProjection.GlyphReferenceSize,
                IdentityEdgeUnits = UiIdentityPresentation.SwatchEdge(high),
            };
        }

        private static void CheckMarker(UiCapturedMarker marker, int width, int height, float scale,
            UiThemeDescriptor descriptor, bool high)
        {
            if (!marker.Visible)
            {
                Check(!marker.OnEdge && marker.ArrowDegrees == 0 && marker.DistanceText == null &&
                    marker.Opacity == 0f && marker.X == 0f && marker.Y == 0f && marker.IdentityNumber == null,
                    "A hidden marker does not disclose a direction, range, position or badge.");
                return;
            }

            var viewport = UiWorldMarkerViewport.ForScreen(new UiLayoutRect(0, 0, width, height), scale);
            var radius = viewport.GlyphSize * .5d;
            var safe = viewport.SafeArea;
            Check(marker.Opacity > 0f && marker.Opacity <= 1f && marker.X >= safe.X + radius - .001d &&
                marker.X <= safe.Right - radius + .001d && marker.Y >= safe.Y + radius - .001d &&
                marker.Y <= safe.Bottom - radius + .001d, "Visible marker glyphs stay fully inside the viewer's safe area.");
            var scheme = descriptor.SelectScheme(hud: true, highContrast: high);
            var colours = scheme.GetPair(UiPaintRole.Surface);
            Check(descriptor.GetText(UiTextStyle.Label).ReferenceSize >= 18 &&
                UiThemeColors.Contrast(colours.Fill, colours.On) >= (high ? 7d : 4.5d),
                "World marker Label metrics and backplate text paint meet the active HUD type and contrast floor.");
            if (marker.IdentityNumber.HasValue)
                Check(marker.Identity != null && descriptor.Identities.TryGet(marker.Identity, out var identity) &&
                    identity.Number == marker.IdentityNumber.Value, "The observed number corresponds to the active identity swatch.");
        }
    }
}
