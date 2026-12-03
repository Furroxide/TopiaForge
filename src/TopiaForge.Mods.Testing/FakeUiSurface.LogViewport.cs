using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiSurface
    {
        private Dictionary<string, (UiLog Log, double Offset, double Horizontal)>? logViewports;

        internal double LogRowOffset(UiLog log, string path)
        {
            var viewports = logViewports;
            return viewports != null && viewports.TryGetValue(UiLogScroll.ViewportKey(log, path), out var entry)
                ? entry.Offset : UiLogScroll.NewestOffset(log);
        }

        internal bool SetLogRowOffset(string id, double offset)
        {
            var viewports = logViewports;
            if (viewports == null || !IsVisible || !double.IsFinite(offset)) return false;
            var key = "id:" + id;
            if (!viewports.TryGetValue(key, out var entry)) return false;
            viewports[key] = (entry.Log, UiLogScroll.Clamp(entry.Log, offset), entry.Horizontal);
            return true;
        }

        internal double LogHorizontalPosition(UiLog log, string path) =>
            logViewports != null && logViewports.TryGetValue(UiLogScroll.ViewportKey(log, path), out var entry)
                ? entry.Horizontal : 0d;

        internal bool SetLogHorizontalPosition(string id, double position)
        {
            var viewports = logViewports;
            if (viewports == null || !IsVisible || !double.IsFinite(position)) return false;
            var key = "id:" + id;
            if (!viewports.TryGetValue(key, out var entry)) return false;
            viewports[key] = (entry.Log, entry.Offset, Math.Clamp(position, 0d, 1d));
            return true;
        }

        private void ReplaceLogViewports(UiNode? content)
        {
            if (Request.Kind is not (UiSurfaceKind.Window or UiSurfaceKind.FullscreenTool)) return;
            Dictionary<string, (UiLog Log, double Offset, double Horizontal)>? next = null;
            Span<int> indices = stackalloc int[UiLayoutTree.MaximumDepth];
            indices[0] = 0;
            CollectLogs(content, indices, 1, ref next);
            logViewports = next;
        }

        private void CollectLogs(UiNode? node, Span<int> indices, int depth,
            ref Dictionary<string, (UiLog Log, double Offset, double Horizontal)>? next)
        {
            if (node == null) return;
            if (node is UiLog log)
            {
                var key = UiLogScroll.ViewportKey(log, log.Id == null ? MakeLogPath(indices[..depth]) : string.Empty);
                var viewport = (Log: log, Offset: UiLogScroll.NewestOffset(log), Horizontal: 0d);
                if (logViewports != null && logViewports.TryGetValue(key, out var previous))
                    viewport = (log, UiLogScroll.Replace(previous.Log, log, previous.Offset), previous.Horizontal);
                (next ??= new Dictionary<string, (UiLog Log, double Offset, double Horizontal)>(StringComparer.Ordinal)).Add(key, viewport);
                return;
            }

            var children = UiNodeChildren.Of(node);
            for (var index = 0; index < children.Count; index++)
            {
                indices[depth] = index;
                CollectLogs(children[index], indices, depth + 1, ref next);
            }
        }

        private static string MakeLogPath(ReadOnlySpan<int> indices)
        {
            var path = new StringBuilder();
            foreach (var index in indices) path.Append('/').Append(index.ToString(CultureInfo.InvariantCulture));
            return path.ToString();
        }
    }
}
