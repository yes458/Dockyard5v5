using System.Collections.Generic;
using FpsTraining.Loadout;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The shipped tactical content as code, so the Editor builder can
    /// write editable assets from it, EditMode can test it without an
    /// asset import, and the runtime has a no-asset fallback. Once
    /// assets exist they are the tuning source and Setup never
    /// overwrites them (project convention); this factory only seeds
    /// missing ones.
    ///
    /// Content: attack Default/Rush/Split/MidControl/FakeHit/SlowLurk
    /// for A and B, defence 2-1-2 / 1-3-1 / StackA / StackB /
    /// Aggressive / Conservative, post-plant 3 per site, retake 2 per
    /// site, six personalities, four AI difficulties. Every node id is
    /// a real DockyardLayout node (validator-enforced). A FakeHit step
    /// means the bot really goes there and makes real noise - footsteps,
    /// gunfire, showing itself - through the normal audio/perception
    /// chain; nothing is ever injected into the enemy blackboard (plan
    /// reviews 2026-12-16). Times/weights are design estimates.
    /// </summary>
    public static class TacticalDefaultContent
    {
        private sealed class SiteNodes
        {
            public TacticalSite Site;
            public string Name, LaneA1, LaneA2, LaneA3, LaneB1, LaneB2;
            public string Entry, Plant, PlantAlt, Back, High;
            public string Anchor1, Anchor2, Defuse1, Defuse2;
            public string RetakeDoor, RetakeRotate, Post1, Post2, Post3;
        }

        private static readonly SiteNodes A = new SiteNodes
        {
            Site = TacticalSite.A, Name = "A",
            LaneA1 = "Cover_ALongW", LaneA2 = "Hold_ALongCrates",
            LaneA3 = "Peek_ALongCorner",
            LaneB1 = "Rotate_MidLinkW", LaneB2 = "Peek_AShortTop",
            Entry = "Cover_SiteACenter", Plant = "Plant_AHidden",
            PlantAlt = "Plant_ACenter", Back = "Hold_ABack",
            High = "Hold_APlatform",
            Anchor1 = "Hold_ALongExit", Anchor2 = "Hold_AShortExit",
            Defuse1 = "Defuse_AWest", Defuse2 = "Defuse_AEast",
            RetakeDoor = "Peek_ABackDoor", RetakeRotate = "Rotate_DefYardW",
            Post1 = "Hold_ABack", Post2 = "Hold_APlatform",
            Post3 = "Peek_AShortTop"
        };

        private static readonly SiteNodes B = new SiteNodes
        {
            Site = TacticalSite.B, Name = "B",
            LaneA1 = "Peek_BTunnelJogS", LaneA2 = "Peek_BTunnelJogN",
            LaneA3 = "Hold_BTunnelExit",
            LaneB1 = "Rotate_MidLinkE", LaneB2 = "Peek_BShortTop",
            Entry = "Cover_SiteBCenter", Plant = "Plant_BHidden",
            PlantAlt = "Plant_BCenter", Back = "Hold_BBack",
            High = "Cover_BWarehouseW",
            Anchor1 = "Hold_BTunnelExit", Anchor2 = "Hold_BShortExit",
            Defuse1 = "Defuse_BWest", Defuse2 = "Defuse_BEast",
            RetakeDoor = "Peek_BBackDoor", RetakeRotate = "Rotate_DefYardE",
            Post1 = "Hold_BBack", Post2 = "Cover_BWarehouseW",
            Post3 = "Peek_BShortTop"
        };

        // ---- step shorthand -------------------------------------------------

        private static TacticalStep S(TacticalStepType type, string node,
            TacticalMovementMode movement = TacticalMovementMode.Run,
            float hold = 0f, string secondary = "", float earliest = -1f,
            TacticalTrigger trigger = TacticalTrigger.None,
            float triggerValue = 0f, string note = "")
        {
            return new TacticalStep
            {
                Type = type, NodeId = node, SecondaryNodeId = secondary,
                Movement = movement, HoldSeconds = hold,
                EarliestSeconds = earliest, Trigger = trigger,
                TriggerValue = triggerValue, Note = note
            };
        }

        private static TacticalStep Move(string n,
            TacticalMovementMode m = TacticalMovementMode.Run)
        { return S(TacticalStepType.MoveTo, n, m); }

        private static TacticalStep Hold(string n, float seconds = 0f,
            string watch = "")
        {
            TacticalStep s = S(TacticalStepType.Hold, n,
                TacticalMovementMode.RunThenQuiet, seconds, watch);
            s.CrouchPosture = true; // patient holders crouch (b19)
            return s;
        }

        private static TacticalStep Wait(string n, float earliest)
        {
            TacticalStep s = S(TacticalStepType.WaitFor, n,
                TacticalMovementMode.WalkQuiet, 0f, "", earliest,
                TacticalTrigger.AllReady);
            s.TimeoutSeconds = 10f;
            return s;
        }

        private static TacticalStep Plant(string n)
        {
            TacticalStep s = S(TacticalStepType.Plant, n,
                TacticalMovementMode.Run, 0f, "", -1f,
                TacticalTrigger.SiteClear);
            s.CarrierOnly = true;
            s.TimeoutSeconds = 15f;
            return s;
        }

        private static TacticalRoleSlot Role(int slot, BotRole role,
            params TacticalStep[] steps)
        {
            TacticalRoleSlot r = new TacticalRoleSlot
            {
                SlotIndex = slot, Role = role,
                CarriesSpike = role == BotRole.Carrier
            };
            r.Steps.AddRange(steps);
            return r;
        }

        private static TacticPlan Plan(string id, string name, MatchSide side,
            TacticalSite site, TacticPhase phase, TacticCategory category,
            float weight, int minPlayers, float aggression, float patience,
            float risk, float executeAt, TacticalEconomyMask economies,
            string notes, params TacticalRoleSlot[] roles)
        {
            TacticPlan p = ScriptableObject.CreateInstance<TacticPlan>();
            p.Id = id; p.DisplayName = name; p.Side = side; p.Site = site;
            p.Phase = phase; p.Category = category; p.BaseWeight = weight;
            p.MinPlayers = minPlayers; p.MaxPlayers = 5;
            p.Aggression = aggression; p.Patience = patience; p.Risk = risk;
            p.ExecuteAtSeconds = executeAt; p.AllowedEconomies = economies;
            p.Notes = notes;
            p.Roles.AddRange(roles);
            if (phase == TacticPhase.Round && side == MatchSide.Attack)
            {
                p.Contingencies.Add(new TacticalContingencyRule
                {
                    Trigger = TacticalTrigger.TimeRemaining, Threshold = 45f,
                    Action = TacticalContingency.ExecuteNow,
                    TargetSite = site,
                    Note = "Attack commit deadline (45 s remaining, estimate); " +
                           "not the planted countdown."
                });
                p.Contingencies.Add(new TacticalContingencyRule
                {
                    Trigger = TacticalTrigger.SpikeDropped, Threshold = 1f,
                    Action = TacticalContingency.Regroup,
                    Note = "Nearest living bot recovers the device; dropped " +
                           "position is attack-only information."
                });
                p.Contingencies.Add(new TacticalContingencyRule
                {
                    Trigger = TacticalTrigger.ManAdvantage, Threshold = 2f,
                    Action = TacticalContingency.ExecuteNow, Probability = 0.7f,
                    TargetSite = site
                });
            }
            if (phase == TacticPhase.Round && side == MatchSide.Defense)
            {
                p.Contingencies.Add(new TacticalContingencyRule
                {
                    Trigger = TacticalTrigger.SpikePlanted, Threshold = 1f,
                    Action = TacticalContingency.RetakeNow,
                    Note = "Replaced by a retake plan; latest start from " +
                           "TacticalLogic.LatestRetakeStartTick."
                });
                p.Contingencies.Add(new TacticalContingencyRule
                {
                    Trigger = TacticalTrigger.TeammateDeath, Threshold = 1f,
                    Action = TacticalContingency.HoldPositions,
                    Probability = 0.6f,
                    Note = "Rotation itself is evidence-gated by difficulty, " +
                           "not automatic on one death."
                });
            }
            return p;
        }

        // ---- attack -----------------------------------------------------------

        private static void AddAttack(List<TacticPlan> plans, SiteNodes s,
            SiteNodes other)
        {
            const TacticalEconomyMask Any = TacticalEconomyMask.Any;
            const TacticalEconomyMask Bought = TacticalEconomyMask.FullBuy |
                TacticalEconomyMask.HalfBuy | TacticalEconomyMask.Pistol;
            const TacticalEconomyMask NotEco = Bought | TacticalEconomyMask.ForceBuy;
            TacticalMovementMode quiet = TacticalMovementMode.WalkQuiet;
            TacticalMovementMode mixed = TacticalMovementMode.RunThenQuiet;

            plans.Add(Plan("atk_default_" + s.Name, "Default " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.Round,
                TacticCategory.Default, 1.2f, 3, 0.45f, 0.6f, 0.4f, 38f, Any,
                "Spread for information, group, execute together.",
                Role(0, BotRole.Entry, Move(s.LaneA1), Hold(s.LaneA2, 8f),
                    Wait(s.LaneA3, 34f),
                    S(TacticalStepType.Execute, s.Entry),
                    S(TacticalStepType.Clear, s.Back, TacticalMovementMode.Run, 0f, s.High),
                    Hold(s.Post1)),
                Role(1, BotRole.Trade, Move(s.LaneA1), Hold(s.LaneA1, 8f),
                    Wait(s.LaneA2, 34f),
                    S(TacticalStepType.Trade, s.Entry), Hold(s.Entry)),
                Role(2, BotRole.Carrier, Move("Rotate_AtkYard"),
                    Hold("Cover_AtkYard", 10f), Move(s.LaneA1, mixed),
                    Wait(s.LaneA2, 36f), Move(s.Entry), Plant(s.Plant),
                    Hold(s.Post2)),
                Role(3, BotRole.Support, Move(s.LaneB1), Hold(s.LaneB2, 10f),
                    Wait(s.LaneB2, 34f),
                    S(TacticalStepType.Execute, s.Entry), Hold(s.Post3)),
                Role(4, BotRole.Lurker, Move("Peek_MidDoor1"),
                    S(TacticalStepType.Lurk, "Cover_MidWest", quiet, 14f),
                    Move(s.LaneB1, mixed), Hold(s.LaneB2))));

            plans.Add(Plan("atk_rush_" + s.Name, "Rush " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.Round,
                TacticCategory.Rush, 0.9f, 3, 0.95f, 0.1f, 0.8f, 12f, Any,
                "Five through the main lane before the defence settles.",
                Role(0, BotRole.Entry, Move(s.LaneA1), Move(s.LaneA3),
                    S(TacticalStepType.Execute, s.Entry),
                    S(TacticalStepType.Clear, s.Back, TacticalMovementMode.Run, 0f, s.High)),
                Role(1, BotRole.Trade, Move(s.LaneA1),
                    S(TacticalStepType.Trade, s.Entry), Hold(s.Entry)),
                Role(2, BotRole.Carrier, Move(s.LaneA1), Move(s.LaneA2),
                    Move(s.Entry), Plant(s.PlantAlt), Hold(s.Post1)),
                Role(3, BotRole.Support, Move(s.LaneA1), Move(s.LaneA3),
                    S(TacticalStepType.Cover, s.High, TacticalMovementMode.Run, 0f, s.Back)),
                Role(4, BotRole.Flex, Move(s.LaneB1),
                    S(TacticalStepType.Execute, s.LaneB2), Hold(s.Post3))));

            plans.Add(Plan("atk_split_" + s.Name, "Split " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.Round,
                TacticCategory.Split, 1.0f, 4, 0.65f, 0.5f, 0.55f, 30f, Any,
                "Three main lane, two short, same execute tick.",
                Role(0, BotRole.Entry, Move(s.LaneA1), Wait(s.LaneA3, 27f),
                    S(TacticalStepType.Execute, s.Entry),
                    S(TacticalStepType.Clear, s.High, TacticalMovementMode.Run, 0f, s.Back)),
                Role(1, BotRole.Trade, Move(s.LaneA1), Wait(s.LaneA2, 27f),
                    S(TacticalStepType.Trade, s.Entry), Hold(s.Entry)),
                Role(2, BotRole.Carrier, Move(s.LaneA1, mixed),
                    Wait(s.LaneA2, 28f), Move(s.Entry), Plant(s.Plant),
                    Hold(s.Post2)),
                Role(3, BotRole.Entry, Move(s.LaneB1), Wait(s.LaneB2, 27f),
                    S(TacticalStepType.Execute, s.Entry), Hold(s.Back)),
                Role(4, BotRole.Support, Move(s.LaneB1), Wait(s.LaneB1, 27f),
                    S(TacticalStepType.Cover, s.LaneB2, TacticalMovementMode.Run, 0f, s.Entry),
                    Hold(s.Post3))));

            plans.Add(Plan("atk_mid_" + s.Name, "Mid control into " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.Round,
                TacticCategory.MidControl, 0.9f, 4, 0.55f, 0.65f, 0.5f, 42f, Any,
                "Take mid first, then the short lane with a lane lurker.",
                Role(0, BotRole.Mid, Move("Peek_MidDoor1"),
                    S(TacticalStepType.Clear, "Peek_MidHall", TacticalMovementMode.Run, 0f, "Cover_MidWest"),
                    Hold("Cover_MidNorth", 8f), Move(s.LaneB2, mixed),
                    S(TacticalStepType.Execute, s.Entry)),
                Role(1, BotRole.Trade, Move("Peek_MidHall"),
                    Hold("Cover_MidWest", 8f), Move(s.LaneB1),
                    S(TacticalStepType.Trade, s.Entry), Hold(s.Entry)),
                Role(2, BotRole.Carrier, Move("Rotate_AtkYard"),
                    Hold("Rotate_MidLinkC", 12f), Move(s.LaneB1, mixed),
                    Move(s.Entry), Plant(s.Plant), Hold(s.Post1)),
                Role(3, BotRole.Support, Move("Hold_MidLink"),
                    Hold("Hold_MidLink", 12f), Move(s.LaneB2), Hold(s.Post3)),
                Role(4, BotRole.Lurker, Move(s.LaneA1, quiet),
                    S(TacticalStepType.Lurk, s.LaneA2, quiet, 18f),
                    Move(s.LaneA3, mixed), Hold(s.Entry))));

            plans.Add(Plan("atk_fake_" + s.Name,
                "Fake " + other.Name + ", hit " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.Round,
                TacticCategory.FakeHit, 0.7f, 4, 0.6f, 0.55f, 0.65f, 42f, NotEco,
                "One bot makes REAL noise at " + other.Name +
                " (running footsteps, shots, showing) through the normal " +
                "audio chain, then leaves; four hit " + s.Name +
                ". Nothing is injected into the defence blackboard.",
                Role(0, BotRole.Entry, Move(s.LaneA1, quiet),
                    Wait(s.LaneA3, 39f),
                    S(TacticalStepType.Execute, s.Entry),
                    S(TacticalStepType.Clear, s.Back, TacticalMovementMode.Run, 0f, s.High)),
                Role(1, BotRole.Trade, Move(s.LaneA1, quiet),
                    Wait(s.LaneA2, 39f), S(TacticalStepType.Trade, s.Entry),
                    Hold(s.Entry)),
                Role(2, BotRole.Carrier, Move(s.LaneB1, quiet),
                    Wait(s.LaneB2, 40f), Move(s.Entry), Plant(s.Plant),
                    Hold(s.Post2)),
                Role(3, BotRole.Support, Move(s.LaneB1, quiet),
                    Wait(s.LaneB1, 39f), S(TacticalStepType.Execute, s.Entry),
                    Hold(s.Post3)),
                Role(4, BotRole.Lurker, Move(other.LaneA1),
                    S(TacticalStepType.Fake, other.LaneA3,
                        TacticalMovementMode.Run, 6f, "", -1f,
                        TacticalTrigger.None, 0f,
                        "Real footsteps/gunfire/presence; audible only if " +
                        "distance and loudness allow it."),
                    S(TacticalStepType.Retreat, "Rotate_MidLinkC"),
                    Move(s.LaneB1), Hold(s.LaneB2))));

            plans.Add(Plan("atk_slow_" + s.Name, "Slow lurk " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.Round,
                TacticCategory.SlowLurk, 0.7f, 3, 0.25f, 0.95f, 0.45f, 52f, Bought,
                "Quiet picks and a late commit; the 45 s commit deadline " +
                "still forces the execute.",
                Role(0, BotRole.Entry, Move(s.LaneA1, quiet),
                    S(TacticalStepType.Lurk, s.LaneA2, quiet, 20f),
                    Wait(s.LaneA3, 49f),
                    S(TacticalStepType.Execute, s.Entry)),
                Role(1, BotRole.Trade, Move(s.LaneA1, quiet),
                    Hold(s.LaneA1, 18f), Wait(s.LaneA2, 49f),
                    S(TacticalStepType.Trade, s.Entry), Hold(s.Entry)),
                Role(2, BotRole.Carrier, Hold("Cover_AtkYard", 20f),
                    Move(s.LaneB1, quiet), Wait(s.LaneB2, 50f),
                    Move(s.Entry), Plant(s.Plant), Hold(s.Post1)),
                Role(3, BotRole.Lurker, Move("Cover_MidWest", quiet),
                    S(TacticalStepType.Lurk, "Cover_MidNorth", quiet, 24f),
                    Move(s.Back, quiet), Hold(s.Back)),
                Role(4, BotRole.Support, Move(s.LaneB1, quiet),
                    Hold(s.LaneB2, 18f), S(TacticalStepType.Cover, s.Post3,
                        TacticalMovementMode.WalkQuiet, 0f, s.Entry))));
        }

        // ---- defence ------------------------------------------------------------

        private static void AddDefence(List<TacticPlan> plans)
        {
            const TacticalEconomyMask Any = TacticalEconomyMask.Any;
            plans.Add(Plan("def_212", "2-1-2", MatchSide.Defense,
                TacticalSite.None, TacticPhase.Round, TacticCategory.Standard212,
                1.3f, 3, 0.4f, 0.65f, 0.35f, -1f, Any,
                "Two each site, mid rotator.",
                Role(0, BotRole.Anchor, Hold(A.Anchor1, 0f, A.LaneA3)),
                Role(1, BotRole.Anchor, Hold(A.High, 0f, A.LaneB2)),
                Role(2, BotRole.Mid, Hold("Hold_MidDoor2", 0f, "Cover_MidWest")),
                Role(3, BotRole.Anchor, Hold(B.Anchor1, 0f, B.LaneA2)),
                Role(4, BotRole.Anchor, Hold(B.Anchor2, 0f, B.LaneB2))));

            plans.Add(Plan("def_131", "1-3-1", MatchSide.Defense,
                TacticalSite.None, TacticPhase.Round, TacticCategory.MidHeavy131,
                0.8f, 4, 0.6f, 0.5f, 0.55f, -1f, Any,
                "Mid-heavy; solo anchors play for information and fall back.",
                Role(0, BotRole.Anchor, Hold(A.High, 0f, A.Entry)),
                Role(1, BotRole.Mid, Hold("Hold_MidDoor2", 0f, "Cover_MidWest")),
                Role(2, BotRole.Mid, Hold("Cover_MidNorth", 0f, "Hold_MidLink")),
                Role(3, BotRole.Rotator, Hold("Rotate_DefYardC", 0f, "Cover_MidNorth")),
                Role(4, BotRole.Anchor, Hold(B.Back, 0f, B.Entry))));

            plans.Add(Plan("def_stack_a", "Stack A", MatchSide.Defense,
                TacticalSite.A, TacticPhase.Round, TacticCategory.Stack,
                0.55f, 3, 0.55f, 0.45f, 0.8f, -1f, Any,
                "Four A, one B information player who must not die early.",
                Role(0, BotRole.Anchor, Hold(A.Anchor1, 0f, A.LaneA3)),
                Role(1, BotRole.Anchor, Hold(A.Anchor2, 0f, A.LaneB2)),
                Role(2, BotRole.Support, Hold(A.High, 0f, A.Entry)),
                Role(3, BotRole.Flex, Hold(A.Back, 0f, A.Entry)),
                Role(4, BotRole.Rotator, Hold(B.Back, 0f, B.Entry))));

            plans.Add(Plan("def_stack_b", "Stack B", MatchSide.Defense,
                TacticalSite.B, TacticPhase.Round, TacticCategory.Stack,
                0.55f, 3, 0.55f, 0.45f, 0.8f, -1f, Any,
                "Four B, one A information player.",
                Role(0, BotRole.Anchor, Hold(B.Anchor1, 0f, B.LaneA2)),
                Role(1, BotRole.Anchor, Hold(B.Anchor2, 0f, B.LaneB2)),
                Role(2, BotRole.Support, Hold(B.High, 0f, B.Entry)),
                Role(3, BotRole.Flex, Hold(B.Back, 0f, B.Entry)),
                Role(4, BotRole.Rotator, Hold(A.High, 0f, A.Entry))));

            plans.Add(Plan("def_aggressive", "Aggressive", MatchSide.Defense,
                TacticalSite.None, TacticPhase.Round, TacticCategory.Aggressive,
                0.75f, 4, 0.9f, 0.2f, 0.75f, -1f, Any,
                "Early peeks and lane pressure, then fall back to crossfires.",
                Role(0, BotRole.Entry,
                    S(TacticalStepType.Peek, A.LaneA3, TacticalMovementMode.Run, 6f),
                    Hold(A.Anchor1, 0f, A.LaneA3)),
                Role(1, BotRole.Mid,
                    S(TacticalStepType.Peek, "Cover_MidNorth", TacticalMovementMode.Run, 6f),
                    Hold("Hold_MidDoor2")),
                Role(2, BotRole.Entry,
                    S(TacticalStepType.Peek, B.LaneA2, TacticalMovementMode.Run, 6f),
                    Hold(B.Anchor1, 0f, B.LaneA2)),
                Role(3, BotRole.Anchor, Hold(A.High, 0f, A.Entry)),
                Role(4, BotRole.Anchor, Hold(B.Anchor2, 0f, B.LaneB2))));

            plans.Add(Plan("def_conservative", "Conservative", MatchSide.Defense,
                TacticalSite.None, TacticPhase.Round, TacticCategory.Conservative,
                0.9f, 3, 0.15f, 0.9f, 0.25f, -1f, Any,
                "Deep crossfires, give the lanes, retake with numbers.",
                Role(0, BotRole.Anchor, Hold(A.Back, 0f, A.Entry)),
                Role(1, BotRole.Anchor, Hold(A.High, 0f, A.Entry)),
                Role(2, BotRole.Rotator, Hold("Cover_DefYard", 0f, "Rotate_DefYardC")),
                Role(3, BotRole.Anchor, Hold(B.Back, 0f, B.Entry)),
                Role(4, BotRole.Anchor, Hold(B.High, 0f, B.Entry))));
        }

        // ---- post-plant and retake ------------------------------------------------

        private static void AddPostPlantAndRetake(List<TacticPlan> plans, SiteNodes s)
        {
            const TacticalEconomyMask Any = TacticalEconomyMask.Any;
            TacticalMovementMode quiet = TacticalMovementMode.WalkQuiet;

            plans.Add(Plan("post_crossfire_" + s.Name, "Post-plant crossfire " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.PostPlant,
                TacticCategory.PostPlant, 1.1f, 1, 0.4f, 0.7f, 0.4f, -1f, Any,
                "Two angles on the device, one deep, lurkers on rotation.",
                Role(0, BotRole.Support, S(TacticalStepType.PostPlant, s.Post1,
                    TacticalMovementMode.RunThenQuiet, 0f, s.Plant)),
                Role(1, BotRole.Support, S(TacticalStepType.PostPlant, s.Post2,
                    TacticalMovementMode.RunThenQuiet, 0f, s.Plant)),
                Role(2, BotRole.Flex, Hold(s.Entry, 0f, s.RetakeDoor)),
                Role(3, BotRole.Lurker, Hold(s.LaneB2, 0f, s.Entry)),
                Role(4, BotRole.Lurker, Move("Rotate_DefYardC", quiet),
                    Hold("Rotate_DefYardC"))));

            plans.Add(Plan("post_deep_" + s.Name, "Post-plant deep angles " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.PostPlant,
                TacticCategory.PostPlant, 0.9f, 1, 0.2f, 0.9f, 0.3f, -1f, Any,
                "Give the site, play time and the defuse sound.",
                Role(0, BotRole.Support, S(TacticalStepType.PostPlant, s.LaneA2,
                    quiet, 0f, s.Entry)),
                Role(1, BotRole.Support, S(TacticalStepType.PostPlant, s.LaneB2,
                    quiet, 0f, s.Entry)),
                Role(2, BotRole.Flex, Hold(s.LaneA1)),
                Role(3, BotRole.Lurker, Hold("Cover_MidNorth")),
                Role(4, BotRole.Lurker, Hold(s.Post3))));

            plans.Add(Plan("post_close_" + s.Name, "Post-plant close hold " + s.Name,
                MatchSide.Attack, s.Site, TacticPhase.PostPlant,
                TacticCategory.PostPlant, 0.8f, 1, 0.7f, 0.35f, 0.6f, -1f, Any,
                "Stay on site and fight the retake at the doors.",
                Role(0, BotRole.Entry, Hold(s.RetakeDoor, 0f, s.RetakeRotate)),
                Role(1, BotRole.Support, S(TacticalStepType.PostPlant, s.Entry,
                    TacticalMovementMode.Run, 0f, s.Plant)),
                Role(2, BotRole.Flex, Hold(s.High, 0f, s.Entry)),
                Role(3, BotRole.Support, Hold(s.Back, 0f, s.Entry)),
                Role(4, BotRole.Lurker, Hold(s.LaneB2))));

            plans.Add(Plan("retake_grouped_" + s.Name, "Grouped retake " + s.Name,
                MatchSide.Defense, s.Site, TacticPhase.Retake,
                TacticCategory.Retake, 1.1f, 1, 0.55f, 0.6f, 0.5f, -1f, Any,
                "Regroup, enter together (retake-sync probability), clear, " +
                "defuse with cover. Latest start is tick-checked before " +
                "anyone waits.",
                Role(0, BotRole.Defuser, S(TacticalStepType.Regroup, s.RetakeRotate),
                    S(TacticalStepType.Execute, s.Entry),
                    S(TacticalStepType.Defuse, s.Defuse1)),
                Role(1, BotRole.Entry, S(TacticalStepType.Regroup, s.RetakeRotate),
                    S(TacticalStepType.Clear, s.Post1, TacticalMovementMode.Run, 0f, s.High),
                    Hold(s.Post1)),
                Role(2, BotRole.Trade, S(TacticalStepType.Regroup, s.RetakeRotate),
                    S(TacticalStepType.Trade, s.Entry),
                    S(TacticalStepType.Cover, s.Entry, TacticalMovementMode.Run, 0f, s.Defuse1)),
                Role(3, BotRole.Support, Move(s.LaneB2),
                    S(TacticalStepType.Clear, s.Post3, TacticalMovementMode.Run, 0f, s.Entry),
                    Hold(s.Post3)),
                Role(4, BotRole.Flex, Move(s.LaneA3),
                    S(TacticalStepType.Clear, s.Entry, TacticalMovementMode.Run, 0f, s.Post2),
                    Hold(s.Entry))));

            plans.Add(Plan("retake_fast_" + s.Name, "Fast retake " + s.Name,
                MatchSide.Defense, s.Site, TacticPhase.Retake,
                TacticCategory.Retake, 0.85f, 1, 0.9f, 0.2f, 0.75f, -1f, Any,
                "No regroup: nearest bots go now, fake defuse possible " +
                "when the clock allows it.",
                Role(0, BotRole.Defuser, Move(s.RetakeDoor),
                    S(TacticalStepType.Execute, s.Entry),
                    S(TacticalStepType.Defuse, s.Defuse2)),
                Role(1, BotRole.Entry, Move(s.RetakeDoor),
                    S(TacticalStepType.Clear, s.High, TacticalMovementMode.Run, 0f, s.Back)),
                Role(2, BotRole.Trade, S(TacticalStepType.Trade, s.Entry),
                    Hold(s.Entry)),
                Role(3, BotRole.Support, Move(s.LaneB2), Hold(s.Post3)),
                Role(4, BotRole.Flex, Move(s.LaneA3), Hold(s.Entry))));
        }

        // ---- personalities and difficulties -----------------------------------------

        private static BotPersonality Personality(string id, string name,
            float aggression, float patience, float independence,
            float alertness, float save, BotRole role, string notes)
        {
            BotPersonality p = ScriptableObject.CreateInstance<BotPersonality>();
            p.Id = id; p.DisplayName = name; p.Aggression = aggression;
            p.Patience = patience; p.Independence = independence;
            p.Alertness = alertness; p.SaveTendency = save;
            p.PreferredRole = role; p.Notes = notes;
            return p;
        }

        private static AIDifficultyPreset Difficulty(string id,
            TacticalDifficultyTier tier, float comm, float sync,
            float mistake, float rotateThreshold, float rotateDelay,
            float trade, float quiet, float retakeSync,
            float saveAccuracy, float fakeDefuse, float clear,
            float preAimError, float prefireThreshold,
            float prefire, float crossfire, float simultaneous,
            float clutch, float reloadPunish, float reposition,
            float fakeResistance, float hesitation, float lowHealth,
            float bait)
        {
            AIDifficultyPreset d =
                ScriptableObject.CreateInstance<AIDifficultyPreset>();
            d.Id = id; d.DisplayName = id; d.Tier = tier;
            // Aim mirror only; Master/Apex brains do not imply aim.
            d.Choice = tier <= TacticalDifficultyTier.Expert
                ? (BotDifficultyChoice)(int)tier
                : BotDifficultyChoice.Expert;
            d.CommDelaySeconds = comm; d.SyncErrorSeconds = sync;
            d.MistakeProbability = mistake;
            d.RotateConfirmationThreshold = rotateThreshold;
            d.RotateDelaySeconds = rotateDelay; d.TradeProbability = trade;
            d.QuietMovementProbability = quiet;
            d.RetakeSyncProbability = retakeSync;
            d.SaveAccuracy = saveAccuracy;
            d.FakeDefuseProbability = fakeDefuse;
            d.ClearCheckProbability = clear;
            d.PreAimErrorDegrees = preAimError;
            d.PrefireBeliefThreshold = prefireThreshold;
            d.PrefireProbability = prefire;
            d.CrossfireProbability = crossfire;
            d.SimultaneousSwingProbability = simultaneous;
            d.ClutchIsolateProbability = clutch;
            d.ReloadPunishProbability = reloadPunish;
            d.RepositionAfterKillProbability = reposition;
            d.FakeResistanceProbability = fakeResistance;
            d.HesitationSeconds = hesitation;
            d.LowHealthRetreatProbability = lowHealth;
            d.BaitPeekProbability = bait;
            // Tier ladder (Easy..Apex), estimates: better brains settle
            // faster and reload earlier instead of dry-peeking.
            float[] settle = { 2.6f, 2.0f, 1.6f, 1.4f, 1.2f, 0.8f };
            float[] reloadAt = { 0.10f, 0.20f, 0.30f, 0.35f, 0.40f, 0.45f };
            // Estimated (b21): every tier jump-peeks sometimes. b19
            // shipped Easy/Medium 0 and Medium is the default match
            // difficulty, so default bots literally never jumped -
            // the user's "never seen a bot jump". Per cooldown-window
            // roll, not per tick.
            float[] jumpPeek = { 0.02f, 0.05f, 0.08f, 0.11f, 0.13f, 0.16f };
            int ti = Mathf.Clamp((int)tier, 0, 5);
            d.PlacementSettleSeconds = settle[ti];
            d.ReloadMagazineFraction = reloadAt[ti];
            d.JumpPeekProbability = jumpPeek[ti];
            // wallbangSkill ladder (specification): Easy never,
            // Apex 85%. BotWallbangLogic.SkillForTier restates it;
            // tests pin preset and table together.
            d.WallbangSkillProbability =
                BotWallbangLogic.SkillForTier(tier);
            return d;
        }

        public static List<TacticPlan> CreatePlans()
        {
            List<TacticPlan> plans = new List<TacticPlan>();
            AddAttack(plans, A, B);
            AddAttack(plans, B, A);
            AddDefence(plans);
            AddPostPlantAndRetake(plans, A);
            AddPostPlantAndRetake(plans, B);
            return plans;
        }

        public static List<BotPersonality> CreatePersonalities()
        {
            return new List<BotPersonality>
            {
                Personality("entry", "Entry", 0.9f, 0.25f, 0.35f, 0.6f, 0.25f,
                    BotRole.Entry, "First through the door, trades be damned."),
                Personality("anchor", "Patient anchor", 0.3f, 0.9f, 0.3f, 0.8f,
                    0.6f, BotRole.Anchor, "Holds the angle, plays the clock."),
                Personality("lurker", "Lurker", 0.45f, 0.85f, 0.95f, 0.7f, 0.55f,
                    BotRole.Lurker, "Quiet, late, behind the rotation."),
                Personality("support", "Team support", 0.5f, 0.6f, 0.15f, 0.75f,
                    0.5f, BotRole.Support, "Always the second man, always trading."),
                Personality("saver", "Cautious saver", 0.2f, 0.75f, 0.5f, 0.85f,
                    0.95f, BotRole.Flex, "Keeps the rifle when the round is gone."),
                Personality("flex", "Flex", 0.6f, 0.5f, 0.55f, 0.65f, 0.45f,
                    BotRole.Rotator, "Mid, rotations, whatever the round needs.")
            };
        }

        /// <summary>The spec table, estimates. Easy..Expert as
        /// shipped; Master/Apex (patch v2 item 3.3): comm delay
        /// 0.30/0.20 s, arrival deviation +/-0.5/0.3 s, mistake
        /// 1.5/0.5 %, trade 95/98 %, retake sync 95/98 %, quiet
        /// 95/98 %, rotation threshold 1.00/1.15 on the RotateEvidence
        /// scale (one visual = 0.70, so neither rotates on a single
        /// sighting, let alone a sound; confirmation or a death is
        /// required - that is the fake resistance, with the residual
        /// probability on top). Behaviour columns (crossfire,
        /// simultaneous swing, clutch isolation, reload punish,
        /// reposition after kill, bait peeks) climb the same ladder.
        /// Same sensors at every tier.</summary>
        public static List<AIDifficultyPreset> CreateDifficulties()
        {
            return new List<AIDifficultyPreset>
            {
                Difficulty("Easy", TacticalDifficultyTier.Easy,
                    1.2f, 5f, 0.25f, 0.35f, 2.5f, 0.40f, 0.20f, 0.15f,
                    0.45f, 0.05f, 0.50f,
                    14f, 0.95f, 0.02f, 0.10f, 0.08f, 0.15f, 0.03f,
                    0.12f, 0.05f, 0.90f, 0.15f, 0.08f),
                Difficulty("Medium", TacticalDifficultyTier.Medium,
                    0.9f, 3f, 0.15f, 0.55f, 1.5f, 0.60f, 0.45f, 0.40f,
                    0.65f, 0.15f, 0.70f,
                    10f, 0.90f, 0.05f, 0.22f, 0.18f, 0.25f, 0.08f,
                    0.22f, 0.15f, 0.65f, 0.25f, 0.15f),
                Difficulty("Hard", TacticalDifficultyTier.Hard,
                    0.6f, 1.5f, 0.07f, 0.75f, 0.8f, 0.80f, 0.70f, 0.70f,
                    0.85f, 0.30f, 0.88f,
                    6f, 0.85f, 0.10f, 0.40f, 0.35f, 0.40f, 0.20f,
                    0.38f, 0.35f, 0.45f, 0.40f, 0.28f),
                Difficulty("Expert", TacticalDifficultyTier.Expert,
                    0.4f, 0.7f, 0.03f, 0.90f, 0.4f, 0.92f, 0.90f, 0.90f,
                    0.95f, 0.45f, 0.97f,
                    3.5f, 0.80f, 0.16f, 0.58f, 0.55f, 0.55f, 0.38f,
                    0.55f, 0.55f, 0.30f, 0.55f, 0.42f),
                Difficulty("Master", TacticalDifficultyTier.Master,
                    0.30f, 0.5f, 0.015f, 1.00f, 0.25f, 0.95f, 0.95f,
                    0.95f, 0.97f, 0.50f, 0.98f,
                    2.2f, 0.75f, 0.22f, 0.72f, 0.72f, 0.68f, 0.55f,
                    0.68f, 0.72f, 0.20f, 0.68f, 0.55f),
                Difficulty("Apex", TacticalDifficultyTier.Apex,
                    0.20f, 0.3f, 0.005f, 1.15f, 0.15f, 0.98f, 0.98f,
                    0.98f, 0.99f, 0.55f, 0.99f,
                    1.4f, 0.70f, 0.28f, 0.85f, 0.88f, 0.80f, 0.72f,
                    0.80f, 0.88f, 0.12f, 0.80f, 0.68f)
            };
        }

        /// <summary>Full in-memory catalog (no analysis matrix: that is
        /// measured by the Editor analyzer or honestly absent).</summary>
        public static TacticalCatalog CreateRuntimeCatalog()
        {
            TacticalCatalog catalog =
                ScriptableObject.CreateInstance<TacticalCatalog>();
            catalog.Plans = CreatePlans();
            catalog.Personalities = CreatePersonalities();
            catalog.DifficultyPresets = CreateDifficulties();
            return catalog;
        }
    }
}
