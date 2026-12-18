using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    // Own file, class name = file name (scene-serialised MonoBehaviour).
    /// <summary>Scene-view drawing of one tactic: a coloured polyline
    /// per role slot through its DockyardLayout nodes, in this
    /// transform's space (put it on the map root). Editor/debug only -
    /// Gizmos never run in a build and nothing here feeds a decision.</summary>
    public sealed class TacticalPlanGizmos : MonoBehaviour
    {
        public TacticalCatalog Catalog;
        public string PlanId = "atk_default_A";
        public bool DrawAllPlans;

        private static readonly Color[] SeatColours =
        {
            new Color(1f, 0.35f, 0.3f), new Color(1f, 0.7f, 0.2f),
            new Color(1f, 0.9f, 0.3f), new Color(0.35f, 0.9f, 0.5f),
            new Color(0.35f, 0.65f, 1f)
        };

        private void OnDrawGizmos()
        {
            if (Catalog == null) return;
            if (DrawAllPlans)
            {
                for (int i = 0; i < Catalog.Plans.Count; i++)
                    Draw(Catalog.Plans[i]);
            }
            else Draw(Catalog.PlanById(PlanId));
        }

        private void Draw(TacticPlan plan)
        {
            if (plan == null) return;
            for (int r = 0; r < plan.Roles.Count; r++)
            {
                TacticalRoleSlot slot = plan.Roles[r];
                Gizmos.color = SeatColours[
                    ((slot.SlotIndex % SeatColours.Length) + SeatColours.Length) %
                    SeatColours.Length];
                Vector3 previous = Vector3.zero;
                bool hasPrevious = false;
                for (int s = 0; s < slot.Steps.Count; s++)
                {
                    Vector3 local;
                    if (!TryNode(slot.Steps[s].NodeId, out local)) continue;
                    Vector3 world = transform.TransformPoint(
                        local + Vector3.up * (0.6f + slot.SlotIndex * 0.15f));
                    Gizmos.DrawWireSphere(world,
                        slot.Steps[s].Type == TacticalStepType.Plant ? 0.35f : 0.2f);
                    if (hasPrevious) Gizmos.DrawLine(previous, world);
                    previous = world;
                    hasPrevious = true;
                }
            }
        }

        public static bool TryNode(string id, out Vector3 local)
        {
            local = Vector3.zero;
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
            {
                if (DockyardLayout.Nodes[i].Id != id) continue;
                local = DockyardLayout.Nodes[i].LocalPosition;
                return true;
            }
            return false;
        }
    }
}
