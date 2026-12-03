using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        internal static void RunConsumers(string root)
        {
            const string kit = "src/TopiaForge.Mods.UnityUi/";
            const string manager = "src/TopiaForge.ModManager/";
            var sources = new[]
            {
                kit + "Widgets/TopiaForgeParticipantView.cs",
                kit + "Widgets/TopiaForgeParticipantView.Layout.cs",
                kit + "Widgets/TopiaForgeIdentitySwatch.cs",
                kit + "Widgets/TopiaForgeTableColumn.cs",
                kit + "Rendering/TopiaForgeIdentityPatternGraphic.cs",
                kit + "Rendering/TopiaForgeRoundedImage.cs",
                kit + "Layout/TopiaForgeAnchors.cs",
                kit + "Core/TopiaForgeCorner.cs",
                kit + "Core/TopiaForgePlainText.cs",
                kit + "Text/TopiaForgeTypography.cs",
                kit + "Text/TopiaForgeTypographyMetrics.cs",
                manager + "Overlay/MultiplayerParticipantRow.cs",
                manager + "Overlay/Multiplayer/IMultiplayerParticipantRow.cs",
                manager + "Overlay/Multiplayer/MultiplayerSessionView.cs",
                manager + "Overlay/Multiplayer/MultiplayerVoicePlayersView.cs",
                manager + "Multiplayer/MultiplayerDiagnosticRedactor.cs",
                manager + "Multiplayer/Sessions/HostText.cs",
                manager + "Multiplayer/Screens/IMultiplayerScreens.cs",
                manager + "Multiplayer/Screens/ConnectingSteps.cs",
                manager + "Multiplayer/Screens/MultiplayerPrivacyText.cs",
                manager + "Multiplayer/Screens/PromptPresentation.cs",
                manager + "Multiplayer/Screens/IVoiceScreen.cs",
                manager + "Multiplayer/Screens/MultiplayerScreenModels.cs",
                manager + "Multiplayer/Screens/VoiceConsentQuestion.cs",
                manager + "Multiplayer/Voice/VoiceText.cs",
                "mods/Shared/DiagnosticPathRedactor.cs",
                "tests/Shared/AllocationProbe.cs",
            };
            // Keep the actual participant widget and extend its Unity doubles with the two list APIs.
            var boundary = Boundaries
                .Replace("public class Transform : Component", "public partial class Transform : Component", StringComparison.Ordinal)
                .Replace("public sealed class RectTransform", "public sealed partial class RectTransform", StringComparison.Ordinal)
                .Replace("public sealed class GameObject", "public sealed partial class GameObject", StringComparison.Ordinal)
                .Replace("public sealed class UiHost", "public sealed partial class UiHost", StringComparison.Ordinal)
                .Replace("public class TopiaForgeContainer", "public partial class TopiaForgeContainer", StringComparison.Ordinal)
                .Replace("internal static class TopiaForgeTokens", "internal static partial class TopiaForgeTokens", StringComparison.Ordinal)
                .Replace("Go = go;", "Go = go; Go.Widget = this;", StringComparison.Ordinal);
            var trees = sources.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file)), path: file))
                .Append(CSharpSyntaxTree.ParseText(boundary, path: "ParticipantNativeBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(ConsumerBoundaries, path: "ParticipantConsumerBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(ConsumerScenarios, path: "ParticipantConsumerScenarios.cs"));
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("UnityEngine", StringComparison.Ordinal) &&
                    Path.GetFileName(path) != "TopiaForge.Mods.UnityUi.dll")
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager", trees, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var emit = compilation.Emit(bytes);
            if (!emit.Success)
                throw new InvalidOperationException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
            var run = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.ModManager.ParticipantConsumerProbe", true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
            ((Action)run.CreateDelegate(typeof(Action)))();
        }
    }
}
