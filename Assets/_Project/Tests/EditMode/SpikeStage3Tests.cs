using System;
using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>Stage-3 device logic: integer ticks, channels, checkpoint
    /// table, beeps, explosion table, same-tick arbitration, the round-end
    /// +300 ledger exactly once, seeded carrier, reset and hot-path GC.
    /// Expected numbers are hand-written from the user specification.</summary>
    public sealed class SpikeStage3Tests
    {
        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null) UnityEngine.Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        private SpikeConfig Cfg()
        {
            SpikeConfig c = SpikeConfig.CreateDefault();
            _made.Add(c);
            return c;
        }

        private SpikeController New(int carrier = 0)
        {
            SpikeController s = new SpikeController(Cfg(), 128);
            s.Reset(carrier);
            return s;
        }

        private MatchStateMachine NewMatch(out SpikeController spike,
            Action<SpikeConfig> tune = null, long seed = 424242L)
        {
            MatchConfig config = ScriptableObject.CreateInstance<MatchConfig>();
            EconomyConfig economy = EconomyConfig.CreateDefault();
            BuyCatalog catalog = BuyCatalog.CreateDefault();
            _made.Add(config); _made.Add(economy); _made.Add(catalog);
            SpikeConfig spikeConfig = Cfg();
            if (tune != null) tune(spikeConfig);
            spike = new SpikeController(spikeConfig, 128);
            MatchStateMachine match = new MatchStateMachine(config, economy,
                catalog, new MatchSettings { AutoBotPurchases = false, Seed = seed },
                null, spike);
            match.StartMatch();
            match.EndPhaseNow();
            return match;
        }

        private static void PlantChannel(SpikeController s, int ticks,
            int roundLeft = 100000)
        {
            for (int i = 0; i < ticks; i++)
            {
                Assert.IsTrue(s.SubmitPlant(s.CarrierPlayerId >= 0
                        ? s.CarrierPlayerId : s.ChannelPlayerId,
                    true, 0, Vector3.zero, roundLeft), "plant submit " + i);
                s.Tick();
            }
        }

        [Test]
        public void ConfigDefaultsAndTickConversion()
        {
            SpikeController s = New();
            Assert.AreEqual(512, s.PlantTicks);
            Assert.AreEqual(5760, s.DetonationTicks);
            Assert.AreEqual(896, s.DefuseTicks);
            Assert.AreEqual(448, s.CheckpointTicks);
            Assert.AreEqual(512, s.MinPlantRoundTicks);
            Assert.AreEqual(25f, s.Config.CoreRadiusMetres);
            Assert.AreEqual(35f, s.Config.OuterRadiusMetres);
            Assert.AreEqual(1.5f, s.Config.PickupRadiusMetres);
            Assert.AreEqual(2f, s.Config.DefuseRadiusMetres);
            Assert.AreEqual(30f, s.Config.ChannelSoundRadiusMetres);
            Assert.IsTrue(s.Config.DefuseWinsSameTick);
            Assert.IsEmpty(s.Config.Problems());
        }

        [Test]
        public void PlantTakesExactly512TicksAndReleaseClears()
        {
            SpikeController s = New();
            int cues = 0;
            s.ChannelStarted += (k, p, r) => cues++;
            PlantChannel(s, 511);
            Assert.AreEqual(SpikePhase.Planting, s.Phase);
            s.Tick(); // released
            Assert.AreEqual(SpikePhase.Carried, s.Phase);
            Assert.AreEqual(0, s.ChannelTicks);
            PlantChannel(s, 512);
            Assert.AreEqual(SpikePhase.Planted, s.Phase);
            Assert.AreEqual(5760, s.TicksRemaining, "plant tick does not burn fuse");
            Assert.AreEqual(2, cues, "every start cues, taps included");
            // One-tick tap also cues.
            SpikeController tap = New();
            int tapCues = 0;
            tap.ChannelStarted += (k, p, r) => tapCues++;
            tap.SubmitPlant(0, true, 0, Vector3.zero, 100000);
            tap.Tick();
            tap.Tick();
            Assert.AreEqual(1, tapCues);
        }

        [Test]
        public void PlantRefusalsZoneGroundClockCarrier()
        {
            SpikeController s = New();
            Assert.IsFalse(s.SubmitPlant(0, false, 0, Vector3.zero, 100000), "zone/ground/equipped");
            Assert.IsFalse(s.SubmitPlant(1, true, 0, Vector3.zero, 100000), "not carrier");
            Assert.IsFalse(s.SubmitPlant(0, true, 0, Vector3.zero, 511), "under 4.0s");
            Assert.IsTrue(s.SubmitPlant(0, true, 0, Vector3.zero, 512), "exactly 4.0s");
        }

        [Test]
        public void ExactlyFourSecondsLeftPlantsOnTimeoutTick()
        {
            SpikeController spike;
            MatchStateMachine match = NewMatch(out spike);
            int carrier = spike.CarrierPlayerId;
            while (match.RoundClockTicksRemaining > 512) match.Tick();
            Assert.AreEqual(MatchPhase.RoundLive, match.Phase);
            for (int i = 0; i < 512; i++)
            {
                Assert.IsTrue(spike.SubmitPlant(carrier, true, 0, Vector3.zero,
                    match.RoundClockTicksRemaining), "tick " + i);
                match.Tick();
            }
            Assert.AreEqual(SpikePhase.Planted, spike.Phase);
            Assert.AreEqual(MatchPhase.RoundLive, match.Phase, "not timed out");
            Assert.AreEqual(5760, spike.TicksRemaining);
        }

        [Test]
        public void TimeoutMidPlantIsUnplantedWhenMinimumLowered()
        {
            SpikeController spike;
            MatchStateMachine match = NewMatch(out spike,
                c => c.MinRoundSecondsToPlant = 0f);
            int carrier = spike.CarrierPlayerId;
            while (match.RoundClockTicksRemaining > 100) match.Tick();
            for (int i = 0; i < 100 && match.Phase == MatchPhase.RoundLive; i++)
            {
                spike.SubmitPlant(carrier, true, 0, Vector3.zero,
                    match.RoundClockTicksRemaining);
                match.Tick();
            }
            Assert.IsFalse(spike.IsPlanted);
            Assert.AreEqual(MatchRoundEndReason.TimeExpired, match.LastRound.Reason);
        }

        [Test]
        public void DefuseCheckpointTableExclusiveAndDeath()
        {
            int[] held = { 1, 447, 448, 600, 895 };
            int[] saved = { 0, 0, 448, 448, 448 };
            for (int c = 0; c < held.Length; c++)
            {
                SpikeController s = New();
                s.Plant(0, 0, 100000);
                for (int i = 0; i < held[c]; i++)
                {
                    Assert.IsTrue(s.SubmitDefuse(100, true, true, 1f));
                    Assert.IsFalse(s.SubmitDefuse(101, true, true, 1f), "exclusive");
                    s.Tick();
                }
                s.Tick(); // release
                Assert.AreEqual(saved[c], s.DefuseSavedTicks, "held " + held[c]);
            }
            // Resume from checkpoint needs only the other half; death same rule.
            SpikeController d = New();
            d.Plant(0, 0, 100000);
            for (int i = 0; i < 500; i++) { d.SubmitDefuse(100, true, true, 1f); d.Tick(); }
            d.NotifyPlayerDied(100, Vector3.zero);
            Assert.AreEqual(448, d.DefuseSavedTicks);
            bool resumed = false;
            d.ChannelStarted += (k, p, r) => resumed = r;
            for (int i = 0; i < 447; i++) { d.SubmitDefuse(101, true, true, 1f); d.Tick(); }
            Assert.IsTrue(resumed, "half cue");
            Assert.AreEqual(SpikePhase.Planted, d.Phase);
            d.SubmitDefuse(101, true, true, 1f); d.Tick();
            Assert.AreEqual(SpikePhase.Defused, d.Phase);
            // Out of radius / attacker refused, radius re-checked per tick.
            SpikeController e = New();
            e.Plant(0, 0, 100000);
            Assert.IsFalse(e.SubmitDefuse(100, true, true, 2.01f));
            Assert.IsFalse(e.SubmitDefuse(0, false, true, 1f));
            e.SubmitDefuse(100, true, true, 1f); e.Tick();
            Assert.IsFalse(e.SubmitDefuse(100, true, true, 3f));
            e.Tick();
            Assert.AreEqual(SpikeChannel.None, e.ActiveChannel, "pushed out breaks");
        }

        [Test]
        public void SameTickDefuseVsDetonationBothWaysOnce()
        {
            for (int mode = 0; mode < 2; mode++)
            {
                SpikeConfig config = Cfg();
                config.DefuseWinsSameTick = mode == 0;
                SpikeController s = new SpikeController(config, 128);
                s.Reset(0);
                s.Plant(0, 0, 896); // fuse and defuse end together
                for (int i = 0; i < 896; i++)
                {
                    s.SubmitDefuse(100, true, true, 1f);
                    s.Tick();
                }
                Assert.AreEqual(mode == 0 ? SpikePhase.Defused : SpikePhase.Exploded,
                    s.Phase, "mode " + mode);
            }
        }

        [Test]
        public void BeepScheduleTiers()
        {
            SpikeController s = New();
            List<int> at = new List<int>();
            s.Beeped += tier => at.Add(s.LastBeepElapsedTicks);
            s.Plant(0, 0, 5760);
            for (int i = 0; i < 5760; i++) s.Tick();
            Assert.AreEqual(SpikePhase.Exploded, s.Phase);
            Assert.AreEqual(128, at[0], "first beep 1s after plant");
            Assert.Contains(25 * 128, at);
            Assert.Contains(25 * 128 + 64, at, "2/s after 25");
            Assert.Contains(35 * 128, at);
            Assert.Contains(35 * 128 + 32, at, "4/s after 35");
            Assert.Contains(40 * 128, at);
            Assert.Contains(40 * 128 + 16, at, "8/s after 40");
            // 1..25 by1 (25) +25.5..35 by2 (20) +35.25..40 by4 (20)
            // +40.125..44.875 by8 (39); detonation tick never beeps.
            Assert.AreEqual(104, at.Count);
            Assert.AreEqual(45 * 128 - 16, at[at.Count - 1]);
        }

        [Test]
        public void DropPickupDefenderNeverAndFallReturn()
        {
            SpikeController s = New();
            Assert.IsTrue(s.VoluntaryDrop(0, new Vector3(1f, 0f, 2f)));
            Assert.IsFalse(s.TryPickup(100, false, true, 0.5f), "defender never");
            Assert.IsFalse(s.TryPickup(1, true, true, 1.51f));
            Assert.IsFalse(s.TryPickup(1, true, false, 0.5f), "dead");
            Assert.IsTrue(s.TryPickup(1, true, true, 1.5f));
            s.NotifyPlayerDied(1, new Vector3(3f, -9f, 3f));
            Assert.AreEqual(SpikePhase.Dropped, s.Phase);
            s.ReturnDroppedTo(Vector3.zero);
            Assert.AreEqual(Vector3.zero, s.DevicePosition);
        }

        [Test]
        public void ExplosionDamageTableAndAttribution()
        {
            SpikeController s = New();
            Assert.AreEqual(300, s.DamageAt(0f));
            Assert.AreEqual(300, s.DamageAt(25f));
            Assert.AreEqual(150, s.DamageAt(30f));
            Assert.AreEqual(0, s.DamageAt(35f));
            Assert.AreEqual(0, s.DamageAt(60f));
            SpikeController spike;
            MatchStateMachine match = NewMatch(out spike);
            spike.Plant(0, spike.CarrierPlayerId, 100000);
            PlayerState victim = match.PlayerById(100);
            victim.ArmorValue = 50;
            DamageOutcome o = match.ApplyDamage(-1, 100, 100, 50, "Spike",
                false, Vector3.zero);
            Assert.IsTrue(o.Died);
            Assert.AreEqual(-1, o.Kill.KillerId);
            Assert.AreEqual("Spike", o.Kill.WeaponId);
            for (int i = 0; i < match.Players.Count; i++)
                Assert.AreEqual(0, match.Players[i].RoundKills, "no personal kill");
        }

        [Test]
        public void PlantMoneyOnceAtRoundEndAllAttackers()
        {
            SpikeController spike;
            MatchStateMachine match = NewMatch(out spike);
            int carrier = spike.CarrierPlayerId;
            for (int i = 0; i < 512; i++)
            {
                spike.SubmitPlant(carrier, true, 0, Vector3.zero,
                    match.RoundClockTicksRemaining);
                match.Tick();
            }
            int creditsAtPlant = match.PlayerById(carrier).Credits;
            Assert.AreEqual(800, creditsAtPlant, "marked, not instantly paid");
            match.DebugDetonate();
            Assert.IsTrue(match.Adjudicate());
            Assert.IsFalse(match.Adjudicate(), "settled once");
            Assert.AreEqual(1, match.History.Count);
            for (int i = 0; i < match.LastIncome.Count; i++)
            {
                PlayerState p = match.PlayerById(match.LastIncome[i].PlayerId);
                Assert.AreEqual(p.Side == MatchSide.Attack ? 300 : 0,
                    match.LastIncome[i].PlantCredits, "player " + p.PlayerId);
                Assert.AreEqual(0, match.LastIncome[i].DefuseCredits);
            }
            match.EndPhaseNow(); // next buy pays the ledger
            // Winner 3000 + plant 300 on 800, no second 300 anywhere.
            Assert.AreEqual(4100, match.PlayerById(carrier).Credits);
        }

        [Test]
        public void AttackersDeadPlantedContinuesAndExplosionKillsLastDefender()
        {
            SpikeController spike;
            MatchStateMachine match = NewMatch(out spike);
            spike.Plant(0, spike.CarrierPlayerId, 100000);
            for (int i = 0; i < 5; i++)
                match.ReportDeath(i, 100, "Vandal", Vector3.zero);
            Assert.IsFalse(match.Adjudicate(), "planted plays on");
            for (int i = 101; i < 105; i++)
                match.ReportDeath(i, -1, "", Vector3.zero);
            // Explosion kills the last defender: detonation outranks elimination.
            match.ApplyDamage(-1, 100, 100, 0, "Spike", false, Vector3.zero);
            spike.Detonate();
            Assert.IsTrue(match.Adjudicate());
            Assert.AreEqual(MatchRoundEndReason.Detonation, match.LastRound.Reason);
            Assert.AreEqual(1, match.History.Count);
        }

        [Test]
        public void DeathSameTickCancelsPlantAndDrops()
        {
            SpikeController spike;
            MatchStateMachine match = NewMatch(out spike);
            int carrier = spike.CarrierPlayerId;
            for (int i = 0; i < 511; i++)
            {
                spike.SubmitPlant(carrier, true, 0, Vector3.zero,
                    match.RoundClockTicksRemaining);
                match.Tick();
            }
            match.ReportDeath(carrier, 100, "Vandal", new Vector3(2f, 0f, 2f));
            match.Tick();
            Assert.AreEqual(SpikePhase.Dropped, spike.Phase);
            Assert.IsFalse(spike.IsPlanted);
        }

        [Test]
        public void SeededCarrierResetAndHalfTransfer()
        {
            SpikeController a, b;
            MatchStateMachine m1 = NewMatch(out a);
            MatchStateMachine m2 = NewMatch(out b);
            Assert.AreEqual(a.CarrierPlayerId, b.CarrierPlayerId, "same seed");
            a.Plant(0, a.CarrierPlayerId, 1000);
            for (int i = 0; i < 500; i++) { a.SubmitDefuse(100, true, true, 1f); a.Tick(); }
            a.Tick();
            m1.DebugDetonate(); m1.Adjudicate(); m1.EndPhaseNow();
            Assert.AreEqual(SpikePhase.Carried, a.Phase);
            Assert.AreEqual(0, a.DefuseSavedTicks);
            Assert.AreEqual(0, a.TicksRemaining);
            Assert.IsFalse(a.HasPosition);
            // Half: carrier is on the new attacking side.
            Assert.IsTrue(m1.SkipToHalftime());
            m1.EndPhaseNow();
            Assert.AreEqual(MatchSide.Attack,
                m1.PlayerById(a.CarrierPlayerId).Side);
            Assert.IsNotNull(m2);
        }

        [Test]
        public void StubToggleAndModelBudget()
        {
            SpikeController spike;
            MatchStateMachine match = NewMatch(out spike);
            int carrier = spike.CarrierPlayerId;
            Assert.IsTrue(match.ReplaceSpike(new SpikeStub()));
            Assert.AreEqual(carrier, match.Spike.CarrierPlayerId);
            Assert.IsTrue(match.ReplaceSpike(spike));
            Assert.AreEqual(carrier, spike.CarrierPlayerId);
            int tris = SpikeArt.TriangleCount;
            Assert.GreaterOrEqual(tris, 800, "tris " + tris);
            Assert.LessOrEqual(tris, 2000, "tris " + tris);
            Assert.AreEqual(1, SpikeArt.DeviceMesh().subMeshCount);
        }

        [Test]
        public void CountingConvention511_512_513And447_448_449()
        {
            // First held tick advances 1: 511 not planted, 512 planted,
            // 513th submission is a planted device, not a new channel.
            SpikeController s = New();
            PlantChannel(s, 511);
            Assert.AreEqual(511, s.ChannelTicks);
            PlantChannel(s, 1);
            Assert.AreEqual(SpikePhase.Planted, s.Phase);
            Assert.IsFalse(s.SubmitPlant(0, true, 0, Vector3.zero, 100000));
            // Death tick never advances: dying on the would-be 448th tick
            // clears, after 448/449 held ticks the checkpoint stays 448.
            int[] held = { 447, 448, 449 };
            int[] saved = { 0, 448, 448 };
            for (int c = 0; c < 3; c++)
            {
                SpikeController d = New();
                d.Plant(0, 0, 100000);
                for (int i = 0; i < held[c]; i++)
                {
                    d.SubmitDefuse(100, true, true, 1f);
                    d.Tick();
                }
                d.NotifyPlayerDied(100, Vector3.zero);
                Assert.AreEqual(saved[c], d.DefuseSavedTicks, "held " + held[c]);
                // Next tick another defender may apply.
                Assert.IsTrue(d.SubmitDefuse(101, true, true, 1f));
            }
            // Same-tick applicants: lowest id, stale token rejected.
            SpikeController e = New();
            e.Plant(0, 0, 100000);
            e.SubmitDefuse(103, true, true, 1f);
            e.SubmitDefuse(101, true, true, 1f);
            Assert.IsFalse(e.SubmitDefuse(104, true, true, 1f));
            e.Tick();
            Assert.AreEqual(101, e.ChannelPlayerId);
            Assert.IsFalse(e.CancelChannelOf(101, e.Generation - 1), "stale");
            Assert.IsTrue(e.CancelChannelOf(101, e.Generation));
            // Debug plant uses the same latch/ledger as a channel plant.
            Assert.IsTrue(e.TeamPlantedLatch);
        }

        [Test]
        public void HotPathZeroGc()
        {
            SpikeConfig config = Cfg();
            config.DetonationSeconds = 10000f;
            SpikeController s = new SpikeController(config, 128);
            s.Reset(0);
            s.Plant(0, 0, 1000000);
            for (int i = 0; i < 128; i++) s.Tick();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++) s.Tick();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated, "10000 planted ticks");
        }
    }
}
