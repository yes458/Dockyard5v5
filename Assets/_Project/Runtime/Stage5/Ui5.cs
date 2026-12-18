using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>Small code-built uGUI kit for the stage-5C screens only.
    /// One canvas convention (1920x1080, match 0.5, order 50: above the
    /// match HUD at 40, below the device flash at 60), original slate /
    /// teal palette, OS font via UiFont, and every label created from a
    /// localization key unless the caller explicitly asks for raw text
    /// (numbers, file contents, user-typed codes). Rebuilt wholesale on
    /// language / font-size change, so no label can keep a stale string.</summary>
    public static class Ui5
    {
        public static readonly Color Ink = new Color(0.05f, 0.07f, 0.10f, 0.92f);
        public static readonly Color Panel = new Color(0.10f, 0.13f, 0.17f, 0.97f);
        public static readonly Color ButtonC = new Color(0.16f, 0.21f, 0.27f, 1f);
        public static readonly Color Accent = new Color(0.05f, 0.55f, 0.52f, 1f);
        public static readonly Color Muted = new Color(1f, 1f, 1f, 0.65f);
        public static readonly Color Warn = new Color(1f, 0.82f, 0.4f, 1f);
        public static float FontScale = 1f;
        private static Font _font;
        public static Font Font { get { return _font ?? (_font = UiFont.Load()); } }
        public static string T(string key) { return Localization.Get(key); }

        public static GameObject Canvas(string name, Transform parent)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Canvas c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 50;
            CanvasScaler s = go.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.screenMatchMode =
                CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            RegisterScaler(s); // 5A rule: fit limiting dimension, not 0.5
            go.AddComponent<GraphicRaycaster>();
            return go;
        }

        private static readonly List<CanvasScaler> Scalers =
            new List<CanvasScaler>();
        private static int _scalerW, _scalerH;

        /// <summary>One scaler rule for every canvas 5C owns or touches
        /// (shell, legacy HudAndPause): Hud5Ui.ApplyScaler at scale 1 -
        /// wider than 16:9 matches height, narrower matches width.
        /// Re-applied when the resolution changes, never decided once.
        /// MatchUi/Bot/Calibration/Movement canvases are other owners'
        /// and still differ; the report names them.</summary>
        public static void RegisterScaler(CanvasScaler scaler)
        {
            if (scaler == null) return;
            if (!Scalers.Contains(scaler)) Scalers.Add(scaler);
            Hud5Ui.ApplyScaler(scaler, 1f);
        }

        public static void RefreshScalersIfResolutionChanged()
        {
            if (UnityEngine.Screen.width == _scalerW && UnityEngine.Screen.height == _scalerH)
                return;
            _scalerW = UnityEngine.Screen.width; _scalerH = UnityEngine.Screen.height;
            for (int i = Scalers.Count - 1; i >= 0; i--)
            {
                if (Scalers[i] == null) Scalers.RemoveAt(i);
                else Hud5Ui.ApplyScaler(Scalers[i], 1f);
            }
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Place(RectTransform r, Vector2 pos, Vector2 size)
        {
            // Row coordinates inside a scroll content are written from
            // the content's TOP (RowCursor5 y = -34, -92, ...). Direct
            // children must therefore anchor to the top edge: with the
            // usual centre anchor every row was offset by half the
            // content height, which pushed settings pages entirely out
            // of the viewport and left match setup unscrollable to its
            // start button (human playtest 2026-12-17).
            bool inScroll = r.parent != null &&
                r.parent.GetComponent<ScrollContent5>() != null;
            r.anchorMin = r.anchorMax =
                new Vector2(0.5f, inScroll ? 1f : 0.5f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
        }

        public static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
        }

        public static Image Image(string name, Transform p, Color c,
            Vector2 pos, Vector2 size)
        {
            RectTransform r = Rect(name, p);
            Place(r, pos, size);
            Image i = r.gameObject.AddComponent<Image>();
            i.color = c;
            return i;
        }

        public static GameObject Screen(Transform p, string name, float alpha)
        {
            Image i = Image(name, p, new Color(0.02f, 0.03f, 0.05f, alpha),
                Vector2.zero, Vector2.zero);
            Stretch(i.rectTransform);
            i.raycastTarget = true;
            return i.gameObject;
        }

        public static Text RawText(string name, Transform p, string content,
            int size, TextAnchor anchor, Vector2 pos, Vector2 box)
        {
            RectTransform r = Rect(name, p);
            Place(r, pos, box);
            Text t = r.gameObject.AddComponent<Text>();
            t.font = Font;
            t.fontSize = Mathf.Max(10, Mathf.RoundToInt(size * FontScale));
            t.alignment = anchor;
            t.color = Color.white;
            t.text = content ?? "";
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        public static Text KeyText(Transform p, string key, int size,
            TextAnchor anchor, Vector2 pos, Vector2 box)
        {
            return RawText(key, p, T(key), size, anchor, pos, box);
        }

        /// <summary>Button with a STABLE object name (id), never the
        /// localized label: probes and tests click ids, translations
        /// cannot break them (audit 7.3).</summary>
        public static Button Button(Transform p, string id, string label,
            Vector2 pos, Vector2 size, Action onClick, int fontSize = 22)
        {
            Image img = Image(id, p, ButtonC, pos, size);
            Button b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            ColorBlock cb = b.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            cb.pressedColor = new Color(0.7f, 0.95f, 0.92f, 1f);
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.7f);
            b.colors = cb;
            if (onClick != null) b.onClick.AddListener(delegate
            {
                AudioBus5.UiClick(); // stage 5D, one place
                onClick();
            });
            Text t = RawText("Label", img.transform, label, fontSize,
                TextAnchor.MiddleCenter, Vector2.zero, size);
            t.raycastTarget = false;
            return b;
        }

        public static Button KeyButton(Transform p, string id, string key,
            Vector2 pos, Vector2 size, Action onClick, int fontSize = 22)
        {
            return Button(p, id, T(key), pos, size, onClick, fontSize);
        }

        public static Text LabelOf(Button b)
        {
            return b == null ? null : b.GetComponentInChildren<Text>();
        }

        public static Slider Slider(Transform p, Vector2 pos, float width,
            float min, float max, float value, Action<float> changed)
        {
            RectTransform r = Rect("Slider", p);
            Place(r, pos, new Vector2(width, 28f));
            Image bg = r.gameObject.AddComponent<Image>();
            bg.color = new Color(0.22f, 0.27f, 0.33f, 1f);
            RectTransform fillArea = Rect("FillArea", r);
            Stretch(fillArea);
            fillArea.offsetMin = new Vector2(4f, 4f);
            fillArea.offsetMax = new Vector2(-4f, -4f);
            Image fill = fillArea.gameObject.AddComponent<Image>();
            fill.color = Accent; fill.raycastTarget = false;
            RectTransform handleArea = Rect("HandleArea", r);
            Stretch(handleArea);
            RectTransform handle = Rect("Handle", handleArea);
            handle.sizeDelta = new Vector2(18f, 30f);
            Image hi = handle.gameObject.AddComponent<Image>();
            hi.color = Color.white;
            Slider s = r.gameObject.AddComponent<Slider>();
            s.fillRect = fillArea; s.handleRect = handle;
            s.targetGraphic = hi;
            s.minValue = min; s.maxValue = max;
            s.SetValueWithoutNotify(Mathf.Clamp(value, min, max));
            if (changed != null)
                s.onValueChanged.AddListener(delegate(float v) { changed(v); });
            return s;
        }

        public static InputField Input(Transform p, string id, Vector2 pos,
            Vector2 size, string value)
        {
            Image img = Image(id, p, new Color(0.07f, 0.09f, 0.12f, 1f), pos, size);
            InputField f = img.gameObject.AddComponent<InputField>();
            Text t = RawText("Text", img.transform, "", 20,
                TextAnchor.MiddleLeft, Vector2.zero, size - new Vector2(20f, 0f));
            f.textComponent = t;
            f.text = value ?? "";
            f.lineType = InputField.LineType.SingleLine;
            return f;
        }

        /// <summary>Vertical scroll area; returns the content transform.
        /// Caller lays rows out top-down from y=0 (content pivot is top)
        /// and finally calls SetContentHeight.</summary>
        public static Transform Scroll(Transform p, string name, Vector2 pos,
            Vector2 size)
        {
            RectTransform root = Rect(name, p);
            Place(root, pos, size);
            Image bg = root.gameObject.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.12f);
            RectTransform view = Rect("Viewport", root);
            Stretch(view);
            Image maskImg = view.gameObject.AddComponent<Image>();
            maskImg.color = new Color(1f, 1f, 1f, 0.01f);
            view.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            RectTransform content = Rect("Content", view);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, size.y);
            content.gameObject.AddComponent<ScrollContent5>();
            ScrollRect sr = root.gameObject.AddComponent<ScrollRect>();
            sr.viewport = view; sr.content = content;
            sr.horizontal = false; sr.vertical = true;
            sr.scrollSensitivity = 40f;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = false;
            // Visible scrollbar: a scroll area nobody can see is a
            // scroll area nobody scrolls.
            RectTransform bar = Rect("Scrollbar", root);
            bar.anchorMin = new Vector2(1f, 0f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(1f, 0.5f);
            bar.anchoredPosition = Vector2.zero;
            bar.sizeDelta = new Vector2(14f, 0f);
            Image barBg = bar.gameObject.AddComponent<Image>();
            barBg.color = new Color(1f, 1f, 1f, 0.08f);
            RectTransform handleArea = Rect("SlidingArea", bar);
            Stretch(handleArea);
            handleArea.offsetMin = new Vector2(2f, 2f);
            handleArea.offsetMax = new Vector2(-2f, -2f);
            RectTransform handle = Rect("Handle", handleArea);
            handle.anchorMin = new Vector2(0f, 0f);
            handle.anchorMax = new Vector2(1f, 1f);
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;
            Image handleImg = handle.gameObject.AddComponent<Image>();
            handleImg.color = new Color(1f, 1f, 1f, 0.35f);
            Scrollbar sb = bar.gameObject.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.handleRect = handle;
            sb.targetGraphic = handleImg;
            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility =
                ScrollRect.ScrollbarVisibility.Permanent;
            return content;
        }

        public static void SetContentHeight(Transform content, float height)
        {
            RectTransform r = (RectTransform)content;
            r.sizeDelta = new Vector2(0f, Mathf.Max(height, 10f));
        }
    }

    /// <summary>Marker on a Ui5.Scroll content: direct children anchor
    /// to its top edge (see Ui5.Place).</summary>
    public sealed class ScrollContent5 : MonoBehaviour { }

    /// <summary>Top-down row cursor inside a Ui5.Scroll content. Rows are
    /// laid out in content coordinates: x centred, y negative downward
    /// from the top pivot.</summary>
    public sealed class RowCursor5
    {
        public readonly Transform Root;
        public readonly float Width;
        public float Y = -34f;
        public RowCursor5(Transform root, float width) { Root = root; Width = width; }
        public float Next(float height = 58f) { float y = Y; Y -= height; return y; }
        public void Finish() { Ui5.SetContentHeight(Root, -Y + 30f); }

        public Text Label(string key, float y, float w = 470f)
        {
            return Ui5.KeyText(Root, key, 21, TextAnchor.MiddleLeft,
                new Vector2(-Width / 2f + w / 2f + 24f, y), new Vector2(w, 44f));
        }
        public void Note(string key)
        {
            float y = Next(46f);
            Text t = Ui5.KeyText(Root, key, 18, TextAnchor.MiddleLeft,
                new Vector2(0f, y), new Vector2(Width - 48f, 44f));
            t.color = Ui5.Muted;
        }
        public void Heading(string key)
        {
            float y = Next(56f);
            Text t = Ui5.KeyText(Root, key, 24, TextAnchor.MiddleLeft,
                new Vector2(0f, y), new Vector2(Width - 48f, 44f));
            t.color = Ui5.Accent;
        }
    }
}
