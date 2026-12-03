namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionNativeTests
    {
        private const string KitBoundary = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.Mods.UnityUi
            {
                internal sealed class UiHost
                {
                    internal bool EffectiveReducedMotion;
                    internal float EffectiveMotion = 1f;
                    internal UiThemeDescriptor? Descriptor;
                }

                public class TopiaForgeWidget
                {
                    internal TopiaForgeWidget(UiHost host, GameObject go) { Host = host; Go = go; }
                    internal UiHost Host { get; }
                    internal GameObject Go { get; }
                    internal RectTransform Rect => Go.Rect;
                    internal (UiThemeDescriptor? Descriptor, bool unused) ResolvedTheme => (Host.Descriptor, false);
                    internal CanvasGroup EnsureCanvasGroup() => Go.GetComponent<CanvasGroup>() ?? Go.AddComponent<CanvasGroup>();
                    internal void SetShown(bool value) => Go.SetActive(value);
                    internal void Destroy() => Go.Destroy();
                }

                internal sealed class TopiaForgeContainer : TopiaForgeWidget
                {
                    internal TopiaForgeContainer(UiHost host, string name = "stage") : base(host, new GameObject(name)) { }
                    internal static GameObject? Focused;
                    internal TopiaForgeContainer CreateChild(string name)
                    {
                        var child = new TopiaForgeContainer(Host, name);
                        child.Rect.SetParent(Rect, false);
                        return child;
                    }
                    internal void ReleaseFocus() { if (Focused?.Rect.IsChildOf(Rect) == true) Focused = null; }
                    internal GameObject Part(string name) => Go.Part(name);
                }

                internal static class TopiaForgeAnchors
                {
                    internal static void Place(RectTransform rect, float x, float y, float w, float h)
                    {
                        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                        rect.anchoredPosition = new Vector2(x, -y);
                        rect.sizeDelta = new Vector2(w, h);
                    }
                    internal static void Stretch(RectTransform rect)
                    {
                        rect.anchorMin = Vector2.zero;
                        rect.anchorMax = Vector2.one;
                        rect.offsetMin = rect.offsetMax = Vector2.zero;
                    }
                }

                internal static class TopiaForgeRuntime { internal static void Ensure() { } }
                internal enum TopiaForgeKey { F11 }
                internal static class TopiaForgeHotkeys
                {
                    internal static object Register(string owner, TopiaForgeKey key, Action request) => request;
                    internal static void Unregister(object token) { }
                }
                internal static class TopiaForgeInputOwnership { internal static UiInputDevice LastViewerDevice; }
                internal static class TopiaForgeIntent { internal static object? Capture() => null; }
                internal static class TopiaForgeLog { internal static void Warn(string message) { } }
                internal static class TopiaForgeCallbacks
                {
                    internal static void Invoke(Action? action, string message) => action?.Invoke();
                    internal static void Resume(object? intent, Action? action, string message) => action?.Invoke();
                }
            }

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    private sealed class UiSurfaceArtwork
                    {
                        internal int Holds;
                        internal Action HoldForOutgoingPaint()
                        {
                            Holds++;
                            return () => Holds--;
                        }
                    }

                    private sealed partial class UnityUiLayoutRenderer
                    {
                        private readonly TopiaForgeContainer stage;
                        private readonly UiNode content;
                        private readonly UiSurfaceArtwork artwork = new();

                        private UnityUiLayoutRenderer(UiHost host, UiNode content, bool shown = true)
                        {
                            stage = new TopiaForgeContainer(host);
                            stage.SetShown(shown);
                            this.content = content;
                            Build(content, stage);
                        }

                        private NativeNode Build(UiNode node, TopiaForgeContainer parent, Vector2? reserved = null)
                        {
                            var view = new NativeNode(parent.CreateChild(node.Id ?? node.GetType().Name));
                            if (node is UiAnimatedSwitcher or UiStaggered) RegisterMotion(node, view);
                            if (node is UiAnimatedSwitcher switcher)
                                view.Container.Rect.sizeDelta = reserved ?? (switcher.Child == null ? Vector2.zero : new Vector2(90, 40));
                            if (node is UiText text)
                            {
                                var label = view.Container.Go.AddComponent<TMP_Text>();
                                label.text = text.Text;
                                var indexes = new List<TMP_Text.Character>();
                                for (var index = 0; index < text.Text.Length; index++)
                                {
                                    if (char.IsLowSurrogate(text.Text[index])) continue;
                                    indexes.Add(new TMP_Text.Character(index));
                                }
                                label.textInfo = new(indexes.ToArray());
                            }
                            if (node is UiButton)
                            {
                                view.Container.Go.AddComponent<Graphic>();
                                view.Container.Go.AddComponent<Selectable>();
                                view.Container.Go.AddComponent<CanvasGroup>().ignoreParentGroups = true;
                            }
                            if (node is UiGraphCanvas graph) RegisterGraphHost(graph, view.Container);
                            var children = UiNodeChildren.Of(node);
                            view.Children = new NativeNode[children.Count];
                            var childSize = node is UiSizedBox { Width: { } width, Height: { } height }
                                ? new Vector2(width, height) : (Vector2?)null;
                            for (var index = 0; index < children.Count; index++)
                                view.Children[index] = Build(children[index], view.Container, childSize);
                            if (children.Count > 0) view.Motion?.Prepare();
                            foreach (var child in view.Children)
                                child.MotionPaint?.Place(new UiLayoutRect(0, 0,
                                    child.Container.Go.Name == "from" ? 180 : 90, 40));
                            return view;
                        }

                        private sealed class NativeNode(TopiaForgeContainer container)
                        {
                            internal TopiaForgeContainer Container { get; } = container;
                            internal NativeNode[] Children { get; set; } = Array.Empty<NativeNode>();
                            internal NativeMotionBinding? Motion { get; set; }
                            internal TopiaForgeTransitionPaint? MotionPaint { get; set; }
                        }
                    }
                }
            }
            """;
    }
}
