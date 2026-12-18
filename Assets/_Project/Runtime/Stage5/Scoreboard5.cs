using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// One scoreboard row AFTER the fairness cut. The model DTO
    /// (MatchStateMachine.ScoreboardFor) still carries enemy Health
    /// even though no UI drew it (audit 2.4); this row is built from
    /// PlayerState directly so the cut happens in the data, not in
    /// the painting: an enemy row has Health -1, Credits -1, no
    /// weapon, no armour and no device unless the match config
    /// explicitly shows enemy equipment, and the only way past that
    /// is debugFull, which the HUD only passes in a debug build with
    /// the debug setting on. What both sides always get is what the
    /// kill feed already told everyone: name, alive, K/D/A, ADR.
    /// </summary>
    public struct ScoreRow5
    {
        public int PlayerId;
        public string DisplayName;
        public MatchTeam Team;
        public MatchSide Side;
        public bool IsHuman;
        public bool Alive;
        public int Kills, Deaths, Assists;
        public float Adr;
        public int Health;          // -1 = not yours to know
        public int Credits;         // -1 = hidden
        public int RoundStartCredits;
        public string WeaponId;     // "" = hidden
        public int ArmorKindValue;  // -1 = hidden
        public int ArmorValue;
        public bool HasDevice;
    }

    public static class ScoreRows5
    {
        public static void Fill(IList<PlayerState> players, MatchTeam viewer,
            Func<PlayerState, float> adr, bool showEnemyEquipment,
            bool showEnemyRoundStartCredits, bool debugFull,
            List<ScoreRow5> output)
        {
            output.Clear();
            if (players == null) return;
            for (int i = 0; i < players.Count; i++)
            {
                PlayerState p = players[i];
                bool ally = p.Team == viewer || debugFull;
                ScoreRow5 row = new ScoreRow5
                {
                    PlayerId = p.PlayerId,
                    DisplayName = p.DisplayName,
                    Team = p.Team,
                    Side = p.Side,
                    IsHuman = p.IsHuman,
                    Alive = p.Alive,
                    Kills = p.Kills,
                    Deaths = p.Deaths,
                    Assists = p.Assists,
                    Adr = adr != null ? adr(p) : 0f,
                    Health = -1,
                    Credits = -1,
                    RoundStartCredits = -1,
                    WeaponId = "",
                    ArmorKindValue = -1,
                    ArmorValue = -1,
                    HasDevice = false
                };
                if (ally)
                {
                    row.Health = p.Health;
                    row.Credits = p.Credits;
                    row.RoundStartCredits = p.RoundStartCredits;
                }
                else if (showEnemyRoundStartCredits)
                    row.RoundStartCredits = p.RoundStartCredits;
                if (ally || showEnemyEquipment)
                {
                    row.WeaponId = p.BestWeaponId ?? "";
                    row.ArmorKindValue = (int)p.Armor;
                    row.ArmorValue = p.ArmorValue;
                    row.HasDevice = p.HasDevice;
                }
                output.Add(row);
            }
        }
    }

    /// <summary>
    /// Hold-Tab scoreboard: both teams with K/D/A, ADR and weapon /
    /// armour pictograms (enemy equipment only when the match config
    /// allows it - today it does not, so those cells stay empty rather
    /// than lying), own credits, score and sides on top, and the round
    /// history strip underneath: one cell a round, coloured by winner,
    /// icon by how it ended (elimination / detonation / defuse /
    /// timeout). Rebuilt on a cheap hash of the visible numbers, not
    /// every frame Tab is down - the old board rebuilt its DTO and
    /// strings per Update.
    /// </summary>
    public sealed class Scoreboard5
    {
        private sealed class RowUi
        {
            public RectTransform Root;
            public Image Back;
            public Text Name, Kda, Adr, Credits;
            public Image Weapon, Armor, Device;
        }

        private RectTransform _root;
        private Text _title, _allyHead, _enemyHead, _columns, _legend;
        private readonly List<RowUi> _rows = new List<RowUi>();
        private readonly List<Image> _historyCells = new List<Image>();
        private readonly List<Image> _historyIcons = new List<Image>();
        private readonly List<Text> _historyNumbers = new List<Text>();
        private readonly List<ScoreRow5> _data = new List<ScoreRow5>();
        private int _hash = int.MinValue;
        private bool _textsDirty = true;

        public bool Visible { get { return _root != null && _root.gameObject.activeSelf; } }

        public void Build(Transform parent)
        {
            _root = Hud5Ui.Rect("Scoreboard5", parent,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 16f),
                new Vector2(1020f, 720f));
            Image back = _root.gameObject.AddComponent<Image>();
            back.color = Hud5Ui.PanelStrong;
            back.raycastTarget = false;
            _title = Hud5Ui.Label("Title", _root, new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -18f),
                new Vector2(960f, 58f), 40, TextAnchor.MiddleCenter,
                Hud5Ui.Ink, true);
            _columns = Hud5Ui.Label("Columns", _root, new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(36f, -84f),
                new Vector2(960f, 30f), 20, TextAnchor.MiddleLeft,
                Hud5Ui.Muted, false);
            _allyHead = Head(-122f, Hud5Ui.Ally);
            _enemyHead = Head(-404f, Hud5Ui.Enemy);
            for (int i = 0; i < 16; i++) _rows.Add(MakeRow());
            for (int i = 0; i < 40; i++)
            {
                Image cell = Hud5Ui.PanelImage("Round" + i, _root,
                    new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(36f + i * 24f, 26f), new Vector2(21f, 46f),
                    Hud5Ui.Dead);
                Image icon = Hud5Ui.Icon("How", cell.transform,
                    new Vector2(0.5f, 0.5f), new Vector2(0f, 8f),
                    new Vector2(16f, 16f), Icons5.Cross, Hud5Ui.Ink);
                Text number = Hud5Ui.Label("N", cell.transform,
                    new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 1f), new Vector2(24f, 18f), 14,
                    TextAnchor.MiddleCenter, Hud5Ui.Ink, true);
                cell.gameObject.SetActive(false);
                _historyCells.Add(cell);
                _historyIcons.Add(icon);
                _historyNumbers.Add(number);
            }
            _legend = Hud5Ui.Label("HistoryLegend", _root,
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(36f, 2f), new Vector2(960f, 22f), 16,
                TextAnchor.MiddleLeft, Hud5Ui.Muted, false);
            _root.gameObject.SetActive(false);
        }

        private Text Head(float y, Color color)
        {
            return Hud5Ui.Label("Team", _root, new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(36f, y),
                new Vector2(700f, 36f), 26, TextAnchor.MiddleLeft,
                color, true);
        }

        private RowUi MakeRow()
        {
            RowUi row = new RowUi();
            row.Root = Hud5Ui.Rect("Row", _root, new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -160f), new Vector2(960f, 42f));
            row.Back = row.Root.gameObject.AddComponent<Image>();
            row.Back.color = new Color(1f, 1f, 1f, 0.05f);
            row.Back.raycastTarget = false;
            row.Name = Cell(row.Root, 14f, 300f, 24, TextAnchor.MiddleLeft, true);
            row.Weapon = Hud5Ui.Icon("Weapon", row.Root, new Vector2(0f, 0.5f),
                new Vector2(392f, 0f), new Vector2(104f, 32f),
                Icons5.Weapon(ItemIds.Vandal), Hud5Ui.Ink);
            row.Armor = Hud5Ui.Icon("Armor", row.Root, new Vector2(0f, 0.5f),
                new Vector2(478f, 0f), new Vector2(26f, 30f),
                Icons5.ArmorHeavy, Hud5Ui.Accent);
            row.Device = Hud5Ui.Icon("Device", row.Root, new Vector2(0f, 0.5f),
                new Vector2(516f, 0f), new Vector2(24f, 24f),
                Icons5.Device, Hud5Ui.Device);
            row.Kda = Cell(row.Root, 548f, 170f, 24, TextAnchor.MiddleCenter, false);
            row.Adr = Cell(row.Root, 726f, 100f, 24, TextAnchor.MiddleCenter, false);
            row.Credits = Cell(row.Root, 834f, 112f, 24, TextAnchor.MiddleRight, false);
            row.Root.gameObject.SetActive(false);
            return row;
        }

        private static Text Cell(Transform parent, float x, float width,
            int size, TextAnchor alignment, bool bold)
        {
            return Hud5Ui.Label("Cell", parent, new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f), new Vector2(x, 0f),
                new Vector2(width, 38f), size, alignment, Hud5Ui.Ink, bold);
        }

        public void RefreshTexts() { _textsDirty = true; _hash = int.MinValue; }

        public void Hide()
        {
            if (_root != null) _root.gameObject.SetActive(false);
            _hash = int.MinValue;
        }

        public void Tick(MatchMode mode, bool held)
        {
            if (!held || mode == null || mode.Match == null)
            {
                Hide();
                return;
            }
            MatchStateMachine match = mode.Match;
            // Debug full information only in a debug build, whatever a
            // saved setting says.
            bool debugFull = Debug.isDebugBuild &&
                             match.Settings.DebugFullInformation;
            ScoreRows5.Fill(match.Players,
                mode.Human != null ? mode.Human.Team : MatchTeam.Alpha,
                delegate(PlayerState p) { return match.Adr(p); },
                match.Config.ShowEnemyCurrentEquipment,
                match.Config.ShowEnemyRoundStartCredits,
                debugFull, _data);
            int hash = Hash(match);
            _root.gameObject.SetActive(true);
            if (hash == _hash && !_textsDirty) return;
            _hash = hash;
            _textsDirty = false;
            Draw(mode, match);
        }

        private int Hash(MatchStateMachine match)
        {
            unchecked
            {
                int h = match.Score(MatchTeam.Alpha) * 131 +
                        match.Score(MatchTeam.Bravo) * 17 +
                        match.RoundNumber * 7 + match.History.Count;
                for (int i = 0; i < _data.Count; i++)
                {
                    ScoreRow5 r = _data[i];
                    h = h * 31 + r.Kills * 3 + r.Deaths * 5 + r.Assists +
                        (r.Alive ? 1 : 0) + r.Credits + r.ArmorValue +
                        Mathf.RoundToInt(r.Adr * 10f) +
                        (r.WeaponId != null ? r.WeaponId.Length * 13 : 0) +
                        (r.HasDevice ? 101 : 0);
                }
                return h;
            }
        }

        private void Draw(MatchMode mode, MatchStateMachine match)
        {
            PlayerState human = mode.Human;
            MatchSide allySide = human != null ? human.Side : MatchSide.Attack;
            Hud5Ui.SetText(_title,
                DisplayNames.MapName(match.Settings.MapId) + "   " +
                match.Score(MatchTeam.Alpha) + " : " +
                match.Score(MatchTeam.Bravo) + "   " +
                Localization.Format("common.round", match.RoundNumber) +
                (match.IsOvertime
                    ? "   " + Localization.Get("phase.overtime") : ""));
            Hud5Ui.SetText(_columns,
                Localization.Get("scoreboard.player") +
                "                              " +
                Localization.Get("scoreboard.weapon") + "        " +
                Localization.Get("scoreboard.kda") + "        " +
                Localization.Get("scoreboard.adr") + "      " +
                Localization.Get("scoreboard.credits"));
            Hud5Ui.SetText(_allyHead,
                DisplayNames.TeamName(MatchTeam.Alpha) + " · " +
                DisplayNames.SideName(allySide));
            Hud5Ui.SetText(_enemyHead,
                DisplayNames.TeamName(MatchTeam.Bravo) + " · " +
                DisplayNames.SideName(MatchSides.Other(allySide)));
            Hud5Ui.SetText(_legend,
                Localization.Get("scoreboard.history_legend"));

            int used = 0;
            used = DrawTeam(MatchTeam.Alpha, -162f, used);
            used = DrawTeam(MatchTeam.Bravo, -444f, used);
            for (int i = used; i < _rows.Count; i++)
                _rows[i].Root.gameObject.SetActive(false);

            for (int i = 0; i < _historyCells.Count; i++)
            {
                bool shown = i < match.History.Count;
                _historyCells[i].gameObject.SetActive(shown);
                if (!shown) continue;
                RoundRecord round = match.History[i];
                bool won = round.WinnerTeam == (int)MatchTeam.Alpha;
                _historyCells[i].color = Hud5Ui.WithAlpha(
                    won ? Hud5Ui.Ally : Hud5Ui.Enemy, 0.75f);
                switch (RoundReason5.IconFamily(round.Reason))
                {
                    case 1: _historyIcons[i].sprite = Icons5.Device; break;
                    case 2: _historyIcons[i].sprite = Icons5.ArmorHeavy; break;
                    case 3: _historyIcons[i].sprite = Icons5.Clock; break;
                    case 4: _historyIcons[i].sprite = Icons5.Ring; break;
                    default: _historyIcons[i].sprite = Icons5.Cross; break;
                }
                Hud5Ui.SetText(_historyNumbers[i],
                    round.RoundNumber.ToString());
            }
        }

        private int DrawTeam(MatchTeam team, float top, int used)
        {
            int line = 0;
            for (int i = 0; i < _data.Count && used < _rows.Count; i++)
            {
                ScoreRow5 data = _data[i];
                if (data.Team != team) continue;
                RowUi row = _rows[used++];
                row.Root.gameObject.SetActive(true);
                row.Root.anchoredPosition =
                    new Vector2(30f, top - line * 46f);
                line++;
                row.Back.color = data.IsHuman
                    ? new Color(0.16f, 0.78f, 0.72f, 0.22f)
                    : new Color(1f, 1f, 1f, 0.05f);
                Color ink = data.Alive ? Hud5Ui.Ink : Hud5Ui.Muted;
                Hud5Ui.SetText(row.Name, data.DisplayName +
                    (data.Alive ? "" : "  " +
                        Localization.Get("common.dead")));
                row.Name.color = ink;
                row.Weapon.gameObject.SetActive(
                    !string.IsNullOrEmpty(data.WeaponId));
                if (!string.IsNullOrEmpty(data.WeaponId))
                {
                    row.Weapon.sprite = Icons5.Weapon(data.WeaponId);
                    row.Weapon.color = ink;
                }
                row.Armor.gameObject.SetActive(data.ArmorKindValue > 0);
                if (data.ArmorKindValue > 0)
                    row.Armor.sprite = data.ArmorKindValue >= 2
                        ? Icons5.ArmorHeavy : Icons5.ArmorLight;
                row.Device.gameObject.SetActive(data.HasDevice);
                Hud5Ui.SetText(row.Kda, data.Kills + " / " + data.Deaths +
                    " / " + data.Assists);
                row.Kda.color = ink;
                Hud5Ui.SetText(row.Adr, data.Adr.ToString("0.0"));
                row.Adr.color = ink;
                Hud5Ui.SetText(row.Credits, data.Credits >= 0
                    ? data.Credits.ToString()
                    : Localization.Get("scoreboard.hidden"));
                row.Credits.color = ink;
            }
            return used;
        }
    }
}
