using System;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Setup-time checks on stage 3's pure logic and tuning: the mode
    /// registry, every legal and illegal state-machine move, timers,
    /// scoring, free-practice limits, difficulty order, the bot aim model
    /// and the arena layout. A failure throws and stops the build, because
    /// a trainer whose Esc key can strand you, or whose hard mode is easier
    /// than its easy mode, is worse than no build. Scene behaviour (a bot
    /// really peeking, a tracer really showing) still needs a real play.
    /// </summary>
    internal static class Stage3Validation
    {
        public static void Validate(TrainingConfig config)
        {
            Check(config != null, "training config exists");
            ValidateRegistry();
            ValidateStateMachine();
            ValidateTimerAndScores();
            ValidateFreePractice();
            ValidateDifficulties(config);
            ValidateConfigAndLayout(config);
            ValidateSettingsInput();
            Debug.Log("[Stage3] Validation passed: six modes, state machine, timers, " +
                      "scoring, free-practice limits, difficulties, bot aim, layout, " +
                      "typed settings, crosshair ranges.");
        }

        private static void ValidateRegistry()
        {
            Array ids = Enum.GetValues(typeof(TrainingModeId));
            Check(ids.Length == 6, "exactly six mode ids");
            Check(TrainingModes.All.Length == 6, "exactly six registered modes");
            foreach (TrainingModeId id in ids)
            {
                int found = 0;
                for (int i = 0; i < TrainingModes.All.Length; i++)
                {
                    if (TrainingModes.All[i].Id == id)
                        found++;
                }
                Check(found == 1, id + " registered exactly once");
                ModeDefinition definition = TrainingModes.Find(id);
                Check(definition.Id == id, id + " findable");
                Check(!string.IsNullOrEmpty(definition.DisplayName) &&
                      !string.IsNullOrEmpty(definition.Description),
                    id + " has a Chinese name and description for the menu");
                Check(!(definition.IsTimed && definition.IsEndless),
                    id + " is not both timed and endless");
            }

            Check(TrainingModes.Find(TrainingModeId.Clicking).IsTimed &&
                  TrainingModes.Find(TrainingModeId.Tracking).IsTimed,
                "clicking and tracking run against a clock");
            Check(TrainingModes.Find(TrainingModeId.Range).IsEndless &&
                  TrainingModes.Find(TrainingModeId.FreePractice).IsEndless,
                "range and free practice are endless");
            Check(TrainingModes.Find(TrainingModeId.Peek).UsesPlayerHealth &&
                  TrainingModes.Find(TrainingModeId.Duel).UsesPlayerHealth,
                "modes with armed bots use player health");
            Check(!TrainingModes.Find(TrainingModeId.Range).UsesPlayerHealth &&
                  !TrainingModes.Find(TrainingModeId.Clicking).UsesPlayerHealth &&
                  !TrainingModes.Find(TrainingModeId.Tracking).UsesPlayerHealth &&
                  !TrainingModes.Find(TrainingModeId.FreePractice).UsesPlayerHealth,
                "target-only modes never hurt the player");
            // 2026-12-15 user correction: the range is plain targets only.
            // The manager enforces ArmedBots after every setup, so zero
            // here means no range target can shoot back.
            Check(TrainingModes.Find(TrainingModeId.Range).ArmedBots == 0,
                "range fields no armed bots");
            Check(TrainingModes.Find(TrainingModeId.Clicking).ArmedBots == 0 &&
                  TrainingModes.Find(TrainingModeId.Tracking).ArmedBots == 0 &&
                  TrainingModes.Find(TrainingModeId.FreePractice).ArmedBots == 0,
                "clicking/tracking/free field no armed bots");
            Check(TrainingModes.Find(TrainingModeId.Peek).ArmedBots == 1 &&
                  TrainingModes.Find(TrainingModeId.Duel).ArmedBots == 1,
                "peek and duel keep their one armed bot");
        }

        private static void ValidateStateMachine()
        {
            ModeSession session = new ModeSession();
            Check(session.Phase == ModePhase.Menu && !session.HasMode, "opens on the menu");
            Check(!session.Pause() && !session.Resume() && !session.Finish() &&
                  !session.Restart() && !session.BackToMenu(),
                "nothing but starting a mode is legal in the menu");

            Check(session.StartMode(TrainingModeId.Clicking), "menu starts a mode");
            Check(session.Phase == ModePhase.Playing && session.Mode == TrainingModeId.Clicking,
                "playing the chosen mode");
            Check(!session.StartMode(TrainingModeId.Duel) && !session.Resume(),
                "no switching modes or resuming mid-play");

            Check(session.Pause() && session.Phase == ModePhase.Paused, "Esc pauses");
            Check(!session.Pause() && !session.StartMode(TrainingModeId.Range),
                "paused is not a menu");
            Check(session.Resume() && session.Phase == ModePhase.Playing, "Esc resumes");

            Check(session.Finish() && session.Phase == ModePhase.Results, "clock ends a session");
            Check(!session.Pause() && !session.Finish(), "results cannot pause or re-finish");
            Check(session.Restart() && session.Phase == ModePhase.Playing &&
                  session.Mode == TrainingModeId.Clicking, "one more round, same mode");

            Check(session.Pause() && session.Finish(),
                "an endless mode can be ended from the pause menu");
            Check(session.BackToMenu() && session.Phase == ModePhase.Menu && !session.HasMode,
                "results go back to the menu");

            Check(session.StartMode(TrainingModeId.FreePractice) && session.BackToMenu(),
                "leaving mid-mode is always possible");
            Check(session.StartMode(TrainingModeId.Duel) && session.Pause() &&
                  session.Restart() && session.Phase == ModePhase.Playing,
                "restart from pause plays again");
        }

        private static void ValidateTimerAndScores()
        {
            SessionTimer timer = new SessionTimer();
            timer.Start(30f);
            Check(!timer.Tick(10f) && Near(timer.Remaining, 20f) && Near(timer.Elapsed, 10f),
                "timer counts down");
            Check(!timer.Tick(-5f) && Near(timer.Remaining, 20f),
                "negative time gives nothing back");
            Check(timer.Tick(25f) && timer.Remaining == 0f && timer.IsFinished,
                "timer finishes, never below zero");
            Check(!timer.Tick(1f), "a finished timer finishes only once");
            timer.Start(0f);
            Check(timer.IsFinished && !timer.Tick(1f), "zero-length timer is already done");

            Check(ScoreLogic.Accuracy(0, 0) == 0f && ScoreLogic.Accuracy(5, 0) == 0f,
                "no shots, no accuracy, no division by zero");
            Check(Near(ScoreLogic.Accuracy(3, 4), 0.75f) && ScoreLogic.Accuracy(9, 4) == 1f,
                "accuracy is a clamped fraction");
            Check(ScoreLogic.ClickingScore(0, 20) == 0, "no targets, no score");
            Check(ScoreLogic.ClickingScore(20, 20) > ScoreLogic.ClickingScore(20, 60),
                "clicking pays for not spraying");
            Check(ScoreLogic.ClickingScore(21, 60) > ScoreLogic.ClickingScore(20, 60),
                "more targets always score more");
            Check(ScoreLogic.TrackingScore(12.5f) == 1250 && ScoreLogic.TrackingScore(-3f) == 0,
                "tracking score is on-target time");
            Check(Near(ScoreLogic.OnTargetFraction(15f, 45f), 1f / 3f) &&
                  ScoreLogic.OnTargetFraction(99f, 45f) == 1f &&
                  ScoreLogic.OnTargetFraction(5f, 0f) == 0f, "on-target fraction is clamped");
            Check(ScoreLogic.PeekScore(0, 0.4f) == 0 &&
                  ScoreLogic.PeekScore(10, 0.4f) > ScoreLogic.PeekScore(10, 1.4f) &&
                  ScoreLogic.PeekScore(11, 1.4f) > ScoreLogic.PeekScore(10, 1.4f),
                "peek pays for kills and for speed");
            Check(ScoreLogic.FormatSeconds(30f) == "30.0" &&
                  ScoreLogic.FormatSeconds(75.2f) == "1:15.2" &&
                  ScoreLogic.FormatSeconds(-2f) == "0.0", "clock formatting");
        }

        private static void ValidateFreePractice()
        {
            FreePracticeParameters free = new FreePracticeParameters();
            Check(free.Distance >= FreePracticeParameters.MinDistance &&
                  free.Size == 1f && free.Speed == 0f, "free practice opens sane");

            free.AdjustDistance(1000);
            Check(free.Distance == FreePracticeParameters.MaxDistance, "distance clamps high");
            free.AdjustDistance(-1000);
            Check(free.Distance == FreePracticeParameters.MinDistance,
                "a target can never be placed inside the player");
            free.AdjustSize(1000);
            Check(free.Size == FreePracticeParameters.MaxSize, "size clamps high");
            free.AdjustSize(-1000);
            Check(free.Size == FreePracticeParameters.MinSize, "size clamps low");
            free.AdjustSpeed(1000);
            Check(free.Speed == FreePracticeParameters.MaxSpeed, "speed clamps high");
            free.AdjustSpeed(-1000);
            Check(free.Speed == 0f, "speed reaches a standing target, never negative");

            free.Set(15f, 1f, 0f);
            free.AdjustSize(3);
            Check(Near(free.Size, 1.3f), "size steps stay on clean tenths");
            free.Set(-99f, 99f, -99f);
            Check(free.Distance == FreePracticeParameters.MinDistance &&
                  free.Size == FreePracticeParameters.MaxSize && free.Speed == 0f,
                "direct set is clamped too");
        }

        private static void ValidateDifficulties(TrainingConfig config)
        {
            Check(config.Difficulties != null && config.Difficulties.Length == 3,
                "three difficulties");
            DifficultyProfile easy = config.ProfileFor(TrainingDifficulty.Easy);
            DifficultyProfile normal = config.ProfileFor(TrainingDifficulty.Normal);
            DifficultyProfile hard = config.ProfileFor(TrainingDifficulty.Hard);
            Check(easy != normal && normal != hard, "difficulties are distinct profiles");
            Check(config.ProfileFor((TrainingDifficulty)99) == hard &&
                  config.ProfileFor((TrainingDifficulty)(-3)) == easy,
                "an out-of-range difficulty clamps instead of crashing");

            Check(easy.BotReactionTime > normal.BotReactionTime &&
                  normal.BotReactionTime > hard.BotReactionTime,
                "harder bots react sooner");
            Check(easy.BotFireInterval > normal.BotFireInterval &&
                  normal.BotFireInterval > hard.BotFireInterval, "harder bots fire faster");
            Check(easy.BotDamage < normal.BotDamage && normal.BotDamage < hard.BotDamage,
                "harder bots hit harder");
            Check(easy.BotHitChance < normal.BotHitChance &&
                  normal.BotHitChance < hard.BotHitChance, "harder bots aim better");
            Check(easy.BotMoveSpeed < normal.BotMoveSpeed &&
                  normal.BotMoveSpeed < hard.BotMoveSpeed, "harder bots move faster");
            Check(easy.MovingTargetSpeedScale < normal.MovingTargetSpeedScale &&
                  normal.MovingTargetSpeedScale < hard.MovingTargetSpeedScale,
                "range dummies strafe faster");
            Check(easy.ClickTargetDiameter > normal.ClickTargetDiameter &&
                  normal.ClickTargetDiameter > hard.ClickTargetDiameter,
                "clicking targets shrink");
            Check(easy.TrackingTargetDiameter > normal.TrackingTargetDiameter &&
                  normal.TrackingTargetDiameter > hard.TrackingTargetDiameter &&
                  easy.TrackingSpeed < normal.TrackingSpeed &&
                  normal.TrackingSpeed < hard.TrackingSpeed,
                "the tracking target shrinks and speeds up");

            DifficultyProfile[] all = { easy, normal, hard };
            for (int i = 0; i < all.Length; i++)
            {
                DifficultyProfile p = all[i];
                Check(!string.IsNullOrEmpty(p.DisplayName), "difficulty " + i + " is named");
                Check(p.BotReactionTime >= 0.25f && p.BotReactionTime <= 1.5f &&
                      p.BotReactionVariance >= 0f &&
                      p.BotReactionVariance < p.BotReactionTime,
                    p.DisplayName + " reaction leaves a human a chance");
                Check(p.BotFireInterval > 0.1f && p.BotDamage > 0f &&
                      p.BotDamage < config.PlayerMaxHealth,
                    p.DisplayName + " no single bot shot kills");
                Check(p.BotHitChance > 0.05f && p.BotHitChance < 0.9f,
                    p.DisplayName + " bots miss sometimes");
                Check(p.ClickTargetDiameter > 0.2f && p.ClickTargetDiameter < 0.7f,
                    p.DisplayName + " clicking target is head-sized, not a beach ball");

                // The aim model itself.
                float standing = BotAim.HitChance(p, 0f, BotAim.ReferenceDistance);
                Check(Near(standing, p.BotHitChance),
                    p.DisplayName + " profile chance is the stationary reference");
                Check(BotAim.HitChance(p, 5.4f, 15f) < standing,
                    p.DisplayName + " running makes you harder to hit");
                Check(BotAim.HitChance(p, 0f, 40f) < standing,
                    p.DisplayName + " distance helps");
                Check(BotAim.HitChance(p, 0f, 4f) <= 0.92f &&
                      BotAim.HitChance(p, 99f, 200f) >= 0.02f,
                    p.DisplayName + " hit chance is always a real probability");
                Check(BotAim.ReactionSeconds(p, 0f) < BotAim.ReactionSeconds(p, 1f) &&
                      BotAim.ReactionSeconds(p, 0f) >= 0.15f,
                    p.DisplayName + " rolled reaction is ordered and floored");
            }

            // Expected damage per second on a stationary player: ordered,
            // and hard mode still gives you seconds, not frames.
            float easyDps = easy.BotHitChance * easy.BotDamage / easy.BotFireInterval;
            float normalDps = normal.BotHitChance * normal.BotDamage / normal.BotFireInterval;
            float hardDps = hard.BotHitChance * hard.BotDamage / hard.BotFireInterval;
            Check(easyDps < normalDps && normalDps < hardDps, "bot pressure is ordered");
            Check(config.PlayerMaxHealth / hardDps > 1.5f,
                "even hard mode cannot delete a full-health player instantly");
            Check(BotAim.HitChance(null, 0f, 15f) == 0f, "no profile, no hits");
        }

        private static void ValidateConfigAndLayout(TrainingConfig config)
        {
            Check(config.ClickingSeconds > 0f && config.TrackingSeconds > 0f &&
                  config.CountdownSeconds >= 0f && config.CountdownSeconds < 3f,
                "session lengths are playable");
            Check(config.ClickingTargetsAtOnce >= 1 && config.ClickingTargetsAtOnce <= 6,
                "clicking targets fit the pool");
            Check(config.PeekAttempts >= 5 && config.PeekExposeTimeout > 1f,
                "peek runs enough attempts to mean something");
            Check(config.DuelRoundsToWin >= 1 && config.DuelRoundSeconds > 10f,
                "duel rounds can be won");
            Check(config.PlayerMaxHealth > 0f && config.BotMaxHealth > 0f &&
                  config.DummyMaxHealth > 0f, "health is positive");
            Check(config.PeekBotDamageScale > 0f && config.DuelBotDamageScale > 0f,
                "peek and duel bots still shoot back");
            // The pool is sized by the range: eleven ordinary targets
            // plus the distance lane's seven stations, all at once.
            // Free practice keeps its own ceiling, inside that pool.
            Check(ModeManager.DummyPoolSize == 18 &&
                  ArenaLayout.DistanceTargets.Length == 7 &&
                  11 + ArenaLayout.DistanceTargets.Length == ModeManager.DummyPoolSize,
                "dummy pool is 11 ordinary plus 7 distance targets");
            Check(config.FreeMaxTargets >= 1 &&
                  config.FreeMaxTargets <= ModeManager.DummyPoolSize,
                "free targets fit the dummy pool");

            // Arenas cannot see into each other.
            Vector3[] centres =
            {
                Vector3.zero, ArenaLayout.AimCentre, ArenaLayout.PeekCentre,
                ArenaLayout.DuelCentre, ArenaLayout.FreeCentre
            };
            for (int i = 0; i < centres.Length; i++)
            {
                for (int j = i + 1; j < centres.Length; j++)
                {
                    Check(Vector3.Distance(centres[i], centres[j]) > 50f,
                        "arenas " + i + " and " + j + " are far apart");
                }
            }

            // Peek gaps: ordered, separate, wide enough for a bot.
            Check(ArenaLayout.PeekGapCentres.Length == 3, "three peek corners");
            for (int i = 1; i < ArenaLayout.PeekGapCentres.Length; i++)
            {
                Check(ArenaLayout.PeekGapCentres[i] - ArenaLayout.PeekGapCentres[i - 1] >
                      ArenaLayout.PeekGapWidth + 1f, "peek gaps have wall between them");
            }
            Check(ArenaLayout.PeekGapWidth > 1f, "a bot fits through a peek gap");
            Check(ArenaLayout.PeekWallZ > ArenaLayout.PeekSpawn.z - ArenaLayout.PeekCentre.z,
                "the peek wall is in front of the spawn");

            Check(Mathf.Abs(ArenaLayout.DuelBotSpawn.x - ArenaLayout.DuelCentre.x) <=
                      ArenaLayout.DuelBotHalfWidth &&
                  ArenaLayout.DuelBotSpawn.z - ArenaLayout.DuelCentre.z >= ArenaLayout.DuelBotMinZ &&
                  ArenaLayout.DuelBotSpawn.z - ArenaLayout.DuelCentre.z <= ArenaLayout.DuelBotMaxZ,
                "the duel bot spawns inside its own clear rectangle");
            Check(ArenaLayout.ClickingPlaneZ - (ArenaLayout.AimSpawn.z - ArenaLayout.AimCentre.z) >= 8f,
                "clicking targets are at a real distance");
            Check(FreePracticeParameters.MaxDistance <=
                  ArenaLayout.FreeMaxZ - (ArenaLayout.FreeSpawn.z - ArenaLayout.FreeCentre.z),
                "the furthest free target still fits the arena");
        }

        private static void ValidateSettingsInput()
        {
            float value;
            Check(SettingsInput.TryParseClamped("0.1234", 0.01f, 3f, out value) &&
                  Mathf.Abs(value - 0.1234f) < 0.00001f,
                "typed sensitivity keeps four decimals");
            Check(SettingsInput.TryParseClamped(" 0.35 ", 0.01f, 3f, out value) &&
                  Near(value, 0.35f), "surrounding spaces are fine");
            Check(SettingsInput.TryParseClamped("99", 0.01f, 3f, out value) && value == 3f &&
                  SettingsInput.TryParseClamped("-5", 0.01f, 3f, out value) && value == 0.01f,
                "typed numbers clamp to the real range");
            Check(!SettingsInput.TryParseClamped("", 0f, 1f, out value) &&
                  !SettingsInput.TryParseClamped("abc", 0f, 1f, out value) &&
                  !SettingsInput.TryParseClamped("0.3.5", 0f, 1f, out value) &&
                  !SettingsInput.TryParseClamped("NaN", 0f, 1f, out value) &&
                  !SettingsInput.TryParseClamped(null, 0f, 1f, out value),
                "bad typed text is rejected, never a crash or a silent zero");
            Check(SettingsInput.Format(0.35f, 4) == "0.3500" &&
                  SettingsInput.Format(800f, 0) == "800",
                "fields show the decimals they promise");

            string canonical;
            Color colour;
            Check(SettingsInput.TryParseHexColour("#33FF99", out canonical, out colour) &&
                  canonical == "#33FF99" && Near(colour.g, 1f),
                "hex colour with hash");
            Check(SettingsInput.TryParseHexColour("33ff99", out canonical, out colour) &&
                  canonical == "#33FF99", "hex colour without hash, any case");
            Check(!SettingsInput.TryParseHexColour("#12345", out canonical, out colour) &&
                  !SettingsInput.TryParseHexColour("#GGGGGG", out canonical, out colour) &&
                  !SettingsInput.TryParseHexColour("", out canonical, out colour),
                "bad hex colours are rejected");

            Check(Near(SettingsInput.AimSensitivity(0.8f, 1f), 0.8f) &&
                  Near(SettingsInput.AimSensitivity(0.4f, 1f), 0.4f),
                "aim multiplier 1 is exactly the old feel");
            Check(SettingsInput.AimSensitivity(0.4f, 2f) >
                      SettingsInput.AimSensitivity(0.4f, 1f) &&
                  SettingsInput.AimSensitivity(0.8f, 99f) <= 4f &&
                  SettingsInput.AimSensitivity(0.8f, 0f) >= 0.01f,
                "aim multipliers move the right way and stay bounded");

            CrosshairSettings crosshair = CrosshairSettings.Defaults();
            Check(crosshair.DotEnabled && crosshair.InnerEnabled &&
                  !crosshair.OuterEnabled && crosshair.OutlineEnabled &&
                  crosshair.ColourHex == "#33FF99",
                "default crosshair is the familiar green one, plus outline");
            crosshair.ColourHex = "nonsense";
            crosshair.DotSize = 999f;
            crosshair.InnerLength = -3f;
            crosshair.InnerOffset = 999f;
            crosshair.OuterOpacity = 250f;
            crosshair.OutlineThickness = -1f;
            crosshair.Clamp();
            Check(crosshair.ColourHex == CrosshairSettings.DefaultColourHex &&
                  crosshair.DotSize == 12f && crosshair.InnerLength == 1f &&
                  crosshair.InnerOffset == 60f && crosshair.OuterOpacity == 100f &&
                  crosshair.OutlineThickness == 0f,
                "every crosshair value clamps, bad colour falls back");
            CrosshairSettings copy = new CrosshairSettings();
            copy.CopyFrom(CrosshairSettings.Defaults());
            Check(copy.InnerLength == 12f && copy.OuterOffset == 26f,
                "reset really restores defaults");
        }

        private static bool Near(float value, float expected)
        {
            return Mathf.Abs(value - expected) < 0.001f;
        }

        private static void Check(bool condition, string what)
        {
            if (!condition)
                throw new InvalidOperationException("[Stage3] Validation failed: " + what);
        }
    }
}
