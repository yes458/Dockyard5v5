using System;
using System.Collections.Generic;
using FpsTraining.Loadout;

namespace FpsTraining.Match
{
    /// <summary>
    /// The one bookkeeper for damage, kills, assists, first kills, ADR
    /// and MVP. The state machine owns health and death; it hands the
    /// applied numbers here and nothing else writes a statistic.
    ///
    /// An assist is a team-mate of the killer, not the killer, who
    /// damaged the victim inside the configured window before the kill
    /// (5 seconds, an estimate the rules check did not verify), counted
    /// once per player per kill however many hits they landed. Only
    /// enemy damage is logged, so friendly fire can never manufacture
    /// damage, ADR or an assist. ADR is applied enemy damage over
    /// rounds completed plus the live round. MVP ordering, round and
    /// match alike: kills, then damage, then assists, then fewer
    /// deaths, then the lower player id - total, so a tie is never a
    /// coin flip.
    /// </summary>
    public sealed class MatchStats
    {
        private struct DamageNote
        {
            public int AttackerId;
            public int VictimId;
            public long Tick;
        }

        private readonly List<DamageNote> _roundDamage =
            new List<DamageNote>();
        private bool _firstKillTaken;

        public readonly List<KillFeedEntry> KillFeed =
            new List<KillFeedEntry>();

        public void NewRound()
        {
            _roundDamage.Clear();
            _firstKillTaken = false;
        }

        public void RecordDamage(PlayerState attacker, PlayerState victim,
            int appliedDamage, long tick, bool throughWall = false)
        {
            if (attacker == null || victim == null || appliedDamage <= 0)
                return;
            if (attacker.Team == victim.Team) return;
            attacker.DamageDealt += appliedDamage;
            attacker.RoundDamage += appliedDamage;
            if (throughWall)
            {
                attacker.WallbangHits++;
                attacker.RoundWallbangHits++;
                attacker.WallbangDamage += appliedDamage;
                attacker.RoundWallbangDamage += appliedDamage;
            }
            _roundDamage.Add(new DamageNote
            {
                AttackerId = attacker.PlayerId,
                VictimId = victim.PlayerId,
                Tick = tick
            });
        }

        /// <summary>Book a death. Killer may be null (the world); a
        /// world death still spends the round's first-kill slot only
        /// when somebody actually got a kill, so a fall does not erase
        /// the opening duel.</summary>
        public KillFeedEntry RecordKill(List<PlayerState> players,
            PlayerState killer, PlayerState victim, string weaponId,
            bool headshot, long tick, long sequence, int roundNumber,
            int assistWindowTicks, bool throughWall = false)
        {
            victim.Deaths++;
            victim.RoundDeaths++;
            KillFeedEntry entry = new KillFeedEntry
            {
                Tick = tick,
                Sequence = sequence,
                RoundNumber = roundNumber,
                KillerId = killer != null ? killer.PlayerId : -1,
                VictimId = victim.PlayerId,
                WeaponId = weaponId ?? "",
                Headshot = headshot,
                ThroughWall = throughWall
            };
            if (killer != null && killer.Team != victim.Team)
            {
                killer.Kills++;
                killer.RoundKills++;
                if (throughWall)
                {
                    killer.WallbangKills++;
                    killer.RoundWallbangKills++;
                }
                if (!_firstKillTaken)
                {
                    _firstKillTaken = true;
                    entry.FirstKillOfRound = true;
                    killer.FirstKills++;
                    victim.FirstDeaths++;
                }
                for (int i = 0; i < _roundDamage.Count; i++)
                {
                    DamageNote note = _roundDamage[i];
                    if (note.VictimId != victim.PlayerId ||
                        note.AttackerId == killer.PlayerId ||
                        tick - note.Tick > assistWindowTicks ||
                        note.Tick > tick)
                        continue;
                    if (entry.AssistPlayerIds.Contains(note.AttackerId))
                        continue;
                    PlayerState helper = Find(players, note.AttackerId);
                    if (helper == null || helper.Team != killer.Team)
                        continue;
                    entry.AssistPlayerIds.Add(helper.PlayerId);
                    helper.Assists++;
                    helper.RoundAssists++;
                }
            }
            KillFeed.Add(entry);
            return entry;
        }

        public List<KillFeedEntry> KillsOfRound(int roundNumber)
        {
            List<KillFeedEntry> list = new List<KillFeedEntry>();
            for (int i = 0; i < KillFeed.Count; i++)
                if (KillFeed[i].RoundNumber == roundNumber)
                    list.Add(KillFeed[i]);
            return list;
        }

        public static float Adr(PlayerState player, int roundsForAdr)
        {
            if (player == null || roundsForAdr <= 0) return 0f;
            return player.DamageDealt / (float)roundsForAdr;
        }

        public static PlayerState MatchMvp(List<PlayerState> players)
        {
            PlayerState best = null;
            for (int i = 0; i < players.Count; i++)
                if (best == null || Beats(players[i], best, false))
                    best = players[i];
            return best;
        }

        public static PlayerState RoundMvp(List<PlayerState> players)
        {
            PlayerState best = null;
            for (int i = 0; i < players.Count; i++)
                if (best == null || Beats(players[i], best, true))
                    best = players[i];
            return best;
        }

        private static bool Beats(PlayerState a, PlayerState b, bool round)
        {
            int ak = round ? a.RoundKills : a.Kills;
            int bk = round ? b.RoundKills : b.Kills;
            if (ak != bk) return ak > bk;
            int ad = round ? a.RoundDamage : a.DamageDealt;
            int bd = round ? b.RoundDamage : b.DamageDealt;
            if (ad != bd) return ad > bd;
            int aa = round ? a.RoundAssists : a.Assists;
            int ba = round ? b.RoundAssists : b.Assists;
            if (aa != ba) return aa > ba;
            int aDeaths = round ? a.RoundDeaths : a.Deaths;
            int bDeaths = round ? b.RoundDeaths : b.Deaths;
            if (aDeaths != bDeaths) return aDeaths < bDeaths;
            return a.PlayerId < b.PlayerId;
        }

        private static PlayerState Find(List<PlayerState> players, int id)
        {
            for (int i = 0; i < players.Count; i++)
                if (players[i].PlayerId == id) return players[i];
            return null;
        }
    }
}
