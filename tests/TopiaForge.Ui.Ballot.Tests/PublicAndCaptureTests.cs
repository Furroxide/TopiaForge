using System.Reflection;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.Ui.Ballot.Tests;

internal static partial class Program
{
    private static void AccessibleProfiles()
    {
        var captureCount = 0;
        foreach (var kind in new[] { UiSurfaceKind.Overlay, UiSurfaceKind.Window })
        foreach (var scale in new[] { 1f, 2f })
        foreach (var highContrast in new[] { false, true })
        foreach (var reducedMotion in new[] { false, true })
        {
            using var fixture = new BallotFixture();
            var other = fixture.Join("avery", "Avery");
            var theme = new UiAccessibilityPreferences(highContrast, scale, reducedMotion);
            BallotFixture.Require(fixture.Ui(fixture.Local).ApplyAccessibility(theme));
            BallotFixture.Require(fixture.Ui(other).ApplyAccessibility(theme));
            var request = fixture.Request().WithPresentation(kind).WithSkip("Abstain")
                .WithConfirmation(BallotConfirmation.SelectThenConfirm).WithVotersShown(true);
            using var ballot = fixture.Open(request);
            var host = fixture.Surface(fixture.Local);
            var guest = fixture.Surface(other);
            Click(host, "ballot.option.0");
            Click(host, "ballot.confirm");
            Click(guest, "ballot.option.1");
            fixture.Advance(0.101);
            foreach (var viewport in new[] { new UiCaptureViewport(1920, 1080), new UiCaptureViewport(2560, 1440) })
            foreach (var surface in new[] { host, guest })
            {
                AssertAccessible(surface.Capture(viewport));
                captureCount++;
            }
        }
        Equal(64, captureCount);
        Console.WriteLine($"Ballot package: {captureCount} accessible host and guest captures.");
    }

    private static void PublicApi()
    {
        var assembly = typeof(Ballots).Assembly;
        Sequence(
            new[] { "BallotConfirmation", "BallotOption", "BallotRequest", "BallotResult", "BallotTieBreak", "Ballots", "IBallot" },
            assembly.GetExportedTypes().Select(type => type.Name).Order(StringComparer.Ordinal));
        Sequence(
            new[] { "WithChangeAllowed", "WithConfirmation", "WithPresentation", "WithSkip", "WithTieBreak", "WithVotersShown" },
            typeof(BallotRequest).GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public)
                .Select(method => method.Name).Order(StringComparer.Ordinal));
        True(assembly.GetExportedTypes().All(type => type.IsDefined(typeof(RequiresTopiaForgeAttribute))));
        True(!assembly.IsDefined(typeof(System.Runtime.CompilerServices.InternalsVisibleToAttribute)));
        Sequence(new[] { "TopiaForge.Mods.Abstractions", "TopiaForge.Mods.Multiplayer" },
            assembly.GetReferencedAssemblies().Select(item => item.Name!)
                .Where(name => name.StartsWith("TopiaForge.", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }
}
