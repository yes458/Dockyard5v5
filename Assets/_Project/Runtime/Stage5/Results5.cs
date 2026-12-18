using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Stage-5B screens: the round banner and brief panel, the match
    /// results page, and the integrated statistics page. All numbers come
    /// from MatchAnalysis5 over the history save plus the stage-5
    /// recording when one exists; this file only lays them out, in the
    /// current language, rebuilt wholesale each time a screen opens so no
    /// label can keep a stale string. Nothing is drawn per frame and no
    /// string is built in a hot path: a results page is built once, at
    /// the moment it is asked for.
    ///
    /// Old matches are first-class and honest: the table, the
    /// round-by-round timeline and the economy curve are derivable from
    /// the old history and are shown for real; seconds-into-the-round
    /// and the kill distribution say "no per-hit recording" instead of
    /// drawing a plausible chart. Weapon names go through DisplayNames,
    /// every other word through Localization, and the charts are the
    /// original code-drawn meshes in Charts5 (plus HistoryChart for the
    /// training curve it already owned).
    /// </summary>
    public sealed class Results5 : MonoBehaviour
    {
        public Action RematchRequested;
        public Action MenuRequested;
        public Action StatisticsRequested;
        /// <summary>Where exports land and statistics read from: the
        /// human root in production, the probe sandbox in a probe. Set
        /// by MatchPresentation5; never guessed here.</summary>
        public string SaveRoot = "";

        private GameObject _canvas;
        private GameObject _roundRoot;
        private float _roundUntil;
        private GameObject _screenRoot;
        private bool _focusHeld;
        private MatchResultEntry5 _entry;
        private Text _exportLine;

        public bool ScreenOpen { get { return _screenRoot != null; } }
        public bool RoundPanelOpen
        {
            get { return _roundRoot != null && _roundRoot.activeSelf; }
        }

        private Transform CanvasRoot
        {
            get
            {
                if (_canvas == null)
                    _canvas = Ui5.Canvas("Results5 Canvas", transform);
                return _canvas.transform;
            }
        }

        private void Update()
        {
            if (_roundRoot != null && _roundRoot.activeSelf &&
                Time.unscaledTime >= _roundUntil)
                _roundRoot.SetActive(false);
            // A full-screen page owns the cursor while it is up. Checked,
            // not written blindly every frame.
            if (_screenRoot != null && Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public void CloseScreen()
        {
            if (_screenRoot != null) Destroy(_screenRoot);
            _screenRoot = null;
            _exportLine = null;
            if (_focusHeld)
            {
                GameState.ReleaseUiFocus();
                _focusHeld = false;
            }
        }

        public void HideRound()
        {
            if (_roundRoot != null) _roundRoot.SetActive(false);
        }

        private Transform NewScreen(string name)
        {
            CloseScreen();
            HideRound();
            _screenRoot = Ui5.Screen(CanvasRoot, name, 0.94f);
            if (!_focusHeld)
            {
                GameState.AcquireUiFocus();
                _focusHeld = true;
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return _screenRoot.transform;
        }

        // ---- round banner + brief panel -----------------------------------

        /// <summary>Shown for the configured round-end length (about five
        /// seconds by default, MatchConfig.RoundEndSeconds - the caller
        /// passes the live value, this screen owns no timer of its own).
        /// Non-interactive: the round-end walk keeps the cursor.</summary>
        public void ShowRound(RoundRecord record, Func<int, string> nameOf,
            int humanTeam, float seconds)
        {
            if (record == null) return;
            if (_roundRoot != null) Destroy(_roundRoot);
            RoundSummary5 summary = MatchAnalysis5.Summarize(record);
            Image panel = Ui5.Image("Results5 Round", CanvasRoot, Ui5.Panel,
                new Vector2(0f, 300f), new Vector2(860f, 330f));
            panel.raycastTarget = false;
            _roundRoot = panel.gameObject;
            bool won = record.WinnerTeam == humanTeam;
            Text banner = Ui5.KeyText(panel.transform,
                won ? "banner.round_won" : "banner.round_lost", 52,
                TextAnchor.MiddleCenter, new Vector2(0f, 122f),
                new Vector2(820f, 72f));
            banner.color = won ? ChartMesh5.Alpha : ChartMesh5.Bravo;
            Ui5.RawText("Subtitle", panel.transform,
                Localization.Format("common.round", record.RoundNumber) +
                "    " + ReasonText(record.Reason) + "    " +
                record.ScoreAlphaAfter + " : " + record.ScoreBravoAfter,
                24, TextAnchor.MiddleCenter, new Vector2(0f, 72f),
                new Vector2(820f, 38f));
            List<string> lines = new List<string>();
            lines.Add(Localization.Get("results.kill_board"));
            int shown = Mathf.Min(5, summary.Board.Count);
            for (int i = 0; i < shown; i++)
            {
                RoundPlayerLine line = summary.Board[i];
                lines.Add(Name(nameOf, line.PlayerId) + "    " +
                          Localization.Get("scoreboard.kills") + " " +
                          line.Kills + "    " +
                          Localization.Get("scoreboard.damage") + " " +
                          line.Damage);
            }
            if (summary.TopDamagePlayerId >= 0)
                lines.Add(Localization.Get("results.top_damage") + "  " +
                          Name(nameOf, summary.TopDamagePlayerId) + "  " +
                          summary.TopDamage);
            if (record.MvpPlayerId >= 0)
                lines.Add(Localization.Get("results.round_mvp") + "  " +
                          Name(nameOf, record.MvpPlayerId));
            Text body = Ui5.RawText("Body", panel.transform,
                string.Join("\n", lines.ToArray()), 23,
                TextAnchor.UpperCenter, new Vector2(0f, -52f),
                new Vector2(820f, 210f));
            body.lineSpacing = 1.3f;
            _roundUntil = Time.unscaledTime + Mathf.Max(0.5f, seconds);
        }

        // ---- match results ---------------------------------------------------

        public void ShowMatch(MatchResultEntry5 entry, int humanTeam)
        {
            if (entry == null || entry.Save == null) return;
            _entry = entry;
            MatchSaveData save = entry.Save;
            Transform root = NewScreen("Results5 Match");
            string titleKey = save.IsDraw ? "results.draw"
                : save.WinnerTeam == humanTeam ? "results.victory"
                : "results.defeat";
            Text title = Ui5.KeyText(root, titleKey, 56,
                TextAnchor.MiddleCenter, new Vector2(0f, 486f),
                new Vector2(1200f, 76f));
            title.color = save.WinnerTeam == humanTeam && !save.IsDraw
                ? ChartMesh5.Alpha : Color.white;
            PlayerResultLine5 mvp = null;
            List<PlayerResultLine5> lines = MatchAnalysis5.PlayerLines(save);
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].PlayerId == save.MvpPlayerId) mvp = lines[i];
            Ui5.RawText("Subtitle", root,
                Localization.Get("results.title") + "    " +
                DisplayNames.MapName(save.MapId) + "    " +
                Localization.Format("results.final_score", save.ScoreAlpha,
                    save.ScoreBravo) +
                (mvp != null
                    ? "    " + Localization.Get("results.mvp") + "  " +
                      mvp.DisplayName
                    : ""),
                25, TextAnchor.MiddleCenter, new Vector2(0f, 432f),
                new Vector2(1600f, 40f));

            BuildPlayerTable(root, lines);
            BuildTimeline(root, entry, lines);
            BuildEconomy(root, save);
            BuildDistribution(root, entry, lines);

            _exportLine = Ui5.RawText("ExportLine", root, "", 18,
                TextAnchor.MiddleCenter, new Vector2(0f, -432f),
                new Vector2(1700f, 30f));
            _exportLine.color = Ui5.Muted;
            Ui5.KeyButton(root, "Results5 Rematch", "results.rematch",
                new Vector2(-640f, -478f), new Vector2(280f, 62f),
                delegate { Fire(RematchRequested); }, 24);
            Ui5.KeyButton(root, "Results5 Statistics",
                "results.view_statistics", new Vector2(-320f, -478f),
                new Vector2(280f, 62f),
                delegate { Fire(StatisticsRequested); }, 24);
            Ui5.KeyButton(root, "Results5 ExportJson", "results.export_json",
                new Vector2(0f, -478f), new Vector2(280f, 62f),
                delegate { Export(true); }, 22);
            Ui5.KeyButton(root, "Results5 ExportCsv", "results.export_csv",
                new Vector2(320f, -478f), new Vector2(280f, 62f),
                delegate { Export(false); }, 22);
            Ui5.KeyButton(root, "Results5 Menu", "menu.return_to_menu",
                new Vector2(640f, -478f), new Vector2(280f, 62f),
                delegate { Fire(MenuRequested); }, 24);
        }

        private static void Fire(Action action)
        {
            if (action != null) action();
        }

        private void BuildPlayerTable(Transform root,
            List<PlayerResultLine5> lines)
        {
            // x centre and width per column, one table for both teams with
            // the team colour on the name: ten rows a player can compare
            // across, not two half tables.
            string[] headers =
            {
                "scoreboard.player", "scoreboard.kills", "scoreboard.deaths",
                "scoreboard.assists", "scoreboard.adr", "results.headshot_rate",
                "results.first_kills", "results.clutches", "scoreboard.plants",
                "scoreboard.defuses"
            };
            float[] centres =
                { -720f, -470f, -380f, -290f, -160f, 30f, 220f, 410f, 580f, 730f };
            float[] widths =
                { 360f, 90f, 90f, 90f, 150f, 170f, 150f, 190f, 130f, 160f };
            for (int c = 0; c < headers.Length; c++)
            {
                Text head = Ui5.KeyText(root, headers[c], 19,
                    c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter,
                    new Vector2(centres[c], 388f), new Vector2(widths[c], 32f));
                head.color = Ui5.Muted;
            }
            List<PlayerResultLine5> ordered = new List<PlayerResultLine5>(lines);
            ordered.Sort(delegate(PlayerResultLine5 a, PlayerResultLine5 b)
            {
                int byTeam = a.Team.CompareTo(b.Team);
                if (byTeam != 0) return byTeam;
                int byKills = b.Kills.CompareTo(a.Kills);
                return byKills != 0 ? byKills
                    : b.DamageDealt.CompareTo(a.DamageDealt);
            });
            float y = 352f;
            for (int i = 0; i < ordered.Count && i < 12; i++)
            {
                PlayerResultLine5 p = ordered[i];
                if (p.IsHuman)
                {
                    Image back = Ui5.Image("HumanRow", root,
                        new Color(0.05f, 0.35f, 0.33f, 0.55f),
                        new Vector2(0f, y), new Vector2(1760f, 32f));
                    back.raycastTarget = false;
                }
                string[] cells =
                {
                    p.DisplayName + (p.IsHuman
                        ? "  (" + Localization.Get("common.you") + ")" : ""),
                    p.Kills.ToString(), p.Deaths.ToString(),
                    p.Assists.ToString(), p.Adr.ToString("0.0"),
                    p.HeadshotRate >= 0f
                        ? (p.HeadshotRate * 100f).ToString("0") + "%" : "—",
                    p.FirstKills.ToString(),
                    p.ClutchWins + " / " + p.ClutchAttempts +
                        (p.BestClutch > 0 ? "  (1v" + p.BestClutch + ")" : ""),
                    p.Plants.ToString(), p.Defuses.ToString()
                };
                for (int c = 0; c < cells.Length; c++)
                {
                    Text cell = Ui5.RawText("Cell", root, cells[c], 21,
                        c == 0 ? TextAnchor.MiddleLeft
                            : TextAnchor.MiddleCenter,
                        new Vector2(centres[c], y),
                        new Vector2(widths[c], 32f));
                    if (c == 0)
                        cell.color = p.Team == (int)MatchTeam.Alpha
                            ? ChartMesh5.Alpha : ChartMesh5.Bravo;
                }
                y -= 32f;
            }
        }

        private void BuildTimeline(Transform root, MatchResultEntry5 entry,
            List<PlayerResultLine5> lines)
        {
            Ui5.KeyText(root, "results.timeline", 24, TextAnchor.MiddleLeft,
                new Vector2(-640f, -6f), new Vector2(560f, 36f));
            Dictionary<int, string> names = new Dictionary<int, string>();
            for (int i = 0; i < lines.Count; i++)
                names[lines[i].PlayerId] = lines[i].DisplayName;
            List<TimelineEntry5> timeline = MatchAnalysis5.Timeline(entry);
            List<string> text = new List<string>();
            for (int i = 0; i < timeline.Count; i++)
            {
                TimelineEntry5 e = timeline[i];
                string at = e.RoundSeconds >= 0f
                    ? "  " + e.RoundSeconds.ToString("0.0") + "s" : "";
                switch (e.Kind)
                {
                    case TimelineKind5.RoundResult:
                        text.Add(Localization.Format("common.round",
                                     e.RoundNumber) + "  " +
                                 DisplayNames.TeamName((MatchTeam)
                                     Mathf.Clamp(e.WinnerTeam, 0, 1)) + "  " +
                                 ReasonText(e.Reason) + "  " +
                                 e.ScoreAlphaAfter + " : " + e.ScoreBravoAfter +
                                 (e.IsOvertime
                                     ? "  " + Localization.Get("hud.overtime")
                                     : ""));
                        break;
                    case TimelineKind5.Kill:
                        text.Add("    " + NameOf(names, e.PlayerId) + "  [" +
                                 DeathRecapLogic5.WeaponText(e.WeaponId) +
                                 (e.Headshot
                                     ? " " + Localization.Get("hud.headshot")
                                     : "") + "]  " +
                                 NameOf(names, e.OtherId) + at);
                        break;
                    case TimelineKind5.Planted:
                        text.Add("    " + Localization.Get(e.Site == 1
                                     ? "banner.device_planted_b"
                                     : "banner.device_planted_a") + "  " +
                                 NameOf(names, e.PlayerId) + at);
                        break;
                    case TimelineKind5.Defused:
                        text.Add("    " +
                                 Localization.Get("banner.device_defused") +
                                 "  " + NameOf(names, e.PlayerId) + at);
                        break;
                    default:
                        text.Add("    " +
                                 Localization.Get("banner.device_detonated") +
                                 at);
                        break;
                }
            }
            if (!entry.HasRecording)
                text.Add(Localization.Get("results.no_recording"));
            ScrollText(root, "Timeline", new Vector2(-640f, -205f),
                new Vector2(580f, 350f), text, 19);
        }

        private void BuildEconomy(Transform root, MatchSaveData save)
        {
            Ui5.KeyText(root, "results.economy", 24, TextAnchor.MiddleLeft,
                new Vector2(-40f, -6f), new Vector2(500f, 36f));
            int[] alpha = MatchAnalysis5.TeamRoundStartCredits(save,
                (int)MatchTeam.Alpha);
            int[] bravo = MatchAnalysis5.TeamRoundStartCredits(save,
                (int)MatchTeam.Bravo);
            LineChart5 chart = LineChart5.Create(root, new Vector2(-40f, -170f),
                new Vector2(520f, 260f));
            chart.SetData(MatchAnalysis5.AsFloats(alpha),
                MatchAnalysis5.AsFloats(bravo));
            Text legend = Ui5.RawText("EconomyLegend", root,
                DisplayNames.TeamName(MatchTeam.Alpha) + "    " +
                DisplayNames.TeamName(MatchTeam.Bravo) + "\n" +
                Localization.Get("results.round_start_credits") + "    " +
                Localization.Get("common.total") + " " +
                chart.MaxValue.ToString("0"),
                18, TextAnchor.UpperCenter, new Vector2(-40f, -340f),
                new Vector2(520f, 70f));
            legend.color = Ui5.Muted;
        }

        private void BuildDistribution(Transform root, MatchResultEntry5 entry,
            List<PlayerResultLine5> lines)
        {
            Ui5.RawText("DistributionTitle", root,
                Localization.Get("results.kill_distribution") + "  (" +
                Localization.Get("common.you") + ")",
                24, TextAnchor.MiddleLeft, new Vector2(620f, -6f),
                new Vector2(560f, 36f));
            PlayerResultLine5 human = null;
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].IsHuman) human = lines[i];
            KillDistribution5 distribution = human != null
                ? MatchAnalysis5.KillDistribution(entry.Recording,
                    human.PlayerId)
                : new KillDistribution5();
            if (!distribution.HasData)
            {
                Text none = Ui5.RawText("DistributionNone", root,
                    Localization.Get(entry.HasRecording
                        ? "common.no_data" : "results.no_recording"),
                    20, TextAnchor.MiddleCenter, new Vector2(620f, -180f),
                    new Vector2(560f, 90f));
                none.color = Ui5.Muted;
                return;
            }
            Ui5.KeyText(root, "results.kills_by_distance", 19,
                TextAnchor.MiddleLeft, new Vector2(620f, -44f),
                new Vector2(560f, 30f));
            BarChart5 distance = BarChart5.Create(root,
                new Vector2(620f, -130f), new Vector2(560f, 140f));
            distance.SetData(distribution.Distance, ChartMesh5.Alpha);
            string[] buckets = { "0-5", "5-10", "10-20", "20-30", "30+" };
            for (int i = 0; i < buckets.Length; i++)
                Ui5.RawText("Bucket", root,
                    buckets[i] + "m\n" + distribution.Distance[i], 17,
                    TextAnchor.UpperCenter,
                    new Vector2(620f - 280f + 112f * (i + 0.5f), -222f),
                    new Vector2(110f, 52f));
            Ui5.KeyText(root, "results.kills_by_zone", 19,
                TextAnchor.MiddleLeft, new Vector2(620f, -268f),
                new Vector2(560f, 30f));
            BarChart5 zones = BarChart5.Create(root, new Vector2(620f, -332f),
                new Vector2(560f, 100f));
            zones.SetData(distribution.Zones, ChartMesh5.Bravo);
            string[] zoneKeys = { "buy.head", "buy.body", "buy.legs" };
            for (int i = 0; i < zoneKeys.Length; i++)
                Ui5.RawText("Zone", root,
                    Localization.Get(zoneKeys[i]) + "  " +
                    distribution.Zones[i], 17, TextAnchor.MiddleCenter,
                    new Vector2(620f - 280f + 186.7f * (i + 0.5f), -400f),
                    new Vector2(180f, 28f));
        }

        private void Export(bool json)
        {
            if (_entry == null || string.IsNullOrEmpty(SaveRoot)) return;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff");
            string path = Path.Combine(SaveRoot, "exports",
                "match-" + _entry.Save.Seed + "-" + stamp +
                (json ? ".json" : ".csv"));
            for (int n = 2; File.Exists(path); n++)
                path = Path.Combine(SaveRoot, "exports",
                    "match-" + _entry.Save.Seed + "-" + stamp + "-" + n +
                    (json ? ".json" : ".csv"));
            string contents = json
                ? MatchExportLogic5.ToJson(_entry,
                    DateTime.UtcNow.ToString("o"))
                : MatchExportLogic5.ToCsv(_entry);
            string error;
            bool ok = SaveStore.WriteAtomic(path, contents, out error);
            if (_exportLine != null)
                _exportLine.text = ok
                    ? Localization.Format("results.exported", path)
                    : Localization.Format("results.export_failed", error);
            GameLog.Info("results", (ok ? "exported " : "export failed ") +
                                   path);
        }

        // ---- statistics --------------------------------------------------------

        /// <summary>Match history and training history on one page.
        /// Training records are read from the same root through
        /// HistoryStore.LoadFrom, so a sandboxed probe reads its own
        /// empty history, never the human's.</summary>
        public void ShowStatistics(List<MatchResultEntry5> entries,
            Action onBack)
        {
            Transform root = NewScreen("Results5 Statistics");
            Ui5.KeyText(root, "stats.title", 48, TextAnchor.MiddleCenter,
                new Vector2(0f, 486f), new Vector2(1000f, 68f));
            MatchStatistics5 stats = MatchAnalysis5.Aggregate(entries);
            if (stats.Matches == 0)
            {
                Ui5.KeyText(root, "stats.no_data", 26, TextAnchor.MiddleCenter,
                    new Vector2(-450f, 300f), new Vector2(820f, 60f));
            }
            else
            {
                List<string> summary = new List<string>
                {
                    Localization.Get("stats.matches") + "  " + stats.Matches +
                        "    " + Localization.Get("stats.wins") + "  " +
                        stats.Wins + "    " +
                        Localization.Get("stats.win_rate") + "  " +
                        (stats.WinRate >= 0f
                            ? (stats.WinRate * 100f).ToString("0") + "%"
                            : "—"),
                    "K / D / A  " + stats.Kills + " / " + stats.Deaths +
                        " / " + stats.Assists + "    " +
                        Localization.Get("scoreboard.adr") + "  " +
                        stats.Adr.ToString("0.0"),
                    Localization.Get("results.headshot_rate") + "  " +
                        (stats.HeadshotRate >= 0f
                            ? (stats.HeadshotRate * 100f).ToString("0") + "%"
                            : "—") + "    " +
                        Localization.Get("results.first_kills") + "  " +
                        stats.FirstKills,
                    Localization.Get("results.clutches") + "  " +
                        stats.ClutchWins + " / " + stats.ClutchAttempts +
                        "    " + Localization.Get("scoreboard.plants") +
                        "  " + stats.Plants + "    " +
                        Localization.Get("scoreboard.defuses") + "  " +
                        stats.Defuses,
                    Localization.Get("stats.rounds") + "  " +
                        stats.RoundsWon + " / " + stats.RoundsPlayed +
                        "    " + Localization.Get("stats.recorded_matches") +
                        "  " + stats.RecordedMatches + " / " + stats.Matches
                };
                Text body = Ui5.RawText("StatsSummary", root,
                    string.Join("\n", summary.ToArray()), 25,
                    TextAnchor.UpperLeft, new Vector2(-450f, 330f),
                    new Vector2(860f, 190f));
                body.lineSpacing = 1.4f;
            }

            Ui5.KeyText(root, "stats.match_history", 24,
                TextAnchor.MiddleLeft, new Vector2(-450f, 196f),
                new Vector2(860f, 36f));
            List<string> history = new List<string>();
            List<float> adrTrend = new List<float>();
            if (entries != null)
                for (int i = 0; i < entries.Count; i++)
                {
                    PlayerResultLine5 human =
                        MatchAnalysis5.HumanLine(entries[i].Save);
                    if (human != null) adrTrend.Add(human.Adr);
                }
            if (entries != null)
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    MatchSaveData save = entries[i].Save;
                    PlayerResultLine5 human = MatchAnalysis5.HumanLine(save);
                    if (save == null || human == null) continue;
                    string result = save.IsDraw
                        ? Localization.Get("results.draw")
                        : save.WinnerTeam == human.Team
                            ? Localization.Get("results.victory")
                            : Localization.Get("results.defeat");
                    history.Add(ShortDate(save.SavedAtIso) + "  " +
                                DisplayNames.MapName(save.MapId) + "  " +
                                save.ScoreAlpha + " : " + save.ScoreBravo +
                                "  " + result + "  " + human.Kills + "/" +
                                human.Deaths + "/" + human.Assists + "  " +
                                Localization.Get("scoreboard.adr") + " " +
                                human.Adr.ToString("0.0") +
                                (entries[i].HasRecording ? "" : "  ·"));
                }
            if (history.Count == 0)
                history.Add(Localization.Get("menu.no_history"));
            ScrollText(root, "MatchHistory", new Vector2(-450f, -60f),
                new Vector2(860f, 470f), history, 20);
            Text note = Ui5.KeyText(root, "stats.unrecorded_note", 16,
                TextAnchor.MiddleLeft, new Vector2(-450f, -322f),
                new Vector2(860f, 30f));
            note.color = Ui5.Muted;

            Ui5.KeyText(root, "stats.adr_trend", 24, TextAnchor.MiddleLeft,
                new Vector2(560f, 410f), new Vector2(640f, 36f));
            LineChart5 adr = LineChart5.Create(root, new Vector2(560f, 290f),
                new Vector2(640f, 200f));
            adr.SetData(adrTrend.ToArray(), null);

            Ui5.KeyText(root, "stats.training", 24, TextAnchor.MiddleLeft,
                new Vector2(560f, 150f), new Vector2(640f, 36f));
            List<SessionRecord> sessions = TrainingSessions();
            if (sessions.Count == 0)
            {
                Text none = Ui5.KeyText(root, "menu.no_history", 20,
                    TextAnchor.MiddleCenter, new Vector2(560f, 40f),
                    new Vector2(640f, 50f));
                none.color = Ui5.Muted;
            }
            else
            {
                List<float> scores = new List<float>();
                int from = Mathf.Max(0, sessions.Count - 30);
                for (int i = from; i < sessions.Count; i++)
                    scores.Add(sessions[i].score);
                HistoryChart chart = HistoryChart.Create(root,
                    new Vector2(560f, 30f), new Vector2(640f, 190f));
                chart.SetData(scores.ToArray(), ChartMesh5.Alpha, true);
                List<string> recent = new List<string>();
                for (int i = sessions.Count - 1;
                     i >= 0 && recent.Count < 6; i--)
                {
                    SessionRecord s = sessions[i];
                    recent.Add(HistoryLogic.DisplayTime(s.timestampUtc) +
                               "  " + TrainingModeText(s) + "  " + s.score +
                               "  " + Localization.Get("scoreboard.kills") +
                               " " + s.kills +
                               (s.accuracy >= 0f
                                   ? "  " +
                                     Localization.Get("results.accuracy") +
                                     " " + (s.accuracy * 100f).ToString("0") +
                                     "%"
                                   : ""));
                }
                Text body = Ui5.RawText("TrainingRecent", root,
                    string.Join("\n", recent.ToArray()), 19,
                    TextAnchor.UpperLeft, new Vector2(560f, -190f),
                    new Vector2(640f, 220f));
                body.lineSpacing = 1.35f;
            }

            Ui5.KeyButton(root, "Statistics5 Back", "common.back",
                new Vector2(0f, -478f), new Vector2(300f, 62f),
                delegate
                {
                    if (onBack != null) onBack();
                    else CloseScreen();
                }, 24);
        }

        private List<SessionRecord> TrainingSessions()
        {
            if (string.IsNullOrEmpty(SaveRoot))
                return new List<SessionRecord>();
            HistoryFile file = HistoryStore.LoadFrom(
                Path.Combine(SaveRoot, "history.json"));
            return file != null && file.sessions != null
                ? file.sessions : new List<SessionRecord>();
        }

        private static string TrainingModeText(SessionRecord record)
        {
            if (record.modeId >= 0 && record.modeId <= 5)
                return DisplayNames.ModeName((TrainingModeId)record.modeId);
            return Localization.Get("common.no_data");
        }

        private static string ShortDate(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "—";
            return iso.Length >= 16
                ? iso.Substring(0, 10) + " " + iso.Substring(11, 5)
                : iso;
        }

        // ---- shared -------------------------------------------------------------

        public static string ReasonText(MatchRoundEndReason reason)
        {
            switch (reason)
            {
                case MatchRoundEndReason.Detonation:
                    return Localization.Get("results.reason_detonation");
                case MatchRoundEndReason.Defused:
                    return Localization.Get("results.reason_defused");
                case MatchRoundEndReason.DefendersEliminated:
                    return Localization.Get("results.reason_defenders_out");
                case MatchRoundEndReason.AttackersEliminated:
                    return Localization.Get("results.reason_attackers_out");
                case MatchRoundEndReason.TimeExpired:
                    return Localization.Get("results.reason_time");
                default:
                    return Localization.Get("results.reason_forced");
            }
        }

        private static string Name(Func<int, string> nameOf, int id)
        {
            string name = nameOf != null ? nameOf(id) : null;
            return string.IsNullOrEmpty(name) ? "—" : name;
        }

        private static string NameOf(Dictionary<int, string> names, int id)
        {
            string name;
            if (id < 0) return Localization.Get("weapon.device");
            return names.TryGetValue(id, out name) ? name : "—";
        }

        /// <summary>A vertical scroll of plain lines, content anchored to
        /// the top so the first line is the first line at any height.</summary>
        private static void ScrollText(Transform parent, string name,
            Vector2 position, Vector2 size, List<string> lines, int fontSize)
        {
            RectTransform rootRect = Ui5.Rect(name, parent);
            Ui5.Place(rootRect, position, size);
            Image background = rootRect.gameObject.AddComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.18f);
            RectTransform viewport = Ui5.Rect("Viewport", rootRect);
            Ui5.Stretch(viewport);
            Image mask = viewport.gameObject.AddComponent<Image>();
            mask.color = new Color(1f, 1f, 1f, 0.01f);
            viewport.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            RectTransform content = Ui5.Rect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            float lineHeight = fontSize * 1.45f;
            float height = Mathf.Max(size.y, lines.Count * lineHeight + 16f);
            content.sizeDelta = new Vector2(0f, height);
            RectTransform textRect = Ui5.Rect("Text", content);
            textRect.anchorMin = new Vector2(0f, 1f);
            textRect.anchorMax = new Vector2(1f, 1f);
            textRect.pivot = new Vector2(0.5f, 1f);
            textRect.anchoredPosition = new Vector2(0f, -8f);
            textRect.sizeDelta = new Vector2(-24f, height - 16f);
            Text text = textRect.gameObject.AddComponent<Text>();
            text.font = Ui5.Font;
            text.fontSize = Mathf.Max(10,
                Mathf.RoundToInt(fontSize * Ui5.FontScale));
            text.alignment = TextAnchor.UpperLeft;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.45f;
            text.text = string.Join("\n", lines.ToArray());
            ScrollRect scroll = rootRect.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 40f;
            scroll.movementType = ScrollRect.MovementType.Clamped;
        }
    }
}
