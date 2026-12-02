using System;
using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods;

namespace TopiaForge.Ui.Ballot
{
    internal static class BallotViewLayout
    {
        private static readonly UiFlexLayout CardLayout = new UiFlexLayout(UiSpace.Xs);
        internal static readonly UiFlexLayout PanelLayout = new UiFlexLayout(UiSpace.Sm);
        private static readonly UiInsets CardPadding = new UiInsets(UiSpace.Sm);

        internal static UiSurfaceRequest Request(string id, string title, UiSurfaceKind kind, UiNode content)
        {
            var hud = kind == UiSurfaceKind.Hud;
            var request = new UiSurfaceRequest(id, title, string.Empty, kind,
                width: hud ? 516f : 720f, height: 460f, content: content);
            if (hud) return request.WithHudVisibility(UiHudVisibility.Always);
            return kind == UiSurfaceKind.Overlay ? request.WithDismissible(false) : request;
        }

        internal static UiNode Content(UiCountdown countdown, int voted, int eligible, IReadOnlyList<UiNode> cards,
            bool hasIdentity, bool hud, UiNode? roster, IReadOnlyList<UiNode> actions, UiNode? lockedSkip)
        {
            var content = new List<UiNode>
            {
                new UiRow(
                    new UiText(FormattableString.Invariant($"{voted} of {eligible} voted ·"),
                        UiTextStyle.Label, id: "ballot.participation"),
                    countdown)
            };
            var grid = new UiGrid(cards, minimumCellWidth: !hud && hasIdentity ? 224 : 148,
                maximumColumns: 3, id: "ballot.options");
            if (hud)
            {
                content.Add(grid);
                if (lockedSkip != null) content.Add(lockedSkip);
            }
            else
            {
                UiNode scrollingContent = roster == null ? grid : new UiColumn(new UiNode[] { grid, roster }, PanelLayout);
                content.Add(new UiScroll(scrollingContent, height: 252f));
                if (actions.Count > 0) content.Add(new UiRow(actions));
            }
            return new UiColumn(content, PanelLayout);
        }

        internal static UiCard Card(string label, string? detail, UiImageRef? image, UiIdentityRef? identity,
            int index, bool hud, bool selected, int? votes, Action select)
        {
            var indexText = index.ToString(CultureInfo.InvariantCulture);
            var content = new List<UiNode>();
            if (!hud && image != null)
                content.Add(new UiImage(image, string.Empty, 48f, 48f, decorative: true, id: "ballot.image." + indexText));

            var header = hud
                ? (UiNode)new UiText(label, UiTextStyle.Label)
                : new UiButton("ballot.option." + indexText, label, select,
                    selected ? UiButtonStyle.Primary : UiButtonStyle.Secondary);
            var count = votes.HasValue ? CountLabel(votes.Value, "ballot.count." + indexText) : null;
            if (identity != null)
            {
                var swatch = new UiIdentitySwatch(identity, "ballot.identity." + indexText);
                if (hud && count != null)
                {
                    // Keep the read-only label and count in the same row as the fixed identity.
                    var summary = new UiColumn(new[] { header, count }, CardLayout);
                    return new UiCard(new UiRow(swatch, summary), selected: selected, padding: CardPadding,
                        id: "ballot.card." + indexText);
                }
                header = new UiRow(swatch, header);
            }

            if (!hud && !string.IsNullOrEmpty(detail)) content.Add(new UiText(detail));
            if (count != null) content.Add(count);
            return new UiCard(new UiColumn(content, CardLayout), header: header, selected: selected,
                padding: CardPadding, id: "ballot.card." + indexText);
        }

        internal static UiText CountLabel(int count, string id) =>
            new UiText(count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " vote" : " votes"),
                UiTextStyle.Label, id: id);
    }
}
