using System.Collections.Generic;
using FpsTraining.Loadout;
using UnityEngine;

namespace FpsTraining
{
    // Own file, class name = file name (scene/asset-serialised
    // ScriptableObject; see TacticalNode.cs for the measured failure).
    /// <summary>One editable team tactic. Steps reference DockyardLayout
    /// node ids; Editor/TacticalCatalogBuilder validates that every id
    /// exists and, when a MapAnalysisData exists, that consecutive steps
    /// are NavMesh-reachable. Weights and timings are design estimates
    /// for this project's bots, not measurements of any real game.</summary>
    [CreateAssetMenu(menuName = "FpsTraining/Tactic Plan", fileName = "TacticPlan")]
    public sealed class TacticPlan : ScriptableObject
    {
        public string Id = "";
        public string DisplayName = "";
        public MatchSide Side = MatchSide.Attack;
        public TacticalSite Site = TacticalSite.None;
        public TacticPhase Phase = TacticPhase.Round;
        public TacticCategory Category = TacticCategory.Default;
        public TacticalEconomyMask AllowedEconomies = TacticalEconomyMask.Any;
        [Tooltip("Selector base weight before context modifiers. Estimate.")]
        public float BaseWeight = 1f;
        [Tooltip("Fewest living bots this plan still makes sense with.")]
        public int MinPlayers = 3;
        public int MaxPlayers = 5;
        [Range(0f, 1f)]
        [Tooltip("How aggressive the plan is; matched against team personality and score.")]
        public float Aggression = 0.5f;
        [Range(0f, 1f)]
        [Tooltip("How much patience the plan asks for (slow defaults, lurks).")]
        public float Patience = 0.5f;
        [Range(0f, 1f)]
        public float Risk = 0.5f;
        [Tooltip("Seconds from round live the main execute is aimed at. -1 = reactive plan.")]
        public float ExecuteAtSeconds = -1f;
        public List<TacticalRoleSlot> Roles = new List<TacticalRoleSlot>();
        public List<TacticalContingencyRule> Contingencies =
            new List<TacticalContingencyRule>();
        [TextArea(2, 5)]
        public string Notes = "";

        public TacticalRoleSlot Slot(int slotIndex)
        {
            for (int i = 0; i < Roles.Count; i++)
                if (Roles[i].SlotIndex == slotIndex) return Roles[i];
            return null;
        }
    }
}
