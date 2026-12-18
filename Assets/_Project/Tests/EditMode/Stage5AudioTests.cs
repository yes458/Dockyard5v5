using System.Collections.Generic;
using FpsTraining.Maps;
using FpsTraining.Match;
using FpsTraining.Stage5;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Stage-5D audio, the part EditMode can honestly judge: the voice
    /// allocator, group gains, the duck envelope, occlusion switch,
    /// near/far layers, reverb spaces, the device's four beep tiers
    /// driven through the real SpikeController, quiet movement raising
    /// no step, and the review's hard gate - a full, protected pool
    /// cannot stop a gameplay event reaching hearing or subscribers.
    /// Nothing here proves a sound is pleasant, a filter sounds like a
    /// wall, or 40 sources are 40 real voices; those are real-machine
    /// listening and the AudioConfiguration log.
    /// </summary>
    public sealed class Stage5AudioTests
    {
        [TearDown]
        public void TearDown()
        {
            AudioEventBus5.ClearSubscribersForTests();
        }

        [Test]
        public void PoolIs40AndLowestOldestIsStolenFirst()
        {
            Assert.AreEqual(40, AudioTuning5.MaxVoices);
            VoiceAllocator5 a = new VoiceAllocator5(40);
            for (int i = 0; i < 40; i++)
                Assert.AreEqual(i, a.Acquire(AudioPriority5.Normal,
                    false, i * 0.1f));
            Assert.AreEqual(40, a.BusyCount);
            // Full: a critical beep takes the oldest normal voice.
            Assert.AreEqual(0, a.Acquire(AudioPriority5.Critical, true, 10f));
            // A low impact may not cut anything that matters more.
            Assert.AreEqual(-1, a.Acquire(AudioPriority5.Low, false, 10f));
            // Free one low slot in, then a normal sound steals the low
            // one even though normal voices are older.
            a.Release(5);
            Assert.AreEqual(5, a.Acquire(AudioPriority5.Low, false, 10f));
            Assert.AreEqual(5, a.Acquire(AudioPriority5.Normal, false, 10.2f));
        }

        [Test]
        public void ProtectedAndNewbornVoicesAreNeverStolen()
        {
            VoiceAllocator5 a = new VoiceAllocator5(3);
            a.Acquire(AudioPriority5.Critical, true, 0f);   // beep
            a.Acquire(AudioPriority5.Ambience, true, 0f);   // wind loop
            a.Acquire(AudioPriority5.High, false, 1f);
            // Equal importance, younger than the minimum: refused.
            Assert.AreEqual(-1, a.Acquire(AudioPriority5.High, false,
                1f + AudioTuning5.MinVoiceSeconds * 0.5f));
            // Older than the minimum: the unprotected voice goes, the
            // protected beep and loop stay.
            Assert.AreEqual(2, a.Acquire(AudioPriority5.High, false, 2f));
            Assert.IsTrue(a.Get(0).Protected);
            Assert.IsTrue(a.Get(1).Protected);
        }

        [Test]
        public void GroupGainsFollowSettingsWithoutSquaringMaster()
        {
            Stage5Settings s = new Stage5Settings
            {
                MasterVolume = 0.5f, SfxVolume = 0.8f, UiVolume = 0.3f,
                AmbienceVolume = 0.6f, MusicVolume = 0.4f,
                FootstepBoost = 0f
            };
            // Master is AudioListener.volume, never multiplied here.
            Assert.AreEqual(0.8f, AudioTuning5.GroupGain(
                AudioGroup5.Weapons, s), 0.0001f);
            Assert.AreEqual(0.8f, AudioTuning5.GroupGain(
                AudioGroup5.Spike, s), 0.0001f);
            Assert.AreEqual(0.8f, AudioTuning5.GroupGain(
                AudioGroup5.Cues, s), 0.0001f);
            Assert.AreEqual(0.3f, AudioTuning5.GroupGain(
                AudioGroup5.Ui, s), 0.0001f);
            Assert.AreEqual(0.6f, AudioTuning5.GroupGain(
                AudioGroup5.Ambience, s), 0.0001f);
            Assert.AreEqual(0.4f, AudioTuning5.GroupGain(
                AudioGroup5.Music, s), 0.0001f);
            s.FootstepBoost = 1f;
            Assert.AreEqual(0.8f * 1.8f, AudioTuning5.GroupGain(
                AudioGroup5.Footsteps, s), 0.0001f);
            s.SfxVolume = 0f;
            Assert.AreEqual(0f, AudioTuning5.GroupGain(
                AudioGroup5.Footsteps, s), 0.0001f,
                "boost never resurrects a muted group");
        }

        [Test]
        public void BeepFourTiersMatchSpikeConfigThroughRealController()
        {
            SpikeConfig config = SpikeConfig.CreateDefault();
            try
            {
                SpikeController s = new SpikeController(config, 128);
                s.Reset(0);
                List<int> tiers = new List<int>();
                List<int> at = new List<int>();
                s.Beeped += tier =>
                {
                    tiers.Add(tier);
                    at.Add(s.LastBeepElapsedTicks);
                };
                for (int i = 0; i < 512; i++)
                {
                    Assert.IsTrue(s.SubmitPlant(0, true, 0,
                        Vector3.zero, 100000));
                    s.Tick();
                }
                Assert.AreEqual(SpikePhase.Planted, s.Phase);
                for (int i = 0; i < 6000 && s.Phase == SpikePhase.Planted; i++)
                    s.Tick();
                // Tier boundaries are the config's, to the tick.
                Assert.AreEqual(0, s.TierAt(25 * 128 - 1));
                Assert.AreEqual(1, s.TierAt(25 * 128));
                Assert.AreEqual(2, s.TierAt(35 * 128));
                Assert.AreEqual(3, s.TierAt(40 * 128));
                bool[] seen = new bool[4];
                for (int i = 0; i < tiers.Count; i++)
                {
                    seen[tiers[i]] = true;
                    if (i + 1 < tiers.Count && tiers[i + 1] == tiers[i])
                        Assert.AreEqual(
                            Mathf.RoundToInt(128f /
                                config.BeepRatesPerSecond[tiers[i]]),
                            at[i + 1] - at[i],
                            "tier " + tiers[i] + " interval");
                }
                Assert.IsTrue(seen[0] && seen[1] && seen[2] && seen[3],
                    "all four tiers actually beeped: " + tiers.Count);
            }
            finally { Object.DestroyImmediate(config); }
        }

        [Test]
        public void QuietMovementRaisesNoStepAndRunningDoes()
        {
            Assert.IsFalse(FootstepLogic.PlayerAudible(true, false, true),
                "walk held");
            Assert.IsFalse(FootstepLogic.PlayerAudible(true, true, false),
                "crouched");
            Assert.IsFalse(FootstepLogic.PlayerAudible(false, false, false),
                "airborne");
            Assert.IsTrue(FootstepLogic.PlayerAudible(true, false, false));
            float acc = 0f;
            for (int i = 0; i < 1280; i++)
                Assert.IsFalse(FootstepLogic.Advance(ref acc, 0.02f,
                    false, FootstepLogic.PlayerStrideMetres),
                    "ten seconds of quiet movement, no event");
            bool stepped = false;
            for (int i = 0; i < 128 && !stepped; i++)
                stepped = FootstepLogic.Advance(ref acc, 0.042f, true,
                    FootstepLogic.PlayerStrideMetres);
            Assert.IsTrue(stepped, "running steps within a second");
            // Presentation gate = bot hearing radius, pinned.
            Assert.AreEqual(20f, AudioTuning5.FootstepHearingMetres);
            Assert.AreEqual(13f, AudioTuning5.ReloadHearingMetres);
        }

        [Test]
        public void ExplosionDuckDropsHoldsAndRecoversToExactlyOne()
        {
            Assert.AreEqual(1f, AudioTuning5.DuckEnvelope(-1f));
            Assert.AreEqual(AudioTuning5.DuckGain, AudioTuning5.DuckEnvelope(
                AudioTuning5.DuckAttackSeconds + 0.01f), 0.0001f);
            float mid = AudioTuning5.DuckEnvelope(
                AudioTuning5.DuckAttackSeconds +
                AudioTuning5.DuckHoldSeconds +
                AudioTuning5.DuckRecoverSeconds * 0.5f);
            Assert.Greater(mid, AudioTuning5.DuckGain);
            Assert.Less(mid, 1f);
            Assert.AreEqual(1f, AudioTuning5.DuckEnvelope(
                AudioTuning5.DuckAttackSeconds +
                AudioTuning5.DuckHoldSeconds +
                AudioTuning5.DuckRecoverSeconds + 0.01f));
            Assert.IsFalse(AudioTuning5.DuckedByExplosion(AudioGroup5.Spike));
            Assert.IsFalse(AudioTuning5.DuckedByExplosion(AudioGroup5.Ui));
            Assert.IsFalse(AudioTuning5.DuckedByExplosion(AudioGroup5.Cues));
            Assert.IsTrue(AudioTuning5.DuckedByExplosion(AudioGroup5.Weapons));
            Assert.IsTrue(AudioTuning5.DuckedByExplosion(AudioGroup5.Ambience));
        }

        [Test]
        public void OcclusionSwitchOffMeansWallsDoNothing()
        {
            Assert.AreEqual(1f, AudioTuning5.OcclusionGain(false, true));
            Assert.AreEqual(AudioTuning5.OpenCutoffHz,
                AudioTuning5.OcclusionCutoff(false, true));
            Assert.AreEqual(1f, AudioTuning5.OcclusionGain(true, false));
            Assert.Less(AudioTuning5.OcclusionGain(true, true), 1f);
            Assert.Less(AudioTuning5.OcclusionCutoff(true, true), 2000f);
        }

        [Test]
        public void HearingIsIsolatedFromPoolVolumeAndOcclusion()
        {
            // A pool so full and protected that nothing can play, a
            // muted mix and occlusion on: the event must still reach
            // the authoritative handler first and subscribers after,
            // with its radius untouched.
            VoiceAllocator5 a = new VoiceAllocator5(40);
            for (int i = 0; i < 40; i++)
                a.Acquire(AudioPriority5.Critical, true, 0f);
            Assert.AreEqual(-1, a.Acquire(AudioPriority5.Critical, false, 9f));
            Stage5Settings muted = new Stage5Settings
            {
                MasterVolume = 0f, SfxVolume = 0f, AudioOcclusion = true
            };
            Assert.AreEqual(0f, AudioTuning5.GroupGain(
                AudioGroup5.Footsteps, muted));

            List<string> order = new List<string>();
            AudioGameEvent5 heard = new AudioGameEvent5();
            AudioEventBus5.Gameplay += e => order.Add("subscriber");
            AudioEventBus5.Gameplay += e =>
            {
                throw new System.Exception("a broken cue widget");
            };
            AudioEventBus5.Publish(new AudioGameEvent5
            {
                Position = new Vector3(3f, 0f, 4f), RadiusMetres = 20f,
                Source = ContactSource.AudioFootstep, OriginTeam = 1,
                EnemyContact = true
            }, e => { heard = e; order.Add("hearing"); });
            Assert.AreEqual(20f, heard.RadiusMetres);
            Assert.AreEqual(ContactSource.AudioFootstep, heard.Source);
            Assert.AreEqual(2, order.Count);
            Assert.AreEqual("hearing", order[0],
                "authoritative first, presentation after");
            Assert.AreEqual("subscriber", order[1],
                "a throwing subscriber takes nothing down with it");
        }

        [Test]
        public void GunLayersReverbSpacesAndSpatialModes()
        {
            float near, far;
            AudioTuning5.GunLayers(5f, out near, out far);
            Assert.AreEqual(1f, near); Assert.AreEqual(0f, far);
            AudioTuning5.GunLayers(60f, out near, out far);
            Assert.AreEqual(0f, near); Assert.AreEqual(1f, far);
            AudioTuning5.GunLayers(23.5f, out near, out far);
            Assert.AreEqual(0.5f, near, 0.001f);
            Assert.AreEqual(1f, near + far, 0.001f);

            Assert.AreEqual(ReverbSpace5.Corridor,
                AudioTuning5.SpaceFor(MapRegion.BTunnel));
            Assert.AreEqual(ReverbSpace5.Warehouse,
                AudioTuning5.SpaceFor(MapRegion.SiteB));
            Assert.AreEqual(ReverbSpace5.Open,
                AudioTuning5.SpaceFor(MapRegion.SiteA));

            float blend, spread;
            AudioTuning5.SpatialParameters(SpatialAudioMode.Headphones,
                out blend, out spread);
            Assert.AreEqual(1f, blend); Assert.AreEqual(0f, spread);
            AudioTuning5.SpatialParameters(SpatialAudioMode.Speakers,
                out blend, out spread);
            Assert.Less(blend, 1f); Assert.Greater(spread, 0f);
            // Unity virtualises by its own priority: critical first.
            Assert.Less(AudioTuning5.UnityPriority(AudioPriority5.Critical),
                AudioTuning5.UnityPriority(AudioPriority5.Low));
        }
    }
}
