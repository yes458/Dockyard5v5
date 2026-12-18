using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The damage table the player specified, locked against the real
    /// ScriptableObject assets under Config (loaded through AssetDatabase,
    /// never rebuilt here) and the pure DamageCalculator that reads them.
    /// Expected numbers are hard-coded on purpose: these tests are the one
    /// place allowed to restate the table, so an asset edit that changes a
    /// weapon has to change a test with it, deliberately.
    ///
    /// Shots-to-kill is against 100 HP, armour stated case by case. The
    /// Phantom is two steps since 2026-12-16 (0-20 m, then 20 m on; the
    /// old 15 / 30 m steps and the 31-damage far body are gone), with
    /// the arithmetic correction stated plainly: 156 and 140 both clear
    /// 100 HP, so an unarmoured Phantom headshot is one shot at every
    /// distance - there is no distance where 140 leaves a 100 HP target
    /// alive. Armour is where the steps part: the real 66 / 34 split
    /// with the armour running out is tested below, not assumed. The
    /// Ghost headshot is 105 and one shot inside 30 m, 88 and two shots
    /// beyond it.
    /// Operator legs are 120 (the player's later correction), so head,
    /// body and legs all kill an unarmoured 100 HP target in one shot.
    /// </summary>
    public sealed class DamageSystemTests
    {
        private const int FullHealth = 100;

        internal static WeaponData Load(string name)
        {
            WeaponData weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(
                "Assets/_Project/Config/" + name + ".asset");
            Assert.IsNotNull(weapon, name + " asset must exist under Config");
            Assert.AreEqual(name, weapon.DisplayName);
            return weapon;
        }

        private static int ShotsToKill(int damagePerShot)
        {
            Assert.Greater(damagePerShot, 0);
            return (FullHealth + damagePerShot - 1) / damagePerShot;
        }

        private static void AssertHit(string weapon, HitZone zone, float distance,
            int expectedDamage, int expectedShots)
        {
            int damage = DamageCalculator.GetDamage(Load(weapon), zone, distance);
            Assert.AreEqual(expectedDamage, damage,
                weapon + " " + zone + " at " + distance + " m");
            Assert.AreEqual(expectedShots, ShotsToKill(damage),
                weapon + " " + zone + " at " + distance + " m, shots on 100 HP");
        }

        private static void AssertTable(string name, DamageRange[] expected)
        {
            DamageRange[] actual = Load(name).DamageRanges;
            Assert.IsNotNull(actual, name + " damage ranges");
            Assert.AreEqual(expected.Length, actual.Length, name + " step count");
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i].MaxDistance, actual[i].MaxDistance,
                    name + " step " + i + " max distance");
                Assert.AreEqual(expected[i].Head, actual[i].Head,
                    name + " step " + i + " head");
                Assert.AreEqual(expected[i].Body, actual[i].Body,
                    name + " step " + i + " body");
                Assert.AreEqual(expected[i].Legs, actual[i].Legs,
                    name + " step " + i + " legs");
                if (i > 0)
                    Assert.Greater(actual[i].MaxDistance, actual[i - 1].MaxDistance,
                        name + " steps ascend");
            }
        }

        [Test]
        public void WeaponAssets_CarryTheExactDamageTables()
        {
            AssertTable("Vandal", new[]
            {
                new DamageRange(999f, 160, 40, 34)
            });
            AssertTable("Phantom", new[]
            {
                new DamageRange(20f, 156, 39, 33),
                new DamageRange(999f, 140, 35, 29)
            });
            AssertTable("Operator", new[]
            {
                new DamageRange(999f, 255, 150, 120)
            });
            AssertTable("Ghost", new[]
            {
                new DamageRange(30f, 105, 30, 26),
                new DamageRange(999f, 88, 25, 21)
            });
            AssertTable("Sheriff", new[]
            {
                new DamageRange(30f, 160, 55, 47),
                new DamageRange(999f, 145, 50, 43)
            });
            AssertTable("Knife", new[]
            {
                new DamageRange(999f, 50, 50, 50)
            });
        }

        [TestCase("Vandal", 9.75f, 25, 2.5f, 1f)]
        [TestCase("Phantom", 11f, 30, 2.25f, 1f)]
        [TestCase("Operator", 0.6f, 5, 3.7f, 1.5f)]
        [TestCase("Ghost", 6.75f, 13, 1.5f, 0.75f)]
        [TestCase("Sheriff", 4f, 6, 2.25f, 0.75f)]
        [TestCase("Knife", 2.5f, 0, 0f, 1f)]
        public void WeaponAssets_CarryFireRateMagazineReloadAndEquip(
            string name, float fireRate, int magazine, float reload, float equip)
        {
            WeaponData weapon = Load(name);
            Assert.AreEqual(fireRate, weapon.FireRate, 0.0001f, name + " fire rate");
            Assert.AreEqual(magazine, weapon.MagazineSize, name + " magazine");
            Assert.AreEqual(reload, weapon.ReloadTime, 0.0001f, name + " reload");
            Assert.AreEqual(equip, weapon.EquipTime, 0.0001f, name + " equip");
        }

        // No falloff at all: the same three numbers near, far and at 80 m.
        [TestCase(5f, HitZone.Head, 160, 1)]
        [TestCase(5f, HitZone.Body, 40, 3)]
        [TestCase(5f, HitZone.Legs, 34, 3)]
        [TestCase(50f, HitZone.Head, 160, 1)]
        [TestCase(50f, HitZone.Body, 40, 3)]
        [TestCase(50f, HitZone.Legs, 34, 3)]
        [TestCase(80f, HitZone.Head, 160, 1)]
        [TestCase(80f, HitZone.Body, 40, 3)]
        [TestCase(80f, HitZone.Legs, 34, 3)]
        public void Vandal_AnyDistance_HeadOneShotBodyAndLegsThree(
            float distance, HitZone zone, int damage, int shots)
        {
            AssertHit("Vandal", zone, distance, damage, shots);
        }

        [TestCase(10f, 39, 3)]
        [TestCase(20f, 39, 3)]
        [TestCase(25f, 35, 3)]
        [TestCase(40f, 35, 3)]
        [TestCase(80f, 35, 3)]
        public void Phantom_BodyThreeShotsUnarmouredAtEveryDistance(
            float distance, int damage, int shots)
        {
            AssertHit("Phantom", HitZone.Body, distance, damage, shots);
        }

        // The correction, in numbers: 156 and 140 both clear 100 HP, so
        // the unarmoured headshot is one shot on both steps and at any
        // distance past them. Nothing here is bent to make 140 survivable.
        [TestCase(10f, 156)]
        [TestCase(20f, 156)]
        [TestCase(25f, 140)]
        [TestCase(40f, 140)]
        [TestCase(80f, 140)]
        public void Phantom_HeadshotIsOneShotUnarmouredOnEveryStep(
            float distance, int damage)
        {
            AssertHit("Phantom", HitZone.Head, distance, damage, 1);
        }

        [TestCase(10f, 33, 4)]
        [TestCase(20f, 33, 4)]
        [TestCase(25f, 29, 4)]
        [TestCase(80f, 29, 4)]
        public void Phantom_LegsBothSteps(float distance, int damage, int shots)
        {
            AssertHit("Phantom", HitZone.Legs, distance, damage, shots);
        }

        /// <summary>Repeated identical hits through the real split until
        /// the 100 HP is gone: the armour absorbs 66 percent while it
        /// lasts, spills the rest when it runs out mid-hit, and later
        /// hits land whole. No shortcut arithmetic.</summary>
        private static int ShotsToKillArmoured(int damagePerShot, ArmorTier tier)
        {
            int health = FullHealth;
            int armor = DamageCalculator.ArmorPoints(tier);
            int shots = 0;
            while (health > 0 && shots < 20)
            {
                int healthDamage;
                int armorDamage;
                DamageCalculator.SplitArmor(damagePerShot, armor,
                    out healthDamage, out armorDamage);
                armor -= armorDamage;
                health -= healthDamage;
                shots++;
            }
            return shots;
        }

        // The real armoured results. Head 156: heavy armour absorbs its
        // whole 50 and 106 still reaches health, so it kills through
        // everything. Head 140: light leaves 115 to health and kills;
        // heavy leaves 90, the target stands on 10 HP with no armour,
        // and the second headshot finishes it - the one Phantom
        // headshot case that is not one shot. Body and legs follow the
        // armour running out hit by hit (35 against heavy: 12 + 12 + 31
        // + 35 = 90, so a fifth).
        [TestCase(10f, HitZone.Head, ArmorTier.None, 1)]
        [TestCase(10f, HitZone.Head, ArmorTier.Light, 1)]
        [TestCase(10f, HitZone.Head, ArmorTier.Heavy, 1)]
        [TestCase(25f, HitZone.Head, ArmorTier.None, 1)]
        [TestCase(25f, HitZone.Head, ArmorTier.Light, 1)]
        [TestCase(25f, HitZone.Head, ArmorTier.Heavy, 2)]
        [TestCase(10f, HitZone.Body, ArmorTier.None, 3)]
        [TestCase(10f, HitZone.Body, ArmorTier.Light, 4)]
        [TestCase(10f, HitZone.Body, ArmorTier.Heavy, 4)]
        [TestCase(25f, HitZone.Body, ArmorTier.None, 3)]
        [TestCase(25f, HitZone.Body, ArmorTier.Light, 4)]
        [TestCase(25f, HitZone.Body, ArmorTier.Heavy, 5)]
        [TestCase(10f, HitZone.Legs, ArmorTier.None, 4)]
        [TestCase(10f, HitZone.Legs, ArmorTier.Light, 4)]
        [TestCase(10f, HitZone.Legs, ArmorTier.Heavy, 5)]
        [TestCase(25f, HitZone.Legs, ArmorTier.None, 4)]
        [TestCase(25f, HitZone.Legs, ArmorTier.Light, 5)]
        [TestCase(25f, HitZone.Legs, ArmorTier.Heavy, 6)]
        public void Phantom_ArmouredShotsToKill_RealSplitAndExhaustion(
            float distance, HitZone zone, ArmorTier tier, int expected)
        {
            int damage = DamageCalculator.GetDamage(Load("Phantom"), zone, distance);
            Assert.AreEqual(expected, ShotsToKillArmoured(damage, tier),
                "Phantom " + zone + " " + damage + " at " + distance +
                " m against " + tier);
        }

        [Test]
        public void Phantom_HeadshotFirstHit_WhatArmourActuallyLeaves()
        {
            int health;
            int armor;
            DamageCalculator.SplitArmor(156, 50, out health, out armor);
            Assert.AreEqual(106, health, "156 through heavy still kills");
            Assert.AreEqual(50, armor);
            DamageCalculator.SplitArmor(140, 25, out health, out armor);
            Assert.AreEqual(115, health, "140 through light still kills");
            Assert.AreEqual(25, armor);
            DamageCalculator.SplitArmor(140, 50, out health, out armor);
            Assert.AreEqual(90, health, "140 through heavy");
            Assert.AreEqual(50, armor, "the armour is spent doing it");
            Assert.AreEqual(10, FullHealth - health, "standing on 10 HP");
            DamageCalculator.SplitArmor(39, 50, out health, out armor);
            Assert.AreEqual(13, health);
            Assert.AreEqual(26, armor, "66 percent of 39, rounded half up");
            DamageCalculator.SplitArmor(35, 50, out health, out armor);
            Assert.AreEqual(12, health);
            Assert.AreEqual(23, armor);
        }

        [TestCase(10f, HitZone.Body, 55, 2)]
        [TestCase(40f, HitZone.Body, 50, 2)]
        [TestCase(10f, HitZone.Head, 160, 1)]
        [TestCase(40f, HitZone.Head, 145, 1)]
        public void Sheriff_BodyTwoShotsHeadOne(
            float distance, HitZone zone, int damage, int shots)
        {
            AssertHit("Sheriff", zone, distance, damage, shots);
        }

        // The other correction: 105 inside 30 m is one headshot, 88 beyond
        // it is two.
        [TestCase(10f, HitZone.Body, 30, 4)]
        [TestCase(40f, HitZone.Body, 25, 4)]
        [TestCase(10f, HitZone.Head, 105, 1)]
        [TestCase(40f, HitZone.Head, 88, 2)]
        public void Ghost_BodyFourShotsHeadOneNearTwoFar(
            float distance, HitZone zone, int damage, int shots)
        {
            AssertHit("Ghost", zone, distance, damage, shots);
        }

        [Test]
        public void Ghost_FarBody_FourShotsAreExactlyOneHundred()
        {
            int damage = DamageCalculator.GetDamage(Load("Ghost"), HitZone.Body, 40f);
            Assert.AreEqual(25, damage);
            Assert.AreEqual(FullHealth, damage * 4, "four far body shots, no overkill");
            Assert.Less(damage * 3, FullHealth, "three are not enough");
        }

        [TestCase(HitZone.Head, 255)]
        [TestCase(HitZone.Body, 150)]
        [TestCase(HitZone.Legs, 120)]
        public void Operator_EveryZoneKillsInOneShot(HitZone zone, int damage)
        {
            AssertHit("Operator", zone, 10f, damage, 1);
            AssertHit("Operator", zone, 80f, damage, 1);
        }

        // A boundary distance belongs to the nearer, stronger step;
        // a millimetre past it belongs to the next. The Phantom's 15
        // and 30 m rows are interior points now, proving the old steps
        // are really gone: 15 m is still the near step, 30 m the far
        // one at 35, not a third step.
        [TestCase("Phantom", 20f, 39)]
        [TestCase("Phantom", 20.001f, 35)]
        [TestCase("Phantom", 15f, 39)]
        [TestCase("Phantom", 30f, 35)]
        [TestCase("Ghost", 30f, 30)]
        [TestCase("Ghost", 30.001f, 25)]
        [TestCase("Sheriff", 30f, 55)]
        [TestCase("Sheriff", 30.001f, 50)]
        public void Boundaries_IncludeTheirUpperBound(
            string weapon, float distance, int expectedBody)
        {
            Assert.AreEqual(expectedBody,
                DamageCalculator.GetDamage(Load(weapon), HitZone.Body, distance),
                weapon + " body at " + distance + " m");
        }

        [TestCase("Vandal", 40)]
        [TestCase("Phantom", 35)]
        [TestCase("Operator", 150)]
        [TestCase("Ghost", 25)]
        [TestCase("Sheriff", 50)]
        public void EightyMetres_UsesTheLastStep(string weapon, int expectedBody)
        {
            WeaponData data = Load(weapon);
            Assert.AreEqual(data.DamageRanges.Length - 1,
                DamageCalculator.GetRangeIndex(data, 80f), weapon + " step at 80 m");
            Assert.AreEqual(expectedBody,
                DamageCalculator.GetDamage(data, HitZone.Body, 80f),
                weapon + " body at 80 m");
        }

        [Test]
        public void PureStaircase_PastTheLastStepKeepsTheLastStep()
        {
            // Synthetic table whose last step really ends, unlike the
            // assets' 999: past it the last step still applies, and the
            // boundaries are inclusive here too.
            DamageRange[] ranges =
            {
                new DamageRange(15f, 10, 5, 2),
                new DamageRange(30f, 8, 4, 1)
            };
            Assert.AreEqual(0, DamageCalculator.GetRangeIndex(ranges, 15f));
            Assert.AreEqual(1, DamageCalculator.GetRangeIndex(ranges, 15.001f));
            Assert.AreEqual(1, DamageCalculator.GetRangeIndex(ranges, 30f));
            Assert.AreEqual(1, DamageCalculator.GetRangeIndex(ranges, 80f));
            Assert.AreEqual(4, DamageCalculator.GetDamage(ranges, HitZone.Body, 80f));
            Assert.AreEqual(8, DamageCalculator.GetDamage(ranges, HitZone.Head, 80f));
            Assert.AreEqual(1, DamageCalculator.GetDamage(ranges, HitZone.Legs, 80f));
        }

        [Test]
        public void PureStaircase_NoTableDealsNoDamage()
        {
            Assert.AreEqual(-1, DamageCalculator.GetRangeIndex((DamageRange[])null, 10f));
            Assert.AreEqual(-1, DamageCalculator.GetRangeIndex(new DamageRange[0], 10f));
            Assert.AreEqual(0, DamageCalculator.GetDamage((DamageRange[])null, HitZone.Body, 10f));
            Assert.AreEqual(0, DamageCalculator.GetDamage((WeaponData)null, HitZone.Body, 10f));
        }

        [Test]
        public void Knife_LightFiftyInEveryZoneHeavySeventyFive()
        {
            WeaponData knife = Load("Knife");
            Assert.AreEqual(50, DamageCalculator.GetDamage(knife, HitZone.Head, 1f));
            Assert.AreEqual(50, DamageCalculator.GetDamage(knife, HitZone.Body, 1f));
            Assert.AreEqual(50, DamageCalculator.GetDamage(knife, HitZone.Legs, 1f));
            Assert.AreEqual(75, knife.HeavyDamage);
            Assert.AreEqual(2, ShotsToKill(50));
            Assert.AreEqual(2, ShotsToKill(knife.HeavyDamage));
        }

        [Test]
        public void ArmorTiers_NoneLightHeavy()
        {
            Assert.AreEqual(0, DamageCalculator.ArmorPoints(ArmorTier.None));
            Assert.AreEqual(25, DamageCalculator.ArmorPoints(ArmorTier.Light));
            Assert.AreEqual(50, DamageCalculator.ArmorPoints(ArmorTier.Heavy));
        }

        // Armour's share is (damage * 66 + 50) / 100: 66 percent rounded
        // half up (25 gives 16.5, so 17), health takes the rest. The
        // 100-armour row is the plain 66 / 34 split with armour to spare.
        [TestCase(100, 100, 34, 66)]
        [TestCase(40, 50, 14, 26)]
        [TestCase(39, 50, 13, 26)]
        [TestCase(25, 50, 8, 17)]
        [TestCase(50, 50, 17, 33)]
        [TestCase(1, 50, 0, 1)]
        [TestCase(40, 0, 40, 0)]
        [TestCase(0, 50, 0, 0)]
        public void ArmorSplit_SixtySixThirtyFourRoundedHalfUp(
            int damage, int armor, int expectedHealth, int expectedArmor)
        {
            int healthDamage;
            int armorDamage;
            DamageCalculator.SplitArmor(damage, armor, out healthDamage, out armorDamage);
            Assert.AreEqual(expectedHealth, healthDamage, "health share of " + damage);
            Assert.AreEqual(expectedArmor, armorDamage, "armour share of " + damage);
        }

        // Armour thinner than its share absorbs only what it has and the
        // rest spills to health; nothing is deleted.
        [TestCase(100, 25, 75, 25)]
        [TestCase(100, 50, 50, 50)]
        [TestCase(40, 10, 30, 10)]
        [TestCase(160, 50, 110, 50)]
        [TestCase(255, 25, 230, 25)]
        public void ArmorSplit_ThinArmourSpillsTheRestToHealth(
            int damage, int armor, int expectedHealth, int expectedArmor)
        {
            int healthDamage;
            int armorDamage;
            DamageCalculator.SplitArmor(damage, armor, out healthDamage, out armorDamage);
            Assert.AreEqual(expectedHealth, healthDamage);
            Assert.AreEqual(expectedArmor, armorDamage);
        }

        [Test]
        public void ArmorSplit_AlwaysConservesDamage()
        {
            int[] armours = { 0, 1, 10, 25, 49, 50, 100 };
            for (int damage = 0; damage <= 300; damage++)
            {
                for (int i = 0; i < armours.Length; i++)
                {
                    int healthDamage;
                    int armorDamage;
                    DamageCalculator.SplitArmor(damage, armours[i],
                        out healthDamage, out armorDamage);
                    Assert.AreEqual(damage, healthDamage + armorDamage,
                        damage + " damage against " + armours[i] + " armour");
                    Assert.GreaterOrEqual(healthDamage, 0);
                    Assert.GreaterOrEqual(armorDamage, 0);
                    Assert.LessOrEqual(armorDamage, armours[i],
                        "armour never absorbs more than it has");
                }
            }
        }

        [Test]
        public void ExactlyLethal_LeavesZeroAndOneLessLeavesOne()
        {
            // No armour, light and heavy: the hit that exactly spends the
            // armour and the 100 HP behind it, and the point below it.
            Assert.AreEqual(0, RemainingHealth(100, ArmorTier.None));
            Assert.AreEqual(1, RemainingHealth(99, ArmorTier.None));
            Assert.AreEqual(0, RemainingHealth(125, ArmorTier.Light));
            Assert.AreEqual(1, RemainingHealth(124, ArmorTier.Light));
            Assert.AreEqual(0, RemainingHealth(150, ArmorTier.Heavy));
            Assert.AreEqual(1, RemainingHealth(149, ArmorTier.Heavy));
        }

        private static int RemainingHealth(int damage, ArmorTier tier)
        {
            int healthDamage;
            int armorDamage;
            DamageCalculator.SplitArmor(damage, DamageCalculator.ArmorPoints(tier),
                out healthDamage, out armorDamage);
            return FullHealth - healthDamage;
        }
    }

    /// <summary>
    /// The hit ring the HUD and the history drain poll: sequences from 1,
    /// assigned by the buffer and never reused, the newest
    /// <see cref="HitEventBuffer.Capacity"/> hits kept, and anything a
    /// newer lap overwrote refused outright. That last part is the one
    /// worth a test of its own: the slot an old sequence maps to holds a
    /// real, newer hit, so a TryGet that trusted the slot alone would
    /// hand the poller that newer hit under the old sequence - a hit
    /// that never happened, shown and recorded twice.
    /// </summary>
    public sealed class HitEventBufferTests
    {
        // The marker rides in Damage (and the name and distance beside
        // it), so a retrieved hit says which Add it came from without
        // the test trusting the Sequence field it is checking.
        private static HitEvent Marked(int marker)
        {
            return new HitEvent
            {
                WeaponIndex = marker % 6,
                WeaponName = "W" + marker,
                Zone = HitZone.Body,
                Distance = marker + 0.5f,
                Damage = marker,
                DistinctHead = true
            };
        }

        private static HitEventBuffer Filled(int count)
        {
            HitEventBuffer buffer = new HitEventBuffer();
            for (int i = 1; i <= count; i++)
                Assert.AreEqual((long)i, buffer.Add(Marked(i)), "add " + i);
            return buffer;
        }

        private static void AssertKept(HitEventBuffer buffer, long sequence)
        {
            HitEvent hit;
            Assert.IsTrue(buffer.TryGet(sequence, out hit), "kept " + sequence);
            Assert.AreEqual(sequence, hit.Sequence);
            Assert.AreEqual((int)sequence, hit.Damage, "marker of " + sequence);
            Assert.AreEqual("W" + sequence, hit.WeaponName);
        }

        private static void AssertRefused(HitEventBuffer buffer, long sequence)
        {
            HitEvent hit;
            Assert.IsFalse(buffer.TryGet(sequence, out hit), "refused " + sequence);
            // Refused means nothing handed back, not the newer hit that
            // now sits in the slot.
            Assert.AreEqual(0L, hit.Sequence, "no fabricated sequence");
            Assert.AreEqual(0, hit.Damage, "no fabricated damage");
            Assert.IsNull(hit.WeaponName, "no fabricated weapon");
        }

        [Test]
        public void Empty_LatestIsZeroAndNothingCanBeRead()
        {
            HitEventBuffer buffer = new HitEventBuffer();
            Assert.AreEqual(0L, buffer.LatestSequence);
            AssertRefused(buffer, 0L);
            AssertRefused(buffer, 1L);
        }

        [Test]
        public void Add_AssignsFromOne_OverwritingWhatTheCallerLeftThere()
        {
            HitEventBuffer buffer = new HitEventBuffer();
            HitEvent first = Marked(40);
            first.Sequence = 999L; // the caller's word counts for nothing
            Assert.AreEqual(1L, buffer.Add(first));
            Assert.AreEqual(2L, buffer.Add(Marked(41)));
            Assert.AreEqual(2L, buffer.LatestSequence);

            HitEvent hit;
            Assert.IsTrue(buffer.TryGet(1L, out hit));
            Assert.AreEqual(1L, hit.Sequence, "assigned, not 999");
            Assert.AreEqual(40, hit.Damage, "the rest of the hit untouched");
            Assert.AreEqual("W40", hit.WeaponName);
            Assert.AreEqual(40.5f, hit.Distance, 0.0001f);
            Assert.IsTrue(buffer.TryGet(2L, out hit));
            Assert.AreEqual(41, hit.Damage);
        }

        [TestCase(0L)]
        [TestCase(-1L)]
        [TestCase(4L)]
        [TestCase(999L)]
        public void TryGet_NonPositiveOrPastTheLatest_IsRefused(long sequence)
        {
            HitEventBuffer buffer = Filled(3);
            Assert.AreEqual(3L, buffer.LatestSequence);
            AssertRefused(buffer, sequence);
            AssertKept(buffer, 3L); // the latest itself still reads
        }

        [Test]
        public void ExactlyFull_EveryHitStillReads()
        {
            HitEventBuffer buffer = Filled(HitEventBuffer.Capacity);
            Assert.AreEqual((long)HitEventBuffer.Capacity, buffer.LatestSequence);
            for (long sequence = 1L; sequence <= HitEventBuffer.Capacity; sequence++)
                AssertKept(buffer, sequence);
        }

        [Test]
        public void OnePastFull_OnlyTheOldestIsGone()
        {
            HitEventBuffer buffer = Filled(HitEventBuffer.Capacity + 1);
            // Sequence 1 and the newest share a slot; 1 must be refused,
            // not answered with the newest hit.
            AssertRefused(buffer, 1L);
            for (long sequence = 2L; sequence <= HitEventBuffer.Capacity + 1L; sequence++)
                AssertKept(buffer, sequence);
        }

        [Test]
        public void ManyLaps_OnlyTheNewestCapacityReads_OldLapsNeverFabricated()
        {
            int total = HitEventBuffer.Capacity * 2 + 3;
            HitEventBuffer buffer = Filled(total);
            Assert.AreEqual((long)total, buffer.LatestSequence);

            long oldestKept = total - HitEventBuffer.Capacity + 1L;
            for (long sequence = oldestKept; sequence <= total; sequence++)
                AssertKept(buffer, sequence);
            // Everything before the window is gone, including both
            // earlier laps of the newest hit's own slot.
            AssertRefused(buffer, oldestKept - 1L);
            AssertRefused(buffer, total - HitEventBuffer.Capacity);
            AssertRefused(buffer, total - HitEventBuffer.Capacity * 2L);
            AssertRefused(buffer, 1L);
            // And the buffer keeps counting from where it was: a lap
            // never resets the sequence a poller is holding.
            Assert.AreEqual(total + 1L, buffer.Add(Marked(total + 1)));
            AssertKept(buffer, total + 1L);
            AssertRefused(buffer, oldestKept);
        }
    }

    /// <summary>
    /// The component itself, not the split arithmetic restated: a target
    /// dies once, armour left over is what the result and the target
    /// both say, and a refused hit fires no event.
    ///
    /// Rendererless on purpose, and it is the production code's own
    /// route rather than a way around it. Initialize returns early with
    /// no renderer (geometry not built yet), but ResetTarget - which
    /// every caller runs right after ConfigureHealth - sets health,
    /// armour and alive after that call, and everything visual
    /// ApplyDamage touches (the flash, RestoreColors, SetPartsEnabled)
    /// is guarded on having initialised. So ConfigureHealth then
    /// ResetTarget gives a real 100 HP target whose damage path is
    /// exactly the shipped one, with no material instanced in edit mode
    /// and nothing to leak. The helper asserts the health and armour it
    /// claims, so if that route ever stops working the tests fail there
    /// instead of passing on a target that was never alive. What this
    /// does not cover is the visual half - flash, parts off, bounds,
    /// distinct head - which needs built geometry and stays with the
    /// Unity validation and captures.
    /// </summary>
    public sealed class TargetHealthTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void DestroyCreated()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        private TargetHealth NewTarget(int armor)
        {
            GameObject go = new GameObject("TargetHealthTests target")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            _created.Add(go);
            TargetHealth target = go.AddComponent<TargetHealth>();
            // Unity's own ==, not Assert.IsNull on an engine object.
            Assert.IsTrue(go.GetComponentInChildren<Renderer>() == null,
                "the rendererless route, as documented above");
            // No auto-respawn: a dead target stays dead for the test.
            target.ConfigureHealth(100f, armor, 2f, false);
            target.ResetTarget();
            Assert.IsTrue(target.IsAlive);
            Assert.AreEqual(100f, target.Health, 0.0001f);
            Assert.AreEqual(armor, target.Armor);
            Assert.AreEqual(armor, target.MaxArmor);
            return target;
        }

        [Test]
        public void ArmouredHit_ResultAndTargetAgreeOnWhatIsLeft()
        {
            TargetHealth target =
                NewTarget(DamageCalculator.ArmorPoints(ArmorTier.Heavy));
            Assert.IsFalse(target.WouldKill(40));

            TargetDamageResult result;
            Assert.IsFalse(target.ApplyDamage(40, HitZone.Body, out result));
            Assert.IsTrue(result.Applied);
            Assert.AreEqual(40, result.Damage);
            Assert.AreEqual(26, result.ArmorDamage, "66 percent of 40");
            Assert.AreEqual(14, result.HealthDamage);
            Assert.AreEqual(86f, result.RemainingHealth, 0.0001f);
            Assert.AreEqual(24, result.RemainingArmor);
            Assert.IsFalse(result.Killed);
            Assert.AreEqual(86f, target.Health, 0.0001f);
            Assert.AreEqual(24, target.Armor);
            Assert.IsTrue(target.IsAlive);
        }

        [Test]
        public void ThinArmour_SpillsToHealth_ThenLaterHitsMeetNoArmour()
        {
            TargetHealth target =
                NewTarget(DamageCalculator.ArmorPoints(ArmorTier.Light));

            TargetDamageResult result;
            Assert.IsFalse(target.ApplyDamage(100, HitZone.Body, out result));
            Assert.AreEqual(25, result.ArmorDamage, "only what it had");
            Assert.AreEqual(75, result.HealthDamage, "the rest spills");
            Assert.AreEqual(25f, result.RemainingHealth, 0.0001f);
            Assert.AreEqual(0, result.RemainingArmor);

            Assert.IsFalse(target.ApplyDamage(24, HitZone.Body, out result));
            Assert.AreEqual(0, result.ArmorDamage);
            Assert.AreEqual(24, result.HealthDamage);
            Assert.AreEqual(1f, target.Health, 0.0001f);
            Assert.AreEqual(0, target.Armor);

            Assert.IsTrue(target.WouldKill(1));
            Assert.IsTrue(target.ApplyDamage(1, HitZone.Body, out result));
            Assert.AreEqual(0f, result.RemainingHealth, 0.0001f);
            Assert.IsFalse(target.IsAlive);
        }

        // 100 HP behind heavy armour: 150 spends both exactly, 149
        // leaves the point. WouldKill, asked first, says the same.
        [TestCase(149, false, 1f)]
        [TestCase(150, true, 0f)]
        public void ExactlyLethalThroughHeavyArmour(
            int damage, bool killed, float remainingHealth)
        {
            TargetHealth target =
                NewTarget(DamageCalculator.ArmorPoints(ArmorTier.Heavy));
            Assert.AreEqual(killed, target.WouldKill(damage),
                "WouldKill agrees with the hit");

            TargetDamageResult result;
            Assert.AreEqual(killed, target.ApplyDamage(damage, HitZone.Body, out result));
            Assert.AreEqual(50, result.ArmorDamage);
            Assert.AreEqual(damage - 50, result.HealthDamage);
            Assert.AreEqual(remainingHealth, result.RemainingHealth, 0.0001f);
            Assert.AreEqual(0, result.RemainingArmor);
            Assert.AreEqual(killed, result.Killed);
            Assert.AreEqual(!killed, target.IsAlive);
        }

        [Test]
        public void KillOnce_AHitOnTheDeadTargetIsRefusedWithNoEvent()
        {
            TargetHealth target = NewTarget(0);
            int events = 0;
            int killEvents = 0;
            target.Damaged += (t, zone, damage, killed) =>
            {
                events++;
                if (killed)
                    killEvents++;
            };

            TargetDamageResult result;
            Assert.IsTrue(target.ApplyDamage(160, HitZone.Head, out result));
            Assert.IsTrue(result.Killed);
            Assert.AreEqual(0f, result.RemainingHealth, 0.0001f,
                "overkill clamps at zero, never below");
            Assert.IsFalse(target.IsAlive);
            Assert.IsFalse(target.WouldKill(160), "already dead");

            Assert.IsFalse(target.ApplyDamage(40, HitZone.Body, out result));
            Assert.IsFalse(result.Applied, "refused, not applied twice");
            Assert.AreEqual(0, result.Damage);
            Assert.AreEqual(0, result.ArmorDamage);
            Assert.AreEqual(0, result.HealthDamage);
            Assert.AreEqual(0f, result.RemainingHealth, 0.0001f);
            Assert.AreEqual(0, result.RemainingArmor);
            Assert.IsFalse(result.Killed, "no second kill");
            Assert.AreEqual(1, events, "the dead target reported nothing");
            Assert.AreEqual(1, killEvents);
            Assert.AreEqual(0f, target.Health, 0.0001f);
        }

        [TestCase(0)]
        [TestCase(-10)]
        public void NonPositiveDamage_RefusedWithNoEventAndNothingSpent(int damage)
        {
            TargetHealth target =
                NewTarget(DamageCalculator.ArmorPoints(ArmorTier.Heavy));
            int events = 0;
            target.Damaged += (t, zone, dealt, killed) => events++;

            TargetDamageResult result;
            Assert.IsFalse(target.ApplyDamage(damage, HitZone.Body, out result));
            Assert.IsFalse(result.Applied);
            Assert.AreEqual(100f, result.RemainingHealth, 0.0001f);
            Assert.AreEqual(50, result.RemainingArmor);
            Assert.AreEqual(0, events);
            Assert.AreEqual(100f, target.Health, 0.0001f);
            Assert.AreEqual(50, target.Armor);
            Assert.IsTrue(target.IsAlive);
        }

        // The player's correction, end to end through the asset and the
        // component: Operator legs are 120, so they drop an unarmoured
        // target and leave a heavy-armoured one on exactly 30.
        [Test]
        public void OperatorLegs120_KillsUnarmoured_HeavyArmourLeavesThirty()
        {
            int damage = DamageCalculator.GetDamage(
                DamageSystemTests.Load("Operator"), HitZone.Legs, 40f);
            Assert.AreEqual(120, damage);

            TargetHealth bare = NewTarget(0);
            TargetDamageResult result;
            Assert.IsTrue(bare.ApplyDamage(damage, HitZone.Legs, out result));
            Assert.AreEqual(0f, result.RemainingHealth, 0.0001f);

            TargetHealth armoured =
                NewTarget(DamageCalculator.ArmorPoints(ArmorTier.Heavy));
            Assert.IsFalse(armoured.WouldKill(damage));
            Assert.IsFalse(armoured.ApplyDamage(damage, HitZone.Legs, out result));
            Assert.AreEqual(50, result.ArmorDamage);
            Assert.AreEqual(70, result.HealthDamage);
            Assert.AreEqual(30f, result.RemainingHealth, 0.0001f);
            Assert.AreEqual(0, result.RemainingArmor);
            Assert.IsTrue(armoured.IsAlive);
        }

        [Test]
        public void HandlerResetsTheTarget_TheResultStillSaysWhatTheHitDid()
        {
            // Clicking respawns its sphere from inside Damaged, so the
            // result has to be captured before the event fires: read
            // afterwards, this kill would report a full-health target.
            TargetHealth target = NewTarget(0);
            target.Damaged += (t, zone, damage, killed) =>
            {
                if (killed)
                    t.ResetTarget();
            };

            TargetDamageResult result;
            Assert.IsTrue(target.ApplyDamage(160, HitZone.Head, out result));
            Assert.IsTrue(result.Killed);
            Assert.AreEqual(0f, result.RemainingHealth, 0.0001f);
            Assert.AreEqual(100f, target.Health, 0.0001f, "already respawned");
            Assert.IsTrue(target.IsAlive);
        }

        [Test]
        public void BulletSource_RidesOutForTagging_OldShapesAreDirect()
        {
            // No penetration exists today, so the shipped paths are
            // direct; this locks the seam itself - the source a hit was
            // applied with is the source the motor hears, before any
            // Damaged handler can reset the victim, and a refused hit
            // tags nobody.
            TargetHealth target = NewTarget(0);
            List<BulletSource> heard = new List<BulletSource>();
            List<string> order = new List<string>();
            target.DamagedWithSource += (t, zone, damage, killed, source) =>
            {
                heard.Add(source);
                order.Add("source");
            };
            target.Damaged += (t, zone, damage, killed) => order.Add("damaged");

            TargetDamageResult result;
            target.ApplyDamage(35, HitZone.Body, out result);
            Assert.AreEqual(1, heard.Count);
            Assert.IsFalse(heard[0].ThroughWall, "the old shape is direct");
            Assert.IsFalse(heard[0].Melee);
            Assert.AreEqual("source", order[0], "tagging hears it first");
            Assert.AreEqual("damaged", order[1]);

            target.ApplyDamage(35, HitZone.Body, BulletSource.Penetrating,
                out result);
            Assert.IsTrue(heard[1].ThroughWall, "the reserved seam carries it");
            Assert.AreEqual(35, result.Damage,
                "the source changes no damage number here");

            target.ApplyDamage(50, HitZone.Body, BulletSource.Knife, out result);
            Assert.IsTrue(result.Killed);
            Assert.IsTrue(heard[2].Melee);
            target.ApplyDamage(35, HitZone.Body, BulletSource.Penetrating,
                out result);
            Assert.AreEqual(3, heard.Count, "a refused hit tags nobody");
        }

        [Test]
        public void PlayerBulletSource_LandedHitsOnly()
        {
            GameObject go = new GameObject("PlayerHealth tagging test")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            _created.Add(go);
            PlayerHealth player = go.AddComponent<PlayerHealth>();
            player.Configure(100f);
            List<BulletSource> heard = new List<BulletSource>();
            player.DamagedWithSource += (source, killed) => heard.Add(source);

            player.ResetHealth(false);
            Assert.IsFalse(player.ApplyDamage(35), "disabled refuses");
            Assert.AreEqual(0, heard.Count);
            player.ResetHealth(true);
            player.ApplyDamage(35);
            Assert.AreEqual(1, heard.Count);
            Assert.IsFalse(heard[0].ThroughWall, "a bot raycast is direct");
            player.ApplyDamage(35, BulletSource.Penetrating);
            Assert.IsTrue(heard[1].ThroughWall);
            Assert.AreEqual(30f, player.Health, 0.0001f,
                "same damage either way; falloff is the bullet's business");
        }
    }

    /// <summary>
    /// Per-hit detail in history.json, through the store's own
    /// Serialize and TryParse (the text the file holds; the disk swap
    /// around it is not exercised here). Three things have to hold: a
    /// detailed record comes back field for field, a record written
    /// before detail existed reads as "not recorded then" with every
    /// older field whole, and the head-hit average weighs sessions by
    /// their hits while skipping the old ones rather than reading their
    /// zeroes as a player who hit no heads.
    /// </summary>
    public sealed class HitDetailHistoryTests
    {
        private static void AssertHitEqual(HitRecord expected, HitRecord actual)
        {
            Assert.AreEqual(expected.weaponIndex, actual.weaponIndex);
            Assert.AreEqual(expected.weapon, actual.weapon);
            Assert.AreEqual(expected.zone, actual.zone);
            Assert.AreEqual(expected.distinctHead, actual.distinctHead);
            Assert.AreEqual(expected.distance, actual.distance, 0.0001f);
            Assert.AreEqual(expected.rangeIndex, actual.rangeIndex);
            Assert.AreEqual(expected.rangeLowerExclusive,
                actual.rangeLowerExclusive, 0.0001f);
            Assert.AreEqual(expected.rangeMaxDistance,
                actual.rangeMaxDistance, 0.0001f);
            Assert.AreEqual(expected.damage, actual.damage);
            Assert.AreEqual(expected.armorDamage, actual.armorDamage);
            Assert.AreEqual(expected.healthDamage, actual.healthDamage);
            Assert.AreEqual(expected.killed, actual.killed);
            Assert.AreEqual(expected.melee, actual.melee);
            Assert.AreEqual(expected.heavy, actual.heavy);
            Assert.AreEqual(expected.backstab, actual.backstab);
        }

        private static SessionRecord RoundTripped(SessionRecord record)
        {
            HistoryFile file = new HistoryFile();
            file.sessions.Add(record);
            HistoryFile parsed;
            Assert.IsTrue(HistoryStore.TryParse(HistoryStore.Serialize(file),
                out parsed));
            Assert.AreEqual(1, parsed.sessions.Count);
            return parsed.sessions[0];
        }

        private static SessionRecord Detailed(TrainingModeId mode, int difficulty,
            int headHits, int humanoidHits)
        {
            return new SessionRecord
            {
                mode = mode.ToString(),
                modeId = (int)mode,
                difficulty = difficulty,
                hitDetailVersion = 1,
                headHits = headHits,
                humanoidHits = humanoidHits,
                headHitRate = StatsMath.HeadHitRate(headHits, humanoidHits)
            };
        }

        [Test]
        public void HitDetail_JsonRoundTrip_EveryFieldOfEveryHit()
        {
            SessionRecord peek = new SessionRecord
            {
                timestampUtc = "2026-12-15T12:00:00Z",
                mode = TrainingModeId.Peek.ToString(),
                modeId = (int)TrainingModeId.Peek,
                difficulty = (int)TrainingDifficulty.Normal,
                score = 450,
                durationSeconds = 60f,
                shots = 5,
                hits = 3,
                accuracy = 0.6f,
                kills = 1,
                headshotKills = 0,
                headshotRate = 0f,
                averageReactionSeconds = 0.25f,
                reactionSamples = 3,
                hitDetailVersion = 1,
                headHits = 1,
                bodyHits = 1,
                legHits = 1,
                humanoidHits = 3,
                totalDamage = 335,
                totalHitDistance = 62.25f,
                headHitRate = StatsMath.HeadHitRate(1, 3)
            };
            peek.hitDetails.Add(new HitRecord
            {
                weaponIndex = 1, weapon = "Phantom",
                zone = (int)HitZone.Head, distinctHead = true,
                distance = 20.25f, rangeIndex = 1,
                rangeLowerExclusive = 20f, rangeMaxDistance = 999f,
                damage = 140, armorDamage = 50, healthDamage = 90,
                killed = false, melee = false, heavy = false
            });
            peek.hitDetails.Add(new HitRecord
            {
                weaponIndex = 2, weapon = "Operator",
                zone = (int)HitZone.Legs, distinctHead = true,
                distance = 40.5f, rangeIndex = 0,
                rangeLowerExclusive = 0f, rangeMaxDistance = 999f,
                damage = 120, armorDamage = 0, healthDamage = 120,
                killed = true, melee = false, heavy = false
            });
            peek.hitDetails.Add(new HitRecord
            {
                weaponIndex = 5, weapon = "Knife",
                zone = (int)HitZone.Body, distinctHead = true,
                distance = 1.5f, rangeIndex = -1,
                rangeLowerExclusive = 0f, rangeMaxDistance = 0f,
                damage = 75, armorDamage = 0, healthDamage = 75,
                killed = false, melee = true, heavy = true
            });
            // Detailed, but a sphere has no head to hit: version 1 with
            // no humanoid hit and no head-hit rate, which must not come
            // back looking like an old record or a zero.
            SessionRecord clicking = new SessionRecord
            {
                timestampUtc = "2026-12-15T12:05:00Z",
                mode = TrainingModeId.Clicking.ToString(),
                modeId = (int)TrainingModeId.Clicking,
                score = 100,
                kills = 1,
                averageReactionSeconds = 0.5f,
                reactionSamples = 1,
                hitDetailVersion = 1,
                totalDamage = 105,
                totalHitDistance = 10.75f,
                headHitRate = StatsMath.NoData
            };
            clicking.hitDetails.Add(new HitRecord
            {
                weaponIndex = 3, weapon = "Ghost",
                zone = (int)HitZone.Head, distinctHead = false,
                distance = 10.75f, rangeIndex = 0,
                rangeLowerExclusive = 0f, rangeMaxDistance = 30f,
                damage = 105, armorDamage = 0, healthDamage = 105,
                killed = true, melee = false, heavy = false
            });

            HistoryFile file = new HistoryFile();
            file.sessions.Add(peek);
            file.sessions.Add(clicking);
            string json = HistoryStore.Serialize(file);
            Assert.IsTrue(json.Contains("hitDetailVersion"));
            Assert.IsTrue(json.Contains("hitDetails"));

            HistoryFile parsed;
            Assert.IsTrue(HistoryStore.TryParse(json, out parsed));
            Assert.AreEqual(1, parsed.version, "detail rides on version 1");
            Assert.AreEqual(2, parsed.sessions.Count);

            SessionRecord read = parsed.sessions[0];
            Assert.AreEqual(peek.timestampUtc, read.timestampUtc);
            Assert.AreEqual(peek.mode, read.mode);
            Assert.AreEqual(peek.modeId, read.modeId);
            Assert.AreEqual(peek.score, read.score);
            Assert.AreEqual(peek.accuracy, read.accuracy, 0.0001f);
            Assert.AreEqual(0.25f, read.averageReactionSeconds, 0.0001f);
            Assert.AreEqual(3, read.reactionSamples);
            Assert.AreEqual(1, read.hitDetailVersion);
            Assert.AreEqual(1, read.headHits);
            Assert.AreEqual(1, read.bodyHits);
            Assert.AreEqual(1, read.legHits);
            Assert.AreEqual(3, read.humanoidHits);
            Assert.AreEqual(335, read.totalDamage);
            Assert.AreEqual(62.25f, read.totalHitDistance, 0.0001f);
            Assert.AreEqual(1f / 3f, read.headHitRate, 0.0001f);
            Assert.AreEqual(peek.hitDetails.Count, read.hitDetails.Count);
            for (int i = 0; i < peek.hitDetails.Count; i++)
                AssertHitEqual(peek.hitDetails[i], read.hitDetails[i]);

            SessionRecord sphere = parsed.sessions[1];
            Assert.AreEqual(1, sphere.hitDetailVersion);
            Assert.AreEqual(0, sphere.humanoidHits);
            Assert.AreEqual(0, sphere.headHits);
            Assert.AreEqual(StatsMath.NoData, sphere.headHitRate, 0.0001f);
            Assert.AreEqual(105, sphere.totalDamage);
            Assert.AreEqual(1, sphere.hitDetails.Count);
            AssertHitEqual(clicking.hitDetails[0], sphere.hitDetails[0]);
        }

        [Test]
        public void OldRecord_NoDetailFieldsAtAll_NormalisedAndKeptWhole()
        {
            // Written out by hand, the way a file from before per-hit
            // detail (and reaction time) actually looks: the fields are
            // absent, not zero, which is the case JsonUtility makes
            // awkward and a serialised new record could never prove.
            string json =
                "{\"version\":1,\"sessions\":[{" +
                "\"timestampUtc\":\"2026-12-14T10:00:00Z\"," +
                "\"mode\":\"Range\",\"modeId\":0,\"difficulty\":1," +
                "\"score\":1200,\"durationSeconds\":60.0," +
                "\"shots\":20,\"hits\":12,\"accuracy\":0.6," +
                "\"kills\":10,\"headshotKills\":4,\"headshotRate\":0.4," +
                "\"deaths\":0}]}";
            HistoryFile parsed;
            Assert.IsTrue(HistoryStore.TryParse(json, out parsed));
            Assert.AreEqual(1, parsed.sessions.Count);

            SessionRecord read = parsed.sessions[0];
            Assert.AreEqual("2026-12-14T10:00:00Z", read.timestampUtc);
            Assert.AreEqual("Range", read.mode);
            Assert.AreEqual((int)TrainingModeId.Range, read.modeId);
            Assert.AreEqual(1200, read.score);
            Assert.AreEqual(60f, read.durationSeconds, 0.0001f);
            Assert.AreEqual(20, read.shots);
            Assert.AreEqual(12, read.hits);
            Assert.AreEqual(0.6f, read.accuracy, 0.0001f);
            Assert.AreEqual(10, read.kills);
            Assert.AreEqual(4, read.headshotKills);
            Assert.AreEqual(0.4f, read.headshotRate, 0.0001f,
                "the kills-based rate keeps its meaning");
            Assert.AreEqual(StatsMath.NoData, read.averageReactionSeconds, 0.0001f);
            Assert.AreEqual(0, read.reactionSamples);

            Assert.AreEqual(0, read.hitDetailVersion, "not recorded then");
            Assert.IsNotNull(read.hitDetails);
            Assert.AreEqual(0, read.hitDetails.Count);
            Assert.AreEqual(0, read.headHits);
            Assert.AreEqual(0, read.bodyHits);
            Assert.AreEqual(0, read.legHits);
            Assert.AreEqual(0, read.humanoidHits);
            Assert.AreEqual(0, read.totalDamage);
            Assert.AreEqual(0f, read.totalHitDistance, 0.0001f);
            Assert.AreEqual(StatsMath.NoData, read.headHitRate, 0.0001f,
                "no data, never a zero rate");
            Assert.IsFalse(StatsMath.HasHitDetail(read));
        }

        [Test]
        public void VersionZero_StrayDetailBesideIt_IsStillNoData()
        {
            SessionRecord record = new SessionRecord
            {
                mode = TrainingModeId.Range.ToString(),
                modeId = (int)TrainingModeId.Range,
                score = 700,
                hitDetailVersion = 0,
                headHits = 9,
                bodyHits = 1,
                legHits = 1,
                humanoidHits = 11,
                totalDamage = 999,
                totalHitDistance = 250f,
                headHitRate = 0.9f
            };
            record.hitDetails.Add(new HitRecord { weapon = "Vandal", damage = 40 });

            SessionRecord read = RoundTripped(record);
            Assert.AreEqual(700, read.score, "the record itself survives");
            Assert.AreEqual(0, read.hitDetailVersion);
            Assert.AreEqual(0, read.hitDetails.Count);
            Assert.AreEqual(0, read.headHits);
            Assert.AreEqual(0, read.humanoidHits);
            Assert.AreEqual(0, read.totalDamage);
            Assert.AreEqual(0f, read.totalHitDistance, 0.0001f);
            Assert.AreEqual(StatsMath.NoData, read.headHitRate, 0.0001f);
        }

        [Test]
        public void DetailedRecord_HandEditedRateReDerived_NegativesClamped()
        {
            SessionRecord record = Detailed(TrainingModeId.Range, 1, 2, 3);
            record.headHitRate = 0.99f; // disagrees with the hits beside it
            record.bodyHits = -1;
            record.totalDamage = -5;
            record.totalHitDistance = -2f;

            SessionRecord read = RoundTripped(record);
            Assert.AreEqual(1, read.hitDetailVersion);
            Assert.AreEqual(2f / 3f, read.headHitRate, 0.0001f,
                "from the counts, not the stored word");
            Assert.AreEqual(0, read.bodyHits);
            Assert.AreEqual(0, read.totalDamage);
            Assert.AreEqual(0f, read.totalHitDistance, 0.0001f);
        }

        [Test]
        public void AverageHeadHitRate_WeighedByHits_NotTheMeanOfRates()
        {
            // One perfect single hit and nine body hits: the totals say
            // a tenth, the mean of the two rates would say a half.
            List<SessionRecord> records = new List<SessionRecord>
            {
                Detailed(TrainingModeId.Range, 1, 1, 1),
                Detailed(TrainingModeId.Range, 1, 0, 9)
            };
            Assert.AreEqual(0.1f,
                StatsMath.AverageHeadHitRate(records, (int)TrainingModeId.Range),
                0.0001f);
        }

        [Test]
        public void AverageHeadHitRate_OldRecordsSkipped_EvenWithCountsInThem()
        {
            SessionRecord old = new SessionRecord
            {
                mode = TrainingModeId.Range.ToString(),
                modeId = (int)TrainingModeId.Range,
                difficulty = 1,
                kills = 50,
                hitDetailVersion = 0,
                headHits = 100,
                humanoidHits = 100,
                headHitRate = 1f
            };
            List<SessionRecord> records = new List<SessionRecord>
            {
                old, null, Detailed(TrainingModeId.Range, 1, 1, 4)
            };
            Assert.AreEqual(0.25f,
                StatsMath.AverageHeadHitRate(records, (int)TrainingModeId.Range),
                0.0001f, "the detailed session alone");

            List<SessionRecord> onlyOld = new List<SessionRecord> { old, null };
            Assert.AreEqual(StatsMath.NoData,
                StatsMath.AverageHeadHitRate(onlyOld, (int)TrainingModeId.Range),
                0.0001f, "old history alone is no data, not zero");
        }

        [Test]
        public void AverageHeadHitRate_ModeAndDifficultyFilters_MinusOneIsAny()
        {
            List<SessionRecord> records = new List<SessionRecord>
            {
                Detailed(TrainingModeId.Range, 1, 1, 4),
                Detailed(TrainingModeId.Range, 2, 3, 4),
                Detailed(TrainingModeId.Peek, 1, 4, 4)
            };
            Assert.AreEqual(0.5f,
                StatsMath.AverageHeadHitRate(records, (int)TrainingModeId.Range),
                0.0001f, "both difficulties, peek left out");
            Assert.AreEqual(0.25f,
                StatsMath.AverageHeadHitRate(records, (int)TrainingModeId.Range, 1),
                0.0001f);
            Assert.AreEqual(0.75f,
                StatsMath.AverageHeadHitRate(records, (int)TrainingModeId.Range, 2),
                0.0001f);
            Assert.AreEqual(2f / 3f,
                StatsMath.AverageHeadHitRate(records, -1, -1),
                0.0001f, "every mode, still by totals");
            Assert.AreEqual(StatsMath.NoData,
                StatsMath.AverageHeadHitRate(records, (int)TrainingModeId.Duel),
                0.0001f, "a mode never played");
        }

        [Test]
        public void AverageHeadHitRate_NoListNoRecordsNoPersonHit_IsNoData()
        {
            int range = (int)TrainingModeId.Range;
            Assert.AreEqual(StatsMath.NoData,
                StatsMath.AverageHeadHitRate(null, range), 0.0001f);
            Assert.AreEqual(StatsMath.NoData,
                StatsMath.AverageHeadHitRate(new List<SessionRecord>(), range),
                0.0001f);
            // Detailed, but only spheres: no person was hit.
            List<SessionRecord> spheres = new List<SessionRecord>
            {
                Detailed(TrainingModeId.Range, 1, 0, 0)
            };
            Assert.AreEqual(StatsMath.NoData,
                StatsMath.AverageHeadHitRate(spheres, range), 0.0001f);
        }
    }
    /// <summary>
    /// The knife's backstab (2026-12-15): light 100 and heavy 150 from
    /// behind, twice the front 50 / 75, knife only. The multiplier and
    /// the angle live in the knife asset; these tests read the real
    /// asset and lock the shipped numbers. Angle convention: victim
    /// facing to victim-to-attacker, horizontally - 0 attacker dead
    /// ahead, 90 side-on, 180 dead behind; the asset threshold is 120
    /// and the boundary itself counts.
    /// </summary>
    public sealed class BackstabTests
    {
        private static Vector3 AttackerAt(float degrees)
        {
            float rad = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * 1.2f;
        }

        private static bool Behind(WeaponData weapon, float degrees)
        {
            return DamageCalculator.IsBackstab(weapon, Vector3.forward,
                Vector3.zero, AttackerAt(degrees));
        }

        [Test]
        public void KnifeAsset_CarriesTheMultiplierAndAngle()
        {
            WeaponData knife = DamageSystemTests.Load("Knife");
            Assert.AreEqual(2f, knife.BackstabDamageMultiplier, 0.0001f);
            Assert.AreEqual(120f, knife.BackstabMinAngleDegrees, 0.0001f);
        }

        [Test]
        public void Front50And75_Behind100And150_EveryZone()
        {
            WeaponData knife = DamageSystemTests.Load("Knife");
            foreach (HitZone zone in new[]
                     { HitZone.Head, HitZone.Body, HitZone.Legs })
            {
                Assert.AreEqual(50, DamageCalculator.GetHitDamage(
                    knife, zone, 1f, false, Behind(knife, 0f)), zone + " front light");
                Assert.AreEqual(75, DamageCalculator.GetHitDamage(
                    knife, zone, 1f, true, Behind(knife, 0f)), zone + " front heavy");
                Assert.AreEqual(100, DamageCalculator.GetHitDamage(
                    knife, zone, 1f, false, Behind(knife, 180f)), zone + " back light");
                Assert.AreEqual(150, DamageCalculator.GetHitDamage(
                    knife, zone, 1f, true, Behind(knife, 180f)), zone + " back heavy");
            }
        }

        [Test]
        public void SideIsNotBehind_BoundaryCounts_HeightIgnored()
        {
            WeaponData knife = DamageSystemTests.Load("Knife");
            Assert.IsFalse(Behind(knife, 90f), "side-on");
            Assert.IsFalse(Behind(knife, -90f), "other side");
            Assert.IsFalse(Behind(knife, 119.9f), "just inside the threshold");
            Assert.IsTrue(Behind(knife, 120f), "the boundary itself counts");
            Assert.IsTrue(Behind(knife, -120f), "boundary, other shoulder");
            Assert.IsTrue(Behind(knife, 150f));
            // Horizontal only: an attacker above and behind is behind,
            // a pitched facing still points its yaw.
            Assert.IsTrue(DamageCalculator.IsBackstab(knife,
                new Vector3(0f, 0.5f, 1f), Vector3.zero,
                new Vector3(0f, 3f, -1.2f)));
            Assert.IsFalse(DamageCalculator.IsBackstab(knife,
                Vector3.forward, Vector3.zero, Vector3.zero),
                "coincident roots invent no back");
            // The victim's real facing decides, not world axes.
            Assert.IsTrue(DamageCalculator.IsBackstab(knife, Vector3.right,
                new Vector3(10f, 0f, 10f), new Vector3(8.8f, 0f, 10f)));
            Assert.IsFalse(DamageCalculator.IsBackstab(knife, Vector3.right,
                new Vector3(10f, 0f, 10f), new Vector3(11.2f, 0f, 10f)));
        }

        [Test]
        public void GunsNeverDouble_EvenWithAMultiplierWrittenOnThem()
        {
            foreach (string name in new[]
                     { "Vandal", "Phantom", "Operator", "Ghost", "Sheriff" })
            {
                WeaponData gun = DamageSystemTests.Load(name);
                Assert.IsFalse(Behind(gun, 180f), name + " from behind");
                Assert.AreEqual(
                    DamageCalculator.GetDamage(gun, HitZone.Body, 10f),
                    DamageCalculator.GetHitDamage(gun, HitZone.Body, 10f,
                        false, true), name + " damage unscaled");
            }
            // A gun asset hand-edited to carry the knife's numbers still
            // cannot backstab: melee is the gate, not the fields.
            WeaponData edited = ScriptableObject.CreateInstance<WeaponData>();
            try
            {
                edited.FireMode = WeaponFireMode.Automatic;
                edited.DamageRanges =
                    DamageSystemTests.Load("Vandal").DamageRanges;
                edited.BackstabDamageMultiplier = 2f;
                edited.BackstabMinAngleDegrees = 120f;
                Assert.IsFalse(Behind(edited, 180f));
                Assert.AreEqual(40, DamageCalculator.GetHitDamage(edited,
                    HitZone.Body, 10f, false, true));
            }
            finally
            {
                Object.DestroyImmediate(edited);
            }
        }

        [Test]
        public void ArmourSplitsTheDoubledRawDamage()
        {
            WeaponData knife = DamageSystemTests.Load("Knife");
            int light = DamageCalculator.GetHitDamage(knife, HitZone.Body,
                1f, false, true);
            int heavy = DamageCalculator.GetHitDamage(knife, HitZone.Body,
                1f, true, true);
            int health, armor;
            // Heavy armour 50: the 66 percent share of 100 (66) and of
            // 150 (99) both exceed it, so armour absorbs its 50 and the
            // rest reaches health - doubled first, then the same split.
            DamageCalculator.SplitArmor(light,
                DamageCalculator.ArmorPoints(ArmorTier.Heavy),
                out health, out armor);
            Assert.AreEqual(100, light);
            Assert.AreEqual(50, armor); Assert.AreEqual(50, health);
            DamageCalculator.SplitArmor(heavy,
                DamageCalculator.ArmorPoints(ArmorTier.Heavy),
                out health, out armor);
            Assert.AreEqual(150, heavy);
            Assert.AreEqual(50, armor); Assert.AreEqual(100, health);
            // Light armour 25 and no armour, conserved every time.
            DamageCalculator.SplitArmor(light,
                DamageCalculator.ArmorPoints(ArmorTier.Light),
                out health, out armor);
            Assert.AreEqual(25, armor); Assert.AreEqual(75, health);
            DamageCalculator.SplitArmor(heavy, 0, out health, out armor);
            Assert.AreEqual(0, armor); Assert.AreEqual(150, health);
        }

        [Test]
        public void HistoryKeepsBackstabsDistinct_OldRecordsReadFalse()
        {
            SessionRecord record = new SessionRecord
            {
                mode = "BotRange", hitDetailVersion = 1, backstabHits = 1,
                botBackstabsOnPlayer = 2
            };
            record.hitDetails.Add(new HitRecord
            {
                weapon = "Knife", damage = 100, melee = true,
                backstab = true, distinctHead = true
            });
            record.hitDetails.Add(new HitRecord
            {
                weapon = "Vandal", damage = 40, distinctHead = true
            });
            HistoryFile file = new HistoryFile();
            file.sessions.Add(record);
            HistoryFile parsed;
            Assert.IsTrue(HistoryStore.TryParse(
                HistoryStore.Serialize(file), out parsed));
            Assert.IsTrue(parsed.sessions[0].hitDetails[0].backstab);
            Assert.IsFalse(parsed.sessions[0].hitDetails[1].backstab);
            Assert.AreEqual(1, parsed.sessions[0].backstabHits);
            Assert.AreEqual(2, parsed.sessions[0].botBackstabsOnPlayer);
            HistoryFile old;
            Assert.IsTrue(HistoryStore.TryParse(
                "{\"version\":1,\"sessions\":[{\"mode\":\"Range\"," +
                "\"hitDetailVersion\":1,\"hitDetails\":[{\"weapon\":" +
                "\"Knife\",\"damage\":50,\"melee\":true}]}]}", out old));
            Assert.IsFalse(old.sessions[0].hitDetails[0].backstab);
            Assert.AreEqual(0, old.sessions[0].backstabHits);
        }
    }
}
