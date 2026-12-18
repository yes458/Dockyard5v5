using System.Collections.Generic;
using FpsTraining.Loadout;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Shared uGUI plumbing for the 5A screens, and the one canvas
    ///rule they all use: ScreenSpaceOverlay, 1920x1080 reference
    /// divided by the HUD scale (so scaling the HUD up keeps every
    /// edge anchor on its edge instead of pushing panels off screen),
    /// and matchWidthOrHeight chosen from the CURRENT aspect and
    /// re-chosen when the resolution changes - the audit found
    /// MatchUi deciding that once at initialize and every other
    /// canvas fixed at 0.5. Those older canvases are not this file's
    /// to change; the integration list names them. Layout is anchors
    /// plus offsets throughout, so 1080p / 1440p / 4K differ only in
    /// scaler factor and 21:9 gains width at the sides rather than
    /// stretching the centre. Nothing here has been seen on a real
    /// window yet; screenshots are on the real-machine list.
    ///
    /// Colours are the project's own slate/teal, deliberately not any
    /// shipped game's palette. All icons are drawn in code below.
    /// </summary>
    public static class Hud5Ui
    {
        public static readonly Color Panel = new Color(0.06f, 0.08f, 0.11f, 0.82f);
        public static readonly Color PanelStrong = new Color(0.04f, 0.05f, 0.08f, 0.94f);
        public static readonly Color Ink = new Color(0.92f, 0.95f, 0.97f, 1f);
        public static readonly Color Muted = new Color(0.62f, 0.68f, 0.74f, 1f);
        public static readonly Color Accent = new Color(0.16f, 0.78f, 0.72f, 1f);
        public static readonly Color Ally = new Color(0.30f, 0.68f, 0.95f, 1f);
        public static readonly Color Enemy = new Color(0.95f, 0.55f, 0.22f, 1f);
        public static readonly Color Bad = new Color(0.92f, 0.25f, 0.22f, 1f);
        public static readonly Color Good = new Color(0.35f, 0.85f, 0.45f, 1f);
        public static readonly Color Dead = new Color(0.32f, 0.35f, 0.39f, 0.85f);
        public static readonly Color Device = new Color(0.98f, 0.80f, 0.25f, 1f);

        private static Font _font;
        public static Font Font
        {
            get
            {
                if (_font == null) _font = UiFont.Load();
                return _font;
            }
        }

        public static Canvas MakeCanvas(Transform parent, string name,
            int sortingOrder, out CanvasScaler scaler)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode =
                CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            ApplyScaler(scaler, 1f);
            // No GraphicRaycaster: 5A is read-only display, and a
            // raycaster here could only steal clicks from the buy menu.
            return canvas;
        }

        /// <summary>The unified scaler rule. Wider than 16:9 matches
        /// height (ultrawide gains side room), narrower matches width
        /// (16:10 never clips the side panels). Call again whenever
        /// the resolution or HUD scale changes.</summary>
        public static void ApplyScaler(CanvasScaler scaler, float hudScale)
        {
            if (scaler == null) return;
            float scale = Mathf.Clamp(hudScale, 0.6f, 1.6f);
            scaler.referenceResolution =
                new Vector2(1920f / scale, 1080f / scale);
            float aspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            scaler.matchWidthOrHeight = aspect < 1920f / 1080f ? 0f : 1f;
        }

        public static RectTransform Rect(string name, Transform parent,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static RectTransform Stretch(string name, Transform parent)
        {
            RectTransform rect = Rect(name, parent, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        public static Image PanelImage(string name, Transform parent,
            Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
            Color color)
        {
            RectTransform rect = Rect(name, parent, anchor, anchor, pivot,
                position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Image Icon(string name, Transform parent, Vector2 anchor,
            Vector2 position, Vector2 size, Sprite sprite, Color color)
        {
            RectTransform rect = Rect(name, parent, anchor, anchor,
                new Vector2(0.5f, 0.5f), position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            image.preserveAspect = true;
            return image;
        }

        public static Text Label(string name, Transform parent, Vector2 anchor,
            Vector2 pivot, Vector2 position, Vector2 size, int fontSize,
            TextAnchor alignment, Color color, bool bold)
        {
            RectTransform rect = Rect(name, parent, anchor, anchor, pivot,
                position, size);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = fontSize;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        /// <summary>Assign only on a real change: uGUI rebuilds the
        /// mesh on every assignment, same string or not.</summary>
        public static void SetText(Text text, string value)
        {
            if (text != null && text.text != (value ?? ""))
                text.text = value ?? "";
        }

        public static void SetActive(Component component, bool active)
        {
            if (component != null && component.gameObject.activeSelf != active)
                component.gameObject.SetActive(active);
        }

        public static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }
    }

    /// <summary>
    /// Every 5A icon, drawn pixel by pixel in code: original flat
    /// silhouettes, no asset, no other game's iconography. White art
    /// tinted by the Image, cached for the process. Weapon shapes
    /// differ by length, magazine and optic so the kill feed reads
    /// without text; they are pictograms, not product drawings, and
    /// nobody has seen them at size yet.
    /// </summary>
    public static class Icons5
    {
        private static readonly Dictionary<string, Sprite> Cache =
            new Dictionary<string, Sprite>();

        public static Sprite Weapon(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId)) return null;
            Sprite sprite;
            if (Cache.TryGetValue("w:" + weaponId, out sprite)) return sprite;
            Canvas2D c = new Canvas2D(128, 40);
            switch (weaponId)
            {
                case ItemIds.Operator:
                    c.Bar(4, 20, 118, 5);            // long barrel line
                    c.Bar(38, 12, 30, 6);            // scope
                    c.Bar(50, 18, 5, 5);
                    c.Bar(30, 25, 34, 6);            // body
                    c.Bar(56, 31, 7, 8);             // magazine
                    c.Bar(6, 25, 26, 9);             // stock
                    c.Bar(116, 17, 8, 11);           // muzzle brake
                    break;
                case ItemIds.Vandal:
                    c.Bar(8, 19, 104, 6);
                    c.Bar(44, 13, 22, 6);            // carry sight
                    c.Bar(34, 25, 36, 6);
                    c.Bar(58, 31, 8, 9);
                    c.Bar(38, 31, 6, 8);             // grip
                    c.Bar(8, 25, 24, 8);
                    break;
                case ItemIds.Phantom:
                    c.Bar(8, 19, 96, 6);
                    c.Bar(104, 16, 20, 12);          // suppressor
                    c.Bar(40, 25, 34, 6);
                    c.Bar(60, 31, 8, 9);
                    c.Bar(40, 31, 6, 8);
                    c.Bar(8, 25, 22, 8);
                    break;
                case ItemIds.Sheriff:
                    c.Bar(30, 15, 72, 7);            // long revolver barrel
                    c.Disc(44, 22, 9);               // cylinder
                    c.Bar(28, 24, 9, 15);            // grip
                    c.Bar(96, 11, 5, 5);             // front sight
                    break;
                case ItemIds.Ghost:
                    c.Bar(34, 16, 58, 8);
                    c.Bar(92, 14, 16, 12);           // suppressor
                    c.Bar(36, 24, 10, 15);
                    break;
                case ItemIds.StartingPistol:
                    c.Bar(36, 16, 56, 8);
                    c.Bar(38, 24, 10, 15);
                    c.Bar(84, 12, 5, 5);
                    break;
                case ItemIds.Knife:
                    c.Blade();
                    break;
                case "Spike":
                case "Device":
                    c.Diamond(64, 20, 15);
                    c.Disc(64, 20, 5, false);
                    break;
                default:
                    c.Bar(20, 18, 80, 6);
                    c.Bar(52, 24, 8, 12);
                    break;
            }
            sprite = c.ToSprite();
            Cache["w:" + weaponId] = sprite;
            return sprite;
        }

        public static Sprite Device { get { return Named("device", 40, 40,
            delegate(Canvas2D c) { c.Diamond(20, 20, 16); c.Disc(20, 20, 6, false); }); } }
        public static Sprite Headshot { get { return Named("head", 32, 32,
            delegate(Canvas2D c) { c.Ring(16, 16, 11, 3); c.Disc(16, 16, 4); }); } }
        /// <summary>Wallbang: a wall with a gap, a bullet line
        /// entering and an arrowhead leaving. Original pictogram,
        /// drawn like every other icon here.</summary>
        public static Sprite Wallbang { get { return Named("wallbang", 32, 32,
            delegate(Canvas2D c)
            {
                c.Bar(13, 2, 5, 10); c.Bar(13, 20, 5, 10);
                c.Bar(1, 14, 11, 4); c.Bar(19, 14, 7, 4);
                c.Bar(25, 10, 3, 12); c.Bar(28, 13, 3, 6);
            }); } }
        public static Sprite ArmorLight { get { return Named("armor1", 32, 36,
            delegate(Canvas2D c) { c.Shield(false); }); } }
        public static Sprite ArmorHeavy { get { return Named("armor2", 32, 36,
            delegate(Canvas2D c) { c.Shield(true); }); } }
        public static Sprite Dot { get { return Named("dot", 32, 32,
            delegate(Canvas2D c) { c.Disc(16, 16, 13); }); } }
        public static Sprite Ring { get { return Named("ring", 128, 128,
            delegate(Canvas2D c) { c.Ring(64, 64, 60, 4); }); } }
        public static Sprite Cross { get { return Named("cross", 32, 32,
            delegate(Canvas2D c) { c.Cross(); }); } }
        /// <summary>Facing arrow, pointing up (+Y) at rotation zero.</summary>
        public static Sprite Arrow { get { return Named("arrow", 32, 32,
            delegate(Canvas2D c) { c.Arrow(); }); } }
        /// <summary>View cone opening upward from the bottom centre.</summary>
        public static Sprite Cone { get { return Named("cone", 96, 96,
            delegate(Canvas2D c) { c.Cone(); }); } }
        /// <summary>Damage wedge: an arc band at the top, rotated by
        /// the caller toward the shot's origin.</summary>
        public static Sprite Wedge { get { return Named("wedge", 160, 160,
            delegate(Canvas2D c) { c.Wedge(); }); } }
        public static Sprite Clock { get { return Named("clock", 32, 32,
            delegate(Canvas2D c)
            {
                c.Ring(16, 16, 12, 3); c.Bar(15, 6, 3, 11); c.Bar(16, 15, 8, 3);
            }); } }

        private static Sprite Named(string name, int width, int height,
            System.Action<Canvas2D> draw)
        {
            Sprite sprite;
            if (Cache.TryGetValue(name, out sprite)) return sprite;
            Canvas2D c = new Canvas2D(width, height);
            draw(c);
            sprite = c.ToSprite();
            Cache[name] = sprite;
            return sprite;
        }

        /// <summary>Tiny alpha canvas. Coordinates are top-left, y
        /// down, the way the shapes above are written; ToSprite flips
        /// once into texture space.</summary>
        private sealed class Canvas2D
        {
            private readonly int _w, _h;
            private readonly float[] _a;

            public Canvas2D(int width, int height)
            {
                _w = width; _h = height; _a = new float[width * height];
            }

            private void Set(int x, int y, float alpha)
            {
                if (x < 0 || y < 0 || x >= _w || y >= _h) return;
                _a[y * _w + x] = Mathf.Clamp01(alpha);
            }

            public void Bar(int x, int y, int width, int height)
            {
                for (int j = y; j < y + height; j++)
                    for (int i = x; i < x + width; i++) Set(i, j, 1f);
            }

            public void Disc(int cx, int cy, int radius)
            {
                Disc(cx, cy, radius, true);
            }

            public void Disc(int cx, int cy, int radius, bool filled)
            {
                for (int y = cy - radius; y <= cy + radius; y++)
                    for (int x = cx - radius; x <= cx + radius; x++)
                    {
                        float d = Mathf.Sqrt((x - cx) * (x - cx) +
                                             (y - cy) * (y - cy));
                        if (d <= radius) Set(x, y, filled ? 1f : 0f);
                    }
            }

            public void Ring(int cx, int cy, int radius, int thickness)
            {
                for (int y = 0; y < _h; y++)
                    for (int x = 0; x < _w; x++)
                    {
                        float d = Mathf.Sqrt((x - cx) * (x - cx) +
                                             (y - cy) * (y - cy));
                        if (Mathf.Abs(d - radius) <= thickness * 0.5f)
                            Set(x, y, 1f);
                    }
            }

            public void Diamond(int cx, int cy, int radius)
            {
                for (int y = 0; y < _h; y++)
                    for (int x = 0; x < _w; x++)
                        if (Mathf.Abs(x - cx) + Mathf.Abs(y - cy) <= radius)
                            Set(x, y, 1f);
            }

            public void Shield(bool heavy)
            {
                for (int y = 3; y < _h - 2; y++)
                {
                    float t = (y - 3f) / (_h - 5f);
                    int half = Mathf.RoundToInt(
                        Mathf.Lerp(_w * 0.42f, 2f, t * t));
                    for (int x = _w / 2 - half; x <= _w / 2 + half; x++)
                        Set(x, y, 1f);
                }
                if (!heavy)
                    for (int y = 8; y < _h - 8; y++)
                    {
                        float t = (y - 8f) / Mathf.Max(1f, _h - 16f);
                        int half = Mathf.RoundToInt(
                            Mathf.Lerp(_w * 0.26f, 1f, t * t));
                        for (int x = _w / 2 - half; x <= _w / 2 + half; x++)
                            Set(x, y, 0f);
                    }
            }

            public void Blade()
            {
                // Claw curve: a thick arc plus a grip, no copied shape.
                for (int i = 0; i <= 60; i++)
                {
                    float t = i / 60f;
                    float angle = Mathf.Lerp(-0.4f, 2.2f, t);
                    int x = Mathf.RoundToInt(78f + Mathf.Cos(angle) * 34f);
                    int y = Mathf.RoundToInt(24f - Mathf.Sin(angle) * 15f);
                    Disc(x, y, Mathf.RoundToInt(Mathf.Lerp(5f, 2f, t)));
                }
                Bar(18, 24, 30, 7);
            }

            public void Cross()
            {
                for (int i = 4; i < _w - 4; i++)
                {
                    Disc(i, i, 3);
                    Disc(i, _h - 1 - i, 3);
                }
            }

            public void Arrow()
            {
                for (int y = 2; y < 20; y++)
                {
                    int half = Mathf.RoundToInt((y - 2f) / 18f * 11f);
                    for (int x = _w / 2 - half; x <= _w / 2 + half; x++)
                        Set(x, y, 1f);
                }
                Bar(_w / 2 - 3, 18, 7, 11);
            }

            public void Cone()
            {
                // Apex at bottom centre, opening up, fading with range.
                for (int y = 0; y < _h; y++)
                {
                    float t = 1f - y / (float)_h;   // 0 apex, 1 far
                    int half = Mathf.RoundToInt(t * _w * 0.48f);
                    for (int x = _w / 2 - half; x <= _w / 2 + half; x++)
                        Set(x, y, (1f - t) * 0.55f + 0.08f);
                }
            }

            public void Wedge()
            {
                int cx = _w / 2, cy = _h / 2;
                for (int y = 0; y < _h; y++)
                    for (int x = 0; x < _w; x++)
                    {
                        float dx = x - cx, dy = cy - y;   // up positive
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float angle = Mathf.Abs(
                            Mathf.Atan2(dx, dy) * Mathf.Rad2Deg);
                        if (d > _w * 0.34f && d < _w * 0.49f && angle < 38f)
                            Set(x, y, Mathf.Clamp01(
                                1.15f - angle / 38f) *
                                Mathf.Clamp01((d - _w * 0.34f) /
                                              (_w * 0.06f)));
                    }
            }

            public Sprite ToSprite()
            {
                Texture2D texture = new Texture2D(_w, _h,
                    TextureFormat.RGBA32, false);
                Color[] pixels = new Color[_w * _h];
                for (int y = 0; y < _h; y++)
                    for (int x = 0; x < _w; x++)
                        pixels[(_h - 1 - y) * _w + x] =
                            new Color(1f, 1f, 1f, _a[y * _w + x]);
                texture.SetPixels(pixels);
                texture.Apply();
                texture.filterMode = FilterMode.Bilinear;
                return Sprite.Create(texture,
                    new Rect(0f, 0f, _w, _h), new Vector2(0.5f, 0.5f));
            }
        }
    }
}
