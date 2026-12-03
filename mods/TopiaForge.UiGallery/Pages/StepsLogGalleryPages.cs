using System;
using System.Globalization;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>Safe Steps and Log compositions shared by Gallery launch and capture fixtures.</summary>
    internal static class StepsLogGalleryPages
    {
        internal const string HorizontalId = "gallery-steps-horizontal";
        internal const string VerticalId = "gallery-steps-vertical";
        internal const string OldestLogId = "gallery-log-oldest";
        internal const string NewestLogId = "gallery-log-newest";
        internal const string StepsId = "gallery-steps";
        internal const string CountdownId = "gallery-steps-clock";
        internal const string LogId = "gallery-log-feed";
        internal const string AppendId = "gallery-log-append";
        internal const double CountdownDuration = 12d;
        internal const int LogSize = 512;
        internal const int BoundedLogSize = 8;
        internal const int VisibleLogRows = 6;
        internal const string WideLogText = "The relay maintenance team fitted a spare latch to the gate. " +
            "Keep it closed until the signal test finishes, then inspect the west landing, verify the indicator " +
            "and record the result before handing the route back to the field team.";
        internal const string WideLogLastTag = "Review before reopening";
        private const double LogOrigin = 1000d;
        private static readonly UiThresholds RelayThresholds = new UiThresholds(8d, 3d);

        internal static UiSurfaceRequest Steps(UiSurfaceKind kind, UiAxis direction, double clockTime, bool sample = false)
        {
            var vertical = direction == UiAxis.Vertical;
            var clock = vertical ? null : UiCountdown.WithFormat(clockTime + CountdownDuration, "Window",
                UiCountdownFormat.MinutesSeconds, RelayThresholds, id: CountdownId);
            var entries = new UiStep[vertical ? 5 : 12];
            entries[0] = new UiStep("Brief", UiStepStatus.Done);
            entries[1] = new UiStep("Relay", UiStepStatus.Active, countdown: clock);
            entries[2] = new UiStep("Gate", UiStepStatus.Failed);
            entries[3] = new UiStep("Ferry", UiStepStatus.Skipped);
            entries[4] = new UiStep("Camp");
            if (!vertical)
            {
                entries[5] = new UiStep("Map");
                entries[6] = new UiStep("Scan");
                entries[7] = new UiStep("Crate");
                entries[8] = new UiStep("Spare");
                entries[9] = new UiStep("Beacon");
                entries[10] = new UiStep("Ration");
                entries[11] = new UiStep("Return");
            }

            var steps = new UiSteps(entries, direction, StepsId);
            var request = Surface(vertical ? VerticalId : HorizontalId, vertical ? "Vertical steps" : "Horizontal steps",
                kind, steps, sample, 900f, 492f);
            return vertical && kind == UiSurfaceKind.Hud ? request.WithHudAnchor(UiHudAnchor.BottomLeft) : request;
        }

        internal static UiSurfaceRequest Log(UiSurfaceKind kind, bool newestFirst, bool sample = false,
            bool bounded = false, bool appended = false, Action? append = null)
        {
            var count = bounded ? BoundedLogSize : LogSize;
            var first = LogSize - count + (appended ? 1 : 0);
            var entries = new UiLogEntry[count];
            var speaker = new UiSpeaker("Mara", new UiIdentityRef(IdentityGalleryPalette.For(sample).Entries[0].Id));
            for (var index = 0; index < count; index++)
                entries[index] = Entry(first + index, speaker);

            UiNode log = new UiLog(entries, LogOrigin, VisibleLogRows, newestFirst, LogId);
            if (kind == UiSurfaceKind.Window)
            {
                log = !appended && append != null
                    ? new UiColumn(log, new UiButton(AppendId, "Append entry", append, UiButtonStyle.Secondary))
                    : new UiColumn(log);
            }
            return Surface(newestFirst ? NewestLogId : OldestLogId, newestFirst ? "Log, newest first" : "Log, oldest first",
                kind, log, sample, 788f, 424f);
        }

        internal static string EntryId(int index) => "gallery-event-" + index.ToString(CultureInfo.InvariantCulture);

        private static UiLogEntry Entry(int index, UiSpeaker speaker)
        {
            var id = EntryId(index);
            return index switch
            {
                506 => new UiLogEntry(LogOrigin - 1, "Relay ready", speaker,
                    tags: Tags(UiPaintRole.Surface, UiPaintRole.Raised), id: id),
                507 => new UiLogEntry(LogOrigin + 7, "<b>Gate</b>\r\nclear", new UiSpeaker("Ivo"),
                    tags: Tags(UiPaintRole.Sunken, UiPaintRole.Selected), id: id),
                508 => new UiLogEntry(LogOrigin + 59, "Map copied", tags: Tags(UiPaintRole.Primary, UiPaintRole.Accent), id: id),
                509 => new UiLogEntry(LogOrigin + 70, "Clear route", speaker, UiTone.Success,
                    Tags(UiPaintRole.Success, UiPaintRole.Warning), id),
                510 => new UiLogEntry(LogOrigin + 3607, "Gate jammed", tone: UiTone.Danger,
                    tags: Tags(UiPaintRole.Danger), id: id),
                511 => new UiLogEntry(LogOrigin + 3608, WideLogText, new UiSpeaker("Maintenance Dispatch", speaker.Identity),
                    tags: new[] { new UiLogTag("Equipment verification", UiPaintRole.Accent),
                        new UiLogTag(WideLogLastTag, UiPaintRole.Warning) }, id: id),
                512 => new UiLogEntry(LogOrigin + 3609, "Latch replaced", speaker, UiTone.Success, Tags(UiPaintRole.Success), id),
                _ => new UiLogEntry(LogOrigin - 507 + index, "Relay poll complete", id: id),
            };
        }

        private static UiLogTag[] Tags(params UiPaintRole[] roles)
        {
            var tags = new UiLogTag[roles.Length];
            for (var index = 0; index < roles.Length; index++)
                tags[index] = new UiLogTag(roles[index].ToString(), roles[index]);
            return tags;
        }

        private static UiSurfaceRequest Surface(string id, string title, UiSurfaceKind kind, UiNode content,
            bool sample, float width, float height)
        {
            var request = new UiSurfaceRequest(id, title, string.Empty, kind, width, height, content);
            if (kind == UiSurfaceKind.Hud)
                request = request.WithHudAnchor(UiHudAnchor.Left).WithHudVisibility(UiHudVisibility.Always);
            return sample ? request.WithTheme(IdentityGalleryPages.SampleTheme) : request;
        }
    }
}
