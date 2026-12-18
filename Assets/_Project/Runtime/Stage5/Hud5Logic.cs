using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The pure half of 5A: kill-feed queue, alive blocks, objective
    /// prompt resolution, the sight-cone maths the scene raycast supply
    /// pre-screens with, and frame statistics. No scene, no uGUI, no
    /// strings a player reads (only localization keys), so EditMode can
    /// judge all of it and the drawing code stays dumb.
    ///
    /// Data-supply honesty (audit 2.4): the match has events for phase,
    /// death, round end and the device, and MatchMode now raises one
    /// damage event, but health / ammo / credits / clock have no event
    /// anywhere. The HUD therefore reads those scalars and compares
    /// them against a cache (change detection), formatting a string
    /// only when a value actually moved. That is stated here rather
    /// than dressed up as fully event-driven.
    /// </summary>
    public struct KillFeed5Entry
    {
        public int KillerId;        // -1 = world / device
        public int VictimId;
        public string KillerName;
        public string VictimName;
        public string WeaponId;     // internal id, icon only
        public bool Headshot;
        /// <summary>Killing bullet came through a wall.</summary>
        public bool ThroughWall;
        public int AssistCount;
        public bool InvolvesHuman;
        public bool HumanDied;
        public float At;            // caller's monotonic clock
    }

    /// <summary>Newest first, hard-capped, about five seconds a line
    /// with the last stretch fading. Estimates: 5.0 s life, 0.6 s fade,
    /// six lines by default (Stage5Settings.KillFeedEntries).</summary>
    public sealed class KillFeed5
    {
        public const float LifeSeconds = 5f;
        public const float FadeSeconds = 0.6f;

        private readonly List<KillFeed5Entry> _entries =
            new List<KillFeed5Entry>();

        public int Capacity { get; private set; }
        public int Count { get { return _entries.Count; } }
        public KillFeed5Entry this[int index] { get { return _entries[index]; } }

        public KillFeed5(int capacity) { SetCapacity(capacity); }

        public void SetCapacity(int capacity)
        {
            Capacity = Mathf.Clamp(capacity, 0, 10);
            while (_entries.Count > Capacity)
                _entries.RemoveAt(_entries.Count - 1);
        }

        public void Add(KillFeed5Entry entry)
        {
            if (Capacity == 0) return;
            _entries.Insert(0, entry);
            while (_entries.Count > Capacity)
                _entries.RemoveAt(_entries.Count - 1);
        }

        public void Clear() { _entries.Clear(); }

        /// <summary>Drop lines past their life. Returns true when the
        /// visible set changed, so the UI redraws on that and only
        /// re-alphas otherwise.</summary>
        public bool Prune(float now)
        {
            bool changed = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
                if (now - _entries[i].At >= LifeSeconds)
                {
                    _entries.RemoveAt(i);
                    changed = true;
                }
            return changed;
        }

        public static float AlphaAt(KillFeed5Entry entry, float now)
        {
            float age = now - entry.At;
            if (age <= LifeSeconds - FadeSeconds) return 1f;
            if (age >= LifeSeconds) return 0f;
            return Mathf.Clamp01((LifeSeconds - age) / FadeSeconds);
        }
    }

    public struct AliveBlock5
    {
        public int PlayerId;
        public bool Alive;
        public bool IsHuman;
    }

    public static class AliveBlocks5
    {
        /// <summary>One team's blocks in roster order. Dead stays a
        /// block (greyed by the UI), never a hole, so 5v3 reads at a
        /// glance and the row never jumps.</summary>
        public static void Fill(IList<PlayerState> players, MatchTeam team,
            List<AliveBlock5> output)
        {
            output.Clear();
            if (players == null) return;
            for (int i = 0; i < players.Count; i++)
                if (players[i].Team == team)
                    output.Add(new AliveBlock5
                    {
                        PlayerId = players[i].PlayerId,
                        Alive = players[i].Alive,
                        IsHuman = players[i].IsHuman
                    });
            output.Sort(delegate(AliveBlock5 a, AliveBlock5 b)
            {
                return a.PlayerId.CompareTo(b.PlayerId);
            });
        }
    }

    public enum ObjectiveKind5
    {
        None = 0, Buy, Carry, Plant, Defuse, PickupDevice,
        PlantedAttack, PlantedDefend, Attack, Defend, DroppedDevice
    }

    /// <summary>Everything the prompt may know, already fairness-shaped
    /// by the caller: a defender's facts never carry a dropped-device
    /// position or a carrier, because the fields for them are only
    /// filled on the attacking side.</summary>
    public struct ObjectiveFacts5
    {
        public MatchPhase Phase;
        public MatchSide Side;
        public bool Alive;
        public bool Carrying;
        /// <summary>Device in hand (slot 4 current), not just carried:
        /// decides which plant label is true right now.</summary>
        public bool DeviceEquipped;
        public bool InPlantZone;
        public bool PlantTimeEnough;
        public bool DeviceDropped;      // attackers only, by caller
        public bool NearDroppedDevice;  // attackers only, by caller
        public bool Planted;
        public int PlantedSite;         // 0 = A, 1 = B, -1 = none
        public bool NearPlantedDevice;
    }

    public struct ObjectivePrompt5
    {
        public ObjectiveKind5 Kind;
        public string LocalizationKey;
        /// <summary>The one template argument: a CURRENT binding label
        /// or a site label, never a hard-coded key cap.</summary>
        public string Argument;
    }

    public static class ObjectivePrompts5
    {
        /// <summary>
        /// Resolve the one prompt worth showing. Key labels arrive as
        /// parameters read from the live bindings/settings at call
        /// time, so a rebind or a plant-input change shows on the
        /// next refresh with no code here knowing any key cap.
        /// plantKey is the full plant hold with the device out
        /// (SpikeRuntime.PlantKeyLabel: slot key always, fire too
        /// unless 4-only); slotKey is the slot key alone. With a gun
        /// out in the site only slotKey is true - holding it equips
        /// and then plants, while holding fire would just shoot -
        /// so the prompt names slotKey until the device is out.
        /// useKey is the defuse/pickup hold the settings actually
        /// select. The prompt must say what the game actually does
        /// (b21: it said hold-4 while the channel wanted fire).
        /// </summary>
        public static ObjectivePrompt5 Resolve(ObjectiveFacts5 facts,
            string plantKey, string useKey, string buyKey,
            string siteA, string siteB, string slotKey = null)
        {
            ObjectivePrompt5 prompt = new ObjectivePrompt5
            {
                Kind = ObjectiveKind5.None,
                LocalizationKey = "",
                Argument = ""
            };
            if (!facts.Alive) return prompt;
            if (facts.Phase == MatchPhase.BuyPhase)
            {
                // The carrier is drawn before the buy phase, so this is
                // where the human first learns they have the device;
                // the plain buy hint used to bury that fact and players
                // reached the live round not knowing they carried it.
                if (facts.Carrying)
                {
                    prompt.Kind = ObjectiveKind5.Carry;
                    prompt.LocalizationKey = "objective.carry_buy";
                    prompt.Argument = buyKey ?? "";
                    return prompt;
                }
                prompt.Kind = ObjectiveKind5.Buy;
                prompt.LocalizationKey = "hud.buy_hint";
                prompt.Argument = buyKey ?? "";
                return prompt;
            }
            if (facts.Phase != MatchPhase.RoundLive) return prompt;

            string site = facts.PlantedSite == 1 ? siteB : siteA;
            if (facts.Planted)
            {
                if (facts.Side == MatchSide.Defense && facts.NearPlantedDevice)
                {
                    prompt.Kind = ObjectiveKind5.Defuse;
                    prompt.LocalizationKey = "hud.defuse_hint";
                    prompt.Argument = useKey ?? "";
                }
                else if (facts.Side == MatchSide.Defense)
                {
                    prompt.Kind = ObjectiveKind5.PlantedDefend;
                    prompt.LocalizationKey = "objective.planted_defend";
                    prompt.Argument = site ?? "";
                }
                else
                {
                    prompt.Kind = ObjectiveKind5.PlantedAttack;
                    prompt.LocalizationKey = "objective.planted_attack";
                }
                return prompt;
            }
            if (facts.Side == MatchSide.Attack)
            {
                if (facts.Carrying && facts.InPlantZone && facts.PlantTimeEnough)
                {
                    prompt.Kind = ObjectiveKind5.Plant;
                    prompt.LocalizationKey = "hud.plant_hint";
                    prompt.Argument = facts.DeviceEquipped ||
                        slotKey == null
                        ? plantKey ?? "" : slotKey;
                }
                else if (facts.Carrying)
                {
                    prompt.Kind = ObjectiveKind5.Carry;
                    prompt.LocalizationKey = "hud.device_carried";
                }
                else if (facts.DeviceDropped && facts.NearDroppedDevice)
                {
                    prompt.Kind = ObjectiveKind5.PickupDevice;
                    prompt.LocalizationKey = "hud.pickup_hint";
                    prompt.Argument = useKey ?? "";
                }
                else if (facts.DeviceDropped)
                {
                    prompt.Kind = ObjectiveKind5.DroppedDevice;
                    prompt.LocalizationKey = "objective.pick_up_device";
                }
                else
                {
                    prompt.Kind = ObjectiveKind5.Attack;
                    prompt.LocalizationKey = "objective.attack";
                }
                return prompt;
            }
            prompt.Kind = ObjectiveKind5.Defend;
            prompt.LocalizationKey = "objective.defend";
            return prompt;
        }
    }

    /// <summary>
    /// Geometric sight pre-screen for the minimap supply, parameterised
    /// where BotLogic.InView is bound to a BotConfig: the local player
    /// is judged by the camera's real current cone (ADS included), a
    /// bot by its config cone, both through this one function so the
    /// two can never drift apart. Occlusion is the scene's raycast;
    /// this only decides which pairs are worth a ray. Pitch is
    /// positive-up (BotLogic's convention; the human camera passes
    /// -PitchDegrees).
    /// </summary>
    public static class SightCone5
    {
        public static bool InCone(Vector3 eye, float yawDegrees,
            float pitchDegrees, Vector3 point, float halfHorizontal,
            float halfVertical, float maxDistance)
        {
            Vector3 to = point - eye;
            float distance = to.magnitude;
            if (distance < 0.01f) return true;
            if (maxDistance > 0f && distance > maxDistance) return false;
            float horizontal = Mathf.Sqrt(to.x * to.x + to.z * to.z);
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(to.y, horizontal) * Mathf.Rad2Deg;
            return Mathf.Abs(Mathf.DeltaAngle(yawDegrees, yaw)) <=
                       Mathf.Max(0f, halfHorizontal) &&
                   Mathf.Abs(Mathf.DeltaAngle(pitchDegrees, pitch)) <=
                       Mathf.Max(0f, halfVertical);
        }

        /// <summary>Half the horizontal cone a camera with this
        /// vertical FOV and aspect really shows.</summary>
        public static float HalfHorizontalFromCamera(float verticalFov,
            float aspect)
        {
            float halfV = Mathf.Clamp(verticalFov, 1f, 179f) * 0.5f *
                          Mathf.Deg2Rad;
            return Mathf.Atan(Mathf.Tan(halfV) *
                              Mathf.Max(0.1f, aspect)) * Mathf.Rad2Deg;
        }

        /// <summary>Deterministic stagger: which slice of the
        /// observer/enemy grid a frame raycasts first. The supply also
        /// caps rays per frame and refuses stale results, so this only
        /// spreads the starting point, it is not the fairness rule.</summary>
        public static int SliceOf(int observerIndex, int targetIndex,
            int slices)
        {
            if (slices <= 1) return 0;
            int value = (observerIndex * 7 + targetIndex) % slices;
            return value < 0 ? value + slices : value;
        }
    }

    /// <summary>Frame times for the debug overlay. 1% low is the mean
    /// of the worst one percent of frames in the window, expressed as
    /// FPS; latency is a stated ESTIMATE for a local game with no
    /// network - one render frame plus half a simulation tick - and is
    /// labelled as such on screen, never as a ping.</summary>
    public sealed class HudFrameStats5
    {
        public const int Capacity = 240;
        private readonly float[] _frames = new float[Capacity];
        private readonly float[] _sorted = new float[Capacity];
        private int _count;
        private int _next;

        public int Count { get { return _count; } }

        public void Add(float deltaSeconds)
        {
            if (deltaSeconds <= 0f || float.IsNaN(deltaSeconds)) return;
            _frames[_next] = deltaSeconds;
            _next = (_next + 1) % Capacity;
            if (_count < Capacity) _count++;
        }

        public float AverageFrameMs
        {
            get
            {
                if (_count == 0) return 0f;
                float sum = 0f;
                for (int i = 0; i < _count; i++) sum += _frames[i];
                return sum / _count * 1000f;
            }
        }

        public float AverageFps
        {
            get
            {
                float ms = AverageFrameMs;
                return ms > 0f ? 1000f / ms : 0f;
            }
        }

        public float OnePercentLowFps
        {
            get
            {
                if (_count == 0) return 0f;
                Array.Copy(_frames, _sorted, _count);
                Array.Sort(_sorted, 0, _count);
                int worst = Math.Max(1, _count / 100);
                float sum = 0f;
                for (int i = 0; i < worst; i++)
                    sum += _sorted[_count - 1 - i];
                float ms = sum / worst * 1000f;
                return ms > 0f ? 1000f / ms : 0f;
            }
        }

        public static float EstimatedLatencyMs(float frameMs,
            int ticksPerSecond)
        {
            return Mathf.Max(0f, frameMs) +
                   500f / Math.Max(1, ticksPerSecond);
        }
    }

    public static class RoundReason5
    {
        public static string Key(MatchRoundEndReason reason)
        {
            switch (reason)
            {
                case MatchRoundEndReason.Detonation:
                    return "reason.detonation";
                case MatchRoundEndReason.Defused:
                    return "reason.defused";
                case MatchRoundEndReason.DefendersEliminated:
                    return "reason.defenders_eliminated";
                case MatchRoundEndReason.AttackersEliminated:
                    return "reason.attackers_eliminated";
                case MatchRoundEndReason.TimeExpired:
                    return "reason.time_expired";
                default:
                    return "reason.forced";
            }
        }

        /// <summary>Icon family for the history strip: 0 elimination,
        /// 1 detonation, 2 defuse, 3 timeout, 4 forced.</summary>
        public static int IconFamily(MatchRoundEndReason reason)
        {
            switch (reason)
            {
                case MatchRoundEndReason.Detonation: return 1;
                case MatchRoundEndReason.Defused: return 2;
                case MatchRoundEndReason.TimeExpired: return 3;
                case MatchRoundEndReason.Forced: return 4;
                default: return 0;
            }
        }
    }
}
