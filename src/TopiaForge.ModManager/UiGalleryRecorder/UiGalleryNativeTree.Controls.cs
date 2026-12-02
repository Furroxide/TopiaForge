using System;
using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        private bool Control(UiNode fixture, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            switch (fixture)
            {
                case UiButton button:
                    var buttonControl = rect.GetComponent<Button>();
                    if (buttonControl == null) return false;
                    var buttonFill = Over(buttonControl.targetGraphic, backdrop);
                    var buttonFlags = Flags(buttonControl) | ControlMarks(path, buttonControl, button.Label, buttonFill, backdrop);
                    HitAndFocus(path, buttonControl, button.Label, backdrop);
                    return Text(path, button.Id, nameof(UiButton), Named<TMP_Text>(rect, "Label"), button.Label, UiTextStyle.Label,
                        buttonFill, buttonFlags, Decoration(rect, buttonControl.targetGraphic));
                case UiToggle toggle:
                    return Toggle(toggle, rect, path, backdrop);
                case UiCheckbox checkbox:
                    return Checkbox(checkbox, rect, path, backdrop);
                case UiSlider slider:
                    return Slider(slider, rect, path, backdrop);
                case UiTextInput input:
                    return Input(input, rect, path, backdrop);
                case UiKeyBindingField binding:
                    return CaptureBindingField(binding, rect, path, backdrop);
                case UiDropdown dropdown:
                    return Dropdown(dropdown, rect, path, backdrop);
                case UiVirtualList list:
                    return List(list, rect, path, backdrop);
                case UiGraphCanvas graph:
                    return Graph(graph, rect, path, backdrop);
                default:
                    return false;
            }
        }

        private UiCaptureNodeFlags ControlMarks(string path, Selectable control, string label, UiThemeColor? fill, UiThemeColor? backdrop)
        {
            if (control.transform is not RectTransform rect || !control.IsInteractable()) return UiCaptureNodeFlags.None;
            var button = control as TopiaForgeCueButton;
            var cues = button == null ? control.GetComponent<TopiaForgeControlCues>() : null;
            var selected = button?.IsSelected ?? cues?.IsSelected ?? false;
            var flags = selected ? UiCaptureNodeFlags.Selected : UiCaptureNodeFlags.None;
            var active = button?.ActiveCues ?? cues?.ActiveCues ?? UiButtonCue.None;
            if (active == UiButtonCue.None) return flags;
            var background = cues?.Compact == true ? backdrop : fill;
            var kind = button != null ? "Button" : "Control";
            var state = State(flags | UiCaptureNodeFlags.SemanticMark | UiCaptureNodeFlags.HasNonColorCue, label);
            var painted = UiButtonCue.None;
            var selection = Named<Image>(rect, TopiaForgeCueButton.SelectionName);
            if (selection != null && selection.isActiveAndEnabled && EffectiveColor(selection).a > 0.001f)
            {
                var visible = !selection.canvasRenderer.cull;
                Add(path + "/selection", null, kind + "SelectionBar", selection.rectTransform, state,
                    new UiCaptureNodePaint(ToRgb(EffectiveColor(selection)), background), visible);
                if (visible) painted |= UiButtonCue.Selection;
            }
            var press = Named<TopiaForgeRoundedImage>(rect, TopiaForgeCueButton.PressName);
            if (press != null && press.isActiveAndEnabled && EffectiveColor(press).a > 0.001f)
            {
                var scale = VerticalScale(press.rectTransform);
                var local = press.rectTransform.rect;
                var radius = Mathf.Min(press.ResolvedCornerRadius.GetValueOrDefault(), Mathf.Min(local.width, local.height) / 2f);
                var visible = !press.canvasRenderer.cull && press.ResolvedBorderWidth > 0f;
                Add(path + "/press", null, kind + "PressOutline", press.rectTransform, state,
                    new UiCaptureNodePaint(ToRgb(EffectiveColor(press)), background, radius * scale, press.ResolvedBorderWidth * scale),
                    visible);
                if (visible) painted |= UiButtonCue.Press;
            }
            flags |= UiCaptureNodeFlags.RequiresNonColorCue;
            return (painted & active) == active ? flags | UiCaptureNodeFlags.HasNonColorCue : flags;
        }

        private bool Toggle(UiToggle source, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            var selectable = rect.GetComponent<Toggle>();
            var track = selectable?.targetGraphic;
            var thumb = Named<Image>(rect, "Thumb");
            if (selectable == null || track == null || thumb == null) return false;
            if (!ToggleEdge(path + "/track/edge", track.rectTransform, "Control boundary", backdrop, out var trackInk) ||
                !ToggleEdge(path + "/thumb/edge", thumb.rectTransform, "Thumb boundary", backdrop, out var thumbInk) ||
                !trackInk.Equals(thumbInk)) return false;
            var trackFill = Over(track, backdrop);
            Add(path + "/track", null, "ToggleTrack", track.rectTransform, EmptyContent, new UiCaptureNodePaint(null, trackFill));
            var trackBounds = Bounds(track.rectTransform);
            var thumbBounds = Bounds(thumb.rectTransform);
            var centers = thumbBounds.X + thumbBounds.Width / 2f - (trackBounds.X + trackBounds.Width / 2f);
            var state = selectable.isOn ? UiCaptureNodeFlags.Selected : UiCaptureNodeFlags.None;
            state |= UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.SemanticMark;
            if (selectable.isOn ? centers > 1f : centers < -1f) state |= UiCaptureNodeFlags.HasNonColorCue;
            Add(path + "/thumb", null, "ToggleThumb", thumb.rectTransform, State(state, source.Label),
                new UiCaptureNodePaint(ToRgb(EffectiveColor(thumb)), trackFill), thumb.isActiveAndEnabled);
            HitAndFocus(path, selectable, source.Label, backdrop);
            return Text(path, source.Id, nameof(UiToggle), Named<TMP_Text>(rect, "Label"), source.Label, UiTextStyle.Body,
                backdrop, Flags(selectable) | (state & UiCaptureNodeFlags.Selected) |
                   ControlMarks(path, selectable, source.Label, trackFill, backdrop));
        }

        private bool Checkbox(UiCheckbox source, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            var selectable = rect.GetComponent<Toggle>();
            var box = selectable?.targetGraphic;
            var check = Named<Image>(rect, "Check");
            if (selectable == null || box == null || check == null ||
                !ToggleEdge(path + "/box/edge", box.rectTransform, "Control boundary", backdrop, out _)) return false;

            var fill = Over(box, backdrop);
            Add(path + "/box", null, "CheckboxBox", box.rectTransform, EmptyContent, new UiCaptureNodePaint(null, fill));
            var flags = Flags(selectable) | ControlMarks(path, selectable, source.Label, fill, backdrop);
            if (selectable.isOn)
            {
                flags |= UiCaptureNodeFlags.Selected;
                var visible = check.isActiveAndEnabled && EffectiveColor(check).a > 0.01f;
                var mark = flags | UiCaptureNodeFlags.SemanticMark | UiCaptureNodeFlags.RequiresNonColorCue;
                Add(path + "/check", null, "CheckboxCheck", check.rectTransform,
                    State(visible ? mark | UiCaptureNodeFlags.HasNonColorCue : mark, source.Label),
                    new UiCaptureNodePaint(ToRgb(EffectiveColor(check)), fill));
            }
            HitAndFocus(path, selectable, source.Label, backdrop);
            return Text(path, source.Id, nameof(UiCheckbox), Named<TMP_Text>(rect, "Label"), source.Label, UiTextStyle.Body,
                backdrop, flags);
        }

        private bool ToggleEdge(string path, RectTransform target, string name, UiThemeColor? backdrop, out UiThemeColor ink)
        {
            ink = default;
            var edge = target.Find(name)?.GetComponent<TopiaForgeRoundedImage>();
            if (edge == null || !edge.isActiveAndEnabled || edge.ResolvedBorderWidth != (theme.HighContrast ? 3f : 2f)) return false;
            ink = ToRgb(EffectiveColor(edge));
            Add(path, null, "ToggleBoundary", edge.rectTransform, ArtEdge, ArtPaint(edge, backdrop));
            return true;
        }

        private bool Slider(UiSlider source, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            var selectable = rect.GetComponentInChildren<Slider>(includeInactive: true);
            var track = Named<Image>(rect, "Track");
            var thumb = Named<Image>(rect, "Handle");
            if (selectable == null || track == null || thumb == null) return false;
            var trackFill = Over(track, backdrop);
            var value = source.Divisions == 0 ? selectable.value :
                UiSliderSteps.At((int)selectable.value, source.Minimum, source.Maximum, source.Divisions);
            var presentation = source.UsesExplicitFormat ? source.Format.Readout(value, source.Minimum, source.Maximum) :
                value.ToString("0.##", CultureInfo.CurrentCulture);
            var state = State(UiCaptureNodeFlags.SemanticMark | Flags(selectable), source.Label);
            Add(path + "/thumb", null, "SliderThumb", thumb.rectTransform, state,
                new UiCaptureNodePaint(ToRgb(EffectiveColor(thumb)), trackFill), thumb.isActiveAndEnabled);
            var flags = Flags(selectable) | ControlMarks(path, selectable, source.Label, trackFill, backdrop);
            HitAndFocus(path, selectable, source.Label, backdrop);
            return Text(path, source.Id, nameof(UiSlider), Named<TMP_Text>(rect, "Label"), source.Label, UiTextStyle.Body,
                       backdrop, flags) &&
                Text(path + "/value", null, "SliderValue", Named<TMP_Text>(rect, "Value"),
                    presentation, UiTextStyle.Caption, backdrop);
        }

        private bool Input(UiTextInput source, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            var selectable = rect.GetComponentInChildren<TMP_InputField>(includeInactive: true);
            if (selectable == null || selectable.transform is not RectTransform fieldRect) return false;
            var fieldFill = Over(selectable.targetGraphic, backdrop);
            var flags = Flags(selectable) | ControlMarks(path, selectable, source.Label, fieldFill, backdrop);
            var chrome = Decoration(fieldRect, selectable.targetGraphic);
            var paint = new UiCaptureNodePaint(null, fieldFill, chrome.CornerRadius, chrome.BorderWidth, chrome.ShadowX, chrome.ShadowY);
            HitAndFocus(path, selectable, source.Label, backdrop);
            var nativeValue = selectable.text;
            if (source.Value.Length != 0 && nativeValue == source.Value)
            {
                if (!Text(path + "/value", null, "FieldValue", selectable.textComponent, source.Value,
                        UiTextStyle.Body, fieldFill, flags, paint, nativeInputValue: nativeValue)) return false;
            }
            else
            {
                Add(path + "/value", null, "FieldValue", fieldRect, State(flags, source.Label), paint);
            }

            if (selectable.placeholder is TMP_Text placeholder && placeholder.isActiveAndEnabled &&
                !Text(path + "/placeholder", null, "FieldPlaceholder", placeholder, source.Placeholder, UiTextStyle.Body, fieldFill))
                return false;
            if (source.Error is { } error && !InputError(rect, fieldRect, path, error, backdrop)) return false;
            return Text(path, source.Id, nameof(UiTextInput), Named<TMP_Text>(rect, "Label"), source.Label, UiTextStyle.Caption,
                backdrop, flags, state: source.Error == null ? null : "error",
                semanticLabel: source.Error == null ? null : source.Label + ". " + source.Error);
        }

        private bool InputError(RectTransform rect, RectTransform field, string path, string message, UiThemeColor? backdrop)
        {
            var outline = field.Find("Ring")?.GetComponent<TopiaForgeRoundedImage>();
            var glyph = Named<Image>(rect, "Validation glyph");
            if (outline == null || !outline.isActiveAndEnabled || outline.ResolvedBorderWidth != 3f ||
                glyph == null || !glyph.isActiveAndEnabled || glyph.sprite == null ||
                glyph.sprite != TopiaForgeSprites.Glyph(UiGlyph.Warning))
                return false;
            Add(path + "/error-outline", null, "FieldErrorOutline", outline.rectTransform, ArtEdge,
                new UiCaptureNodePaint(ToRgb(EffectiveColor(outline)), backdrop,
                    borderWidth: outline.ResolvedBorderWidth * VerticalScale(outline.rectTransform)));
            Add(path + "/error-glyph", null, "FieldErrorGlyph", glyph.rectTransform,
                State(UiCaptureNodeFlags.SemanticMark | UiCaptureNodeFlags.HasNonColorCue, "Error"), ArtPaint(glyph, backdrop));
            return Text(path + "/error", null, "FieldErrorMessage", Named<TMP_Text>(rect, "Validation message"), message,
                UiTextStyle.Caption, backdrop);
        }

        private bool Dropdown(UiDropdown source, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            var selectable = rect.GetComponentInChildren<TMP_Dropdown>(includeInactive: true);
            if (selectable == null || (uint)selectable.value >= (uint)source.Choices.Count) return false;
            var flags = Flags(selectable) | ControlMarks(path, selectable, source.Label, Over(selectable.targetGraphic, backdrop), backdrop);
            HitAndFocus(path, selectable, source.Label, backdrop);
            return Text(path, source.Id, nameof(UiDropdown), Named<TMP_Text>(rect, "Label"), source.Label, UiTextStyle.Caption,
                       backdrop, flags) &&
                Text(path + "/value", null, "FieldValue", selectable.captionText, source.Choices[selectable.value].Label,
                    UiTextStyle.Body, Over(selectable.targetGraphic, backdrop), flags) &&
                CaptureDropdownPopup(source, selectable, path, backdrop);
        }

        private bool List(UiVirtualList source, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            var scroll = rect.GetComponent<ScrollRect>();
            if (scroll == null || scroll.content == null || !scroll.content.IsChildOf(rect)) return false;
            Add(path, source.Id, nameof(UiVirtualList), rect, EmptyContent, default);
            for (var slot = 0; slot < scroll.content.childCount; slot++)
            {
                if (scroll.content.GetChild(slot) is not RectTransform row || !row.gameObject.activeInHierarchy ||
                    (row.GetComponent<CanvasGroup>() is { } visibility && visibility.alpha <= 0.001f)) continue;
                var index = UiVirtualListGeometry.IndexAtRowTop(-row.anchoredPosition.y);
                if ((uint)index >= (uint)source.Items.Count || row.GetComponent<Button>() is not { } button) return false;
                var item = source.Items[index];
                var itemPath = NodePath(ChildPath(path, index), item.Id);
                var fill = Over(button.targetGraphic, backdrop);
                var flags = Flags(button) | ControlMarks(itemPath, button, item.Title, fill, backdrop);
                var ring = row.Find("Ring")?.GetComponent<Image>();
                flags = ObserveListSelection(flags, ring);
                HitAndFocus(itemPath, button, item.Title, backdrop);
                if (!Text(itemPath, item.Id, "ListItem", Named<TMP_Text>(row, "RowTitle"), item.Title,
                        UiTextStyle.Body, fill, flags, Decoration(row, button.targetGraphic)) ||
                    (item.Subtitle.Length != 0 && !Text(itemPath + "/subtitle", null, "ListItemSubtitle",
                        Named<TMP_Text>(row, "RowSubtitle"), item.Subtitle, UiTextStyle.Caption, fill, flags)) ||
                    (item.Badge.Length != 0 && !ListBadge(itemPath + "/badge", row, item.Badge, fill, flags))) return false;
            }
            return true;
        }

        private bool Graph(UiGraphCanvas source, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            var graphFill = Over(rect.GetComponent<Image>(), backdrop);
            Add(path, source.Id, nameof(UiGraphCanvas), rect, EmptyContent, new UiCaptureNodePaint(null, graphFill));
            var cards = rect.Find("Nodes");
            if (cards == null) return false;
            var index = 0;
            for (var slot = 0; slot < cards.childCount; slot++)
            {
                var child = cards.GetChild(slot);
                if (!child.gameObject.activeInHierarchy) continue;
                if (child is not RectTransform card || card.name != "GraphNode" || index >= source.Nodes.Count) return false;
                var node = source.Nodes[index];
                if (!GraphNode(node, card, NodePath(ChildPath(path, index), node.Id), graphFill)) return false;
                index++;
            }
            return index == source.Nodes.Count;
        }

        private bool GraphNode(UiGraphNode node, RectTransform card, string path, UiThemeColor? graphFill)
        {
            if (card.Find("Header") is not RectTransform header || header.GetComponent<Button>() is not { } button) return false;
            var shell = Over(card.GetComponent<Image>(), graphFill);
            var fill = Over(button.targetGraphic, shell);
            var flags = Flags(button);
            var ring = card.Find("Ring")?.GetComponent<Image>();
            var selectedWidth = UiControlFocusGeometry.Stroke(theme.HighContrast) + 1f;
            if (ring != null && ring.isActiveAndEnabled &&
                ring.sprite == TopiaForgeSprites.Ring(TopiaForgeRadius.Control, selectedWidth))
                flags |= UiCaptureNodeFlags.Selected | UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue;
            HitAndFocus(path, button, node.Title, shell);
            if (!Text(path, node.Id, "GraphNode", Named<TMP_Text>(header, "Title"), node.Title, UiTextStyle.Label, fill, flags,
                    Decoration(header, button.targetGraphic)) ||
                !Text(path + "/subtitle", null, "GraphNodeSubtitle", Named<TMP_Text>(header, "Subtitle"),
                    node.Subtitle.Length == 0 ? node.Type : node.Subtitle, UiTextStyle.Caption, fill, flags)) return false;

            var portIndex = 0;
            for (var slot = 0; slot < card.childCount; slot++)
            {
                var child = card.GetChild(slot);
                if (child.name != "Port" || !child.gameObject.activeInHierarchy) continue;
                if (child is not RectTransform portRect || portIndex >= node.Ports.Count) return false;
                var port = node.Ports[portIndex];
                var portPath = NodePath(ChildPath(path + "/ports", portIndex), port.Id);
                if (!GraphPort(port, portRect, portPath, shell)) return false;
                portIndex++;
            }
            return portIndex == node.Ports.Count;
        }

        private bool GraphPort(UiGraphPort port, RectTransform rect, string path, UiThemeColor? backdrop)
        {
            if (rect.GetComponent<Button>() is not { } button || Named<Image>(rect, "Indicator") is not { } mark) return false;
            var fill = Over(button.targetGraphic, backdrop);
            var flags = Flags(button);
            if (mark.sprite == TopiaForgeSprites.White)
                flags |= UiCaptureNodeFlags.Selected | UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue;

            if (!Text(path, port.Id, "GraphPort", Named<TMP_Text>(rect, "Label"), UiGraphControlGeometry.PortText(port),
                    UiTextStyle.Label, fill, flags, Decoration(rect, button.targetGraphic))) return false;
            Add(path + "/mark", null, "GraphPortMark", mark.rectTransform, State(flags | UiCaptureNodeFlags.SemanticMark, port.Label),
                new UiCaptureNodePaint(ToRgb(EffectiveColor(mark)), fill), mark.isActiveAndEnabled);
            HitAndFocus(path, button, port.Label, backdrop);
            return true;
        }

        private static UiCaptureNodeFlags ObserveListSelection(UiCaptureNodeFlags flags, Image? ring)
        {
            if (ring == null || !ring.isActiveAndEnabled || ring.canvasRenderer.cull || EffectiveColor(ring).a <= 0.001f)
                return flags;

            // The authored selection ring cannot satisfy an independently required press or selection mark.
            if ((flags & UiCaptureNodeFlags.RequiresNonColorCue) == 0) flags |= UiCaptureNodeFlags.HasNonColorCue;
            return flags | UiCaptureNodeFlags.Selected | UiCaptureNodeFlags.RequiresNonColorCue;
        }

        private void HitAndFocus(string path, Selectable selectable, string label, UiThemeColor? backdrop)
        {
            if (selectable.transform is not RectTransform rect) return;
            Hit(path + "/hit", selectable, label);
            var focus = Named<TopiaForgeRoundedImage>(rect, "Focus ring");
            if (focus == null || !focus.isActiveAndEnabled) return;
            var scale = VerticalScale(focus.rectTransform);
            var local = focus.rectTransform.rect;
            var radius = focus.ResolvedCornerRadius is float corner
                ? Mathf.Min(corner, Mathf.Min(local.width, local.height) / 2f) * scale : (float?)null;
            Add(path + "/focus", null, "FocusRing", focus.rectTransform,
                State(UiCaptureNodeFlags.SemanticMark | UiCaptureNodeFlags.FocusIndicator, label),
                new UiCaptureNodePaint(ToRgb(EffectiveColor(focus)), backdrop, radius, focus.ResolvedBorderWidth * scale));
        }

        private void Hit(string path, Selectable selectable, string label)
        {
            var flags = Flags(selectable) | UiCaptureNodeFlags.HitTarget;
            var graphic = HitGraphic(selectable);
            if (graphic != null)
            {
                var bounds = Bounds(graphic.rectTransform);
                var clip = Clip(graphic.rectTransform, bounds);
                // Disabled controls retain their affordance even if their CanvasGroup deliberately blocks pointer input.
                var disabled = (flags & UiCaptureNodeFlags.Disabled) != 0;
                var visible = clip.HasVisibleArea && !graphic.canvasRenderer.cull && graphic.depth >= 0 &&
                    (disabled || CanReceivePointer(graphic, clip.Visible));
                if (bounds.Width > 0 && bounds.Height > 0 && (visible || !clip.HasVisibleArea))
                {
                    Observe(path, null, "HitTarget", bounds, clip, State(flags, label), default, visible, intended: true);
                    return;
                }
            }

            // An enabled Selectable supplies focus and callbacks. A Graphic is what actually receives pointer input.
            observations.Add(new Observation(path, null, "HitTarget", default, default,
                State(flags | UiCaptureNodeFlags.InvalidLayout, label), default, rendered: false, clipped: false,
                localFallback: false, kitPaint: false));
        }

        private bool CanReceivePointer(Graphic graphic, UiCaptureRect bounds) =>
            canvas.GetComponent<GraphicRaycaster>() is { isActiveAndEnabled: true } &&
            graphic.Raycast(new Vector2(bounds.X + bounds.Width / 2f, Height - bounds.Y - bounds.Height / 2f), camera);

        private Graphic? HitGraphic(Selectable selectable)
        {
            if (!selectable.isActiveAndEnabled) return null;
            // The starter controls have a stationary hit image on the root. targetGraphic can be the moving press body.
            foreach (var image in selectable.GetComponents<Image>())
                if (HasRectangularRaycast(image)) return image;

            if (selectable.targetGraphic is not Image target || !HasRectangularRaycast(target) ||
                !target.transform.IsChildOf(selectable.transform)) return null;
            for (var parent = target.transform; parent != selectable.transform; parent = parent.parent)
                if (parent.GetComponent<Selectable>() != null) return null;
            return target;
        }

        private bool HasRectangularRaycast(Image image) => image.isActiveAndEnabled && image.raycastTarget &&
            image.canvas == canvas && image.raycastPadding == Vector4.zero && image.alphaHitTestMinimumThreshold <= 0f;

        private UiCaptureNodePaint Decoration(RectTransform rect, Graphic? fill, string borderName = "Ring", string shadowName = "Shadow")
        {
            if (fill is not TopiaForgeRoundedImage rounded || rounded.ResolvedCornerRadius is not float radius) return default;
            var scale = VerticalScale(rounded.rectTransform);
            var local = rounded.rectTransform.rect;
            var border = Named<TopiaForgeRoundedImage>(rect, borderName);
            var shadow = Named<TopiaForgeRoundedImage>(rect, shadowName);
            var body = Bounds(rounded.rectTransform);
            var hasShadow = shadow != null && shadow.isActiveAndEnabled && EffectiveColor(shadow).a > 0.001f;
            var shadowBounds = hasShadow ? Bounds(shadow!.rectTransform) : body;
            return new UiCaptureNodePaint(null, null, Mathf.Min(radius, Mathf.Min(local.width, local.height) / 2f) * scale,
                border?.ResolvedBorderWidth * scale ?? 0f, shadowBounds.X - body.X, shadowBounds.Y - body.Y);
        }

        private static UiCaptureNodeFlags Flags(Selectable? selectable) => UiCaptureNodeFlags.RequiresLabel |
            (selectable == null || !selectable.IsInteractable() ? UiCaptureNodeFlags.Disabled : UiCaptureNodeFlags.None);
    }
}
