using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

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
    /// clicks on the game's own buttons beneath it. Between its fixed header and footer the hero and the lists scroll, so a
    /// short column never squeezes them, and where the lists would get too little room they fold into one row each (see
    /// <see cref="FrontDoorRules.FoldsLists"/>). The panel is 640 reference units wide at every scale: the kit's canvas
    /// scaler shows that 960 px wide at 1080p and UI scale 1.5, as the design asks. A model change rebuilds it; a frame with
    /// nothing new allocates nothing. Its layer lives in the menu scene, so a scene that reloads the menu destroys it: the
    /// next Show builds it again.
    /// </summary>
    internal sealed partial class FrontDoorView : ITopiaForgeDismissable
    {
        private const float PanelWidth = 640f;
        private const float SideMargin = 48f;
        private const float TopMargin = 96f;
        private const float BottomMargin = 72f;
        private const float HeroButtonHeight = 64f;
        private const TopiaForgeGap ColumnGap = TopiaForgeGap.Md;
        private const TopiaForgeGap ColumnPadding = TopiaForgeGap.Lg;

        /// <summary>
        /// The scroll view's padding: room for a card's shadow, which falls <see cref="TopiaForgeTokens.ShadowCardX"/> to its
        /// left, so the viewport's mask never cuts it. The column's own padding stays as it is.
        /// </summary>
        private static readonly TopiaForgeGap ShadowRoom = (TopiaForgeGap)(int)Math.Ceiling(-TopiaForgeTokens.ShadowCardX);

        private readonly UiHost host;
        private readonly FrontDoorActions actions;
        private readonly MenuLayers layers;
        private MenuLayer? layer;
        private TopiaForgePanel? panel;
        private TopiaForgeContainer? content;
        private TopiaForgeContainer? headerRow;
        private TopiaForgeWidget? divider;
        private TopiaForgeContainer? footerRow;
        private FrontDoorModel? model;
        private bool shown;
        private float seenScale = float.NaN;
        private float seenColumn = float.NaN;

        internal FrontDoorView(UiHost host, FrontDoorActions actions, Func<Action<MenuLayer>, MenuLayers>? makeLayers = null)
        {
            this.host = host;
            this.actions = actions;
            layers = makeLayers?.Invoke(Lost) ?? new MenuLayers(host, Lost);
        }

        internal bool IsShown => shown && Alive;

        private bool Alive => layer != null && layer.Alive;

        TopiaForgeLayerBand ITopiaForgeDismissable.Band => TopiaForgeLayerBand.Window;

        // Back never leaves the front door: there is nowhere behind it, and Quit always asks first. On a list opened from its
        // folded row, Back goes back to the front door.
        void ITopiaForgeDismissable.Dismiss() => CloseList();

        internal void Show(FrontDoorModel model)
        {
            Build();
            this.model = model;
            // Only the content goes: the panel's own fill, ring and shadow are children of the panel too.
            host.Clear(content!);
            ForgetMiddle();
            if (model.Surface == FrontDoorSurface.Waiting) BuildWaiting(content!, model);
            else BuildFrontDoor(content!, model);

            if (!shown)
            {
                shown = true;
                layer!.SetActive(true);
                layer.TakeNavigation(this);
                TopiaForgeMotion.WindowIn(panel!);
            }

            // Unity lays out only what is active, so the lists are fitted once the layer shows.
            if (middle != null) Refit(host.EffectiveUiScale, layer!.Height(content!));
        }

        /// <summary>
        /// Folds or unfolds the lists when the UI scale or the column's height changed since the last frame: a new canvas gets
        /// its size a frame after it is made, and the player can change either. A frame with nothing new compares two numbers.
        /// </summary>
        internal void Tick()
        {
            if (!IsShown || middle == null) return;
            var scale = host.EffectiveUiScale;
            var column = layer!.Height(content!);
            if (scale != seenScale || column != seenColumn) Refit(scale, column);
        }

        internal void Hide()
        {
            if (!shown) return;
            shown = false;
            open = FrontDoorList.None;
            TopiaForgeDismissStack.Remove(this);
            if (Alive) layer!.SetActive(false);
        }

        internal void Dispose()
        {
            layers.Dispose();
            Hide();
            layer = null;
            panel = null;
            content = null;
            ForgetMiddle();
        }

        private bool Owns(MenuLayer gone) => ReferenceEquals(layer, gone);

        private void Lost(MenuLayer gone)
        {
            if (!Owns(gone)) return;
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
            content = null;
            open = FrontDoorList.None;
            ForgetMiddle();
        }

        private void Build()
        {
            if (Alive) return;
            // A layer destroyed before the host could say so is let go of here.
            Forget();
            layer = layers.Create("front-door", TopiaForgeLayerBand.Window, TopiaForgeScheme.Paper, persistent: false);
            // A clear, full-screen catcher: clicks on Robotopia's own buttons beneath the front door never reach them.
            layer.CatchClicks();
            panel = layer.SidePanel(PanelWidth, SideMargin, TopMargin, BottomMargin);
            content = panel.Column(ColumnGap, ColumnPadding);
            content.Stretch();
            layer.SetActive(false);
        }

        private void BuildFrontDoor(TopiaForgeContainer column, FrontDoorModel model)
        {
            headerRow = column.Row(TopiaForgeGap.Md);
            headerRow.FixedHeight(56f);
            var heading = headerRow.Column(TopiaForgeGap.None);
            heading.Flex(1f, 0f);
            heading.Label(FrontDoorText.Brand, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Muted);
            heading.Label(FrontDoorText.ModCount(model.Facts.LoadedModCount) + " loaded", TopiaForgeTextStyle.Heading);
            headerRow.Button(model.ModsButton, actions.OpenMods, TopiaForgeButtonStyle.Outline).FixedWidth(180f)
                .FixedHeight(TopiaForgeTokens.ControlLgHeight);

            // The hero and the lists scroll between the fixed header and footer: a short column scrolls them, never squeezes.
            scroll = column.Scroll(TopiaForgeGap.Md, ShadowRoom);
            scroll.Flex(1f, 1f);
            middle = scroll.Content;
            heroCard = model.Hero != null ? BuildHero(middle, model.Hero)
                : model.ShowsLoading ? BuildLoading(middle, model) : BuildNoGames(middle, model);
            lists = middle.Column(TopiaForgeGap.Md);
            opened = middle.Column(TopiaForgeGap.Md);
            opened.SetShown(false);
            BuildFooter(column, model);
        }

        private TopiaForgeContainer BuildHero(TopiaForgeContainer column, FrontDoorHero hero)
        {
            var card = column.FittedPanel(TopiaForgePanelStyle.Card);
            var body = card.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg);
            var heading = body.Row(TopiaForgeGap.Lg);
            var iconColumn = heading.Column(TopiaForgeGap.None).FixedWidth(72f).Flex(0f, 1f);
            layer!.PackageIcon(iconColumn, hero.Game.PackageId, hero.Game.PackageName, 72f);
            var title = heading.Column(TopiaForgeGap.Sm);
            title.Flex(1f, 0f);
            title.Label(hero.Eyebrow, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Accent);
            title.Label(hero.Game.Title, TopiaForgeTextStyle.Display).PlainText();
            if (hero.Game.Description.Length != 0)
                title.Label(hero.Game.Description, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted).PlainText();
            var chips = title.Row(TopiaForgeGap.Sm);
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
            mainFocus = play;
            return card;
        }

        private static TopiaForgeContainer BuildLoading(TopiaForgeContainer column, FrontDoorModel model)
        {
            var card = column.FittedPanel(TopiaForgePanelStyle.Card);
            // No bar: discovery reports no count to fill it with, and a bar that does not move would mislead.
            card.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg).Label(model.LoadingText, TopiaForgeTextStyle.Heading);
            return card;
        }

        private static TopiaForgeContainer BuildNoGames(TopiaForgeContainer column, FrontDoorModel model)
        {
            var card = column.FittedPanel(TopiaForgePanelStyle.Card);
            var body = card.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg);
            body.Label(FrontDoorText.NoGamesTitle, TopiaForgeTextStyle.Heading);
            foreach (var reason in model.NoGameReasons)
                body.Label(reason, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted).PlainText();
            return card;
        }

        private void BuildFooter(TopiaForgeContainer column, FrontDoorModel model)
        {
            divider = column.Divider();
            footerRow = column.Row(TopiaForgeGap.Sm);
            footerRow.FixedHeight(TopiaForgeTokens.ControlLgHeight);
            if (model.ShowsJoin) footerRow.Button(FrontDoorText.JoinAGame, actions.Join, TopiaForgeButtonStyle.Ghost);
            footerRow.Button(FrontDoorText.Settings, actions.Settings, TopiaForgeButtonStyle.Ghost);
            footerRow.Button(FrontDoorText.Audio, actions.Audio, TopiaForgeButtonStyle.Ghost);
            footerRow.Spacer().Flex(1f, 0f);
            footerRow.Button(FrontDoorText.Quit, actions.Quit, TopiaForgeButtonStyle.Ghost);
        }

        private void BuildWaiting(TopiaForgeContainer column, FrontDoorModel model)
        {
            open = FrontDoorList.None;
            column.Label(FrontDoorText.WaitingEyebrow, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Accent);
            column.Label(FrontDoorText.WaitingTitle, TopiaForgeTextStyle.Display);
            column.Label(model.WaitingLine, TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted).PlainText();
            column.Spacer();
            var row = column.Row(TopiaForgeGap.Md);
            row.Button(FrontDoorText.LeaveGame, actions.OpenSession, TopiaForgeButtonStyle.Outline)
                .FixedHeight(TopiaForgeTokens.ControlLgHeight).Focus();
            row.Spacer().Flex(1f, 0f);
            row.Button(FrontDoorText.Quit, actions.Quit, TopiaForgeButtonStyle.Ghost);
        }
    }
}
