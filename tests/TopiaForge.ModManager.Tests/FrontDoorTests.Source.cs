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
            That(IsExactly(update.Last(), "if (FrontDoorRules.NoticeMustClose(covering, atMenu, surface)) notice.Close();"),
                "each frame, one rule closes the notice once its question no longer stands");
            That(HasStatement(Method(coordinator, "Render"), "surface = model.Surface;"), "the rule reads the surface just drawn");
        }

        /// <summary>
        /// A covered start that ends short of running outside the menu is remembered, the rule decides what follows, the way
        /// back is asked for once with the curtain saying so, and a refused way back uncovers the game.
        /// </summary>
        private static void AnEndedStartIsWiredBackToTheMenu()
        {
            var coordinator = FrontDoorType("MenuFrontDoor");
            var track = Method(coordinator, "TrackStart");
            That(HasStatement(track, "var shownBefore = curtainActive;")
                    && HasStatement(track, "curtainActive = FrontDoorRules.CurtainShows(shownBefore: shownBefore, "
                        + "waiting: overlay.WaitingInSomeoneElsesGame, starting: FrontDoorRules.IsStarting(phase), atMenu: AtMenu(), "
                        + "startupPending: plugin.StartupGamePending);"),
                "the curtain's rule reads each fact by name, so no two can trade places");
            That(track.DescendantNodes().OfType<IfStatementSyntax>().Any(statement => IsExactly(statement.Condition,
                        "FrontDoorRules.EndedShortOfRunning(shownBefore: shownBefore, showsNow: curtainActive, phase: phase)")
                    && HasStatement(statement.Statement, "startEnded = true;")),
                "a covered start that ends short of running is remembered");
            That(HasStatement(track, "if (!shownBefore && curtainActive) EndStartStory();")
                    && !track.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(assignment =>
                        IsExactly(assignment, "startEnded = false") || IsExactly(assignment, "returnRequested = false")),
                "only a new start ends the last start's story, its way back included, and nothing else in TrackStart does");
            var story = ((MethodDeclarationSyntax)Method(coordinator, "EndStartStory")).Body!.Statements;
            That(story.Count == 3 && IsExactly(story[0], "startEnded = false;") && IsExactly(story[1], "returnRequested = false;")
                    && IsExactly(story[2], "waitStarted = -1d;"),
                "ending a start's story leaves nothing to wait for and no way back to ask for");

            var update = ((MethodDeclarationSyntax)Method(coordinator, "Update")).Body!.Statements;
            That(update.Any(statement => IsExactly(statement, "var afterStart = starting ? EndedStartAction.Nothing : AfterStart(phase, atMenu);"))
                    && update.Any(statement => IsExactly(statement, "var covering = starting || afterStart != EndedStartAction.Nothing;"))
                    && update.OfType<IfStatementSyntax>().Any(statement => IsExactly(statement.Condition, "covering")
                        && HasStatement(statement.Statement, "curtain.ShowReturning(endedTitle, cancelledByPlayer, atMenu);")),
                "the curtain stays up, saying so, while the game goes back to the menu");

            var after = Method(coordinator, "AfterStart");
            That(after.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(variable => variable.Identifier.ValueText == "action"
                    && variable.Initializer != null && IsExactly(variable.Initializer.Value, "FrontDoorRules.AfterCoveredStart(ended: startEnded, "
                        + "waiting: overlay.WaitingInSomeoneElsesGame, phase: phase, atMenu: atMenu, returnRequested: returnRequested)")),
                "what follows an ended start is the rule's to decide");
            That(after.DescendantNodes().OfType<IfStatementSyntax>().Any(statement =>
                    IsExactly(statement.Condition, "action == EndedStartAction.ReturnToMenu")
                    && HasStatement(statement.Statement, "returnRequested = true;")
                    && HasStatement(statement.Statement, "waitStarted = now;")
                    && HasStatement(statement.Statement, "_ = ReturnAfterStartAsync();")),
                "the way back is asked for once, and its wait starts then");
            That(HasStatement(after, "var now = (double)UnityEngine.Time.unscaledTime;"),
                "the wait is measured in real time, whatever the game's time scale");
            That(after.DescendantNodes().OfType<IfStatementSyntax>().Any(statement =>
                    IsExactly(statement.Condition, "action == EndedStartAction.Wait")
                    && statement.Statement.DescendantNodes().OfType<IfStatementSyntax>().Any(deadline =>
                        IsExactly(deadline.Condition, "FrontDoorRules.WaitedTooLong(since: waitStarted, now: now)")
                        && HasStatement(deadline.Statement, "TopiaForgeToasts.ShowPlain(FrontDoorText.ReturnFailed, TopiaForgeTone.Warning, 6f);")
                        && HasStatement(deadline.Statement, "EndStartStory();")
                        && HasStatement(deadline.Statement, "return EndedStartAction.Nothing;"))),
                "a wait that runs out says so and uncovers the game");

            var back = ((MethodDeclarationSyntax)Method(coordinator, "ReturnAfterStartAsync")).Body!.Statements.ToList();
            var returned = back.FindIndex(statement => IsExactly(statement, "if (refusal == null) return;"));
            var refused = back.Skip(returned + 1).ToList();
            That(Method(coordinator, "ReturnAfterStartAsync").DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Any(call => IsExactly(call, "plugin.ReturnToMainMenu()"))
                && returned >= 0
                && refused.Any(statement => IsExactly(statement, "TopiaForgeToasts.ShowPlain(FrontDoorText.ReturnFailed, TopiaForgeTone.Warning, 6f);"))
                && refused.Any(statement => IsExactly(statement, "EndStartStory();")),
                "a refused way back says so and never keeps the player behind the curtain");
        }

        /// <summary>A start shows its failure on its card by the rule, and only Cancel marks a start as the player's doing.</summary>
        private static void ACancelIsNeverShownAsAFailure()
        {
            var coordinator = FrontDoorType("MenuFrontDoor");
            var play = ((MethodDeclarationSyntax)Method(coordinator, "PlayAsync")).Body!.Statements.ToList();
            var reset = play.FindIndex(statement => IsExactly(statement, "cancelledByPlayer = false;"));
            var launch = play.FindIndex(statement => IsExactly(statement, "var (ok, message) = await plugin.LaunchTarget(game.Id);"));
            var shows = play.FindIndex(statement => IsExactly(statement,
                "if (!FrontDoorRules.CardShowsFailure(failed: !ok, cancelledByPlayer: cancelledByPlayer)) return;"));
            That(reset >= 0 && launch > reset && shows > launch, "PLAY starts uncancelled, and its failure shows on its card by the rule");

            var sections = Method(coordinator, "CancelStartAsync").DescendantNodes().OfType<SwitchSectionSyntax>().ToList();
            foreach (var action in new[] { "CurtainCancelAction.StopSession", "CurtainCancelAction.ClearStartup" })
            {
                var section = sections.Single(item => item.Labels.Any(label => label.ToString().Contains(action, StringComparison.Ordinal)));
                That(IsExactly(section.Statements.First(), "cancelledByPlayer = true;"),
                    action + " marks the start as cancelled by the player before it stops it");
            }

            var clear = sections.Single(item => item.Labels.Any(label => label.ToString().Contains("CurtainCancelAction.ClearStartup", StringComparison.Ordinal)))
                .Statements.ToList();
            var asked = clear.FindIndex(statement => IsExactly(statement, "returnRequested = true;"));
            var menu = clear.FindIndex(statement => IsExactly(statement, "var (ok, message) = await plugin.ReturnToMainMenu();"));
            That(asked >= 0 && menu > asked, "a Cancel that asks for the menu itself marks the way back as asked for, so it is never asked twice");
            var cancelBody = ((MethodDeclarationSyntax)Method(coordinator, "CancelStartAsync")).Body!.Statements.ToList();
            var cancelled = cancelBody.FindIndex(statement => IsExactly(statement, "if (refusal == null) return;"));
            That(cancelled >= 0 && cancelBody.Skip(cancelled + 1).Any(statement => IsExactly(statement, "returnRequested = false;")),
                "a refused Cancel leaves no way back marked as asked for");

            That(Method(coordinator, "Changed").DescendantNodes().OfType<IfStatementSyntax>().Any(statement => IsExactly(statement.Condition,
                    "!ReferenceEquals(startupFailure, seenStartupFailure) && FrontDoorRules.CardShowsFailure(failed: startupFailure != null, "
                    + "cancelledByPlayer: cancelledByPlayer)")),
                "a startup failure shows on its card by the same rule");
        }

        private static void TheGateKnowsWhatTheFrontDoorOffers()
        {
            var coordinator = FrontDoorType("MenuFrontDoor");
            That(HasStatement(Method(coordinator, "Render"), "frontDoorOffersModes = model.NativeGroup.ShowModes;")
                    && Method(coordinator, "Ask").DescendantNodes().OfType<AssignmentExpressionSyntax>()
                        .Any(assignment => IsExactly(assignment, "FrontDoorOffersModes = frontDoorOffersModes")),
                "the gate is told whether the front door it would point to offers Robotopia's own modes");
            That(Method(coordinator, "Ask").DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(assignment =>
                    IsExactly(assignment, "GameStarting = curtainActive || startEnded || plugin.StartupGamePending")),
                "a start still stopping, or on its way back to the menu, is a start in progress: a leaked press can't begin the demo");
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
