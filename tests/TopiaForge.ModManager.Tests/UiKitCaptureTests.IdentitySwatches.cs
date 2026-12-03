using System;
using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private static void CaptureIdentitySwatchesWithoutRoster(GalleryArtFixtures assets, UiThemeDescriptor kit,
            UiThemeDescriptor sample, SortedDictionary<string, GoldenCase> diagnostics)
        {
            foreach (var useSample in new[] { false, true })
                foreach (var kind in IdentityKinds)
                    foreach (var scale in new[] { 1, 2 })
                        foreach (var high in new[] { false, true })
                        {
                            using var life = new FakeModLifetime();
                            var viewer = new FakeUiService(life);
                            assets.Install(viewer);
                            Check(viewer.ApplyAccessibility(new UiAccessibilityPreferences(high, scale)).Succeeded,
                                "Apply the profile before opening the palette without a multiplayer provider.");
                            var palette = useSample ? sample : kit;
                            var request = IdentityGalleryPages.Palette(kind, useSample, IdentityGalleryPages.PaletteReference);
                            var opened = viewer.CreateSurface(request);
                            Check(opened.Succeeded, "The unseeded Gallery swatches fit at admission. " + opened.ErrorMessage);
                            using var surface = Make(opened);
                            viewer.CompletePendingThemeRegistrations();

                            foreach (var size in IdentityViewports)
                            {
                                var viewport = new UiCaptureViewport(size.Width, size.Height);
                                var capture = surface.Capture(viewport);
                                foreach (var identity in palette.Identities.Entries)
                                {
                                    var id = "palette-" + identity.Id;
                                    var number = Child(capture, id, "IdentityNumber");
                                    var word = Child(capture, id, "ParticipantState");
                                    var glyph = Child(capture, id, "ParticipantStateGlyph");
                                    Check(Row(capture, id) is { State: "Unknown", StateText: "Unknown player", IsRendered: true } tile &&
                                        tile.IdentityNumber == identity.Number && number.IsRendered && !number.Clipped &&
                                        number.Text == identity.Number.ToString(CultureInfo.InvariantCulture) &&
                                        word is { IsRendered: true, Clipped: false, Text: "Unknown player" } &&
                                        glyph.IsRendered && !glyph.Clipped && glyph.Path.EndsWith(":Info", StringComparison.Ordinal),
                                        "Each swatch keeps its identity number and the unknown word and glyph without a roster.");
                                }

                                var suffix = IdentityCaseSuffix(kind, size, scale, high, guest: false, reduced: false);
                                var key = "provider-unavailable/" + (useSample ? palette.Id : "kit") + "/" + suffix;
                                var geometry = IdentityCaptureScale(size.Width, size.Height, scale);
                                diagnostics.Add(key, CaptureCase(key, surface, viewport, "Rest", null, geometry, GoldenIdentityNode));
                            }
                        }
        }
    }
}
