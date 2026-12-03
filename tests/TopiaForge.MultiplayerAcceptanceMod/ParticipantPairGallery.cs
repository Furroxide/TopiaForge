using System;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>Source for the paired acceptance fixture, populated from the live listen roster.</summary>
    internal static class ParticipantPairGallery
    {
        internal const string Id = "gallery-participant-pair";
        internal const int VariantCount = 4;
        private static readonly UiIdentityRef HostIdentity = new UiIdentityRef("orange");
        private static readonly UiIdentityRef GuestIdentity = new UiIdentityRef("sky");

        internal static UiSurfaceRequest Create(ParticipantId host, ParticipantId guest, int variant)
        {
            if ((uint)variant >= VariantCount) throw new ArgumentOutOfRangeException(nameof(variant));
            var kind = (variant & 1) == 0 ? UiSurfaceKind.Window : UiSurfaceKind.Hud;
            var content = new UiColumn(new UiNode[]
            {
                UiParticipants.For(host, HostIdentity, id: "pair-host"),
                UiParticipants.For(guest, GuestIdentity, id: "pair-guest"),
            });
            var request = new UiSurfaceRequest(Id, "Participant pair", string.Empty, kind, 470f, 248f, content);
            return (variant & 2) == 0 ? request : request.WithTheme(FoundationPages.TransportTheme);
        }
    }
}
