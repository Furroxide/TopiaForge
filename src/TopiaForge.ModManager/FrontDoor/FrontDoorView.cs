using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>What the player can do from the front door. The coordinator decides; the view only calls.</summary>
    internal sealed class FrontDoorActions
    {
        public Action<FrontDoorGame> Play = _ => { };
        public Action<FrontDoorGame> Host = _ => { };
        public Action<NativeModeEntry> StartNative = _ => { };
        public Action OpenMods = () => { };
        public Action Join = () => { };
        public Action Settings = () => { };
        public Action Audio = () => { };
        public Action Quit = () => { };
        public Action RestartWithoutMods = () => { };
        public Action OpenSession = () => { };
    }

    /// <summary>
    /// The front door: a Paper panel in the place of Robotopia's button column, built on the kit. It leaves the game's live
    /// scene, logo, copyright line and build label uncovered, takes the game's menu navigation while it shows, and absorbs
    /// clicks on the game's own buttons beneath it. A model change rebuilds it; nothing here allocates per frame. Its layer
    /// lives in the menu scene, so a scene that reloads the menu destroys it: the next Show builds it again.
    /// </summary>
    internal sealed class FrontDoorView : ITopiaForgeDismissable
    {
        private const float PanelWidth = 640f;
        private const float SideMargin = 48f;
        private const float TopMargin = 96f;
        private const float BottomMargin = 72f;
        private const float HeroButtonHeight = 64f;

        private readonly UiHost host;
        private readonly FrontDoorActions actions;
        private TopiaForgeContainer? layer;
        private TopiaForgePanel? panel;
        private bool shown;

        internal FrontDoorView(UiHost host, FrontDoorActions actions)
        {
            this.host = host;
            this.actions = actions;
            host.LayerLost += Lost;
        }

        internal bool IsShown => shown && Alive;

        private bool Alive => layer != null && layer.Go != null;

        TopiaForgeLayerBand ITopiaForgeDismissable.Band => TopiaForgeLayerBand.Window;

        // Back never leaves the front door: there is nowhere behind it, and Quit always asks first.
        void ITopiaForgeDismissable.Dismiss() { }

        internal void Show(FrontDoorModel model)
        {
            Build();
            host.Clear(panel!);
            var column = panel!.Column(TopiaForgeGap.Md, TopiaForgeGap.Lg);
            column.Stretch();
            if (model.Surface == FrontDoorSurface.Waiting) BuildWaiting(column, model);
            else BuildFrontDoor(column, model);

            if (!shown)
            {
                shown = true;
                layer!.Go.SetActive(true);
                TopiaForgeDismissStack.Push(this, TopiaForgeInputClaim.Navigation, layer.Go, removesOnBack: false);
                TopiaForgeMotion.WindowIn(panel);
            }
        }

        internal void Hide()
        {
            if (!shown) return;
            shown = false;
            TopiaForgeDismissStack.Remove(this);
            if (Alive) layer!.Go.SetActive(false);
        }

        internal void Dispose()
        {
            host.LayerLost -= Lost;
            Hide();
            layer = null;
            panel = null;
        }

        private bool Owns(GameObject root) => layer != null && ReferenceEquals(layer.Go, root);

        private void Lost(GameObject root)
        {
            if (!Owns(root)) return;
            Forget();
        }

        /// <summary>Lets go of a layer the scene destroyed, so the next Show builds a new one.</summary>
        private void Forget()
        {
            if (shown)
            {
                shown = false;
                TopiaForgeDismissStack.Remove(this);
            }

            layer = null;
            panel = null;
        }

        private void Build()
        {
            if (Alive) return;
            // A layer destroyed before the host could say so is let go of here.
            Forget();
            layer = host.KitLayer("front-door", TopiaForgeLayerBand.Window, TopiaForgeScheme.Paper, interactive: true, persistent: false);
            // A clear, full-screen catcher: clicks on Robotopia's own buttons beneath the front door never reach them.
            var catcher = layer.FreeImage("ClickCatcher");
            catcher.Stretch();
            catcher.SetColor(Color.clear);
            catcher.Image.raycastTarget = true;

            panel = layer.Panel(TopiaForgePanelStyle.Card);
            var rect = panel.Rect;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.offsetMin = new Vector2(-(SideMargin + PanelWidth), BottomMargin);
            rect.offsetMax = new Vector2(-SideMargin, -TopMargin);
            layer.Go.SetActive(false);
        }

        private void BuildFrontDoor(TopiaForgeContainer column, FrontDoorModel model)
        {
            var header = column.Row(TopiaForgeGap.Md);
            header.FixedHeight(56f);
            var heading = header.Column(TopiaForgeGap.None);
            heading.Flex(1f, 1f);
            heading.Label(FrontDoorText.Brand, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Muted);
            heading.Label(FrontDoorText.ModCount(model.Facts.LoadedModCount) + " loaded", TopiaForgeTextStyle.Heading);
            header.Button(model.ModsButton, actions.OpenMods, TopiaForgeButtonStyle.Outline).FixedWidth(180f)
                .FixedHeight(TopiaForgeTokens.ControlLgHeight);

            if (model.Hero != null) BuildHero(column, model.Hero);
            else if (model.ShowsLoading) BuildLoading(column, model);
            else if (model.ShowsNoGames) BuildNoGames(column, model);

            var scroll = column.Scroll(TopiaForgeGap.Md);
            scroll.Flex(1f, 1f);
            var content = scroll.Content;
            if (model.MoreGames.Count != 0)
            {
                content.Label(FrontDoorText.MoreGames, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Muted);
                foreach (var game in model.MoreGames) BuildGameRow(content, game);
            }

            BuildNativeGroup(content, model.NativeGroup);
            BuildFooter(column, model);
        }

        private void BuildHero(TopiaForgeContainer column, FrontDoorHero hero)
        {
            var card = column.Panel(TopiaForgePanelStyle.Card);
            var body = card.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg);
            body.FillWidth();
            body.Label(hero.Eyebrow, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Accent);
            body.Label(hero.Game.Title, TopiaForgeTextStyle.Display).PlainText();
            if (hero.Game.Description.Length != 0)
                body.Label(hero.Game.Description, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted).PlainText();
            var chips = body.Row(TopiaForgeGap.Sm);
            if (hero.Game.WorldName.Length != 0) chips.Badge(hero.Game.WorldName).PlainText();
            chips.Badge(hero.CanHost ? "Solo or hosted" : "Solo");
            if (hero.Failure.Length != 0)
            {
                body.Label(FrontDoorText.GameDidNotStart(hero.Game.Title), TopiaForgeTextStyle.Heading).Tone(TopiaForgeTone.Danger).PlainText();
                body.Label(hero.Failure, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Danger).PlainText();
            }

            var buttons = body.Row(TopiaForgeGap.Md, expandChildWidth: true);
            var play = buttons.Button(hero.Failure.Length != 0 ? FrontDoorText.TryAgain.ToUpperInvariant() : FrontDoorText.Play,
                () => actions.Play(hero.Game));
            play.FixedHeight(HeroButtonHeight).Flex(3f, 0f);
            if (hero.CanHost)
                buttons.Button(FrontDoorText.Host, () => actions.Host(hero.Game), TopiaForgeButtonStyle.Outline)
                    .FixedHeight(HeroButtonHeight).Flex(2f, 0f);
            // The hero's own action takes the first focus, so a controller or the keyboard starts the profile's game.
            play.Focus();
        }

        private static void BuildLoading(TopiaForgeContainer column, FrontDoorModel model)
        {
            var card = column.Panel(TopiaForgePanelStyle.Card);
            var body = card.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg);
            body.FillWidth();
            // No bar: discovery reports no count to fill it with, and a bar that does not move would mislead.
            body.Label(model.LoadingText, TopiaForgeTextStyle.Heading);
        }

        private static void BuildNoGames(TopiaForgeContainer column, FrontDoorModel model)
        {
            var card = column.Panel(TopiaForgePanelStyle.Card);
            var body = card.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg);
            body.FillWidth();
            body.Label(FrontDoorText.NoGamesTitle, TopiaForgeTextStyle.Heading);
            foreach (var reason in model.NoGameReasons)
                body.Label(reason, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted).PlainText();
        }

        private void BuildGameRow(TopiaForgeContainer content, FrontDoorGame game)
        {
            var row = content.Panel(TopiaForgePanelStyle.Sunken).Row(TopiaForgeGap.Md, TopiaForgeGap.Md);
            row.FillWidth();
            var text = row.Column(TopiaForgeGap.None);
            text.Flex(1f, 1f);
            text.Label(game.Title, TopiaForgeTextStyle.Heading).PlainText();
            var subtitle = game.CanPlay
                ? (game.Description.Length != 0 ? FrontDoorText.FirstSentence(game.Description) : game.WorldName)
                : game.BlockText;
            if (subtitle.Length != 0)
                text.Label(subtitle, TopiaForgeTextStyle.Caption).Tone(game.CanPlay ? TopiaForgeTone.Muted : TopiaForgeTone.Warning).PlainText();
            var play = row.Button(FrontDoorText.PlayRow, () => actions.Play(game), TopiaForgeButtonStyle.Outline);
            play.FixedWidth(120f).FixedHeight(TopiaForgeTokens.ControlLgHeight);
            play.SetEnabled(game.CanPlay);
        }

        private void BuildNativeGroup(TopiaForgeContainer content, FrontDoorNativeGroup group)
        {
            var box = content.Panel(TopiaForgePanelStyle.Sunken).Column(TopiaForgeGap.Sm, TopiaForgeGap.Md);
            box.FillWidth();
            var title = box.Row(TopiaForgeGap.Sm);
            title.Label(FrontDoorText.NativeGroupTitle, TopiaForgeTextStyle.Heading).Flex(1f, 0f);
            title.Badge(group.Chip, group.Effect switch
            {
                NativeModesEffect.Unsupported => TopiaForgeTone.Danger,
                NativeModesEffect.Modified => TopiaForgeTone.Warning,
                _ => TopiaForgeTone.Success,
            });
            box.Label(group.Caption, TopiaForgeTextStyle.Body)
                .Tone(group.SaveAtRisk ? TopiaForgeTone.Warning : TopiaForgeTone.Muted).PlainText();
            if (group.ShowModes)
            {
                var modes = box.Row(TopiaForgeGap.Sm, expandChildWidth: true);
                modes.Button(FrontDoorText.StartDemo, () => actions.StartNative(NativeModeEntry.StartDemo), TopiaForgeButtonStyle.Outline)
                    .FixedHeight(TopiaForgeTokens.ControlLgHeight);
                modes.Button(FrontDoorText.LoadLastSave, () => actions.StartNative(NativeModeEntry.LoadLastSave), TopiaForgeButtonStyle.Outline)
                    .FixedHeight(TopiaForgeTokens.ControlLgHeight);
                modes.Button(FrontDoorText.LevelSelect, () => actions.StartNative(NativeModeEntry.LevelSelect), TopiaForgeButtonStyle.Outline)
                    .FixedHeight(TopiaForgeTokens.ControlLgHeight);
            }
            else if (group.ShowRestart)
            {
                box.Button(FrontDoorText.RestartWithoutMods, actions.RestartWithoutMods, TopiaForgeButtonStyle.Outline)
                    .FixedHeight(TopiaForgeTokens.ControlLgHeight);
            }
        }

        private void BuildFooter(TopiaForgeContainer column, FrontDoorModel model)
        {
            column.Divider();
            var footer = column.Row(TopiaForgeGap.Sm);
            footer.FixedHeight(TopiaForgeTokens.ControlLgHeight);
            if (model.ShowsJoin) footer.Button(FrontDoorText.JoinAGame, actions.Join, TopiaForgeButtonStyle.Ghost);
            footer.Button(FrontDoorText.Settings, actions.Settings, TopiaForgeButtonStyle.Ghost);
            footer.Button(FrontDoorText.Audio, actions.Audio, TopiaForgeButtonStyle.Ghost);
            footer.Spacer();
            footer.Button(FrontDoorText.Quit, actions.Quit, TopiaForgeButtonStyle.Ghost);
        }

        private void BuildWaiting(TopiaForgeContainer column, FrontDoorModel model)
        {
            column.Label(FrontDoorText.WaitingEyebrow, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Accent);
            column.Label(FrontDoorText.WaitingTitle, TopiaForgeTextStyle.Display);
            column.Label(model.WaitingLine, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted).PlainText();
            column.Spacer();
            var row = column.Row(TopiaForgeGap.Md);
            row.Button(FrontDoorText.LeaveGame, actions.OpenSession, TopiaForgeButtonStyle.Outline)
                .FixedHeight(TopiaForgeTokens.ControlLgHeight).Focus();
            row.Spacer();
            row.Button(FrontDoorText.Quit, actions.Quit, TopiaForgeButtonStyle.Ghost);
        }
    }
}
