using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Ui.Ballot;

namespace TopiaForge.UiGallery.Pages
{
    internal static class BallotGalleryPage
    {
        internal const string BallotId = "gallery-ballot";

        private static readonly BallotOption[] Routes =
        {
            new BallotOption("north", "North gate", identity: new UiIdentityRef("sky")),
            new BallotOption("service", "Service road", identity: new UiIdentityRef("blue")),
            new BallotOption("dock", "Loading dock"),
        };
        private static readonly BallotOption[] IllustratedRoutes =
        {
            Routes[0],
            new BallotOption("service", "Service road", image: new UiImageRef("preview-art", "card"),
                identity: new UiIdentityRef("blue")),
            Routes[2],
        };

        internal static OperationResult<IBallot> Open(IModContext context, IReadOnlyList<IPlayer> voters,
            UiSurfaceKind presentation, bool locked, bool includeArt = false) =>
            Ballots.Open(context, new BallotRequest(BallotId, "Choose a route", includeArt ? IllustratedRoutes : Routes,
                context.Ui.ClockTime + 30d)
                .WithSkip("Skip")
                .WithConfirmation(BallotConfirmation.SelectThenConfirm)
                .WithChangeAllowed(!locked)
                .WithPresentation(presentation), voters);
    }
}
