using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// TopiaForge's one card on Robotopia's own menu, top left, clear of the game's logo, copyright line, build label and
    /// button column. For a profile whose mods change Robotopia's own modes it says which ones and whether the save was
    /// copied; in Safe Mode, or with no mods, it shrinks to a tag. It replaces the three buttons that used to sit over the
    /// copyright line.
    /// </summary>
    internal sealed class CornerCardView
    {
        private const float Width = 600f;
        private const float Margin = 40f;
        private readonly UiHost host;
        private readonly Action openMods;
        private readonly Action openMultiplayer;
        private TopiaForgeContainer? layer;
        private TopiaForgePanel? card;

        internal CornerCardView(UiHost host, Action openMods, Action openMultiplayer)
        {
            this.host = host;
            this.openMods = openMods;
            this.openMultiplayer = openMultiplayer;
        }

        internal bool IsShown => layer != null && layer.Go.activeSelf;

        internal void Show(FrontDoorModel model, bool hasMultiplayer)
        {
            if (layer == null)
            {
                // The HUD band keeps the card under every window, modal and overlay, as the old buttons were.
                layer = host.KitLayer("corner-card", TopiaForgeLayerBand.Hud, TopiaForgeScheme.Paper, interactive: true, persistent: false);
                card = layer.Panel(TopiaForgePanelStyle.Card);
                card.Dock(TopiaForgeCorner.TopLeft, Margin);
                card.FixedWidth(Width);
            }

            host.Clear(card!);
            var body = card!.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg);
            body.FillWidth();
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
                    var save = FrontDoorText.SaveLine(model.Facts.SaveCopy, model.Facts.NowLocal, model.Facts.ToLocal);
                    if (group.Effect == NativeModesEffect.Modified && save.Length != 0)
                        body.Label(save, TopiaForgeTextStyle.Caption)
                            .Tone(group.SaveAtRisk ? TopiaForgeTone.Warning : TopiaForgeTone.Success).PlainText();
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

            layer.Go.SetActive(true);
        }

        internal void Hide()
        {
            if (layer != null) layer.Go.SetActive(false);
        }

        internal void Dispose()
        {
            Hide();
            layer = null;
            card = null;
        }
    }
}
