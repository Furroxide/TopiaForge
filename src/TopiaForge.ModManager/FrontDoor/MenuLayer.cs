using System;
using System.Collections.Generic;
using TopiaForge.Mods.UnityUi;
using TopiaForge.ModManager.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// How one of the main menu's views makes its canvas layers and hears of their loss: the front door, the corner card and
    /// the launch curtain each own one. Every call those views make into Unity, or into the kit's loader-only layers, bands
    /// and input claims, lives here and in <see cref="MenuLayer"/>, so the views use the kit and nothing else. The UI
    /// Gallery compiles the views with a stand-in for these two types and shows them over made-up facts.
    /// </summary>
    internal sealed class MenuLayers : IDisposable
    {
        /// <summary>The band over windows and under modals, where the launch curtain covers the menu.</summary>
        internal const TopiaForgeLayerBand Overlay = TopiaForgeLayerPriority.Overlay;

        private readonly UiHost host;
        private readonly Action<MenuLayer> lost;
        private readonly Func<string, Texture2D?> iconTexture;
        private readonly List<MenuLayer> made = new List<MenuLayer>();

        /// <summary>Listens, until disposed, for the layers this makes being destroyed, and passes each one on to its view.</summary>
        internal MenuLayers(UiHost host, Action<MenuLayer> lost, Func<string, Texture2D?>? iconTexture = null)
        {
            this.host = host;
            this.lost = lost;
            this.iconTexture = iconTexture ?? (_ => null);
            host.LayerLost += Lost;
        }

        /// <summary>Makes an interactive kit layer. One that is not persistent lives in the current scene only.</summary>
        internal MenuLayer Create(string name, TopiaForgeLayerBand band, TopiaForgeScheme scheme, bool persistent)
        {
            // A layer the scene destroyed before the host could say so is not listened for any longer.
            made.RemoveAll(layer => !layer.Alive);
            var layer = new MenuLayer(host.KitLayer(name, band, scheme, interactive: true, persistent: persistent), iconTexture);
            made.Add(layer);
            return layer;
        }

        /// <summary>Stops listening. The layers themselves go with their scene or their host.</summary>
        public void Dispose()
        {
            host.LayerLost -= Lost;
            made.Clear();
        }

        private void Lost(GameObject root)
        {
            var index = made.FindIndex(layer => ReferenceEquals(layer.Root.Go, root));
            if (index < 0) return;
            var layer = made[index];
            made.RemoveAt(index);
            lost(layer);
        }
    }

    /// <summary>One kit layer of a main menu view, with the Unity calls the view makes on it.</summary>
    internal sealed class MenuLayer
    {
        private readonly Func<string, Texture2D?> iconTexture;
        internal MenuLayer(TopiaForgeContainer root, Func<string, Texture2D?> iconTexture)
        { Root = root; this.iconTexture = iconTexture; }

        internal void PackageIcon(TopiaForgeContainer parent, string packageId, string packageName, float size)
        {
            var texture = iconTexture(packageId);
            if (texture == null)
            {
                var monogram = PackageMonogram.Of(packageName, packageId);
                parent.Monogram(monogram.Letter, size, TopiaForgeRgba.Hex(monogram.Colors.TileArgb & 0xffffff),
                    TopiaForgeRgba.Hex(monogram.Colors.LetterArgb & 0xffffff));
                return;
            }
            var slot = parent.Stack("PackageIcon").FixedWidth(size).FixedHeight(size).Flex(0f, 0f);
            var radius = size >= 56f ? TopiaForgeRadius.Control : TopiaForgeRadius.Chip;
            var fill = slot.FreeImage("PackageIconFill").Stretch().Sprite(TopiaForgeSprites.Fill(radius), sliced: true);
            fill.Image.raycastTarget = false;
            fill.SetColor(Color.white);
            fill.Go.AddComponent<Mask>().showMaskGraphic = false;
            var image = new GameObject("PackageIconTexture", typeof(RectTransform), typeof(RawImage));
            image.transform.SetParent(fill.Go.transform, false);
            TopiaForgeAnchors.Stretch((RectTransform)image.transform);
            var raw = image.GetComponent<RawImage>();
            raw.texture = texture;
            raw.raycastTarget = false;
        }

        /// <summary>The layer's own container, which the view builds in.</summary>
        internal TopiaForgeContainer Root { get; }

        /// <summary>Whether the layer still exists: a scene can destroy it before its host says so.</summary>
        internal bool Alive => Root.Go != null;

        /// <summary>Whether the layer itself is active. Ask only while it is <see cref="Alive"/>.</summary>
        internal bool Active => Root.Go.activeSelf;

        internal void SetActive(bool active) => Root.Go.SetActive(active);

        /// <summary>
        /// How tall <paramref name="widget"/> is in this layer, in reference units: as laid out, which is 0 or less until
        /// Unity has sized the layer's canvas, or with <paramref name="preferred"/>, as tall as its content asks, laid out
        /// now. Unity lays out only what is active.
        /// </summary>
        internal float Height(TopiaForgeWidget widget, bool preferred = false)
        {
            if (!preferred) return widget.Rect.rect.height;
            LayOut();
            return LayoutUtility.GetPreferredHeight(widget.Rect);
        }

        /// <summary>
        /// Lays out what was just built or shown now, not at the frame's end. The kit's scroll-follow reads a control's rect
        /// in the frame the control is selected, and never again while it stays selected, so a view lays out before it moves
        /// the focus onto a control it just built or showed.
        /// </summary>
        internal void LayOut() => Canvas.ForceUpdateCanvases();

        /// <summary>
        /// Takes the game's menu navigation for <paramref name="surface"/> while this layer shows. Back never takes the surface
        /// off the stack: it gives the navigation back when it hides. The kit's navigation selects the layer's first control
        /// at the first press; <paramref name="first"/> names that control for the UI Gallery's stand-in, which can take
        /// navigation only while one of the layer's controls is selected.
        /// </summary>
        internal void TakeNavigation(ITopiaForgeDismissable surface, TopiaForgeButton? first = null) =>
            TopiaForgeDismissStack.Push(surface, TopiaForgeInputClaim.Navigation, Root.Go, removesOnBack: false);

        /// <summary>A clear, full-screen catcher: clicks on Robotopia's own buttons beneath the layer never reach them.</summary>
        internal void CatchClicks()
        {
            var catcher = Root.FreeImage("ClickCatcher");
            catcher.Stretch();
            catcher.SetColor(Color.clear);
            catcher.Image.raycastTarget = true;
        }

        /// <summary>A full-screen backdrop in the sunken surface colour of the layer's scheme, taking every click beneath it.</summary>
        internal void Backdrop(float alpha)
        {
            var backdrop = Root.FreeImage("Backdrop");
            backdrop.Stretch();
            var color = Root.Host.Theme(Root.Scheme).SurfaceSunken;
            color.a = alpha;
            backdrop.SetColor(color);
            backdrop.Image.raycastTarget = true;
        }

        /// <summary>
        /// A card panel down the layer's right edge: <paramref name="width"/> wide, <paramref name="side"/> in from the edge,
        /// and clear of the top and the bottom by <paramref name="top"/> and <paramref name="bottom"/>.
        /// </summary>
        internal TopiaForgePanel SidePanel(float width, float side, float top, float bottom)
        {
            var panel = Root.Panel(TopiaForgePanelStyle.Card);
            var rect = panel.Rect;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.offsetMin = new Vector2(-(side + width), bottom);
            rect.offsetMax = new Vector2(-side, -top);
            return panel;
        }
    }
}
