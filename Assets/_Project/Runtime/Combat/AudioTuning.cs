using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The 3D half of the audio, as plain numbers. Only sounds that have a
    /// place in the world are spatialised - a bot's rifle, a bullet hitting
    /// a wall - because direction and distance are the whole point of
    /// those. Everything the player does or is told (own gun,
    /// reload, equip, hitmarker, countdown) stays 2D in
    /// <see cref="EffectsPool"/>: panning your own rifle would only make it
    /// less clear, and a hitmarker is a message, not an object.
    ///
    /// Rolloff is Unity's logarithmic curve, gain = minDistance / distance
    /// between the two distances and flat inside minDistance, so the minimum
    /// distances below are chosen for how loud a sound still is across an
    /// arena, not for how close you can stand to it. Doppler is off
    /// everywhere: nothing here moves fast enough to want it, and a strafing
    /// bot pitch-bending its own shots would just sound broken.
    /// Kept free of scene objects so validation can assert the table.
    /// </summary>
    public static class SpatialAudio
    {
        // A bot fires from at most 70 m and the duel spawns are ~29 m apart,
        // so 8 m keeps a far bot plainly audible (about a quarter volume at
        // the duel spawn, a half at 16 m) without the close shots clipping.
        // The old 2D code used 9/distance capped at 0.7, which this lands
        // close to; the gain now comes with a direction attached.
        public const float BotShotMinDistance = 8f;
        public const float BotShotMaxDistance = 80f;
        public const float BotShotVolume = 0.85f;

        // Bot footsteps were deliberately absent here until stage 5D
        // made the decision this comment asked for: raycast occlusion
        // with muffling (AudioBus5), a 20 m linear gate equal to the
        // bot-hearing radius, running and audible landings only. The
        // training peek bot still has none - only match bots, through
        // the tactical motor event, make steps.

        // Wall impacts sit under the gun that made them. Their job is to say
        // where the spray is landing when you are not looking straight at it.
        public const float ImpactMinDistance = 3f;
        public const float ImpactMaxDistance = 50f;
        public const float ImpactVolume = 0.5f;

        /// <summary>Unity's logarithmic rolloff, spelled out so a test can
        /// check "still audible at the duel spawn" without a scene.</summary>
        public static float LogarithmicGain(float distance, float minDistance, float maxDistance)
        {
            if (distance <= minDistance)
                return 1f;
            if (distance >= maxDistance)
                return minDistance / maxDistance;
            return minDistance / distance;
        }
    }

    /// <summary>
    /// When a footstep happens: distance actually covered, not a timer, so
    /// a knife run steps faster than an Operator run, strafing into a wall
    /// steps not at all, and no stance needs its own interval. The caller
    /// owns the accumulator and decides audibility (the player is silent
    /// walking, crouching and airborne); this only does the arithmetic, so
    /// validation can drive it with plain floats.
    /// </summary>
    public static class FootstepLogic
    {
        /// <summary>Metres between steps. At rifle run speed (5.4 m/s) that
        /// is a step about every 0.41 s.</summary>
        public const float PlayerStrideMetres = 2.2f;
        /// <summary>A single 128 Hz tick never moves the player this far, so
        /// a bigger jump is a teleport (mode spawn) and must not land as a
        /// footstep in the new place.</summary>
        public const float TeleportMetres = 1f;

        /// <summary>
        /// Add one tick of movement. Returns true when a step should play.
        /// Inaudible movement (walk, crouch, air) clears the accumulator
        /// instead of banking it, so letting go of Shift does not fire a
        /// step the instant you start running - but it is primed to half a
        /// stride, so the first running step is not a full stride late.
        /// </summary>
        public static bool Advance(ref float accumulated, float movedMetres,
            bool audible, float strideMetres)
        {
            if (strideMetres <= 0f)
                return false;
            if (!audible || movedMetres > TeleportMetres)
            {
                accumulated = strideMetres * 0.5f;
                return false;
            }
            if (movedMetres <= 0f)
                return false;
            accumulated += movedMetres;
            if (accumulated < strideMetres)
                return false;
            // One step per tick at most; the remainder keeps the phase.
            accumulated = Mathf.Min(accumulated - strideMetres, strideMetres * 0.5f);
            return true;
        }

        /// <summary>The player's stance rule in one place: running on the
        /// ground is the only thing that makes noise. Walking (the quiet
        /// stance) and crouching are silent, and so is the air.</summary>
        public static bool PlayerAudible(bool grounded, bool crouching, bool walkHeld)
        {
            return grounded && !crouching && !walkHeld;
        }
    }
}
