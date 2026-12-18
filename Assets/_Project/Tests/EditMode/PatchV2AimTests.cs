using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Patch v2 item 1 + item 3 (aim half) regressions: part-based
    /// aim with Gaussian error, crouch-true settlement, channeling
    /// targets taking hits normally, one intent draw per
    /// acquisition, the Master/Apex presets and the 0.16 s reaction
    /// floor. The 10 m distribution test drives the real selector,
    /// Gaussian sampler and analytic body; weapon spread/recoil are
    /// excluded there (they are SpreadRecoilTests' territory) and
    /// the bands carry tolerance for them.
    /// </summary>
    public sealed class PatchV2AimTests
    {
        private const int Seed = 20261217;

        private static BotConfig Config()
        {
            BotConfig config = AssetDatabase.LoadAssetAtPath<BotConfig>(
                "Assets/_Project/Config/BotConfig.asset");
            Assert.IsNotNull(config);
            return config;
        }

        private static BotDifficultyPreset Preset(string name)
        {
            BotDifficultyPreset preset =
                AssetDatabase.LoadAssetAtPath<BotDifficultyPreset>(
                    "Assets/_Project/Config/Bot" + name + ".asset");
            Assert.IsNotNull(preset, "Bot" + name + " asset must exist");
            return preset;
        }

        private static BotSkill Skill(BotDifficultyChoice choice)
        {
            BotDifficultyPreset p = BotDefaults.Fill(
                ScriptableObject.CreateInstance<BotDifficultyPreset>(),
                choice);
            BotSkill s = BotSkill.From(p);
            Object.DestroyImmediate(p);
            return s;
        }

        /// <summary>Static target at 10 m, engagements of 4 shots
        /// (first-shot sigma, then tracking sigma), intent drawn
        /// once per engagement. Returns hit rate; headshot rate is
        /// head hits over all hits (patch v2 band definition).</summary>
        private static float Simulate10m(BotSkill skill, float heightScale,
            int engagements, out float headshotRate)
        {
            Vector3 eye = new Vector3(0f, 1.62f, 0f);
            Vector3 root = new Vector3(0f, 0f, 10f);
            SeededRandom rng = new SeededRandom(Seed);
            int shots = 0, hits = 0, headHits = 0;
            for (int e = 0; e < engagements; e++)
            {
                AimBodyPart intent = AimTargetSelector.DrawIntent(
                    skill.HeadIntent, rng.NextFloat(), rng.NextFloat());
                for (int shot = 0; shot < 4; shot++)
                {
                    float sigma = shot == 0
                        ? skill.FirstShotErrorDegrees
                        : skill.TrackingErrorDegrees;
                    Vector2 err = AimTargetSelector.GaussianDegrees(rng,
                        AimTargetSelector.EffectiveSigmaDegrees(sigma,
                            0f, 10f, 0f));
                    Vector3 point = AimTargetSelector.Point(root,
                        heightScale, intent);
                    float yaw, pitch;
                    BotLogic.YawPitchOf(point - eye, out yaw, out pitch);
                    Vector3 dir = BotLogic.DirectionOf(yaw + err.x,
                        pitch + err.y);
                    shots++;
                    HitZone zone;
                    float dist;
                    if (PlayerBody.TryRaycast(eye, dir, root, 180f,
                            heightScale, out zone, out dist))
                    {
                        hits++;
                        if (zone == HitZone.Head) headHits++;
                    }
                }
            }
            headshotRate = hits > 0 ? headHits / (float)hits : 0f;
            return hits / (float)shots;
        }

        [Test]
        public void Static10m_HeadshotRateInBandPerDifficulty()
        {
            BotDifficultyChoice[] choices =
            {
                BotDifficultyChoice.Easy, BotDifficultyChoice.Medium,
                BotDifficultyChoice.Hard, BotDifficultyChoice.Expert,
                BotDifficultyChoice.Master, BotDifficultyChoice.Apex
            };
            float[,] bands =
            {
                { 0.05f, 0.08f }, { 0.10f, 0.15f }, { 0.18f, 0.25f },
                { 0.25f, 0.32f }, { 0.30f, 0.36f }, { 0.33f, 0.40f }
            };
            float standing = PlayerBody.HeightScale(false, null);
            for (int i = 0; i < choices.Length; i++)
            {
                float headRate;
                float hitRate = Simulate10m(Skill(choices[i]), standing,
                    4000, out headRate);
                TestContext.Out.WriteLine(
                    "{0}: hit {1:P1} head/hits {2:P1} (band {3:P0}-{4:P0})",
                    choices[i], hitRate, headRate, bands[i, 0], bands[i, 1]);
                // +-4 points: weapon spread/recoil and live movement
                // are not in this harness.
                Assert.GreaterOrEqual(headRate, bands[i, 0] - 0.04f,
                    choices[i].ToString());
                Assert.LessOrEqual(headRate, bands[i, 1] + 0.04f,
                    choices[i].ToString());
            }
        }

        [Test]
        public void CrouchingTarget_HitRateNotClearlyBelowStanding()
        {
            float standing = PlayerBody.HeightScale(false, null);
            float crouched = PlayerBody.HeightScale(true, null);
            Assert.AreEqual(0.65f, crouched, 0.01f,
                "null config must still crouch (settlement bug)");
            float headS, headC;
            float hitS = Simulate10m(Skill(BotDifficultyChoice.Expert),
                standing, 4000, out headS);
            float hitC = Simulate10m(Skill(BotDifficultyChoice.Expert),
                crouched, 4000, out headC);
            TestContext.Out.WriteLine(
                "Expert 10 m hit rate standing {0:P1} crouched {1:P1}",
                hitS, hitC);
            Assert.GreaterOrEqual(hitC, hitS - 0.08f);
        }

        [Test]
        public void SettlementScale_CrouchingHumanIsNotStandingBody()
        {
            MatchActorRuntime human = new MatchActorRuntime
            {
                Crouching = true
            };
            Assert.AreEqual(0.65f, human.EffectiveHeightScale(null), 0.01f);
            human.HeightScale = 0.72f; // mid-transition wins over boolean
            Assert.AreEqual(0.72f, human.EffectiveHeightScale(null), 0.001f);
            human.HeightScale = 0f;
            // A ray at the crouched head height is a head hit on the
            // crouched body and only a torso hit on the standing one:
            // the old crouching=false settlement got this backwards.
            Vector3 root = new Vector3(0f, 0f, 10f);
            float crouchHeadY = AimTargetSelector.Point(root, 0.65f,
                AimBodyPart.Head).y;
            Vector3 eye = new Vector3(0f, crouchHeadY, 0f);
            HitZone zone;
            float dist;
            Assert.IsTrue(PlayerBody.TryRaycast(eye, Vector3.forward,
                root, 180f, human.EffectiveHeightScale(null),
                out zone, out dist));
            Assert.AreEqual(HitZone.Head, zone);
            Assert.IsTrue(PlayerBody.TryRaycast(eye, Vector3.forward,
                root, 180f, PlayerBody.HeightScale(false, null),
                out zone, out dist));
            Assert.AreEqual(HitZone.Body, zone);
        }

        [Test]
        public void ChannelingTarget_SettlesLikeAnyOther()
        {
            // Installing/defusing carries no settlement state: the
            // analytic body and the actor scale are identical whether
            // or not a channel is running, so a defuser takes hits
            // on exactly the standing/crouched terms. (The channel
            // only blocks the channeler's own trigger, in orders.)
            MatchActorRuntime defuser = new MatchActorRuntime
            {
                Crouching = true, HeightScale = 0.65f
            };
            Vector3 root = new Vector3(0f, 0f, 10f);
            Vector3 eye = new Vector3(0f, 1.62f, 0f);
            Vector3 chest = AimTargetSelector.Point(root, 0.65f,
                AimBodyPart.Chest);
            HitZone zone;
            float dist;
            Assert.IsTrue(PlayerBody.TryRaycast(eye,
                (chest - eye).normalized, root, 180f,
                defuser.EffectiveHeightScale(null), out zone, out dist));
            Assert.AreEqual(HitZone.Body, zone);
            defuser.SyncBodyScale(); // human/no root: safe no-op
        }

        [Test]
        public void Intent_DrawnOncePerAcquisition_NotPerShot()
        {
            BotConfig config = Config();
            WeaponData vandal = DamageSystemTests.Load("Vandal");
            BotCombatState combat = new BotCombatState();
            Vector3 eye = new Vector3(0f, 1.62f, 0f);
            Vector3 root = new Vector3(0f, 0f, 10f);
            float yaw, pitch;
            BotLogic.YawPitchOf(
                AimTargetSelector.Point(root, 0.9f, AimBodyPart.Chest) - eye,
                out yaw, out pitch);
            combat.Reset(config, Skill(BotDifficultyChoice.Expert), vandal,
                Seed, 0, yaw, pitch, false);
            AimBodyPart intent = AimBodyPart.Legs;
            bool seen = false;
            int shots = 0;
            for (int tick = 0; tick < BotLogic.TickRate * 3; tick++)
            {
                BotCombatInput input = new BotCombatInput
                {
                    Eye = eye, TargetRoot = root, Visible = true,
                    VisibleParts = AimPartVisibility.All,
                    TargetAlive = true, WeaponsFree = true,
                    TargetHeightScale = 0.9f
                };
                BotShot shot;
                if (combat.Tick(input, BotLogic.TickSeconds, out shot))
                {
                    shots++;
                    if (!seen) { intent = combat.IntentPart; seen = true; }
                    Assert.AreEqual(intent, combat.IntentPart,
                        "intent re-drawn mid-engagement");
                    Assert.AreEqual(combat.CurrentAimPart, shot.AimPart);
                }
            }
            Assert.GreaterOrEqual(shots, 3);
        }

        [Test]
        public void VisibleMask_OnlyLegsAimsLegs_OnlyHeadAimsHead()
        {
            Assert.AreEqual(AimBodyPart.Legs,
                AimTargetSelector.ResolveVisible(AimBodyPart.Chest,
                    AimPartVisibility.Legs));
            Assert.AreEqual(AimBodyPart.Head,
                AimTargetSelector.ResolveVisible(AimBodyPart.Abdomen,
                    AimPartVisibility.Head));
            Assert.AreEqual(AimBodyPart.Chest,
                AimTargetSelector.ResolveVisible(AimBodyPart.Chest,
                    AimPartVisibility.None),
                "legacy caller without a mask keeps its intent");
            Assert.IsTrue(AimTargetSelector.AnyVisible(
                AimPartVisibility.Legs));
        }

        [Test]
        public void Presets_MatchPatchV2Table()
        {
            // name, reactMean, reactSpread, firstErr, trackingFactor,
            // headIntent, recoil, counterStrafe, placement
            object[,] table =
            {
                { "Hard", 0.24f, 0.04f, 1.2f, 2.0f, 0.25f, 0.50f, 0.70f, 1.6f },
                { "Expert", 0.21f, 0.03f, 0.8f, 1.4f, 0.30f, 0.65f, 0.85f, 1.4f },
                { "Master", 0.20f, 0.025f, 0.55f, 1.0f, 0.33f, 0.80f, 0.93f, 1.2f },
                { "Apex", 0.18f, 0.02f, 0.35f, 0.7f, 0.36f, 0.90f, 0.98f, 0.8f }
            };
            for (int i = 0; i < table.GetLength(0); i++)
            {
                BotDifficultyPreset p = Preset((string)table[i, 0]);
                float mean = (p.ReactionMinSeconds + p.ReactionMaxSeconds) / 2f;
                float spread = (p.ReactionMaxSeconds - p.ReactionMinSeconds) / 2f;
                Assert.AreEqual((float)table[i, 1], mean, 0.001f, p.DisplayName);
                Assert.AreEqual((float)table[i, 2], spread, 0.001f, p.DisplayName);
                Assert.AreEqual((float)table[i, 3], p.FirstShotErrorDegrees,
                    0.001f, p.DisplayName);
                Assert.AreEqual((float)table[i, 4], p.TrackingFactor,
                    0.001f, p.DisplayName);
                Assert.AreEqual((float)table[i, 5], p.HeadIntent,
                    0.001f, p.DisplayName);
                Assert.AreEqual((float)table[i, 6], p.RecoilControlFactor,
                    0.001f, p.DisplayName);
                Assert.AreEqual((float)table[i, 7],
                    p.CounterStrafeProbability, 0.001f, p.DisplayName);
                Assert.AreEqual((float)table[i, 8],
                    p.PlacementSettleSeconds, 0.001f, p.DisplayName);
                Assert.AreEqual(TuningConfidence.Verified, p.Confidence,
                    p.DisplayName);
                Assert.Less(p.RecoilControlFactor, 1f,
                    "perfect recoil control is not a difficulty");
            }
        }

        [Test]
        public void ReactionFloor_Is016_AndConfigurable()
        {
            Assert.AreEqual(0.16f, Config().ReactionFloorSeconds, 0.0001f);
            Assert.AreEqual(0.16f, BotLogic.ReactionFloorSeconds, 0.0001f);
            SeededRandom rng = new SeededRandom(Seed);
            for (int i = 0; i < 2000; i++)
            {
                int ticks = BotLogic.ReactionTicks(0.05f, 0.10f, rng);
                Assert.GreaterOrEqual(ticks * BotLogic.TickSeconds,
                    0.16f - 0.0001f, "under-floor preset must be floored");
            }
            // Apex lives at the floor: 0.16-0.20 s, never below.
            BotSkill apex = Skill(BotDifficultyChoice.Apex);
            for (int i = 0; i < 2000; i++)
            {
                int ticks = BotLogic.ReactionTicks(apex.ReactionMinSeconds,
                    apex.ReactionMaxSeconds, rng,
                    Config().ReactionFloorSeconds);
                Assert.GreaterOrEqual(ticks * BotLogic.TickSeconds,
                    0.16f - 0.0001f);
                Assert.LessOrEqual(ticks * BotLogic.TickSeconds,
                    0.20f + 0.0001f);
            }
        }

        [Test]
        public void DifficultyIndices_ExistingSavesUnchanged()
        {
            Assert.AreEqual(0, (int)BotDifficultyChoice.Easy);
            Assert.AreEqual(1, (int)BotDifficultyChoice.Medium);
            Assert.AreEqual(2, (int)BotDifficultyChoice.Hard);
            Assert.AreEqual(3, (int)BotDifficultyChoice.Expert);
            Assert.AreEqual(4, (int)BotDifficultyChoice.Custom);
            Assert.AreEqual(5, (int)BotDifficultyChoice.Random);
            Assert.AreEqual(6, (int)BotDifficultyChoice.Master);
            Assert.AreEqual(7, (int)BotDifficultyChoice.Apex);
            BotRunSettings settings = new BotRunSettings
            {
                difficulty = (int)BotDifficultyChoice.Apex
            };
            settings.Normalize(50);
            Assert.AreEqual(7, settings.difficulty);
        }

        [Test]
        public void AimDiagnostics_CountsAimHitMiss()
        {
            AimDiagnostics.Reset();
            AimDiagnostics.RecordAim(AimBodyPart.Head);
            AimDiagnostics.RecordAim(AimBodyPart.Chest);
            AimDiagnostics.RecordHit(HitZone.Head);
            AimDiagnostics.RecordMiss(AimMissReason.BlockedByWorld);
            Assert.AreEqual(2, AimDiagnostics.Shots);
            Assert.AreEqual(1, AimDiagnostics.AimedAt(AimBodyPart.Head));
            Assert.AreEqual(1f, AimDiagnostics.HeadshotRate, 0.001f);
            Assert.AreEqual(1, AimDiagnostics.MissesFor(
                AimMissReason.BlockedByWorld));
            AimDiagnostics.Reset();
            Assert.AreEqual(0, AimDiagnostics.Shots);
        }
    }
}
