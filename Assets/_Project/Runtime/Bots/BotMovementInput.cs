using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// What a behaviour wants this tick, and nothing more: a place to
    /// go (or no place), how close counts as there, and the same held
    /// keys a player has. It carries no velocity and no position a
    /// behaviour could impose - BotPathPlanner turns the goal into a
    /// steering point, BotSteering turns that into a wish direction,
    /// and the shared KinematicMotor decides what actually happens.
    /// </summary>
    public struct BotMoveOrder
    {
        public bool HasGoal;
        public Vector3 Goal;
        /// <summary>Metres from the goal that count as arrived.</summary>
        public float StopDistance;
        /// <summary>Arrive and plant (peek, strafe lane, a directed
        /// point) rather than run through at speed (a waypoint leg, a
        /// rush that only has to get inside its stop distance).</summary>
        public bool ExactStop;
        public bool Walk;
        public bool Crouch;
        /// <summary>No goal, but stop the disciplined way: reverse
        /// input on the counter-strafe table instead of letting go.</summary>
        public bool CounterStrafeStop;

        public static BotMoveOrder Stop(bool counterStrafe)
        {
            return new BotMoveOrder { CounterStrafeStop = counterStrafe };
        }

        public static BotMoveOrder To(Vector3 goal, float stopDistance,
            bool exactStop)
        {
            return new BotMoveOrder
            {
                HasGoal = true,
                Goal = goal,
                StopDistance = Mathf.Max(0f, stopDistance),
                ExactStop = exactStop
            };
        }
    }

    /// <summary>
    /// One bot's IMovementInput: the same snapshot the player feeds
    /// the same KinematicMotor, written by the agent once a tick from
    /// the planner's steering point. A class, never a struct, so the
    /// interface call cannot box; discrete presses latch and are
    /// consumed by Sample(), exactly as the core contract states.
    /// </summary>
    public sealed class BotMovementInput : IMovementInput
    {
        private MovementInputSnapshot _held;
        private bool _jumpLatched;
        private bool _interactLatched;

        public void Set(MovementInputSnapshot held)
        {
            _held = held;
        }

        public void Clear()
        {
            _held = new MovementInputSnapshot();
            _jumpLatched = false;
            _interactLatched = false;
        }

        public void PressJump() { _jumpLatched = true; }
        public void PressInteract() { _interactLatched = true; }

        public MovementInputSnapshot Sample()
        {
            MovementInputSnapshot snapshot = _held;
            snapshot.JumpPressed = _jumpLatched || _held.JumpPressed;
            snapshot.InteractPressed = _interactLatched || _held.InteractPressed;
            _jumpLatched = false;
            _interactLatched = false;
            _held.JumpPressed = false;
            _held.InteractPressed = false;
            return snapshot;
        }
    }

    /// <summary>
    /// Steering point to wish direction, pure and allocation-free.
    /// This is the whole of a bot's "control": it never touches a
    /// velocity, it asks the motor for a direction and, through the
    /// wish magnitude, a target speed no higher than the stance cap
    /// the motor would apply anyway.
    ///
    /// Exact stops use the motor's own deceleration tables backwards:
    /// the target speed at this distance is the speed whose
    /// release-and-walk stopping distance is exactly the distance
    /// left, so a peek bot brakes on the same curve a player who
    /// lets go of the key and holds walk brakes on, and lands on the
    /// point instead of orbiting it. Counter-strafe stops are reverse
    /// input, which the motor reads on the counter table.
    /// </summary>
    public static class BotSteering
    {
        /// <summary>Inside this of an exact goal, arrived. One tick at
        /// run speed is about 4 cm, so a tighter radius would be
        /// stepped over and hunted for.</summary>
        public const float ArriveMetres = 0.04f;
        /// <summary>Under this a counter-strafe lets go: reverse input
        /// held to zero would start accelerating the other way inside
        /// the tick it crosses, which is a player error, not a plan.</summary>
        public const float CounterStrafeReleaseSpeed = 0.3f;

        /// <summary>Metres to a full stop from this speed ratio on one
        /// of the motor's tables: the band integrals of
        /// MovementLogic.DecelerateRatio, (a^2 - b^2) / 2rate a band.</summary>
        public static float StoppingDistance(float ratio,
            DecelerationMode mode, float runSpeed, MovementConfig config)
        {
            if (ratio <= 0f || runSpeed <= 0f || config == null)
                return 0f;
            float high, mid, low;
            MovementLogic.Rates(mode, config, out high, out mid, out low);
            float highEdge = config.DecelerationBandHighRatio;
            float lowEdge = config.DecelerationBandLowRatio;
            float ratioSeconds = 0f;
            if (ratio > highEdge)
            {
                ratioSeconds += (ratio * ratio - highEdge * highEdge) /
                    (2f * Mathf.Max(0.0001f, high));
                ratio = highEdge;
            }
            if (ratio > lowEdge)
            {
                ratioSeconds += (ratio * ratio - lowEdge * lowEdge) /
                    (2f * Mathf.Max(0.0001f, mid));
                ratio = lowEdge;
            }
            ratioSeconds += ratio * ratio / (2f * Mathf.Max(0.0001f, low));
            return ratioSeconds * runSpeed;
        }

        /// <summary>The speed whose release-and-walk stopping distance
        /// is this many metres, by bisection on the ratio. Twelve
        /// iterations of plain arithmetic; fifty bots a tick is still
        /// nothing, and there is no table to fall out of step with the
        /// config.</summary>
        public static float SpeedForStoppingDistance(float metres,
            float runSpeed, MovementConfig config)
        {
            if (metres <= 0f || runSpeed <= 0f || config == null)
                return 0f;
            float lo = 0f;
            float hi = 1f;
            for (int i = 0; i < 12; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (StoppingDistance(mid, DecelerationMode.ReleaseWalk,
                        runSpeed, config) < metres)
                    lo = mid;
                else
                    hi = mid;
            }
            return lo * runSpeed;
        }

        /// <summary>Wish direction (world XZ, magnitude the fraction of
        /// the stance cap being asked for) toward a steering point.
        /// Zero and arrived=true inside the stop distance.</summary>
        public static Vector3 WishFor(Vector3 position, Vector3 target,
            float stopDistance, bool exactStop, float capSpeed,
            float runSpeed, MovementConfig config, out bool arrived)
        {
            Vector3 to = target - position;
            to.y = 0f;
            float distance = to.magnitude;
            float remaining = distance - Mathf.Max(0f, stopDistance);
            arrived = remaining <= (exactStop ? ArriveMetres : 0f) ||
                distance < 0.0001f;
            if (arrived)
                return Vector3.zero;
            Vector3 direction = to / distance;
            if (!exactStop || capSpeed <= 0f)
                return direction;
            float wanted = SpeedForStoppingDistance(remaining, runSpeed,
                config);
            return direction * Mathf.Clamp(wanted / capSpeed, 0.05f, 1f);
        }

        /// <summary>No goal: reverse input against the measured velocity
        /// for a counter-strafe, or nothing at all for a release.</summary>
        public static Vector3 StopWish(Vector3 horizontalVelocity,
            bool counterStrafe)
        {
            horizontalVelocity.y = 0f;
            float speed = horizontalVelocity.magnitude;
            if (!counterStrafe || speed < CounterStrafeReleaseSpeed)
                return Vector3.zero;
            return -horizontalVelocity / speed;
        }
    }
}
