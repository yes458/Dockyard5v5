namespace FpsTraining
{
    /// <summary>Global state. Kept deliberately tiny: one scene, one player.</summary>
    public static class GameState
    {
        public static bool IsPaused { get; set; }

        /// <summary>True during a mode/round countdown: time runs and the
        /// scene is visible, but input is sampled as nothing, so nobody can
        /// pre-run a duel round or fire before the clock starts.</summary>
        public static bool ControlsLocked { get; set; }

        /// <summary>Registered by whichever full-screen panel owns the
        /// mouse right now (Dockyard test panel, match buy / debug /
        /// results). HudAndPause's alt-tab click-to-relock asks this one
        /// question instead of knowing every panel by name, so a new
        /// panel cannot be forgotten and have its first click steal the
        /// cursor back. A count, not a bool: panels can hand focus over
        /// in either order without the loser clearing the winner.</summary>
        private static int _uiFocusHolders;
        public static bool UiFocusHeld { get { return _uiFocusHolders > 0; } }
        public static void AcquireUiFocus() { _uiFocusHolders++; }
        public static void ReleaseUiFocus()
        {
            if (_uiFocusHolders > 0) _uiFocusHolders--;
        }
    }

    /// <summary>
    /// The only layers the project relies on. Layer 2 is Unity's built-in
    /// "Ignore Raycast" (the player capsule lives on it). Layer 8 is named
    /// "Viewmodel" by the editor setup and is rendered only by the overlay
    /// viewmodel camera, so guns never clip into walls; shots exclude both.
    /// </summary>
    public static class GameLayers
    {
        public const int IgnoreRaycast = 2;
        public const int Viewmodel = 8;

        /// <summary>Everything a shot or a knife swing can hit.</summary>
        public const int WorldMask = ~((1 << IgnoreRaycast) | (1 << Viewmodel));
    }
}
