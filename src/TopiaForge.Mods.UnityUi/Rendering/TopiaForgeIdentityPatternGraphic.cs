using System;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Draws identity marks as UI mesh geometry inside the swatch edge.</summary>
    internal sealed class TopiaForgeIdentityPatternGraphic : MaskableGraphic
    {
        private UiIdentityPattern pattern;

        internal UiIdentityPattern Pattern => pattern;

        internal void SetPattern(UiIdentityPattern value, Color ink)
        {
            color = ink;
            if (pattern == value) return;
            pattern = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            var mark = new PatternMesh(mesh, rect, (Color32)color);
            switch (pattern)
            {
                case UiIdentityPattern.Stripes:
                    mark.Stripes(1f);
                    break;
                case UiIdentityPattern.Backslash:
                    mark.Stripes(-1f);
                    break;
                case UiIdentityPattern.Dots:
                    for (var row = 0; row < 3; row++)
                        for (var column = 0; column < 3; column++)
                            mark.Circle(.2f + .3f * column, .2f + .3f * row, .072f, filled: true);
                    break;
                case UiIdentityPattern.Grid:
                    mark.Grid();
                    break;
                case UiIdentityPattern.Checks:
                    mark.Checks();
                    break;
                case UiIdentityPattern.Chevrons:
                    mark.Chevron(.14f);
                    mark.Chevron(.53f);
                    break;
                case UiIdentityPattern.Waves:
                    mark.Wave(.28f);
                    mark.Wave(.72f);
                    break;
                case UiIdentityPattern.Rings:
                    mark.Circle(.30f, .35f, .18f, filled: false);
                    mark.Circle(.71f, .66f, .18f, filled: false);
                    break;
                case UiIdentityPattern.Triangles:
                case UiIdentityPattern.Crosses:
                case UiIdentityPattern.Diamonds:
                    for (var row = 0; row < 2; row++)
                        for (var column = 0; column < 2; column++)
                            mark.Symbol(pattern, .27f + column * .46f, .27f + row * .46f);
                    break;
            }
        }

        private readonly struct PatternMesh
        {
            private const float Stroke = .10f;
            private const int CircleSegments = 12;
            private readonly VertexHelper mesh;
            private readonly Rect area;
            private readonly Color32 ink;

            internal PatternMesh(VertexHelper mesh, Rect area, Color32 ink)
            {
                this.mesh = mesh;
                this.area = area;
                this.ink = ink;
            }

            internal void Stripes(float direction)
            {
                float Edge(float y) => direction > 0f ? y : 1f - y;
                Line(.10f, Edge(.10f), .90f, Edge(.90f));
                Line(.10f, Edge(.51f), .49f, Edge(.90f));
                Line(.51f, Edge(.10f), .90f, Edge(.49f));
            }

            internal void Grid()
            {
                for (var index = 1; index <= 2; index++)
                {
                    var position = index / 3f;
                    Line(position, .10f, position, .90f);
                    Line(.10f, position, .90f, position);
                }
            }

            internal void Checks()
            {
                for (var row = 0; row < 3; row++)
                    for (var column = row % 2; column < 3; column += 2)
                    {
                        var x = .09f + .28f * column;
                        var y = .09f + .28f * row;
                        Quad(x, y, x + .27f, y, x + .27f, y + .27f, x, y + .27f);
                    }
            }

            internal void Chevron(float x)
            {
                Line(x, .18f, x + .32f, .5f);
                Line(x + .32f, .5f, x, .82f);
            }

            internal void Wave(float centre)
            {
                var lastX = .09f;
                var lastY = centre;
                for (var index = 1; index <= 10; index++)
                {
                    var x = .09f + .082f * index;
                    var y = centre + .115f * Mathf.Sin(index * Mathf.PI / 5f);
                    Line(lastX, lastY, x, y);
                    lastX = x;
                    lastY = y;
                }
            }

            internal void Circle(float x, float y, float radius, bool filled)
            {
                var lastX = x + radius;
                var lastY = y;
                for (var segment = 1; segment <= CircleSegments; segment++)
                {
                    var angle = segment * 2f * Mathf.PI / CircleSegments;
                    var nextX = x + radius * Mathf.Cos(angle);
                    var nextY = y + radius * Mathf.Sin(angle);
                    if (filled) Triangle(x, y, lastX, lastY, nextX, nextY);
                    else Line(lastX, lastY, nextX, nextY);
                    lastX = nextX;
                    lastY = nextY;
                }
            }

            internal void Symbol(UiIdentityPattern symbol, float x, float y)
            {
                const float half = .15f;
                switch (symbol)
                {
                    case UiIdentityPattern.Triangles:
                        Triangle(x, y + half, x - half, y - half, x + half, y - half);
                        break;
                    case UiIdentityPattern.Crosses:
                        Line(x - half, y, x + half, y);
                        Line(x, y - half, x, y + half);
                        break;
                    case UiIdentityPattern.Diamonds:
                        Quad(x - half, y, x, y - half, x + half, y, x, y + half);
                        break;
                }
            }

            private void Line(float x1, float y1, float x2, float y2)
            {
                var dx = x2 - x1;
                var dy = y2 - y1;
                var scale = Stroke * .5f / (float)Math.Sqrt(dx * dx + dy * dy);
                var x = -dy * scale;
                var y = dx * scale;
                Quad(x1 - x, y1 - y, x2 - x, y2 - y, x2 + x, y2 + y, x1 + x, y1 + y);
            }

            private void Triangle(float x1, float y1, float x2, float y2, float x3, float y3)
            {
                var start = mesh.currentVertCount;
                Vertex(x1, y1);
                Vertex(x2, y2);
                Vertex(x3, y3);
                mesh.AddTriangle(start, start + 1, start + 2);
            }

            private void Quad(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
            {
                var start = mesh.currentVertCount;
                Vertex(x1, y1);
                Vertex(x2, y2);
                Vertex(x3, y3);
                Vertex(x4, y4);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }

            private void Vertex(float x, float y) =>
                mesh.AddVert(new Vector2(area.xMin + area.width * x, area.yMin + area.height * y), ink, Vector2.zero);
        }
    }
}
