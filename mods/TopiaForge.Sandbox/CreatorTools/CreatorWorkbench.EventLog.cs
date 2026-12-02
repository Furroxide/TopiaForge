using System;
using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods;

namespace TopiaForge.CreatorTools.Shared
{
    internal sealed partial class CreatorWorkbench
    {
        private const int MaximumEventLogEntries = 512;
        private const string EventLogId = "event-log";

        private static readonly UiLogTag[] ActionSucceeded = { new UiLogTag("Succeeded", UiPaintRole.Success) };
        private static readonly UiLogTag[] ActionFailed = { new UiLogTag("Failed", UiPaintRole.Danger) };
        private static readonly UiLogTag[] ConditionTrue = { new UiLogTag("True") };
        private static readonly UiLogTag[] ConditionFalse = { new UiLogTag("False") };

        private readonly Queue<UiLogEntry> eventLog = new Queue<UiLogEntry>();
        private bool showingEventLog;
        private double eventLogOrigin;
        private long eventLogRun;
        private UiNode? eventLogPage;

        private bool HasEventLog => options.ProjectScope == CreatorProjectScope.Sandbox;

        private void ResetEventLog()
        {
            showingEventLog = false;
            eventLogOrigin = 0d;
            eventLogRun = 0;
            eventLog.Clear();
            eventLogPage = null;
        }

        private void RecordEventAction(CreatorGraphNodeKind kind, int step, OperationResult<bool> result)
        {
            var tags = kind == CreatorGraphNodeKind.StateCondition && result.Succeeded
                ? (result.Value ? ConditionTrue : ConditionFalse)
                : (result.Succeeded && result.Value ? ActionSucceeded : ActionFailed);
            var id = "run-" + eventLogRun.ToString(CultureInfo.InvariantCulture) + "-step-" + step.ToString(CultureInfo.InvariantCulture);
            var entry = new UiLogEntry(context.Ui.ClockTime, GraphTitle(kind), tags: tags, id: id);
            if (eventLog.Count == MaximumEventLogEntries) eventLog.Dequeue();
            eventLog.Enqueue(entry);
            eventLogPage = null;
        }

        private UiNode BuildEventLogPage()
        {
            if (eventLogPage != null) return eventLogPage;

            var rows = new List<UiNode>
            {
                new UiRow(
                    new UiButton("back-to-event-projects", "Back to event projects", () => SetEventLogPage(false), UiButtonStyle.Secondary),
                    new UiButton("hide-workbench", "Hide", requestHide, UiButtonStyle.Ghost),
                    new UiButton("end-session", "End Session & Restore", ConfirmEndSession, UiButtonStyle.Danger)),
                new UiText("EVENT LOG", UiTextStyle.Heading),
            };
            if (eventLog.Count == 0) rows.Add(new UiText("No event actions have run.", UiTextStyle.Caption, UiTone.Muted));
            rows.Add(new UiLog(eventLog, origin: eventLogOrigin, id: EventLogId));
            return eventLogPage = new UiColumn(rows);
        }

        private void SetEventLogPage(bool show)
        {
            if (window == null || showingEventLog == show) return;
            var result = window.SetContent(show ? BuildEventLogPage() : BuildWorkbenchContent());
            if (result.Succeeded) showingEventLog = show;
            else context.Ui.ShowToast(result.ErrorMessage, UiTone.Danger);
        }

        private void RefreshVisibleEventLog()
        {
            if (showingEventLog && eventLogPage == null && window?.IsVisible == true)
                window.SetContent(BuildEventLogPage());
        }
    }
}
