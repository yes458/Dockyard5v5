using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// A real history line chart, drawn as one uGUI mesh: faint background,
    /// horizontal grid, axes, the polyline and a dot per session, with the
    /// newest dot picked out. No images, no text, no per-point GameObjects,
    /// so the statistics page can field one per mode for a few hundred
    /// vertices in total. The mesh is rebuilt only when SetData (or a size
    /// or style change) dirties it - never per frame.
    ///
    /// Values are any non-negative metric (scores, reaction seconds, kills
    /// per minute). Negative, NaN and infinite values are clamped to 0 on
    /// the way in. No points draws the empty grid and axes, one point draws
    /// a centred dot, and equal values draw a level line through the middle
    /// instead of dividing by a zero range. The caller owns the words around
    /// it: mode name, "no sessions yet", and the min/max labels if wanted
    /// (MinValue / MaxValue are the data's own, before axis padding).
    ///
    /// Leave Graphic.color white: uGUI multiplies it over every vertex, so
    /// the line colour belongs in SetData.
    /// </summary>
    public sealed class HistoryChart : MaskableGraphic
    {
        private const int GridRows = 4;
        private const int DotSegments = 14;

        private float[] _values = new float[0];
        private Color _lineColor = new Color(0.2f, 0.85f, 0.75f, 1f);
        private bool _zeroBaseline;
        private float _lineWidth = 3f;
        private float _pointRadius = 4.5f;
        private Color _backgroundColor = new Color(0f, 0f, 0f, 0.18f);
        private Color _gridColor = new Color(1f, 1f, 1f, 0.10f);
        private Color _axisColor = new Color(1f, 1f, 1f, 0.35f);

        public int PointCount { get { return _values.Length; } }
        public bool HasData { get { return _values.Length > 0; } }

        /// <summary>Lowest data value (after clamping), 0 when empty.</summary>
        public float MinValue
        {
            get
            {
                float min = 0f;
                for (int i = 0; i < _values.Length; i++)
                    min = i == 0 ? _values[i] : Mathf.Min(min, _values[i]);
                return min;
            }
        }

        /// <summary>Highest data value (after clamping), 0 when empty.</summary>
        public float MaxValue
        {
            get
            {
                float max = 0f;
                for (int i = 0; i < _values.Length; i++)
                    max = Mathf.Max(max, _values[i]);
                return max;
            }
        }

        public float LineWidth
        {
            get { return _lineWidth; }
            set { _lineWidth = Mathf.Clamp(value, 0.5f, 12f); SetVerticesDirty(); }
        }

        public float PointRadius
        {
            get { return _pointRadius; }
            set { _pointRadius = Mathf.Clamp(value, 1f, 16f); SetVerticesDirty(); }
        }

        /// <summary>Alpha 0 turns the background off (the caller may already
        /// have a panel image behind the chart).</summary>
        public Color BackgroundColor
        {
            get { return _backgroundColor; }
            set { _backgroundColor = value; SetVerticesDirty(); }
        }

        public Color GridColor
        {
            get { return _gridColor; }
            set { _gridColor = value; SetVerticesDirty(); }
        }

        public Color AxisColor
        {
            get { return _axisColor; }
            set { _axisColor = value; SetVerticesDirty(); }
        }

        /// <summary>A chart centred on its parent, anchors and pivot in the
        /// middle like every other rect the HUD builds.</summary>
        public static HistoryChart Create(Transform parent, Vector2 size)
        {
            return Create(parent, Vector2.zero, size);
        }

        public static HistoryChart Create(Transform parent, Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject("HistoryChart", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            HistoryChart chart = go.AddComponent<HistoryChart>();
            chart.raycastTarget = false; // a picture, never a button in the way
            return chart;
        }

        /// <summary>Auto-scaled axis: the data's own range with padding, so a
        /// trend between 3000 and 3300 is visible instead of a flat line at
        /// the top of a 0-based plot. Pair it with min/max text when the
        /// absolute numbers matter.</summary>
        public void SetData(float[] values, Color lineColor)
        {
            SetData(values, lineColor, false);
        }

        /// <summary>Zero baseline when the absolute height is the point
        /// (kills per minute); auto range when the movement is (scores).
        /// The array is copied, so the caller may reuse or drop its own.</summary>
        public void SetData(float[] values, Color lineColor, bool zeroBaseline)
        {
            raycastTarget = false;
            _lineColor = lineColor;
            _zeroBaseline = zeroBaseline;
            if (values == null || values.Length == 0)
            {
                _values = new float[0];
            }
            else
            {
                _values = new float[values.Length];
                for (int i = 0; i < values.Length; i++)
                    _values[i] = Sanitize(values[i]);
            }
            SetVerticesDirty();
        }

        public void Clear()
        {
            _values = new float[0];
            SetVerticesDirty();
        }

        private static float Sanitize(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                return 0f;
            return value;
        }

        /// <summary>The axis range for a set of values, pure so setup
        /// validation can walk the awkward cases without a canvas. Always a
        /// real interval (max above min): empty and all-zero data get 0..1,
        /// equal values get air on both sides so the line sits mid-plot, and
        /// a zero baseline keeps 0 at the bottom with headroom on top.</summary>
        public static void ComputeRange(float[] values, bool zeroBaseline,
            out float min, out float max)
        {
            min = 0f;
            max = 1f;
            if (values == null || values.Length == 0)
                return;

            float dataMin = float.MaxValue;
            float dataMax = 0f;
            for (int i = 0; i < values.Length; i++)
            {
                float value = Sanitize(values[i]);
                dataMin = Mathf.Min(dataMin, value);
                dataMax = Mathf.Max(dataMax, value);
            }
            if (dataMax <= 0f)
                return; // all zeroes: 0..1, dots on the axis

            if (zeroBaseline)
            {
                min = 0f;
                max = dataMax * 1.08f;
                return;
            }
            if (dataMax - dataMin <= 0f)
            {
                // One level: pad by a share of the value, so 0.40 s and
                // 3000 points both sit in the middle rather than on an edge.
                float pad = Mathf.Max(dataMax * 0.15f, 0.01f);
                min = Mathf.Max(0f, dataMax - pad);
                max = dataMax + pad;
                return;
            }
            float padding = (dataMax - dataMin) * 0.12f;
            min = Mathf.Max(0f, dataMin - padding);
            max = dataMax + padding;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = rectTransform.rect;
            if (rect.width < 4f || rect.height < 4f)
                return;

            if (_backgroundColor.a > 0f)
                AddQuad(vh, new Vector2(rect.xMin, rect.yMin),
                    new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMax, rect.yMax),
                    new Vector2(rect.xMax, rect.yMin), _backgroundColor);

            // Room at the edges for the end dots, but never so much that a
            // small chart has no plot left.
            float insetX = Mathf.Min(10f, rect.width * 0.2f);
            float insetY = Mathf.Min(8f, rect.height * 0.2f);
            Rect plot = new Rect(rect.xMin + insetX, rect.yMin + insetY,
                rect.width - insetX * 2f, rect.height - insetY * 2f);

            for (int i = 0; i <= GridRows; i++)
            {
                float y = plot.yMin + plot.height * i / GridRows;
                AddLine(vh, new Vector2(plot.xMin, y), new Vector2(plot.xMax, y),
                    1f, _gridColor);
            }
            AddLine(vh, new Vector2(plot.xMin, plot.yMin), new Vector2(plot.xMax, plot.yMin),
                1.5f, _axisColor);
            AddLine(vh, new Vector2(plot.xMin, plot.yMin), new Vector2(plot.xMin, plot.yMax),
                1.5f, _axisColor);

            if (_values.Length == 0)
                return; // the empty grid; the caller's text says why

            float min;
            float max;
            ComputeRange(_values, _zeroBaseline, out min, out max);

            for (int i = 1; i < _values.Length; i++)
                AddLine(vh, PlotPoint(i - 1, plot, min, max), PlotPoint(i, plot, min, max),
                    _lineWidth, _lineColor);

            for (int i = 0; i < _values.Length; i++)
            {
                Vector2 point = PlotPoint(i, plot, min, max);
                if (i == _values.Length - 1)
                {
                    // The newest session, a little larger with a pale core:
                    // the end of the line is the part being read.
                    AddCircle(vh, point, _pointRadius * 1.4f, _lineColor);
                    AddCircle(vh, point, _pointRadius * 0.55f, Color.white);
                }
                else
                {
                    AddCircle(vh, point, _pointRadius, _lineColor);
                }
            }
        }

        private Vector2 PlotPoint(int index, Rect plot, float min, float max)
        {
            // One session has no direction, so its dot sits in the middle.
            float x = _values.Length == 1
                ? plot.center.x
                : plot.xMin + plot.width * index / (_values.Length - 1);
            float fraction = max > min
                ? Mathf.Clamp01((_values[index] - min) / (max - min))
                : 0.5f;
            return new Vector2(x, plot.yMin + plot.height * fraction);
        }

        private static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c,
            Vector2 d, Color color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start + 2, start + 3, start);
        }

        private static void AddLine(VertexHelper vh, Vector2 from, Vector2 to,
            float width, Color color)
        {
            Vector2 direction = to - from;
            if (direction.sqrMagnitude < 0.0001f)
                return; // same point twice: the dot there is the whole story
            Vector2 normal = new Vector2(-direction.y, direction.x).normalized *
                (width * 0.5f);
            AddQuad(vh, from - normal, from + normal, to + normal, to - normal, color);
        }

        private static void AddCircle(VertexHelper vh, Vector2 centre, float radius,
            Color color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(centre, color, Vector2.zero);
            for (int i = 0; i < DotSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / DotSegments;
                vh.AddVert(centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius,
                    color, Vector2.zero);
            }
            for (int i = 0; i < DotSegments; i++)
                vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % DotSegments);
        }
    }
}
