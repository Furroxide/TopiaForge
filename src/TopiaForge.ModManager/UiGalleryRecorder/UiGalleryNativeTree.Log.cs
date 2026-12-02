using System;
using System.Globalization;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        private bool CaptureLog(UiLog source, RectTransform root, string path, UiThemeColor? backdrop)
        {
            if (ChildGraphic<TopiaForgeRoundedImage>(root, "Log fill") is not { isActiveAndEnabled: true } plate)
                return false;
            var scroll = root.Find("Scroll")?.GetComponent<ScrollRect>();
            var rows = scroll == null ? root.Find("Log rows") as RectTransform : scroll.content;
            if (rows == null || scroll != null && (scroll.viewport == null || scroll.velocity.sqrMagnitude > .01f)) return false;
            var fill = Over(plate, backdrop);
            var decoration = Decoration(root, plate, "Log boundary", "Log shadow");
            Add(path, source.Id, nameof(UiLog), plate.rectTransform, State(UiCaptureNodeFlags.RequiresLabel, "Log"),
                new UiCaptureNodePaint(null, fill, decoration.CornerRadius, decoration.BorderWidth, decoration.ShadowX, decoration.ShadowY));
            if (ChildGraphic<TopiaForgeRoundedImage>(root, "Log boundary") is { isActiveAndEnabled: true } edge)
                Add(path + "/edge", null, "LogBoundary", edge.rectTransform, ArtEdge, ArtPaint(edge, backdrop));

            if (scroll != null)
            {
                var input = scroll.GetComponent<TopiaForgeLogInput>();
                if (input == null || input.interactable != (scroll.horizontal || source.Entries.Count > source.VisibleRows)) return false;
                var flags = UiCaptureNodeFlags.RequiresLabel | (input.interactable ? UiCaptureNodeFlags.HitTarget : UiCaptureNodeFlags.None);
                Add(path + "/viewport", null, "LogViewport", scroll.viewport, State(flags, "Scroll log"), default);
            }

            return CaptureLogRows(source, rows, path, fill, scroll != null);
        }

        private bool CaptureLogRows(UiLog source, RectTransform rows, string path, UiThemeColor? fill, bool scroll)
        {
            var rowHeight = 0f;
            var active = 0;
            for (var slot = 0; slot < rows.childCount; slot++)
            {
                if (rows.GetChild(slot) is not RectTransform row || !row.gameObject.activeSelf) continue;
                if (row.name != "Log row" || row.rect.height <= 0f ||
                    rowHeight > 0f && !Mathf.Approximately(rowHeight, row.rect.height)) return false;
                rowHeight = row.rect.height;
                active++;
            }

            if (active == 0) return source.Entries.Count == 0;
            var offset = scroll ? UiLogScroll.Clamp(source, rows.anchoredPosition.y / rowHeight) : UiLogScroll.NewestOffset(source);
            var (first, count) = UiLogScroll.Visible(source, offset, hud: !scroll);
            if (count != active) return false;
            var visible = new RectTransform?[count];
            for (var slot = 0; slot < rows.childCount; slot++)
            {
                if (rows.GetChild(slot) is not RectTransform row || !row.gameObject.activeSelf) continue;
                var index = Mathf.RoundToInt(-row.anchoredPosition.y / rowHeight) - (scroll ? first : 0);
                if ((uint)index >= (uint)count || visible[index] != null) return false;
                visible[index] = row;
            }

            for (var index = 0; index < visible.Length; index++)
            {
                var visual = first + index;
                var author = UiLogScroll.EntryIndex(source, visual);
                if (!CaptureLogRow(source.Entries[author], source.ElapsedAt(author), visible[index]!,
                    ChildPath(path, visual), fill)) return false;
            }

            return true;
        }

        private bool CaptureLogRow(UiLogEntry entry, string elapsed, RectTransform row, string path, UiThemeColor? backdrop)
        {
            var identity = UiIdentityPresentation.Resolve(entry.Speaker?.Identity, Descriptor);
            var fallback = entry.Speaker?.Identity != null && !identity.HasValue;
            var number = identity?.Number.ToString(CultureInfo.InvariantCulture) ??
                (fallback ? UiIdentityPresentation.UnknownNumber : string.Empty);
            var speaker = entry.Speaker == null ? string.Empty : entry.Speaker.Name + ":";
            var swatch = row.Find("Identity swatch") as RectTransform;
            var hasSwatch = swatch?.gameObject.activeSelf == true;
            if (hasSwatch != (number.Length != 0)) return false;
            var group = observations.Count;
            var content = new UiCaptureNodeContent(string.Empty, entry.Text, 0f, 0f,
                CueFlags(UiCaptureNodeFlags.RequiresLabel, entry.Speaker?.Identity != null, hasSwatch),
                identity: entry.Speaker?.Identity?.Id, identityNumber: identity?.Number,
                identityPattern: UiIdentityPresentation.PatternName(identity));
            Add(path, entry.Id, nameof(UiLogEntry), row, content, default, localFallback: fallback);
            if (hasSwatch)
            {
                if (ChildGraphic<TopiaForgeRoundedImage>(swatch, "Identity fill") is not { isActiveAndEnabled: true } fill)
                    return false;
                var pattern = ChildGraphic<TopiaForgeIdentityPatternGraphic>(swatch, "Identity pattern");
                if (identity.HasValue && (pattern == null || pattern.Pattern != identity.Value.Pattern)) return false;
                CaptureSwatch(path, swatch!, fill, pattern, backdrop, fallback);
            }

            if (!GuideText(row, "Log time", path + "/time", "LogTime", elapsed, UiTextStyle.Label, backdrop, inspectEllipsis: true) ||
                !GuideText(row, "Identity number", path + "/number", "IdentityNumber", number, UiTextStyle.Label, backdrop) ||
                !GuideText(row, "Log speaker", path + "/speaker", "LogSpeaker", speaker, UiTextStyle.Label, backdrop, inspectEllipsis: true) ||
                !GuideText(row, "Log text", path + "/text", "LogText", entry.Text, UiTextStyle.Body, backdrop, inspectEllipsis: true) ||
                !CaptureLogTags(entry, row, path, backdrop)) return false;
            RegisterGroup(group);
            return true;
        }

        private bool CaptureLogTags(UiLogEntry entry, RectTransform row, string path, UiThemeColor? backdrop)
        {
            var index = 0;
            for (var slot = 0; slot < row.childCount; slot++)
            {
                if (row.GetChild(slot) is not RectTransform tag || tag.name != "Log tag" || !tag.gameObject.activeSelf) continue;
                if (index >= entry.Tags.Count ||
                    ChildGraphic<TopiaForgeRoundedImage>(tag, "Log tag fill") is not { isActiveAndEnabled: true } fill) return false;
                if (!GuideText(tag, "Log tag label", path + "/tag-" + (index + 1).ToString(CultureInfo.InvariantCulture),
                    "LogTag", entry.Tags[index].Label, UiTextStyle.Label, Over(fill, backdrop), inspectEllipsis: true)) return false;
                index++;
            }
            return index == entry.Tags.Count;
        }
    }
}
