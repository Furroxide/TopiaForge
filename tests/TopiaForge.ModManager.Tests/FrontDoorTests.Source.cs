using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The front door's views and coordinator run only inside the game, so the parts the harness cannot run are checked in
    /// their source, read as C# syntax: a layer the menu scene destroyed is let go of and built again, and the one-time
    /// notice asks the gate again and closes when its question no longer stands.
    /// </summary>
    internal static partial class FrontDoorTests
    {
        private static void ViewsLetGoOfALayerTheSceneDestroyed()
        {
            foreach (var view in new[] { "FrontDoorView", "CornerCardView", "LaunchCurtainView" })
            {
                var type = FrontDoorType(view);
                var constructor = type.Members.OfType<ConstructorDeclarationSyntax>().Single();
                That(SubscribesLayerLost(constructor, "+="), view + " listens for its layer being destroyed");
                That(SubscribesLayerLost(Member(type, "Dispose"), "-="), view + " stops listening when disposed");
                var lost = Member(type, "Lost");
                That(lost.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(assignment =>
                        assignment.Left is IdentifierNameSyntax { Identifier.ValueText: "layer" }
                        && assignment.Right.IsKind(SyntaxKind.NullLiteralExpression))
                    || lost.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call =>
                        call.Expression is IdentifierNameSyntax { Identifier.ValueText: "Forget" }),
                    view + " lets go of a destroyed layer, so the next Show builds a new one");
                foreach (var method in new[] { "Hide", "Dispose" })
                {
                    var unguarded = Member(type, method).DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                        .Where(access => access.Name.Identifier.ValueText == "Go")
                        .Where(access => !access.Ancestors().OfType<IfStatementSyntax>().Any(guard =>
                            guard.Condition.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
                                .Any(name => name.Identifier.ValueText == "Alive")));
                    That(!unguarded.Any(), view + "." + method + " never touches a layer that may be destroyed");
                }
            }
        }

        private static void TheNoticeAsksAgainAndClosesWhenItsQuestionGoes()
        {
            var coordinator = FrontDoorType("MenuFrontDoor");
            var body = Member(coordinator, "StartAfterNotice").DescendantNodes().OfType<InvocationExpressionSyntax>().ToList();
            var ask = body.FindIndex(call => Named(call, "Ask"));
            var run = body.FindIndex(call => Named(call, "RunNative"));
            That(ask >= 0 && run > ask, "the notice's Start asks the gate again before anything starts");

            var update = Member(coordinator, "Update");
            var curtain = update.DescendantNodes().OfType<IfStatementSyntax>()
                .First(statement => statement.Condition.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()
                    .Any(call => Named(call, "TrackStart")));
            That(ClosesNotice(curtain.Statement), "the notice closes when a game starts under it");
            That(update.DescendantNodes().OfType<IfStatementSyntax>().Any(statement =>
                    statement.Condition.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(call => Named(call, "AtMenu"))
                    && ClosesNotice(statement.Statement)),
                "and when the menu is left");
            That(Member(coordinator, "Render").DescendantNodes().OfType<IfStatementSyntax>().Any(statement =>
                    statement.Condition.ToString().Contains("FrontDoorSurface.Waiting", StringComparison.Ordinal)
                    && ClosesNotice(statement.Statement)),
                "and when the player is now waiting in someone else's game");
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

        private static MemberDeclarationSyntax Member(TypeDeclarationSyntax type, string name)
        {
            var found = type.Members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == name).ToArray();
            if (found.Length != 1) throw new InvalidOperationException(type.Identifier.ValueText + " must declare " + name + " once.");
            return found[0];
        }

        private static bool SubscribesLayerLost(SyntaxNode code, string direction) =>
            code.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(assignment =>
                assignment.OperatorToken.ValueText == direction
                && assignment.Left is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "LayerLost" });

        private static bool Named(InvocationExpressionSyntax call, string name) => call.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText == name,
            MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == name,
            _ => false,
        };

        private static bool ClosesNotice(SyntaxNode code) =>
            code.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(call =>
                call.Expression is MemberAccessExpressionSyntax access && access.Name.Identifier.ValueText == "Close"
                && access.Expression is IdentifierNameSyntax { Identifier.ValueText: "notice" });
    }
}
