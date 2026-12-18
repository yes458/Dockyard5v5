using FpsTraining.Loadout;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Actor identity for a match body (2026-12-16, the review's P0:
    /// training bots only ever shot the player and no hit anywhere
    /// carried an attacker, so K/D/A, first blood, kill credits, the
    /// kill feed and friendly fire had no data path at all).
    ///
    /// One tag per body, naming the PlayerState behind it. The weapon
    /// raycast finds the tag on what it hit; the match's damage sink
    /// does everything else. Training bodies carry no tag and no sink
    /// is installed there, so the ranges are byte-for-byte the game
    /// they were.
    /// </summary>
    public sealed class MatchActorTag : MonoBehaviour
    {
        public int ActorId = -1;
        public MatchTeam Team;
        public bool IsHuman;

        public void Bind(PlayerState state)
        {
            ActorId = state != null ? state.PlayerId : -1;
            Team = state != null ? state.Team : MatchTeam.Alpha;
            IsHuman = state != null && state.IsHuman;
        }
    }

    /// <summary>One hit, whole: who did it, on which team, to whom,
    /// with what, on which match tick, and the raw whole-number damage
    /// the weapon asset asked for before armour. The sink splits
    /// armour (DamageCalculator's 66), gates the phase and friendly
    /// fire through MatchStateMachine.ApplyDamage, and answers what
    /// actually landed - a buy-phase trial shot comes back refused,
    /// and the caller must show no hitmarker for it.</summary>
    public struct ActorDamageRequest
    {
        public int AttackerId;
        public MatchTeam AttackerTeam;
        public int VictimId;
        public string WeaponId;
        public int RawDamage;
        public HitZone Zone;
        public float Distance;
        public bool Headshot;
        public bool Melee;
        public bool Heavy;
        public bool Backstab;
        public long Tick;
        public Vector3 Point;
        /// <summary>Bullet travel direction. The victim's AI may use
        /// ONLY this (with error) - never the attacker's position.</summary>
        public Vector3 Direction;
        public BulletSource Source;
    }

    public struct ActorDamageResult
    {
        /// <summary>The sink owned this hit (a match is running),
        /// whether or not damage landed.</summary>
        public bool Handled;
        public bool Applied;
        public bool Killed;
        public int HealthDamage;
        public int ArmorDamage;
        public int RemainingHealth;
        public int RemainingArmor;
    }

    /// <summary>The one damage door a match installs on the weapon
    /// controller. Player shots and bot shots both go through the
    /// same implementation; nothing in a match calls TargetHealth or
    /// PlayerHealth damage directly.</summary>
    public interface IActorDamageSink
    {
        ActorDamageResult ApplyActorDamage(ActorDamageRequest request);
        /// <summary>The human's id and team, for the weapon's own
        /// requests. -1 when no match is live.</summary>
        int HumanActorId { get; }
        MatchTeam HumanTeam { get; }
        long CurrentTick { get; }
        /// <summary>Match friendly-fire setting, so shot settlement
        /// can step over team-mate hitboxes when it is off instead
        /// of letting a body the damage gate protects act as a
        /// wall (wallbang review P0, 2026-12-18).</summary>
        bool FriendlyFireEnabled { get; }
    }
}
