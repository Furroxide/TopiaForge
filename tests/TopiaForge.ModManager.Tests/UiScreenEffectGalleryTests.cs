using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiScreenEffectGalleryTests
    {
        private const string Manifest = "tests/fixtures/ui-kit/k4-screen-effect-captures.json";
        private static readonly JsonSerializerOptions Json = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            NewLine = "\n",
        };

        internal static void Run()
        {
            SettingsAreSharedAcrossPresentationScopes();
            var expected = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), Manifest)).Replace("\r\n", "\n");
            Check(expected == Capture(), "The screen effect Gallery capture changed.");
            Console.WriteLine("K4 screen effect Gallery passed all 128 viewer profiles, addressed admission, and the five-flash burst.");
        }

        internal static void WriteManifest(string filename) =>
            File.WriteAllText(filename, Capture());

        private static void SettingsAreSharedAcrossPresentationScopes()
        {
            using var players = new FakePlayerDirectory();
            var player = players.Local!;
            var root = players.State(player.Id).Ui;
            using var childLifetime = new FakeModLifetime();
            var child = CreateThemeScope(root, childLifetime);
            using var vignette = Ready(player.View.Effect(UiScreenEffect.Vignette(strength: .5f)));
            using var fade = Ready(player.View.Effect(UiScreenEffect.Fade(.75f, 0)));
            root.AdvanceMotion(160);
            Check(players.WorldView.GetEffects(player.Id).VignetteStrength == .5f, "The local world holds a vignette.");
            child.PlayerSettings = new FakeUiPlayerSettings(uiVolume: 0f, screenEffects: FakeScreenEffectsMode.Off);
            Check(ReferenceEquals(child.PlayerSettings, root.PlayerSettings) && root.PlayerSettings.UiVolume == 0f &&
                players.WorldView.GetEffects(player.Id) is { VignetteStrength: 0f, FadeOpacity: .75f },
                "A child scope changes the same private sound preferences and updates the parent-bound effect view.");
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateThemeScope")]
        private static extern FakeUiService CreateThemeScope(FakeUiService service, FakeModLifetime lifetime);

        private static string Capture()
        {
            var cases = new SortedDictionary<string, Profile>(StringComparer.Ordinal);
            var definition = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), "mods/TopiaForge.UiGallery/ui/themes/survival.json"));
            foreach (var sample in new[] { false, true })
                foreach (var hud in new[] { false, true })
                    foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440) })
                        foreach (var scale in new[] { 1f, 2f })
                            foreach (var contrast in new[] { false, true })
                                foreach (var reduced in new[] { false, true })
                                    foreach (var guest in new[] { false, true })
                                    {
                                        var key = FormattableString.Invariant(
                                            $"{(sample ? "survival" : "kit")}/{(hud ? "hud" : "paper")}/{width}x{height}/{scale}x/{(contrast ? "contrast" : "normal")}/{(reduced ? "reduced" : "full")}/{(guest ? "guest" : "host")}");
                                        using var players = new FakePlayerDirectory();
                                        var host = players.Local!;
                                        var remote = players.Add(new ParticipantId("effect-guest"), "Effect guest");
                                        var target = guest ? remote : host;
                                        var other = guest ? host : remote;
                                        var ui = players.State(target.Id).Ui;
                                        Ready(ui.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: contrast, uiScale: scale, reducedMotion: reduced)));
                                        ui.PlayerSettings = new FakeUiPlayerSettings(reducedMotion: reduced);
                                        UiThemeRef? theme = sample ? new UiThemeRef("survival") : null;
                                        if (theme != null)
                                        {
                                            GalleryDecorationAssets.Install(ui);
                                            Ready(ui.AddThemeFixture(definition));
                                            var registration = ui.Themes.PreloadAsync(theme);
                                            ui.CompletePendingThemeRegistrations();
                                            Ready(registration.GetAwaiter().GetResult());
                                        }
                                        using var example = new GalleryScreenEffectPreview(ui, target.View);
                                        using var surface = (FakeUiSurface)Ready(ui.CreateSurface(example.Request(theme)));
                                        example.Follow(surface);
                                        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                                        var snapshots = 0;
                                        var viewport = new UiCaptureViewport(width, height);
                                        var themeId = theme?.Id ?? UiThemePackParser.Default.Id;
                                        var world = players.WorldView;
                                        FakeScreenEffectState Observe(string step)
                                        {
                                            var tree = CaptureTree(surface, viewport, "Rest", 0f, hud);
                                            var issues = tree.CheckAccessibility();
                                            Check(tree.Nodes.Count != 0 && tree.Nodes[0].ThemeId == themeId && issues.Count == 0,
                                                key + " " + step + " " + string.Join(", ", issues.Select(issue => issue.Kind + " " + issue.Path)));
                                            var state = world.GetEffects(target.Id);
                                            var unaddressed = world.GetEffects(other.Id);
                                            Check(unaddressed.VignetteStrength == 0f && unaddressed.TintStrength == 0f &&
                                                unaddressed.FadeOpacity == 0f && unaddressed.FlashesShown == 0,
                                                "Only the addressed viewer can receive a Gallery effect.");
                                            snapshots++;
                                            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new
                                            {
                                                step,
                                                state.VignetteTone,
                                                state.VignetteStrength,
                                                state.VignettePulse,
                                                state.TintTone,
                                                state.TintStrength,
                                                state.Desaturation,
                                                state.FadeOpacity,
                                                state.FlashesShown,
                                                state.FlashesDropped,
                                                rows = tree.Nodes.Select(row => new
                                                {
                                                    row.Path,
                                                    row.Id,
                                                    row.SemanticLabel,
                                                    row.ThemeId,
                                                    row.InkColor,
                                                    row.FillColor,
                                                    row.IsRendered,
                                                    row.Clipped,
                                                    x = Math.Round(row.X, 3),
                                                    y = Math.Round(row.Y, 3),
                                                    width = Math.Round(row.Width, 3),
                                                    height = Math.Round(row.Height, 3),
                                                }),
                                            }));
                                            return state;
                                        }

                                        Observe("baseline");
                                        Ready(surface.ChangeToggle("effect-pulse", true));
                                        Ready(surface.ActivateButton("effect-apply"));
                                        ui.AdvanceMotion(160);
                                        var vignette = Observe("vignette");
                                        Check(vignette.VignetteTone == UiTone.Danger && vignette.VignetteStrength > 0f &&
                                            vignette.VignettePulse == !reduced, "The pulse follows the viewer's reduced motion.");
                                        Ready(surface.ChangeDropdown("effect-kind", "Tint"));
                                        Ready(surface.ChangeSlider("effect-desaturation", .6f));
                                        Ready(surface.ActivateButton("effect-apply"));
                                        ui.AdvanceMotion(160);
                                        Check(Observe("tint") is { TintTone: UiTone.Accent, TintStrength: .2f, Desaturation: .6f },
                                            "The held tint adopts both authored controls.");
                                        Ready(surface.ChangeDropdown("effect-kind", "Fade"));
                                        Ready(surface.ChangeSlider("effect-amount", .75f));
                                        Ready(surface.ChangeSlider("effect-duration", 160f));
                                        Ready(surface.ActivateButton("effect-apply"));
                                        ui.AdvanceMotion(160);
                                        Check(Observe("fade").FadeOpacity == .75f, "The fade reaches its authored darkness.");
                                        Ready(surface.ChangeDropdown("effect-kind", "Flash"));
                                        Ready(surface.ActivateButton("effect-apply"));
                                        ui.AdvanceMotion(0);
                                        Check(Observe("one-flash").FlashesShown == 1, "The Flash slider starts one cue.");
                                        ui.AdvanceMotion(1000);
                                        Ready(surface.ActivateButton("effect-burst"));
                                        ui.AdvanceMotion(0);
                                        Check(Observe("burst") is { FlashesShown: 4, FlashesDropped: 2 },
                                            "Five simultaneous requests start three and drop two.");
                                        ui.PlayerSettings = new FakeUiPlayerSettings(screenEffects: FakeScreenEffectsMode.Reduced, effectStrength: .5f, reducedMotion: reduced);
                                        ui.AdvanceMotion(160);
                                        Check(Observe("reduced") is { VignetteStrength: .125f, VignettePulse: false, TintStrength: .05f, FadeOpacity: .75f },
                                            "Reduced effects and viewer gain affect layers while fade retains its darkness.");
                                        ui.PlayerSettings = new FakeUiPlayerSettings(flashing: false, reducedMotion: reduced);
                                        ui.AdvanceMotion(1000);
                                        Ready(surface.ActivateButton("effect-apply"));
                                        ui.AdvanceMotion(0);
                                        Check(Observe("flashing-off").FlashesShown == 4, "Flashing Off leaves the same request admitted without showing a cue.");
                                        ui.PlayerSettings = new FakeUiPlayerSettings(screenEffects: FakeScreenEffectsMode.Off, effectStrength: 0, reducedMotion: reduced);
                                        Check(Observe("off") is { VignetteStrength: 0f, TintStrength: 0f, Desaturation: 0f, FadeOpacity: .75f },
                                            "Effects Off suppresses decorative effects and preserves state-producing fade.");
                                        Ready(surface.ActivateButton("effect-clear"));
                                        ui.AdvanceMotion(160);
                                        Check(Observe("cleared") is { VignetteStrength: 0f, TintStrength: 0f, FadeOpacity: 0f }, "The Gallery releases held overlays.");
                                        cases.Add(key, new Profile(snapshots, Convert.ToHexString(hash.GetHashAndReset())));
                                    }
            return JsonSerializer.Serialize(new { schema = 1, caseCount = cases.Count, snapshots = cases.Values.Sum(x => x.Snapshots), cases }, Json) + "\n";
        }

        private static T Ready<T>(OperationResult<T> result) where T : notnull =>
            result.TryGetValue(out var value) ? value : throw new InvalidOperationException(result.ErrorMessage);

        private static void Check(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptureForFixture")]
        private static extern UiTreeCapture CaptureTree(FakeUiSurface surface, UiCaptureViewport viewport, string state,
            float scrollOffset, bool? hudScheme);

        private sealed record Profile(int Snapshots, string Sha256);
    }
}
