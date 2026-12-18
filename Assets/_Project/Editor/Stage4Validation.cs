using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Setup-time checks on stage 4: history JSON round-trip and corrupt
    /// recovery (in a temp file, never the player's), best/latest/trend
    /// statistics, reaction and kills-per-minute maths, chart ranges,
    /// duel and endless scores, the crosshair code round-trip and
    /// rejection of junk, keyboard/mouse rebinding swap and reserved
    /// rules, spatial-audio/footstep numbers and the graphics tiers.
    /// A failure throws and stops the build.
    /// </summary>
    internal static class Stage4Validation
    {
        public static void Validate()
        {
            ValidateHistory();
            ValidateStats();
            ValidateCrosshairCode();
            ValidateKeyBindings();
            ValidateMouseBindings();
            ValidateAudio();
            ValidateGraphics();
            ValidateViewmodels();
            ValidateVandalReticle();
            ValidatePhantomReticle();
            ValidateScenery();
            ValidateKillFeedback();
            ValidateShaderAnchors();
            ValidateProceduralMesh();
            ValidateBots();
            // Aim input: click is the default an upgrading player lands on,
            // only a stored 1 is hold, junk never invents a third mode.
            Check(SettingsInput.AimInputModeFromStored(0) == AimInputMode.Click &&
                  SettingsInput.AimInputModeFromStored(1) == AimInputMode.Hold &&
                  SettingsInput.AimInputModeFromStored(99) == AimInputMode.Click &&
                  SettingsInput.AimInputModeFromStored(-1) == AimInputMode.Click &&
                  (int)AimInputMode.Click == 0,
                "aim input mode defaults to click, hold only when stored");
            Debug.Log("[Stage4] Validation passed: history JSON and corrupt " +
                      "recovery, statistics and chart ranges, crosshair code, " +
                      "keyboard/mouse rebinding, spatial audio and footsteps, " +
                      "graphics tiers, viewmodel parts, sight lines and " +
                      "the Vandal ADS frame and Phantom arch, " +
                      "hitboxes, arenas and modelled people, kill streak, " +
                      "clips, shards and badges, bot assets and arena, " +
                      "aim input mode.");
        }

        private static SessionRecord Record(int mode, int difficulty, int score)
        {
            return new SessionRecord
            {
                timestampUtc = "2026-12-15T04:00:00Z",
                mode = ((TrainingModeId)mode).ToString(),
                modeId = mode, difficulty = difficulty,
                difficultyName = "普通", score = score,
                durationSeconds = 30f, shots = 40, hits = 30,
                accuracy = 0.75f, kills = 25, headshotKills = 10,
                headshotRate = 0.4f
            };
        }

        private static void ValidateHistory()
        {
            HistoryFile data = new HistoryFile();
            data.sessions.Add(Record(1, 1, 1000));
            data.sessions.Add(Record(1, 1, 1500));
            data.sessions.Add(Record(1, 2, 2000));
            data.sessions.Add(Record(1, 1, 1200));
            data.sessions.Add(Record(4, 1, 3200));

            HistoryFile parsed;
            Check(HistoryStore.TryParse(HistoryStore.Serialize(data), out parsed),
                "history JSON round-trips");
            Check(parsed.sessions.Count == 5 && parsed.sessions[1].score == 1500 &&
                  parsed.sessions[0].mode == "Clicking" &&
                  Mathf.Abs(parsed.sessions[0].accuracy - 0.75f) < 0.001f,
                "round-trip keeps fields");
            Check(!HistoryStore.TryParse("", out parsed) &&
                  !HistoryStore.TryParse("not json {{{", out parsed) &&
                  !HistoryStore.TryParse("{\"version\":1,\"sessions\":[", out parsed),
                "empty, junk and truncated history are rejected, not crashed on");

            string path = Path.Combine(Application.temporaryCachePath,
                "stage4-validation-history.json");
            try
            {
                if (File.Exists(path)) File.Delete(path);
                Check(HistoryStore.LoadFrom(path).sessions.Count == 0,
                    "missing history is a first run");
                Check(HistoryStore.SaveTo(path, data), "history saves");
                Check(HistoryStore.LoadFrom(path).sessions.Count == 5,
                    "saved history loads back");
                File.WriteAllText(path, "corrupt {{{");
                Check(HistoryStore.LoadFrom(path).sessions.Count == 0,
                    "corrupt history starts clean");
                Check(File.Exists(path + ".corrupt.bak"),
                    "corrupt history is backed up first");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".corrupt.bak")) File.Delete(path + ".corrupt.bak");
                if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            }

            IList<SessionRecord> r = data.sessions;
            Check(HistoryLogic.Best(r, 1, 1).score == 1500,
                "best is per mode and difficulty");
            Check(HistoryLogic.Best(r, 1, -1).score == 2000,
                "best across difficulties");
            Check(HistoryLogic.Best(r, 2, -1) == null, "unplayed mode has no best");
            Check(HistoryLogic.Latest(r, 1, 1).score == 1200, "latest is append order");
            Check(HistoryLogic.CountFor(r, 1) == 4, "session count");
            List<int> recent = HistoryLogic.RecentScores(r, 1, 3);
            Check(recent.Count == 3 && recent[0] == 1500 && recent[2] == 1200,
                "trend is oldest first, capped");
            Check(HistoryLogic.Bar(0, 0, 10).Length == 10 &&
                  HistoryLogic.Bar(5, 10, 10).Length == 10 &&
                  HistoryLogic.Bar(1, 10000, 10)[0] == '■',
                "bars never divide by zero and a played session shows");
            Check(HistoryLogic.DuelScore(3, 1, 3, 1) >
                  HistoryLogic.DuelScore(1, 3, 1, 0) &&
                  HistoryLogic.DuelScore(0, 3, 0, 0) == 0,
                "winning a duel outscores losing, never negative");
            Check(HistoryLogic.EndlessScore(10, 4) == 1200 &&
                  HistoryLogic.EndlessScore(0, 0) == 0, "endless score");
            Check(HistoryLogic.DisplayTime("junk") == "junk",
                "bad timestamp shown as-is");
        }

        private static SessionRecord ReactionRecord(int mode, int difficulty,
            float reaction, int samples)
        {
            SessionRecord record = Record(mode, difficulty, 1000);
            record.averageReactionSeconds = reaction;
            record.reactionSamples = samples;
            return record;
        }

        private static void ValidateStats()
        {
            // Kills per minute: derived, -1 only when there is no duration
            // to divide by; a played session with no kills is an honest 0.
            Check(StatsMath.KillsPerMinute(30, 30f) == 60f &&
                  StatsMath.KillsPerMinute(15, 30f) == 30f &&
                  StatsMath.KillsPerMinute(0, 30f) == 0f &&
                  StatsMath.KillsPerMinute(-5, 30f) == 0f,
                "kills per minute");
            Check(StatsMath.KillsPerMinute(30, 0f) == StatsMath.NoData &&
                  StatsMath.KillsPerMinute(30, -1f) == StatsMath.NoData &&
                  StatsMath.KillsPerMinute(30, float.NaN) == StatsMath.NoData &&
                  StatsMath.KillsPerMinute(null) == StatsMath.NoData,
                "no duration is no data, never a divide by zero");

            // One session's samples: only real, positive times are kept.
            ReactionAccumulator reaction = new ReactionAccumulator();
            Check(reaction.Samples == 0 &&
                  reaction.AverageSeconds == StatsMath.NoData,
                "empty reaction accumulator is no data");
            Check(!reaction.Add(0f) && !reaction.Add(-1f) &&
                  !reaction.Add(float.NaN) &&
                  !reaction.Add(float.PositiveInfinity) &&
                  reaction.Samples == 0,
                "zero, negative, NaN and infinite reactions are dropped");
            Check(reaction.Add(0.4f) && reaction.Add(0.6f) &&
                  reaction.Samples == 2 && Near(reaction.AverageSeconds, 0.5f),
                "reaction accumulator averages the kept samples");
            reaction.Reset();
            Check(reaction.Samples == 0 &&
                  reaction.AverageSeconds == StatsMath.NoData,
                "reaction accumulator resets");

            // Weighted by samples, not by session: (0.5*30 + 1.0*2) / 32.
            // The pre-reaction record and the other mode must not move it.
            List<SessionRecord> records = new List<SessionRecord>
            {
                ReactionRecord(1, 1, 0.5f, 30),
                ReactionRecord(1, 1, StatsMath.NoData, 0),
                ReactionRecord(3, 1, 0.1f, 100),
                ReactionRecord(1, 1, 1.0f, 2)
            };
            Check(Near(StatsMath.AverageReactionSeconds(records, 1), 0.53125f) &&
                  Near(StatsMath.AverageReactionSeconds(records, 1, 1), 0.53125f),
                "reaction average is weighted by sample count");
            Check(StatsMath.AverageReactionSeconds(records, 2) == StatsMath.NoData &&
                  StatsMath.AverageReactionSeconds(records, 1, 2) == StatsMath.NoData &&
                  StatsMath.AverageReactionSeconds(null, 1) == StatsMath.NoData,
                "a mode with no reaction data stays no data");
            // A hand-edited valid record with no sample count weighs as one.
            List<SessionRecord> handEdited = new List<SessionRecord>
            {
                ReactionRecord(1, 1, 0.5f, 0), ReactionRecord(1, 1, 1.0f, 1)
            };
            Check(Near(StatsMath.AverageReactionSeconds(handEdited, 1), 0.75f),
                "a valid record with no sample count weighs as one sample");

            // Total kills over total time: 30 in 30 s plus 30 in 90 s is
            // 30/min overall, not the 40/min a mean of rates would claim.
            SessionRecord shortSession = Record(1, 1, 1000);
            shortSession.kills = 30;
            shortSession.durationSeconds = 30f;
            SessionRecord longSession = Record(1, 1, 1000);
            longSession.kills = 30;
            longSession.durationSeconds = 90f;
            SessionRecord noTime = Record(1, 1, 1000);
            noTime.kills = 999;
            noTime.durationSeconds = 0f;
            List<SessionRecord> timed = new List<SessionRecord>
                { shortSession, longSession, noTime };
            Check(Near(StatsMath.AverageKillsPerMinute(timed, 1), 30f) &&
                  StatsMath.AverageKillsPerMinute(timed, 2) == StatsMath.NoData,
                "average kills per minute is totals, ignoring timeless records");

            // Chart values skip sessions without reaction data entirely,
            // so an old file cannot draw a row of instant zeroes.
            List<SessionRecord> trend = new List<SessionRecord>
            {
                ReactionRecord(1, 1, 0.5f, 10),
                ReactionRecord(1, 1, StatsMath.NoData, 0),
                ReactionRecord(1, 1, 0.4f, 10),
                ReactionRecord(3, 1, 0.2f, 10),
                ReactionRecord(1, 1, 0.3f, 10)
            };
            float[] reactions = StatsMath.RecentReactionValues(trend, 1, 10);
            Check(reactions.Length == 3 && Near(reactions[0], 0.5f) &&
                  Near(reactions[1], 0.4f) && Near(reactions[2], 0.3f),
                "recent reactions are oldest first, old records skipped");
            float[] lastTwo = StatsMath.RecentReactionValues(trend, 1, 2);
            Check(lastTwo.Length == 2 && Near(lastTwo[0], 0.4f) &&
                  Near(lastTwo[1], 0.3f) &&
                  StatsMath.RecentReactionValues(trend, 1, 0).Length == 0 &&
                  StatsMath.RecentReactionValues(null, 1, 5).Length == 0 &&
                  StatsMath.RecentReactionValues(trend, 2, 5).Length == 0,
                "recent reactions cap and empty cases");
            float[] scores = StatsMath.RecentScoreValues(trend, 1, 2);
            Check(scores.Length == 2 && scores[0] == 1000f && scores[1] == 1000f &&
                  StatsMath.RecentScoreValues(null, 1, 5).Length == 0,
                "recent score values");

            // A file written before reaction time existed: the field is
            // simply absent, and must load as -1/0, not as an instant 0.
            // The second session spells the 0 out, samples and all.
            HistoryFile old;
            Check(HistoryStore.TryParse(
                    "{\"version\":1,\"sessions\":[" +
                    "{\"timestampUtc\":\"2026-12-15T04:00:00Z\",\"mode\":\"Clicking\"," +
                    "\"modeId\":1,\"difficulty\":1,\"score\":1000," +
                    "\"durationSeconds\":30.0,\"kills\":20}," +
                    "{\"modeId\":1,\"difficulty\":1,\"score\":900," +
                    "\"durationSeconds\":30.0,\"kills\":18," +
                    "\"averageReactionSeconds\":0.0,\"reactionSamples\":9}]}",
                    out old),
                "a pre-reaction history file still parses");
            Check(old.sessions.Count == 2 &&
                  old.sessions[0].averageReactionSeconds == StatsMath.NoData &&
                  old.sessions[0].reactionSamples == 0 &&
                  old.sessions[1].averageReactionSeconds == StatsMath.NoData &&
                  old.sessions[1].reactionSamples == 0 &&
                  StatsMath.KillsPerMinute(old.sessions[0]) == 40f,
                "missing reaction normalises to -1/0, kills per minute still derived");

            HistoryFile fresh = new HistoryFile();
            fresh.sessions.Add(ReactionRecord(1, 1, 0.42f, 17));
            HistoryFile back;
            Check(HistoryStore.TryParse(HistoryStore.Serialize(fresh), out back) &&
                  Near(back.sessions[0].averageReactionSeconds, 0.42f) &&
                  back.sessions[0].reactionSamples == 17,
                "reaction fields round-trip through JSON");

            ValidateClearFile();
            ValidateChartRanges();
        }

        private static void ValidateClearFile()
        {
            // Temporary files only, never the player's history.
            string path = Path.Combine(Application.temporaryCachePath,
                "stage4-validation-clear.json");
            string missing = Path.Combine(Application.temporaryCachePath,
                "stage4-validation-clear-missing.json");
            try
            {
                foreach (string p in new[] { path, missing })
                    foreach (string suffix in new[] { "", ".bak", ".tmp" })
                        if (File.Exists(p + suffix)) File.Delete(p + suffix);

                HistoryFile data = new HistoryFile();
                data.sessions.Add(Record(1, 1, 1000));
                data.sessions.Add(Record(4, 1, 3200));
                Check(HistoryStore.SaveTo(path, data), "clear fixture saves");
                Check(HistoryStore.ClearFile(path), "history file clears");
                Check(File.Exists(path) &&
                      HistoryStore.LoadFrom(path).sessions.Count == 0,
                    "cleared history is a written empty file, not a missing one");
                Check(File.Exists(path + ".bak") &&
                      HistoryStore.LoadFrom(path + ".bak").sessions.Count == 2,
                    "one backup generation keeps what was cleared");
                Check(HistoryStore.ClearFile(missing) && File.Exists(missing) &&
                      HistoryStore.LoadFrom(missing).sessions.Count == 0 &&
                      !File.Exists(missing + ".bak"),
                    "clearing a missing history succeeds with nothing to back up");
                Check(!HistoryStore.ClearFile("") && !HistoryStore.ClearFile(null),
                    "clearing no path is refused");
            }
            finally
            {
                foreach (string p in new[] { path, missing })
                    foreach (string suffix in new[] { "", ".bak", ".tmp" })
                        if (File.Exists(p + suffix)) File.Delete(p + suffix);
            }
        }

        private static void ValidateChartRanges()
        {
            // Semantics read off HistoryChart.ComputeRange: empty and
            // all-zero get 0..1, one level gets max(15%, 0.01) of air,
            // a real range gets 12% padding floored at 0, and a zero
            // baseline keeps 0 with 8% headroom. Negative, NaN and
            // infinite values are sanitised to 0 first.
            float min;
            float max;
            HistoryChart.ComputeRange(null, false, out min, out max);
            Check(min == 0f && max == 1f, "null chart range is 0..1");
            HistoryChart.ComputeRange(new float[0], true, out min, out max);
            Check(min == 0f && max == 1f, "empty chart range is 0..1");
            HistoryChart.ComputeRange(new[] { 0f, 0f, 0f }, false, out min, out max);
            Check(min == 0f && max == 1f, "all-zero chart range is 0..1");
            HistoryChart.ComputeRange(new[] { 0f, 0f }, true, out min, out max);
            Check(min == 0f && max == 1f, "all-zero zero-baseline range is 0..1");
            HistoryChart.ComputeRange(
                new[] { -5f, float.NaN, float.PositiveInfinity }, false,
                out min, out max);
            Check(min == 0f && max == 1f,
                "negative, NaN and infinite values sanitise to zero");

            HistoryChart.ComputeRange(new[] { 100f }, false, out min, out max);
            Check(Near(min, 85f) && Near(max, 115f),
                "one point sits mid-plot with 15% air");
            HistoryChart.ComputeRange(new[] { 0.4f }, false, out min, out max);
            Check(Near(min, 0.34f) && Near(max, 0.46f),
                "one reaction point gets proportional air");
            HistoryChart.ComputeRange(new[] { 3000f, 3000f }, false, out min, out max);
            Check(Near(min, 2550f) && Near(max, 3450f),
                "equal values draw level, not a zero range");
            HistoryChart.ComputeRange(new[] { 0.05f, 0.05f }, false, out min, out max);
            Check(Near(min, 0.04f) && Near(max, 0.06f),
                "tiny equal values still get the 0.01 minimum air");

            HistoryChart.ComputeRange(new[] { 100f, 200f }, false, out min, out max);
            Check(Near(min, 88f) && Near(max, 212f), "auto range pads by 12%");
            HistoryChart.ComputeRange(new[] { 0f, 100f }, false, out min, out max);
            Check(min == 0f && Near(max, 112f), "auto range never goes below zero");
            HistoryChart.ComputeRange(
                new[] { -5f, float.NaN, 100f, float.PositiveInfinity }, false,
                out min, out max);
            Check(min == 0f && Near(max, 112f),
                "junk mixed into real data counts as zero, not as a spike");

            HistoryChart.ComputeRange(new[] { 10f, 50f }, true, out min, out max);
            Check(min == 0f && Near(max, 54f),
                "zero baseline keeps 0 with 8% headroom");
            HistoryChart.ComputeRange(new[] { 100f }, true, out min, out max);
            Check(min == 0f && Near(max, 108f),
                "zero baseline wins over the one-level padding");
        }

        private static void ValidateCrosshairCode()
        {
            CrosshairSettings c = CrosshairSettings.Defaults();
            c.ColourHex = "#FF66CC";
            c.ShowDynamicSpread = false;
            c.InnerLength = 7.5f;
            c.InnerOffset = 3f;
            c.OuterEnabled = true;
            c.OuterOpacity = 45f;
            c.OutlineThickness = 2f;
            string code = CrosshairCode.Export(c);
            CrosshairSettings back;
            Check(CrosshairCode.TryImport(code, out back), "own code imports");
            Check(back.ColourHex == "#FF66CC" && !back.ShowDynamicSpread &&
                  Mathf.Abs(back.InnerLength - 7.5f) < 0.001f &&
                  back.OuterEnabled && back.OuterOpacity == 45f &&
                  back.OutlineThickness == 2f && back.DotSize == c.DotSize,
                "crosshair code round-trip keeps every kind of field");
            Check(CrosshairCode.Export(back) == code, "export is stable");
            Check(!CrosshairCode.TryImport("", out back) &&
                  !CrosshairCode.TryImport("FPSX1;FF66CC;1", out back) &&
                  !CrosshairCode.TryImport(code.Replace("FPSX1", "OTHER"), out back) &&
                  !CrosshairCode.TryImport(code.Replace(";7.5;", ";abc;"), out back) &&
                  !CrosshairCode.TryImport(code.Replace("FF66CC", "ZZZZZZ"), out back),
                "junk, short, foreign and non-numeric codes are rejected");
            Check(CrosshairCode.TryImport(code.Replace(";7.5;", ";999;"), out back) &&
                  back.InnerLength == 40f,
                "out-of-range code values clamp instead of breaking the HUD");
        }

        private static void CheckDistinct(Key[] keys, string what)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                Check(!KeyBindings.IsReserved(keys[i]), what + ": no reserved key");
                for (int j = i + 1; j < keys.Length; j++)
                    Check(keys[i] != keys[j], what + ": every action keeps a distinct key");
            }
        }

        private static void ValidateKeyBindings()
        {
            Key[] keys = KeyBindings.Defaults();
            Check(KeyBindings.ActionCount == 27 &&
                  keys.Length == KeyBindings.ActionCount &&
                  KeyBindings.DisplayNames.Length == KeyBindings.ActionCount,
                "27 bindable keyboard actions, each with a label");
            // The first eight keep their stage 1-3 positions and keys, so a
            // save from before the extra actions loads unchanged; the
            // appended ones default to the keys that used to be fixed.
            Check(keys[(int)BindableAction.Forward] == Key.W &&
                  keys[(int)BindableAction.Back] == Key.S &&
                  keys[(int)BindableAction.Left] == Key.A &&
                  keys[(int)BindableAction.Right] == Key.D &&
                  keys[(int)BindableAction.Jump] == Key.Space &&
                  keys[(int)BindableAction.Crouch] == Key.LeftCtrl &&
                  keys[(int)BindableAction.Walk] == Key.LeftShift &&
                  keys[(int)BindableAction.Reload] == Key.R,
                "the original eight defaults are the stage 1-3 keys");
            Check(keys[(int)BindableAction.SlotPrimary] == Key.Digit1 &&
                  keys[(int)BindableAction.SlotSidearm] == Key.Digit2 &&
                  keys[(int)BindableAction.SlotKnife] == Key.Digit3 &&
                  keys[(int)BindableAction.CyclePrimary] == Key.B &&
                  keys[(int)BindableAction.CycleSidearm] == Key.V &&
                  keys[(int)BindableAction.PlaceTarget] == Key.T &&
                  keys[(int)BindableAction.DropWeapon] == Key.G &&
                  keys[(int)BindableAction.RemoveLastTarget] == Key.Backspace &&
                  keys[(int)BindableAction.ClearTargets] == Key.Delete &&
                  keys[(int)BindableAction.DistanceDown] == Key.C &&
                  keys[(int)BindableAction.PreviousWeapon] == Key.Q &&
                  keys[(int)BindableAction.DistanceUp] == Key.E &&
                  keys[(int)BindableAction.SizeDown] == Key.Z &&
                  keys[(int)BindableAction.SizeUp] == Key.X &&
                  keys[(int)BindableAction.SpeedDown] == Key.LeftBracket &&
                  keys[(int)BindableAction.SpeedUp] == Key.RightBracket &&
                  keys[(int)BindableAction.Inspect] == Key.Y,
                "weapon and free-practice defaults are the old fixed keys, inspect on Y");
            CheckDistinct(keys, "defaults");

            // Only Esc, F3, Enter / NumpadEnter / Tab (and the None
            // sentinel) stay reserved. G and friends are actions now.
            Check(KeyBindings.IsReserved(Key.None) &&
                  KeyBindings.IsReserved(Key.Escape) &&
                  KeyBindings.IsReserved(Key.F3) &&
                  KeyBindings.IsReserved(Key.Enter) &&
                  KeyBindings.IsReserved(Key.NumpadEnter) &&
                  KeyBindings.IsReserved(Key.Tab),
                "the reserved keys");
            Check(!KeyBindings.IsReserved(Key.G) &&
                  !KeyBindings.IsReserved(Key.Q) &&
                  !KeyBindings.IsReserved(Key.Digit1) &&
                  !KeyBindings.IsReserved(Key.Backspace) &&
                  !KeyBindings.IsReserved(Key.Delete) &&
                  !KeyBindings.IsReserved(Key.LeftBracket),
                "formerly fixed keys are bindable now");

            Check(KeyBindings.TryBind(keys, (int)BindableAction.Jump, Key.F) &&
                  keys[(int)BindableAction.Jump] == Key.F, "plain rebind");
            Check(KeyBindings.TryBind(keys, (int)BindableAction.Forward, Key.R) &&
                  keys[(int)BindableAction.Forward] == Key.R &&
                  keys[(int)BindableAction.Reload] == Key.W,
                "a collision swaps, nobody loses their key");
            Check(KeyBindings.TryBind(keys, (int)BindableAction.Forward, Key.R) &&
                  keys[(int)BindableAction.Forward] == Key.R,
                "binding an action to its own key changes nothing");
            CheckDistinct(keys, "after swaps");

            // G is drop-weapon in a match (place-target moved to T),
            // not a reserved key: taking it swaps.
            Key[] g = KeyBindings.Defaults();
            Check(KeyBindings.TryBind(g, (int)BindableAction.Crouch, Key.G) &&
                  g[(int)BindableAction.Crouch] == Key.G &&
                  g[(int)BindableAction.DropWeapon] == Key.LeftCtrl,
                "G rebinds by swapping with drop-weapon");
            CheckDistinct(g, "after taking G");
            // Free practice swaps with movement under the same one rule.
            Check(KeyBindings.TryBind(g, (int)BindableAction.SpeedUp, Key.W) &&
                  g[(int)BindableAction.SpeedUp] == Key.W &&
                  g[(int)BindableAction.Forward] == Key.RightBracket,
                "free-practice and movement swap like anything else");
            CheckDistinct(g, "after a free-practice swap");

            Key[] reserved = { Key.None, Key.Escape, Key.F3, Key.Enter,
                Key.NumpadEnter, Key.Tab };
            foreach (Key key in reserved)
            {
                Key[] attempt = KeyBindings.Defaults();
                Check(!KeyBindings.TryBind(attempt, (int)BindableAction.Crouch, key),
                    "reserved key refused: " + key);
                CheckDistinct(attempt, "after a refused reserved key");
                Check(attempt[(int)BindableAction.Crouch] == Key.LeftCtrl,
                    "a refused reserved key changes nothing");
            }
            Key before = keys[(int)BindableAction.Crouch];
            Check(!KeyBindings.TryBind(keys, -1, Key.F) &&
                  !KeyBindings.TryBind(keys, KeyBindings.ActionCount, Key.F) &&
                  !KeyBindings.TryBind(keys, 99, Key.F) &&
                  !KeyBindings.TryBind(null, 0, Key.F) &&
                  keys[(int)BindableAction.Crouch] == before,
                "bad indexes and no array change nothing");
            Check(KeyBindings.Display(Key.Space) == "空格" &&
                  KeyBindings.Display(Key.Digit1) == "1" &&
                  KeyBindings.Display(Key.LeftBracket) == "[",
                "key display names");
        }

        private static void ValidateMouseBindings()
        {
            BindableMouseButton[] buttons = MouseBindings.Defaults();
            Check(MouseBindings.ActionCount == 2 &&
                  MouseBindings.ButtonCount == 5 &&
                  buttons.Length == MouseBindings.ActionCount &&
                  MouseBindings.DisplayNames.Length == MouseBindings.ActionCount &&
                  buttons[(int)MouseAction.Fire] == BindableMouseButton.Left &&
                  buttons[(int)MouseAction.Aim] == BindableMouseButton.Right,
                "fire left, aim right by default");
            Check(MouseBindings.TryBind(buttons, (int)MouseAction.Fire,
                      BindableMouseButton.Middle) &&
                  buttons[(int)MouseAction.Fire] == BindableMouseButton.Middle &&
                  buttons[(int)MouseAction.Aim] == BindableMouseButton.Right,
                "plain mouse rebind");

            buttons = MouseBindings.Defaults();
            Check(MouseBindings.TryBind(buttons, (int)MouseAction.Fire,
                      BindableMouseButton.Right) &&
                  buttons[(int)MouseAction.Fire] == BindableMouseButton.Right &&
                  buttons[(int)MouseAction.Aim] == BindableMouseButton.Left,
                "taking the other action's button swaps fire and aim");
            // No binding, from any starting pair the defaults can reach in
            // one step, ever leaves fire and aim on one button.
            for (int i = 0; i < MouseBindings.ButtonCount; i++)
            {
                BindableMouseButton[] fire = MouseBindings.Defaults();
                Check(MouseBindings.TryBind(fire, (int)MouseAction.Fire,
                          (BindableMouseButton)i) &&
                      fire[0] != fire[1],
                    "fire and aim can never share a button");
                BindableMouseButton[] aim = MouseBindings.Defaults();
                Check(MouseBindings.TryBind(aim, (int)MouseAction.Aim,
                          (BindableMouseButton)i) &&
                      aim[0] != aim[1],
                    "aim and fire can never share a button");
            }
            buttons = MouseBindings.Defaults();
            Check(!MouseBindings.TryBind(buttons, (int)MouseAction.Fire,
                      (BindableMouseButton)MouseBindings.ButtonCount) &&
                  !MouseBindings.TryBind(buttons, (int)MouseAction.Fire,
                      (BindableMouseButton)(-1)) &&
                  !MouseBindings.TryBind(buttons, -1, BindableMouseButton.Middle) &&
                  !MouseBindings.TryBind(buttons, MouseBindings.ActionCount,
                      BindableMouseButton.Middle) &&
                  !MouseBindings.TryBind(null, 0, BindableMouseButton.Middle) &&
                  buttons[(int)MouseAction.Fire] == BindableMouseButton.Left &&
                  buttons[(int)MouseAction.Aim] == BindableMouseButton.Right,
                "out-of-range buttons and bad indexes change nothing");
        }

        private static void ValidateAudio()
        {
            Check(SpatialAudio.BotShotMinDistance > 0f &&
                  SpatialAudio.BotShotMinDistance < SpatialAudio.BotShotMaxDistance &&
                  SpatialAudio.ImpactMinDistance > 0f &&
                  SpatialAudio.ImpactMinDistance < SpatialAudio.ImpactMaxDistance &&
                  SpatialAudio.BotShotVolume > 0f &&
                  SpatialAudio.BotShotVolume <= 1f &&
                  SpatialAudio.ImpactVolume > 0f &&
                  SpatialAudio.ImpactVolume < SpatialAudio.BotShotVolume,
                "spatial distances and volumes are sane, impacts under gunfire");
            float botMin = SpatialAudio.BotShotMinDistance;
            float botMax = SpatialAudio.BotShotMaxDistance;
            // Unity's logarithmic rolloff as spelled out: flat 1 inside the
            // minimum, min/distance between, and floored at min/max past
            // the maximum rather than dropping to silence.
            Check(SpatialAudio.LogarithmicGain(0f, botMin, botMax) == 1f &&
                  SpatialAudio.LogarithmicGain(botMin, botMin, botMax) == 1f &&
                  Near(SpatialAudio.LogarithmicGain(16f, botMin, botMax), 0.5f) &&
                  Near(SpatialAudio.LogarithmicGain(botMax, botMin, botMax), 0.1f) &&
                  Near(SpatialAudio.LogarithmicGain(200f, botMin, botMax), 0.1f),
                "logarithmic gain: flat inside, min/distance, floored past max");
            Check(SpatialAudio.LogarithmicGain(29f, botMin, botMax) > 0.25f,
                "a bot is still plainly audible across the duel spawns");
            Check(Near(SpatialAudio.LogarithmicGain(6f,
                      SpatialAudio.ImpactMinDistance,
                      SpatialAudio.ImpactMaxDistance), 0.5f),
                "impact gain follows its own distances");
            float[] distances = { 0f, 4f, 8f, 16f, 29f, 50f, 80f, 200f };
            for (int i = 1; i < distances.Length; i++)
                Check(SpatialAudio.LogarithmicGain(distances[i], botMin, botMax) <=
                      SpatialAudio.LogarithmicGain(distances[i - 1], botMin, botMax),
                    "gain never rises with distance");

            // Running on the ground is the only stance that makes noise.
            Check(FootstepLogic.PlayerAudible(true, false, false) &&
                  !FootstepLogic.PlayerAudible(true, false, true) &&
                  !FootstepLogic.PlayerAudible(true, true, false) &&
                  !FootstepLogic.PlayerAudible(true, true, true) &&
                  !FootstepLogic.PlayerAudible(false, false, false),
                "walk, crouch and air are silent, running is not");

            float stride = FootstepLogic.PlayerStrideMetres;
            Check(stride > 0f && FootstepLogic.TeleportMetres > 0f &&
                  FootstepLogic.TeleportMetres < stride,
                "stride and teleport distances are sane");
            float accumulated = 0f;
            Check(!FootstepLogic.Advance(ref accumulated, 1f, true, stride) &&
                  !FootstepLogic.Advance(ref accumulated, 1f, true, stride) &&
                  FootstepLogic.Advance(ref accumulated, 0.3f, true, stride) &&
                  Near(accumulated, 0.1f),
                "a step fires at the stride and keeps the remainder's phase");
            // Inaudible movement banks nothing; it primes half a stride, so
            // the first running step is neither instant nor a stride late.
            accumulated = 2f;
            Check(!FootstepLogic.Advance(ref accumulated, 0.5f, false, stride) &&
                  Near(accumulated, stride * 0.5f) &&
                  !FootstepLogic.Advance(ref accumulated, 1f, true, stride) &&
                  FootstepLogic.Advance(ref accumulated, 0.2f, true, stride),
                "silent movement clears to half a stride instead of banking");
            // A spawn teleport must not land as a footstep in the new place.
            accumulated = 2f;
            Check(!FootstepLogic.Advance(ref accumulated, 5f, true, stride) &&
                  Near(accumulated, stride * 0.5f),
                "a teleport makes no footstep");
            accumulated = 0.7f;
            Check(!FootstepLogic.Advance(ref accumulated, 0f, true, stride) &&
                  !FootstepLogic.Advance(ref accumulated, -1f, true, stride) &&
                  !FootstepLogic.Advance(ref accumulated, 0.5f, true, 0f) &&
                  Near(accumulated, 0.7f),
                "standing still and a zero stride step nowhere");
            accumulated = 10f;
            Check(FootstepLogic.Advance(ref accumulated, 0.1f, true, stride) &&
                  Near(accumulated, stride * 0.5f),
                "one step per tick at most, however much was banked");
        }

        private static void ValidateGraphics()
        {
            GraphicsTier low = GraphicsTiers.For(GraphicsTiers.Low);
            GraphicsTier medium = GraphicsTiers.For(GraphicsTiers.Medium);
            GraphicsTier high = GraphicsTiers.For(GraphicsTiers.High);
            Check(GraphicsTiers.Default == GraphicsTiers.Medium &&
                  GraphicsTiers.Clamp(-5) == GraphicsTiers.Low &&
                  GraphicsTiers.Clamp(99) == GraphicsTiers.High &&
                  GraphicsTiers.For(-5).MsaaSamples == low.MsaaSamples &&
                  GraphicsTiers.For(99).MsaaSamples == high.MsaaSamples,
                "medium is the default and junk tiers clamp");
            Check(low.MsaaSamples == 1 && Near(low.RenderScale, 0.85f) &&
                  low.ShadowDistance == 30f && low.SmaaQuality == -1 &&
                  low.BloomIntensity == 0f && !low.PostProcessing,
                "low is the escape hatch: no MSAA, no post-processing at all");
            Check(medium.MsaaSamples == 4 && medium.RenderScale == 1f &&
                  medium.ShadowDistance == 50f && medium.SmaaQuality == 1 &&
                  Near(medium.BloomIntensity, 0.28f) && medium.PostProcessing,
                "medium is the shipped picture plus SMAA and light bloom");
            Check(high.MsaaSamples == 8 && high.RenderScale == 1f &&
                  high.ShadowDistance == 80f && high.SmaaQuality == 2 &&
                  Near(high.BloomIntensity, 0.35f) && high.PostProcessing,
                "high tier");
            Check(low.MsaaSamples < medium.MsaaSamples &&
                  medium.MsaaSamples < high.MsaaSamples &&
                  low.RenderScale <= medium.RenderScale &&
                  medium.RenderScale <= high.RenderScale &&
                  low.ShadowDistance < medium.ShadowDistance &&
                  medium.ShadowDistance < high.ShadowDistance &&
                  low.SmaaQuality < medium.SmaaQuality &&
                  medium.SmaaQuality < high.SmaaQuality &&
                  low.BloomIntensity < medium.BloomIntensity &&
                  medium.BloomIntensity < high.BloomIntensity &&
                  low.BloomScatter <= medium.BloomScatter &&
                  medium.BloomScatter <= high.BloomScatter,
                "the tiers only ever go up");
            foreach (GraphicsTier tier in new[] { low, medium, high })
                Check(tier.RenderScale > 0f && tier.RenderScale <= 1f &&
                      tier.BloomThreshold == 1f &&
                      tier.BloomScatter > 0f && tier.BloomScatter <= 1f &&
                      tier.SmaaQuality <= 2,
                    "nothing supersamples and bloom stays above the arenas");
            // The outline the tiers sit beside: a rim in metres, the same
            // on a leg as on a torso, and a ratio for scaled spheres.
            Vector3 shell = EnemyHighlight.ShellSize(new Vector3(0.5f, 1f, 0.3f));
            Check(Near(shell.x, 0.55f) && Near(shell.y, 1.05f) &&
                  Near(shell.z, 0.35f) &&
                  EnemyHighlight.SphereOutlineScale > 1f &&
                  EnemyHighlight.SphereOutlineScale < 1.2f,
                "enemy outline shells stand a couple of centimetres proud");
        }

        private static void CheckUnique(string[] names, string what)
        {
            for (int i = 0; i < names.Length; i++)
            {
                Check(!string.IsNullOrEmpty(names[i]), what + ": no empty name");
                for (int j = i + 1; j < names.Length; j++)
                    Check(names[i] != names[j], what + ": names are unique");
            }
        }

        private static void ValidateViewmodels()
        {
            // The 2026-12-16 Blender contract, pure data only: validation
            // runs before the scene is built and the FBX may not exist yet
            // (the builder then fails Setup naming the missing files, it
            // never draws a stand-in). Imported triangles, sockets and
            // bones are measured by ViewmodelBuilder at setup once the
            // export exists. The old procedural part lists are a dead
            // regression reference and are deliberately not asserted here.
            WeaponPresentationData[] w = ViewmodelConfig.CreateDefaults();
            Check(w.Length == 6, "six viewmodel presentations");
            for (int i = 0; i < w.Length; i++)
            {
                Check(w[i].Id == ViewmodelConfig.WeaponIds[i],
                    "catalogue order at " + i);
                CheckUnique(OriginalWeaponModels.MovableParts[i],
                    w[i].Id + " movable parts");
                Check(ViewmodelMeshData.InBudget(w[i].Id,
                          OriginalWeaponModels.ScriptTriangles[i]) &&
                      ViewmodelMeshData.InBudget(w[i].Id + "_TP",
                          OriginalWeaponModels.ThirdPersonScriptTriangles[i]) &&
                      OriginalWeaponModels.ScriptMaterials[i] ==
                          (i == 5 ? 1 : 2),
                    w[i].Id + " script triangles and materials in budget");
                for (int n = 0; n < ViewmodelConfig.SocketNames.Length; n++)
                {
                    ViewmodelSocketData socket;
                    Check(w[i].TryGetSocket(ViewmodelConfig.SocketNames[n],
                              out socket),
                        w[i].Id + " socket " + ViewmodelConfig.SocketNames[n]);
                }
                Check(w[i].RightPose.JointEulers.Length == 15 &&
                      w[i].LeftPose.JointEulers.Length == 15,
                    w[i].Id + " fifteen finger joints a hand");
            }
            Check(ViewmodelMeshData.InBudget("GloveArms",
                      OriginalWeaponModels.ArmsScriptTriangles) &&
                  OriginalWeaponModels.ArmsScriptMaterials == 1 &&
                  GloveArmRig.AllBoneNames().Length == 37 &&
                  GloveArmRig.UpperArmLength == 0.32f &&
                  GloveArmRig.ForearmLength == 0.30f,
                "glove arms in budget, 37 bones, fixed bone lengths");
            CheckUnique(GloveArmRig.AllBoneNames(), "arm bones");
            // Restored procedural first person: exact part density, full
            // gloves (no skin part anywhere), movable names real parts.
            string[][] partLists = { ViewmodelBuilder.VandalParts,
                ViewmodelBuilder.PhantomParts, ViewmodelBuilder.OperatorParts,
                ViewmodelBuilder.GhostParts, ViewmodelBuilder.SheriffParts,
                ViewmodelBuilder.KnifeParts };
            int[] partCounts = { 43, 40, 45, 34, 37, 21 };
            for (int i = 0; i < 6; i++)
            {
                Check(partLists[i].Length == partCounts[i],
                    w[i].Id + " procedural part count");
                CheckUnique(partLists[i], w[i].Id + " parts");
                foreach (string part in partLists[i])
                    Check(!part.Contains("Skin"), w[i].Id + " no skin part");
                foreach (string movable in OriginalWeaponModels.MovableParts[i])
                    Check(System.Array.IndexOf(partLists[i], movable) >= 0,
                        w[i].Id + " movable is a real part: " + movable);
            }
            for (int n = 0; n < ViewmodelConfig.KnifeSocketNames.Length; n++)
            {
                ViewmodelSocketData socket;
                Check(w[5].TryGetSocket(ViewmodelConfig.KnifeSocketNames[n],
                          out socket),
                    "knife socket " + ViewmodelConfig.KnifeSocketNames[n]);
            }

            // ADS authority is AdsPosition. Rifles centred and low under
            // the HUD shapes (projected in the reticle checks below);
            // scope and pistol sight lines - the ADSPoint heights - are
            // exactly -AdsPosition.y. Nothing aligns a rifle by ADSPoint.
            Check(w[0].AdsPosition.x == 0f && w[1].AdsPosition.x == 0f &&
                  w[0].AdsPosition.y == -0.178f && w[1].AdsPosition.y == -0.172f,
                "rifles centred and well down at ADS");
            for (int i = 2; i <= 4; i++)
            {
                ViewmodelSocketData point, muzzle;
                Check(w[i].TryGetSocket("ADSPoint", out point) &&
                      w[i].TryGetSocket("Muzzle", out muzzle) &&
                      w[i].AdsPosition.x == 0f &&
                      Mathf.Abs(point.Position.y + w[i].AdsPosition.y) < 0.0001f &&
                      muzzle.Position.z > 0.3f,
                    w[i].Id + " sight line is -ADS.y, muzzle +Z");
            }

            // The five-round magazine stays a stub in the new model data
            // and its reload cannot stretch it.
            Check(OriginalWeaponModels.OperatorMagazineTopY -
                      OriginalWeaponModels.OperatorMagazineBottomY < 0.075f &&
                  OriginalWeaponModels.OperatorMagazineBottomY -
                      OriginalWeaponModels.OperatorGripBottomY > 0.055f &&
                  OperatorReloadLogic.MagazineTravel <= 0.075f,
                "Operator short magazine");
            OperatorReloadLogic.Pose reloadStart = OperatorReloadLogic.At(0f);
            OperatorReloadLogic.Pose reloadOut = OperatorReloadLogic.At(0.30f);
            OperatorReloadLogic.Pose reloadSwap = OperatorReloadLogic.At(0.45f);
            OperatorReloadLogic.Pose reloadBolt = OperatorReloadLogic.At(0.82f);
            OperatorReloadLogic.Pose reloadEnd = OperatorReloadLogic.At(1f);
            Check(reloadStart.Position == Vector3.zero &&
                  reloadStart.Magazine == Vector3.zero &&
                  reloadStart.MagazineVisible && reloadStart.Bolt == 0f &&
                  Mathf.Abs(reloadOut.Magazine.y +
                      OperatorReloadLogic.MagazineTravel) < 0.001f &&
                  reloadOut.MagazineVisible && reloadOut.Euler.y < -10f &&
                  reloadOut.Position.z > 0.05f &&
                  !reloadSwap.MagazineVisible &&
                  reloadBolt.Magazine == Vector3.zero &&
                  reloadBolt.MagazineVisible && reloadBolt.Bolt > 0.9f &&
                  reloadEnd.Position == Vector3.zero &&
                  reloadEnd.Euler == Vector3.zero &&
                  reloadEnd.Magazine == Vector3.zero &&
                  reloadEnd.MagazineVisible && reloadEnd.Bolt == 0f &&
                  OperatorReloadLogic.At(float.NaN).MagazineVisible,
                "Operator reload: present, stub out, swap, bolt, rest");

            // The claw: tip ahead of the ring, one material, in budget.
            // Profile shape is judged on the script data by
            // Tools/viewmodel_cloud_check.py and on screen by the capture
            // matrix; no dead C# stations are asserted any more.
            ViewmodelSocketData tip, ring, handle;
            Check(w[5].TryGetSocket("Blade_Tip", out tip) &&
                  w[5].TryGetSocket("Ring", out ring) &&
                  w[5].TryGetSocket("Handle", out handle) &&
                  tip.Position.z > handle.Position.z + 0.12f &&
                  ring.Position == Vector3.zero &&
                  OriginalWeaponModels.ScriptMaterials[5] == 1,
                "claw tip ahead of its ring, one material");
        }

        /// <summary>The Vandal's HUD frame and the pose under it. The
        /// shape is walked as the array the graphic and the capture
        /// both draw, the fade as the function the HUD calls, and the
        /// gun's tops through the overlay lens the camera actually
        /// gets - so a frame that drifted off centre, closed a
        /// cardinal, lit for another weapon or let the rifle back up
        /// into it fails the setup, not a screenshot.</summary>
        private static void ValidateVandalReticle()
        {
            // One weapon, one aim mode, out of every combination there
            // is: the Phantom in particular can never wear it.
            foreach (WeaponSound sound in new[]
                     {
                         WeaponSound.Rifle, WeaponSound.SuppressedRifle,
                         WeaponSound.Revolver, WeaponSound.SuppressedPistol,
                         WeaponSound.Sniper, WeaponSound.Knife
                     })
                foreach (WeaponAimMode mode in new[]
                         {
                             WeaponAimMode.None, WeaponAimMode.Ads,
                             WeaponAimMode.Scope
                         })
                    Check(VandalAdsReticleLogic.AppliesTo(sound, mode) ==
                          (sound == WeaponSound.Rifle &&
                           mode == WeaponAimMode.Ads),
                        "the frame is the unsuppressed rifle in ADS only");

            // Nothing for the first of the travel, full before the gun
            // settles, the same curve back out, junk showing nothing.
            Check(VandalAdsReticleLogic.AlphaAt(0f) == 0f &&
                  VandalAdsReticleLogic.AlphaAt(VandalAdsReticleLogic.FadeStart) == 0f &&
                  Near(VandalAdsReticleLogic.AlphaAt(0.775f), 0.5f) &&
                  VandalAdsReticleLogic.AlphaAt(VandalAdsReticleLogic.FadeFull) == 1f &&
                  VandalAdsReticleLogic.AlphaAt(1f) == 1f &&
                  VandalAdsReticleLogic.AlphaAt(float.NaN) == 0f &&
                  VandalAdsReticleLogic.FadeStart > 0.5f &&
                  VandalAdsReticleLogic.FadeFull < 1f,
                "frame fades in late on the aim blend and out the same way");
            float previous = 0f;
            for (int i = 0; i <= 20; i++)
            {
                float alpha = VandalAdsReticleLogic.AlphaAt(i / 20f);
                Check(alpha >= previous && alpha >= 0f && alpha <= 1f,
                    "frame fade only ever rises with the blend");
                previous = alpha;
            }

            VandalAdsReticleLogic.Segment[] segments =
                VandalAdsReticleLogic.Segments;
            Check(segments.Length == 12,
                "four quadrants of top run, cut corner and side tick");
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float centreDistance = float.MaxValue;
            foreach (VandalAdsReticleLogic.Segment segment in segments)
            {
                foreach (Vector2 point in new[] { segment.A, segment.B })
                {
                    minX = Mathf.Min(minX, point.x);
                    maxX = Mathf.Max(maxX, point.x);
                    minY = Mathf.Min(minY, point.y);
                    maxY = Mathf.Max(maxY, point.y);
                }
                centreDistance = Mathf.Min(centreDistance,
                    VandalAdsReticleLogic.DistanceToSegment(Vector2.zero, segment));
                // A run that crossed a cardinal would close that gap,
                // and a run with no mirror would be a lopsided frame.
                Check(segment.A.x * segment.B.x > 0f &&
                      segment.A.y * segment.B.y > 0f,
                    "no run crosses a cardinal: four openings");
                Check(HasSegment(segments, -segment.A.x, segment.A.y,
                          -segment.B.x, segment.B.y) &&
                      HasSegment(segments, segment.A.x, -segment.A.y,
                          segment.B.x, -segment.B.y),
                    "every run is mirrored left-right and top-bottom");
            }
            // Bounds centred to the unit are bounds centred to the
            // pixel at any size: 640,360 in the capture, no rounding
            // to argue about. Wide, not round, and the middle empty
            // enough for any crosshair the player can set near it.
            Check(minX == -VandalAdsReticleLogic.HalfWidth &&
                  maxX == VandalAdsReticleLogic.HalfWidth &&
                  minY == -VandalAdsReticleLogic.HalfHeight &&
                  maxY == VandalAdsReticleLogic.HalfHeight &&
                  minX + maxX == 0f && minY + maxY == 0f &&
                  VandalAdsReticleLogic.HalfWidth >
                      VandalAdsReticleLogic.HalfHeight &&
                  centreDistance >= VandalAdsReticleLogic.HalfHeight - 0.001f &&
                  VandalAdsReticleLogic.CardinalGapX > 0f &&
                  VandalAdsReticleLogic.CardinalGapY > 0f &&
                  VandalAdsReticleLogic.CoreWidth <
                      VandalAdsReticleLogic.GlowWidth,
                "frame centred, wide, thin, centre left to the crosshair");

            // The gun under it, at rest through the real overlay lens.
            // The front ring is the highest thing and still clear
            // below the frame's lower runs, but not dropped out of the
            // picture either; wings and housing lower again; the
            // buttpad a sliver at the bottom edge, never the old oval
            // in the lower middle. Sway, bob and kick ride on top in
            // play, scaled down while aiming, as they always have.
            float frameBottom = 0.5f + VandalAdsReticleLogic.HalfHeight /
                VandalAdsReticleLogic.ReferenceHeight;
            // New grip-based model: configured ADS position and the
            // model-data guard tops (rear, front, wings, butt).
            Vector3 vandalAds = ViewmodelConfig.CreateDefaults()[0].AdsPosition;
            Vector2[] vt = OriginalWeaponModels.VandalAdsTops;
            float front = ViewmodelBuilder.AdsScreenDown(vandalAds, vt[1].x, vt[1].y);
            float wings = ViewmodelBuilder.AdsScreenDown(vandalAds, vt[2].x, vt[2].y);
            float rear = ViewmodelBuilder.AdsScreenDown(vandalAds, vt[0].x, vt[0].y);
            float butt = ViewmodelBuilder.AdsScreenDown(vandalAds, vt[3].x, vt[3].y);
            Check(front > frameBottom + 0.015f && front < 0.62f &&
                  wings > front && rear > wings &&
                  butt > 0.92f && butt < 1f,
                "Vandal down under its frame, buttpad at the bottom edge");
        }

        /// <summary>The Phantom's arch and the pose under it, walked
        /// as the arrays the graphic and the capture both draw: one
        /// weapon only and never with the gold frame, the centre star
        /// on the exact centre, a horseshoe rather than a circle,
        /// the bottom open, the stem gapped under the centre, and
        /// every top on the gun projected clear below it.</summary>
        private static void ValidatePhantomReticle()
        {
            foreach (WeaponSound sound in new[]
                     {
                         WeaponSound.Rifle, WeaponSound.SuppressedRifle,
                         WeaponSound.Revolver, WeaponSound.SuppressedPistol,
                         WeaponSound.Sniper, WeaponSound.Knife
                     })
                foreach (WeaponAimMode mode in new[]
                         {
                             WeaponAimMode.None, WeaponAimMode.Ads,
                             WeaponAimMode.Scope
                         })
                {
                    Check(PhantomAdsReticleLogic.AppliesTo(sound, mode) ==
                          (sound == WeaponSound.SuppressedRifle &&
                           mode == WeaponAimMode.Ads),
                        "the arch is the suppressed rifle in ADS only");
                    Check(!(PhantomAdsReticleLogic.AppliesTo(sound, mode) &&
                            VandalAdsReticleLogic.AppliesTo(sound, mode)),
                        "arch and gold frame can never both apply");
                }

            Check(PhantomAdsReticleLogic.AlphaAt(0f) == 0f &&
                  PhantomAdsReticleLogic.AlphaAt(PhantomAdsReticleLogic.FadeStart) == 0f &&
                  Near(PhantomAdsReticleLogic.AlphaAt(0.775f), 0.5f) &&
                  PhantomAdsReticleLogic.AlphaAt(PhantomAdsReticleLogic.FadeFull) == 1f &&
                  PhantomAdsReticleLogic.AlphaAt(float.NaN) == 0f &&
                  PhantomAdsReticleLogic.FadeStart ==
                      VandalAdsReticleLogic.FadeStart &&
                  PhantomAdsReticleLogic.FadeFull ==
                      VandalAdsReticleLogic.FadeFull,
                "arch fades late on the same aim blend, junk shows nothing");

            VandalAdsReticleLogic.Segment[] segments =
                PhantomAdsReticleLogic.Segments;
            Check(segments.Length == PhantomAdsReticleLogic.ArcSegments + 1,
                "the arch's runs and one stem");
            VandalAdsReticleLogic.Segment stem = segments[segments.Length - 1];
            Check(stem.A.x == 0f && stem.B.x == 0f &&
                  stem.A.y == PhantomAdsReticleLogic.StemGapY &&
                  stem.B.y == PhantomAdsReticleLogic.StemBottomY &&
                  stem.A.y < -8f && stem.B.y < stem.A.y &&
                  Near(VandalAdsReticleLogic.DistanceToSegment(
                      Vector2.zero, stem), -stem.A.y),
                "stem on the centreline, gapped under the centre star");

            // The arch itself: crown on the centreline at CrownY, ends
            // level and opposite, nothing below the ends (the bottom
            // is open, not dipped), every point mirrored, and the
            // horseshoe in the numbers - shoulders lifted over an
            // ellipse's, ends drawn in under one.
            Vector2 crown = PhantomAdsReticleLogic.ArcPoint(90f);
            Vector2 endRight = PhantomAdsReticleLogic.ArcPoint(
                -PhantomAdsReticleLogic.EndAngleDegrees);
            Vector2 endLeft = PhantomAdsReticleLogic.ArcPoint(
                180f + PhantomAdsReticleLogic.EndAngleDegrees);
            float minArcY = float.MaxValue;
            List<Vector2> points = new List<Vector2>();
            for (int i = 0; i < segments.Length - 1; i++)
            {
                points.Add(segments[i].A);
                points.Add(segments[i].B);
                minArcY = Mathf.Min(minArcY,
                    Mathf.Min(segments[i].A.y, segments[i].B.y));
            }
            foreach (Vector2 point in points)
            {
                bool mirrored = false;
                foreach (Vector2 other in points)
                    if (Near(other.x, -point.x) && Near(other.y, point.y))
                        mirrored = true;
                Check(mirrored, "every arch point is mirrored left-right");
                Check(Mathf.Abs(point.x) <=
                          PhantomAdsReticleLogic.HalfWidth + 0.01f &&
                      point.y <= PhantomAdsReticleLogic.CrownY + 0.01f,
                    "arch inside its height-defined bounds");
            }
            Check(Near(crown.x, 0f) &&
                  Near(crown.y, PhantomAdsReticleLogic.CrownY) &&
                  Near(endRight.x, -endLeft.x) && Near(endRight.y, endLeft.y) &&
                  endRight.y < 0f && Near(minArcY, endRight.y) &&
                  PhantomAdsReticleLogic.ArcPoint(60f).y >
                      PhantomAdsReticleLogic.CrownY * Mathf.Sin(60f * Mathf.Deg2Rad) + 1f &&
                  endRight.x < PhantomAdsReticleLogic.HalfWidth *
                      Mathf.Cos(PhantomAdsReticleLogic.EndAngleDegrees *
                                Mathf.Deg2Rad) - 2f &&
                  PhantomAdsReticleLogic.CoreWidth <
                      PhantomAdsReticleLogic.GlowWidth,
                "horseshoe: flat crown, drawn-in sides, open bottom");

            PhantomAdsReticleLogic.Star[] stars = PhantomAdsReticleLogic.Stars;
            Check(stars.Length == 4 &&
                  stars[3].Centre == Vector2.zero &&
                  Near(stars[0].Centre.x, 0f) &&
                  Near(stars[0].Centre.y, PhantomAdsReticleLogic.CrownY) &&
                  Near(stars[1].Centre.x, -stars[2].Centre.x) &&
                  Near(stars[1].Centre.y, stars[2].Centre.y) &&
                  stars[1].Radius >= stars[0].Radius &&
                  stars[2].Radius >= stars[0].Radius &&
                  stars[3].Radius < -PhantomAdsReticleLogic.StemGapY,
                "centre star on the exact centre, ends no smaller than crown");

            // The gun under it at rest: ears highest and still below
            // the stem's end by a margin, a clear tenth of the height
            // under the centre, front nub, wings and saddle lower
            // again, butt off the bottom. Sway, bob and kick ride on
            // top in play, scaled down while aiming, as always.
            float stemBottom = 0.5f - PhantomAdsReticleLogic.StemBottomY /
                PhantomAdsReticleLogic.ReferenceHeight;
            // New grip-based model tops: charm, wings, front, saddle, butt.
            Vector3 phantomAds = ViewmodelConfig.CreateDefaults()[1].AdsPosition;
            Vector2[] pt = OriginalWeaponModels.PhantomAdsTops;
            float ears = ViewmodelBuilder.AdsScreenDown(phantomAds, pt[0].x, pt[0].y);
            float front = ViewmodelBuilder.AdsScreenDown(phantomAds, pt[2].x, pt[2].y);
            float wings = ViewmodelBuilder.AdsScreenDown(phantomAds, pt[1].x, pt[1].y);
            float rear = ViewmodelBuilder.AdsScreenDown(phantomAds, pt[3].x, pt[3].y);
            float butt = ViewmodelBuilder.AdsScreenDown(phantomAds, pt[4].x, pt[4].y);
            float archShare = (PhantomAdsReticleLogic.CrownY -
                endRight.y) / PhantomAdsReticleLogic.ReferenceHeight;
            Check(archShare > 0.18f && archShare < 0.22f,
                "arch a fifth of the screen's height, not a small ring");
            Check(ears > stemBottom + 0.004f && ears > 0.59f &&
                  ears < front && front < wings && wings < rear &&
                  butt > 1f,
                "Phantom down under its arch, butt off the bottom");
        }

        private static bool HasSegment(VandalAdsReticleLogic.Segment[] segments,
            float ax, float ay, float bx, float by)
        {
            foreach (VandalAdsReticleLogic.Segment segment in segments)
                if (Near(segment.A.x, ax) && Near(segment.A.y, ay) &&
                    Near(segment.B.x, bx) && Near(segment.B.y, by))
                    return true;
            return false;
        }

        private static void ValidateScenery()
        {
            // The colliders, to the centimetre: nicer people must not move
            // a headshot. Feet at the origin, 2.00 m to the head's top.
            Check(HumanoidHitboxes.LegSize == new Vector3(0.18f, 0.9f, 0.24f) &&
                  HumanoidHitboxes.LegLPosition == new Vector3(-0.13f, 0.45f, 0f) &&
                  HumanoidHitboxes.LegRPosition == new Vector3(0.13f, 0.45f, 0f),
                "leg hitboxes unchanged");
            Check(HumanoidHitboxes.TorsoSize == new Vector3(0.56f, 0.72f, 0.3f) &&
                  HumanoidHitboxes.TorsoPosition == new Vector3(0f, 1.26f, 0f),
                "torso hitbox unchanged");
            Check(HumanoidHitboxes.HeadSize == new Vector3(0.34f, 0.36f, 0.34f) &&
                  HumanoidHitboxes.HeadPosition == new Vector3(0f, 1.82f, 0f) &&
                  Near(HumanoidHitboxes.HeadPosition.y +
                       HumanoidHitboxes.HeadSize.y * 0.5f, 2.0f),
                "authored head unchanged, ActorScale puts top on capsule");
            Check(Near(HumanoidHitboxes.ActorScale(1.8f), 0.90f) &&
                  Near(HumanoidHitboxes.ActorScale(1.3f), 0.65f),
                "actor scale 0.90 standing / 0.65 crouched");
            Check(HumanoidHitboxes.BotMuzzle == new Vector3(0.14f, 1.45f, 0.94f),
                "bot muzzle unchanged");
            Check(Near(HumanoidHitboxes.LegLPosition.y -
                       HumanoidHitboxes.LegSize.y * 0.5f, 0f) &&
                  HumanoidHitboxes.TorsoPosition.y - HumanoidHitboxes.TorsoSize.y * 0.5f <=
                      HumanoidHitboxes.LegLPosition.y + HumanoidHitboxes.LegSize.y * 0.5f + 0.001f,
                "legs reach the ground and meet the torso");

            // Arms: capsules on the modelled joints, body zone in
            // ArenaFactory.HitCapsule (the cloud check guards that one
            // Configure call, since the zone is not a static here). What
            // is static is locked: joints, sleeve radii, and no capsule
            // reaching the head sphere, so an arm can never steal a
            // headshot.
            Check(HumanoidHitboxes.DummyShoulder == new Vector3(0.26f, 1.54f, 0f) &&
                  HumanoidHitboxes.DummyElbow == new Vector3(0.325f, 1.26f, 0.01f) &&
                  HumanoidHitboxes.DummyWrist == new Vector3(0.305f, 1.00f, 0.045f) &&
                  HumanoidHitboxes.BotShoulderR == new Vector3(0.26f, 1.54f, 0f) &&
                  HumanoidHitboxes.BotElbowR == new Vector3(0.36f, 1.30f, 0.06f) &&
                  HumanoidHitboxes.BotWristR == new Vector3(0.175f, 1.33f, 0.24f) &&
                  HumanoidHitboxes.BotShoulderL == new Vector3(-0.26f, 1.54f, 0f) &&
                  HumanoidHitboxes.BotElbowL == new Vector3(-0.31f, 1.25f, 0.16f) &&
                  HumanoidHitboxes.BotWristL == new Vector3(0.10f, 1.385f, 0.55f),
                "arm joints are the modelled sleeves");
            Check(HumanoidHitboxes.UpperArmRadius == 0.072f &&
                  HumanoidHitboxes.ForearmRadius == 0.054f,
                "arm capsule radii");
            float headBottom = HumanoidHitboxes.HeadPosition.y -
                               HumanoidHitboxes.HeadSize.y * 0.5f;
            Vector3[] armJoints =
            {
                HumanoidHitboxes.DummyShoulder, HumanoidHitboxes.DummyElbow,
                HumanoidHitboxes.DummyWrist, HumanoidHitboxes.BotShoulderR,
                HumanoidHitboxes.BotElbowR, HumanoidHitboxes.BotWristR,
                HumanoidHitboxes.BotShoulderL, HumanoidHitboxes.BotElbowL,
                HumanoidHitboxes.BotWristL
            };
            foreach (Vector3 joint in armJoints)
                Check(joint.y + HumanoidHitboxes.UpperArmRadius < headBottom,
                    "no arm capsule reaches the head");

            ArenaBounds[] all = ArenaLayout.All;
            Check(all.Length == 5, "five arenas");
            float[] centres = { 0f, 80f, 160f, 240f, 320f };
            for (int i = 0; i < all.Length; i++)
            {
                Check(all[i].Centre.x == centres[i] && all[i].HalfWidth > 0f &&
                      all[i].Depth > 0f && all[i].MinZ < 0f && all[i].MaxZ > 0f,
                    "arena bounds are sane");
                if (i > 0)
                    Check(all[i].Centre.x - all[i].HalfWidth >
                          all[i - 1].Centre.x + all[i - 1].HalfWidth + 20f,
                        "no arena can be shot into from the next");
            }
            Check(ArenaLayout.Range.HalfWidth == 17.5f &&
                  ArenaLayout.Range.MinZ == -27f && ArenaLayout.Range.MaxZ == 36f &&
                  ArenaLayout.Free.HalfWidth == 21f &&
                  ArenaLayout.Free.MinZ == -28f && ArenaLayout.Free.MaxZ == 28f,
                "range and free-practice inner faces");
            // Spawns and the rectangles modes clamp to stay inside the walls.
            Check(ArenaLayout.RangeSpawn.z > ArenaLayout.Range.MinZ &&
                  ArenaLayout.RangeSpawn.z < ArenaLayout.Range.MaxZ &&
                  ArenaLayout.AimSpawn.z > ArenaLayout.Aim.MinZ &&
                  ArenaLayout.PeekSpawn.z > ArenaLayout.Peek.MinZ &&
                  ArenaLayout.DuelSpawn.z > ArenaLayout.Duel.MinZ &&
                  ArenaLayout.DuelBotSpawn.z < ArenaLayout.Duel.MaxZ &&
                  ArenaLayout.FreeSpawn.z > ArenaLayout.Free.MinZ,
                "every spawn is inside its arena");
            Check(ArenaLayout.DuelBotHalfWidth < ArenaLayout.Duel.HalfWidth &&
                  ArenaLayout.DuelBotMinZ > ArenaLayout.Duel.MinZ &&
                  ArenaLayout.DuelBotMaxZ < ArenaLayout.Duel.MaxZ &&
                  ArenaLayout.FreeHalfWidth < ArenaLayout.Free.HalfWidth &&
                  ArenaLayout.FreeMinZ > ArenaLayout.Free.MinZ &&
                  ArenaLayout.FreeMaxZ < ArenaLayout.Free.MaxZ &&
                  ArenaLayout.PeekWallZ < ArenaLayout.Peek.MaxZ,
                "bot and free-practice rectangles stay inside the walls");
            foreach (float gap in ArenaLayout.PeekGapCentres)
                Check(Mathf.Abs(gap) + ArenaLayout.PeekGapWidth * 0.5f <
                      ArenaLayout.Peek.HalfWidth, "peek gaps fit the wall");
            Check(ArenaLayout.BackBermHeight > ArenaLayout.BackstopHeight &&
                  ArenaLayout.SideBermHeight > ArenaLayout.SideWallHeight &&
                  ArenaLayout.SideWallHeight >= 3f,
                "berms stand over their walls, nothing is climbable");

            // The distance lane: the fixed pad and its seven stations,
            // coordinates exact, each root its board distance from the
            // pad horizontally to under a millimetre, all inside the
            // lengthened range (backstop z 36, 50 m station near z 32).
            // The ray a shot is judged by is camera to collider surface
            // and a little shorter; the board names the station only.
            Check(ArenaLayout.DistancePad == new Vector3(15.4f, 0f, -18f),
                "distance pad");
            float[] nominal = { 5f, 10f, 15f, 20f, 30f, 40f, 50f };
            Vector3[] stations =
            {
                new Vector3(16.8f, 0f, -13.2f),
                new Vector3(14f, 0f, -8.0985f),
                new Vector3(16.8f, 0f, -3.0655f),
                new Vector3(14f, 0f, 1.9509f),
                new Vector3(16.6f, 0f, 11.976f),
                new Vector3(14.2f, 0f, 21.982f),
                new Vector3(16f, 0f, 31.9964f)
            };
            Check(ArenaLayout.DistanceTargets.Length == 7, "seven distance stations");
            for (int i = 0; i < stations.Length; i++)
            {
                DistanceTarget station = ArenaLayout.DistanceTargets[i];
                Vector3 flat = station.Position - ArenaLayout.DistancePad;
                flat.y = 0f;
                Check(station.NominalDistance == nominal[i] &&
                      station.Position == stations[i] &&
                      station.Label == (int)nominal[i] + "m" &&
                      Mathf.Abs(flat.magnitude - nominal[i]) < 0.001f,
                    "distance station " + nominal[i] + " m, root true to its board");
                Check(Mathf.Abs(station.Position.x) < ArenaLayout.Range.HalfWidth &&
                      station.Position.z > ArenaLayout.Range.MinZ &&
                      station.Position.z < ArenaLayout.Range.MaxZ,
                    "distance station " + nominal[i] + " m inside the range");
            }
            // Eighteen plain targets and nobody shooting back: eleven
            // ordinary plus seven stations is the whole pool, and the
            // range definition still allows no armed bot or player health.
            Check(ModeManager.DummyPoolSize == 18 &&
                  11 + ArenaLayout.DistanceTargets.Length == ModeManager.DummyPoolSize &&
                  TrainingModes.Find(TrainingModeId.Range).ArmedBots == 0 &&
                  !TrainingModes.Find(TrainingModeId.Range).UsesPlayerHealth,
                "range is 18 plain targets, 0 armed bots");

            // Modelled people, built with empty materials: everything
            // merges into one builder (MaterialCount 1, so renderer counts
            // mean nothing here) and the part counts still come out honest.
            ArenaMaterials empty = new ArenaMaterials();
            MeshBuilder botOutline;
            MeshSet bot = HumanoidBuilder.Bot(empty, out botOutline);
            Check(bot.PartCount == 73 && HumanoidBuilder.LastBotPartCount == 73 &&
                  bot.TriangleCount > 0 && bot.MaterialCount == 1 &&
                  botOutline != null && !botOutline.IsEmpty &&
                  botOutline.PartCount == 13,
                "armed bot is 73 modelled parts (gun is the static TP model) with a 13-volume outline");
            MeshBuilder dummyOutline;
            MeshSet dummy = HumanoidBuilder.Dummy(empty, out dummyOutline);
            Check(dummy.PartCount == 48 && HumanoidBuilder.LastDummyPartCount == 48 &&
                  dummy.TriangleCount > 0 && dummy.MaterialCount == 1 &&
                  dummyOutline != null && !dummyOutline.IsEmpty &&
                  dummyOutline.PartCount == 15,
                "plain target is 48 modelled parts with a 15-volume outline");
            MeshSet carrier = HumanoidBuilder.Carrier(empty);
            Check(carrier.PartCount == 5 && carrier.TriangleCount > 0,
                "carrier plate is its own five parts");
            Check(bot.PartCount > dummy.PartCount,
                "the armed bot carries more than the plain target");
        }

        private static float TailPeak(float[] samples)
        {
            float peak = 0f;
            for (int i = Mathf.Max(0, samples.Length - 64); i < samples.Length; i++)
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
            return peak;
        }

        private static void ValidateKillFeedback()
        {
            // One theme per weapon, off the catalog's one sound each.
            Check(KillThemes.Count == 6 &&
                  KillThemes.ForSound(WeaponSound.Rifle) == KillTheme.Vandal &&
                  KillThemes.ForSound(WeaponSound.SuppressedRifle) == KillTheme.Phantom &&
                  KillThemes.ForSound(WeaponSound.Sniper) == KillTheme.Operator &&
                  KillThemes.ForSound(WeaponSound.SuppressedPistol) == KillTheme.Ghost &&
                  KillThemes.ForSound(WeaponSound.Revolver) == KillTheme.Sheriff &&
                  KillThemes.ForSound(WeaponSound.Knife) == KillTheme.Knife,
                "six weapons, six kill themes");

            // The streak state machine, run for real on simulation
            // times. Every time here is a multiple of the 128 Hz tick,
            // so the deadline comparisons are exact, not near. Paused
            // wall-clock seconds never appear in these numbers at all:
            // the weapon passes Time.fixedTimeAsDouble and pause is
            // timeScale 0, so a pause moves no deadline - the cloud
            // check guards that wiring, this guards the arithmetic.
            {
                double tick = 1.0 / 128.0;
                double window = KillStreakLogic.WindowSeconds;
                Check(KillStreakLogic.MaxLevel == 5 && window == 5.0,
                    "five levels, five-second window");

                // Chaining climbs 1..5, five ends the cycle, and the
                // next kill inside the window opens a new one at one
                // and climbs again - never five forever, in either
                // cycle. The deadline refreshes at five too.
                KillStreakState streak = default(KillStreakState);
                for (int i = 0; i < 11; i++)
                {
                    Check(KillStreakLogic.RegisterKill(ref streak, 100.0 + i) ==
                          i % 5 + 1,
                        "rapid kills cycle 1..5,1..5,1 at kill " + (i + 1));
                    Check(streak.Deadline == 100.0 + i + window,
                        "every kill sets the deadline, five included");
                }

                // The boundary itself: one tick before the deadline
                // chains, exactly on it is already a new streak, and
                // so is anything after.
                streak = default(KillStreakState);
                Check(KillStreakLogic.RegisterKill(ref streak, 10.0) == 1 &&
                      streak.Deadline == 15.0 &&
                      KillStreakLogic.RegisterKill(ref streak, 15.0 - tick) == 2 &&
                      streak.Deadline == 20.0 - tick,
                    "one tick inside the window chains and refreshes");
                streak = default(KillStreakState);
                Check(KillStreakLogic.RegisterKill(ref streak, 10.0) == 1 &&
                      KillStreakLogic.RegisterKill(ref streak, 15.0) == 1 &&
                      streak.Deadline == 20.0,
                    "exactly on the deadline is expired, back to one");
                streak = default(KillStreakState);
                Check(KillStreakLogic.RegisterKill(ref streak, 10.0) == 1 &&
                      KillStreakLogic.RegisterKill(ref streak, 15.0 + tick) == 1,
                    "past the deadline is back to one");

                // Refresh is per kill, not from the first: five kills a
                // tick short of the window apart span almost twenty
                // seconds and still climb the whole ladder.
                streak = default(KillStreakState);
                for (int i = 0; i < 5; i++)
                    Check(KillStreakLogic.RegisterKill(ref streak,
                              i * (window - tick)) == i + 1,
                        "each kill refreshes the window, level " + (i + 1));

                // Expiry mid-ladder drops to one and chains from there;
                // five left to expire, on the deadline or long after,
                // is one as well.
                streak = default(KillStreakState);
                Check(KillStreakLogic.RegisterKill(ref streak, 0.0) == 1 &&
                      KillStreakLogic.RegisterKill(ref streak, 1.0) == 2 &&
                      KillStreakLogic.RegisterKill(ref streak, 2.0) == 3 &&
                      KillStreakLogic.RegisterKill(ref streak, 8.0) == 1 &&
                      KillStreakLogic.RegisterKill(ref streak, 9.0) == 2,
                    "a lapsed three restarts at one and climbs again");
                for (int late = 0; late < 2; late++)
                {
                    streak = default(KillStreakState);
                    for (int i = 0; i < 5; i++)
                        KillStreakLogic.RegisterKill(ref streak, i);
                    double after = late == 0 ? streak.Deadline : 60.0;
                    Check(streak.Level == 5 &&
                          KillStreakLogic.RegisterKill(ref streak, after) == 1 &&
                          KillStreakLogic.RegisterKill(ref streak, after + 1.0) == 2,
                        "five left to expire restarts at one");
                }

                // Hard boundaries, each applied to a live three well
                // inside its window: mode or restart, a 1v1 round and
                // death. Death also through Reset itself, the call the
                // HUD makes on the alive-to-dead transition.
                KillStreakBoundary[] hard =
                {
                    KillStreakBoundary.ModeOrRestart,
                    KillStreakBoundary.DuelRound,
                    KillStreakBoundary.Death
                };
                for (int i = 0; i < hard.Length; i++)
                {
                    streak = default(KillStreakState);
                    KillStreakLogic.RegisterKill(ref streak, 10.0);
                    KillStreakLogic.RegisterKill(ref streak, 11.0);
                    KillStreakLogic.RegisterKill(ref streak, 12.0);
                    KillStreakLogic.ApplyBoundary(ref streak, hard[i]);
                    Check(streak.Level == 0 && streak.Deadline == 0.0 &&
                          KillStreakLogic.RegisterKill(ref streak, 13.0) == 1,
                        hard[i] + " resets a live streak at once");
                }
                streak = default(KillStreakState);
                KillStreakLogic.RegisterKill(ref streak, 10.0);
                KillStreakLogic.RegisterKill(ref streak, 11.0);
                KillStreakLogic.Reset(ref streak);
                Check(KillStreakLogic.RegisterKill(ref streak, 12.0) == 1,
                    "the HUD's death reset ends a live streak");

                // A peek attempt touches nothing: same level, same
                // deadline, so a bot killed inside the original window
                // chains and one killed on or after it does not. The
                // attempt's waiting is spent, never refunded.
                streak = default(KillStreakState);
                KillStreakLogic.RegisterKill(ref streak, 10.0);
                KillStreakLogic.RegisterKill(ref streak, 11.0);
                KillStreakLogic.ApplyBoundary(ref streak,
                    KillStreakBoundary.PeekAttempt);
                Check(streak.Level == 2 && streak.Deadline == 16.0 &&
                      KillStreakLogic.RegisterKill(ref streak, 14.0) == 3,
                    "a peek attempt neither resets nor refreshes; inside chains");
                streak = default(KillStreakState);
                KillStreakLogic.RegisterKill(ref streak, 10.0);
                KillStreakLogic.RegisterKill(ref streak, 11.0);
                KillStreakLogic.ApplyBoundary(ref streak,
                    KillStreakBoundary.PeekAttempt);
                Check(KillStreakLogic.RegisterKill(ref streak, 16.0) == 1,
                    "a peek streak still expires on its original deadline");
                streak = default(KillStreakState);
                KillStreakLogic.RegisterKill(ref streak, 10.0);
                KillStreakLogic.RegisterKill(ref streak, 11.0);
                KillStreakLogic.ApplyBoundary(ref streak,
                    KillStreakBoundary.PeekAttempt);
                Check(KillStreakLogic.RegisterKill(ref streak, 20.0) == 1,
                    "a slow peek attempt comes back at one");
                Check(KillStreakLogic.ResetsStreak(KillStreakBoundary.ModeOrRestart) &&
                      KillStreakLogic.ResetsStreak(KillStreakBoundary.DuelRound) &&
                      KillStreakLogic.ResetsStreak(KillStreakBoundary.Death) &&
                      !KillStreakLogic.ResetsStreak(KillStreakBoundary.PeekAttempt),
                    "mode, duel round and death reset; a peek attempt does not");

                // No streak yet, a first kill at time zero, and junk
                // levels: all read as nothing live, whatever deadline
                // they claim.
                streak = default(KillStreakState);
                Check(KillStreakLogic.RegisterKill(ref streak, 0.0) == 1 &&
                      streak.Deadline == window,
                    "first kill at time zero");
                streak = new KillStreakState { Level = 99, Deadline = 1000.0 };
                Check(KillStreakLogic.RegisterKill(ref streak, 10.0) == 1,
                    "a junk level over five is no live streak");
                streak = new KillStreakState { Level = -7, Deadline = 1000.0 };
                Check(KillStreakLogic.RegisterKill(ref streak, 10.0) == 1,
                    "a junk level under one is no live streak");
            }
            // Every column of the level table moves: wings, ring, centre,
            // melody degree and voices, burst size and shards. Four and
            // five in particular share nothing but the emblem.
            int[] semitones = { 0, 4, 7, 9, 12 };
            for (int level = 1; level <= 5; level++)
            {
                KillLevelSpec spec = KillStreakLogic.SpecForLevel(level);
                Check(spec.WingPairs == level - 1 && spec.RingTier == level - 1 &&
                      spec.Semitones == semitones[level - 1] &&
                      spec.NoteLayers == level &&
                      (level < 5 ? spec.CrownSpikes == 0 : spec.CrownSpikes == 5),
                    "level table row " + level);
                if (level == 1)
                    continue;
                KillLevelSpec under = KillStreakLogic.SpecForLevel(level - 1);
                Check(spec.WingTipX > under.WingTipX &&
                      spec.CentreTier >= under.CentreTier &&
                      spec.ExtraSeconds > under.ExtraSeconds &&
                      spec.ShardBonus > under.ShardBonus &&
                      spec.BurstScaleMultiplier > under.BurstScaleMultiplier &&
                      spec.BurstSecondsBonus > under.BurstSecondsBonus &&
                      spec.ShardSpeedMultiplier > under.ShardSpeedMultiplier,
                    "level " + level + " bigger than the one under it");
            }
            Check(KillStreakLogic.SpecForLevel(5).CentreTier == 3 &&
                  KillStreakLogic.SpecForLevel(4).CentreTier == 2 &&
                  KillStreakLogic.SpecForLevel(5).Rays == 8 &&
                  KillStreakLogic.SpecForLevel(4).Rays == 4,
                "four and five differ in centre and rays, not just a halo");

            // The ring: 32 deep, sequences never reset, overwritten laps
            // say no instead of showing the wrong kill.
            KillEventBuffer buffer = new KillEventBuffer();
            KillEvent got;
            Check(buffer.Sequence == 0 && !buffer.TryGet(1, out got),
                "empty kill buffer");
            for (int i = 1; i <= 40; i++)
                Check(buffer.Push(new KillEvent
                    {
                        Theme = KillTheme.Sheriff, Level = i % 5 + 1,
                        Headshot = i % 2 == 0, Distance = i
                    }) == i, "kill sequences count up");
            Check(buffer.Sequence == 40 &&
                  !buffer.TryGet(0, out got) && !buffer.TryGet(8, out got) &&
                  !buffer.TryGet(41, out got) &&
                  buffer.TryGet(9, out got) && got.Sequence == 9 &&
                  buffer.TryGet(40, out got) && got.Sequence == 40 &&
                  got.Theme == KillTheme.Sheriff && got.Headshot &&
                  got.Distance == 40f,
                "kill ring overflow keeps the newest 32, refuses the rest");

            // Shards: every tier throws more than the one under it, a
            // headshot more than a body kill, and nothing passes the pool.
            for (int t = 0; t < KillThemes.Count; t++)
            {
                KillTheme theme = (KillTheme)t;
                for (int head = 0; head < 2; head++)
                {
                    int low = KillEffectLogic.ShardCount(theme, GraphicsTiers.Low, head == 1);
                    int medium = KillEffectLogic.ShardCount(theme, GraphicsTiers.Medium, head == 1);
                    int high = KillEffectLogic.ShardCount(theme, GraphicsTiers.High, head == 1);
                    Check(low >= 5 && low < medium && medium < high &&
                          high <= KillEffectLogic.MaxShardsPerBurst &&
                          KillEffectLogic.MaxShardsPerBurst == 48,
                        "shard tiers rise and stay in the pool: " + theme);
                }
                Check(KillEffectLogic.ShardCount(theme, GraphicsTiers.High, true) >
                      KillEffectLogic.ShardCount(theme, GraphicsTiers.High, false),
                    "a headshot throws more shards: " + theme);
                for (int level = 2; level <= 5; level++)
                    Check(KillEffectLogic.ShardCount(theme, GraphicsTiers.High, true, level) >
                          KillEffectLogic.ShardCount(theme, GraphicsTiers.High, true, level - 1) &&
                          KillEffectLogic.ShardCount(theme, GraphicsTiers.High, true, level) <=
                              KillEffectLogic.MaxShardsPerBurst,
                        "shards climb with the level, in the pool: " + theme);
            }
            Check(KillEffectLogic.BurstScale(1.8f, 10f) >
                  KillEffectLogic.BurstScale(0.4f, 10f) &&
                  KillEffectLogic.BurstScale(1.8f, 55f) >
                  KillEffectLogic.BurstScale(1.8f, 10f) &&
                  KillEffectLogic.BurstScale(99f, 999f) < 2f,
                "burst scale follows the target, capped");

            // Sixty kill clips, measured: stated length per level,
            // normalised peak under clipping, real energy, no click at
            // either end, and no two levels of a theme the same samples.
            // Each weapon ladder is checked as numbers too - a climb
            // to the octave, at least two semitones between neighbours,
            // where the old pitch bend put three to five inside one.
            for (int t = 0; t < KillThemes.Count; t++)
            {
                KillTheme theme = (KillTheme)t;
                long[] hashes = new long[KillStreakLogic.MaxLevel];
                for (int level = 1; level <= KillStreakLogic.MaxLevel; level++)
                {
                    for (int variant = 0; variant < 2; variant++)
                    {
                        float[] samples = KillSynth.Render(theme, variant == 1, level);
                        float target = KillSynth.TargetPeak(theme, variant == 1, level);
                        Check(samples.Length == Mathf.RoundToInt(KillSynth.SampleRate *
                                  KillSynth.DurationSeconds(theme, level)) &&
                              target <= 0.77f &&
                              Mathf.Abs(KillSynth.Peak(samples) - target) < 0.001f &&
                              KillSynth.Rms(samples) > 0.02f &&
                              KillSynth.Rms(samples) < target &&
                              Mathf.Abs(samples[0]) < 0.01f &&
                              TailPeak(samples) <= 0.005f,
                            "kill clip length, peak, RMS and tail: " + theme +
                            " level " + level + (variant == 1 ? " variant" : ""));
                        if (variant == 0)
                        {
                            long hash = samples.Length;
                            for (int i = 0; i < samples.Length; i += 37)
                                hash = hash * 1099511628211L ^
                                    Mathf.RoundToInt(samples[i] * 100000f);
                            hashes[level - 1] = hash;
                        }
                    }
                    if (level > 1)
                        Check(KillSynth.DurationSeconds(theme, level) >
                                  KillSynth.DurationSeconds(theme, level - 1) &&
                              KillSynth.MelodyFrequency(theme, level) /
                                  KillSynth.MelodyFrequency(theme, level - 1) > 1.11f,
                            "level longer and at least two semitones up: " + theme);
                }
                for (int i = 0; i < hashes.Length; i++)
                    for (int j = i + 1; j < hashes.Length; j++)
                        Check(hashes[i] != hashes[j],
                            "no two levels the same clip: " + theme);
                Check(Mathf.Abs(KillSynth.MelodyFrequency(theme, 5) -
                          KillSynth.MelodyRoot(theme) * 2f) < 0.01f &&
                      KillSynth.MelodyFrequency(theme, 5) < 1400f,
                    "five is the octave, and not shrill: " + theme);
            }

            // The knife's own clips: stated peaks, real energy, clean
            // ends, the equip's snap its loudest moment on the animation
            // beat, and a light swing quiet through its windup.
            float[][] knifeClips =
            {
                KnifeSynth.RenderEquip(), KnifeSynth.RenderLight(false),
                KnifeSynth.RenderLight(true), KnifeSynth.RenderHeavy(),
                KnifeSynth.RenderHit(false), KnifeSynth.RenderHit(true)
            };
            float[] knifePeaks =
            {
                KnifeSynth.EquipPeak, KnifeSynth.LightPeak, KnifeSynth.LightPeak,
                KnifeSynth.HeavyPeak, KnifeSynth.HitPeak, KnifeSynth.HitPeak + 0.05f
            };
            float[] knifeSeconds =
            {
                KnifeSynth.EquipSeconds, KnifeSynth.LightSeconds,
                KnifeSynth.LightSeconds, KnifeSynth.HeavySeconds,
                KnifeSynth.HitSeconds, KnifeSynth.HitSeconds
            };
            for (int i = 0; i < knifeClips.Length; i++)
                Check(knifeClips[i].Length ==
                          Mathf.RoundToInt(KillSynth.SampleRate * knifeSeconds[i]) &&
                      Mathf.Abs(KillSynth.Peak(knifeClips[i]) - knifePeaks[i]) < 0.001f &&
                      KillSynth.Rms(knifeClips[i]) > 0.008f &&
                      Mathf.Abs(knifeClips[i][0]) < 0.01f &&
                      TailPeak(knifeClips[i]) <= 0.005f,
                    "knife clip " + i + " length, peak, RMS and tail");
            int loudest = 0;
            for (int i = 0; i < knifeClips[0].Length; i++)
                if (Mathf.Abs(knifeClips[0][i]) > Mathf.Abs(knifeClips[0][loudest]))
                    loudest = i;
            float windup = 0f;
            for (int i = 0; i < KillSynth.SampleRate * 0.04f; i++)
                windup = Mathf.Max(windup, Mathf.Abs(knifeClips[1][i]));
            Check(loudest / (float)KillSynth.SampleRate > 0.66f &&
                  loudest / (float)KillSynth.SampleRate < 0.72f && windup < 0.05f,
                "equip snap on its beat, light swing quiet in the windup");

            // The knife's keyframes, rebuilt 2026-12-15 from the
            // reference video's shown beats (draw to high right,
            // tilted hold, flip round the ring with fingers open,
            // catch; catch-to-idle inferred because the video's
            // flip is taken over by an inspect). Light slash crosses
            // in about a tenth of a second, arcs alternate, heavy is
            // the inferred wide arc out of frame with long recovery,
            // and every animation ends at idle inside its lockout.
            KnifeAnimationLogic.Pose equipStart = KnifeAnimationLogic.EquipAt(0f);
            KnifeAnimationLogic.Pose equipHold = KnifeAnimationLogic.EquipAt(0.28f);
            KnifeAnimationLogic.Pose equipFlip = KnifeAnimationLogic.EquipAt(0.53f);
            KnifeAnimationLogic.Pose equipSnap =
                KnifeAnimationLogic.EquipAt(KnifeAnimationLogic.EquipSnapSeconds);
            KnifeAnimationLogic.Pose equipEnd = KnifeAnimationLogic.EquipAt(1f);
            Check(equipStart.Euler.x == 40f && equipStart.Position.y == -0.20f &&
                  equipHold.Euler.x == 48f && equipHold.Euler.y == -86f &&
                  equipHold.Position.y > 0.15f &&
                  equipHold.HandEuler == equipHold.Euler &&
                  equipFlip.FingerOpen == 1f &&
                  equipFlip.HandEuler != equipFlip.Euler &&
                  Near(equipSnap.Euler.x, 352f) && equipSnap.FingerOpen == 0f &&
                  equipEnd.Position == Vector3.zero &&
                  Mathf.Abs(equipEnd.Euler.x - 360f) < 0.001f &&
                  equipEnd.Euler.y == 0f && equipEnd.Euler.z == 0f,
                "knife equip: draw, tilted hold, open flip, catch, idle");
            KnifeAnimationLogic.Pose slashFrom =
                KnifeAnimationLogic.LightAt(KnifeAnimationLogic.LightSlashStartSeconds, false);
            KnifeAnimationLogic.Pose slashTo =
                KnifeAnimationLogic.LightAt(KnifeAnimationLogic.LightSlashEndSeconds, false);
            KnifeAnimationLogic.Pose secondTo =
                KnifeAnimationLogic.LightAt(KnifeAnimationLogic.LightSlashEndSeconds, true);
            KnifeAnimationLogic.Pose heavyTo =
                KnifeAnimationLogic.HeavyAt(KnifeAnimationLogic.HeavySlashEndSeconds);
            Check(KnifeAnimationLogic.LightSlashEndSeconds -
                      KnifeAnimationLogic.LightSlashStartSeconds < 0.11f &&
                  slashFrom.Euler.y > 30f && slashTo.Euler.y < -60f &&
                  slashTo.Position.x < slashFrom.Position.x - 0.14f &&
                  slashTo.Position.x > -0.14f &&
                  slashTo.Position.z <= 0f &&
                  secondTo.Euler.y > 25f && secondTo.Position.x > 0f,
                "light slash crosses fast, arm across, arcs alternate");
            KnifeAnimationLogic.Pose heavyFrom =
                KnifeAnimationLogic.HeavyAt(KnifeAnimationLogic.HeavySlashStartSeconds);
            Check(Near(heavyFrom.Position.x, 0.052f) && Near(heavyFrom.Euler.y, 40f) &&
                  Near(heavyTo.Position.x, -0.125f) && Near(heavyTo.Euler.y, -106f) &&
                  Near(KnifeAnimationLogic.HeavyAt(0.58f).Position.y, -0.008f) &&
                  KnifeAnimationLogic.HeavySeconds == 0.90f,
                "heavy wide arc, readable long recovery (inferred)");
            Check(KnifeAnimationLogic.LightSeconds < 0.4f &&
                  KnifeAnimationLogic.HeavySeconds < 1f &&
                  KnifeAnimationLogic.LightAt(KnifeAnimationLogic.LightSeconds, false)
                      .Position == Vector3.zero &&
                  KnifeAnimationLogic.LightAt(KnifeAnimationLogic.LightSeconds, true)
                      .Euler == Vector3.zero &&
                  KnifeAnimationLogic.HeavyAt(KnifeAnimationLogic.HeavySeconds)
                      .Position == Vector3.zero &&
                  KnifeAnimationLogic.HeavyAt(99f).Euler == Vector3.zero &&
                  KnifeAnimationLogic.EquipAt(float.NaN).Euler.x == 40f,
                "knife animations end at idle inside their lockouts, junk held");
            // Two-bone arm: exact fixed lengths at idle, across a
            // slash and past full reach (shoulder leans, sleeve never
            // stretches), elbow below the wrist line.
            foreach (Vector3 wrist in new[]
            {
                new Vector3(0.22f, -0.11f, 0.40f),
                new Vector3(-0.13f, -0.14f, 0.47f),
                new Vector3(0.21f, 0.01f, 0.58f),
                new Vector3(-0.30f, 0.10f, 0.60f)
            })
            {
                Vector3 elbow;
                Vector3 shoulder;
                KnifeAnimationLogic.SolveArm(wrist, out elbow, out shoulder);
                Check(Mathf.Abs(Vector3.Distance(wrist, elbow) -
                          KnifeAnimationLogic.ForearmLength) < 0.002f &&
                      Mathf.Abs(Vector3.Distance(elbow, shoulder) -
                          KnifeAnimationLogic.UpperArmLength) < 0.002f &&
                      elbow.y < wrist.y,
                    "knife arm fixed lengths, elbow low: " + wrist);
            }

            // Badge timing endpoints: pop, overshoot, settle, fade out.
            Check(Near(KillBadgeLogic.ScaleAt(0f), 0.72f) &&
                  Near(KillBadgeLogic.ScaleAt(0.11f), 1.08f) &&
                  Near(KillBadgeLogic.ScaleAt(0.20f), 1f) &&
                  Near(KillBadgeLogic.ScaleAt(0.5f), 1f) &&
                  Near(KillBadgeLogic.ScaleAt(KillBadgeLogic.Seconds), 0.96f),
                "badge scale endpoints");
            Check(KillBadgeLogic.AlphaAt(0f) == 0f &&
                  Near(KillBadgeLogic.AlphaAt(0.05f), 1f) &&
                  Near(KillBadgeLogic.AlphaAt(0.78f), 1f) &&
                  KillBadgeLogic.AlphaAt(KillBadgeLogic.Seconds) == 0f &&
                  KillBadgeLogic.AlphaAt(-1f) == 0f &&
                  Near(KillBadgeLogic.RiseAt(0f), -10f) &&
                  Near(KillBadgeLogic.RiseAt(0.16f), 0f) &&
                  Near(KillBadgeLogic.FlashScaleAt(0f), 0.72f) &&
                  Near(KillBadgeLogic.FlashScaleAt(KillBadgeLogic.FlashSeconds), 1.55f) &&
                  Near(KillBadgeLogic.FlashAlphaAt(0f), 0.9f) &&
                  KillBadgeLogic.FlashAlphaAt(KillBadgeLogic.FlashSeconds) == 0f,
                "badge alpha, rise and flash endpoints");

            // All sixty badges actually drawn, headshot marker and levels
            // adding geometry rather than recolouring the same shape.
            Check(KillBadge.BadgeCount == 60, "sixty kill badges");
            for (int t = 0; t < KillThemes.Count; t++)
            {
                KillTheme theme = (KillTheme)t;
                for (int level = 1; level <= KillStreakLogic.MaxLevel; level++)
                    for (int head = 0; head < 2; head++)
                        Check(KillBadge.VertexCount(theme, level, head == 1) > 0,
                            "badge drawn: " + theme + " level " + level);
                Check(KillBadge.VertexCount(theme, 3, true) >
                      KillBadge.VertexCount(theme, 3, false) &&
                      KillBadge.VertexCount(theme, 5, false) >
                      KillBadge.VertexCount(theme, 1, false),
                    "headshot and streak grow the badge: " + theme);
                // Five levels, five badges: drawn bounds widen and rise
                // and a checksum over every vertex and colour moves, four
                // to five included, which is the pair that used to match.
                // Vertex count is deliberately not a ladder here (real
                // Unity run, 2026-12-15): four's two full rings carry
                // more segments than five's segmented halo, so five is
                // the bigger badge with fewer vertices, and padding the
                // halo to satisfy a count would be geometry for a test.
                // The wing/crown/ray counts themselves are asserted in
                // the level table above.
                KillBadge.Signature[] signatures = new KillBadge.Signature[5];
                for (int level = 1; level <= 5; level++)
                    signatures[level - 1] = KillBadge.SignatureFor(theme, level, false);
                for (int i = 1; i < 5; i++)
                    Check(signatures[i].Vertices > 0 &&
                          signatures[i].MaxX > signatures[i - 1].MaxX &&
                          signatures[i].MinX < signatures[i - 1].MinX &&
                          signatures[i].MaxY > signatures[i - 1].MaxY &&
                          signatures[i].Checksum != signatures[i - 1].Checksum,
                        "badge level " + (i + 1) + " a new silhouette: " + theme);
                for (int i = 0; i < 5; i++)
                    for (int j = i + 1; j < 5; j++)
                        Check(signatures[i].Checksum != signatures[j].Checksum,
                            "no two badge levels alike: " + theme);
                Check(signatures[4].MaxX >= 158f && signatures[4].MaxY > 100f &&
                      signatures[3].MaxX < signatures[4].MaxX - 5f,
                    "five's wings and crown stand clear of four: " + theme);
            }
        }

        /// <summary>
        /// The build's shader anchors. KillEffects and the outline fallback
        /// Shader.Find URP Unlit at runtime and enable
        /// _SURFACE_TYPE_TRANSPARENT on it, which only ships if a scene
        /// material already carries that shader and variant: the cloud
        /// dome's material is that anchor (same keyword; cull and queue
        /// are properties, not variants), Tracer/EnemyOutline carry the
        /// opaque Unlit, and Floor stands for Lit. Shader.Find in the
        /// editor would pass with no anchor at all, so the assets are
        /// what is checked. This still cannot prove the player build
        /// kept the variant - only that the anchor a build strips
        /// against exists and says what the runtime code assumes.
        /// </summary>
        private static void ValidateShaderAnchors()
        {
            Material floor = AssetDatabase.LoadAssetAtPath<Material>(
                Stage4Build.Root + "/Materials/Floor.mat");
            Material tracer = AssetDatabase.LoadAssetAtPath<Material>(
                Stage4Build.Root + "/Materials/Tracer.mat");
            Material outline = AssetDatabase.LoadAssetAtPath<Material>(
                Stage4Build.Root + "/Materials/EnemyOutline.mat");
            Material clouds = AssetDatabase.LoadAssetAtPath<Material>(
                Stage4Build.Root + "/Materials/Clouds.mat");
            Check(floor != null && floor.shader != null &&
                  floor.shader.name == "Universal Render Pipeline/Lit",
                "Lit anchor material, not Standard or the error shader");
            Check(tracer != null && tracer.shader != null &&
                  tracer.shader.name == "Universal Render Pipeline/Unlit" &&
                  outline != null && outline.shader != null &&
                  outline.shader.name == "Universal Render Pipeline/Unlit",
                "opaque Unlit anchor materials");
            Check(clouds != null && clouds.shader != null &&
                  clouds.shader.name == "Universal Render Pipeline/Unlit" &&
                  clouds.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"),
                "transparent Unlit variant anchored by the cloud dome");
        }

        /// <summary>One of every MeshBuilder shape, measured: complete
        /// normals/UVs/tangents, nothing NaN, unit normals, indices in
        /// range, no zero-area triangle, real bounds. Normals are the
        /// authored flat/smooth ones - RecalculateNormals would destroy
        /// that distinction, so what is asserted is that they are sane,
        /// not that they were recomputed.</summary>
        private static void ValidateProceduralMesh()
        {
            MeshBuilder builder = new MeshBuilder(0.5f);
            builder.Box(Vector3.zero, new Vector3(1f, 2f, 1f));
            builder.TaperedBox(new Vector3(3f, 0f, 0f),
                new Vector2(1.2f, 1.2f), new Vector2(0.6f, 0.6f), 2f);
            builder.Cylinder(new Vector3(6f, 0f, 0f), new Vector3(6.5f, 2f, 0f),
                0.2f, 0.12f, 10);
            builder.Ellipsoid(new Vector3(9f, 1f, 0f),
                new Vector3(0.6f, 0.8f, 0.6f), 12, 8);
            builder.Ellipsoid(new Vector3(12f, 2f, 0f),
                new Vector3(1f, 1f, 1f), Quaternion.identity, 10, 6, 0.25f, 7);
            builder.Dome(new Vector3(15f, 1f, 0f),
                new Vector3(0.4f, 0.4f, 0.4f), 12, 5, 10f);
            builder.Cone(new Vector3(18f, 0f, 0f), 1f, 3f, 10, 0.15f, 11);
            builder.Plane(new Vector3(0f, -1f, 6f), new Vector2(8f, 8f));
            builder.Disc(new Vector3(10f, -0.9f, 6f), new Vector2(2f, 1.5f), 14, 13);
            Mesh mesh = builder.Build("ValidationMesh");
            try
            {
                Vector3[] vertices = mesh.vertices;
                Vector3[] normals = mesh.normals;
                Vector2[] uvs = mesh.uv;
                Vector4[] tangents = mesh.tangents;
                int[] triangles = mesh.triangles;
                Check(vertices.Length > 0 && normals.Length == vertices.Length &&
                      uvs.Length == vertices.Length &&
                      tangents.Length == vertices.Length &&
                      triangles.Length > 0 && triangles.Length % 3 == 0,
                    "procedural mesh channels are complete");
                for (int i = 0; i < vertices.Length; i++)
                    Check(Finite(vertices[i].x) && Finite(vertices[i].y) &&
                          Finite(vertices[i].z) && Finite(uvs[i].x) &&
                          Finite(uvs[i].y) &&
                          Mathf.Abs(normals[i].magnitude - 1f) < 0.01f &&
                          Finite(tangents[i].x) && Finite(tangents[i].y) &&
                          Finite(tangents[i].z) &&
                          tangents[i].x * tangents[i].x +
                          tangents[i].y * tangents[i].y +
                          tangents[i].z * tangents[i].z > 0.001f,
                        "procedural vertex finite, unit normal, real tangent");
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Check(triangles[i] >= 0 && triangles[i] < vertices.Length &&
                          triangles[i + 1] >= 0 &&
                          triangles[i + 1] < vertices.Length &&
                          triangles[i + 2] >= 0 &&
                          triangles[i + 2] < vertices.Length,
                        "procedural indices in range");
                    Check(Vector3.Cross(
                              vertices[triangles[i + 1]] - vertices[triangles[i]],
                              vertices[triangles[i + 2]] - vertices[triangles[i]])
                              .sqrMagnitude >= 0.000000000001f,
                        "no zero-area procedural triangle");
                }
                Check(mesh.bounds.size.x > 0f && mesh.bounds.size.y > 0f &&
                      mesh.bounds.size.z > 0f && Finite(mesh.bounds.center.x),
                    "procedural bounds are real");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            // Three kills inside one rendered frame (several 128 Hz ticks,
            // a target teleporting between them): the ring hands back all
            // three, in order, each with its own captured place - the HUD
            // walk then lands on the newest. The teleport itself is scene
            // behaviour batchmode cannot run; the capture order it relies
            // on is WeaponController reading bounds before ApplyDamage.
            KillEventBuffer frame = new KillEventBuffer();
            frame.Push(new KillEvent { Theme = KillTheme.Vandal, Level = 1,
                Position = new Vector3(1f, 1f, 10f) });
            frame.Push(new KillEvent { Theme = KillTheme.Vandal, Level = 2,
                Headshot = true, Position = new Vector3(-4f, 1.8f, 14f) });
            frame.Push(new KillEvent { Theme = KillTheme.Knife, Level = 3,
                Melee = true, Position = new Vector3(80f, 1f, 2f) });
            KillEvent first;
            KillEvent second;
            KillEvent third;
            Check(frame.TryGet(1, out first) && frame.TryGet(2, out second) &&
                  frame.TryGet(3, out third) &&
                  first.Level == 1 && second.Headshot && third.Melee &&
                  first.Position.z == 10f && second.Position.x == -4f &&
                  third.Position.x == 80f,
                "three kills in one frame keep order and captured places");
        }


        private static void ValidateBots()
        {
            // The checked-in bot assets, loaded directly: BotCatalog
            // must hand back these very objects (it only writes a
            // missing asset, never overwrites a hand-tuned one), the
            // four shipped difficulties keep their specification
            // reaction intervals above the 0.18 s floor, the pool
            // really holds fifty, and perception is at most two
            // 128 Hz ticks apart. Custom is only held to sane ranges
            // here; EditMode locks its shipped numbers.
            const string configRoot = "Assets/_Project";
            BotConfig config = AssetDatabase.LoadAssetAtPath<BotConfig>(
                configRoot + "/Config/BotConfig.asset");
            Check(config != null && BotCatalog.Config(configRoot) == config,
                "bot config asset exists and Setup reuses it, never overwrites");
            Check(config.PoolCapacity == 50 &&
                  config.PerceptionIntervalTicks >= 1 &&
                  config.PerceptionIntervalTicks <= 2 &&
                  Near(config.HorizontalFovDegrees, 103f),
                "bot pool 50, perception within 2 ticks, player 103 degree FOV");
            Check(Near(config.HearingRangeMetres, 20f) &&
                  config.NavMeshReplanSeconds > 0f &&
                  config.NavMeshGoalMoveMetres > 0f &&
                  config.NavMeshSnapMetres > 0f &&
                  config.WaypointReachMetres > 0f &&
                  config.BlockedSeconds > 0f,
                "bots hear about 20 m and plan at a real rate (shared motor)");
            string[] names =
                { "BotEasy", "BotMedium", "BotHard", "BotExpert", "BotCustom",
                  "BotMaster", "BotApex" };
            float[,] reactions =
            {
                { 0.60f, 0.90f }, { 0.35f, 0.50f },
                { 0.20f, 0.28f }, { 0.18f, 0.24f },
                { 0.35f, 0.50f }, { 0.175f, 0.225f },
                { 0.16f, 0.20f }
            };
            BotDifficultyPreset[] presets = BotCatalog.Presets(configRoot);
            Check(presets.Length == 7, "seven bot presets (patch v2 Master/Apex)");
            for (int i = 0; i < names.Length; i++)
            {
                BotDifficultyPreset loaded =
                    AssetDatabase.LoadAssetAtPath<BotDifficultyPreset>(
                        configRoot + "/Config/" + names[i] + ".asset");
                Check(loaded != null && presets[i] == loaded,
                    names[i] + " exists and Setup reuses it");
                Check(loaded.ReactionMinSeconds >= BotLogic.ReactionFloorSeconds - 0.001f &&
                      loaded.ReactionMaxSeconds >= loaded.ReactionMinSeconds &&
                      loaded.TurnSpeedDegrees > 0f &&
                      loaded.AimNoiseDegrees >= 0f &&
                      loaded.HeadTendency >= 0f && loaded.HeadTendency <= 1f,
                    names[i] + " reaction floored, aim numbers sane");
                if (i != 4)
                    Check(Near(loaded.ReactionMinSeconds, reactions[i, 0]) &&
                          Near(loaded.ReactionMaxSeconds, reactions[i, 1]),
                        names[i] + " reaction interval is the specification");
            }
            Check(presets[0].ReactionMinSeconds > presets[1].ReactionMinSeconds &&
                  presets[1].ReactionMinSeconds > presets[2].ReactionMinSeconds &&
                  presets[2].ReactionMinSeconds > presets[3].ReactionMinSeconds &&
                  presets[3].ReactionMinSeconds > presets[5].ReactionMinSeconds &&
                  presets[5].ReactionMinSeconds > presets[6].ReactionMinSeconds,
                "bot difficulties really get faster");

            // The bot arena stands alone east of the calibration wall,
            // outside the five shipped arenas, spawn inside its walls;
            // the default range stays 18 plain targets, 0 armed
            // (asserted with the scenery above).
            Check(ArenaLayout.All.Length == 5 &&
                  ArenaLayout.BotCentre == new Vector3(480f, 0f, 0f),
                "bot arena is not one of the five shipped arenas");
            foreach (ArenaBounds arena in ArenaLayout.All)
                Check(ArenaLayout.Bot.Centre.x - ArenaLayout.Bot.HalfWidth >
                      arena.Centre.x + arena.HalfWidth + 20f,
                    "bot arena cannot be shot into from a shipped arena");
            Check(ArenaLayout.Bot.Centre.x - ArenaLayout.Bot.HalfWidth >
                      CalibrationWall.WallCentre.x + 11.5f &&
                  ArenaLayout.BotSpawn.z > ArenaLayout.Bot.MinZ &&
                  ArenaLayout.BotSpawn.z < ArenaLayout.Bot.MaxZ &&
                  Mathf.Abs(ArenaLayout.BotSpawn.x - ArenaLayout.BotCentre.x) <
                      ArenaLayout.Bot.HalfWidth,
                "bot arena clear of the calibration wall, spawn inside");

            // Probe plumbing that batchmode can honestly check: an
            // absent flag yields the fallback, and the config carries
            // a real warm-up and sampling window. The rendered
            // -botPerf run itself is measured on the laptop build.
            Check(Near(BotPerfProbe.CommandLineFloat(
                      "-botPerfNoSuchFlag", 7f), 7f) &&
                  config.PerfWarmupSeconds > 0f &&
                  config.PerfSampleSeconds > 0f,
                "bot perf probe flags fall back, window is real");

            // Bots fire the player's own WeaponData, so the Operator
            // staircase they inherit is the corrected 255/150/120.
            WeaponData op = AssetDatabase.LoadAssetAtPath<WeaponData>(
                configRoot + "/Config/Operator.asset");
            Check(op != null && op.DamageRanges.Length == 1 &&
                  op.DamageRanges[0].Head == 255 &&
                  op.DamageRanges[0].Body == 150 &&
                  op.DamageRanges[0].Legs == 120,
                "Operator 255/150/120 for player and bots alike");
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        /// <summary>Area between two YZ profile lines, shoelace over
        /// one line and back along the other: the claw's gold share
        /// of its own face.</summary>
        private static bool Near(float actual, float expected)
        {
            return Mathf.Abs(actual - expected) < 0.01f;
        }

        private static void Check(bool condition, string what)
        {
            if (!condition)
                throw new InvalidOperationException(
                    "[Stage4] Validation failed: " + what);
        }
    }
}
