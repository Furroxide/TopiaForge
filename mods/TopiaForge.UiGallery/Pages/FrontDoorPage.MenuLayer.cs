using System;
using System.Collections.Generic;
using TopiaForge.Mods.UnityUi;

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

    /// <summary>One gallery layer of a front door view, with the calls the view makes on it.</summary>
    internal sealed class MenuLayer
    {
        private bool destroyed;
        private bool active = true;

        internal MenuLayer(TopiaForgeContainer root) => Root = root;

        internal TopiaForgeContainer Root { get; }

        internal bool Alive => !destroyed;

        internal bool Active => active;

        internal void SetActive(bool value)
        {
            active = value;
            Root.SetShown(value);
        }

        /// <summary>
        /// Navigation goes to the layer while one of its controls is selected, as in a kit window. Back takes the surface off,
        /// where the manager's layer keeps it on: the kit has no public way to keep a surface through Back.
        /// </summary>
        internal void TakeNavigation(ITopiaForgeDismissable surface) => Root.PushDismissable(surface);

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
            Root.Destroy();
        }
    }
}
