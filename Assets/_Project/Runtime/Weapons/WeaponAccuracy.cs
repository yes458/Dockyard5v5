namespace FpsTraining
{
    /// <summary>
    /// The old name, kept as a thin door into <see cref="SpreadModel"/> so
    /// validation and any older call site ask the one model instead of a
    /// second copy of it. The model itself - (base + movement + spray)
    /// times posture, speed-ratio movement error, per-shot spray
    /// array, ADS bases and penalties - is documented and implemented
    /// there; the ticked movement snapshot is MovementErrorState.
    /// </summary>
    public static class WeaponAccuracy
    {
        public static float ComputeSpreadDegrees(WeaponData weapon,
            float horizontalSpeed, bool grounded, bool crouching,
            int shotsInBurst, float aimAmount)
        {
            return SpreadModel.ComputeForSpeed(weapon, horizontalSpeed,
                grounded, crouching, shotsInBurst, aimAmount).Total;
        }
    }
}
