using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Sidearms have no aim down sights (the player's correction,
    /// 2026-12-16), locked two ways: the Ghost and Sheriff assets carry
    /// AimMode None, and WeaponData.CanAimDownSights - the one rule the
    /// player's click and hold aim, the bots and the viewmodel viewer
    /// all read - refuses the Sidearm category whatever AimMode an
    /// asset is edited back to. Rifles keep their ADS, the Operator its
    /// scope, and the knife never aims (its right click is the heavy
    /// attack, which does not come through this rule).
    /// </summary>
    public sealed class SidearmAimTests
    {
        private readonly List<WeaponData> _made = new List<WeaponData>();

        private WeaponData Make(WeaponCategory category,
            WeaponAimMode aimMode,
            WeaponFireMode fireMode = WeaponFireMode.SemiAutomatic)
        {
            WeaponData weapon = ScriptableObject.CreateInstance<WeaponData>();
            weapon.Category = category;
            weapon.AimMode = aimMode;
            weapon.FireMode = fireMode;
            _made.Add(weapon);
            return weapon;
        }

        [TearDown]
        public void DestroyMade()
        {
            for (int i = 0; i < _made.Count; i++)
                Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        [Test]
        public void ASidearmNeverAimsWhateverItsAssetSays()
        {
            Assert.IsFalse(WeaponData.CanAimDownSights(
                Make(WeaponCategory.Sidearm, WeaponAimMode.Ads)),
                "sidearm edited back to Ads");
            Assert.IsFalse(WeaponData.CanAimDownSights(
                Make(WeaponCategory.Sidearm, WeaponAimMode.Scope)),
                "sidearm edited to Scope");
            Assert.IsFalse(WeaponData.CanAimDownSights(
                Make(WeaponCategory.Sidearm, WeaponAimMode.None)));
        }

        [Test]
        public void PrimariesKeepAdsAndScopeAndMeleeNeverAims()
        {
            Assert.IsTrue(WeaponData.CanAimDownSights(
                Make(WeaponCategory.Primary, WeaponAimMode.Ads,
                    WeaponFireMode.Automatic)));
            Assert.IsTrue(WeaponData.CanAimDownSights(
                Make(WeaponCategory.Primary, WeaponAimMode.Scope,
                    WeaponFireMode.BoltAction)));
            Assert.IsFalse(WeaponData.CanAimDownSights(
                Make(WeaponCategory.Primary, WeaponAimMode.None)));
            Assert.IsFalse(WeaponData.CanAimDownSights(
                Make(WeaponCategory.Melee, WeaponAimMode.Ads,
                    WeaponFireMode.Melee)));
            Assert.IsFalse(WeaponData.CanAimDownSights(
                Make(WeaponCategory.Primary, WeaponAimMode.Ads,
                    WeaponFireMode.Melee)),
                "a melee fire mode never aims, whatever the category");
            Assert.IsFalse(WeaponData.CanAimDownSights(null));
        }

        [Test]
        public void TheConfigAssetsSayTheSame()
        {
            string[] sidearms = { "Ghost", "Sheriff" };
            for (int i = 0; i < sidearms.Length; i++)
            {
                WeaponData weapon = DamageSystemTests.Load(sidearms[i]);
                Assert.AreEqual(WeaponCategory.Sidearm, weapon.Category,
                    sidearms[i]);
                Assert.AreEqual(WeaponAimMode.None, weapon.AimMode,
                    sidearms[i] + " asset");
                Assert.IsFalse(WeaponData.CanAimDownSights(weapon),
                    sidearms[i]);
            }

            string[] rifles = { "Vandal", "Phantom" };
            for (int i = 0; i < rifles.Length; i++)
            {
                WeaponData weapon = DamageSystemTests.Load(rifles[i]);
                Assert.AreEqual(WeaponAimMode.Ads, weapon.AimMode, rifles[i]);
                Assert.IsTrue(WeaponData.CanAimDownSights(weapon), rifles[i]);
            }

            WeaponData scope = DamageSystemTests.Load("Operator");
            Assert.AreEqual(WeaponAimMode.Scope, scope.AimMode);
            Assert.IsTrue(WeaponData.CanAimDownSights(scope));

            Assert.IsFalse(WeaponData.CanAimDownSights(
                DamageSystemTests.Load("Knife")));
        }

        [Test]
        public void TheViewerOffersNoSidearmAdsClip()
        {
            // Even a sidearm asset edited back to Ads gets no clip, and
            // the catalogue index covers a viewer with no assets wired.
            WeaponData edited = Make(WeaponCategory.Sidearm,
                WeaponAimMode.Ads);
            Assert.IsFalse(ViewmodelAnimationLogic.Has(
                ViewmodelAnimationLogic.Ghost, ViewmodelAnimationKind.Ads,
                edited));
            Assert.IsFalse(ViewmodelAnimationLogic.Has(
                ViewmodelAnimationLogic.Sheriff, ViewmodelAnimationKind.Ads,
                DamageSystemTests.Load("Sheriff")));
            Assert.IsFalse(ViewmodelAnimationLogic.Has(
                ViewmodelAnimationLogic.Ghost, ViewmodelAnimationKind.Ads,
                null));
            // The rest of the sidearm's clips are untouched, and the
            // rifles and the Operator keep theirs.
            Assert.IsTrue(ViewmodelAnimationLogic.Has(
                ViewmodelAnimationLogic.Ghost, ViewmodelAnimationKind.Fire,
                edited));
            Assert.IsTrue(ViewmodelAnimationLogic.Has(
                ViewmodelAnimationLogic.Vandal, ViewmodelAnimationKind.Ads,
                DamageSystemTests.Load("Vandal")));
            Assert.IsTrue(ViewmodelAnimationLogic.Has(
                ViewmodelAnimationLogic.Operator, ViewmodelAnimationKind.Ads,
                DamageSystemTests.Load("Operator")));
            Assert.IsFalse(ViewmodelAnimationLogic.Has(
                ViewmodelAnimationLogic.Knife, ViewmodelAnimationKind.Ads,
                DamageSystemTests.Load("Knife")));
        }
    }
}
