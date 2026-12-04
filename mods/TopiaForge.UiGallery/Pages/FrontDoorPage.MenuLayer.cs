using System;
using System.Collections.Generic;
using TopiaForge.Mods.UnityUi;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// The UI Gallery's stand-in for the manager's <c>MenuLayers</c> (<c>src/TopiaForge.ModManager/FrontDoor/MenuLayer.cs</c>),
    /// which the front door's views make their layers with. It has the same members, built on the kit's public calls only,
    /// since the gallery has no Unity reference and no access to the kit's loader-only layers. Its layers are persistent, so
    /// no scene destroys them and none is ever lost; disposing it destroys them, so disposing a view takes its layers down.
    /// The front door and the corner card sit in the HUD band, under the gallery's own window, so the page stays usable while
    /// they show; the curtain covers the screen in the modal band, as it covers Robotopia's menu.
    /// </summary>
    internal sealed class MenuLayers : IDisposable
    {
        /// <summary>The curtain's band. The manager's overlay band is loader-only; this is the public band above windows.</summary>
        internal const TopiaForgeLayerBand Overlay = TopiaForgeLayerBand.Modal;

        private readonly UiHost host;
        private readonly List<MenuLayer> made = new List<MenuLayer>();

        /// <summary>Makes the gallery's layers on <paramref name="host"/>. They are never lost, so nothing calls the callback.</summary>
        internal MenuLayers(UiHost host, Action<MenuLayer> lost) => this.host = host;

        internal MenuLayer Create(string name, TopiaForgeLayerBand band, TopiaForgeScheme scheme, bool persistent)
        {
            var layer = new MenuLayer(host.Layer("gallery-" + name, band == Overlay ? Overlay : TopiaForgeLayerBand.Hud, scheme,
                interactive: true, persistent: true));
            made.Add(layer);
            return layer;
        }

        /// <summary>Destroys every layer this made.</summary>
        public void Dispose()
        {
            foreach (var layer in made) layer.Destroy();
            made.Clear();
        }
    }

    /// <summary>
    /// One gallery layer of a front door view, with the calls the view makes on it. While its view shows it, it holds a
    /// cursor lease: over a running world the game locks and hides the cursor, and F8 gives back the gallery window's lease
    /// while the views stay up. Every view shows or hides a layer it makes before it returns.
    /// </summary>
    internal sealed class MenuLayer
    {
        private readonly TopiaForgeCursorLease cursor = new TopiaForgeCursorLease();
        private readonly Place place;
        private bool destroyed;
        private bool active = true;

        internal MenuLayer(TopiaForgeContainer root)
        {
            Root = root;
            place = new Place(root);
        }

        internal TopiaForgeContainer Root { get; }

        internal void PackageIcon(TopiaForgeContainer parent, string packageId, string packageName, float size)
        {
            var monogram = PackageMonogram.Of(packageName, packageId);
            parent.Monogram(monogram.Letter, size, TopiaForgeRgba.Hex(monogram.Colors.TileArgb & 0xffffff),
                TopiaForgeRgba.Hex(monogram.Colors.LetterArgb & 0xffffff));
        }

        internal bool Alive => !destroyed;

        internal bool Active => active;

        internal void SetActive(bool value)
        {
            if (destroyed) return;
            active = value;
            Root.SetShown(value);
            cursor.SetActive(value);
            if (!value) place.GiveBack();
        }

        /// <summary>
        /// No height: measuring needs Unity, which the gallery does not reference. The front door then folds its lists by the
        /// UI scale alone, as the manager's does before Unity has sized its canvas.
        /// </summary>
        internal float Height(TopiaForgeWidget widget, bool preferred = false) => 0f;

        /// <summary>
        /// Nothing: laying out now needs Unity, which the gallery does not reference. Here the kit's scroll-follow can still
        /// read a control the front door focuses as it opens a list before Unity has laid it out, and miss it.
        /// </summary>
        internal void LayOut()
        {
        }

        /// <summary>
        /// Holds <paramref name="surface"/>'s place on the dismiss stack while the layer shows, as the manager's layer does (see
        /// <see cref="Place"/>). The kit's public calls take navigation only while one of the layer's controls is selected, so
        /// <paramref name="first"/> takes the focus at once, where the manager's layer leaves it to the kit's first press.
        /// </summary>
        internal void TakeNavigation(ITopiaForgeDismissable surface, TopiaForgeButton? first = null)
        {
            place.Take(surface);
            first?.Focus();
        }

        /// <summary>No catcher, which needs Unity: a click beside the front door reaches what is beneath, the gallery included.</summary>
        internal void CatchClicks()
        {
        }

        /// <summary>An opaque sunken backdrop that takes every click beneath it; the kit offers no public see-through one.</summary>
        internal void Backdrop(float alpha) => Root.Panel(TopiaForgePanelStyle.Sunken).Stretch();

        /// <summary>The manager's side panel, made with the kit's layout instead of anchors: a strip with a spacer and the card.</summary>
        internal TopiaForgePanel SidePanel(float width, float side, float top, float bottom)
        {
            var strip = Root.Row(TopiaForgeGap.None).Stretch(0f, top, side, bottom);
            strip.Spacer();
            return strip.Panel(TopiaForgePanelStyle.Card).FixedWidth(width).Flex(0f, 1f);
        }

        internal void Destroy()
        {
            if (destroyed) return;
            destroyed = true;
            place.GiveBack();
            cursor.Release();
            Root.Destroy();
        }

        /// <summary>
        /// A view's place on the dismiss stack. The manager keeps the view there through Back, which the kit's public calls
        /// cannot: Back takes a surface off the stack, then dismisses it. So the place passes Back on to the view and, unless
        /// the view gave its navigation back meanwhile, takes its place again before the next press. Back on the front door
        /// then does nothing and Back on the curtain cancels it, and no later press falls through to what is beneath.
        /// </summary>
        private sealed class Place : ITopiaForgeDismissable
        {
            private readonly TopiaForgeContainer root;
            private ITopiaForgeDismissable? surface;

            internal Place(TopiaForgeContainer root) => this.root = root;

            public TopiaForgeLayerBand Band => surface?.Band ?? TopiaForgeLayerBand.Window;

            internal void Take(ITopiaForgeDismissable view)
            {
                surface = view;
                root.PushDismissable(this);
            }

            internal void GiveBack()
            {
                if (surface == null) return;
                surface = null;
                TopiaForgeDismissStack.Remove(this);
            }

            public void Dismiss()
            {
                var view = surface;
                if (view == null) return;
                try
                {
                    view.Dismiss();
                }
                finally
                {
                    if (ReferenceEquals(surface, view)) root.PushDismissable(this);
                }
            }
        }
    }
}
