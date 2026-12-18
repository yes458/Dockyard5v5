using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>One peek try as the statistics remember it: which
    /// style, whether the crosshair was already on the angle, and
    /// whether the player's first shot after the bot came out hit.</summary>
    [Serializable]
    public struct PeekTryRecord
    {
        public int behavior;
        public bool preAimed;
        public bool firstShotHit;
        public bool firstShotTaken;
        public float reactionSeconds; // out to first hit, -1 none
    }

    /// <summary>
    /// Bot-session bookkeeping, buffered in structs and counters for
    /// the whole session and only turned into text or JSON at the
    /// end - nothing here writes a file or builds a string in a tick.
    ///
    /// The player's shots and hits arrive from ModeManager, which
    /// already drains the weapon's event rings; the stat filter
    /// (all / head only / body only) applies to which hits count
    /// here, never to damage. TTK is first damage on a bot to its
    /// death, per life. Player reaction is a bot becoming exposed
    /// (spawned in the open, or a peek try coming out) to the first
    /// hit on it.
    /// </summary>
    public sealed class BotStats
    {
        private const int MaxBots = 64;

        private readonly float[] _exposedAt = new float[MaxBots];
        private readonly float[] _firstDamageAt = new float[MaxBots];
        private readonly bool[] _reactionPending = new bool[MaxBots];
        private readonly int[] _peekTryOf = new int[MaxBots];
        private readonly List<PeekTryRecord> _peekTries =
            new List<PeekTryRecord>(128);

        private BotStatFilter _filter;
        private int _openPeekTry = -1;

        public int PlayerShots { get; private set; }
        public int PlayerHits { get; private set; }
        public int PlayerHeadHits { get; private set; }
        public int Kills { get; private set; }
        public int Deaths { get; private set; }
        public int DamageToPlayer { get; private set; }
        public int BotShots { get; private set; }
        public int BotHits { get; private set; }
        public int BotBackstabs { get; private set; }
        public float TtkTotal { get; private set; }
        public int TtkSamples { get; private set; }
        public float ReactionTotal { get; private set; }
        public int ReactionSamples { get; private set; }
        public IList<PeekTryRecord> PeekTries { get { return _peekTries; } }

        public float Accuracy
        {
            get { return PlayerShots > 0 ? PlayerHits / (float)PlayerShots : -1f; }
        }

        public float HeadRate
        {
            get { return PlayerHits > 0 ? PlayerHeadHits / (float)PlayerHits : -1f; }
        }

        public float MeanTtk
        {
            get { return TtkSamples > 0 ? TtkTotal / TtkSamples : -1f; }
        }

        public float MeanReaction
        {
            get { return ReactionSamples > 0 ? ReactionTotal / ReactionSamples : -1f; }
        }

        public void Reset(BotStatFilter filter)
        {
            _filter = filter;
            _peekTries.Clear();
            _openPeekTry = -1;
            PlayerShots = 0; PlayerHits = 0; PlayerHeadHits = 0;
            Kills = 0; Deaths = 0; DamageToPlayer = 0;
            BotShots = 0; BotHits = 0; BotBackstabs = 0;
            TtkTotal = 0f; TtkSamples = 0;
            ReactionTotal = 0f; ReactionSamples = 0;
            for (int i = 0; i < MaxBots; i++)
            {
                _exposedAt[i] = -1f;
                _firstDamageAt[i] = -1f;
                _reactionPending[i] = false;
                _peekTryOf[i] = -1;
            }
        }

        private static bool Valid(int bot)
        {
            return bot >= 0 && bot < MaxBots;
        }

        /// <summary>A bot is in the open from now: spawned, respawned
        /// or stepping out of cover.</summary>
        public void BotExposed(int bot, float now)
        {
            if (!Valid(bot))
                return;
            _exposedAt[bot] = now;
            _reactionPending[bot] = true;
        }

        public void BotLifeStarted(int bot, float now)
        {
            if (!Valid(bot))
                return;
            _firstDamageAt[bot] = -1f;
            BotExposed(bot, now);
        }

        /// <summary>A peek try begins. The pre-aim judgement is the
        /// caller's, made against the crosshair at this instant.</summary>
        public void PeekTryStarted(int bot, BotBehaviorKind behavior,
            bool preAimed, float now)
        {
            PeekTryRecord record = new PeekTryRecord
            {
                behavior = (int)behavior,
                preAimed = preAimed,
                reactionSeconds = -1f
            };
            _peekTries.Add(record);
            _openPeekTry = _peekTries.Count - 1;
            if (Valid(bot))
                _peekTryOf[bot] = _openPeekTry;
            BotExposed(bot, now);
        }

        /// <summary>One player shot; hitZone is -1 for a miss or a
        /// wall. The first shot of an open peek try is remembered.</summary>
        public void PlayerShot(int hitZone)
        {
            PlayerShots++;
            if (_openPeekTry >= 0)
            {
                PeekTryRecord record = _peekTries[_openPeekTry];
                if (!record.firstShotTaken)
                {
                    record.firstShotTaken = true;
                    record.firstShotHit = hitZone >= 0;
                    _peekTries[_openPeekTry] = record;
                }
                _openPeekTry = -1;
            }
        }

        /// <summary>Damage the player dealt a bot, zone and all.</summary>
        public void PlayerHitBot(int bot, HitZone zone, bool killed, float now)
        {
            bool counted = _filter == BotStatFilter.All ||
                (_filter == BotStatFilter.HeadOnly && zone == HitZone.Head) ||
                (_filter == BotStatFilter.BodyOnly && zone == HitZone.Body);
            if (counted)
            {
                PlayerHits++;
                if (zone == HitZone.Head)
                    PlayerHeadHits++;
            }
            if (!Valid(bot))
                return;
            if (_firstDamageAt[bot] < 0f)
                _firstDamageAt[bot] = now;
            if (_reactionPending[bot] && _exposedAt[bot] >= 0f)
            {
                _reactionPending[bot] = false;
                float reaction = Mathf.Max(0f, now - _exposedAt[bot]);
                ReactionTotal += reaction;
                ReactionSamples++;
                int tryIndex = _peekTryOf[bot];
                if (tryIndex >= 0 && tryIndex < _peekTries.Count)
                {
                    PeekTryRecord record = _peekTries[tryIndex];
                    if (record.reactionSeconds < 0f)
                    {
                        record.reactionSeconds = reaction;
                        _peekTries[tryIndex] = record;
                    }
                }
            }
            if (killed)
            {
                Kills++;
                if (_firstDamageAt[bot] >= 0f)
                {
                    TtkTotal += Mathf.Max(0f, now - _firstDamageAt[bot]);
                    TtkSamples++;
                }
                _firstDamageAt[bot] = -1f;
                _reactionPending[bot] = false;
                _peekTryOf[bot] = -1;
            }
        }

        public void BotFired()
        {
            BotShots++;
        }

        public void BotHitPlayer(int damage, bool backstab = false)
        {
            BotHits++;
            if (backstab)
                BotBackstabs++;
            DamageToPlayer += Mathf.Max(0, damage);
        }

        public void PlayerDied()
        {
            Deaths++;
        }

        /// <summary>First-shot hit rate over the peek tries where a
        /// shot was taken, -1 with none.</summary>
        public float PeekFirstShotRate(out int tries, out int preAimed)
        {
            tries = 0;
            preAimed = 0;
            int taken = 0;
            int hit = 0;
            for (int i = 0; i < _peekTries.Count; i++)
            {
                tries++;
                if (_peekTries[i].preAimed) preAimed++;
                if (!_peekTries[i].firstShotTaken) continue;
                taken++;
                if (_peekTries[i].firstShotHit) hit++;
            }
            return taken > 0 ? hit / (float)taken : -1f;
        }

        /// <summary>The end-of-session panel lines. Built once, at
        /// the end, which is the only place strings belong.</summary>
        public string SummaryLines()
        {
            int tries, preAimed;
            float firstShot = PeekFirstShotRate(out tries, out preAimed);
            string lines = string.Format(
                "击杀  {0}    死亡  {1}\n开枪  {2} 发    命中率  {3}\n" +
                "爆头率  {4}    平均 TTK  {5}\n平均反应  {6}（Bot 出现到首中）\n" +
                "Bot 对你伤害  {7}（{8} 发中 {9} 发）",
                Kills, Deaths, PlayerShots, Percent(Accuracy),
                Percent(HeadRate), Seconds(MeanTtk), Seconds(MeanReaction),
                DamageToPlayer, BotShots, BotHits);
            if (BotBackstabs > 0)
                lines += string.Format("\n被背刺  {0} 次", BotBackstabs);
            if (tries > 0)
                lines += string.Format(
                    "\n峰窥  {0} 次    预瞄到  {1} 次    首发命中率  {2}",
                    tries, preAimed, Percent(firstShot));
            return lines;
        }

        private static string Percent(float value)
        {
            return value >= 0f ? string.Format("{0:0}%", value * 100f) : "—";
        }

        private static string Seconds(float value)
        {
            return value >= 0f ? string.Format("{0:0.00} 秒", value) : "—";
        }
    }
}
