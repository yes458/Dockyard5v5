using System;
using System.IO;
using FpsTraining.Stage5;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// First-person-only spectate (task B): the viewmodel mapping
    /// that puts the spectated team-mate's weapon in hand, and the
    /// settings forcing that keeps an old third-person save from
    /// resurrecting the removed view. The cloned rig's look belongs
    /// to laptop screenshots; what EditMode can prove is that the
    /// right weapon/state is commanded and no stale state survives
    /// a target or weapon change.
    /// </summary>
    public sealed class Stage5SpectateTests
    {
        // Catalogue order mirrors the rig's root order (MatchWeapons):
        // Vandal, Phantom, Operator, Ghost, Sheriff, Knife,
        // StartingPistol. Numbers are the assets' shape, not a second
        // source of truth - the runtime builds this from WeaponData.
        private static SpectateViewmodelLogic5 Logic()
        {
            return new SpectateViewmodelLogic5(new[]
            {
                Entry("Vandal", false, true, 1f, 2.5f, 0f, 1.25f),
                Entry("Phantom", false, true, 1f, 2.5f, 0f, 1.25f),
                Entry("Operator", false, true, 1.5f, 3.7f, 1.6f, 2.5f),
                Entry("Ghost", false, false, 0.75f, 1.5f, 0f, 1.15f),
                Entry("Sheriff", false, false, 0.75f, 2.25f, 0f, 1.15f),
                Entry("Knife", true, false, 1f, 0f, 0f, 1f),
                Entry("StartingPistol", false, false, 0.75f, 1.5f, 0f,
                    1.15f)
            });
        }

        private static SpectateWeaponCatalogueEntry5 Entry(string id,
            bool melee, bool canAim, float equip, float reload,
            float bolt, float zoom)
        {
            return new SpectateWeaponCatalogueEntry5
            {
                WeaponId = id, IsMelee = melee, CanAim = canAim,
                EquipSeconds = equip, ReloadSeconds = reload,
                BoltSeconds = bolt, AdsZoom = zoom, ViewmodelKick = 1f
            };
        }

        [Test]
        public void AttachShowsCurrentWeaponAlreadyRaised()
        {
            SpectateViewmodelLogic5 logic = Logic();
            string[] ids =
            {
                "Vandal", "Phantom", "Operator", "Ghost", "Sheriff",
                "Knife", "StartingPistol"
            };
            for (int i = 0; i < ids.Length; i++)
            {
                logic.Reset();
                SpectateViewmodelCommand5 c = logic.Step(3, ids[i],
                    false, 10, 7, 0f, false, 0f);
                Assert.AreEqual(i, c.WeaponIndex, ids[i]);
                Assert.IsTrue(c.Attach, ids[i]);
                Assert.AreEqual(0.01f, c.EquipSeconds, 0.001f,
                    ids[i] + ": attach does not replay a draw");
                Assert.IsFalse(c.Fired, ids[i] + ": no invented shot");
                Assert.IsFalse(c.ShowSpike, ids[i]);
            }
        }

        [Test]
        public void LiveWeaponSwitchPlaysRealEquip()
        {
            SpectateViewmodelLogic5 logic = Logic();
            logic.Step(3, "Vandal", false, 0, 10, 0f, false, 0f);
            SpectateViewmodelCommand5 c = logic.Step(3, "Ghost",
                false, 15, 10, 0f, false, 0f);
            Assert.AreEqual(3, c.WeaponIndex);
            Assert.IsTrue(c.Attach);
            Assert.AreEqual(0.75f, c.EquipSeconds, 0.001f,
                "a switch watched live spends the bot's equip time");
            SpectateViewmodelCommand5 knife = logic.Step(3, "Knife",
                false, -1, 10, 0f, false, 0f);
            Assert.AreEqual(5, knife.WeaponIndex);
            Assert.AreEqual(1f, knife.EquipSeconds, 0.001f);
        }

        [Test]
        public void ReloadEdgesAndMidReloadAttach()
        {
            SpectateViewmodelLogic5 logic = Logic();
            logic.Step(3, "Vandal", false, 3, 0, 0f, false, 0f);
            SpectateViewmodelCommand5 start = logic.Step(3, "Vandal",
                true, 0, 0, 0f, false, 0f);
            Assert.IsTrue(start.StartReload);
            Assert.IsTrue(start.ReloadEmpty, "empty magazine reload");
            Assert.AreEqual(2.5f, start.ReloadSeconds, 0.001f);
            SpectateViewmodelCommand5 mid = logic.Step(3, "Vandal",
                true, 0, 0, 0f, false, 0f);
            Assert.IsFalse(mid.StartReload, "no restart mid-reload");
            SpectateViewmodelCommand5 end = logic.Step(3, "Vandal",
                false, 25, 0, 0f, false, 0f);
            Assert.IsTrue(end.CancelReload, "falling edge ends pose");

            // Attaching to a team-mate already reloading starts the
            // pose; the falling edge still ends it on time.
            SpectateViewmodelCommand5 attach = logic.Step(4, "Phantom",
                true, 5, 0, 0f, false, 0f);
            Assert.IsTrue(attach.Attach && attach.StartReload);
            Assert.IsFalse(attach.ReloadEmpty);
            Assert.IsTrue(logic.Step(4, "Phantom", false, 30, 0, 0f,
                false, 0f).CancelReload);

            // Knife never reloads, whatever the flag says.
            SpectateViewmodelCommand5 knife = logic.Step(4, "Knife",
                true, -1, 0, 0f, false, 0f);
            Assert.IsFalse(knife.StartReload);
        }

        [Test]
        public void AdsTravelAndMagnificationFollowBotAim()
        {
            SpectateViewmodelLogic5 logic = Logic();
            SpectateViewmodelCommand5 hip = logic.Step(3, "Vandal",
                false, 25, 0, 0f, false, 0f);
            Assert.AreEqual(0f, hip.AimBlend, 0.001f);
            Assert.AreEqual(1f, hip.Magnification, 0.001f);
            SpectateViewmodelCommand5 ads = logic.Step(3, "Vandal",
                false, 25, 0, 1f, false, 0f);
            Assert.AreEqual(1f, ads.AimBlend, 0.001f);
            Assert.AreEqual(1.25f, ads.Magnification, 0.001f);
            SpectateViewmodelCommand5 half = logic.Step(3, "Operator",
                false, 5, 0, 0.5f, false, 0f);
            Assert.AreEqual(1.75f, half.Magnification, 0.001f,
                "scoped zoom eases with the bot's AimAmount");
            // Sidearms never aim, even if a stray amount arrives.
            SpectateViewmodelCommand5 pistol = logic.Step(3, "Ghost",
                false, 15, 0, 1f, false, 0f);
            Assert.AreEqual(0f, pistol.AimBlend, 0.001f);
            Assert.AreEqual(1f, pistol.Magnification, 0.001f);
        }

        [Test]
        public void FireKickBoltAndKnifeSwing()
        {
            SpectateViewmodelLogic5 logic = Logic();
            logic.Step(3, "Operator", false, 5, 2, 1f, false, 0f);
            SpectateViewmodelCommand5 shot = logic.Step(3, "Operator",
                false, 4, 3, 0f, false, 0f);
            Assert.IsTrue(shot.Fired);
            Assert.IsTrue(shot.StartBolt, "Operator works the bolt");
            Assert.AreEqual(1.6f, shot.BoltSeconds, 0.001f);
            SpectateViewmodelCommand5 quiet = logic.Step(3, "Operator",
                false, 4, 3, 0f, false, 0f);
            Assert.IsFalse(quiet.Fired, "same counter, no replay");
            // Several shots between frames: one presentation kick.
            SpectateViewmodelCommand5 burst = logic.Step(3, "Vandal",
                false, 20, 9, 0f, false, 0f);
            Assert.IsFalse(burst.Fired,
                "weapon switch resets the shot baseline");
            Assert.IsTrue(logic.Step(3, "Vandal", false, 17, 12, 0f,
                false, 0f).Fired);
            // Target switch with a higher counter invents nothing.
            Assert.IsFalse(logic.Step(4, "Knife", false, -1, 99, 0f,
                false, 0f).Fired);
            Assert.IsTrue(logic.Step(4, "Knife", false, -1, 100, 0f,
                false, 0f).Fired, "knife swing is a fire edge");
            // Counter reset (round) is a new baseline, not a burst.
            Assert.IsFalse(logic.Step(4, "Knife", false, -1, 0, 0f,
                false, 0f).Fired);
        }

        [Test]
        public void PlantingShowsDeviceAndUnknownWeaponHidesGun()
        {
            SpectateViewmodelLogic5 logic = Logic();
            logic.Step(3, "Vandal", false, 25, 0, 1f, false, 0f);
            SpectateViewmodelCommand5 plant = logic.Step(3, "Vandal",
                false, 25, 0, 1f, true, 0.5f);
            Assert.IsTrue(plant.ShowSpike);
            Assert.AreEqual(0.5f, plant.SpikeLower, 0.001f);
            Assert.AreEqual(0f, plant.AimBlend, 0.001f,
                "no ADS pose while planting");
            Assert.AreEqual(1f, plant.Magnification, 0.001f);
            SpectateViewmodelCommand5 done = logic.Step(3, "Vandal",
                false, 25, 0, 0f, false, 0f);
            Assert.IsFalse(done.ShowSpike, "channel end restores gun");
            SpectateViewmodelCommand5 unknown = logic.Step(3,
                "FutureWeapon", false, 0, 0, 0f, false, 0f);
            Assert.AreEqual(-1, unknown.WeaponIndex,
                "unknown id hides the gun, never a stale weapon");
            Assert.IsFalse(unknown.Attach);
        }

        [Test]
        public void StoredThirdPersonIsForcedToFirstPerson()
        {
            string dir = Path.Combine(Path.GetTempPath(),
                "stage5-spectate-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "stage5-settings.json");
                // An old save with the retired choice, and a
                // hand-edited out-of-range value.
                File.WriteAllText(path,
                    "{\"SchemaVersion\":1,\"DefaultSpectateView\":0}");
                Stage5Settings loaded = Stage5Settings.Load(path);
                Assert.AreEqual(SpectateViewMode.FirstPerson,
                    loaded.DefaultSpectateView);
                loaded.DefaultSpectateView =
                    (SpectateViewMode)99;
                loaded.Normalize();
                Assert.AreEqual(SpectateViewMode.FirstPerson,
                    loaded.DefaultSpectateView);
                string error;
                Assert.IsTrue(loaded.Save(out error), error);
                Assert.AreEqual(SpectateViewMode.FirstPerson,
                    Stage5Settings.Load(path).DefaultSpectateView,
                    "the forced value is what persists");
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (Exception) { /* temp dir */ }
            }
        }

        [Test]
        public void FallbackRootParentKeepsSpectateCloneResolvable()
        {
            // b18 root cause: fallback roots hung under the rig
            // transform, outside ViewmodelRoot, so CloneForSpectate
            // resolved them to null and destroyed the whole clone
            // (dead player saw no hands, no gun).
            GameObject rig = new GameObject("Rig");
            GameObject root = new GameObject("ViewmodelRoot");
            root.transform.SetParent(rig.transform, false);
            GameObject pose = new GameObject("RifleRoot");
            pose.transform.SetParent(root.transform, false);
            GameObject fallback = new GameObject("FallbackRoot");
            try
            {
                Transform parent = WeaponViewmodels.FallbackRootParent(
                    pose.transform, rig.transform);
                Assert.AreSame(root.transform, parent,
                    "fallback hangs under ViewmodelRoot");
                fallback.transform.SetParent(parent, false);
                string[] path = WeaponViewmodels.RelativePath(
                    root.transform, fallback.transform);
                Assert.IsNotNull(path,
                    "clone path resolution must find the fallback");
                GameObject cloneRoot = UnityEngine.Object.Instantiate(root);
                try
                {
                    Assert.IsNotNull(WeaponViewmodels.ResolvePath(
                        cloneRoot.transform, path),
                        "cloned fallback root resolves, clone survives");
                }
                finally { UnityEngine.Object.DestroyImmediate(cloneRoot); }
                // The old wrong parent is exactly the null path.
                fallback.transform.SetParent(rig.transform, false);
                Assert.IsNull(WeaponViewmodels.RelativePath(
                    root.transform, fallback.transform),
                    "outside ViewmodelRoot = unresolvable (b18 bug)");
            }
            finally { UnityEngine.Object.DestroyImmediate(rig); }
        }

    }
}
