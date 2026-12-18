using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    // Own file, class name = file name.
    /// <summary>
    /// Everything the team brain loads: plans, personalities, AI
    /// difficulty presets, the measured map analysis (null until
    /// Editor/MapAnalyzer has run) and the global estimates. Lives under
    /// Resources/Tactical so the runtime can Resources.Load it without
    /// scene-builder wiring; TacticalDefaultContent.CreateRuntimeCatalog
    /// is the no-asset fallback (same content, no analysis matrix).
    /// Every number below is a design estimate, labelled as such.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Tactical Catalog",
        fileName = "TacticalCatalog")]
    public sealed class TacticalCatalog : ScriptableObject
    {
        public const string ResourcePath = "Tactical/TacticalCatalog";

        public List<TacticPlan> Plans = new List<TacticPlan>();
        public List<BotPersonality> Personalities = new List<BotPersonality>();
        public List<AIDifficultyPreset> DifficultyPresets =
            new List<AIDifficultyPreset>();
        public MapAnalysisData Analysis;

        [Header("Global estimates (2026-12-16 spec)")]
        public int TicksPerSecond = 128;
        [Tooltip("Team/squad decisions per second, staggered by bot slot. Movement and aim stay 128 Hz.")]
        public float DecisionHz = 9f;
        [Tooltip("Sound contact position error radius as a fraction of listener distance. Estimate 15 %.")]
        public float SoundPositionErrorFraction = 0.15f;
        [Tooltip("Contact confidence half-life, seconds. Estimate 8 s.")]
        public float ContactHalfLifeSeconds = 8f;
        public float ContactMinConfidence = 0.08f;
        [Tooltip("ATTACK commit deadline: committed to a site by this many ROUND seconds remaining. " +
                 "Estimate 45 s. Not the planted-device countdown - same number, pure coincidence " +
                 "(plan reviews 2026-12-16); never substitute one for the other.")]
        public float CommitDeadlineSecondsRemaining = 45f;
        [Tooltip("Planted-device countdown fallback only; SpikeConfig is the real source. " +
                 "Named apart from the attack commit deadline on purpose.")]
        public float FallbackPlantedCountdownSeconds = 45f;
        [Tooltip("Absolute floor on sound-contact error so close sounds are not near-exact. Estimate.")]
        public float SoundMinErrorMetres = 0.8f;
        [Tooltip("Sound error multiplier when the direct line is occluded. Estimate.")]
        public float OccludedSoundErrorMultiplier = 1.6f;

        [Header("Contact confidence by source (estimates)")]
        public float VisualConfidence = 1f;
        public float GunshotConfidence = 0.60f;
        public float FootstepConfidence = 0.50f;
        public float SpikeSoundConfidence = 0.80f;
        public float DamageDirectionConfidence = 0.55f;
        public float TeammateDeathConfidence = 0.85f;
        [Tooltip("Contacts farther apart than this count as independent enemies for rotation evidence.")]
        public float IndependentContactRadiusMetres = 7f;

        [Header("Execution (estimates)")]
        [Tooltip("A bot that wants to move but covers less than StuckDistance in this long is stuck.")]
        public float StuckSeconds = 3f;
        public float StuckDistanceMetres = 0.35f;
        [Tooltip("Safety margin added to travel+channel time in deadline maths.")]
        public float DeadlineBufferSeconds = 3f;
        [Header("Dropped-device pickup / plant (b19)")]
        [Tooltip("Estimated: pickup+plant slack at or below this is " +
                 "urgent - priority 90, Save orders cleared, second " +
                 "bot covers the site.")]
        public float PickupPlantUrgentSlackSeconds = 8f;
        [Tooltip("Verified value, estimated policy: only a primary " +
                 "worth at least a rifle (2900 catalog price) is worth " +
                 "saving when pickup+plant no longer fits.")]
        public int PickupPlantSaveWeaponValue = 2900;
        [Tooltip("Estimated: normal dropped-device pickup priority.")]
        public int PickupSpikePriority = 75;
        [Tooltip("Estimated: urgent pickup priority; must beat Save (80).")]
        public int PickupSpikeUrgentPriority = 90;
        [Tooltip("Estimated: second bot's site-cover priority while " +
                 "the pickup runs urgent.")]
        public int PickupCoverPriority = 84;
        [Tooltip("Estimated: Save stage re-evaluation period.")]
        public float SaveReevaluateSeconds = 2.5f;
        [Tooltip("Estimated (b20): carrier Plant order priority; must beat PickupSpikeUrgentPriority (90) so a bot that just picked up the device is never refused Plant on commit.")]
        public int PlantOrderPriority = 92;
        [Tooltip("Estimated (b20): round seconds remaining under which a carrier with a Plant order keeps moving into the plant zone even while an enemy is visible (aligns MoveBot with TryChannel).")]
        public float PlantUrgentClockSeconds = 12f;
        [Header("Bot jump / crouch (b19)")]
        [Tooltip("Estimated: combat crouch only under this horizontal " +
                 "speed (same 0.6 the training bots already used).")]
        public float CombatCrouchMaxSpeed = 0.6f;
        [Tooltip("Estimated: personality patience at or above this " +
                 "holds angles crouched when the order says so.")]
        public float OrderCrouchPatienceThreshold = 0.6f;
        [Tooltip("Estimated: minimum seconds between jump-peek rolls " +
                 "for one holding bot.")]
        public float BotJumpPeekCooldownSeconds = 6f;
        [Tooltip("Estimated (b21): shared per-bot jump cooldown base " +
                 "seconds (Medium); tier scales it in " +
                 "TacticalLogic.BotJumpCooldownSeconds. <=0 = 5.")]
        public float BotJumpCooldownSeconds = 5f;
        [Tooltip("Estimated (b21): low-obstacle jump-over probe " +
                 "distance ahead, metres. <=0 = 0.95.")]
        public float BotObstacleJumpProbeMetres = 0.95f;
        [Tooltip("Fallbacks only; the runtime should pass SpikeConfig's real channel times.")]
        public float FallbackPlantSeconds = 4f;
        public float FallbackDefuseSeconds = 7f;
        [Tooltip("Defuse checkpoint fallback (SpikeConfig is real): a reached checkpoint " +
                 "leaves only defuse-minus-checkpoint channel time in retake maths.")]
        public float FallbackDefuseCheckpointSeconds = 3.5f;
        [Tooltip("Order hysteresis: a non-emergency order lives at least this long. Estimate.")]
        public float OrderMinDwellSeconds = 1.5f;
        [Tooltip("NavMesh path queries the runtime may start per sim tick; excess queues.")]
        public int PathQueriesPerTick = 2;
        public float QuietApproachMetres = 14f;
        public float TradeWindowSeconds = 3f;

        [Header("Rotation balance (2026-12-16 final3 tuning)")]
        [Tooltip("Defenders sent on UNCONFIRMED rotation evidence (one visual contact is 0.70, above the Medium 0.55 threshold). Final2 measured 200 matches at 44.6% attack with Medium sending two of the far defenders on that first contact, before any death or second independent contact confirmed the hit; one man shades over now and the rest wait for confirmation. Same sensors, same evidence, same delay - only how many men a first contact pulls.")]
        public int RotateStage1Movers = 1;
        [Tooltip("Unconfirmed movers for a low-threshold brain (Easy, threshold under 0.5): still over-rotates on a sound and can be faked out, just not with three men.")]
        public int RotateStage1MoversLowThreshold = 2;
        [Tooltip("Movers once the hit is confirmed (fresh death at the site or evidence at least RotateConfirmedEvidenceThreshold), before the far-watcher cap. Unchanged from final2.")]
        public int RotateConfirmedMovers = 3;
        [Tooltip("Estimated (b20): evidence score required to confirm a hit without a fresh defender death (raised gently from 1.15 to 1.35 to curb early defense over-rotation and lift attack win rate into 45-55%).")]
        public float RotateConfirmedEvidenceThreshold = 1.35f;
        [Tooltip("Individual execute spread around the TEAM's sync offset, seconds. The preset sync error (Medium +/-3 s) is how far the whole execute lands from the plan clock; rolling it per bot gave a 6 s spread inside one execute, and only Execute steps were gated at all, so the trade and carrier walked in while the entry was still waiting out his offset (final2: unplanted rounds lost 1462 to 370 by elimination).")]
        public float ExecuteIndividualSyncSeconds = 0.6f;

        [Header("Belief map / callouts / adaptive (patch v2 estimates)")]
        [Tooltip("Belief diffusion blend per second along travel time.")]
        public float BeliefDiffusionPerSecond = 0.55f;
        [Tooltip("Belief prior regrowth per second (stale certainty expiry).")]
        public float BeliefPriorRegrowthPerSecond = 0.04f;
        [Tooltip("Negative-evidence strength when a bot looks at a node " +
                 "and sees nobody. Capped in BeliefMap at 0.85.")]
        public float BeliefNegativeStrength = 0.30f;
        [Tooltip("Belief mass needed before pre-aim overrides the " +
                 "authored/static angle.")]
        public float PreAimMinDanger = 0.18f;
        [Tooltip("Text callouts to the human's own team. Same comm " +
                 "delay/error as the blackboard; player can turn off.")]
        public bool CalloutsEnabledByDefault = true;
        [Tooltip("Callout repeat cooldown per region+kind, seconds.")]
        public float CalloutCooldownSeconds = 3f;
        [Tooltip("Adaptive difficulty: opt-in, DEFAULT OFF. Nudges a " +
                 "cloned preset between rounds; never touches sensing.")]
        public bool AdaptiveDifficultyEnabled = false;

        public float ConfidenceFor(ContactSource source)
        {
            switch (source)
            {
                case ContactSource.Visual: return VisualConfidence;
                case ContactSource.AudioGunshot: return GunshotConfidence;
                case ContactSource.AudioFootstep: return FootstepConfidence;
                case ContactSource.AudioSpike: return SpikeSoundConfidence;
                case ContactSource.AudioDefuse: return SpikeSoundConfidence;
                case ContactSource.DamageDirection: return DamageDirectionConfidence;
                case ContactSource.TeammateDeath: return TeammateDeathConfidence;
                default: return FootstepConfidence;
            }
        }

        public AIDifficultyPreset PresetFor(BotDifficultyChoice choice)
        {
            // Tier-exact first: Master/Apex carry Choice=Expert as an
            // aim mirror and must never be returned for Expert.
            if (choice >= BotDifficultyChoice.Easy &&
                choice <= BotDifficultyChoice.Expert)
            {
                AIDifficultyPreset exact = PresetForTier(
                    (TacticalDifficultyTier)(int)choice);
                if (exact != null) return exact;
            }
            for (int i = 0; i < DifficultyPresets.Count; i++)
                if (DifficultyPresets[i] != null &&
                    DifficultyPresets[i].Choice == choice &&
                    DifficultyPresets[i].Tier <=
                        TacticalDifficultyTier.Expert)
                    return DifficultyPresets[i];
            // Custom/Random and missing entries fall back to Medium, then
            // to whatever exists: a brain with no preset must not crash.
            AIDifficultyPreset medium =
                PresetForTier(TacticalDifficultyTier.Medium);
            if (medium != null) return medium;
            return DifficultyPresets.Count > 0 ? DifficultyPresets[0] : null;
        }

        /// <summary>Tactical tier lookup (patch v2 item 3): gun skill
        /// and brain are separate picks, Master/Apex live here.</summary>
        public AIDifficultyPreset PresetForTier(
            TacticalDifficultyTier tier)
        {
            for (int i = 0; i < DifficultyPresets.Count; i++)
                if (DifficultyPresets[i] != null &&
                    DifficultyPresets[i].Tier == tier)
                    return DifficultyPresets[i];
            return null;
        }

        /// <summary>Match-settings tactical index: 0..3 Easy..Expert
        /// (existing), 4 Master, 5 Apex. Out-of-range clamps to the
        /// ladder instead of falling back silently to Medium, so a
        /// widened settings UI cannot select a phantom tier.</summary>
        public AIDifficultyPreset PresetForTacticalIndex(int index)
        {
            int clamped = index < 0 ? 0
                : index > (int)TacticalDifficultyTier.Apex
                    ? (int)TacticalDifficultyTier.Apex : index;
            AIDifficultyPreset preset =
                PresetForTier((TacticalDifficultyTier)clamped);
            if (preset != null) return preset;
            // Old asset without Master/Apex: nearest lower tier that
            // exists, never a crash and never a stronger brain.
            for (int t = clamped - 1; t >= 0; t--)
            {
                preset = PresetForTier((TacticalDifficultyTier)t);
                if (preset != null) return preset;
            }
            return DifficultyPresets.Count > 0 ? DifficultyPresets[0] : null;
        }

        public TacticPlan PlanById(string id)
        {
            for (int i = 0; i < Plans.Count; i++)
                if (Plans[i] != null && Plans[i].Id == id) return Plans[i];
            return null;
        }

        public BotPersonality PersonalityById(string id)
        {
            for (int i = 0; i < Personalities.Count; i++)
                if (Personalities[i] != null && Personalities[i].Id == id)
                    return Personalities[i];
            return null;
        }

        /// <summary>Structural validation shared by the Editor builder
        /// and EditMode: unique ids, real DockyardLayout node ids, seats
        /// and steps present, and - when an analysis matrix is supplied -
        /// NavMesh reachability between consecutive steps of a seat.
        /// Spawn-to-first-node is not checked here (spawns are not matrix
        /// nodes); the map validator already proves every node reachable
        /// from both spawns.</summary>
        public List<string> Problems(MapAnalysisData analysis = null)
        {
            List<string> problems = new List<string>();
            HashSet<string> nodes = new HashSet<string>();
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
                nodes.Add(DockyardLayout.Nodes[i].Id);
            if (analysis == null) analysis = Analysis;
            bool matrix = analysis != null && analysis.HasMatrix;

            HashSet<string> ids = new HashSet<string>();
            for (int i = 0; i < Plans.Count; i++)
            {
                TacticPlan p = Plans[i];
                if (p == null) { problems.Add("plan " + i + " is null"); continue; }
                if (string.IsNullOrEmpty(p.Id)) problems.Add("plan " + i + " has no id");
                else if (!ids.Add(p.Id)) problems.Add("duplicate plan id " + p.Id);
                if (p.BaseWeight <= 0f) problems.Add(p.Id + ": base weight must be positive");
                if (p.AllowedEconomies == TacticalEconomyMask.None)
                    problems.Add(p.Id + ": economy mask is empty");
                if (p.MinPlayers < 1 || p.MaxPlayers < p.MinPlayers)
                    problems.Add(p.Id + ": bad player range " + p.MinPlayers + ".." + p.MaxPlayers);
                if (p.Roles.Count == 0) problems.Add(p.Id + ": no role slots");
                if (p.Phase != TacticPhase.Round && p.Site == TacticalSite.None)
                    problems.Add(p.Id + ": post-plant/retake plan needs a site");
                if (p.Phase == TacticPhase.PostPlant && p.Side != MatchSide.Attack)
                    problems.Add(p.Id + ": post-plant plan must be attack");
                if (p.Phase == TacticPhase.Retake && p.Side != MatchSide.Defense)
                    problems.Add(p.Id + ": retake plan must be defence");

                HashSet<int> seats = new HashSet<int>();
                for (int r = 0; r < p.Roles.Count; r++)
                {
                    TacticalRoleSlot slot = p.Roles[r];
                    if (slot == null) { problems.Add(p.Id + ": null role slot"); continue; }
                    if (!seats.Add(slot.SlotIndex))
                        problems.Add(p.Id + ": duplicate slot " + slot.SlotIndex);
                    if (slot.Steps.Count == 0)
                        problems.Add(p.Id + " slot " + slot.SlotIndex + ": no steps");
                    string previous = null;
                    for (int s = 0; s < slot.Steps.Count; s++)
                    {
                        TacticalStep step = slot.Steps[s];
                        string where = p.Id + " slot " + slot.SlotIndex + " step " + s;
                        if (step == null) { problems.Add(where + ": null"); continue; }
                        if (string.IsNullOrEmpty(step.NodeId) || !nodes.Contains(step.NodeId))
                            problems.Add(where + ": unknown node '" + step.NodeId + "'");
                        if (!string.IsNullOrEmpty(step.SecondaryNodeId) &&
                            !nodes.Contains(step.SecondaryNodeId))
                            problems.Add(where + ": unknown secondary node '" +
                                         step.SecondaryNodeId + "'");
                        if (matrix && previous != null && nodes.Contains(step.NodeId))
                        {
                            float seconds;
                            if (!analysis.TryTravelSeconds(previous, step.NodeId, out seconds))
                                problems.Add(where + ": " + previous + " -> " + step.NodeId +
                                             " has no NavMesh path in the analysis");
                        }
                        if (nodes.Contains(step.NodeId)) previous = step.NodeId;
                    }
                }
                for (int c = 0; c < p.Contingencies.Count; c++)
                {
                    TacticalContingencyRule rule = p.Contingencies[c];
                    if (rule != null && !string.IsNullOrEmpty(rule.NodeId) &&
                        !nodes.Contains(rule.NodeId))
                        problems.Add(p.Id + ": contingency unknown node '" + rule.NodeId + "'");
                }
            }

            HashSet<string> personalityIds = new HashSet<string>();
            for (int i = 0; i < Personalities.Count; i++)
            {
                BotPersonality p = Personalities[i];
                if (p == null || string.IsNullOrEmpty(p.Id))
                    problems.Add("personality " + i + " missing id");
                else if (!personalityIds.Add(p.Id))
                    problems.Add("duplicate personality " + p.Id);
            }
            HashSet<int> tiers = new HashSet<int>();
            for (int i = 0; i < DifficultyPresets.Count; i++)
            {
                AIDifficultyPreset d = DifficultyPresets[i];
                if (d == null) { problems.Add("difficulty " + i + " is null"); continue; }
                if (!tiers.Add((int)d.Tier))
                    problems.Add(d.Id + ": duplicate tactical tier " + d.Tier);
                if (d.CommDelaySeconds < 0f || d.SyncErrorSeconds < 0f)
                    problems.Add(d.Id + ": negative delay/sync");
                if (d.MistakeProbability < 0f || d.MistakeProbability > 1f ||
                    d.TradeProbability < 0f || d.TradeProbability > 1f ||
                    d.SaveAccuracy < 0f || d.SaveAccuracy > 1f ||
                    d.PrefireProbability < 0f || d.PrefireProbability > 1f ||
                    d.CrossfireProbability < 0f ||
                    d.CrossfireProbability > 1f ||
                    d.SimultaneousSwingProbability < 0f ||
                    d.SimultaneousSwingProbability > 1f ||
                    d.ClutchIsolateProbability < 0f ||
                    d.ClutchIsolateProbability > 1f ||
                    d.ReloadPunishProbability < 0f ||
                    d.ReloadPunishProbability > 1f ||
                    d.RepositionAfterKillProbability < 0f ||
                    d.RepositionAfterKillProbability > 1f ||
                    d.FakeResistanceProbability < 0f ||
                    d.FakeResistanceProbability > 1f ||
                    d.WallbangSkillProbability < 0f ||
                    d.WallbangSkillProbability > 1f)
                    problems.Add(d.Id + ": probability outside 0..1");
                if (d.PreAimErrorDegrees < 0f || d.HesitationSeconds < 0f)
                    problems.Add(d.Id + ": negative pre-aim/hesitation");
            }
            // Ladder monotonicity where the full ladder exists: a
            // higher brain must not communicate slower or mistake
            // more than the tier below it (patch v2 item 3).
            AIDifficultyPreset lower = null;
            for (int t = 0; t <= (int)TacticalDifficultyTier.Apex; t++)
            {
                AIDifficultyPreset d =
                    PresetForTier((TacticalDifficultyTier)t);
                if (d == null) continue;
                if (lower != null &&
                    (d.CommDelaySeconds > lower.CommDelaySeconds ||
                     d.MistakeProbability > lower.MistakeProbability ||
                     d.TradeProbability < lower.TradeProbability))
                    problems.Add(d.Id + ": ladder not monotonic vs " +
                                 lower.Id);
                lower = d;
            }
            if (BeliefDiffusionPerSecond < 0f ||
                BeliefPriorRegrowthPerSecond < 0f ||
                BeliefNegativeStrength < 0f ||
                BeliefNegativeStrength > 0.85f)
                problems.Add("belief tuning outside sane range");
            if (DecisionHz < 8f || DecisionHz > 10f)
                problems.Add("decision rate " + DecisionHz + " Hz outside the 8-10 Hz spec");
            if (ContactHalfLifeSeconds <= 0f) problems.Add("contact half-life must be positive");
            return problems;
        }
    }
}
