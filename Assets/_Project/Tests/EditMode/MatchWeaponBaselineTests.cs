using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Match stage 2's weapon baseline: the seventh asset, reserve
    /// ammunition and the isolation that keeps both out of training.
    /// Expected numbers are restated here on purpose, as the damage
    /// tests restate theirs - an asset edit has to change a test with it.
    ///
    /// What is pinned: the issued magazine / reserve table; the starting
    /// pistol as a real sidearm that never aims and is in no range
    /// rotation; a finite reserve really spent, including the partly fed
    /// magazine and the dry gun that must not loop an auto-reload or lock
    /// its inspect; and the default policy still infinite, so a machine
    /// built the way every training mode builds it reloads forever.
    /// Scene wiring (seven roots, a bought loadout in hand) is PlayMode
    /// and capture work, not claimed here.
    /// </summary>
    public sealed class MatchWeaponBaselineTests
    {
        private const float Dt = 1f / 128f;

        private static WeaponData Load(string name)
        {
            WeaponData weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(
                "Assets/_Project/Config/" + name + ".asset");
            Assert.IsNotNull(weapon, name + " asset must exist under Config");
            return weapon;
        }

        [TestCase("Vandal", 25, 50)]
        [TestCase("Phantom", 30, 60)]
        [TestCase("Operator", 5, 10)]
        [TestCase("Ghost", 13, 39)]
        [TestCase("Sheriff", 6, 24)]
        [TestCase("Knife", 0, 0)]
        [TestCase("StartingPistol", 12, 36)]
        public void IssuedMagazineAndReserve(string name, int magazine,
            int reserve)
        {
            WeaponData weapon = Load(name);
            Assert.AreEqual(name, weapon.WeaponId,
                "the stable id is the asset name");
            Assert.AreEqual(magazine, weapon.MagazineSize, name);
            Assert.AreEqual(reserve, weapon.ReserveAmmo, name);
            WeaponAmmoState full = WeaponAmmoLogic.Full(weapon);
            Assert.AreEqual(magazine, full.Magazine, name);
            Assert.AreEqual(reserve, full.Reserve, name);
        }

        [Test]
        public void OnlyTheSixAreInTheRangeRotation()
        {
            string[] six =
            {
                WeaponIds.Vandal, WeaponIds.Phantom, WeaponIds.Operator,
                WeaponIds.Ghost, WeaponIds.Sheriff, WeaponIds.Knife
            };
            for (int i = 0; i < six.Length; i++)
                Assert.IsTrue(Load(six[i]).InRangeRotation, six[i]);
            Assert.IsFalse(Load(WeaponIds.StartingPistol).InRangeRotation,
                "V in the range must not grow a third sidearm");
        }

        [Test]
        public void TheStartingPistolIsARealSidearmThatNeverAims()
        {
            WeaponData pistol = Load(WeaponIds.StartingPistol);
            Assert.AreEqual(WeaponCategory.Sidearm, pistol.Category);
            Assert.AreEqual(WeaponFireMode.SemiAutomatic, pistol.FireMode);
            Assert.AreEqual(WeaponAimMode.None, pistol.AimMode);
            Assert.IsFalse(WeaponData.CanAimDownSights(pistol));
            Assert.AreEqual(6.75f, pistol.FireRate, 0.001f);
            Assert.AreEqual(1.75f, pistol.ReloadTime, 0.001f);
            Assert.AreEqual(0.75f, pistol.EquipTime, 0.001f);
            Assert.AreEqual(5.73f, pistol.RunSpeed, 0.001f);
            Assert.AreEqual(pistol.RunSpeed * 0.6f, pistol.WalkSpeed, 0.001f);
            Assert.AreEqual(pistol.RunSpeed * 0.5f, pistol.CrouchSpeed, 0.001f);
            Assert.AreEqual(2, pistol.DamageRanges.Length);
            Assert.AreEqual(78, DamageCalculator.GetDamage(pistol,
                HitZone.Head, 30f), "the boundary is the nearer step");
            Assert.AreEqual(26, DamageCalculator.GetDamage(pistol,
                HitZone.Body, 10f));
            Assert.AreEqual(22, DamageCalculator.GetDamage(pistol,
                HitZone.Legs, 10f));
            Assert.AreEqual(66, DamageCalculator.GetDamage(pistol,
                HitZone.Head, 31f));
            Assert.AreEqual(22, DamageCalculator.GetDamage(pistol,
                HitZone.Body, 31f));
            Assert.AreEqual(18, DamageCalculator.GetDamage(pistol,
                HitZone.Legs, 31f));
            Assert.IsNotEmpty(pistol.RecoilSteps,
                "the old pattern model, not a single fixed kick");
            Assert.Greater(pistol.CumulativeRecoilAfterShot(5).y,
                pistol.CumulativeRecoilAfterShot(0).y);
            Assert.AreEqual(1f, pistol.RunningVerticalRecoilMultiplier,
                0.001f, "1.8 is the rifles' alone");
            // Weaker than the gun it is bought away from, both ways.
            WeaponData ghost = Load(WeaponIds.Ghost);
            Assert.Less(pistol.DamageRanges[0].Head,
                ghost.DamageRanges[0].Head);
            Assert.Greater(pistol.HipBaseSpread, ghost.HipBaseSpread);
        }

        [Test]
        public void ReloadTransferTopsUpAndNeverInventsRounds()
        {
            int magazine, reserve;
            Assert.AreEqual(7, WeaponAmmoLogic.ReloadTransfer(5, 36, 12,
                true, out magazine, out reserve));
            Assert.AreEqual(12, magazine);
            Assert.AreEqual(29, reserve, "the 5 in the gun were kept");

            WeaponAmmoLogic.ReloadTransfer(3, 5, 12, true,
                out magazine, out reserve);
            Assert.AreEqual(8, magazine, "partly fed is a real state");
            Assert.AreEqual(0, reserve);

            WeaponAmmoLogic.ReloadTransfer(0, 0, 12, true,
                out magazine, out reserve);
            Assert.AreEqual(0, magazine);
            Assert.AreEqual(0, reserve);

            WeaponAmmoLogic.ReloadTransfer(0, 0, 12, false,
                out magazine, out reserve);
            Assert.AreEqual(12, magazine, "training reloads forever");
            Assert.AreEqual(0, reserve, "and spends nothing doing it");

            Assert.IsFalse(WeaponAmmoLogic.CanReload(0, 0, 12, true));
            Assert.IsTrue(WeaponAmmoLogic.CanReload(0, 0, 12, false));
            Assert.IsFalse(WeaponAmmoLogic.CanReload(12, 36, 12, true));
            Assert.IsFalse(WeaponAmmoLogic.CanReload(0, 0, 0, false),
                "the knife has nothing to reload");
        }

        private static WeaponActionStateMachine Machine(bool finite)
        {
            WeaponActionStateMachine machine =
                new WeaponActionStateMachine(new[]
                {
                    new WeaponActionSpec
                    {
                        MagazineSize = 12, ReserveAmmo = 36,
                        EquipSeconds = 0.75f, ReloadSeconds = 1.75f,
                        InspectSeconds = 2.4f
                    },
                    new WeaponActionSpec
                    {
                        IsMelee = true, EquipSeconds = 1.0f,
                        InspectSeconds = 2.2f
                    }
                });
            machine.SetFiniteReserve(finite);
            machine.SetCurrentReady(0);
            return machine;
        }

        private static WeaponActionEvents Ticks(
            WeaponActionStateMachine machine, ref float now, int ticks)
        {
            WeaponActionEvents events = WeaponActionEvents.None;
            for (int i = 0; i < ticks; i++)
            {
                now += Dt;
                events |= machine.Advance(now, Dt);
            }
            return events;
        }

        [Test]
        public void AFiniteReloadSpendsTheReserveOnTheTickItCompletes()
        {
            WeaponActionStateMachine m = Machine(true);
            float now = 0f;
            m.SetAmmo(0, 5, 36);
            Assert.IsTrue(m.TryStartReload(now));
            Ticks(m, ref now, 223);
            Assert.IsTrue(m.IsReloading, "1.75 s is 224 ticks");
            Assert.AreEqual(36, m.Reserve, "nothing spent early");
            Assert.AreEqual(WeaponActionEvents.ReloadCompleted,
                Ticks(m, ref now, 1));
            Assert.AreEqual(12, m.Ammo);
            Assert.AreEqual(29, m.Reserve);
            Assert.AreEqual(29, m.Snapshot(now).Reserve);
            Assert.IsTrue(m.Snapshot(now).FiniteReserve);
        }

        [Test]
        public void ADryGunDoesNotLoopItsAutoReloadOrLockItsInspect()
        {
            WeaponActionStateMachine m = Machine(true);
            float now = 0f;
            m.SetAmmo(0, 1, 0);
            Assert.AreEqual(WeaponActionEvents.None,
                m.CommitShot(now, 1f / 6.75f, false),
                "the last round of a dry gun starts no reload");
            Assert.AreEqual(0, m.Ammo);
            Assert.AreEqual(WeaponActionKind.Ready, m.Action);
            Assert.AreEqual(WeaponActionEvents.None, Ticks(m, ref now, 256),
                "two seconds of ticks, no auto-reload loop");
            Assert.IsFalse(m.TryStartReload(now), "nothing to move");
            Assert.IsFalse(m.CanShoot(now));
            Assert.IsTrue(m.TryStartInspect(now),
                "the player may look at the gun that ran dry");
        }

        [Test]
        public void AnEmptyGunWithAReserveStillReloadsByItself()
        {
            WeaponActionStateMachine m = Machine(true);
            float now = 0f;
            m.SetAmmo(0, 1, 4);
            Assert.AreEqual(WeaponActionEvents.ReloadStarted,
                m.CommitShot(now, 1f / 6.75f, false));
            Ticks(m, ref now, 224);
            Assert.AreEqual(4, m.Ammo, "all that was behind it");
            Assert.AreEqual(0, m.Reserve);
        }

        [Test]
        public void TrainingIsInfiniteByDefaultAndResetReissues()
        {
            // No SetFiniteReserve call at all: the machine every training
            // mode and old test builds.
            WeaponActionStateMachine m = new WeaponActionStateMachine(new[]
            {
                new WeaponActionSpec
                {
                    MagazineSize = 12, ReserveAmmo = 36,
                    EquipSeconds = 0.75f, ReloadSeconds = 1.75f,
                    InspectSeconds = 2.4f
                }
            });
            m.SetCurrentReady(0);
            Assert.IsFalse(m.FiniteReserve);
            float now = 0f;
            for (int round = 0; round < 5; round++)
            {
                m.SetAmmo(0, 0, 0);
                Assert.IsTrue(m.TryStartReload(now),
                    "an empty reserve refuses nothing in training");
                Ticks(m, ref now, 224);
                Assert.AreEqual(12, m.Ammo, "round " + round);
            }
            m.SetFiniteReserve(true);
            m.SetAmmo(0, 2, 3);
            m.ResetAll();
            Assert.AreEqual(12, m.Ammo);
            Assert.AreEqual(36, m.Reserve);
        }

        [Test]
        public void SetAmmoClampsToTheAssetAndRefillIsOneWeapon()
        {
            WeaponActionStateMachine m = Machine(true);
            m.SetAmmo(0, 99, 99);
            Assert.AreEqual(12, m.AmmoAt(0));
            Assert.AreEqual(36, m.ReserveAt(0),
                "a pickup is not a way to carry more than issued");
            m.SetAmmo(0, -3, -3);
            Assert.AreEqual(0, m.AmmoAt(0));
            Assert.AreEqual(0, m.ReserveAt(0));
            m.RefillAmmo(0);
            Assert.AreEqual(12, m.AmmoAt(0));
            Assert.AreEqual(36, m.ReserveAt(0));
            Assert.AreEqual(0, m.ReserveAt(1), "the knife stays 0");
            m.SetAmmo(7, 5, 5); // out of range: nothing, no throw
            Assert.AreEqual(0, m.AmmoAt(7));
        }

        [Test]
        public void ThePistolAnimationIndexIsAppendedAndPistolShaped()
        {
            Assert.AreEqual(6, ViewmodelAnimationLogic.StartingPistol);
            Assert.AreEqual(5, ViewmodelAnimationLogic.Knife,
                "the six never move");
            WeaponData pistol = Load(WeaponIds.StartingPistol);
            Assert.IsFalse(ViewmodelAnimationLogic.Has(6,
                ViewmodelAnimationKind.Ads, pistol),
                "no ADS clip for a sidearm, viewer included");
            Assert.IsTrue(ViewmodelAnimationLogic.Has(6,
                ViewmodelAnimationKind.Reload, pistol));
            // The pistol reload presentation, not the rifle's bigger one.
            ViewmodelPose mine = ViewmodelAnimationLogic.Sample(6,
                ViewmodelAnimationKind.Reload, 0.7f, pistol);
            ViewmodelPose ghost = ViewmodelAnimationLogic.Sample(
                ViewmodelAnimationLogic.Ghost,
                ViewmodelAnimationKind.Reload, 0.7f, pistol);
            Assert.AreEqual(ghost.Position, mine.Position);
        }
    }
}
