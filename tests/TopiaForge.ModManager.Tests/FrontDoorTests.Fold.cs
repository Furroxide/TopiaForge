using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// When the front door folds its lists, as a table: at UI scale 1.5 and above whatever the room, and below it only where
    /// the column, less its fixed parts and the hero, leaves the lists less than their documented minimum. Then the wiring:
    /// the coordinator gives the front door a frame to refit, at the menu only, and the view asks the rule.
    /// </summary>
    internal static partial class FrontDoorTests
    {
        private static void ListsFoldAtUiScaleOneAndAHalfOrWhereTheyHaveNoRoom()
        {
            var minimum = FrontDoorRules.ListsMinimumHeight;
            var rows = new (float Scale, float Column, float Fixed, float Hero, bool Folds, string Why)[]
            {
                (1f, 912f, 171f, 247.5f, false, "1920 x 1080 at UI scale 1.0 leaves the lists 493.5"),
                (1f, 912f, 171f, 343.5f, false, "a failed start there still leaves them 397.5"),
                (1f, 767.3f, 171f, 343.5f, false, "a failed start at 2560 x 1080 leaves them 252.8, still room"),
                (1.25f, 580.2f, 171f, 247.5f, false, "2560 x 1080 at 1.25 leaves 161.7, room"),
                (1.25f, 580.2f, 171f, 343.5f, true, "but a failed start there leaves 65.7, so the lists fold by height"),
                (1f, 171f + 247.5f + minimum, 171f, 247.5f, false, "exactly the minimum is room"),
                (1f, 171f + 247.5f + minimum - 0.5f, 171f, 247.5f, true, "half a unit less is not"),
                (1.5f, 552f, 171f, 247.5f, true, "UI scale 1.5 folds them, as the design asks"),
                (1.5f, 4000f, 171f, 100f, true, "even on a column with all the room in the world"),
                (2f, 4000f, 171f, 100f, true, "and so does any scale above it"),
                (1.49f, 4000f, 171f, 100f, false, "just under 1.5, a tall column keeps them"),
                (1f, 0f, 171f, 247.5f, false, "a column with no height yet, before Unity sizes its canvas, folds by scale alone"),
                (1f, -168f, 171f, 247.5f, false, "as does one on a canvas still 0 high"),
                (1.5f, 0f, 0f, 0f, true, "and at 1.5 such a column folds"),
            };
            foreach (var row in rows)
                That(FrontDoorRules.FoldsLists(row.Scale, row.Column, row.Fixed, row.Hero) == row.Folds, "the fold rule: " + row.Why);
            That(FrontDoorRules.FoldScale == 1.5f && minimum == 128f, "the fold starts at the design's UI scale 1.5, and the documented minimum is 128");

            That(FrontDoorText.MoreFolded(1) == "More in this profile · 1 game ›" && FrontDoorText.MoreFolded(3) == "More in this profile · 3 games ›",
                "the folded More row says how many games it holds");
            That(FrontDoorText.NativeFolded(FrontDoorText.ChangedBy(2)) == "Robotopia's own modes · Changed by 2 mods ›" && FrontDoorText.Back == "‹ Back",
                "the folded Robotopia row says what the profile does to the modes, and an opened list goes back with ‹ Back");
        }

        private static void TheFrontDoorRefitsEachFrameAtTheMenu()
        {
            var update = Method(FrontDoorType("MenuFrontDoor"), "Update");
            var ticks = update.DescendantNodes().OfType<StatementSyntax>().Where(statement => IsExactly(statement, "frontDoor.Tick();")).ToList();
            That(ticks.Count == 1, "the coordinator gives the front door one tick a frame");
            var atMenu = ticks[0].Ancestors().OfType<IfStatementSyntax>().FirstOrDefault(statement => IsExactly(statement.Condition, "!atMenu"));
            var covering = ticks[0].Ancestors().OfType<IfStatementSyntax>().FirstOrDefault(statement => IsExactly(statement.Condition, "covering"));
            That(atMenu?.Else != null && atMenu.Else.Statement.Span.Contains(ticks[0].Span)
                    && covering?.Else != null && covering.Else.Statement.Span.Contains(ticks[0].Span),
                "only at the menu, with nothing covering it, every frame and not only when the facts change");

            var view = FrontDoorType("FrontDoorView");
            That(HasStatement(Method(view, "Tick"), "if (scale != seenScale || column != seenColumn) Refit(scale, column);"),
                "the front door refits when the UI scale or its column's height changed, and only then");
            That(HasStatement(Method(view, "Refit"), "var folds = FrontDoorRules.FoldsLists(scale, column, FixedParts(), heroHeight);"),
                "and asks the rule, with the column's fixed parts and the hero as laid out");
            That(IsExactly(ExpressionBody(view, "FixedParts"), "layer!.Height(headerRow!, preferred: true) + layer.Height(divider!, preferred: true)"
                    + " + layer.Height(footerRow!, preferred: true) + 3 * (int)ColumnGap + 2 * (int)ColumnPadding")
                    && !view.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call => call.ToString().Contains("Height(content!, preferred: true)")),
                "the fixed parts are the new header, divider and footer, measured one by one, never the column, which still holds"
                    + " the parts a repeat Show cleared until the frame ends");
            That(HasStatement(Method(view, "Show"), "if (middle != null) Refit(host.EffectiveUiScale, layer!.Height(content!));"),
                "a new front door is fitted as it shows, so it never waits a frame to fold");
            var layer = FrontDoorType("MenuLayer");
            That(IsExactly(((MethodDeclarationSyntax)Method(layer, "Height")).Body!.Statements[1], "LayOut();")
                    && IsExactly(ExpressionBody(layer, "LayOut"), "Canvas.ForceUpdateCanvases()"),
                "the manager's layer lays out what was just built before it reads a preferred height");
            foreach (var (name, focus) in new[] { ("OpenList", "(first ?? back).Focus();"), ("CloseList", "row?.Focus();"), ("BuildLists", "mainFocus?.Focus();") })
            {
                var statements = Method(view, name).DescendantNodes().OfType<StatementSyntax>().Where(statement => statement is not BlockSyntax).ToList();
                var laid = statements.FindIndex(statement => IsExactly(statement, "layer!.LayOut();"));
                var focused = statements.FindIndex(statement => IsExactly(statement, focus));
                That(laid >= 0 && focused > laid,
                    "FrontDoorView." + name + " lays the layer out before it moves the focus: the kit's scroll-follow reads the"
                    + " focused control's rect in that frame and never again");
            }
        }
    }
}
