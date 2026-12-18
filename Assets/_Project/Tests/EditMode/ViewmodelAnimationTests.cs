using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The viewmodel animation contract, against the real Config assets.
    /// Combat-locked clips are the WeaponData numbers themselves (the
    /// specification allows 0.05 s; these assert far tighter), the bolt
    /// spans the shot interval, Fire is bounded and restarted, the quiet
    /// walk is near still, ADS attenuates, and the effect caps clamp.
    /// Nothing here can prove a model looks right or an arm does not
    /// clip - that is the capture matrix and a human, on the laptop.
    /// </summary>
    public sealed class ViewmodelAnimationTests
    {
        private static readonly string[] Names =
            { "Vandal", "Phantom", "Operator", "Ghost", "Sheriff", "Knife" };

        private static WeaponData Load(int i) { return DamageSystemTests.Load(Names[i]); }

        [Test]
        public void CombatLockedDurationsAreTheAssetNumbers()
        {
            float[] reload = { 2.5f, 2.25f, 3.7f, 1.5f, 2.25f };
            float[] equip = { 1.0f, 1.0f, 1.5f, 0.75f, 0.75f };
            for (int i = 0; i < 5; i++)
            {
                WeaponData d = Load(i);
                Assert.AreEqual(reload[i], ViewmodelAnimationLogic.Duration(
                    ViewmodelAnimationKind.Reload, d), 0.001f, Names[i]);
                Assert.AreEqual(reload[i], ViewmodelAnimationLogic.Duration(
                    ViewmodelAnimationKind.ReloadEmpty, d), 0.001f, Names[i]);
                Assert.AreEqual(equip[i], ViewmodelAnimationLogic.Duration(
                    ViewmodelAnimationKind.Equip, d), 0.001f, Names[i]);
                Assert.AreEqual(d.AdsTime, ViewmodelAnimationLogic.Duration(
                    ViewmodelAnimationKind.Ads, d), 0.001f, Names[i]);
                // The specification's own tolerance, stated once.
                Assert.Less(Mathf.Abs(ViewmodelAnimationLogic.Duration(
                    ViewmodelAnimationKind.Reload, d) - d.ReloadTime), 0.05f);
            }
        }

        [Test]
        public void OperatorBoltSpansTheShotIntervalAndClosesInTime()
        {
            WeaponData d = Load(ViewmodelAnimationLogic.Operator);
            Assert.AreEqual(d.FireInterval, ViewmodelAnimationLogic.Duration(
                ViewmodelAnimationKind.Bolt, d), 0.001f);
            Assert.AreEqual(0f, ViewmodelAnimationLogic.BoltTravel(0f), 0.001f);
            Assert.AreEqual(1f, ViewmodelAnimationLogic.BoltTravel(0.5f), 0.001f);
            Assert.AreEqual(0f, ViewmodelAnimationLogic.BoltTravel(0.95f), 0.001f);
            Assert.AreEqual(0f, ViewmodelAnimationLogic.Duration(
                ViewmodelAnimationKind.Bolt, Load(0)), 0.001f);
        }

        [Test]
        public void KnifeDurationsObeyTheCombatData()
        {
            WeaponData d = Load(ViewmodelAnimationLogic.Knife);
            // Specified 0.5-0.75 s equip, asset says 1.0 s and that second
            // is when it may swing: the data wins, on the record.
            Assert.AreEqual(d.EquipTime, ViewmodelAnimationLogic.Duration(
                ViewmodelAnimationKind.Equip, d), 0.001f);
            Assert.AreEqual(0.4f, ViewmodelAnimationLogic.Duration(
                ViewmodelAnimationKind.KnifeLight, d), 0.001f);
            float heavy = ViewmodelAnimationLogic.Duration(
                ViewmodelAnimationKind.KnifeHeavy, d);
            Assert.AreEqual(0.8f, heavy, 0.001f);
            Assert.LessOrEqual(heavy, d.HeavyAttackInterval);
        }

        [Test]
        public void HolsterNeverMakesASwitchSlower()
        {
            // Combat never sequences holster before equip; the clip is the
            // Viewer's, and even there it is shorter than the equip.
            for (int i = 0; i < 6; i++)
            {
                WeaponData d = Load(i);
                Assert.Less(ViewmodelAnimationLogic.Duration(
                    ViewmodelAnimationKind.Holster, d), d.EquipTime, Names[i]);
            }
        }

        [Test]
        public void FireIsShortBoundedAndEndsAtRest()
        {
            for (int i = 0; i < 5; i++)
            {
                WeaponData d = Load(i);
                float seconds = ViewmodelAnimationLogic.Duration(
                    ViewmodelAnimationKind.Fire, d);
                Assert.GreaterOrEqual(seconds, 0.08f, Names[i]);
                Assert.LessOrEqual(seconds, 0.25f, Names[i]);
                ViewmodelPose end = ViewmodelAnimationLogic.Sample(i,
                    ViewmodelAnimationKind.Fire, seconds, d);
                Assert.AreEqual(0f, end.Position.z, 0.002f, Names[i]);
                Assert.AreEqual(0f, end.Cycle, 0.01f, Names[i]);
                ViewmodelPose mid = ViewmodelAnimationLogic.Sample(i,
                    ViewmodelAnimationKind.Fire, seconds * 0.2f, d);
                Assert.Less(mid.Position.z, 0f, Names[i] + " kicks back");
            }
        }

        [Test]
        public void ReloadPhasesSwapOutOfSightAndEndSeated()
        {
            int[] magazineGuns = { 0, 1, 2, 3 };
            for (int g = 0; g < magazineGuns.Length; g++)
            {
                int i = magazineGuns[g];
                WeaponData d = Load(i);
                ViewmodelPose swap = ViewmodelAnimationLogic.Sample(i,
                    ViewmodelAnimationKind.Reload, d.ReloadTime * 0.45f, d);
                Assert.IsFalse(swap.MagazineVisible, Names[i]);
                ViewmodelPose end = ViewmodelAnimationLogic.Sample(i,
                    ViewmodelAnimationKind.ReloadEmpty, d.ReloadTime, d);
                Assert.IsTrue(end.MagazineVisible, Names[i]);
                Assert.AreEqual(0f, end.MagazineOut, 0.01f, Names[i]);
                Assert.AreEqual(0f, end.Cycle, 0.01f, Names[i]);
            }
            // The Sheriff has a cylinder, not a magazine.
            WeaponData sheriff = Load(ViewmodelAnimationLogic.Sheriff);
            ViewmodelPose open = ViewmodelAnimationLogic.Sample(4,
                ViewmodelAnimationKind.Reload, sheriff.ReloadTime * 0.5f, sheriff);
            Assert.Greater(open.CylinderOut, 0.9f);
            Assert.AreEqual(0f, open.MagazineOut, 0.001f);
            // Empty locks the action open through the swap.
            WeaponData vandal = Load(0);
            Assert.Greater(ViewmodelAnimationLogic.Sample(0,
                ViewmodelAnimationKind.ReloadEmpty, vandal.ReloadTime * 0.5f,
                vandal).Cycle, 0.9f);
        }

        [Test]
        public void ThemesPerformAndInspectEndsHome()
        {
            Assert.Greater(ViewmodelAnimationLogic.Sample(1,
                ViewmodelAnimationKind.Inspect, 1.2f, Load(1)).Theme.Wing, 0.5f);
            Assert.Greater(ViewmodelAnimationLogic.Sample(0,
                ViewmodelAnimationKind.Inspect, 1.5f, Load(0)).Theme.Sweep, 0.3f);
            Assert.Greater(ViewmodelAnimationLogic.Sample(4,
                ViewmodelAnimationKind.Inspect, 1.2f, Load(4)).CylinderDegrees, 300f);
            Assert.Greater(ViewmodelAnimationLogic.Sample(3,
                ViewmodelAnimationKind.Inspect, 1.15f, Load(3)).Theme.Sparkle, 0.4f);
            Assert.Greater(ViewmodelAnimationLogic.Sample(2,
                ViewmodelAnimationKind.Inspect, 1.5f, Load(2)).Theme.CircuitLit, 0.9f);
            // Knife ring inspect: whole turns, fingers closed at the catch.
            ViewmodelMotionTuning tuning = ViewmodelMotionTuning.Default;
            ViewmodelPose end = ViewmodelAnimationLogic.Sample(5,
                ViewmodelAnimationKind.Inspect, tuning.KnifeInspectSeconds, Load(5));
            Assert.AreEqual(-360f * tuning.KnifeInspectTurns, end.SpinDegrees, 1f);
            Assert.AreEqual(0f, end.FingerOpen, 0.05f);
            Assert.AreEqual(0f, end.LeftIkWeight, 0.001f);
        }

        [Test]
        public void ClipCatalogueMatchesTheWeapon()
        {
            Assert.IsFalse(ViewmodelAnimationLogic.Has(5,
                ViewmodelAnimationKind.Reload, Load(5)));
            Assert.IsFalse(ViewmodelAnimationLogic.Has(5,
                ViewmodelAnimationKind.Ads, Load(5)));
            Assert.IsTrue(ViewmodelAnimationLogic.Has(2,
                ViewmodelAnimationKind.Bolt, Load(2)));
            Assert.IsFalse(ViewmodelAnimationLogic.Has(0,
                ViewmodelAnimationKind.Bolt, Load(0)));
            Assert.IsTrue(ViewmodelAnimationLogic.Has(5,
                ViewmodelAnimationKind.KnifeHeavy, Load(5)));
        }

        private static ViewmodelPose RunMotion(ViewmodelMotionInput input,
            float seconds)
        {
            ViewmodelMotionState state = new ViewmodelMotionState();
            ViewmodelPose pose = ViewmodelPose.Rest;
            float peak = 0f;
            for (float t = 0f; t < seconds; t += 1f / 128f)
            {
                pose = state.Step(1f / 128f, input, ViewmodelMotionTuning.Default);
                peak = Mathf.Max(peak, Mathf.Abs(pose.Position.y));
            }
            pose.Position.y = peak; // the test reads the peak, stated here
            return pose;
        }

        [Test]
        public void QuietWalkIsNearStillAndAdsAttenuates()
        {
            ViewmodelMotionInput run = new ViewmodelMotionInput
            {
                HorizontalSpeed = 5f, RunSpeed = 5f, Grounded = true
            };
            ViewmodelMotionInput quiet = run;
            quiet.HorizontalSpeed = 2.4f;
            quiet.QuietWalk = true;
            ViewmodelMotionInput ads = run;
            ads.AimBlend = 1f;
            float runPeak = RunMotion(run, 2f).Position.y;
            Assert.Less(RunMotion(quiet, 2f).Position.y, runPeak * 0.45f);
            Assert.Less(RunMotion(ads, 2f).Position.y, runPeak * 0.6f);
        }

        [Test]
        public void RecoilSpringIsBoundedUnderAutomaticFire()
        {
            ViewmodelMotionState state = new ViewmodelMotionState();
            ViewmodelMotionInput input = new ViewmodelMotionInput
            {
                Grounded = true, RunSpeed = 5f
            };
            float worst = 0f;
            for (int tick = 0; tick < 128 * 3; tick++)
            {
                if (tick % 12 == 0)
                    state.AddRecoil(1f); // faster than any rifle here
                ViewmodelPose pose = state.Step(1f / 128f, input,
                    ViewmodelMotionTuning.Default);
                worst = Mathf.Max(worst, -pose.Position.z);
                Assert.IsFalse(float.IsNaN(pose.Position.z));
            }
            Assert.Less(worst, 0.09f, "a spray is a held push, not a walk backwards");
        }

        [Test]
        public void SwayLagsAndSettles()
        {
            ViewmodelMotionState state = new ViewmodelMotionState();
            ViewmodelMotionInput flick = new ViewmodelMotionInput
            {
                Grounded = true, RunSpeed = 5f, MouseDelta = new Vector2(80f, 0f)
            };
            ViewmodelPose first = state.Step(1f / 128f, flick,
                ViewmodelMotionTuning.Default);
            flick.MouseDelta = Vector2.zero;
            ViewmodelPose pose = first;
            for (int i = 0; i < 256; i++)
                pose = state.Step(1f / 128f, flick, ViewmodelMotionTuning.Default);
            Assert.Less(Mathf.Abs(pose.Position.x), 0.002f, "settles home");
        }

        [Test]
        public void EffectLimitsClampToHardCaps()
        {
            GameObject go = new GameObject("EffectsTest");
            try
            {
                ViewmodelEffects effects = go.AddComponent<ViewmodelEffects>();
                ViewmodelEffectLimits limits = ViewmodelEffectLimits.Default;
                limits.Casings = 10000;
                limits.ThemeParticles = 10000;
                limits.MuzzleFlashes = -3;
                effects.Configure(limits);
                Assert.AreEqual(ViewmodelEffects.MaxCasings, effects.Limits.Casings);
                Assert.AreEqual(ViewmodelEffects.MaxThemeParticles,
                    effects.Limits.ThemeParticles);
                Assert.AreEqual(0, effects.Limits.MuzzleFlashes);
                effects.SetEnabled(false, false);
                effects.SpawnCasing(go.transform);
                Assert.AreEqual(0, effects.AliveCasings, "off means off");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
        [Test]
        public void PoolReuseNeverExceedsConfiguredAliveCaps()
        {
            GameObject go = new GameObject("EffectsCapTest");
            try
            {
                ViewmodelEffects effects = go.AddComponent<ViewmodelEffects>();
                effects.Configure(ViewmodelEffectLimits.Default);
                for (int i = 0; i < 200; i++)
                {
                    effects.SpawnMuzzleFlash(go.transform, Color.white, 1f, false);
                    effects.SpawnCasing(go.transform);
                    effects.SpawnDroppedMagazine(go.transform, Color.gray);
                    effects.SpawnKnifeTrail(Vector3.zero, 0f, false, Color.white);
                    effects.SpawnThemeParticles(go.transform, Color.white, 8);
                }
                Assert.AreEqual(4, effects.AliveMuzzleFlashes);
                Assert.AreEqual(24, effects.AliveCasings);
                Assert.AreEqual(4, effects.AliveDroppedMagazines);
                Assert.AreEqual(4, effects.AliveKnifeTrails);
                Assert.AreEqual(32, effects.AliveThemeParticles);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

    }
}
