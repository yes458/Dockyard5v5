using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>Contract tests for the procedural viewmodels (TP FBX counts kept):
    /// catalogue order, sockets, ADS authority, budgets, bone names and the
    /// vertex-colour slot decoding. Imported-mesh counts are measured by
    /// ViewmodelBuilder at setup, once the FBX exists.</summary>
    public sealed class ViewmodelModelTests
    {
        [Test]
        public void CatalogueOrderAndSocketsAreExact()
        {
            WeaponPresentationData[] weapons = ViewmodelConfig.CreateDefaults();
            Assert.AreEqual(6, weapons.Length);
            for (int i = 0; i < 6; i++)
            {
                Assert.AreEqual(ViewmodelConfig.WeaponIds[i], weapons[i].Id);
                foreach (string name in ViewmodelConfig.SocketNames)
                {
                    ViewmodelSocketData socket;
                    Assert.IsTrue(weapons[i].TryGetSocket(name, out socket),
                        weapons[i].Id + " missing " + name);
                }
                Assert.AreEqual(15, weapons[i].RightPose.JointEulers.Length);
                Assert.AreEqual(15, weapons[i].LeftPose.JointEulers.Length);
            }
            foreach (string name in ViewmodelConfig.KnifeSocketNames)
            {
                ViewmodelSocketData socket;
                Assert.IsTrue(weapons[5].TryGetSocket(name, out socket), name);
            }
        }

        [Test]
        public void AdsStaysLowAndSightLinesHold()
        {
            WeaponPresentationData[] w = ViewmodelConfig.CreateDefaults();
            // Rifles centred and well down; ADSPoint never lifts them.
            Assert.AreEqual(0f, w[0].AdsPosition.x, 0.0001f);
            Assert.AreEqual(0f, w[1].AdsPosition.x, 0.0001f);
            Assert.AreEqual(-0.178f, w[0].AdsPosition.y, 0.0001f);
            Assert.AreEqual(-0.172f, w[1].AdsPosition.y, 0.0001f);
            // Scope and pistol sight lines are exactly -AdsPosition.y.
            Assert.AreEqual(0.122f, -w[2].AdsPosition.y, 0.0001f);
            Assert.AreEqual(0.085f, -w[3].AdsPosition.y, 0.0001f);
            Assert.AreEqual(0.095f, -w[4].AdsPosition.y, 0.0001f);
            for (int i = 0; i < 5; i++)
            {
                ViewmodelSocketData muzzle;
                Assert.IsTrue(w[i].TryGetSocket("Muzzle", out muzzle));
                Assert.Greater(muzzle.Position.z, 0.3f, "+Z muzzle");
            }
        }

        [Test]
        public void ScriptCountsAreInsideBudgets()
        {
            for (int i = 0; i < 6; i++)
            {
                Assert.IsTrue(ViewmodelMeshData.InBudget(
                    ViewmodelConfig.WeaponIds[i],
                    OriginalWeaponModels.ScriptTriangles[i]),
                    ViewmodelConfig.WeaponIds[i]);
                Assert.IsTrue(ViewmodelMeshData.InBudget(
                    ViewmodelConfig.WeaponIds[i] + "_TP",
                    OriginalWeaponModels.ThirdPersonScriptTriangles[i]));
            }
            Assert.IsTrue(ViewmodelMeshData.InBudget("GloveArms",
                OriginalWeaponModels.ArmsScriptTriangles));
        }

        [Test]
        public void ExactScriptCountsMaterialsAndSocketOrderHold()
        {
            CollectionAssert.AreEqual(
                new[] { 7612, 7992, 7996, 4352, 7544, 3992 },
                OriginalWeaponModels.ScriptTriangles);
            CollectionAssert.AreEqual(
                new[] { 760, 856, 1084, 1184, 1336, 948 },
                OriginalWeaponModels.ThirdPersonScriptTriangles);
            Assert.AreEqual(4968, OriginalWeaponModels.ArmsScriptTriangles);
            CollectionAssert.AreEqual(new[] { 2, 2, 2, 2, 2, 1 },
                OriginalWeaponModels.ScriptMaterials);
            CollectionAssert.AreEqual(new[] { 2, 2, 2, 2, 2, 1 },
                OriginalWeaponModels.ThirdPersonScriptMaterials);
            Assert.AreEqual(1, OriginalWeaponModels.ArmsScriptMaterials);
            for (int i = 0; i < ViewmodelConfig.SocketNames.Length; i++)
                Assert.AreEqual(ViewmodelConfig.SocketNames[i],
                    WeaponViewmodels.SocketNames[i]);
            for (int i = 0; i < ViewmodelConfig.KnifeSocketNames.Length; i++)
                Assert.AreEqual(ViewmodelConfig.KnifeSocketNames[i],
                    WeaponViewmodels.SocketNames[6 + i]);
            Assert.AreEqual(4, OriginalWeaponModels.VandalAdsTops.Length);
            Assert.AreEqual(5, OriginalWeaponModels.PhantomAdsTops.Length);
            Assert.Less(OriginalWeaponModels.OperatorMagazineTopY -
                OriginalWeaponModels.OperatorMagazineBottomY, 0.075f);
            Assert.Greater(OriginalWeaponModels.OperatorMagazineBottomY -
                OriginalWeaponModels.OperatorGripBottomY, 0.055f);
            Assert.AreEqual(37,
                new HashSet<string>(GloveArmRig.AllBoneNames()).Count);
        }

        [Test]
        public void BoneNamesAndLengthsAreTheContract()
        {
            string[] bones = GloveArmRig.AllBoneNames();
            Assert.AreEqual(37, bones.Length);
            CollectionAssert.Contains(bones, "Arm_L");
            CollectionAssert.Contains(bones, "Forearm_R");
            CollectionAssert.Contains(bones, "Hand_L");
            CollectionAssert.Contains(bones, "Thumb_1_R");
            CollectionAssert.Contains(bones, "Little_3_L");
            Assert.AreEqual(0.32f, GloveArmRig.UpperArmLength, 0.0001f);
            Assert.AreEqual(0.30f, GloveArmRig.ForearmLength, 0.0001f);
        }

        [Test]
        public void VertexColourSlotsDecodeAgainstTheConfig()
        {
            Color[] palette =
            {
                Color.red, Color.green, Color.blue, Color.black, Color.white,
                // Explicit pure yellow: Unity Color.yellow g=0.9216 (measured).
                new Color(1f, 1f, 0f), Color.gray, Color.cyan
            };
            Color encoded = new Color(5f / 7f, 0.5f, 0.5f, 1f);
            Color decoded = ViewmodelMeshData.Decode(encoded, palette);
            Assert.AreEqual(0.5f, decoded.r, 0.001f);
            Assert.AreEqual(0.5f, decoded.g, 0.001f);
            Assert.AreEqual(0f, decoded.b, 0.001f);
            // Blender's FBX exporter writes the same encoding sRGB-bent
            // (measured 2026-12-16: every gun arrived cyan/cream until
            // this decoded); it must land on the same slot and shade.
            Color srgb = ViewmodelMeshData.Decode(encoded.gamma, palette);
            Assert.AreEqual(0.5f, srgb.r, 0.01f);
            Assert.AreEqual(0.5f, srgb.g, 0.01f);
            Assert.AreEqual(0f, srgb.b, 0.001f);
            // A plain colour is left alone.
            Assert.AreEqual(Color.magenta,
                ViewmodelMeshData.Decode(Color.magenta, palette));
        }

        [Test]
        public void EnsureDefaultsSeedsWithoutOverwritingTuning()
        {
            ViewmodelConfig config =
                ScriptableObject.CreateInstance<ViewmodelConfig>();
            config.Weapons[0].Sockets[0].Position = new Vector3(9f, 9f, 9f);
            config.EnsureDefaults();
            ViewmodelSocketData muzzle;
            Assert.IsTrue(config.Weapons[0].TryGetSocket("Muzzle", out muzzle));
            // Geometry contract is re-seeded over stale FBX placement.
            Assert.AreEqual(0f, muzzle.Position.x, 0.0001f);
            Assert.AreEqual(0.680f, muzzle.Position.z, 0.0001f);
            Object.DestroyImmediate(config);
        }
    }
}
