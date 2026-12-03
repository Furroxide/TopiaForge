using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryWindow
    {
        private readonly Dictionary<(UiSurfaceKind, bool), IdentityGalleryReport> identityReports =
            new Dictionary<(UiSurfaceKind, bool), IdentityGalleryReport>();
        private IdentityGalleryReport? identityReport;
        private GalleryIdentityFallback? identityFallback;

        private void ShowIdentityReport(UiSurfaceKind kind, TopiaForgeScheme scheme)
        {
            if (disposed || preview != null || presentation != null || identityReport != null || identityFallback != null) return;
            var sample = IsSurvivalPreview;
            var key = (kind, sample);
            if (!identityReports.TryGetValue(key, out var report))
            {
                report = new IdentityGalleryReport(ui, scheme, sample,
                    () => ShowSafePreview(IdentityGalleryPages.Palette(kind, sample, PaletteParticipant())),
                    () => ShowIdentityFallback(kind));
                identityReports.Add(key, report);
            }

            identityReport = report;
            active.Close();
            report.Show();
        }

        private void ShowIdentityFallback(UiSurfaceKind kind)
        {
            if (disposed || preview != null || presentation != null || identityFallback != null) return;
            identityFallback = GalleryIdentityFallback.Open(context, kind, PaletteParticipant(),
                PreviewPreferences(ui.AccessibilityProfile));
            if (identityFallback == null) return;
            CloseIdentityReport();
            active.Close();
        }

        private ParticipantId PaletteParticipant()
        {
            var participants = CurrentParticipantIds();
            return participants.Count == 0 ? IdentityGalleryPages.PaletteReference : participants[0];
        }

        private IReadOnlyList<ParticipantId> CurrentParticipantIds()
        {
            if (!context.TryGetMultiplayer(out var session) || session == null)
                return Array.Empty<ParticipantId>();
            var snapshot = session.Snapshot;
            if (snapshot.State == MultiplayerSessionState.Ended) return Array.Empty<ParticipantId>();

            var participants = new List<ParticipantId>(IdentityGalleryPages.MaximumParticipants);
            if (snapshot.LocalParticipantId is { } local) participants.Add(local);
            foreach (var participant in snapshot.Participants)
            {
                if (participants.Count == IdentityGalleryPages.MaximumParticipants) break;
                if (!participant.IsLocal) participants.Add(participant.Id);
            }
            return participants;
        }

        private void CloseIdentityReport()
        {
            identityReport?.Close();
            identityReport = null;
        }

        private void RefreshIdentityReports()
        {
            foreach (var report in identityReports.Values) report.RefreshSwatches();
        }
    }
}
