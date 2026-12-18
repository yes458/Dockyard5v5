using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace FpsTraining
{
    /// <summary>Every rebindable keyboard action. The first eight keep
    /// their original names and positions: PlayerPrefs keys are built from
    /// the enum NAME ("settings.key.Forward" and so on), so a stage 4 save
    /// from before the extra actions existed loads its eight bindings
    /// unchanged and simply has no entries for the appended ones, which
    /// then keep their defaults. New actions are appended, never inserted,
    /// so indexes the UI already used keep their meaning too. Only Esc,
    /// F3 and Enter / Tab stay reserved (see KeyBindings).</summary>
    public enum BindableAction
    {
        Forward = 0,
        Back = 1,
        Left = 2,
        Right = 3,
        Jump = 4,
        Crouch = 5,
        Walk = 6,
        Reload = 7,
        // Appended when weapon selection and free practice became
        // rebindable. Slot order matches InputSampler's queued slot:
        // 0 primary, 1 sidearm, 2 knife.
        SlotPrimary = 8,
        SlotSidearm = 9,
        SlotKnife = 10,
        CyclePrimary = 11,
        CycleSidearm = 12,
        PlaceTarget = 13,
        RemoveLastTarget = 14,
        ClearTargets = 15,
        DistanceDown = 16,
        DistanceUp = 17,
        SizeDown = 18,
        SizeUp = 19,
        SpeedDown = 20,
        SpeedUp = 21,
        // Appended 2026-12-16 with the viewmodel rework. Default Y,
        // which no default held; an older save that bound Y to something
        // else still loads whole, because the loader applies stored
        // bindings through TryBind and the swap hands inspect that
        // action's default instead of colliding.
        Inspect = 22,
        // Stage 3 device: slot 4 equip/hold-to-plant, voluntary drop.
        SlotSpike = 23,
        DropSpike = 24,
        // Appended 2026-12-17: drop the weapon in hand (match). Default
        // G, which free-practice PlaceTarget used to hold; PlaceTarget's
        // default moved to T and EnsureLoaded migrates an old save that
        // still has PlaceTarget on G with no DropWeapon entry, so G
        // drops in a match and place-target keeps a key of its own.
        DropWeapon = 25,
        // Appended 2026-12-17 (patch v2 item 4): back to the previous
        // inventory slot, spike included. Default Q, which free
        // practice DistanceDown used to hold; DistanceDown's default
        // moved to C and EnsureLoaded migrates an old save that still
        // has DistanceDown on Q with no PreviousWeapon entry, the
        // same pattern as DropWeapon above. The contexts never
        // overlap (match vs free practice), but the binding set keeps
        // its one-key-per-action invariant either way.
        PreviousWeapon = 26
    }

    /// <summary>
    /// Keyboard rebinding over the direct-device InputSampler: one Key per
    /// action, persisted in PlayerPrefs, read through Keyboard's indexer.
    /// Binding a key another action holds swaps the two, so every action
    /// always has exactly one working key. The swap/reserved rules are
    /// pure functions over a Key array for setup validation. The loaded
    /// set is one cached array; the per-frame path is an array index and
    /// never touches PlayerPrefs or a string.
    /// </summary>
    public static class KeyBindings
    {
        public const int ActionCount = 27;
        private const string Prefix = "settings.key.";

        /// <summary>Chinese row labels, indexed by BindableAction. The
        /// free-practice rows carry their prefix so the list still reads
        /// correctly if the UI shows it as one flat scroll.</summary>
        public static readonly string[] DisplayNames =
        {
            "前进", "后退", "左移", "右移", "跳", "蹲", "静步", "换弹",
            "切到主武器", "切到手枪", "切到刀",
            "换下一把主武器", "换下一把手枪",
            "自由·放靶", "自由·删最后一个靶", "自由·清空靶",
            "自由·距离-", "自由·距离+",
            "自由·大小-", "自由·大小+",
            "自由·速度-", "自由·速度+",
            "检视武器", "爆能器（4槽）", "丢弃爆能器", "丢弃当前武器",
            "切回上一把武器"
        };

        // The only keys a binding may never take: Esc (pause / cancel),
        // F3 (frame time) and Enter / NumpadEnter / Tab, which the
        // settings text fields own. Key.None is the no-key sentinel.
        // Backspace, Delete and Ctrl+V also serve text entry, but only
        // while paused in a menu, where the sampler reports no game keys
        // at all, so they are safe to bind for play.
        private static readonly Key[] Reserved =
        {
            Key.None, Key.Escape, Key.F3,
            Key.Enter, Key.NumpadEnter, Key.Tab
        };

        private static Key[] _current;

        public static Key[] Defaults()
        {
            return new[]
            {
                Key.W, Key.S, Key.A, Key.D,
                Key.Space, Key.LeftCtrl, Key.LeftShift, Key.R,
                Key.Digit1, Key.Digit2, Key.Digit3,
                Key.B, Key.V,
                Key.T, Key.Backspace, Key.Delete,
                Key.C, Key.E,
                Key.Z, Key.X,
                Key.LeftBracket, Key.RightBracket,
                Key.Y, Key.Digit4, Key.H, Key.G, Key.Q
            };
        }

        public static bool IsReserved(Key key)
        {
            for (int i = 0; i < Reserved.Length; i++)
                if (Reserved[i] == key)
                    return true;
            return false;
        }

        /// <summary>Bind, swapping with whoever held the key. False only
        /// for a reserved key or a bad index; the array is untouched then.
        /// One rule for every action, movement and free practice alike, so
        /// no action can be left keyless or share a key with another.</summary>
        public static bool TryBind(Key[] bindings, int action, Key key)
        {
            if (bindings == null || action < 0 || action >= bindings.Length ||
                IsReserved(key))
                return false;
            for (int i = 0; i < bindings.Length; i++)
            {
                if (i != action && bindings[i] == key)
                    bindings[i] = bindings[action];
            }
            bindings[action] = key;
            return true;
        }

        public static Key For(BindableAction action)
        {
            EnsureLoaded();
            return _current[(int)action];
        }

        /// <summary>Whether any action currently holds this key. A short
        /// scan of the cached array, no allocation; the sampler uses it so
        /// the either-Ctrl / either-Shift courtesy at the defaults stops
        /// the moment the right-hand modifier is bound to something else.</summary>
        public static bool IsBound(Key key)
        {
            EnsureLoaded();
            for (int i = 0; i < _current.Length; i++)
                if (_current[i] == key)
                    return true;
            return false;
        }

        public static bool Bind(BindableAction action, Key key)
        {
            EnsureLoaded();
            if (!TryBind(_current, (int)action, key))
                return false;
            Persist();
            return true;
        }

        /// <summary>Keyboard defaults only; MouseBindings.ResetAll is the
        /// mouse half, and a "restore defaults" button calls both.</summary>
        public static void ResetAll()
        {
            _current = Defaults();
            Persist();
        }

        public static string Display(Key key)
        {
            switch (key)
            {
                case Key.Space: return "空格";
                case Key.LeftCtrl: return "左 Ctrl";
                case Key.RightCtrl: return "右 Ctrl";
                case Key.LeftShift: return "左 Shift";
                case Key.RightShift: return "右 Shift";
                case Key.LeftAlt: return "左 Alt";
                case Key.RightAlt: return "右 Alt";
                case Key.Backspace: return "退格";
                case Key.Delete: return "Delete";
                case Key.LeftBracket: return "[";
                case Key.RightBracket: return "]";
                case Key.Escape: return "Esc";
                case Key.Enter: return "回车";
                case Key.NumpadEnter: return "小键盘回车";
                default:
                    string name = key.ToString();
                    // Digit1 and friends read as the number on the key cap.
                    if (name.Length == 6 && name.StartsWith("Digit"))
                        return name.Substring(5);
                    return name;
            }
        }

        /// <summary>First key pressed this frame, for the capture UI.
        /// Reserved keys are reported too: the caller treats Escape as
        /// cancel and lets Bind refuse F3 / Enter / Tab, so the player
        /// gets told why instead of the capture silently waiting.</summary>
        public static bool TryCapture(Keyboard keyboard, out Key key)
        {
            key = Key.None;
            if (keyboard == null)
                return false;
            foreach (KeyControl control in keyboard.allKeys)
            {
                if (control.wasPressedThisFrame)
                {
                    key = control.keyCode;
                    return true;
                }
            }
            return false;
        }

        private static void EnsureLoaded()
        {
            if (_current != null)
                return;
            _current = Defaults();
            for (int i = 0; i < ActionCount; i++)
            {
                // Prefix + enum is the enum name, the same key string the
                // eight-action version wrote. An older save cannot collide
                // with the appended defaults either: every one of those
                // keys (1/2/3, B, V, G, Q/E, Z/X, [ ], backspace, Delete)
                // was reserved then, so no stored binding can hold it.
                int stored = PlayerPrefs.GetInt(Prefix + (BindableAction)i, -1);
                if (stored < 0)
                    continue;
                Key key = (Key)stored;
                // Through TryBind, so a hand-edited prefs file with a
                // reserved key or a duplicate still yields a playable set.
                // A complete stored set reproduces exactly: actions are
                // applied in order and a swap can only touch a later one,
                // because the earlier ones already hold distinct targets.
                if (System.Enum.IsDefined(typeof(Key), key))
                    TryBind(_current, i, key);
            }
            // 2026-12-17 migration: a save from before DropWeapon existed
            // has no entry for it and may hold PlaceTarget on G (its old
            // default, or a deliberate bind indistinguishable from it).
            // G is now drop-weapon; place-target moves to its new
            // default T, but only when T is free: TryBind would swap
            // T's holder onto G and collide with DropWeapon. When T is
            // taken both stay on G (contexts are disjoint: match vs
            // free practice) rather than steal a third action's key.
            bool dropWeaponStored = PlayerPrefs.GetInt(
                Prefix + BindableAction.DropWeapon, -1) >= 0;
            if (!dropWeaponStored &&
                _current[(int)BindableAction.PlaceTarget] == Key.G &&
                _current[(int)BindableAction.DropWeapon] == Key.G &&
                !IsBound(Key.T))
            {
                _current[(int)BindableAction.PlaceTarget] = Key.T;
                Persist();
            }
            // 2026-12-17 migration (patch v2 item 4): a save from
            // before PreviousWeapon existed has no entry for it and
            // may hold DistanceDown on Q (its old default, or a
            // deliberate bind indistinguishable from it). Loading
            // that stored Q through TryBind swapped PreviousWeapon
            // onto DistanceDown's new default C, so that exact pair
            // (DistanceDown Q, PreviousWeapon C, nothing stored for
            // PreviousWeapon) is the migratable shape: Q becomes
            // previous-weapon, distance-down keeps C. If C was taken
            // by a third action the swap landed PreviousWeapon
            // elsewhere; both keys stay distinct and playable and
            // the player can rebind, rather than steal a third key.
            bool previousWeaponStored = PlayerPrefs.GetInt(
                Prefix + BindableAction.PreviousWeapon, -1) >= 0;
            if (!previousWeaponStored &&
                _current[(int)BindableAction.DistanceDown] == Key.Q &&
                _current[(int)BindableAction.PreviousWeapon] == Key.C)
            {
                _current[(int)BindableAction.DistanceDown] = Key.C;
                _current[(int)BindableAction.PreviousWeapon] = Key.Q;
                Persist();
            }
        }

        private static void Persist()
        {
            for (int i = 0; i < ActionCount; i++)
                PlayerPrefs.SetInt(Prefix + (BindableAction)i, (int)_current[i]);
            PlayerPrefs.Save();
        }
    }

    /// <summary>The two mouse-button actions. Aim is the old right button
    /// whole: click-to-aim toggle, hold-to-aim and the knife heavy attack
    /// all read the same bound button, exactly as they read the right
    /// button before.</summary>
    public enum MouseAction
    {
        Fire = 0,
        Aim = 1
    }

    /// <summary>The buttons Input System's Mouse exposes as ButtonControls:
    /// leftButton, rightButton, middleButton, backButton (first side
    /// button) and forwardButton (second side button). Values are what
    /// PlayerPrefs stores, so they never change. The wheel is not here on
    /// purpose: it is a delta axis with no held state, so fire or hold-aim
    /// bound to it could not work; it stays fixed as slot cycling.</summary>
    public enum BindableMouseButton
    {
        Left = 0,
        Right = 1,
        Middle = 2,
        Back = 3,
        Forward = 4
    }

    /// <summary>
    /// Fire / aim mouse rebinding, the mouse half of KeyBindings. Binding
    /// the button the other action holds swaps the two, so fire and aim can
    /// never share a button and neither can be left without one. There is
    /// no way to strand the player out of the menus: uGUI clicks run on the
    /// EventSystem, not on these bindings, and the sampler only reads the
    /// bound buttons while the cursor is locked in play. One cached array,
    /// so the per-frame path is an index plus a switch, no allocation.
    /// </summary>
    public static class MouseBindings
    {
        public const int ActionCount = 2;
        public const int ButtonCount = 5;
        private const string Prefix = "settings.mouse.";

        /// <summary>Chinese row labels, indexed by MouseAction.</summary>
        public static readonly string[] DisplayNames =
        {
            "开火（刀轻击）", "开镜（刀重击）"
        };

        private static BindableMouseButton[] _current;

        public static BindableMouseButton[] Defaults()
        {
            return new[] { BindableMouseButton.Left, BindableMouseButton.Right };
        }

        /// <summary>Bind, swapping with the other action if it held the
        /// button. False only for a bad index or a value outside the five
        /// buttons; the array is untouched then. Pure, for validation.</summary>
        public static bool TryBind(BindableMouseButton[] bindings, int action,
            BindableMouseButton button)
        {
            if (bindings == null || action < 0 || action >= bindings.Length ||
                (int)button < 0 || (int)button >= ButtonCount)
                return false;
            for (int i = 0; i < bindings.Length; i++)
            {
                if (i != action && bindings[i] == button)
                    bindings[i] = bindings[action];
            }
            bindings[action] = button;
            return true;
        }

        public static BindableMouseButton For(MouseAction action)
        {
            EnsureLoaded();
            return _current[(int)action];
        }

        public static BindableMouseButton Fire
        {
            get { return For(MouseAction.Fire); }
        }

        public static BindableMouseButton Aim
        {
            get { return For(MouseAction.Aim); }
        }

        public static bool Bind(MouseAction action, BindableMouseButton button)
        {
            EnsureLoaded();
            if (!TryBind(_current, (int)action, button))
                return false;
            Persist();
            return true;
        }

        public static void ResetAll()
        {
            _current = Defaults();
            Persist();
        }

        public static string Display(BindableMouseButton button)
        {
            switch (button)
            {
                case BindableMouseButton.Left: return "鼠标左键";
                case BindableMouseButton.Right: return "鼠标右键";
                case BindableMouseButton.Middle: return "鼠标中键";
                case BindableMouseButton.Back: return "侧键后退";
                case BindableMouseButton.Forward: return "侧键前进";
                default: return button.ToString();
            }
        }

        /// <summary>The device control behind a binding, for isPressed /
        /// wasPressedThisFrame reads. The standard Mouse layout carries
        /// all five buttons, but callers still null-check: a null mouse,
        /// or an exotic device missing a button, must read as not pressed
        /// rather than throw. An out-of-range value (which Bind and the
        /// loader both refuse) falls back to the left button.</summary>
        public static ButtonControl Control(Mouse mouse, BindableMouseButton button)
        {
            if (mouse == null)
                return null;
            switch (button)
            {
                case BindableMouseButton.Right: return mouse.rightButton;
                case BindableMouseButton.Middle: return mouse.middleButton;
                case BindableMouseButton.Back: return mouse.backButton;
                case BindableMouseButton.Forward: return mouse.forwardButton;
                default: return mouse.leftButton;
            }
        }

        /// <summary>Whether any of the five buttons is down right now. The
        /// capture UI arms itself only once this goes false, so the click
        /// that opened the capture can never be captured itself.</summary>
        public static bool AnyButtonPressed(Mouse mouse)
        {
            if (mouse == null)
                return false;
            for (int i = 0; i < ButtonCount; i++)
            {
                ButtonControl control = Control(mouse, (BindableMouseButton)i);
                if (control != null && control.isPressed)
                    return true;
            }
            return false;
        }

        /// <summary>First button pressed this frame, for the capture UI.
        /// Pure detection, no timing policy: the click that opens a capture
        /// is itself a left press, so the caller must not poll this on the
        /// opening frame. Waiting until AnyButtonPressed is false and only
        /// then polling covers a button-down handler and a uGUI onClick
        /// (which fires on release) alike, and still lets the player bind
        /// the left button with a fresh click.</summary>
        public static bool TryCapture(Mouse mouse, out BindableMouseButton button)
        {
            button = BindableMouseButton.Left;
            if (mouse == null)
                return false;
            for (int i = 0; i < ButtonCount; i++)
            {
                ButtonControl control = Control(mouse, (BindableMouseButton)i);
                if (control != null && control.wasPressedThisFrame)
                {
                    button = (BindableMouseButton)i;
                    return true;
                }
            }
            return false;
        }

        private static void EnsureLoaded()
        {
            if (_current != null)
                return;
            _current = Defaults();
            for (int i = 0; i < ActionCount; i++)
            {
                int stored = PlayerPrefs.GetInt(Prefix + (MouseAction)i, -1);
                if (stored < 0)
                    continue;
                BindableMouseButton button = (BindableMouseButton)stored;
                // Through TryBind, so a hand-edited duplicate (fire and
                // aim on one button) still loads as two distinct buttons.
                if (System.Enum.IsDefined(typeof(BindableMouseButton), button))
                    TryBind(_current, i, button);
            }
        }

        private static void Persist()
        {
            for (int i = 0; i < ActionCount; i++)
                PlayerPrefs.SetInt(Prefix + (MouseAction)i, (int)_current[i]);
            PlayerPrefs.Save();
        }
    }
}
