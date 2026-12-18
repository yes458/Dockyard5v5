using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Movement-feel patch (2026-12-17, spec F): the pure-logic half.
    /// Timestamped input events, SOCD, the one-tick tap guarantee, the
    /// jump-buffer queue, the 128 Hz accumulator, look history, ground
    /// hysteresis, the input recorder / anomaly detector / scripted
    /// replay. No Physics, no Transform, no allocation after construction:
    /// every buffer is a preallocated ring, so EditMode can drive ten
    /// thousand ticks and measure managed allocation, and the same code
    /// runs in the shipped sampler / motor. Diagnosis numbers and the
    /// honest limits of the cloud mirror are in
    /// Tools/movement-diagnosis-2026-12-17.md.
    ///
    /// Time base: game seconds (Time.time scale) as double. Input System
    /// callbacks carry their own clock; InputSampler converts once at the
    /// edge, everything downstream speaks game time. A press exactly on a
    /// tick boundary belongs to that tick (downTime &lt;= tickTime).
    /// </summary>
    public enum MovementKey
    {
        Forward = 0,
        Back = 1,
        Left = 2,
        Right = 3,
        Jump = 4,
        Crouch = 5,
        Walk = 6
    }

    /// <summary>Opposite keys held together. Neutral (default): the axis
    /// reads 0. LastInputWins: the most recent press wins while both are
    /// held; releasing it resumes the other key if still held.</summary>
    public enum SocdMode
    {
        Neutral = 0,
        LastInputWins = 1
    }

    /// <summary>One timestamped edge from the Input System callback (or a
    /// scripted replay). Wheel notches arrive as Jump presses with
    /// FromWheel set, one event per notch, never merged.</summary>
    public struct TimestampedInputEvent
    {
        public double Time;
        public MovementKey Key;
        public bool Down;
        public bool FromWheel;
    }

    /// <summary>Fixed ring of timestamped events. Overflow drops the
    /// OLDEST event and counts it: a stalled frame must never grow memory
    /// or replay a minute of stale keys, and the drop is diagnosable.</summary>
    public sealed class InputEventQueue
    {
        private readonly TimestampedInputEvent[] _ring;
        private int _head;
        private int _count;

        public InputEventQueue(int capacity)
        {
            _ring = new TimestampedInputEvent[Mathf.Max(8, capacity)];
        }

        public int Count { get { return _count; } }
        public long DroppedOverflow { get; private set; }

        public void Push(TimestampedInputEvent e)
        {
            if (_count == _ring.Length)
            {
                _head = (_head + 1) % _ring.Length;
                _count--;
                DroppedOverflow++;
            }
            _ring[(_head + _count) % _ring.Length] = e;
            _count++;
        }

        public bool TryPeek(out TimestampedInputEvent e)
        {
            if (_count == 0) { e = new TimestampedInputEvent(); return false; }
            e = _ring[_head];
            return true;
        }

        public bool TryPop(out TimestampedInputEvent e)
        {
            if (!TryPeek(out e)) return false;
            _head = (_head + 1) % _ring.Length;
            _count--;
            return true;
        }

        public void Clear() { _head = 0; _count = 0; }
    }

    /// <summary>
    /// Held-state tracker fed by timestamped edges, sampled per tick.
    ///
    /// Tap guarantee: a press released before any tick observed it stays
    /// pending and the next tick reads it as held for exactly that one
    /// tick. A 10 ms tap at 60 fps therefore always moves / counter-
    /// strafes for one 128 Hz tick instead of vanishing between the
    /// frame sample and the tick (the old poll path lost 93/128 phases
    /// of that case in the diagnosis mirror). A reverse tap is just a
    /// tap on the opposite key, so it triggers the counter-strafe table
    /// the same way. Re-pressing a key that is already down is ignored
    /// (no double edge); releasing a key that is up is ignored.
    /// </summary>
    public sealed class AxisStateTracker
    {
        private const int KeyCount = 7;
        private readonly bool[] _held = new bool[KeyCount];
        private readonly int[] _downCount = new int[KeyCount]; // twin modifiers
        private readonly bool[] _pendingTap = new bool[KeyCount];
        private readonly bool[] _observedThisPress = new bool[KeyCount];
        private readonly double[] _pressTime = new double[KeyCount];
        private long _pressSequence;
        private readonly long[] _pressOrder = new long[KeyCount];

        public SocdMode Socd = SocdMode.Neutral;

        public void Apply(TimestampedInputEvent e)
        {
            int k = (int)e.Key;
            if (k < 0 || k >= KeyCount) return;
            if (e.Down)
            {
                _downCount[k]++;
                if (_held[k]) return;
                _held[k] = true;
                _observedThisPress[k] = false;
                _pressTime[k] = e.Time;
                _pressOrder[k] = ++_pressSequence;
            }
            else
            {
                if (_downCount[k] > 0) _downCount[k]--;
                if (!_held[k] || _downCount[k] > 0) return;
                _held[k] = false;
                if (!_observedThisPress[k])
                    _pendingTap[k] = true; // guarantee one tick
            }
        }

        /// <summary>Is the key down for this tick, consuming a pending
        /// guaranteed tap. Call once per key per tick.</summary>
        public bool SampleKey(MovementKey key)
        {
            int k = (int)key;
            if (_held[k])
            {
                _observedThisPress[k] = true;
                return true;
            }
            if (_pendingTap[k])
            {
                _pendingTap[k] = false;
                return true;
            }
            return false;
        }

        /// <summary>Held right now, without consuming a tap (HUD / peek).</summary>
        public bool IsHeld(MovementKey key) { return _held[(int)key]; }

        private int ResolvePair(bool negative, bool positive,
            MovementKey negativeKey, MovementKey positiveKey)
        {
            if (negative && positive)
            {
                if (Socd == SocdMode.LastInputWins)
                    return _pressOrder[(int)positiveKey] > _pressOrder[(int)negativeKey]
                        ? 1 : -1;
                return 0; // Neutral
            }
            return positive ? 1 : negative ? -1 : 0;
        }

        /// <summary>One tick of axes. Consumes pending taps on the four
        /// direction keys. Diagonal magnitude is left for ResolveWish to
        /// normalise, exactly as before.</summary>
        public Vector2 SampleAxes()
        {
            bool left = SampleKey(MovementKey.Left);
            bool right = SampleKey(MovementKey.Right);
            bool back = SampleKey(MovementKey.Back);
            bool forward = SampleKey(MovementKey.Forward);
            return new Vector2(
                ResolvePair(left, right, MovementKey.Left, MovementKey.Right),
                ResolvePair(back, forward, MovementKey.Back, MovementKey.Forward));
        }

        public void Clear()
        {
            for (int i = 0; i < KeyCount; i++)
            {
                _held[i] = false;
                _downCount[i] = 0;
                _pendingTap[i] = false;
                _observedThisPress[i] = false;
            }
        }
    }

    /// <summary>
    /// Jump presses as a queue of expiry times, not the old single slot:
    /// two presses (or three wheel notches) inside the buffer window are
    /// three jumps waiting for three landings, never merged or overwritten.
    /// A press expires JumpBufferSeconds after it was pressed; the motor
    /// consumes the earliest live press on the tick it can jump.
    /// </summary>
    public sealed class JumpBufferQueue
    {
        private readonly double[] _expiry;
        private int _head;
        private int _count;

        public JumpBufferQueue(int capacity)
        {
            _expiry = new double[Mathf.Max(4, capacity)];
        }

        public int Count { get { return _count; } }
        public long DroppedOverflow { get; private set; }
        public long Expired { get; private set; }

        public void Push(double pressTime, double bufferSeconds)
        {
            if (_count == _expiry.Length)
            {
                _head = (_head + 1) % _expiry.Length;
                _count--;
                DroppedOverflow++;
            }
            _expiry[(_head + _count) % _expiry.Length] =
                pressTime + Math.Max(0.0, bufferSeconds);
            _count++;
        }

        /// <summary>Drop presses whose window closed before now. A press
        /// expiring exactly at now is still live for this tick.</summary>
        public void Expire(double now)
        {
            while (_count > 0 && _expiry[_head] < now)
            {
                _head = (_head + 1) % _expiry.Length;
                _count--;
                Expired++;
            }
        }

        public bool HasLive(double now)
        {
            Expire(now);
            return _count > 0;
        }

        public bool TryConsume(double now)
        {
            Expire(now);
            if (_count == 0) return false;
            _head = (_head + 1) % _expiry.Length;
            _count--;
            return true;
        }

        public void Clear() { _head = 0; _count = 0; }
    }

    /// <summary>
    /// Self-built 128 Hz accumulator (spec F), replacing reliance on
    /// Unity's FixedUpdate for the player. At most MaxTicksPerFrame ticks
    /// run per rendered frame; time beyond that is dropped AND counted
    /// (a hitch must not spiral, and the diagnosis must see the drop).
    /// Alpha is the leftover fraction, clamped 0..1: presentation lags
    /// the simulation by up to a tick and never extrapolates.
    /// </summary>
    public struct TickAccumulator
    {
        public double TickSeconds;
        public int MaxTicksPerFrame;
        private double _remainder;

        public long DroppedTicks { get; private set; }
        public double DroppedSeconds { get; private set; }

        public static TickAccumulator At128Hz(int maxTicksPerFrame)
        {
            return new TickAccumulator
            {
                TickSeconds = 1.0 / 128.0,
                MaxTicksPerFrame = Mathf.Clamp(maxTicksPerFrame, 1, 16)
            };
        }

        /// <summary>Feed one rendered frame; returns ticks to run now.</summary>
        public int Advance(double frameSeconds)
        {
            if (TickSeconds <= 0.0) TickSeconds = 1.0 / 128.0;
            if (MaxTicksPerFrame <= 0) MaxTicksPerFrame = 4;
            if (frameSeconds < 0.0) frameSeconds = 0.0;
            _remainder += frameSeconds;
            // Epsilon: 240 frames of 1/240 must yield exactly 128 ticks,
            // not 127 from binary rounding at the final boundary.
            int ticks = (int)((_remainder + 1e-9) / TickSeconds);
            if (ticks > MaxTicksPerFrame)
            {
                int dropped = ticks - MaxTicksPerFrame;
                DroppedTicks += dropped;
                DroppedSeconds += dropped * TickSeconds;
                ticks = MaxTicksPerFrame;
                _remainder = 0.0; // dropped time is gone, not deferred
                return ticks;
            }
            _remainder -= ticks * TickSeconds;
            return ticks;
        }

        public float Alpha
        {
            get
            {
                if (TickSeconds <= 0.0) return 1f;
                return Mathf.Clamp01((float)(_remainder / TickSeconds));
            }
        }

        public void Reset() { _remainder = 0.0; }
    }

    /// <summary>
    /// Yaw/pitch history ring (~100 ms at render rate, sized for hitches):
    /// a tick reads the look at ITS OWN time, not whatever the last frame
    /// left behind, so a flick between ticks steers the tick it happened
    /// in. Angle interpolation takes the short way across +-180.
    /// </summary>
    public sealed class LookHistory
    {
        private struct Sample { public double Time; public float Yaw; public float Pitch; }
        private readonly Sample[] _ring;
        private int _head;
        private int _count;

        public LookHistory(int capacity)
        {
            _ring = new Sample[Mathf.Max(8, capacity)];
        }

        public void Push(double time, float yawDegrees, float pitchDegrees)
        {
            if (_count == _ring.Length)
            {
                _head = (_head + 1) % _ring.Length;
                _count--;
            }
            _ring[(_head + _count) % _ring.Length] = new Sample
            {
                Time = time,
                Yaw = yawDegrees,
                Pitch = Mathf.Clamp(pitchDegrees, -89f, 89f)
            };
            _count++;
        }

        private Sample At(int i) { return _ring[(_head + i) % _ring.Length]; }

        public void SampleAt(double time, out float yawDegrees, out float pitchDegrees)
        {
            if (_count == 0) { yawDegrees = 0f; pitchDegrees = 0f; return; }
            if (time <= At(0).Time || _count == 1)
            {
                yawDegrees = At(0).Yaw; pitchDegrees = At(0).Pitch; return;
            }
            for (int i = 1; i < _count; i++)
            {
                Sample b = At(i);
                if (time > b.Time && i < _count - 1) continue;
                Sample a = At(i - 1);
                double span = b.Time - a.Time;
                float t = span > 0.0
                    ? Mathf.Clamp01((float)((time - a.Time) / span)) : 1f;
                yawDegrees = a.Yaw + Mathf.DeltaAngle(a.Yaw, b.Yaw) * t;
                pitchDegrees = Mathf.Lerp(a.Pitch, b.Pitch, t);
                return;
            }
            Sample last = At(_count - 1);
            yawDegrees = last.Yaw; pitchDegrees = last.Pitch;
        }

        public void Clear() { _head = 0; _count = 0; }
    }

    /// <summary>
    /// Ground hysteresis: acquiring ground is immediate (landing), losing
    /// it needs LeaveConfirmTicks consecutive failed probes while the
    /// 0.3 m snap cast keeps looking. A step/ramp seam whose probe
    /// alternates hit/miss therefore never flickers grounded, at the cost
    /// of floating for at most (confirm-1) ticks off a real ledge.
    /// Jumping bypasses this entirely - the motor leaves at once.
    /// </summary>
    public struct GroundHysteresis
    {
        public int LeaveConfirmTicks;
        private int _missRun;

        public int MissRun { get { return _missRun; } }

        /// <summary>Feed one probe result while grounded; returns whether
        /// grounded survives this tick.</summary>
        public bool Observe(bool probeHit)
        {
            if (probeHit) { _missRun = 0; return true; }
            _missRun++;
            int confirm = Mathf.Clamp(LeaveConfirmTicks, 1, 8);
            return _missRun < confirm;
        }

        public void Reset() { _missRun = 0; }
    }

    /// <summary>One recorded tick for diagnosis / replay.</summary>
    public struct MovementTickRecord
    {
        public long Tick;
        public double Time;
        public Vector2 MoveAxis;
        public bool JumpPressed;
        public bool Grounded;
        public Vector3 Position;
        public Vector3 HorizontalVelocity;
        public float Alpha;
    }

    /// <summary>Preallocated tick recorder (ring). Recording is opt-in
    /// (diagnosis / Feel_Test), never on in a match by default.</summary>
    public sealed class InputRecorder
    {
        private readonly MovementTickRecord[] _ring;
        private int _head;
        private int _count;

        public InputRecorder(int capacity)
        {
            _ring = new MovementTickRecord[Mathf.Max(64, capacity)];
        }

        public bool Enabled;
        public int Count { get { return _count; } }

        public void Record(MovementTickRecord record)
        {
            if (!Enabled) return;
            if (_count == _ring.Length)
            {
                _head = (_head + 1) % _ring.Length;
                _count--;
            }
            _ring[(_head + _count) % _ring.Length] = record;
            _count++;
        }

        public MovementTickRecord At(int i)
        {
            return _ring[(_head + i) % _ring.Length];
        }

        public void Clear() { _head = 0; _count = 0; }
    }

    public struct MovementAnomalies
    {
        public int GroundedFlicker;      // grounded toggles inside 8 ticks
        public int SpeedOverHardCap;
        public int VelocityDiscontinuity; // unexplained horizontal jump
        public int AlphaOutOfRange;
        public long FirstFlickerTick;
        public int Total
        {
            get
            {
                return GroundedFlicker + SpeedOverHardCap
                    + VelocityDiscontinuity + AlphaOutOfRange;
            }
        }
    }

    /// <summary>Anomaly detector over recorded ticks: the same checks the
    /// cloud mirror ran, runnable on a real recording on the laptop.</summary>
    public static class MovementAnomalyDetector
    {
        public static MovementAnomalies Analyze(InputRecorder recorder,
            float hardSpeedCap)
        {
            MovementAnomalies result = new MovementAnomalies
            {
                FirstFlickerTick = -1
            };
            if (recorder == null) return result;
            int lastToggle = -100;
            for (int i = 0; i < recorder.Count; i++)
            {
                MovementTickRecord r = recorder.At(i);
                if (r.HorizontalVelocity.magnitude > hardSpeedCap + 0.001f)
                    result.SpeedOverHardCap++;
                if (r.Alpha < 0f || r.Alpha > 1f)
                    result.AlphaOutOfRange++;
                if (i == 0) continue;
                MovementTickRecord prev = recorder.At(i - 1);
                if (r.Grounded != prev.Grounded)
                {
                    if (i - lastToggle <= 8)
                    {
                        result.GroundedFlicker++;
                        if (result.FirstFlickerTick < 0)
                            result.FirstFlickerTick = r.Tick;
                    }
                    lastToggle = i;
                }
                // Horizontal velocity may change by at most the counter-
                // strafe table's fastest band in one tick, plus slack;
                // more is a teleport / penetration pop, not movement.
                float dv = (r.HorizontalVelocity - prev.HorizontalVelocity).magnitude;
                if (dv > 0.65f && r.Grounded == prev.Grounded)
                    result.VelocityDiscontinuity++;
            }
            return result;
        }
    }

    /// <summary>
    /// Scripted replay: feed recorded/scripted snapshots through the pure
    /// ground/air velocity logic and hash the trajectory. Same script,
    /// same hash - the determinism check, and the way a recorded anomaly
    /// is reproduced without physics.
    /// </summary>
    public static class ScriptedReplay
    {
        public static int RunHash(MovementInputSnapshot[] script, int count,
            Vector3 startVelocity, float runSpeed, MovementConfig config,
            out Vector3 endVelocity)
        {
            const float dt = 1f / 128f;
            Vector3 velocity = startVelocity;
            Vector3 position = Vector3.zero;
            bool airborne = false;
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < count; i++)
                {
                    MovementInputSnapshot input = script[i];
                    float magnitude;
                    Vector3 wish = MovementLogic.ResolveWish(input, out magnitude);
                    if (input.JumpPressed && !airborne) airborne = true;
                    if (airborne)
                    {
                        velocity = MovementLogic.AirVelocity(velocity, wish,
                            runSpeed, runSpeed * config.HardSpeedCapMultiplier,
                            dt, config);
                        if (i % 90 == 89) airborne = false; // one jump ~0.7 s
                    }
                    else
                    {
                        DecelerationTier tier; DecelerationMode mode;
                        velocity = MovementLogic.GroundVelocity(velocity, wish,
                            runSpeed * magnitude, runSpeed, input.Walk, dt,
                            config, out tier, out mode);
                    }
                    position += velocity * dt;
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(position.x);
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(position.z);
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(velocity.x);
                }
                endVelocity = velocity;
                return hash;
            }
        }
    }

    /// <summary>
    /// Bot jump-peek gate (spec F): holding bots MAY jump-peek with
    /// the difficulty probability. Wired in b19 from TacticalOrders
    /// MoveBot (arrived hold/peek, grounded, nothing seen, cooldown
    /// roll; walk held through the landing for the silent tier).
    /// </summary>
    public interface IBotJumpPeek
    {
        bool ShouldJumpPeek(float probability, float random01);
    }

    public sealed class BotJumpPeekGate : IBotJumpPeek
    {
        public bool ShouldJumpPeek(float probability, float random01)
        {
            return probability > 0f && random01 < probability;
        }
    }
}
