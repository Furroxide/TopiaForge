namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiCaptionNativeTests
    {
        private const string PlacementScenarios = """
            using System;
            using System.IO;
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
                    private static void BandAndDocks(string root)
                    {
                        using var sample = new Fixture();
                        sample.Theme.Selected = UiThemePackParser.Parse(File.ReadAllBytes(Path.Combine(root, "mods", "TopiaForge.UiGallery",
                            "ui", "themes", "survival-identities.json"))).Value!;
                        var actor = sample.Actor(new Vec3(0, 0, 12));
                        var request = new UiCaptionRequest("<b>Relay message</b>", new UiSpeaker("Relay", new UiIdentityRef("pine")))
                            .WithTags(new[] { "radio", "urgent" }).WithSource(actor);
                        Check(sample.Scope.Show(request).Succeeded && sample.Scope.Show(new UiCaptionRequest("Newest notice")).Succeeded,
                            "Two independent captions are admitted to the one player band.");
                        sample.Renderer.EffectiveAccessibility = new TopiaForgeEffectiveAccessibility(true, 2f, true, 1f);

                        var host = sample.Renderer;
                        var hudRoot = host.KitLayer("test-hud", TopiaForgeLayerBand.Hud, TopiaForgeScheme.Hud, false, true);
                        var docks = new[] { TopiaForgeCorner.BottomLeft, TopiaForgeCorner.Bottom, TopiaForgeCorner.BottomRight, TopiaForgeCorner.TopLeft };
                        var panels = docks.Select(placement =>
                        {
                            var rect = hudRoot.CreateChildGameObject("HUD dock").transform;
                            var handle = sample.Hud.Add(host, rect, placement, 80f);
                            sample.Hud.SetShown(handle, true);
                            return rect;
                        }).ToArray();
                        var baseReserve = panels[0].anchorMin.y;
                        sample.Step(.25d);

                        var layer = host.Bands["caption-band"];
                        var bands = TopiaForgeLayerBands.ForRuntime();
                        Check(bands.TryAllocateBand(layer, out var captionOrder) &&
                            bands.TryAllocateBand(TopiaForgeLayerPriority.Overlay, out var overlayOrder) &&
                            bands.TryAllocate(TopiaForgeLayerBand.Modal, out var modalOrder) &&
                            overlayOrder < captionOrder && captionOrder < modalOrder,
                            "The runtime allocates captions above overlays and below modal surfaces.");

                        var rows = sample.Band();
                        var rendered = rows.Single(row => First(row).text == "<b>Relay message</b>");
                        var newest = rows.Single(row => First(row).text == "Newest notice");
                        var plate = At<TopiaForgeRoundedImage>(rendered, "Caption plate");
                        var scheme = UiThemePackParser.Default.SelectScheme(hud: true, highContrast: true);
                        var surface = scheme.GetPair(UiPaintRole.Surface).Fill;
                        Check(plate.color == (Color)new Color32(surface.R, surface.G, surface.B, 255) &&
                            At<TopiaForgeRoundedImage>(rendered, "Caption boundary").Border == 6f &&
                            At<TMP_Text>(rendered, "Caption identity number").text == "4",
                            "Caption plates stay opaque in kit HUD high contrast while the local speaker swatch follows its owning palette.");
                        Check(First(rendered).fontSize == 40f && !First(rendered).raycastTarget && !First(rendered).parseCtrlCharacters &&
                            !First(rendered).richText && At<TMP_Text>(rendered, "Caption speaker").text == "Relay:" &&
                            !rendered.GetComponent<CanvasGroup>()!.blocksRaycasts &&
                            At<TMP_Text>(rendered.Child("Caption tag two"), "Tag text").text == "urgent",
                            "The Standard caption uses literal Body text, a speaker Label, separate tags and no pointer hit.");
                        Check(rows.Length == 2 && newest.transform.anchoredPosition.y < rendered.transform.anchoredPosition.y &&
                            Almost(-newest.transform.anchoredPosition.y + newest.transform.sizeDelta.y, 1080 * .88d - 32d) &&
                            newest.transform.sizeDelta.x <= (1920 - 36) * .60d,
                            "The newest row sits at the bottom above the subtitle reserve and the band stays within sixty percent of safe width.");
                        Check(panels.Take(3).All(panel => panel.anchorMin.y > baseReserve) &&
                            panels[3].anchorMin.y == 1f && TopiaForgeToasts.DockReserve > baseReserve,
                            "All lower HUD stacks and the toast dock leave space above the live caption band.");

                        sample.Settings.Update(large: true, speakerNames: false);
                        sample.Step(.01d);
                        Check(First(rendered).fontSize == 60f && !rendered.Child("Caption speaker").activeSelf &&
                            !rendered.Child("Caption identity number").activeSelf,
                            "Large uses Title typography and disabling speaker names hides the associated label and badge.");

                        sample.Settings.Update(captions: false);
                        sample.Step(0);
                        Check(sample.Band().Length == 0 && sample.Bubbles().Length == 1 &&
                            panels.Take(3).All(panel => panel.anchorMin.y == baseReserve) && TopiaForgeToasts.DockReserve == baseReserve,
                            "Turning off the player's band keeps enabled bubbles and restores the lower HUD reservation.");
                    }

                    private static void CombinedBubbleAndOverlappingTurns()
                    {
                        using var sample = new Fixture();
                        var actor = sample.Actor(new Vec3(0, 0, 8));
                        var speaker = new UiSpeaker("Relay");
                        var thought = new UiCaptionRequest("Thinking", speaker).WithSource(actor);
                        var firstPart = new string('A', 26);
                        var secondPart = new string('B', 26);
                        var request = new UiCaptionRequest(firstPart + " " + secondPart, speaker).WithSource(actor);
                        using var firstTurn = sample.Scope.BeginThinkingCaption(thought, actor)!;
                        sample.Step(.25d);
                        using var newerTurn = sample.Scope.BeginThinkingCaption(thought, actor)!;
                        using var line = sample.Scope.BeginRobotCaption(request, actor)!;
                        sample.Step(.25d);

                        void CheckCombined(bool reduced)
                        {
                            var both = sample.Bubbles().Single();
                            var status = both.Child("Caption thinking status");
                            var next = At<TMP_Text>(both, "Caption second line");
                            Check(First(both).text == firstPart && next.text == secondPart &&
                                status.activeSelf && status.GetComponent<TMP_Text>()!.text == (reduced ? "… Thinking" : "Thinking") &&
                                both.Child("Thinking dot three").activeSelf != reduced &&
                                sample.Band().Length == 1 && First(sample.Band()[0]).text == firstPart,
                                "One on-screen bubble carries both speech lines and the active thinking state in either order.");
                        }

                        CheckCombined(reduced: false);
                        newerTurn.Dispose();
                        sample.Step(0d);
                        CheckCombined(reduced: false);
                        sample.Renderer.EffectiveAccessibility = new TopiaForgeEffectiveAccessibility(true, 2f, true, 1f);
                        sample.Step(0d);
                        CheckCombined(reduced: true);
                        var bytes = AllocationProbe.Measure("combined caption view", sample.Hub.Render, frames: 4096, warmups: 128);
                        Check(bytes == 0, "The settled combined bubble allocates nothing while both cues are active.");

                        sample.Settings.Update(bubbles: false);
                        sample.Step(0d);
                        Check(sample.Bubbles().Length == 0 && sample.Band().Length == 2 &&
                            sample.Band().Any(row => First(row).text == "… Thinking"),
                            "Turning bubbles off exposes the independent thinking cue in the band.");
                        sample.Settings.Update(bubbles: true);
                        firstTurn.Dispose();
                        sample.Step(0d);
                        Check(First(sample.Bubbles().Single()).text == firstPart &&
                            !sample.Bubbles()[0].Child("Caption thinking status").activeSelf,
                            "Completing the last active turn clears only its status and keeps the reading line.");

                        using var afterLine = sample.Scope.BeginThinkingCaption(thought, actor)!;
                        sample.Step(0d);
                        CheckCombined(reduced: true);
                        line.Dispose();
                        sample.Step(10d);
                        Check(sample.Band().Length == 0 && First(sample.Bubbles().Single()).text == "… Thinking",
                            "After the line's reading time, the still-pending thought owns the one bubble.");
                        sample.Step(19d);
                        using var later = sample.Scope.BeginThinkingCaption(thought, actor)!;
                        sample.Step(2d);
                        Check(First(sample.Bubbles().Single()).text == "… Thinking",
                            "An earlier occurrence's 30-second deadline cannot retire its still-live sibling.");
                        later.Dispose();
                        sample.Step(0d);
                        Check(sample.Bubbles().Length == 0, "The last exact active occurrence ends the shared thinking bubble.");
                    }

                    private static void TightAnchorKeepsFittingCues()
                    {
                        using var sample = new Fixture();
                        sample.Settings.Update(captions: false);
                        var actor = sample.Actor(new Vec3(0, 0, 8));
                        var speaker = new UiSpeaker("Relay");
                        var firstPart = new string('A', 26);
                        var secondPart = new string('B', 26);
                        var line = new UiCaptionRequest(firstPart + " " + secondPart, speaker).WithSource(actor);
                        using var playback = sample.Scope.BeginRobotCaption(line, actor)!;
                        sample.Renderer.EffectiveAccessibility = new TopiaForgeEffectiveAccessibility(true, 2f, true, 1f);
                        sample.Step(.25d);
                        Check(sample.Band().Length == 0 && First(sample.Bubbles().Single()).text == firstPart &&
                            At<TMP_Text>(sample.Bubbles()[0], "Caption second line").text == secondPart,
                            "The bubbles-only viewer has both spoken lines before a thought begins.");

                        var tightY = 0f;
                        var noSpeechY = 0f;
                        for (var position = 0.02f; position < 5f; position += .02f)
                        {
                            actor.Position = new Vec3(0, position, 8);
                            sample.Step(0d);
                            if (sample.Bubbles().Length == 0)
                            {
                                noSpeechY = position;
                                break;
                            }
                            tightY = position;
                        }
                        Check(tightY > 0f && sample.Bubbles().Length == 0, "The fixture finds the upper edge of a fitting two-line bubble.");
                        actor.Position = new Vec3(0, tightY, 8);
                        sample.Step(0d);
                        var before = sample.Bubbles().Single().transform.sizeDelta;

                        using var thought = sample.Scope.BeginThinkingCaption(new UiCaptionRequest("Thinking", speaker).WithSource(actor), actor)!;
                        sample.Step(0d);
                        var preserved = sample.Bubbles().Single();
                        Check(sample.Band().Length == 0 && First(preserved).text == firstPart &&
                            At<TMP_Text>(preserved, "Caption second line").text == secondPart &&
                            !preserved.Child("Caption thinking status").activeSelf &&
                            Almost(preserved.transform.sizeDelta.y, before.y),
                            "The fitting speech bubble remains readable when there is no band and the added status does not fit.");
                        Check(AllocationProbe.Measure("tight bubbles-only caption", sample.Hub.Render, frames: 4096, warmups: 128) == 0,
                            "The tight caption path preserves the layout without steady-state allocations.");

                        sample.Settings.Update(captions: true);
                        sample.Step(0d);
                        var thoughtBubble = sample.Bubbles().Single();
                        var band = sample.Band().Single();
                        Check(First(thoughtBubble).text == "… Thinking" &&
                            !thoughtBubble.Child("Caption thinking status").activeSelf &&
                            First(band).text == firstPart && At<TMP_Text>(band, "Caption second line").text == secondPart,
                            "The smaller standalone thought fits at the same anchor while the band carries the speech.");
                        Check(AllocationProbe.Measure("tight split caption", sample.Hub.Render, frames: 4096, warmups: 128) == 0,
                            "The settled split preserves the paint without alternating measurements and layouts.");

                        sample.Settings.Update(captions: false);
                        actor.Position = new Vec3(0, noSpeechY, 8);
                        sample.Step(0d);
                        Check(sample.Band().Length == 0 && First(sample.Bubbles().Single()).text == "… Thinking",
                            "With no band or fitting speech bubble, the fitting standalone thought remains available.");
                        Check(AllocationProbe.Measure("tight bubbles-only thought", sample.Hub.Render, frames: 4096, warmups: 128) == 0,
                            "Fallback to the only fitting thought uses its settled layout.");

                        for (var position = noSpeechY + .02f; position < 5f && sample.Bubbles().Length != 0; position += .02f)
                        {
                            actor.Position = new Vec3(0, position, 8);
                            sample.Step(0d);
                        }
                        Check(sample.Band().Length == 0 && sample.Bubbles().Length == 0,
                            "A still tighter anchor hides both captions when neither can fit safely.");

                        actor.Position = new Vec3(0, 0, 8);
                        sample.Step(0d);
                        Check(sample.Bubbles().Single().Child("Caption thinking status").activeSelf &&
                            At<TMP_Text>(sample.Bubbles()[0], "Caption second line").text == secondPart,
                            "The independent thought reappears with the same speech when both fit again.");
                    }

                    private static void SourceVisibility()
                    {
                        using var sample = new Fixture();
                        var actor = sample.Actor(new Vec3(0, 0, 18));
                        var line = new UiCaptionRequest("Follow the relay.", new UiSpeaker("Relay")).WithSource(actor);
                        using var speech = sample.Scope.BeginRobotCaption(line, new object());
                        sample.Step(.5d);
                        var bubble = sample.Bubbles().Single();
                        Check(Almost(bubble.GetComponent<CanvasGroup>()!.alpha, .5) && First(bubble).fontSize == 20 &&
                            bubble.transform.sizeDelta.x <= 360,
                            "An ordinary distant bubble fades only by opacity within the fixed 360-unit width.");

                        var wall = new GameObject("Occluder").AddComponent<Collider>();
                        Physics.Fixtures = new[] { wall };
                        sample.Step(0);
                        Check(sample.Bubbles().Length == 0 && sample.Band().Length == 1 && Physics.ObservedTriggers == QueryTriggerInteraction.Ignore,
                            "Solid occlusion suppresses the bubble without removing delivered band text.");
                        wall.trigger = true;
                        sample.Step(0);
                        Check(sample.Bubbles().Length == 1, "Trigger volumes do not hide speech bubbles.");
                        actor.Position = new Vec3(0, 0, 20.1f);
                        sample.Step(0);
                        Check(sample.Bubbles().Length == 0, "An on-screen source beyond twenty metres has no bubble.");
                        actor.Position = new Vec3(-30, 0, 10);
                        sample.Step(0);
                        Check(sample.Bubbles().Length == 0 && At<Image>(sample.Band().Single(), "Caption cue").sprite?.Glyph == UiGlyph.Next &&
                            At<Image>(sample.Band().Single(), "Caption cue").rectTransform.localRotation.Degrees == 180f,
                            "A leftward source outside the camera has an oriented band arrow and no bubble.");
                        actor.Position = new Vec3(3, 0, -8);
                        sample.Step(0);
                        Check(At<Image>(sample.Band().Single(), "Caption cue").sprite?.Glyph == UiGlyph.Leave,
                            "A rear source gets the behind cue without a projected bubble.");
                        speech!.Dispose();
                        sample.Step(5d);

                        actor.Position = new Vec3(0, 0, 10);
                        using var think = sample.Scope.BeginThinkingCaption(new UiCaptionRequest("Thinking", new UiSpeaker("Relay")).WithSource(actor), new object());
                        sample.Step(.25);
                        Check(sample.Band().Length == 0 && sample.Bubbles().Length == 1 &&
                            sample.Bubbles()[0].Child("Thinking dot three").activeSelf,
                            "Thinking appears as three animated dots in a visible bubble without a duplicate band row.");
                        sample.Renderer.EffectiveAccessibility = new TopiaForgeEffectiveAccessibility(false, 1, true, 1);
                        sample.Settings.Update(bubbles: false);
                        sample.Step(0);
                        Check(sample.Bubbles().Length == 0 && First(sample.Band().Single()).text == "… Thinking" &&
                            !sample.Band()[0].Child("Thinking dot one").activeSelf &&
                            sample.Band()[0].GetComponent<CanvasGroup>()!.alpha == 1,
                            "Reduced motion snaps to the static thinking label in the band when bubbles are off.");
                        sample.Step(30d);
                        Check(sample.Band().Length == 0, "Thinking ends at thirty seconds without an end message.");
                    }
                }
            }
            """;
    }
}
