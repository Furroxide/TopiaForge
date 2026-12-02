namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionNativeTests
    {
        private const string RecorderBoundary = """
            using System;
            using System.Collections.Generic;
            using System.Reflection;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.UiGallery.Pages;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal static class UiGalleryCaptureFixture
                {
                    internal const string Owner = "gallery-fixture";
                    internal static bool IsMotionHudFixture(string id) => id == MotionGalleryPages.HudSurface;
                }

                internal sealed partial class UiGalleryNativeTree
                {
                    private readonly List<Observation> observations = new();
                    private readonly List<int> groups = new();
                    private int nativeReads;
                    private struct Observation
                    {
                        internal string? Id;
                        internal string? Kind;
                        internal UiCaptureNodeContent Content;
                        internal UiCaptureMotion? Motion;
                        internal int Group;
                        internal bool Rendered;
                    }

                    partial void UnwrapMotionSeat(ref RectTransform? child, ref UiCaptureMotion? motion);
                    partial void ObserveOutgoing(UiNode fixture, RectTransform native, string path, UiThemeColor? backdrop, ref bool valid);
                    partial void AnnotateMotion(int first, UiCaptureMotion motion);

                    private bool Visit(UiNode expected, RectTransform view, string path, UiThemeColor? backdrop)
                    {
                        nativeReads++;
                        if (expected is not UiText text || view.GetComponent<TMP_Text>()?.text != text.Text) return false;
                        if (panelObserved != null)
                            return Text(path, text.Id, nameof(UiText), view.GetComponent<TMP_Text>(), text.Text,
                                text.Style, backdrop, UiCaptureNodeFlags.RequiresLabel);
                        groups.Add(1);
                        observations.Add(new Observation { Group = 0, Rendered = true, Content = new UiCaptureNodeContent(text.Text, text.Text,
                            20, 20, UiCaptureNodeFlags.RequiresLabel) });
                        observations.Add(new Observation { Group = 0, Rendered = true, Content = new UiCaptureNodeContent("", text.Text,
                            0, 0, UiCaptureNodeFlags.HitTarget) });
                        observations.Add(new Observation { Group = 0, Content = new UiCaptureNodeContent("Clipped detail",
                            "Clipped detail", 20, 20, UiCaptureNodeFlags.RequiresLabel) });
                        return true;
                    }

                    public static void Prove()
                    {
                        var host = new UiHost();
                        var root = new TopiaForgeContainer(host);
                        var prior = root.CreateChild("prior");
                        var current = root.CreateChild("current");
                        var oldText = new UiText("Hash-verified former literal", id: "readout");
                        var incoming = new UiText("New visible literal", id: "readout");
                        var old = TextSeat(prior, oldText);
                        var next = TextSeat(current, incoming);
                        var currentSource = new UiAnimatedSwitcher("stable-id", incoming, "changed", UiTransition.Typewriter);
                        var group = new TopiaForgeTransitionGroup(host);
                        old.MakeOutgoing(null);
                        old.MoveOutgoing(current);
                        group.Start(old, new UiTransitionPlan(UiTransition.Fade, false, UiThemePackParser.Default.Motion));
                        group.Start(next, new UiTransitionPlan(UiTransition.Typewriter, true, UiThemePackParser.Default.Motion,
                            next.PrepareText(incoming.Text)));
                        TopiaForgeTween.Tick(.02f);

                        var recorder = new UiGalleryNativeTree();
                        var valid = true;
                        recorder.ObserveOutgoing(currentSource, current.Rect, "/0", null, ref valid);
                        Check(valid && recorder.nativeReads == 0 && recorder.observations.Count == 0,
                            "The recorder never opens native outgoing text without its exact prior fixture.");
                        recorder.ObserveMotionFrom(new Dictionary<string, UiNode> { ["stable-id"] = oldText });
                        recorder.ObserveOutgoing(currentSource, current.Rect, "/0", null, ref valid);
                        Check(valid && recorder.nativeReads == 1 && recorder.observations.Count == 1 &&
                            recorder.observations[0].Motion is { Inert: true } && recorder.observations[0].Group == -1 &&
                            recorder.observations[0].Rendered &&
                            recorder.groups.Count == 0 && recorder.observations[0].Content.Text == oldText.Text,
                            "Only verified outgoing paint remains, with no hit row or accessibility occlusion group.");
                        var oldGroup = current.Rect.GetChild(0).GetChild(0).GetComponent<CanvasGroup>()!;
                        oldGroup.blocksRaycasts = true;
                        recorder.ObserveOutgoing(currentSource, current.Rect, "/0", null, ref valid);
                        Check(!valid && recorder.nativeReads == 1, "A native outgoing paint that still receives input fails the observation.");
                        oldGroup.blocksRaycasts = false;

                        RectTransform? clip = (RectTransform)current.Rect.GetChild(1);
                        UiCaptureMotion? motion = null;
                        recorder.UnwrapMotionSeat(ref clip, ref motion);
                        Check(clip == next.Child.Rect && motion is { Inert: false } &&
                            motion.Value.Sample.Progress is > 0f and < 1f &&
                            next.Child.Go.GetComponent<TMP_Text>()!.text == incoming.Text,
                            "Actual incoming native paint reports progress and the complete typed literal.");
                        next.Child.Go.GetComponent<TMP_Text>()!.maxVisibleCharacters = 999;
                        clip = (RectTransform)current.Rect.GetChild(1);
                        recorder.UnwrapMotionSeat(ref clip, ref motion);
                        Check(clip == null, "A mismatched native TMP reveal fails the verified layout capture.");
                        TopiaForgeTween.Reset();

                        var driver = new GameObject("watcher").AddComponent<UnityUiGalleryCaptureDriver>();
                        var samples = 0;
                        var requests = 0;
                        driver.Initialize(_ => ++samples == 2, _ => { }, null,
                            watchMotion: true, requested: () => requests++);
                        var lateUpdate = typeof(UnityUiGalleryCaptureDriver).GetMethod("LateUpdate",
                            BindingFlags.NonPublic | BindingFlags.Instance)!;
                        lateUpdate.Invoke(driver, null);
                        Check(samples == 1 && requests == 1 && driver.enabled,
                            "The motion recorder samples its first active frame without a two-frame delay.");
                        lateUpdate.Invoke(driver, null);
                        Check(samples == 2 && !driver.enabled,
                            "The paired recorder remains armed until a successful settled sample.");
                        driver.Release();
                    }

                    private static TopiaForgeTransitionPaint TextSeat(TopiaForgeContainer parent, UiText text)
                    {
                        var child = parent.CreateChild(text.Id!);
                        var label = child.Go.AddComponent<TMP_Text>();
                        label.text = text.Text;
                        var indices = new TMP_Text.Character[text.Text.Length];
                        for (var index = 0; index < indices.Length; index++) indices[index] = new(index);
                        label.textInfo = new(indices);
                        var seat = TopiaForgeTransitionPaint.Wrap(parent, child);
                        seat.Place(new UiLayoutRect(0, 0, 120, 32));
                        return seat;
                    }

                    private static void Check(bool condition, string message)
                    {
                        if (!condition) throw new InvalidOperationException(message);
                    }
                }
            }
            """;
    }
}
