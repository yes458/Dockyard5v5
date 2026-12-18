using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The player as an IMovementInput (spec F 2026-12-17): timestamped
    /// Input System events resolved at the tick's own time through
    /// InputSampler.SampleMovementAt - SOCD, one-tick tap guarantee and
    /// the per-notch jump queue all live there - plus the look yaw
    /// PlayerMotor sampled from history for this tick. Bots feed the
    /// same snapshot shape from their planner, which is why the same
    /// commands produce the same trajectory.
    /// </summary>
    public sealed class PlayerMovementInput : ITimedMovementInput
    {
        private InputSampler _sampler;
        private float _yawDegrees;
        private float _pitchDegrees;

        public PlayerMovementInput(InputSampler sampler)
        {
            _sampler = sampler;
        }

        public InputSampler Sampler { get { return _sampler; } }

        /// <summary>Rewire after construction (see 2026-12-16 review:
        /// Configure may legally arrive after the motor exists).</summary>
        public void SetSampler(InputSampler sampler)
        {
            _sampler = sampler;
        }

        /// <summary>Called by PlayerMotor before each tick with the look
        /// at that tick's time, from the ~100 ms history ring.</summary>
        public void SetView(float yawDegrees, float pitchDegrees)
        {
            _yawDegrees = yawDegrees;
            _pitchDegrees = pitchDegrees;
        }

        public MovementInputSnapshot Sample()
        {
            return SampleAt(Time.time);
        }

        public MovementInputSnapshot SampleAt(double tickTime)
        {
            if (_sampler == null)
                return new MovementInputSnapshot();
            Vector2 axes;
            bool walk, crouch, jumpHeld;
            int jumpPressCount;
            double jumpPressTime, jumpPressTimeLast;
            _sampler.SampleMovementAt(tickTime, out axes, out walk,
                out crouch, out jumpHeld, out jumpPressCount,
                out jumpPressTime, out jumpPressTimeLast);
            return new MovementInputSnapshot
            {
                MoveAxis = axes,
                WishDirection = Vector3.zero, // axis + yaw path
                FacingYawDegrees = _yawDegrees,
                LookPitchDegrees = _pitchDegrees,
                ClimbAxis = axes.y, // W climbs, S descends
                Walk = walk,
                Crouch = crouch,
                JumpPressed = jumpPressCount > 0,
                JumpHeld = jumpHeld,
                JumpPressCount = jumpPressCount,
                JumpPressTime = jumpPressTime,
                JumpPressTimeLast = jumpPressTimeLast,
                InteractPressed = _sampler.TryConsumeInteract(),
                InteractHeld = _sampler.InteractHeld
            };
        }
    }
}
