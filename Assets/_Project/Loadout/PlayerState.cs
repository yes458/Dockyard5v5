using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Loadout
{
    /// <summary>
    /// Everything the match logic knows about one participant, human
    /// or bot: roster, current side, health and armour, credits, the
    /// equipment slots with real ammunition, and the statistics the
    /// scoreboard prints. No transform, no agent, no input - Runtime
    /// keeps a body per PlayerState and copies position into
    /// LastKnownPosition when logic needs a drop point, never the
    /// other way round.
    ///
    /// Statistics are written only by MatchStats (and reset here), so
    /// kills, assists and damage have one bookkeeper. Round fields
    /// are this round only and feed income and the round MVP; the
    /// plain fields are the whole match.
    /// </summary>
    public sealed class PlayerState
    {
        public const int MaxHealth = 100;

        public int PlayerId;
        public string DisplayName = "";
        public MatchTeam Team;
        public MatchSide Side;
        public bool IsHuman;
        /// <summary>Spawn slot inside the team, 0-based; the map has
        /// five spawns per side and a short roster uses the first
        /// ones.</summary>
        public int RosterIndex;

        public bool Alive = true;
        public int Health = MaxHealth;
        public ArmorKind Armor = ArmorKind.None;
        public int ArmorValue;
        public int Credits;
        /// <summary>Credits held when this round's buy phase opened,
        /// after income or a reset, frozen before any purchase. The
        /// enemy scoreboard reads this and never the live purse.</summary>
        public int RoundStartCredits;

        public WeaponInstance Primary;
        public WeaponInstance Sidearm;
        public WeaponInstance Melee;
        /// <summary>Stage 3 device slot. In stage 2 the SpikeStub
        /// names a carrier and the match mirrors it here so HUD,
        /// scoreboard and drops already have the flag.</summary>
        public bool HasDevice;

        /// <summary>Where Runtime last saw the body: spawn point at
        /// round start, feet at a purchase, corpse at a death. Logic
        /// only reads it as a drop position.</summary>
        public Vector3 LastKnownPosition;

        // Whole-match statistics.
        public int Kills;
        public int Deaths;
        public int Assists;
        /// <summary>Health plus armour damage actually applied to
        /// enemies. Friendly and self damage never land here, so ADR
        /// cannot be farmed on a team-mate.</summary>
        public int DamageDealt;
        public int FirstKills;
        public int FirstDeaths;
        public int Plants;
        public int Defuses;
        /// <summary>Wallbang line: hits that reached an enemy
        /// through at least one layer, kills among them, and the
        /// applied damage they dealt. Written only by MatchStats,
        /// like every other statistic here.</summary>
        public int WallbangHits;
        public int WallbangKills;
        public int WallbangDamage;

        // This round only.
        public int RoundKills;
        public int RoundDeaths;
        public int RoundAssists;
        public int RoundDamage;
        public int RoundWallbangHits;
        public int RoundWallbangKills;
        public int RoundWallbangDamage;
        public bool AliveAtRoundEnd;

        /// <summary>Refundable purchases, newest last. Cleared when a
        /// new buy phase opens; a record from an earlier round can
        /// never be refunded even if a caller forgets to clear.</summary>
        public readonly List<PurchaseRecord> Purchases =
            new List<PurchaseRecord>();

        public PlayerState() { }

        public PlayerState(int playerId, string displayName, MatchTeam team,
            MatchSide side, bool isHuman, int rosterIndex)
        {
            PlayerId = playerId;
            DisplayName = displayName;
            Team = team;
            Side = side;
            IsHuman = isHuman;
            RosterIndex = rosterIndex;
        }

        public WeaponInstance WeaponIn(EquipmentSlot slot)
        {
            switch (slot)
            {
                case EquipmentSlot.Primary: return Primary;
                case EquipmentSlot.Sidearm: return Sidearm;
                case EquipmentSlot.Melee: return Melee;
                default: return null;
            }
        }

        public void SetWeapon(EquipmentSlot slot, WeaponInstance weapon)
        {
            switch (slot)
            {
                case EquipmentSlot.Primary: Primary = weapon; break;
                case EquipmentSlot.Sidearm: Sidearm = weapon; break;
                case EquipmentSlot.Melee: Melee = weapon; break;
            }
        }

        /// <summary>The best gun to show on a scoreboard row: primary,
        /// else sidearm, else the knife.</summary>
        public string BestWeaponId
        {
            get
            {
                if (Primary != null) return Primary.WeaponId;
                if (Sidearm != null) return Sidearm.WeaponId;
                return Melee != null ? Melee.WeaponId : "";
            }
        }

        public bool HasWeaponId(string weaponId)
        {
            return (Primary != null && Primary.WeaponId == weaponId) ||
                   (Sidearm != null && Sidearm.WeaponId == weaponId) ||
                   (Melee != null && Melee.WeaponId == weaponId);
        }

        public void ResetRoundStatistics()
        {
            RoundKills = 0;
            RoundDeaths = 0;
            RoundAssists = 0;
            RoundDamage = 0;
            RoundWallbangHits = 0;
            RoundWallbangKills = 0;
            RoundWallbangDamage = 0;
            AliveAtRoundEnd = false;
        }

        public void ResetMatchStatistics()
        {
            Kills = 0;
            Deaths = 0;
            Assists = 0;
            DamageDealt = 0;
            FirstKills = 0;
            FirstDeaths = 0;
            Plants = 0;
            Defuses = 0;
            WallbangHits = 0;
            WallbangKills = 0;
            WallbangDamage = 0;
            ResetRoundStatistics();
        }

        public override string ToString()
        {
            return DisplayName + " (" + Team + "/" + Side + ") " +
                   Credits + "cr " + BestWeaponId;
        }
    }
}
