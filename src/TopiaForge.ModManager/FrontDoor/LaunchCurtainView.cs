using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// The launch curtain: from the menu's first frame until a game the launcher or the front door started is running, it
    /// covers Robotopia's menu, takes its input, and says what is happening. It survives the scene change into the world, and
    /// Cancel (or Back) returns to the main menu once. It keeps the game's navigation until it hides, so Back never hands the
    /// menu back while a start is still on its way. The curtain is transient; at rest the game's identity is never covered.
    /// </summary>
    internal sealed class LaunchCurtainView : ITopiaForgeDismissable
    {
        private readonly UiHost host;
        private readonly Action cancel;
        private TopiaForgeContainer? layer;
        private TopiaForgeLabel? title;
        private TopiaForgeLabel? subtitle;
        private TopiaForgePhaseStepper? steps;
        private string shownTitle = string.Empty;
        private string shownWorld = string.Empty;
        private int shownStep = -1;
        private bool shown;
        private bool cancelling;

        internal LaunchCurtainView(UiHost host, Action cancel)
        {
            this.host = host;
            this.cancel = cancel;
            host.LayerLost += Lost;
        }

        internal bool IsShown => shown && Alive;

        private bool Alive => layer != null && layer.Go != null;

        TopiaForgeLayerBand ITopiaForgeDismissable.Band => TopiaForgeLayerPriority.Overlay;

        // Back asks for the same Cancel as the button, once; the curtain stays on the stack until the start has stopped.
        void ITopiaForgeDismissable.Dismiss() => Cancel();

        /// <summary>Shows or updates the curtain. Only a changed title, world or step touches the widgets.</summary>
        internal void Show(string gameTitle, string worldName, int loadedMods, WorldSessionPhase phase)
        {
            Build();
            if (!string.Equals(gameTitle, shownTitle, StringComparison.Ordinal) || !string.Equals(worldName, shownWorld, StringComparison.Ordinal))
            {
                shownTitle = gameTitle;
                shownWorld = worldName;
                title!.SetText(gameTitle);
                subtitle!.SetText((worldName.Length == 0 ? string.Empty : worldName + " · ") + FrontDoorText.ModCount(loadedMods));
                steps!.SetLabel(1, FrontDoorText.StartingStep(worldName.Length == 0 ? "the world" : worldName));
                steps.SetLabel(2, FrontDoorText.StartStep(gameTitle));
            }

            var step = phase switch
            {
                WorldSessionPhase.Preparing => 0,
                WorldSessionPhase.LoadingWorld => 1,
                WorldSessionPhase.StartingMode => 2,
                _ => 0,
            };
            if (step != shownStep)
            {
                shownStep = step;
                steps!.MoveTo(step);
            }

            if (shown) return;
            shown = true;
            cancelling = false;
            layer!.Go.SetActive(true);
            TopiaForgeDismissStack.Push(this, TopiaForgeInputClaim.Navigation, layer.Go, removesOnBack: false);
        }

        internal void Hide()
        {
            if (!shown) return;
            shown = false;
            shownStep = -1;
            TopiaForgeDismissStack.Remove(this);
            if (Alive) layer!.Go.SetActive(false);
        }

        internal void Dispose()
        {
            host.LayerLost -= Lost;
            Hide();
            layer = null;
        }

        /// <summary>A Cancel that was refused or failed may be pressed again.</summary>
        internal void AllowCancel() => cancelling = false;

        private void Cancel()
        {
            if (cancelling) return;
            cancelling = true;
            cancel();
        }

        private bool Owns(GameObject root) => layer != null && ReferenceEquals(layer.Go, root);

        private void Lost(GameObject root)
        {
            if (!Owns(root)) return;
            if (shown)
            {
                shown = false;
                TopiaForgeDismissStack.Remove(this);
            }

            layer = null;
            title = null;
            subtitle = null;
            steps = null;
            shownTitle = shownWorld = string.Empty;
            shownStep = -1;
        }

        private void Build()
        {
            if (Alive) return;
            layer = host.KitLayer("launch-curtain", TopiaForgeLayerPriority.Overlay, TopiaForgeScheme.Hud, interactive: true, persistent: true);
            var backdrop = layer.FreeImage("Backdrop");
            backdrop.Stretch();
            var color = host.Theme(TopiaForgeScheme.Hud).SurfaceSunken;
            color.a = 0.97f;
            backdrop.SetColor(color);
            backdrop.Image.raycastTarget = true;

            var column = layer.Column(TopiaForgeGap.Md, TopiaForgeGap.None);
            column.Free();
            var rect = column.Rect;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(1040f, 560f);
            column.Label(FrontDoorText.Starting, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Accent);
            title = column.Label(string.Empty, TopiaForgeTextStyle.Banner).PlainText();
            subtitle = column.Label(string.Empty, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted).PlainText();
            steps = column.PhaseStepper(FrontDoorText.ModsReady, FrontDoorText.StartingStep("the world"), FrontDoorText.StartStep("the game"));
            steps.Start();
            var buttons = column.Row(TopiaForgeGap.Md);
            buttons.Button(FrontDoorText.Cancel, Cancel, TopiaForgeButtonStyle.Outline).FixedWidth(200f)
                .FixedHeight(TopiaForgeTokens.ControlLgHeight);
            column.Label(FrontDoorText.CurtainCancelNote, TopiaForgeTextStyle.Caption).Tone(TopiaForgeTone.Muted);

            var tip = layer.Label(FrontDoorText.CurtainTip, TopiaForgeTextStyle.Caption).Tone(TopiaForgeTone.Muted);
            tip.Dock(TopiaForgeCorner.Bottom, 44f);
            layer.Go.SetActive(false);
        }
    }
}
