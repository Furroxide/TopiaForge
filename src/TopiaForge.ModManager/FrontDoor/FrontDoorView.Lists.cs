using System.Collections.Generic;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// The front door's two lists, "More in this profile" and Robotopia's own modes, under the hero in the scroll view. Folded,
    /// each is one row that says what it holds; the row opens its list in the hero's place, under "‹ Back", which Back and B
    /// also press. The opened list is the same list with the same buttons, so Robotopia's own modes still go through the
    /// coordinator's gate.
    /// </summary>
    internal sealed partial class FrontDoorView
    {
        private TopiaForgeScrollView? scroll;
        private TopiaForgeContainer? middle;
        private TopiaForgeContainer? heroCard;
        private TopiaForgeContainer? lists;
        private TopiaForgeContainer? opened;
        private TopiaForgeButton? mainFocus;
        private TopiaForgeButton? moreRow;
        private TopiaForgeButton? modesRow;
        private FrontDoorList open;
        private bool folded;
        private bool listsBuilt;
        private bool heroCovered;
        private float heroHeight;

        /// <summary>Which list a folded row opened in the hero's place, if any.</summary>
        private enum FrontDoorList
        {
            None,
            More,
            Modes,
        }

        /// <summary>Decides the fold from the UI scale and the column's height, and builds the lists to match when it changed.</summary>
        private void Refit(float scale, float column)
        {
            seenScale = scale;
            seenColumn = column;
            // Unity measures nothing that is hidden, so the hero keeps the height it had while a list covers it.
            if (!heroCovered) heroHeight = layer!.Height(heroCard!, preferred: true);
            var folds = FrontDoorRules.FoldsLists(scale, column, FixedParts(), heroHeight);
            if (listsBuilt && folds == folded) return;
            folded = folds;
            BuildLists();
        }

        /// <summary>
        /// The column's height outside its scroll view: the header, divider and footer, each measured by itself, with the gaps
        /// between the column's four parts and its padding. Clear has Unity destroy the old parts only at the frame's end, so a
        /// column shown again this frame still holds them, and measuring the column itself would count them too.
        /// </summary>
        private float FixedParts() => layer!.Height(headerRow!, preferred: true) + layer.Height(divider!, preferred: true)
            + layer.Height(footerRow!, preferred: true) + 3 * (int)ColumnGap + 2 * (int)ColumnPadding;

        private void BuildLists()
        {
            listsBuilt = true;
            var reopen = folded ? open : FrontDoorList.None;
            var closed = !folded && open != FrontDoorList.None;
            ShowMain();
            host.Clear(lists!);
            moreRow = modesRow = null;
            var shown = model!;
            if (!folded)
            {
                if (shown.MoreGames.Count != 0) BuildMore(lists!, shown.MoreGames);
                BuildNativeGroup(lists!, shown.NativeGroup);
                // The list that had the focus is gone: the hero's own action takes it back, once it is laid out again.
                if (closed)
                {
                    layer!.LayOut();
                    mainFocus?.Focus();
                }

                return;
            }

            if (shown.MoreGames.Count != 0)
                moreRow = lists!.Button(FrontDoorText.MoreFolded(shown.MoreGames.Count), () => OpenList(FrontDoorList.More),
                    TopiaForgeButtonStyle.Outline).FixedHeight(TopiaForgeTokens.ControlLgHeight);
            modesRow = lists!.Button(FrontDoorText.NativeFolded(shown.NativeGroup.Chip), () => OpenList(FrontDoorList.Modes),
                TopiaForgeButtonStyle.Outline).FixedHeight(TopiaForgeTokens.ControlLgHeight);
            // A rebuild keeps a list the player opened, while it still has something in it.
            if (reopen == FrontDoorList.Modes || (reopen == FrontDoorList.More && moreRow != null)) OpenList(reopen);
        }

        /// <summary>Opens a folded list in the hero's place, under "‹ Back"; its first action takes the focus, or Back.</summary>
        private void OpenList(FrontDoorList which)
        {
            open = which;
            host.Clear(opened!);
            var back = opened!.Row(TopiaForgeGap.Sm).Button(FrontDoorText.Back, CloseList, TopiaForgeButtonStyle.Ghost);
            var first = which == FrontDoorList.More ? BuildMore(opened, model!.MoreGames) : BuildNativeGroup(opened, model!.NativeGroup);
            heroCard!.SetShown(false);
            lists!.SetShown(false);
            opened.SetShown(true);
            heroCovered = true;
            // The kit's scroll-follow reads the focused control's rect this frame and never again: lay the list out first.
            layer!.LayOut();
            scroll!.ScrollToTop();
            (first ?? back).Focus();
        }

        /// <summary>Goes back from an opened list to the front door, with the focus on the row that opened it.</summary>
        private void CloseList()
        {
            if (open == FrontDoorList.None || opened == null) return;
            var row = open == FrontDoorList.More ? moreRow : modesRow;
            ShowMain();
            layer!.LayOut();
            row?.Focus();
        }

        private void ShowMain()
        {
            open = FrontDoorList.None;
            host.Clear(opened!);
            opened!.SetShown(false);
            heroCard!.SetShown(true);
            lists!.SetShown(true);
            heroCovered = false;
        }

        /// <summary>Lets go of the hero, the lists and the rows a rebuild or a lost layer took away; an opened list is remembered.</summary>
        private void ForgetMiddle()
        {
            scroll = null;
            middle = heroCard = lists = opened = headerRow = footerRow = null;
            divider = null;
            mainFocus = moreRow = modesRow = null;
            listsBuilt = heroCovered = false;
            seenScale = seenColumn = float.NaN;
        }

        /// <summary>The more games, each with Play; returns the first Play that can start its game.</summary>
        private TopiaForgeButton? BuildMore(TopiaForgeContainer container, IReadOnlyList<FrontDoorGame> games)
        {
            container.Label(FrontDoorText.MoreGames, TopiaForgeTextStyle.Label).Tone(TopiaForgeTone.Muted);
            TopiaForgeButton? first = null;
            for (var index = 0; index < games.Count; index++)
            {
                var play = BuildGameRow(container, games[index]);
                if (first == null && games[index].CanPlay) first = play;
            }

            return first;
        }

        private TopiaForgeButton BuildGameRow(TopiaForgeContainer content, FrontDoorGame game)
        {
            var row = content.FittedPanel(TopiaForgePanelStyle.Sunken).Row(TopiaForgeGap.Md, TopiaForgeGap.Md);
            layer!.PackageIcon(row, game.PackageId, game.PackageName, 40f);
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
            return play;
        }

        /// <summary>Robotopia's own modes, with their status line; returns the first mode or Restart, the group's first action.</summary>
        private TopiaForgeButton? BuildNativeGroup(TopiaForgeContainer content, FrontDoorNativeGroup group)
        {
            var box = content.FittedPanel(TopiaForgePanelStyle.Sunken).Column(TopiaForgeGap.Sm, TopiaForgeGap.Md);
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
                var first = modes.Button(FrontDoorText.StartDemo, () => actions.StartNative(NativeModeEntry.StartDemo), TopiaForgeButtonStyle.Outline)
                    .FixedHeight(TopiaForgeTokens.ControlLgHeight);
                modes.Button(FrontDoorText.LoadLastSave, () => actions.StartNative(NativeModeEntry.LoadLastSave), TopiaForgeButtonStyle.Outline)
                    .FixedHeight(TopiaForgeTokens.ControlLgHeight);
                modes.Button(FrontDoorText.LevelSelect, () => actions.StartNative(NativeModeEntry.LevelSelect), TopiaForgeButtonStyle.Outline)
                    .FixedHeight(TopiaForgeTokens.ControlLgHeight);
                return first;
            }

            return group.ShowRestart
                ? box.Button(FrontDoorText.RestartWithoutMods, actions.RestartWithoutMods, TopiaForgeButtonStyle.Outline)
                    .FixedHeight(TopiaForgeTokens.ControlLgHeight)
                : null;
        }
    }
}
