using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The front door's views and coordinator run only inside the game. Their rules live in <c>FrontDoorRules</c> and are
    /// tested as behaviour; what remains is wiring, checked here in the source, read as C# syntax and compared with the exact
    /// shape each fix needs, so that a guard inverted, a check dropped or a body emptied fails.
    /// </summary>
    internal static partial class FrontDoorTests
    {
        private static void ViewsLetGoOfALayerTheSceneDestroyed()
        {
            foreach (var view in new[] { "FrontDoorView", "CornerCardView", "LaunchCurtainView" })
            {
                var type = FrontDoorType(view);
                var constructor = type.Members.OfType<ConstructorDeclarationSyntax>().Single();
                That(HasStatement(constructor, "host.LayerLost += Lost;"), view + " listens for its layer being destroyed");
                That(HasStatement(Method(type, "Dispose"), "host.LayerLost -= Lost;"), view + " stops listening when disposed");
                That(IsExactly(ExpressionBody(type, "Owns"), "layer != null && ReferenceEquals(layer.Go, root)"),
                    view + " forgets only its own layer, never another destroyed canvas");
                That(IsExactly(ExpressionBody(type, "Alive"), "layer != null && layer.Go != null"),
                    view + " knows a destroyed layer from a live one");

                var lost = (MethodDeclarationSyntax)Method(type, "Lost");
                That(IsExactly(lost.Body!.Statements.First(), "if (!Owns(root)) return;"),
                    view + " ignores any canvas that is not its own layer");
                // The forgetting itself: Lost's own statements, or Forget's when Lost hands over to it.
                var forgetting = lost.Body.Statements.Skip(1).Any(statement => IsExactly(statement, "Forget();"))
                    ? (SyntaxNode)Method(type, "Forget")
                    : lost;
                That(HasStatement(forgetting, "layer = null;"), view + " lets go of the destroyed layer, so the next Show builds a new one");
                if (view != "CornerCardView")
                {
                    That(forgetting.DescendantNodes().OfType<IfStatementSyntax>().Any(statement => IsExactly(statement.Condition, "shown")
                            && HasStatement(statement.Statement, "TopiaForgeDismissStack.Remove(this);")),
                        view + " gives back the navigation a destroyed layer held");
                }

                foreach (var name in new[] { "Hide", "Dispose" })
                {
                    var unguarded = Method(type, name).DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                        .Where(access => access.Name.Identifier.ValueText == "Go")
                        .Where(access => !access.Ancestors().OfType<IfStatementSyntax>().Any(statement =>
                            IsExactly(statement.Condition, "Alive") && statement.Statement.Span.Contains(access.Span)));
                    That(!unguarded.Any(), view + "." + name + " touches its layer only under if (Alive)");
                }
            }
        }

        private static void TheNoticeAsksAgainAndClosesWhenItsQuestionGoes()
        {
            var coordinator = FrontDoorType("MenuFrontDoor");
            var statements = ((MethodDeclarationSyntax)Method(coordinator, "StartAfterNotice")).Body!.Statements.ToList();
            var ask = statements.FindIndex(statement => IsExactly(statement, "var verdict = Ask(entry, fromFrontDoor: true);"));
            var run = statements.FindIndex(statement => IsExactly(statement, "RunNative(entry);"));
            var refuse = statements.FindIndex(statement => statement is IfStatementSyntax check
                && IsExactly(check.Condition, "verdict.Kind == NativeModeVerdictKind.Refuse")
                && check.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>().Any());
            That(ask >= 0 && refuse > ask && run > refuse,
                "the notice's Start asks the gate again and returns on a refusal before anything starts");

            var update = ((MethodDeclarationSyntax)Method(coordinator, "Update")).Body!.Statements;
            That(IsExactly(update.First(), "var starting = TrackStart(out var title, out var world, out var phase);")
                    && update.Any(statement => IsExactly(statement, "var atMenu = AtMenu();")),
                "each frame knows whether a game starts and whether the menu is up");
            That(IsExactly(update.Last(), "if (FrontDoorRules.NoticeMustClose(starting, atMenu, surface)) notice.Close();"),
                "each frame, one rule closes the notice once its question no longer stands");
            That(HasStatement(Method(coordinator, "Render"), "surface = model.Surface;"), "the rule reads the surface just drawn");
        }

        private static void DisposeRemovesTheGuardWhateverTheViewsDo()
        {
            var dispose = ((MethodDeclarationSyntax)Method(FrontDoorType("MenuFrontDoor"), "Dispose")).Body!.Statements;
            That(dispose.Count == 1 && dispose[0] is TryStatementSyntax attempt && attempt.Finally != null
                    && attempt.Finally.Block.Statements.Any(statement => IsExactly(statement, "nativeMenu?.Dispose();")),
                "the guard's patches come off in a finally, whatever the views throw");
        }

        private static void CancelGoesThroughTheRule()
        {
            var cancel = Method(FrontDoorType("MenuFrontDoor"), "CancelStartAsync");
            That(cancel.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(variable => variable.Identifier.ValueText == "action"
                    && variable.Initializer != null && IsExactly(variable.Initializer.Value,
                        "FrontDoorRules.Cancel(snapshot?.Phase ?? WorldSessionPhase.Idle, session != null, plugin.StartupGamePending)")),
                "Cancel asks the rule what to do");
            That(cancel.DescendantNodes().OfType<SwitchSectionSyntax>().Any(section =>
                    section.Labels.Any(label => label.ToString().Contains("CurtainCancelAction.StopSession", StringComparison.Ordinal))
                    && section.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call => IsExactly(call, "session!.StopAsync()"))),
                "a starting session is stopped through its own handle");
            // After the success return, the failure path itself must both tell the player and free Cancel again.
            var body = ((MethodDeclarationSyntax)cancel).Body!.Statements.ToList();
            var succeeded = body.FindIndex(statement => IsExactly(statement, "if (refusal == null) return;"));
            var failurePath = body.Skip(succeeded + 1).ToList();
            That(succeeded >= 0 && failurePath.Any(statement => IsExactly(statement, "curtain.AllowCancel();"))
                    && failurePath.Any(statement => IsExactly(statement,
                        "TopiaForgeToasts.ShowPlain(FrontDoorText.CancelFailed, TopiaForgeTone.Warning, 5f);")),
                "a refused or failed Cancel says so and can be pressed again");
        }

        private static TypeDeclarationSyntax FrontDoorType(string name)
        {
            var folder = Path.Combine(Program.FindRepoRoot(), "src", "TopiaForge.ModManager", "FrontDoor");
            var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
            var parts = Directory.GetFiles(folder, "*.cs")
                .SelectMany(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), options).GetRoot().DescendantNodes()
                    .OfType<ClassDeclarationSyntax>().Where(type => type.Identifier.ValueText == name))
                .ToList();
            if (parts.Count == 0) throw new InvalidOperationException("The front door has no " + name + ".");
            // Partial classes read as one type: the first part, with every part's members.
            return parts[0].WithMembers(SyntaxFactory.List(parts.SelectMany(part => part.Members)));
        }

        private static MemberDeclarationSyntax Method(TypeDeclarationSyntax type, string name)
        {
            var found = type.Members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == name).ToArray();
            if (found.Length != 1) throw new InvalidOperationException(type.Identifier.ValueText + " must declare " + name + " once.");
            return found[0];
        }

        /// <summary>The expression a method or property named <paramref name="name"/> returns with <c>=&gt;</c>.</summary>
        private static ExpressionSyntax ExpressionBody(TypeDeclarationSyntax type, string name)
        {
            var arrow = type.Members.Select(member => member switch
            {
                MethodDeclarationSyntax method when method.Identifier.ValueText == name => method.ExpressionBody,
                PropertyDeclarationSyntax property when property.Identifier.ValueText == name => property.ExpressionBody,
                _ => null,
            }).SingleOrDefault(body => body != null);
            return arrow?.Expression ?? throw new InvalidOperationException(type.Identifier.ValueText + "." + name + " must be => bodied.");
        }

        private static bool HasStatement(SyntaxNode code, string expected) =>
            code.DescendantNodesAndSelf().OfType<StatementSyntax>().Any(statement => IsExactly(statement, expected));

        /// <summary>Whether the code is exactly <paramref name="expected"/>, whatever its layout, spacing or comments.</summary>
        private static bool IsExactly(SyntaxNode code, string expected)
        {
            var parsed = code is StatementSyntax ? (SyntaxNode)SyntaxFactory.ParseStatement(expected) : SyntaxFactory.ParseExpression(expected);
            return Canonical(code) == Canonical(parsed);
        }

        private static string Canonical(SyntaxNode node) =>
            string.Concat(node.DescendantTokens().Select(token => token.ValueText));
    }
}
