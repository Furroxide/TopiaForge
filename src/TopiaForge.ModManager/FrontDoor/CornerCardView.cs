using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// TopiaForge's one card on Robotopia's own menu, top left, clear of the game's logo, copyright line, build label and
    /// button column. For a profile whose mods change Robotopia's own modes it says which ones and whether the save was
    /// copied; in Safe Mode, or with no mods, it shrinks to a tag. It replaces the three buttons that used to sit over the
    /// copyright line. Its layer lives in the menu scene, so a scene that reloads the menu destroys it: the next Show builds
    /// it again.
    /// </summary>
    internal sealed class CornerCardView
    {
        private const float Width = 600f;
        private const float Margin = 40f;
        private readonly UiHost host;
        private readonly Action openMods;
        private readonly Action openMultiplayer;
        private readonly MenuLayers layers;
        private MenuLayer? layer;
        private TopiaForgeContainer? content;

        internal CornerCardView(UiHost host, Action openMods, Action openMultiplayer)
        {
            this.host = host;
            this.openMods = openMods;
            this.openMultiplayer = openMultiplayer;
            layers = new MenuLayers(host, Lost);
        }

        internal bool IsShown => Alive && layer!.Active;

        private bool Alive => layer != null && layer.Alive;

        internal void Show(FrontDoorModel model, bool hasMultiplayer)
        {
            if (!Alive)
            {
                // The HUD band keeps the card under every window, modal and overlay, as the old buttons were.
                layer = layers.Create("corner-card", TopiaForgeLayerBand.Hud, TopiaForgeScheme.Paper, persistent: false);
                // A free panel gets no size from FixedWidth, which only a layout group reads. A column lays the card out at
                // the top left instead: Width wide and as tall as its content. The card is a column too, and a column that
                // stretches its content reports a flexible width, which would stretch the card across the layer: Flex(0, 0)
                // keeps it at Width.
                var corner = layer.Root.Column(TopiaForgeGap.None, TopiaForgeGap.None, expandChildWidth: false).Stretch(Margin, Margin);
                var card = corner.FittedPanel(TopiaForgePanelStyle.Card).FixedWidth(Width).Flex(0f, 0f);
                content = card.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg);
            }

            // Only the content goes: the panel's own fill, ring and shadow are children of the panel too.
            var body = content!;
            host.Clear(body);
            if (model.Surface == FrontDoorSurface.Tag)
            {
                var tag = body.Row(TopiaForgeGap.Md);
                tag.Label(model.TagText, TopiaForgeTextStyle.Label).Flex(1f, 0f);
                tag.Button(FrontDoorText.Mods, openMods, TopiaForgeButtonStyle.Outline).FixedHeight(TopiaForgeTokens.ControlHeight);
            }
            else
            {
                body.Label(FrontDoorText.Brand, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Muted);
                body.Label(FrontDoorText.ModCount(model.Facts.LoadedModCount) + " loaded", TopiaForgeTextStyle.Heading);
                var group = model.NativeGroup;
                if (group.Effect != NativeModesEffect.Unaffected)
                {
                    var line = body.Row(TopiaForgeGap.Sm);
                    line.Badge(group.Effect == NativeModesEffect.Modified ? FrontDoorText.Modded : FrontDoorText.OffInThisProfile,
                        group.Effect == NativeModesEffect.Modified ? TopiaForgeTone.Warning : TopiaForgeTone.Danger);
                    line.Label(model.CornerSentence, TopiaForgeTextStyle.Body).Flex(1f, 0f).PlainText();
                    var save = model.SaveLine;
                    if (group.Effect == NativeModesEffect.Modified && save.Length != 0)
                        body.Label(save, TopiaForgeTextStyle.Caption)
                            .Tone(group.SaveAtRisk ? TopiaForgeTone.Warning : TopiaForgeTone.Success).PlainText();
                    if (model.ButtonsUnchecked)
                        body.Label(model.UncheckedButtonsText, TopiaForgeTextStyle.Caption).Tone(TopiaForgeTone.Warning);
                }
                else
                {
                    body.Label(model.CornerSentence, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted);
                }

                var buttons = body.Row(TopiaForgeGap.Sm);
                buttons.Button(FrontDoorText.Mods, openMods, TopiaForgeButtonStyle.Outline).FixedHeight(TopiaForgeTokens.ControlHeight);
                if (hasMultiplayer)
                    buttons.Button(FrontDoorText.Multiplayer, openMultiplayer, TopiaForgeButtonStyle.Outline)
                        .FixedHeight(TopiaForgeTokens.ControlHeight);
            }

            layer!.SetActive(true);
        }

        internal void Hide()
        {
            if (Alive) layer!.SetActive(false);
        }

        internal void Dispose()
        {
            layers.Dispose();
            Hide();
            layer = null;
            content = null;
        }

        private bool Owns(MenuLayer gone) => ReferenceEquals(layer, gone);

        private void Lost(MenuLayer gone)
        {
            if (!Owns(gone)) return;
            layer = null;
            content = null;
        }
    }
}
