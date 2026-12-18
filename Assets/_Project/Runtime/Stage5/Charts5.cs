using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Stage-5B charts, original code-drawn uGUI meshes in the same
    /// discipline as HistoryChart: one mesh, no per-point GameObjects,
    /// rebuilt only when the data is set, never per frame. HistoryChart
    /// stays the training page's single-series chart; these two exist
    /// because a two-team economy curve needs ONE shared scale (two
    /// auto-scaled single charts overlaid would quietly lie about which
    /// team was richer) and a kill distribution is bars, not a line.
    /// Labels and numbers belong to the caller: a chart that drew its
    /// own text could not be localized.
    /// </summary>
    internal static class ChartMesh5
    {
        public static readonly Color Background = new Color(0f, 0f, 0f, 0.18f);
        public static readonly Color Grid = new Color(1f, 1f, 1f, 0.10f);
        public static readonly Color Axis = new Color(1f, 1f, 1f, 0.35f);
        /// <summary>Original slate-teal and sand, matching the stage-5
        /// panels and no other game's team colours.</summary>
        public static readonly Color Alpha = new Color(0.15f, 0.75f, 0.70f, 1f);
        public static readonly Color Bravo = new Color(0.90f, 0.72f, 0.35f, 1f);

        public static Rect Frame(VertexHelper vh, Rect rect)
        {
            vh.Clear();
            if (rect.width < 4f || rect.height < 4f) return new Rect();
            AddQuad(vh, new Vector2(rect.xMin, rect.yMin),
                new Vector2(rect.xMin, rect.yMax),
                new Vector2(rect.xMax, rect.yMax),
                new Vector2(rect.xMax, rect.yMin), Background);
            float insetX = Mathf.Min(12f, rect.width * 0.2f);
            float insetY = Mathf.Min(10f, rect.height * 0.2f);
            Rect plot = new Rect(rect.xMin + insetX, rect.yMin + insetY,
                rect.width - insetX * 2f, rect.height - insetY * 2f);
            for (int i = 0; i <= 4; i++)
            {
                float y = plot.yMin + plot.height * i / 4f;
                AddLine(vh, new Vector2(plot.xMin, y),
                    new Vector2(plot.xMax, y), 1f, Grid);
            }
            AddLine(vh, new Vector2(plot.xMin, plot.yMin),
                new Vector2(plot.xMax, plot.yMin), 1.5f, Axis);
            AddLine(vh, new Vector2(plot.xMin, plot.yMin),
                new Vector2(plot.xMin, plot.yMax), 1.5f, Axis);
            return plot;
        }

        public static float Sanitize(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) || value < 0f
                ? 0f : value;
        }

        public static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b,
            Vector2 c, Vector2 d, Color color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }

        public static void AddLine(VertexHelper vh, Vector2 a, Vector2 b,
            float width, Color color)
        {
            Vector2 delta = b - a;
            if (delta.sqrMagnitude < 0.0001f) return;
            Vector2 normal = new Vector2(-delta.y, delta.x).normalized *
                             (width * 0.5f);
            AddQuad(vh, a - normal, a + normal, b + normal, b - normal, color);
        }

        public static void AddCircle(VertexHelper vh, Vector2 centre,
            float radius, Color color)
        {
            const int segments = 12;
            int start = vh.currentVertCount;
            vh.AddVert(centre, color, Vector2.zero);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                vh.AddVert(centre + new Vector2(Mathf.Cos(angle),
                    Mathf.Sin(angle)) * radius, color, Vector2.zero);
            }
            for (int i = 0; i < segments; i++)
                vh.AddTriangle(start, start + 1 + i, start + 2 + i);
        }
    }

    /// <summary>Two series on one zero-based scale. Empty series draw the
    /// empty grid; the caller's text says why.</summary>
    public sealed class LineChart5 : MaskableGraphic
    {
        private float[] _first = new float[0];
        private float[] _second = new float[0];
        private Color _firstColor = ChartMesh5.Alpha;
        private Color _secondColor = ChartMesh5.Bravo;

        public float MaxValue { get; private set; }

        public static LineChart5 Create(Transform parent, Vector2 position,
            Vector2 size)
        {
            RectTransform rect = Ui5.Rect("LineChart5", parent);
            Ui5.Place(rect, position, size);
            LineChart5 chart = rect.gameObject.AddComponent<LineChart5>();
            chart.raycastTarget = false;
            chart.color = Color.white;
            return chart;
        }

        public void SetData(float[] first, float[] second)
        {
            _first = Copy(first);
            _second = Copy(second);
            MaxValue = 0f;
            for (int i = 0; i < _first.Length; i++)
                MaxValue = Mathf.Max(MaxValue, _first[i]);
            for (int i = 0; i < _second.Length; i++)
                MaxValue = Mathf.Max(MaxValue, _second[i]);
            SetVerticesDirty();
        }

        public void SetColors(Color first, Color second)
        {
            _firstColor = first;
            _secondColor = second;
            SetVerticesDirty();
        }

        private static float[] Copy(float[] values)
        {
            if (values == null) return new float[0];
            float[] copy = new float[values.Length];
            for (int i = 0; i < values.Length; i++)
                copy[i] = ChartMesh5.Sanitize(values[i]);
            return copy;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            Rect plot = ChartMesh5.Frame(vh, rectTransform.rect);
            if (plot.width < 4f) return;
            float max = MaxValue > 0f ? MaxValue * 1.08f : 1f;
            DrawSeries(vh, plot, _second, _secondColor, max);
            DrawSeries(vh, plot, _first, _firstColor, max);
        }

        private static void DrawSeries(VertexHelper vh, Rect plot,
            float[] values, Color color, float max)
        {
            if (values.Length == 0) return;
            for (int i = 1; i < values.Length; i++)
                ChartMesh5.AddLine(vh, Point(values, i - 1, plot, max),
                    Point(values, i, plot, max), 3f, color);
            for (int i = 0; i < values.Length; i++)
                ChartMesh5.AddCircle(vh, Point(values, i, plot, max), 4f,
                    color);
        }

        private static Vector2 Point(float[] values, int index, Rect plot,
            float max)
        {
            float x = values.Length == 1
                ? plot.center.x
                : plot.xMin + plot.width * index / (values.Length - 1);
            return new Vector2(x,
                plot.yMin + plot.height * Mathf.Clamp01(values[index] / max));
        }
    }

    /// <summary>Counts as bars on a zero baseline, one colour, with the
    /// tallest bar defining the scale. All-zero data draws the grid and
    /// no bars - the caller must not present that as a distribution.</summary>
    public sealed class BarChart5 : MaskableGraphic
    {
        private int[] _values = new int[0];
        private Color _barColor = ChartMesh5.Alpha;

        public static BarChart5 Create(Transform parent, Vector2 position,
            Vector2 size)
        {
            RectTransform rect = Ui5.Rect("BarChart5", parent);
            Ui5.Place(rect, position, size);
            BarChart5 chart = rect.gameObject.AddComponent<BarChart5>();
            chart.raycastTarget = false;
            chart.color = Color.white;
            return chart;
        }

        public void SetData(int[] values, Color barColor)
        {
            _values = values != null ? (int[])values.Clone() : new int[0];
            _barColor = barColor;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            Rect plot = ChartMesh5.Frame(vh, rectTransform.rect);
            if (plot.width < 4f || _values.Length == 0) return;
            int max = 0;
            for (int i = 0; i < _values.Length; i++)
                max = Mathf.Max(max, _values[i]);
            if (max <= 0) return;
            float slot = plot.width / _values.Length;
            float width = Mathf.Min(slot * 0.62f, 72f);
            for (int i = 0; i < _values.Length; i++)
            {
                if (_values[i] <= 0) continue;
                float centre = plot.xMin + slot * (i + 0.5f);
                float height = plot.height * (_values[i] / (float)max) * 0.94f;
                ChartMesh5.AddQuad(vh,
                    new Vector2(centre - width * 0.5f, plot.yMin),
                    new Vector2(centre - width * 0.5f, plot.yMin + height),
                    new Vector2(centre + width * 0.5f, plot.yMin + height),
                    new Vector2(centre + width * 0.5f, plot.yMin),
                    _barColor);
            }
        }
    }
}
