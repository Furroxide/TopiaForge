namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        /// <summary>
        /// The scenario's checks on a solved view, and the helpers its steps read the solved rects with. A rect is left, top,
        /// width and height on the screen, measured from its top left, and two rects are the same within a hundredth.
        /// </summary>
        private const string ScenarioChecks = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Reflection;
            using TopiaForge.ModManager;
            using TopiaForge.ModManager.Core;
            using TopiaForge.Mods;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.Mods.UnityUi
            {
                public static partial class FrontDoorKitScenario
                {
                    private const float Tolerance = 0.01f;

                    /// <summary>
                    /// What a solved view must hold. Each element a layout group places lies inside the group, after the one before
                    /// it. Each panel has a size and holds what is built in it, all but what a scroll view scrolls. A fitted panel
                    /// covers its frame, which is as tall as its content, as is what it holds. No label is shorter than its lines.
                    /// </summary>
                    private static void LaidOut(GameObject root, string surface)
                    {
                        foreach (var group in Tree(root).Where(Laid))
                        {
                            var box = Box(group);
                            var vertical = group.GetComponent<VerticalLayoutGroup>() != null;
                            var placed = Placed(group);
                            for (var index = 0; index < placed.Count; index++)
                            {
                                var part = Box(placed[index]);
                                Require(Inside(part, box), surface + ": " + Path(placed[index]) + " " + Show(part) + " lies inside " + Show(box) + ".");
                                if (index == 0) continue;
                                var before = Box(placed[index - 1]);
                                Require(vertical ? part.Top >= before.Top + before.Height - Tolerance : part.Left >= before.Left + before.Width - Tolerance,
                                    surface + ": " + Path(placed[index]) + " " + Show(part) + " starts after the one before it, " + Show(before) + ".");
                            }
                        }

                        foreach (var panel in Tree(root).Where(IsPanel))
                        {
                            var box = Box(panel);
                            Require(box.Width > 0f && box.Height > 0f, surface + ": the panel " + Path(panel) + " has a size: " + Show(box) + ".");
                            foreach (var part in Held(panel))
                                Require(Inside(Box(part), box), surface + ": " + Path(part) + " " + Show(Box(part)) + " lies inside its panel " + Show(box) + ".");
                            if (panel.GetComponent<LayoutElement>() is not { ignoreLayout: true }) continue;
                            var frame = Parent(panel);
                            Require(Same(box, Box(frame)) && Same(Box(frame).Height, Extent(frame)) && Placed(frame).All(body => Same(Box(body).Height, Extent(body))),
                                surface + ": the panel " + Path(panel) + " covers its frame, which is as tall as its content: " + Show(Box(frame)) + ".");
                        }

                        foreach (var shadow in Tree(root).Where(item => item.name == "Shadow" && Chrome(item)))
                        {
                            var mask = Ancestors(shadow).FirstOrDefault(item => item.name == "Viewport" && Parent(item).GetComponent<ScrollRect>() != null);
                            if (mask == null) continue;
                            var cast = Box(shadow);
                            var view = Box(mask);
                            Require(cast.Left >= view.Left - Tolerance && cast.Left + cast.Width <= view.Left + view.Width + Tolerance,
                                surface + ": the shadow of " + Path(Parent(shadow)) + " " + Show(cast) + " lies inside its scroll view's mask " + Show(view) + ".");
                        }

                        foreach (var label in Tree(root).Select(item => item.GetComponent<TextLayout>()).OfType<TextLayout>())
                        {
                            var box = Box(label.gameObject);
                            Require(box.Height + Tolerance >= label.Lines(box.Width) * label.LineHeight,
                                surface + ": the label " + Path(label.gameObject) + " " + Show(box) + " is as tall as its lines.");
                        }
                    }

                    private static GameObject? followed;
                    private static (float Left, float Top, float Width, float Height) followedAt;

                    /// <summary>
                    /// The kit's scroll-follow, as far as the front door meets it: in the frame the selection moves, after the action
                    /// that moved it and before Unity's end-of-frame layout, it reads the selected control's rect once, and never
                    /// again while the selection stays.
                    /// </summary>
                    private static void FollowTick()
                    {
                        var selected = TopiaForgeInputOwnership.Selected;
                        if (ReferenceEquals(selected, followed)) return;
                        followed = selected;
                        if (selected != null) followedAt = Box(selected);
                    }

                    /// <summary>The end of the frame, when Unity destroys what Destroy was called on during it.</summary>
                    private static void Frame() => UnityEngine.Object.EndOfFrame();

                    /// <summary>How tall a group's placed content is, its padding included.</summary>
                    private static float Extent(GameObject group)
                    {
                        var layout = group.GetComponent<HorizontalOrVerticalLayoutGroup>()!;
                        var placed = Placed(group);
                        if (placed.Count == 0) return layout.padding.vertical;
                        var last = Box(placed[placed.Count - 1]);
                        return group.GetComponent<VerticalLayoutGroup>() != null
                            ? last.Top + last.Height - Box(placed[0]).Top + layout.padding.vertical
                            : placed.Max(part => Box(part).Height) + layout.padding.vertical;
                    }

                    private static UiHost Host() => new UiHost(new TopiaForgeUiOptions { OwnerId = "front-door" });

                    private static (float Left, float Top, float Width, float Height) Box(GameObject target) => ((RectTransform)target.transform).Bounds();

                    private static bool Same(float left, float right) => Math.Abs(left - right) <= Tolerance;

                    private static bool Same((float Left, float Top, float Width, float Height) one, (float Left, float Top, float Width, float Height) other) =>
                        Same(one.Left, other.Left) && Same(one.Top, other.Top) && Same(one.Width, other.Width) && Same(one.Height, other.Height);

                    private static bool Inside((float Left, float Top, float Width, float Height) part, (float Left, float Top, float Width, float Height) box) =>
                        part.Left >= box.Left - Tolerance && part.Top >= box.Top - Tolerance
                        && part.Left + part.Width <= box.Left + box.Width + Tolerance && part.Top + part.Height <= box.Top + box.Height + Tolerance;

                    private static string Show((float Left, float Top, float Width, float Height) box) =>
                        FormattableString.Invariant($"({box.Left:0.##}, {box.Top:0.##}, {box.Width:0.##} by {box.Height:0.##})");

                    private static List<GameObject> Decoration(GameObject panel) =>
                        Children(panel).Where(child => child.name is "Shadow" or "Fill" or "Ring" && child.GetComponent<Image>() != null).ToList();

                    /// <summary>A panel's own shadow, fill or ring: stretched over it, out of the layout.</summary>
                    private static bool Chrome(GameObject target) =>
                        target.name is "Shadow" or "Fill" or "Ring" && target.GetComponent<LayoutElement>() is { ignoreLayout: true };

                    private static bool IsPanel(GameObject target) => target.name == "Panel" && Children(target).Any(child => child.name == "Fill" && Chrome(child));

                    /// <summary>What a panel holds: its active content, with no panel's chrome and nothing a scroll view scrolls.</summary>
                    private static IEnumerable<GameObject> Held(GameObject parent) =>
                        Children(parent).Where(child => child.activeSelf && !Chrome(child))
                            .SelectMany(child => (child.GetComponent<ScrollRect>() != null ? Enumerable.Empty<GameObject>() : Held(child)).Prepend(child));

                    /// <summary>The children a layout group places: active, and not out of the layout.</summary>
                    private static List<GameObject> Placed(GameObject group) =>
                        Children(group).Where(child => child.activeSelf && child.GetComponent<LayoutElement>() is not { ignoreLayout: true }).ToList();

                    /// <summary>The active objects of a tree, its root first.</summary>
                    private static IEnumerable<GameObject> Tree(GameObject root) =>
                        root.activeSelf ? Children(root).SelectMany(Tree).Prepend(root) : Enumerable.Empty<GameObject>();

                    private static List<GameObject> Children(GameObject parent) =>
                        Enumerable.Range(0, parent.transform.childCount).Select(index => parent.transform.GetChild(index).gameObject).ToList();

                    private static IEnumerable<GameObject> Descendants(GameObject parent) =>
                        Children(parent).SelectMany(child => Descendants(child).Prepend(child));

                    private static GameObject Parent(GameObject child) => child.transform.Parent!.gameObject;

                    private static IEnumerable<GameObject> Ancestors(GameObject child)
                    {
                        for (var at = child.transform.Parent; at != null; at = at.Parent) yield return at.gameObject;
                    }

                    private static string Path(GameObject target) =>
                        target.transform.Parent is { } parent ? Path(parent.gameObject) + "/" + target.name : target.name;

                    /// <summary>The root of a view's layer, found through the layer it holds.</summary>
                    private static GameObject Root(object view) => Field<MenuLayer>(view, "layer").Root.Go;

                    private static bool Live(GameObject target) => target;

                    private static bool Laid(GameObject target) => target.GetComponent<HorizontalOrVerticalLayoutGroup>() is { enabled: true };

                    /// <summary>Whether the front door under <paramref name="root"/> shows its lists folded: the Robotopia row is up.</summary>
                    private static bool Folded(GameObject root) =>
                        Lives(root, null).Any(button => button.Go.activeInHierarchy && button.Text.StartsWith(FrontDoorText.NativeGroupTitle + " · ", StringComparison.Ordinal));

                    /// <summary>Whether it shows the lists unfolded: the Robotopia group's own title is up.</summary>
                    private static bool HasLists(GameObject root) => TopiaForgeLabel.Made.Any(label => label.Go && label.Go.activeInHierarchy
                        && label.Go.transform.IsChildOf(root.transform) && label.Text == FrontDoorText.NativeGroupTitle);

                    /// <summary>The live buttons under <paramref name="root"/>, in the order they were made, with <paramref name="text"/> if given.</summary>
                    private static List<TopiaForgeButton> Lives(GameObject root, string? text) => TopiaForgeButton.Made
                        .Where(button => button.Go && button.Go.transform.IsChildOf(root.transform) && (text == null || button.Text == text)).ToList();

                    /// <summary>The first live button under <paramref name="root"/> with <paramref name="text"/>.</summary>
                    private static TopiaForgeButton Live(GameObject root, string text) => Lives(root, text).FirstOrDefault()
                        ?? throw new InvalidOperationException("No live button reads \"" + text + "\" under " + Path(root) + ".");

                    /// <summary>A Back press as a player makes one, through the kit's own dismiss stack: held for a frame, then let go.</summary>
                    private static void PressBack()
                    {
                        TopiaForgeInput.BackDown = true;
                        TopiaForgeDismissStack.TickEscape();
                        TopiaForgeInput.BackDown = false;
                        TopiaForgeDismissStack.TickEscape();
                    }

                    private static T Field<T>(object owner, string name) =>
                        (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

                    private static void Require(bool condition, string message)
                    {
                        if (!condition) throw new InvalidOperationException(message);
                    }
                }
            }
            """;
    }
}
