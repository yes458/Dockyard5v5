using System;
using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;

namespace FpsTraining.Match
{
    /// <summary>
    /// The one state machine's phases. Legal moves, and no others:
    /// Setup -&gt; BuyPhase -&gt; RoundLive -&gt; RoundEnd -&gt; BuyPhase,
    /// Halftime or MatchEnd; Halftime -&gt; BuyPhase. A settled round
    /// can never re-enter RoundLive, and MatchEnd is final.
    /// </summary>
    public enum MatchPhase
    {
        Setup = 0,
        BuyPhase = 1,
        RoundLive = 2,
        RoundEnd = 3,
        Halftime = 4,
        MatchEnd = 5
    }

    /// <summary>
    /// Why a round ended, in same-tick adjudication priority order.
    /// Events submitted between ticks are judged before the clocks
    /// advance, so a defuse reported before the detonation boundary
    /// beats the boundary; events that are all true in the same batch
    /// resolve by this table and only one settlement is ever committed:
    /// detonation, defuse, defenders eliminated, attackers eliminated
    /// unplanted, timeout unplanted. Attackers eliminated with the
    /// device planted is deliberately not an ending.
    /// </summary>
    public enum MatchRoundEndReason
    {
        Detonation = 0,
        Defused = 1,
        DefendersEliminated = 2,
        AttackersEliminated = 3,
        TimeExpired = 4,
        /// <summary>Debug force-win. Income follows the score, with no
        /// plant or timeout branch invented for it.</summary>
        Forced = 5
    }

    public static class MatchRoundEndReasons
    {
        public static RoundEndReason ToMapReason(MatchRoundEndReason reason)
        {
            switch (reason)
            {
                case MatchRoundEndReason.Detonation:
                    return RoundEndReason.Detonation;
                case MatchRoundEndReason.Defused:
                    return RoundEndReason.Defused;
                case MatchRoundEndReason.TimeExpired:
                    return RoundEndReason.TimeExpired;
                default:
                    return RoundEndReason.Elimination;
            }
        }
    }

    /// <summary>One kill, stamped with the match tick and a monotone
    /// event sequence so same-tick kills still have a stable feed
    /// order. KillerId -1 is the world.</summary>
    [Serializable]
    public sealed class KillFeedEntry
    {
        public long Tick;
        public long Sequence;
        public int RoundNumber;
        public int KillerId = -1;
        public int VictimId = -1;
        public string WeaponId = "";
        public bool Headshot;
        /// <summary>The killing bullet came through a wall: the
        /// feed draws its wallbang icon from this, never from a
        /// re-derived guess.</summary>
        public bool ThroughWall;
        public bool FirstKillOfRound;
        public List<int> AssistPlayerIds = new List<int>();
    }

    /// <summary>One player's line in one finished round, frozen at
    /// settlement. Income is the breakdown computed then; its flags say
    /// whether the money was later paid, swallowed by a reset, or left
    /// unpaid because the match ended.</summary>
    [Serializable]
    public sealed class RoundPlayerLine
    {
        public int PlayerId;
        public int Team;
        public int Side;
        public int Kills;
        public int Deaths;
        public int Assists;
        public int Damage;
        public bool AliveAtEnd;
        public int CreditsAtRoundStart;
        public string WeaponId = "";
        public IncomeBreakdown Income;
    }

    /// <summary>A finished round, whole. JsonUtility-shaped on purpose:
    /// public fields, lists, no dictionaries, no polymorphism.</summary>
    [Serializable]
    public sealed class RoundRecord
    {
        public int RoundNumber;
        public int Half;
        public bool IsOvertime;
        public int OvertimeRound;
        public int AttackingTeam;
        public int WinnerTeam;
        public MatchRoundEndReason Reason;
        public int ScoreAlphaAfter;
        public int ScoreBravoAfter;
        public bool Planted;
        /// <summary>-1 none, else (int)SiteId.</summary>
        public int PlantedSite = -1;
        public int PlantedByPlayerId = -1;
        public int DefusedByPlayerId = -1;
        public long LiveTicks;
        public int MvpPlayerId = -1;
        public List<RoundPlayerLine> Players = new List<RoundPlayerLine>();
        public List<KillFeedEntry> Kills = new List<KillFeedEntry>();
    }

    /// <summary>
    /// One scoreboard row as a given viewer may see it. Hidden enemy
    /// information is removed here, in the model - live credits -1,
    /// weapon empty, armour -1 - never merely unpainted by the UI.
    /// Enemies show the frozen round-start credits snapshot by default
    /// (rules check 2026-12-16); team-mates show live credits and
    /// equipment.
    /// </summary>
    public sealed class ScoreboardRow
    {
        public int PlayerId;
        public string DisplayName = "";
        public MatchTeam Team;
        public MatchSide Side;
        public bool IsHuman;
        public bool Alive;
        public int Health;
        public int Kills;
        public int Deaths;
        public int Assists;
        public int DamageDealt;
        /// <summary>This project's average damage per round: enemy
        /// health-plus-armour damage actually applied, over rounds
        /// completed plus the live round once it starts. A project
        /// statistic, not a claimed interface copy.</summary>
        public float Adr;
        public int FirstKills;
        /// <summary>-1 when hidden.</summary>
        public int Credits = -1;
        /// <summary>-1 when hidden.</summary>
        public int RoundStartCredits = -1;
        public string WeaponId = "";
        public int ArmorKindValue = -1;
        public int ArmorValue = -1;
        public bool HasDevice;
    }

    /// <summary>What one damage submission did. Damage is clamped to
    /// what the victim actually had, so overkill never inflates ADR.</summary>
    public struct DamageOutcome
    {
        public bool Applied;
        public int HealthDamage;
        public int ArmorDamage;
        public bool Died;
        public KillFeedEntry Kill;
    }

    /// <summary>
    /// The default roster: Alpha is always the human's team, the human
    /// is roster slot 0, ids are stable (Alpha 0..n-1, Bravo 100..).
    /// Names are original placeholders the integration may replace.
    /// </summary>
    public static class MatchRoster
    {
        public static List<PlayerState> Create(MatchSettings settings,
            string humanName)
        {
            settings.Normalize();
            MatchSide alphaSide = settings.ResolveOpeningSide();
            List<PlayerState> players = new List<PlayerState>();
            for (int i = 0; i < settings.TeamSize; i++)
                players.Add(new PlayerState(i,
                    i == 0 ? (string.IsNullOrEmpty(humanName)
                        ? "You" : humanName)
                        : "Ally " + (i + 1),
                    MatchTeam.Alpha, alphaSide, i == 0 && !settings.BotOnlyMatch, i));
            for (int i = 0; i < settings.TeamSize; i++)
                players.Add(new PlayerState(100 + i, "Rival " + (i + 1),
                    MatchTeam.Bravo, MatchSides.Other(alphaSide), false, i));
            return players;
        }
    }
}
