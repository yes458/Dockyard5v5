using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace FpsTraining
{
    /// <summary>Free-practice keys, queued like every other discrete press
    /// so a tap between two 128 Hz ticks is never lost.</summary>
    public enum TrainingCommand
    {
        PlaceTarget = 1,
        RemoveLastTarget = 2,
        ClearTargets = 4,
        DistanceDown = 8,
        DistanceUp = 16,
        SizeDown = 32,
        SizeUp = 64,
        SpeedDown = 128,
        SpeedUp = 256
    }

    /// <summary>
    /// Samples devices once per rendered frame (Update) and exposes a plain
    /// snapshot. The 128 Hz simulation consumes the snapshot; it never reads
    /// devices itself, so a tick can never see half-updated input.
    ///
    /// Held state (movement, fire, ADS) is a snapshot. Discrete presses are
    /// queued here and consumed by the simulation, so a click or key tap
    /// that lands between two ticks is never lost, and a semi-automatic
    /// weapon can demand one fresh click per shot. Queued mouse presses
    /// expire after a quarter second so a click made during a long equip
    /// or reload cannot fire the weapon by itself later.
    ///
    /// Mouse look uses Mouse.delta directly: raw counts, no smoothing, no
    /// acceleration curve, no frame-rate dependent scaling. Devices are read
    /// directly instead of through an actions asset, which keeps the
    /// generated project free of asset wiring; rebinding rides on Keyboard's
    /// indexer and the Mouse button controls (see KeyBindings and
    /// MouseBindings). Every keyboard action and the fire / aim buttons are
    /// bound; only Esc, F3, Enter / Tab and the wheel stay fixed. The
    /// wheel is a delta axis with no held state, so it cannot carry fire or
    /// hold-aim and keeps cycling slots.
    ///
    /// Bindings come from cached arrays, so a frame here is array indexes
    /// and control reads only: no PlayerPrefs, no strings, no allocation.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class InputSampler : MonoBehaviour
    {
        private const float JumpBufferSeconds = 0.10f; // poll fallback; motor queue owns the real window
        private const float PressBufferSeconds = 0.25f;

        /// <summary>x = strafe (-1..1), y = forward (-1..1), un-normalised.</summary>
        public Vector2 MoveAxes { get; private set; }
        /// <summary>Raw mouse counts gathered since the previous frame.</summary>
        public Vector2 MouseDelta { get; private set; }
        public bool CrouchHeld { get; private set; }
        public bool WalkHeld { get; private set; }
        /// <summary>Interact (ladder attach), fixed to F while F is not
        /// bound to a rebindable action - appending a 24th bindable action
        /// would move the settings UI and its validation for one optional
        /// key, and ladders also attach by pushing into them. If the user
        /// binds F to something else, that action wins and this goes quiet.</summary>
        public bool InteractHeld { get; private set; }
        public bool FireHeld { get; private set; }
        /// <summary>The bound aim button held: hold-to-aim, when the setting
        /// says hold. Click-to-aim reads the same button's queued presses, so
        /// the click / hold setting works on whatever button is bound.</summary>
        public bool AimHeld { get; private set; }
        /// <summary>True only on the frame Escape went down. Read in Update.</summary>
        public bool PausePressedThisFrame { get; private set; }
        /// <summary>True only on the frame F3 went down. Read in Update.</summary>
        public bool FrameTimeTogglePressedThisFrame { get; private set; }

        // ---- match menu channel --------------------------------------
        // Sampled before the ControlsLocked return below, on purpose:
        // a buy menu locks the guns through ControlsLocked, and the key
        // that must close it again is exactly the key the locked sampler
        // used to throw away (measured contract, 2026-12-16 review).
        // These are frame flags read in Update, never queues the 128 Hz
        // tick consumes, and they are all quiet while paused so Esc's
        // pause menu keeps sole ownership of the keyboard. The buy key
        // is the rebindable CyclePrimary binding itself, not a hard B:
        // in a match WeaponController leaves that queue alone and the
        // match consumes the press; everywhere else nothing reads these.
        public bool MatchBuyPressedThisFrame { get; private set; }
        public bool ScoreboardHeld { get; private set; }
        public bool MatchInteractPressedThisFrame { get; private set; }
        public bool SpectatePreviousPressedThisFrame { get; private set; }
        public bool SpectateNextPressedThisFrame { get; private set; }
        public bool MatchDebugPressedThisFrame { get; private set; }
        /// <summary>Digit-row shortcut pressed this frame, "1".."9" or
        /// empty. The buy catalog owns what a digit means.</summary>
        public string MatchShortcutThisFrame { get; private set; }
        /// <summary>Stage-3 device channel, sampled with the match menu
        /// channel so a held key survives ControlsLocked frames; the
        /// match itself refuses channels while panels are open.</summary>
        public bool SpikeKeyHeld { get; private set; }
        public bool SpikeKeyPressedThisFrame { get; private set; }
        public bool DropSpikePressedThisFrame { get; private set; }
        public bool InteractKeyHeld { get; private set; }
        public bool WeaponSwitchPressedThisFrame { get; private set; }
        /// <summary>Previous-weapon (Q) frame flag for HUD/debug. The
        /// inventory itself consumes the queued press below: a frame
        /// flag read by two 128 Hz ticks would toggle twice.</summary>
        public bool PreviousWeaponPressedThisFrame { get; private set; }

        // ---- spec F event path (2026-12-17) --------------------------
        // Movement keys + jump arrive as Input System action callbacks
        // carrying context.time, converted to game time and queued.
        // While the event path is active the poll path does NOT also
        // record these keys (no double counting); polling remains the
        // fallback if action construction fails, and still owns every
        // non-movement channel. Taps are guaranteed one tick by
        // AxisStateTracker; jump presses queue, never merge.
        private readonly AxisStateTracker _tracker = new AxisStateTracker();
        private readonly InputEventQueue _events = new InputEventQueue(256);
        private readonly InputEventQueue _jumpPresses = new InputEventQueue(64);
        private InputAction[] _moveActions;
        private Key[] _moveActionKeys;
        private MovementConfig _feelConfig;
        private double _clockOffset;
        public bool EventPathActive { get; private set; }
        public bool JumpHeld { get; private set; }
        public long DroppedInputEvents
        {
            get { return _events.DroppedOverflow + _jumpPresses.DroppedOverflow; }
        }

        public void SetMovementConfig(MovementConfig config)
        {
            _feelConfig = config;
            if (config != null)
                _tracker.Socd = config.Socd;
        }

        private static readonly BindableAction[] MoveActions =
        {
            BindableAction.Forward, BindableAction.Back,
            BindableAction.Left, BindableAction.Right,
            BindableAction.Jump, BindableAction.Crouch, BindableAction.Walk
        };

        private void OnEnable() { BuildMoveActions(); }

        private void OnDisable() { DisposeMoveActions(); }

        // Focus loss can swallow key-up edges; clear held state so no
        // key (or twin modifier) sticks on return.
        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                ClearQueues();
        }

        private void DisposeMoveActions()
        {
            if (_moveActions != null)
                for (int i = 0; i < _moveActions.Length; i++)
                    if (_moveActions[i] != null)
                    {
                        _moveActions[i].Disable();
                        _moveActions[i].Dispose();
                    }
            _moveActions = null;
            _moveActionKeys = null;
            EventPathActive = false;
        }

        private void BuildMoveActions()
        {
            DisposeMoveActions();
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return; // poll fallback; retried when bindings change
            try
            {
                // Twin-modifier courtesy kept: right Ctrl/Shift also
                // crouch/walk while unbound at the defaults (the tracker
                // refcounts, so releasing one twin keeps the other).
                var bindings = new System.Collections.Generic.List<Key>();
                var keys = new System.Collections.Generic.List<MovementKey>();
                for (int i = 0; i < MoveActions.Length; i++)
                {
                    bindings.Add(KeyBindings.For(MoveActions[i]));
                    keys.Add((MovementKey)i);
                }
                if (KeyBindings.For(BindableAction.Crouch) == Key.LeftCtrl
                    && !KeyBindings.IsBound(Key.RightCtrl))
                { bindings.Add(Key.RightCtrl); keys.Add(MovementKey.Crouch); }
                if (KeyBindings.For(BindableAction.Walk) == Key.LeftShift
                    && !KeyBindings.IsBound(Key.RightShift))
                { bindings.Add(Key.RightShift); keys.Add(MovementKey.Walk); }
                _moveActions = new InputAction[bindings.Count];
                _moveActionKeys = new Key[MoveActions.Length];
                for (int i = 0; i < MoveActions.Length; i++)
                    _moveActionKeys[i] = KeyBindings.For(MoveActions[i]);
                for (int i = 0; i < bindings.Count; i++)
                {
                    MovementKey movementKey = keys[i];
                    InputAction action = new InputAction(
                        "Move" + movementKey + i,
                        binding: keyboard[bindings[i]].path);
                    action.performed += ctx => OnMoveEvent(movementKey, true, ctx.time);
                    action.canceled += ctx => OnMoveEvent(movementKey, false, ctx.time);
                    action.Enable();
                    _moveActions[i] = action;
                }
                EventPathActive = true;
            }
            catch (System.Exception)
            {
                DisposeMoveActions(); // poll fallback, never both paths
            }
        }

        private void OnMoveEvent(MovementKey key, bool down, double inputTime)
        {
            if (GameState.IsPaused || GameState.ControlsLocked)
                return;
            double gameTime = inputTime + _clockOffset;
            _events.Push(new TimestampedInputEvent
            {
                Time = gameTime, Key = key, Down = down
            });
            if (key == MovementKey.Jump && down)
                _jumpPresses.Push(new TimestampedInputEvent
                {
                    Time = gameTime, Key = key, Down = true
                });
        }

        /// <summary>One tick of movement input resolved at the tick's
        /// own time: events up to tickTime are applied, taps guaranteed,
        /// SOCD resolved, jump presses counted individually.</summary>
        public void SampleMovementAt(double tickTime, out Vector2 axes,
            out bool walk, out bool crouch, out bool jumpHeld,
            out int jumpPressCount, out double jumpPressTime,
            out double jumpPressTimeLast)
        {
            if (!EventPathActive)
            {
                axes = MoveAxes;
                walk = WalkHeld;
                crouch = CrouchHeld;
                jumpHeld = JumpHeld;
                jumpPressCount = TryConsumeJump() ? 1 : 0;
                jumpPressTime = tickTime;
                jumpPressTimeLast = tickTime;
                return;
            }
            TimestampedInputEvent e;
            while (_events.TryPeek(out e) && e.Time <= tickTime)
            {
                _events.TryPop(out e);
                _tracker.Apply(e);
            }
            axes = _tracker.SampleAxes();
            crouch = _tracker.SampleKey(MovementKey.Crouch);
            walk = _tracker.SampleKey(MovementKey.Walk);
            jumpHeld = _tracker.IsHeld(MovementKey.Jump);
            jumpPressCount = 0;
            jumpPressTime = tickTime;
            jumpPressTimeLast = tickTime;
            while (_jumpPresses.TryPeek(out e) && e.Time <= tickTime)
            {
                _jumpPresses.TryPop(out e);
                if (jumpPressCount == 0)
                    jumpPressTime = e.Time;
                jumpPressTimeLast = e.Time;
                jumpPressCount++;
            }
        }

        private float _jumpQueuedUntil = -1f;
        private bool _reloadQueued;
        private bool _inspectQueued;
        private bool _interactQueued;
        private int _firePresses;
        private float _firePressesUntil = -1f;
        private int _aimPresses;
        private float _aimPressesUntil = -1f;
        private int _queuedSlot = -1; // 0 primary, 1 sidearm, 2 knife
        // Patch v2 item 4: slot-4 and previous-weapon presses queue
        // like slot keys, consumed once by the inventory owner.
        // Frame flags alone double-fire when two ticks land in one
        // rendered frame, which turned a toggle into a no-op.
        private bool _spikeSlotQueued;
        private bool _previousWeaponQueued;
        private bool _cyclePrimaryQueued;
        private bool _cycleSidearmQueued;
        private int _scrollSteps; // +1 = next slot, -1 = previous slot
        private int _trainingCommands;

        private void Update()
        {
            // Input System ctx.time is realtime-since-startup; game time
            // pauses and scales. The offset bridges them, refreshed per
            // frame so a pause shifts it instead of ageing queued events.
            _clockOffset = Time.time - Time.realtimeSinceStartup;
            if (_moveActionKeys != null)
            {
                for (int i = 0; i < MoveActions.Length; i++)
                    if (_moveActionKeys[i] != KeyBindings.For(MoveActions[i]))
                    { BuildMoveActions(); break; }
            }
            else if (Keyboard.current != null)
            {
                BuildMoveActions(); // keyboard appeared after enable
            }
            PausePressedThisFrame = false;
            FrameTimeTogglePressedThisFrame = false;

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

            MatchBuyPressedThisFrame = false;
            ScoreboardHeld = false;
            MatchInteractPressedThisFrame = false;
            SpectatePreviousPressedThisFrame = false;
            SpectateNextPressedThisFrame = false;
            MatchDebugPressedThisFrame = false;
            MatchShortcutThisFrame = "";
            SpikeKeyHeld = false; SpikeKeyPressedThisFrame = false;
            DropSpikePressedThisFrame = false; InteractKeyHeld = false;
            WeaponSwitchPressedThisFrame = false;
            PreviousWeaponPressedThisFrame = false;
            if (keyboard != null)
            {
                PausePressedThisFrame = keyboard.escapeKey.wasPressedThisFrame;
                FrameTimeTogglePressedThisFrame = keyboard.f3Key.wasPressedThisFrame;
                if (!GameState.IsPaused)
                {
                    MatchBuyPressedThisFrame =
                        Pressed(keyboard, BindableAction.CyclePrimary);
                    // Tab is reserved in KeyBindings (never rebindable),
                    // so the scoreboard can hold it without stealing a
                    // player's own binding. Text fields live in pause,
                    // where this whole channel is quiet.
                    ScoreboardHeld = keyboard.tabKey.isPressed;
                    MatchInteractPressedThisFrame =
                        !KeyBindings.IsBound(Key.F) &&
                        keyboard.fKey.wasPressedThisFrame;
                    SpectatePreviousPressedThisFrame =
                        keyboard.leftArrowKey.wasPressedThisFrame ||
                        (mouse != null && mouse.leftButton.wasPressedThisFrame &&
                         Cursor.lockState == CursorLockMode.Locked);
                    SpectateNextPressedThisFrame =
                        keyboard.rightArrowKey.wasPressedThisFrame ||
                        (mouse != null && mouse.rightButton.wasPressedThisFrame &&
                         Cursor.lockState == CursorLockMode.Locked);
                    MatchDebugPressedThisFrame =
                        keyboard.f8Key.wasPressedThisFrame;
                    SpikeKeyHeld = Held(keyboard, BindableAction.SlotSpike);
                    SpikeKeyPressedThisFrame = Pressed(keyboard, BindableAction.SlotSpike);
                    if (SpikeKeyPressedThisFrame) _spikeSlotQueued = true;
                    DropSpikePressedThisFrame = Pressed(keyboard, BindableAction.DropSpike);
                    InteractKeyHeld = !KeyBindings.IsBound(Key.F) && keyboard.fKey.isPressed;
                    PreviousWeaponPressedThisFrame =
                        Pressed(keyboard, BindableAction.PreviousWeapon);
                    if (PreviousWeaponPressedThisFrame)
                        _previousWeaponQueued = true;
                    WeaponSwitchPressedThisFrame =
                        Pressed(keyboard, BindableAction.SlotPrimary) ||
                        Pressed(keyboard, BindableAction.SlotSidearm) ||
                        Pressed(keyboard, BindableAction.SlotKnife) ||
                        Pressed(keyboard, BindableAction.CycleSidearm) ||
                        PreviousWeaponPressedThisFrame;
                    for (int digit = 1; digit <= 9; digit++)
                    {
                        Key key = (Key)((int)Key.Digit1 + digit - 1);
                        if (keyboard[key].wasPressedThisFrame)
                            MatchShortcutThisFrame = digit.ToString();
                    }
                }
            }

            if (GameState.IsPaused || GameState.ControlsLocked)
            {
                MoveAxes = Vector2.zero;
                MouseDelta = Vector2.zero;
                CrouchHeld = false;
                WalkHeld = false;
                InteractHeld = false;
                FireHeld = false;
                AimHeld = false;
                ClearQueues();
                return;
            }

            if (keyboard != null)
            {
                if (EventPathActive)
                {
                    // Event path owns axes/crouch/walk/jump; these
                    // properties are a peek for non-tick readers only.
                    MoveAxes = new Vector2(
                        (_tracker.IsHeld(MovementKey.Right) ? 1f : 0f)
                        - (_tracker.IsHeld(MovementKey.Left) ? 1f : 0f),
                        (_tracker.IsHeld(MovementKey.Forward) ? 1f : 0f)
                        - (_tracker.IsHeld(MovementKey.Back) ? 1f : 0f));
                    CrouchHeld = _tracker.IsHeld(MovementKey.Crouch);
                    WalkHeld = _tracker.IsHeld(MovementKey.Walk);
                    JumpHeld = _tracker.IsHeld(MovementKey.Jump);
                }
                else
                {
                float x = 0f;
                float y = 0f;
                if (Held(keyboard, BindableAction.Left)) x -= 1f;
                if (Held(keyboard, BindableAction.Right)) x += 1f;
                if (Held(keyboard, BindableAction.Back)) y -= 1f;
                if (Held(keyboard, BindableAction.Forward)) y += 1f;
                MoveAxes = new Vector2(x, y);

                // The unbound twin modifier still works at the default, so
                // stage 1-3 muscle memory (either Ctrl/Shift) is kept. Only
                // while it is truly unbound: a right Ctrl bound to jump must
                // jump, not jump and crouch at once.
                CrouchHeld = Held(keyboard, BindableAction.Crouch) ||
                    (KeyBindings.For(BindableAction.Crouch) == Key.LeftCtrl &&
                     !KeyBindings.IsBound(Key.RightCtrl) &&
                     keyboard.rightCtrlKey.isPressed);
                WalkHeld = Held(keyboard, BindableAction.Walk) ||
                    (KeyBindings.For(BindableAction.Walk) == Key.LeftShift &&
                     !KeyBindings.IsBound(Key.RightShift) &&
                     keyboard.rightShiftKey.isPressed);
                JumpHeld = Held(keyboard, BindableAction.Jump);
                if (Pressed(keyboard, BindableAction.Jump))
                    _jumpQueuedUntil = Time.time + JumpBufferSeconds;
                } // poll fallback only; event path recorded above
                if (Pressed(keyboard, BindableAction.Reload))
                    _reloadQueued = true;
                if (Pressed(keyboard, BindableAction.Inspect))
                    _inspectQueued = true;
                InteractHeld = !KeyBindings.IsBound(Key.F) && keyboard.fKey.isPressed;
                if (!KeyBindings.IsBound(Key.F) && keyboard.fKey.wasPressedThisFrame)
                    _interactQueued = true;

                // Last key wins if two slots are tapped in one frame.
                if (Pressed(keyboard, BindableAction.SlotPrimary)) _queuedSlot = 0;
                if (Pressed(keyboard, BindableAction.SlotSidearm)) _queuedSlot = 1;
                if (Pressed(keyboard, BindableAction.SlotKnife)) _queuedSlot = 2;
                if (Pressed(keyboard, BindableAction.CyclePrimary))
                    _cyclePrimaryQueued = true;
                if (Pressed(keyboard, BindableAction.CycleSidearm))
                    _cycleSidearmQueued = true;

                // Free practice. Queued here, consumed (or dropped) by the
                // mode manager, so these keys do nothing in other modes.
                if (Pressed(keyboard, BindableAction.PlaceTarget))
                    _trainingCommands |= (int)TrainingCommand.PlaceTarget;
                if (Pressed(keyboard, BindableAction.RemoveLastTarget))
                    _trainingCommands |= (int)TrainingCommand.RemoveLastTarget;
                if (Pressed(keyboard, BindableAction.ClearTargets))
                    _trainingCommands |= (int)TrainingCommand.ClearTargets;
                if (Pressed(keyboard, BindableAction.DistanceDown))
                    _trainingCommands |= (int)TrainingCommand.DistanceDown;
                if (Pressed(keyboard, BindableAction.DistanceUp))
                    _trainingCommands |= (int)TrainingCommand.DistanceUp;
                if (Pressed(keyboard, BindableAction.SizeDown))
                    _trainingCommands |= (int)TrainingCommand.SizeDown;
                if (Pressed(keyboard, BindableAction.SizeUp))
                    _trainingCommands |= (int)TrainingCommand.SizeUp;
                if (Pressed(keyboard, BindableAction.SpeedDown))
                    _trainingCommands |= (int)TrainingCommand.SpeedDown;
                if (Pressed(keyboard, BindableAction.SpeedUp))
                    _trainingCommands |= (int)TrainingCommand.SpeedUp;
            }
            else
            {
                MoveAxes = Vector2.zero;
                CrouchHeld = false;
                WalkHeld = false;
                InteractHeld = false;
            }

            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                MouseDelta = mouse.delta.ReadValue();

                // The bound buttons, read only here, cursor locked in play:
                // menus click through the EventSystem whatever is bound, so
                // no binding can lock the player out of the settings. Fire
                // and aim can never be the same button (MouseBindings swaps).
                ButtonControl fire = MouseBindings.Control(mouse, MouseBindings.Fire);
                ButtonControl aim = MouseBindings.Control(mouse, MouseBindings.Aim);
                FireHeld = fire != null && fire.isPressed;
                AimHeld = aim != null && aim.isPressed;

                if (fire != null && fire.wasPressedThisFrame)
                {
                    _firePresses = Mathf.Min(4, _firePresses + 1);
                    _firePressesUntil = Time.time + PressBufferSeconds;
                }
                if (aim != null && aim.wasPressedThisFrame)
                {
                    _aimPresses = Mathf.Min(4, _aimPresses + 1);
                    _aimPressesUntil = Time.time + PressBufferSeconds;
                }

                // Wheel, per notch, never merged (spec F): a frame
                // reporting 5 notches is 5 steps - or, with
                // WheelJumpEnabled, 5 separate jump presses queued for
                // 5 landings and no slot cycling. A notch is 120 units
                // on Windows; WheelUnitsPerNotch tunes other drivers.
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    float units = _feelConfig != null
                        ? Mathf.Max(1f, _feelConfig.WheelUnitsPerNotch) : 120f;
                    int notches = Mathf.Max(1,
                        Mathf.RoundToInt(Mathf.Abs(scroll) / units));
                    if (_feelConfig != null && _feelConfig.WheelJumpEnabled)
                    {
                        for (int n = 0; n < notches; n++)
                            _jumpPresses.Push(new TimestampedInputEvent
                            {
                                Time = Time.time, Key = MovementKey.Jump,
                                Down = true, FromWheel = true
                            });
                    }
                    else
                    {
                        _scrollSteps += scroll > 0f ? -notches : notches;
                    }
                }
            }
            else
            {
                MouseDelta = Vector2.zero;
                FireHeld = false;
                AimHeld = false;
            }
        }

        /// <summary>A panel that Esc closes first (match buy / debug)
        /// eats the press, so the HUD's pause handling later in the
        /// same frame does not also pause the game behind it.</summary>
        public void ConsumePausePress()
        {
            PausePressedThisFrame = false;
        }

        private static bool Held(Keyboard keyboard, BindableAction action)
        {
            return keyboard[KeyBindings.For(action)].isPressed;
        }

        private static bool Pressed(Keyboard keyboard, BindableAction action)
        {
            return keyboard[KeyBindings.For(action)].wasPressedThisFrame;
        }

        private void ClearQueues()
        {
            _events.Clear();
            _jumpPresses.Clear();
            _tracker.Clear();
            JumpHeld = false;
            _jumpQueuedUntil = -1f;
            _reloadQueued = false;
            _inspectQueued = false;
            _interactQueued = false;
            _firePresses = 0;
            _aimPresses = 0;
            _queuedSlot = -1;
            _spikeSlotQueued = false;
            _previousWeaponQueued = false;
            _cyclePrimaryQueued = false;
            _cycleSidearmQueued = false;
            _scrollSteps = 0;
            _trainingCommands = 0;
        }

        /// <summary>Consumes a buffered jump press. Buffering only forgives a
        /// slightly early press; the motor's landing lockout still prevents
        /// bunny hopping.</summary>
        public bool TryConsumeJump()
        {
            if (Time.time > _jumpQueuedUntil)
                return false;
            _jumpQueuedUntil = -1f;
            return true;
        }

        public void ClearJump()
        {
            _jumpQueuedUntil = -1f;
        }

        /// <summary>One latched interact press, consumed by the movement
        /// tick whatever happens, so a tap at 240 fps is never lost and
        /// one press never fires on two ticks.</summary>
        public bool TryConsumeInteract()
        {
            if (!_interactQueued)
                return false;
            _interactQueued = false;
            return true;
        }

        public bool TryConsumeReload()
        {
            if (!_reloadQueued)
                return false;
            _reloadQueued = false;
            return true;
        }

        /// <summary>One inspect press. Consumed every tick by the weapon
        /// controller whatever is in hand, so a tap during an equip or a
        /// reload cannot inspect a later weapon by itself.</summary>
        public bool TryConsumeInspect()
        {
            if (!_inspectQueued)
                return false;
            _inspectQueued = false;
            return true;
        }

        /// <summary>A fresh fire-button press is waiting. Peeked, not consumed, so a
        /// semi-automatic shot clicked a few milliseconds early still fires
        /// when the weapon is ready, within the buffer window.</summary>
        public bool HasFirePress
        {
            get
            {
                if (_firePresses > 0 && Time.time > _firePressesUntil)
                    _firePresses = 0;
                return _firePresses > 0;
            }
        }

        public void ConsumeFirePress()
        {
            if (_firePresses > 0)
                _firePresses--;
        }

        /// <summary>One press of the bound aim button: click-to-aim toggle
        /// or knife heavy attack. The name is the stage 2 one, from when the
        /// button was always the right one; the weapon controller's call
        /// site and its click / hold logic are unchanged. Consumed every
        /// tick by the weapon controller so a click made with a rifle out
        /// can never aim after a switch.</summary>
        public bool TryConsumeRightPress()
        {
            if (_aimPresses > 0 && Time.time > _aimPressesUntil)
                _aimPresses = 0;
            if (_aimPresses <= 0)
                return false;
            _aimPresses--;
            return true;
        }

        /// <summary>Queued slot key (0/1/2), or -1.</summary>
        public int ConsumeSlot()
        {
            int slot = _queuedSlot;
            _queuedSlot = -1;
            return slot;
        }

        /// <summary>One queued slot-4 press. Consumed by the
        /// inventory owner every tick, whatever it decides, so a tap
        /// under a panel (queues cleared) or before the device is
        /// carried can never equip it later by itself.</summary>
        public bool TryConsumeSpikeSlotPress()
        {
            if (!_spikeSlotQueued)
                return false;
            _spikeSlotQueued = false;
            return true;
        }

        /// <summary>One queued previous-weapon (Q) press, same
        /// consume-once contract as the slot-4 press.</summary>
        public bool TryConsumePreviousWeapon()
        {
            if (!_previousWeaponQueued)
                return false;
            _previousWeaponQueued = false;
            return true;
        }

        /// <summary>Drop buffered fire/aim presses. Leaving the
        /// device slot calls this: clicks made while holding fire to
        /// plant (or tapping with the device out) must not fire the
        /// gun the moment it comes back up.</summary>
        public void ClearFireIntent()
        {
            _firePresses = 0;
            _aimPresses = 0;
        }

        public bool TryConsumeCyclePrimary()
        {
            if (!_cyclePrimaryQueued)
                return false;
            _cyclePrimaryQueued = false;
            return true;
        }

        public bool TryConsumeCycleSidearm()
        {
            if (!_cycleSidearmQueued)
                return false;
            _cycleSidearmQueued = false;
            return true;
        }

        /// <summary>Net wheel steps since the last tick (+ next slot, - previous).</summary>
        public int ConsumeScrollSteps()
        {
            int steps = _scrollSteps;
            _scrollSteps = 0;
            return steps;
        }

        public bool TryConsumeCommand(TrainingCommand command)
        {
            int bit = (int)command;
            if ((_trainingCommands & bit) == 0)
                return false;
            _trainingCommands &= ~bit;
            return true;
        }

        /// <summary>Dropped every tick outside free practice, so a place key
        /// tapped in the range cannot place a target the moment free
        /// practice opens.</summary>
        public void ClearTrainingCommands()
        {
            _trainingCommands = 0;
        }
    }
}
