using System;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    internal enum WorldMarkerGalleryPage { Survey, Directions, Walls, Palette }

    /// <summary>The Gallery's authored marker targets, relative to one sampled aim ray.</summary>
    internal static class WorldMarkerGalleryPages
    {
        internal const string GuideId = "gallery-world-markers";
        internal const string SurveyRelay = "Survey relay";
        internal const string FadingBeacon = "Fading beacon";
        internal const string NearPoint = "Near survey point";
        internal const string OutOfRange = "Out of range";
        internal const string PrimaryRelay = "Primary survey relay";
        internal const string ReserveRelay = "Reserve survey relay";
        internal const string LeftArrow = "Left edge";
        internal const string RightArrow = "Right edge";
        internal const string TopArrow = "Top edge";
        internal const string BottomArrow = "Bottom edge";
        internal const string RearArrow = "Behind the camera";
        internal const string Obscured = "Behind the wall";
        internal const string Clear = "Through-wall beacon";
        internal const string PaletteMarker = "Identity beacon";
        internal const string AvatarMarker = "Player avatar";
        internal const string NoWorld = "Enter a world to preview markers.";
        internal const string NoWall = "Face a wide wall within 40 m.";
        internal const float WallProbeRange = 40f;

        private static readonly UiIdentityRef Sky = new UiIdentityRef("sky");
        private static readonly UiIdentityRef Pine = new UiIdentityRef("pine");
        private static readonly Vec3 Up = new Vec3(0, 1, 0);

        internal static UiThemeRef? Theme(bool survival) => survival ? IdentityGalleryPages.SampleTheme : null;

        internal static UiWorldMarkerRequest[] Requests(WorldMarkerGalleryPage page, Ray view, bool survival, float wallDistance = 0f)
        {
            var right = Vec3.Cross(Up, view.Direction).Normalized;
            if (right == Vec3.Zero) right = new Vec3(1, 0, 0);
            var up = Vec3.Cross(view.Direction, right);
            var identity = survival ? Pine : Sky;

            UiWorldMarkerRequest At(float x, float y, float z, string label, UiGlyph glyph = UiGlyph.Flag) =>
                UiWorldMarkerRequest.At(view.Origin + right * x + up * y + view.Direction * z, label, glyph);

            switch (page)
            {
                case WorldMarkerGalleryPage.Survey:
                    return new[]
                    {
                        At(-7, 2, 18, SurveyRelay, UiGlyph.Signal).WithTone(UiTone.Accent).WithIdentity(identity),
                        At(20, 5, 50, FadingBeacon).WithMaximumDistance(60).WithTone(UiTone.Warning),
                        At(0, 0, 1, NearPoint),
                        At(0, 0, 50, OutOfRange).WithMaximumDistance(48),
                        At(0, -4, 24, PrimaryRelay, UiGlyph.Signal),
                        At(-5.8f, -8, 48, ReserveRelay).WithIdentity(identity),
                    };
                case WorldMarkerGalleryPage.Directions:
                    return new[]
                    {
                        At(-28, 0, 12, LeftArrow),
                        At(28, 0, 12, RightArrow),
                        At(0, 20, 12, TopArrow),
                        At(0, -20, 12, BottomArrow),
                        At(12, 17, -20, RearArrow).WithTone(UiTone.Warning),
                    };
                case WorldMarkerGalleryPage.Walls:
                    var depth = wallDistance + 2f;
                    return new[]
                    {
                        At(-.22f * depth, 0, depth, Obscured, UiGlyph.Signal),
                        At(.22f * depth, 0, depth, Clear, UiGlyph.Signal).WithTone(UiTone.Success).WithThroughWalls(true),
                    };
                case WorldMarkerGalleryPage.Palette:
                    return new[] { At(0, 0, 18, PaletteMarker, UiGlyph.Signal).WithIdentity(identity) };
                default:
                    throw new ArgumentOutOfRangeException(nameof(page));
            }
        }

        internal static UiWorldMarkerRequest FollowAvatar(IEntity avatar) =>
            UiWorldMarkerRequest.For(avatar, AvatarMarker, UiGlyph.Flag);

        internal static UiSurfaceRequest Guide(WorldMarkerGalleryPage page) =>
            new UiSurfaceRequest(GuideId, "World markers", "", UiSurfaceKind.Hud, 320, 120, Instructions(page))
                .WithHudAnchor(UiHudAnchor.TopLeft).WithHudVisibility(UiHudVisibility.Gameplay);

        internal static UiText Instructions(WorldMarkerGalleryPage page, bool paletteChanged = false)
        {
            var message = page switch
            {
                WorldMarkerGalleryPage.Survey => "Walk toward or away from the beacons. F8 returns.",
                WorldMarkerGalleryPage.Directions => "Turn to move markers between edges. F8 returns.",
                WorldMarkerGalleryPage.Walls => "Both beacons are beyond the wall. F8 returns.",
                WorldMarkerGalleryPage.Palette when paletteChanged => "The marker keeps its place. F8 returns.",
                WorldMarkerGalleryPage.Palette => "Press F8 to switch palettes and see the fallback badge.",
                _ => throw new ArgumentOutOfRangeException(nameof(page)),
            };
            return new UiText(message, UiTextStyle.Label, id: "world-marker-instructions");
        }
    }
}
