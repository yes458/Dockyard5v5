using System.Collections.Generic;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Stage-5B death recap: three seconds (specification estimate),
    /// switchable off in settings, built only from hits that were really
    /// judged this round. Killer, weapon, fatal distance and zone, what
    /// you did to the killer this round, how much health they had left
    /// the moment the fatal hit landed, and the reaction window - the
    /// time from the killer's first hit of the final engagement to the
    /// death, where a gap over EngagementGapSeconds between their hits
    /// starts a new engagement, so chip damage from a minute ago does
    /// not flatter the number.
    ///
    /// A death with no damage line (a fall, a debug verb) shows who and
    /// with what and leaves the rest blank. The device explosion is a
    /// real judged hit with a real distance, so it shows those; it has
    /// no killer health and the recap does not invent one. The killer's
    /// remaining health is the value frozen at the fatal hit, never a
    /// live read of enemy state afterwards.
    /// </summary>
    public sealed class DeathRecapData5
    {
        public const float EngagementGapSeconds = 3f; // estimate

        public int RoundNumber;
        public int KillerId = -1;
        public string WeaponId = "";
        public bool HasFatalHit;
        public bool Headshot;
        public bool Melee;
        public bool Backstab;
        /// <summary>(int)HitZone, -1 when no fatal hit was recorded.</summary>
        public int Zone = -1;
        /// <summary>Metres, -1 when unknown.</summary>
        public float Distance = -1f;
        public int DamageTakenFromKiller;
        public int HitsTakenFromKiller;
        public int DamageDealtToKiller;
        public int HitsDealtToKiller;
        /// <summary>-1 for the world or an unrecorded death.</summary>
        public int KillerHealthAfter = -1;
        public int KillerArmorAfter = -1;
        /// <summary>Seconds, -1 when there is no fatal hit to measure
        /// from. Zero is a real answer: one hit, no window.</summary>
        public float ReactionWindowSeconds = -1f;
    }

    public static class DeathRecapLogic5
    {
        public static DeathRecapData5 Build(MatchRecording5 recording,
            KillFeedEntry death, int humanId)
        {
            DeathRecapData5 data = new DeathRecapData5();
            if (death == null) return data;
            data.RoundNumber = death.RoundNumber;
            data.KillerId = death.KillerId;
            data.WeaponId = death.WeaponId ?? "";
            data.Headshot = death.Headshot;
            if (recording == null || recording.Damages == null) return data;
            int ticksPerSecond = Mathf.Max(1, recording.TicksPerSecond);

            RecordedDamage5 fatal = null;
            List<RecordedDamage5> fromKiller = new List<RecordedDamage5>();
            for (int i = 0; i < recording.Damages.Count; i++)
            {
                RecordedDamage5 hit = recording.Damages[i];
                if (hit == null || hit.RoundNumber != death.RoundNumber)
                    continue;
                if (hit.VictimId == humanId && hit.Killed)
                    fatal = hit; // the last one is the one that ended it
                if (hit.VictimId == humanId &&
                    hit.AttackerId == death.KillerId)
                {
                    fromKiller.Add(hit);
                    data.DamageTakenFromKiller += hit.TotalDamage;
                    data.HitsTakenFromKiller++;
                }
                if (death.KillerId >= 0 && hit.AttackerId == humanId &&
                    hit.VictimId == death.KillerId)
                {
                    data.DamageDealtToKiller += hit.TotalDamage;
                    data.HitsDealtToKiller++;
                }
            }
            if (fatal == null) return data;
            data.HasFatalHit = true;
            data.WeaponId = fatal.WeaponId ?? data.WeaponId;
            data.Headshot = fatal.Headshot;
            data.Melee = fatal.Melee;
            data.Backstab = fatal.Backstab;
            data.Zone = fatal.Zone;
            data.Distance = fatal.Distance;
            data.KillerHealthAfter = fatal.AttackerHealthAfter;
            data.KillerArmorAfter = fatal.AttackerArmorAfter;

            fromKiller.Sort(delegate(RecordedDamage5 a, RecordedDamage5 b)
            {
                return a.Tick.CompareTo(b.Tick);
            });
            long engagementStart = fatal.Tick;
            long gapTicks = (long)(DeathRecapData5.EngagementGapSeconds *
                                   ticksPerSecond);
            for (int i = fromKiller.Count - 1; i >= 0; i--)
            {
                if (fromKiller[i].Tick > fatal.Tick) continue;
                if (engagementStart - fromKiller[i].Tick > gapTicks) break;
                engagementStart = fromKiller[i].Tick;
            }
            data.ReactionWindowSeconds =
                (fatal.Tick - engagementStart) / (float)ticksPerSecond;
            return data;
        }

        public static string ZoneKey(int zone)
        {
            switch (zone)
            {
                case 0: return "buy.head";
                case 2: return "buy.legs";
                case 1: return "buy.body";
                default: return "common.no_data";
            }
        }

        /// <summary>Weapon text for a recorded id, the device included.
        /// Internal ids never reach the screen: an unmapped id shows the
        /// no-data word rather than a save-file string.</summary>
        public static string WeaponText(string weaponId)
        {
            if (weaponId == "Spike") return Localization.Get("weapon.device");
            if (string.IsNullOrEmpty(weaponId) ||
                DisplayNames.WeaponKey(weaponId) == null)
                return Localization.Get("common.no_data");
            return DisplayNames.WeaponName(weaponId);
        }
    }

    /// <summary>The three-second card. Non-interactive on purpose: the
    /// spectate camera is already running underneath, switching
    /// team-mate dismisses it, and nothing here takes the cursor.</summary>
    public sealed class DeathRecap5 : MonoBehaviour
    {
        public const float ShowSeconds = 3f; // specification estimate

        private MatchMode _mode;
        private GameObject _root;
        private Text _title;
        private Text _body;
        private Text _hint;
        private float _until;

        public bool IsShowing
        {
            get { return _root != null && _root.activeSelf; }
        }

        public void Bind(MatchMode mode)
        {
            _mode = mode;
        }

        public void Show(DeathRecapData5 data, string killerName)
        {
            if (data == null) return;
            EnsurePanel();
            _title.text = Localization.Get("death.title") + "    " +
                          (data.KillerId >= 0 && !string.IsNullOrEmpty(killerName)
                              ? Localization.Format("death.killed_by", killerName)
                              : DeathRecapLogic5.WeaponText(data.WeaponId));
            List<string> lines = new List<string>();
            lines.Add(Localization.Get("death.weapon") + "  " +
                      DeathRecapLogic5.WeaponText(data.WeaponId) +
                      (data.Headshot
                          ? "    " + Localization.Get("death.headshot") : ""));
            if (data.HasFatalHit)
            {
                lines.Add(Localization.Format("death.distance",
                              data.Distance.ToString("0.0")) + "    " +
                          Localization.Get("death.hit_zone") + "  " +
                          Localization.Get(DeathRecapLogic5.ZoneKey(data.Zone)));
                lines.Add(Localization.Get("death.damage_taken") + "  " +
                          data.DamageTakenFromKiller + " (" +
                          Localization.Format("death.hits",
                              data.HitsTakenFromKiller) + ")    " +
                          Localization.Get("death.damage_to_killer") + "  " +
                          data.DamageDealtToKiller + " (" +
                          Localization.Format("death.hits",
                              data.HitsDealtToKiller) + ")");
                string remaining = data.KillerHealthAfter >= 0
                    ? Localization.Get("death.killer_remaining") + "  " +
                      data.KillerHealthAfter +
                      (data.KillerArmorAfter > 0
                          ? " + " + data.KillerArmorAfter : "")
                    : "";
                string window = data.ReactionWindowSeconds >= 0f
                    ? Localization.Get("death.reaction_window") + "  " +
                      Localization.Format("common.seconds",
                          data.ReactionWindowSeconds.ToString("0.00"))
                    : "";
                string last = (remaining + "    " + window).Trim();
                if (last.Length > 0) lines.Add(last);
            }
            else
            {
                lines.Add(Localization.Get("common.no_data"));
            }
            _body.text = string.Join("\n", lines.ToArray());
            _hint.text = Localization.Format("death.skip", "←/→");
            _root.SetActive(true);
            _until = Time.unscaledTime + ShowSeconds;
        }

        public void Hide()
        {
            if (_root != null) _root.SetActive(false);
        }

        private void Update()
        {
            if (!IsShowing) return;
            InputSampler input = _mode != null ? _mode.Input : null;
            if (Time.unscaledTime >= _until ||
                (input != null && (input.SpectatePreviousPressedThisFrame ||
                                   input.SpectateNextPressedThisFrame)))
                Hide();
        }

        private void EnsurePanel()
        {
            if (_root != null) return;
            GameObject canvas = Ui5.Canvas("DeathRecap5 Canvas", transform);
            // Small top-right card: the old 820x250 centre-top panel
            // covered the spectate view it was summarising
            // (stage-6 screenshot, hand/pistol hidden behind it).
            Image panel = Ui5.Image("DeathRecap5 Panel", canvas.transform,
                Ui5.Panel, new Vector2(620f, 385f), new Vector2(560f, 170f));
            panel.raycastTarget = false;
            _root = panel.gameObject;
            _title = Ui5.RawText("Title", panel.transform, "", 24,
                TextAnchor.MiddleCenter, new Vector2(0f, 58f),
                new Vector2(530f, 36f));
            _body = Ui5.RawText("Body", panel.transform, "", 19,
                TextAnchor.UpperCenter, new Vector2(0f, 6f),
                new Vector2(530f, 76f));
            _body.lineSpacing = 1.3f;
            _hint = Ui5.RawText("Hint", panel.transform, "", 15,
                TextAnchor.MiddleCenter, new Vector2(0f, -66f),
                new Vector2(530f, 26f));
            _hint.color = Ui5.Muted;
            _root.SetActive(false);
        }
    }
}
