using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FpsTraining
{
    public enum TextEntryKind
    {
        Number,
        HexColour,
        Code
    }

    /// <summary>
    /// A small keyboard text box driven directly by the Input System.
    /// Unity's legacy uGUI InputField reads the old Input Manager internally,
    /// which this project deliberately does not run, so it can render and
    /// still never receive a keystroke in a player build. This field takes
    /// Keyboard.onTextInput while focused, selects its old value on click
    /// (the first typed character replaces it), and leaves Enter, Escape
    /// and click-away decisions to the settings screen that owns it.
    /// </summary>
    public sealed class TextEntryField : MonoBehaviour, IPointerClickHandler
    {
        private static readonly Color IdleColour = new Color(0.07f, 0.09f, 0.12f, 1f);
        private static readonly Color FocusColour = new Color(0.05f, 0.22f, 0.21f, 1f);

        private Image _background;
        private Text _text;
        private Keyboard _keyboard;
        private string _value = "";
        private string _valueBeforeEdit = "";
        private bool _replaceOnFirstKey;

        public TextEntryKind Kind { get; private set; }
        public bool IsFocused { get; private set; }
        public string Value { get { return _value; } }
        public Action<TextEntryField> FocusRequested;

        public void Configure(Image background, Text text, TextEntryKind kind)
        {
            _background = background;
            _text = text;
            Kind = kind;
            Refresh();
        }

        public void SetValueWithoutNotify(string value)
        {
            _value = value ?? "";
            _valueBeforeEdit = _value;
            _replaceOnFirstKey = false;
            Refresh();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (FocusRequested != null)
                FocusRequested(this);
        }

        public void Focus()
        {
            if (IsFocused)
                return;
            IsFocused = true;
            _valueBeforeEdit = _value;
            _replaceOnFirstKey = true;
            _keyboard = Keyboard.current;
            if (_keyboard != null)
                _keyboard.onTextInput += OnTextInput;
            Refresh();
        }

        /// <summary>Drop focus. Commit keeps the typed text for the caller to
        /// validate; cancel puts back exactly what was there before.</summary>
        public string Blur(bool commit)
        {
            if (_keyboard != null)
                _keyboard.onTextInput -= OnTextInput;
            _keyboard = null;
            IsFocused = false;
            _replaceOnFirstKey = false;
            if (!commit)
                _value = _valueBeforeEdit;
            Refresh();
            return _value;
        }

        private void OnDisable()
        {
            if (IsFocused)
                Blur(false);
        }

        private void Update()
        {
            if (!IsFocused)
                return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            if (keyboard.backspaceKey.wasPressedThisFrame)
            {
                if (_replaceOnFirstKey)
                    _value = "";
                else if (_value.Length > 0)
                    _value = _value.Substring(0, _value.Length - 1);
                _replaceOnFirstKey = false;
                Refresh();
            }
            if (Kind == TextEntryKind.Code && keyboard.vKey.wasPressedThisFrame &&
                (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed))
            {
                // Paste a crosshair code whole; filtered to code characters.
                string pasted = GUIUtility.systemCopyBuffer ?? "";
                _value = "";
                for (int i = 0; i < pasted.Length && _value.Length < 180; i++)
                    if (Accepts(pasted[i]))
                        _value += pasted[i];
                _replaceOnFirstKey = false;
                Refresh();
            }
            if (keyboard.deleteKey.wasPressedThisFrame && _replaceOnFirstKey)
            {
                _value = "";
                _replaceOnFirstKey = false;
                Refresh();
            }
        }

        private void OnTextInput(char character)
        {
            if (!IsFocused || !Accepts(character))
                return;
            if (_replaceOnFirstKey)
            {
                _value = "";
                _replaceOnFirstKey = false;
            }
            if (_value.Length >= (Kind == TextEntryKind.Code ? 180 : 12))
                return;
            // Numbers: one decimal point, and a minus only at the front.
            if (Kind == TextEntryKind.Number && character == '.' &&
                _value.IndexOf('.') >= 0)
                return;
            if (Kind == TextEntryKind.Number && character == '-' && _value.Length > 0)
                return;
            _value += character;
            Refresh();
        }

        private bool Accepts(char character)
        {
            if (Kind == TextEntryKind.HexColour)
            {
                return character == '#' ||
                    (character >= '0' && character <= '9') ||
                    (character >= 'a' && character <= 'f') ||
                    (character >= 'A' && character <= 'F');
            }
            if (Kind == TextEntryKind.Code)
            {
                return (character >= '0' && character <= '9') ||
                    (character >= 'a' && character <= 'z') ||
                    (character >= 'A' && character <= 'Z') ||
                    character == ';' || character == '.' || character == '-' ||
                    character == '#';
            }
            return (character >= '0' && character <= '9') ||
                character == '.' || character == '-';
        }

        private void Refresh()
        {
            if (_background != null)
                _background.color = IsFocused ? FocusColour : IdleColour;
            if (_text != null)
                _text.text = IsFocused ? _value + "|" : _value;
        }
    }

    /// <summary>
    /// Draws one CrosshairSettings: the same object in game and in the
    /// settings preview, so the preview cannot promise a crosshair the
    /// game does not draw. Outlines are slightly larger black rectangles
    /// behind each piece. Dynamic spread only moves the lines outward;
    /// the dot always marks the true centre.
    /// </summary>
    public sealed class CrosshairView
    {
        private readonly Image _dotOutline;
        private readonly Image _dot;
        private readonly Image[] _innerOutlines = new Image[4];
        private readonly Image[] _inner = new Image[4];
        private readonly Image[] _outerOutlines = new Image[4];
        private readonly Image[] _outer = new Image[4];

        public GameObject Root { get; private set; }

        public CrosshairView(string name, Transform parent)
        {
            Root = new GameObject(name, typeof(RectTransform));
            Root.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)Root.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.zero;

            // All outlines first, then all colour, so a thick outline on
            // one line can never paint over its neighbour.
            _dotOutline = MakeImage("DotOutline", Root.transform);
            for (int i = 0; i < 4; i++) _innerOutlines[i] = MakeImage("InnerOutline", Root.transform);
            for (int i = 0; i < 4; i++) _outerOutlines[i] = MakeImage("OuterOutline", Root.transform);
            _dot = MakeImage("Dot", Root.transform);
            for (int i = 0; i < 4; i++) _inner[i] = MakeImage("Inner", Root.transform);
            for (int i = 0; i < 4; i++) _outer[i] = MakeImage("Outer", Root.transform);
        }

        /// <param name="spreadDegrees">Current weapon spread; ignored when
        /// the player turned dynamic spread off.</param>
        /// <param name="scale">2 in the settings preview, 1 in game.</param>
        public void Apply(CrosshairSettings c, float spreadDegrees, float scale,
            float dynamicPixels = -1f)
        {
            if (c == null)
                return;
            Color colour = c.Colour;
            // Projected through the real lens by the HUD when it can;
            // the old flat scale only for a caller with no camera.
            float dynamic = !c.ShowDynamicSpread ? 0f
                : dynamicPixels >= 0f ? Mathf.Clamp(dynamicPixels, 0f, 400f)
                : Mathf.Clamp(spreadDegrees * 16f, 0f, 84f);
            float outline = c.OutlineEnabled ? c.OutlineThickness : 0f;
            Color outlineColour = new Color(0f, 0f, 0f, c.OutlineOpacity / 100f);

            _dot.gameObject.SetActive(c.DotEnabled);
            _dotOutline.gameObject.SetActive(c.DotEnabled && outline > 0f);
            if (c.DotEnabled)
            {
                Place(_dot, Vector2.zero,
                    new Vector2(c.DotSize, c.DotSize) * scale,
                    WithAlpha(colour, c.DotOpacity));
                Place(_dotOutline, Vector2.zero,
                    new Vector2(c.DotSize + outline * 2f, c.DotSize + outline * 2f) * scale,
                    outlineColour);
            }

            ApplyLines(_inner, _innerOutlines, c.InnerEnabled, c.InnerLength,
                c.InnerThickness, c.InnerOffset + dynamic, WithAlpha(colour, c.InnerOpacity),
                outline, outlineColour, scale);
            ApplyLines(_outer, _outerOutlines, c.OuterEnabled, c.OuterLength,
                c.OuterThickness, c.OuterOffset + dynamic, WithAlpha(colour, c.OuterOpacity),
                outline, outlineColour, scale);
        }

        private static void ApplyLines(Image[] lines, Image[] outlines, bool enabled,
            float length, float thickness, float offset, Color colour,
            float outline, Color outlineColour, float scale)
        {
            for (int i = 0; i < 4; i++)
            {
                lines[i].gameObject.SetActive(enabled);
                outlines[i].gameObject.SetActive(enabled && outline > 0f);
                if (!enabled)
                    continue;
                // 0 right, 1 left, 2 up, 3 down. Offset is centre to the
                // line's inner edge, the number players actually tune.
                float centre = offset + length * 0.5f;
                bool horizontal = i < 2;
                Vector2 position = i == 0 ? new Vector2(centre, 0f)
                    : i == 1 ? new Vector2(-centre, 0f)
                    : i == 2 ? new Vector2(0f, centre)
                    : new Vector2(0f, -centre);
                Vector2 size = horizontal
                    ? new Vector2(length, thickness)
                    : new Vector2(thickness, length);
                Place(lines[i], position * scale, size * scale, colour);
                Place(outlines[i], position * scale,
                    (size + new Vector2(outline * 2f, outline * 2f)) * scale, outlineColour);
            }
        }

        private static Color WithAlpha(Color colour, float opacityPercent)
        {
            colour.a = Mathf.Clamp01(opacityPercent / 100f);
            return colour;
        }

        private static void Place(Image image, Vector2 position, Vector2 size, Color colour)
        {
            image.rectTransform.anchoredPosition = position;
            image.rectTransform.sizeDelta = size;
            image.color = colour;
        }

        private static Image MakeImage(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            Image image = go.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }
    }
}
