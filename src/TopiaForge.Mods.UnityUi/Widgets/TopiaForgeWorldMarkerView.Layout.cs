using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    internal sealed partial class TopiaForgeWorldMarkerView
    {
        private const float PaddingX = 8f;
        private const float PaddingY = 4f;
        private static readonly Vector2 UpperLeft = new Vector2(0f, 1f);

        private void PlaceLabels(UiLayoutRect label, UiLayoutRect canvas, float canvasScale)
        {
            var margin = decoration.ShadowOutsets;
            var scale = screenUnitScale;
            var body = new UiLayoutRect(label.X + margin.Left * scale, label.Y + margin.Top * scale,
                label.Width - (margin.Left + margin.Right) * scale, label.Height - (margin.Top + margin.Bottom) * scale);
            PositionGraphic(plate.rectTransform, body, canvas, canvasScale);
            if (boundary.enabled) PositionGraphic(boundary.rectTransform, body, canvas, canvasScale);
            if (shadow.enabled)
                PositionGraphic(shadow.rectTransform, body.Translate(decoration.ShadowX * scale, decoration.ShadowY * scale), canvas, canvasScale);

            var left = body.X + PaddingX * scale;
            var top = body.Y + PaddingY * scale;
            var width = body.Width - 2d * PaddingX * scale;
            var firstHeight = nameHeight * canvasScale;
            PositionGraphic(name.rectTransform, new UiLayoutRect(left, top, width, firstHeight), canvas, canvasScale);
            var hasDistance = distanceHeight > 0f;
            if (distance.gameObject.activeSelf != hasDistance) distance.gameObject.SetActive(hasDistance);
            if (hasDistance)
                PositionGraphic(distance.rectTransform, new UiLayoutRect(left, top + firstHeight + PaddingY * scale,
                    width, distanceHeight * canvasScale), canvas, canvasScale);
        }

        private static void PositionGraphic(RectTransform rect, UiLayoutRect bounds, UiLayoutRect canvas, float canvasScale)
        {
            var pivot = rect.pivot;
            var position = new Vector2(
                (float)((bounds.X - canvas.X + bounds.Width * pivot.x) / canvasScale),
                (float)((canvas.Y - bounds.Y - bounds.Height * (1f - pivot.y)) / canvasScale));
            var size = new Vector2((float)(bounds.Width / canvasScale), (float)(bounds.Height / canvasScale));
            if (rect.anchoredPosition != position) rect.anchoredPosition = position;
            if (rect.sizeDelta != size) rect.sizeDelta = size;
        }

        private static T Graphic<T>(TopiaForgeContainer parent, string child, bool centred = false) where T : Graphic
        {
            var result = parent.CreateChildGameObject(child).AddComponent<T>();
            result.raycastTarget = false;
            Anchor(result.rectTransform, centred);
            return result;
        }

        private static TMP_Text Label(TopiaForgeContainer parent, string child)
        {
            var result = TopiaForgeTmp.Create(parent.CreateChildGameObject(child));
            result.fontSize = TopiaForgeTokens.LabelSize;
            if (TopiaForgeFonts.For(TopiaForgeTextStyle.Label) is { } font) result.font = font;
            Anchor(result.rectTransform, centred: false);
            result.alignment = TextAlignmentOptions.Left;
            result.textWrappingMode = TextWrappingModes.NoWrap;
            result.richText = false;
            result.parseCtrlCharacters = false;
            result.raycastTarget = false;
            return result;
        }

        private static void Anchor(RectTransform rect, bool centred)
        {
            rect.anchorMin = rect.anchorMax = UpperLeft;
            rect.pivot = centred ? new Vector2(.5f, .5f) : UpperLeft;
        }
    }
}
