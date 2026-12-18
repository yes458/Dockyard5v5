using UnityEngine;

namespace FpsTraining
{
    // Own file, class name = file name.
    /// <summary>One bot temperament, all 0..1 design estimates. A
    /// personality bends probabilities and plan preference; it never
    /// changes weapon numbers, reaction floors or what a bot may know.</summary>
    [CreateAssetMenu(menuName = "FpsTraining/Bot Personality",
        fileName = "BotPersonality")]
    public sealed class BotPersonality : ScriptableObject
    {
        public string Id = "";
        public string DisplayName = "";
        [Range(0f, 1f)] public float Aggression = 0.5f;
        [Range(0f, 1f)] public float Patience = 0.5f;
        [Tooltip("Lurk/flank preference versus staying with the squad.")]
        [Range(0f, 1f)] public float Independence = 0.5f;
        [Tooltip("How seriously weak contacts are taken (investigate, pre-aim).")]
        [Range(0f, 1f)] public float Alertness = 0.5f;
        [Tooltip("Weapon-saving tendency when a round looks lost.")]
        [Range(0f, 1f)] public float SaveTendency = 0.5f;
        public BotRole PreferredRole = BotRole.Flex;
        [TextArea(2, 4)] public string Notes = "";
    }
}
