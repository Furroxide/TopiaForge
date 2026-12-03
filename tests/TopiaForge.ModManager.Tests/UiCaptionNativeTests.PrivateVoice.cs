namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiCaptionNativeTests
    {
        private const string PrivateVoiceScenarios = """
            using System;
            using System.Linq;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal static partial class CaptionNativeProbe
                {
                    private static void PrivateVoiceReservation()
                    {
                        foreach (var scale in new[] { 1f, 2f })
                        {
                            using var sample = new Fixture();
                            sample.Hub.ObserveVoiceEnvironment(true, 6);
                            var host = sample.Renderer;
                            host.EffectiveAccessibility = new TopiaForgeEffectiveAccessibility(true, scale, true, 1f);
                            var dock = host.KitLayer("private-cue-test-hud", TopiaForgeLayerBand.Hud, TopiaForgeScheme.Hud, false, true);
                            var panel = dock.CreateChildGameObject("Lower dock").transform;
                            sample.Hud.SetShown(sample.Hud.Add(host, panel, TopiaForgeCorner.Bottom, 80f), true);
                            sample.Step(.25);
                            var reserved = panel.anchorMin.y;
                            Check(reserved > UiHudAnchors.SubtitleReserve(TopiaForgeCorner.Bottom) && sample.Band().Length == 0,
                                "An available voice capability reserves its empty native slot before the first capture.");

                            for (var i = 0; i < 10; i++)
                                Check(sample.Scope.ReceiveCaption(new UiCaptionRequest("Reading " + i).WithMinimumDuration(15d),
                                    UiThemePackParser.Default).Succeeded, "All two ordinary and eight waiting captions are admitted.");
                            sample.Step(0);
                            var baseline = panel.anchorMin.y;
                            var ordinary = sample.Band().ToDictionary(row => First(row).text,
                                row => row.transform.anchoredPosition.y);
                            Check(ordinary.Count == 2, "Two ordinary native readings occupy their own rows.");

                            using var earlier = sample.Scope.BeginListeningCaption()!;
                            using var latest = sample.Scope.BeginListeningCaption()!;
                            earlier.Complete("Expired local result");
                            sample.Step(.25);
                            AssertThreeStable("Listening");
                            var listening = sample.Band().Single(row => row.Name == "Private voice caption");
                            Check(At<Image>(listening, "Caption cue").sprite?.Glyph == UiGlyph.Microphone &&
                                At<TMP_Text>(listening, "Caption speaker").text == "You:" && !listening.GetComponent<CanvasGroup>()!.blocksRaycasts,
                                "The third private native row has the kit microphone, named viewer and no input.");
                            var measures = TMP_Text.Measures;
                            var cost = AllocationProbe.Measure("settled private voice reservation", sample.Hub.Render, 4096, 64);
                            Check(cost == 0 && TMP_Text.Measures == measures, "Settled native private row work allocates 0 B and does not remeasure.");

                            latest.Complete("This local relay inspection ended with a stable reading");
                            sample.Step(0);
                            var heard = sample.Band().Single(row => row.Name == "Private voice caption");
                            Check(At<TMP_Text>(heard.Child("Caption tag one"), "Tag text").text == "heard" &&
                                heard.Child("Caption second line").activeSelf && panel.anchorMin.y == baseline,
                                "The wider two-line heard sample fits the same measured reservation.");
                            using var miss = sample.Scope.BeginListeningCaption()!;
                            miss.Complete(null);
                            sample.Step(1.99d);
                            AssertThreeStable("[Didn't catch that]");
                            sample.Step(.02d);
                            Check(sample.Band().Length == 2 && panel.anchorMin.y == baseline,
                                "Private miss expires at two seconds and leaves the ordinary rows and HUD dock fixed.");

                            using var abandoned = sample.Scope.BeginListeningCaption()!;
                            sample.Hub.ObserveVoiceEnvironment(true, 7);
                            abandoned.Complete("Prior-scene text");
                            sample.Step(0d);
                            Check(sample.Band().Length == 2 && panel.anchorMin.y == baseline,
                                "Scene change retires the private cue without restoring a completed old recording.");
                            sample.Hub.ObserveVoiceEnvironment(false, 7);
                            sample.Step(0d);
                            Check(panel.anchorMin.y < baseline && sample.Band().Length == 2,
                                "Losing voice capability releases its empty row while ordinary readings continue.");
                            sample.Step(13d);
                            Check(sample.Band().Select(row => First(row).text).OrderBy(text => text, StringComparer.Ordinal)
                                .SequenceEqual(new[] { "Reading 2", "Reading 3" }),
                                "The ordinary FIFO and 15-second page deadlines survived every private transition.");

                            void AssertThreeStable(string text)
                            {
                                var rows = sample.Band();
                                var voice = rows.Single(row => row.Name == "Private voice caption");
                                var top = -voice.transform.anchoredPosition.y;
                                var bottom = top + voice.transform.sizeDelta.y;
                                Check(rows.Length == 3 && First(voice).text == text && panel.anchorMin.y == baseline &&
                                    rows.Where(row => row.Name == "Caption").All(row =>
                                        row.transform.anchoredPosition.y == ordinary[First(row).text] &&
                                        -row.transform.anchoredPosition.y + row.transform.sizeDelta.y <= top + .01) &&
                                    Almost(bottom, 1080 * .88d - 16d * scale),
                                    "The private cue is immediate, above subtitles, and leaves the two ordinary native rows and dock in place.");
                            }
                        }
                        Console.WriteLine("Private native voice rows passed stable reservation, full ordinary queue and 0 B at 1x and 2x.");
                    }
                }
            }
            """;
    }
}