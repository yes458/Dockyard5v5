using System;
using UnityEngine;

namespace FpsTraining.Match
{
    public enum SpikePhase
    {
        Carried = 0, Dropped = 1, Planting = 2,
        Planted = 3, Defused = 4, Exploded = 5
    }

    public enum SpikeChannel { None = 0, Plant = 1, Defuse = 2 }

    /// <summary>
    /// The real device, as pure integer-tick logic behind the stage-2
    /// ISpikeState seam. Runtime submits at most one held-channel request
    /// per actor per tick (with the spatial facts only it can know: plant
    /// zone, grounded, equipped, distance); Tick() - called by the match
    /// state machine once per live tick - is the only place time moves.
    /// No submission on a tick means the key was released, the actor left
    /// the radius, switched weapon or died: a plant clears to zero, a
    /// defuse falls back to its checkpoint only if it had reached it.
    ///
    /// Same-tick arbitration lives here so it cannot be luck: with
    /// DefuseWinsSameTick the defuse channel advances before the
    /// detonation clock, otherwise the clock goes first; a plant that
    /// completes on the timeout tick is planted before the state machine
    /// decrements the round clock, so exactly 4.0 s left is enough.
    /// Plant money is NOT paid here: planting only sets the planted flag
    /// the stage-2 round-end ledger already reads (TeamPlanted), so the
    /// +300 per attacker is computed and paid exactly once at settlement.
    /// Hot path: no allocation, no strings, no collections.
    /// </summary>
    public sealed class SpikeController : ISpikeState
    {
        public readonly SpikeConfig Config;
        public readonly int TicksPerSecond;
        public readonly int PlantTicks, DetonationTicks, DefuseTicks,
            CheckpointTicks, MinPlantRoundTicks;

        public SpikePhase Phase { get; private set; }
        public int CarrierPlayerId { get; private set; }
        public bool DeviceDropped { get { return Phase == SpikePhase.Dropped; } }
        public bool IsPlanted
        {
            get { return Phase == SpikePhase.Planted ||
                         Phase == SpikePhase.Defused ||
                         Phase == SpikePhase.Exploded; }
        }
        public int PlantedSite { get; private set; }
        public int PlantedByPlayerId { get; private set; }
        public int DefusedByPlayerId { get; private set; }
        public bool IsDefused { get { return Phase == SpikePhase.Defused; } }
        public bool HasDetonated { get { return Phase == SpikePhase.Exploded; } }
        public int TicksRemaining { get; private set; }
        public int PlantedElapsedTicks { get; private set; }
        public Vector3 DevicePosition { get; private set; }
        public bool HasPosition { get; private set; }
        public SpikeChannel ActiveChannel { get; private set; }
        public int ChannelPlayerId { get; private set; }
        public int ChannelTicks { get; private set; }
        /// <summary>Saved defuse progress: 0 or the checkpoint.</summary>
        public int DefuseSavedTicks { get; private set; }
        public int BeepTier { get; private set; }
        public int BeepCount { get; private set; }
        public int LastBeepElapsedTicks { get; private set; }
        public bool IsDefusing { get { return ActiveChannel == SpikeChannel.Defuse; } }
        /// <summary>Round latch: once a plant completes it never rolls
        /// back (defuse/explosion/round end included). The stage-2 ledger
        /// reads this, not the current phase.</summary>
        public bool TeamPlantedLatch { get; private set; }
        /// <summary>Bumped on reset and every channel start; a stale
        /// token cannot cancel or write the current channel.</summary>
        public int Generation { get; private set; }

        /// <summary>(channel, playerId, resumedFromCheckpoint) - fired the
        /// tick a channel starts, so even a one-tick tap makes its cue.</summary>
        public event Action<SpikeChannel, int, bool> ChannelStarted;
        public event Action<SpikeChannel, int> ChannelCancelled;
        public event Action<int, int> Planted;      // site, player
        public event Action<int> Defused;           // player
        public event Action Detonated;
        public event Action<int> Beeped;            // tier
        public event Action<Vector3> DroppedAt;
        public event Action<int> PickedUp;

        private bool _submitted;
        private long _ticks;
        private int _voluntaryDropperId = -1;
        private long _voluntaryDropTick = -1000000;
        /// <summary>After a voluntary drop the dropper cannot AUTO-pick
        /// the device back up for this long (runtime passes
        /// manual=true for an explicit interact press, which always
        /// works). Without it, dropping at your feet re-picked-up the
        /// same tick through the auto-pickup sweep and handing the
        /// device to a team-mate was impossible.</summary>
        public const float VoluntaryDropPickupGraceSeconds = 1f; // patch v2 spec 4.4
        private SpikeChannel _subKind;
        private int _subPlayer, _subSite;
        private Vector3 _subPosition;
        private int _nextBeepElapsed;
        private bool _justPlanted;

        public SpikeController(SpikeConfig config, int ticksPerSecond)
        {
            Config = config != null ? config : SpikeConfig.CreateDefault();
            TicksPerSecond = Math.Max(1, ticksPerSecond);
            PlantTicks = Config.SecondsToTicks(Config.PlantSeconds, TicksPerSecond);
            DetonationTicks = Config.SecondsToTicks(Config.DetonationSeconds, TicksPerSecond);
            DefuseTicks = Config.SecondsToTicks(Config.DefuseSeconds, TicksPerSecond);
            CheckpointTicks = Config.SecondsToTicks(Config.DefuseCheckpointSeconds, TicksPerSecond);
            MinPlantRoundTicks = Config.SecondsToTicks(Config.MinRoundSecondsToPlant, TicksPerSecond);
            Reset(-1);
        }

        public void Reset(int carrierPlayerId)
        {
            Phase = carrierPlayerId >= 0 ? SpikePhase.Carried : SpikePhase.Dropped;
            CarrierPlayerId = carrierPlayerId;
            PlantedSite = -1; PlantedByPlayerId = -1; DefusedByPlayerId = -1;
            TicksRemaining = 0; PlantedElapsedTicks = 0;
            HasPosition = false; DevicePosition = Vector3.zero;
            ActiveChannel = SpikeChannel.None; ChannelPlayerId = -1;
            ChannelTicks = 0; DefuseSavedTicks = 0;
            BeepTier = 0; BeepCount = 0; LastBeepElapsedTicks = -1;
            _submitted = false; _nextBeepElapsed = 0; _justPlanted = false;
            TeamPlantedLatch = false; Generation++;
            _voluntaryDropperId = -1; _voluntaryDropTick = -1000000;
        }

        // ---- carrying ----------------------------------------------------

        public void CarrierDied() { DropCarrier(DevicePosition, HasPosition); }

        public void CarrierDiedAt(Vector3 position)
        {
            DropCarrier(position, true);
        }

        private void DropCarrier(Vector3 position, bool hasPosition)
        {
            if (IsPlanted) return;
            CancelActiveChannel();
            CarrierPlayerId = -1;
            Phase = SpikePhase.Dropped;
            if (hasPosition) { DevicePosition = position; HasPosition = true; }
            if (DroppedAt != null) DroppedAt(DevicePosition);
        }

        public bool VoluntaryDrop(int playerId, Vector3 position)
        {
            if (!Config.AllowVoluntaryDrop || IsPlanted ||
                playerId != CarrierPlayerId)
                return false;
            _voluntaryDropperId = playerId;
            _voluntaryDropTick = _ticks;
            DropCarrier(position, true);
            return true;
        }

        public void SetCarrier(int playerId)
        {
            if (IsPlanted) return;
            CancelActiveChannel();
            CarrierPlayerId = playerId;
            Phase = playerId >= 0 ? SpikePhase.Carried : SpikePhase.Dropped;
            if (playerId >= 0) HasPosition = false;
        }

        /// <summary>Attackers only, ever; the side fact comes from the
        /// caller but the refusal lives here so no runtime path can
        /// hand a defender the device.</summary>
        public bool TryPickup(int playerId, bool isAttacker, bool alive,
            float distance)
        {
            return TryPickup(playerId, isAttacker, alive, distance, false);
        }

        public bool TryPickup(int playerId, bool isAttacker, bool alive,
            float distance, bool manual)
        {
            if (Phase != SpikePhase.Dropped || !isAttacker || !alive ||
                playerId < 0 || distance > Config.PickupRadiusMetres)
                return false;
            if (!manual && playerId == _voluntaryDropperId &&
                _ticks - _voluntaryDropTick <
                    (long)(VoluntaryDropPickupGraceSeconds * TicksPerSecond))
                return false;
            CarrierPlayerId = playerId;
            Phase = SpikePhase.Carried;
            HasPosition = false;
            _voluntaryDropperId = -1;
            if (PickedUp != null) PickedUp(playerId);
            return true;
        }

        public void ReturnDroppedTo(Vector3 position)
        {
            if (Phase != SpikePhase.Dropped) return;
            DevicePosition = position; HasPosition = true;
        }

        public void SetDevicePosition(Vector3 position)
        {
            DevicePosition = position; HasPosition = true;
        }

        /// <summary>Death of anyone: their channel ends under the same
        /// checkpoint rule as a release; the carrier also drops.</summary>
        public void NotifyPlayerDied(int playerId, Vector3 position)
        {
            if (ActiveChannel != SpikeChannel.None &&
                ChannelPlayerId == playerId)
                CancelActiveChannel();
            if (CarrierPlayerId == playerId && !IsPlanted)
                DropCarrier(position, true);
        }

        public void CancelChannelOf(int playerId)
        {
            CancelChannelOf(playerId, Generation);
        }

        public bool CancelChannelOf(int playerId, int generation)
        {
            if (generation != Generation) return false; // stale token
            if (ActiveChannel == SpikeChannel.None ||
                ChannelPlayerId != playerId)
                return false;
            CancelActiveChannel();
            return true;
        }

        private void CancelActiveChannel()
        {
            if (ActiveChannel == SpikeChannel.None) return;
            SpikeChannel kind = ActiveChannel;
            int player = ChannelPlayerId;
            if (kind == SpikeChannel.Defuse)
                DefuseSavedTicks = ChannelTicks >= CheckpointTicks
                    ? CheckpointTicks : 0;
            ActiveChannel = SpikeChannel.None;
            ChannelPlayerId = -1;
            ChannelTicks = kind == SpikeChannel.Defuse ? DefuseSavedTicks : 0;
            if (Phase == SpikePhase.Planting) Phase = SpikePhase.Carried;
            _submitted = false;
            if (ChannelCancelled != null) ChannelCancelled(kind, player);
        }

        // ---- channel submissions (one tick of held key) -------------------

        /// <summary>eligible = equipped + grounded + inside that site's
        /// PlantZone + alive, re-checked by runtime every tick. Starting
        /// also needs the configured round clock; continuing does not
        /// re-demand it (the clock only shrinks).</summary>
        public bool SubmitPlant(int playerId, bool eligible, int site,
            Vector3 position, int roundTicksRemaining)
        {
            if (!eligible || playerId != CarrierPlayerId || IsPlanted ||
                site < 0)
                return false;
            bool continuing = ActiveChannel == SpikeChannel.Plant &&
                              ChannelPlayerId == playerId;
            if (!continuing && (ActiveChannel != SpikeChannel.None ||
                roundTicksRemaining < MinPlantRoundTicks))
                return false;
            _submitted = true; _subKind = SpikeChannel.Plant;
            _subPlayer = playerId; _subSite = site; _subPosition = position;
            return true;
        }

        /// <summary>Exclusive: a second defender's submission while a
        /// defuse runs is refused, never stacked. Distance is re-checked
        /// every tick, so being pushed out of the radius breaks it.</summary>
        public bool SubmitDefuse(int playerId, bool isDefender, bool alive,
            float distance)
        {
            if (Phase != SpikePhase.Planted || !isDefender || !alive ||
                distance > Config.DefuseRadiusMetres)
                return false;
            if (ActiveChannel == SpikeChannel.Defuse &&
                ChannelPlayerId != playerId)
                return false;
            // Same-tick applicants: lowest player id wins (project rule,
            // deterministic, not claimed fair). An active owner is never
            // displaced; after a release others apply next tick.
            if (_submitted && _subKind == SpikeChannel.Defuse &&
                _subPlayer != playerId && _subPlayer < playerId)
                return false;
            _submitted = true; _subKind = SpikeChannel.Defuse;
            _subPlayer = playerId;
            return true;
        }

        // ---- time ----------------------------------------------------------

        public void Tick()
        {
            _ticks++;
            _justPlanted = false;
            if (Phase == SpikePhase.Planted && !Config.DefuseWinsSameTick)
            {
                AdvanceDetonation();
                if (Phase == SpikePhase.Planted) AdvanceChannel();
            }
            else
            {
                AdvanceChannel();
                if (Phase == SpikePhase.Planted && !_justPlanted)
                    AdvanceDetonation();
            }
            _submitted = false;
        }

        private void AdvanceChannel()
        {
            if (!_submitted)
            {
                CancelActiveChannel();
                return;
            }
            if (ActiveChannel == SpikeChannel.None)
            {
                ActiveChannel = _subKind;
                ChannelPlayerId = _subPlayer;
                bool resumed = _subKind == SpikeChannel.Defuse &&
                               DefuseSavedTicks > 0;
                ChannelTicks = _subKind == SpikeChannel.Defuse
                    ? DefuseSavedTicks : 0;
                if (_subKind == SpikeChannel.Plant) Phase = SpikePhase.Planting;
                Generation++;
                if (ChannelStarted != null)
                    ChannelStarted(_subKind, _subPlayer, resumed);
            }
            else if (ActiveChannel != _subKind ||
                     ChannelPlayerId != _subPlayer)
            {
                return; // exclusive; the owner's missing tick cancels next tick
            }
            ChannelTicks++;
            if (_subKind == SpikeChannel.Plant)
            {
                DevicePosition = _subPosition; HasPosition = true;
                if (ChannelTicks >= PlantTicks)
                {
                    int site = _subSite, player = _subPlayer;
                    ActiveChannel = SpikeChannel.None; ChannelPlayerId = -1;
                    ChannelTicks = 0;
                    CompletePlant(site, player, DetonationTicks);
                    _justPlanted = true;
                }
            }
            else if (ChannelTicks >= DefuseTicks)
            {
                int player = _subPlayer;
                ActiveChannel = SpikeChannel.None; ChannelPlayerId = -1;
                Defuse(player);
            }
        }

        private void AdvanceDetonation()
        {
            TicksRemaining--;
            PlantedElapsedTicks++;
            while (TicksRemaining > 0 &&
                   PlantedElapsedTicks >= _nextBeepElapsed &&
                   Phase == SpikePhase.Planted)
            {
                BeepTier = TierAt(_nextBeepElapsed);
                LastBeepElapsedTicks = _nextBeepElapsed;
                BeepCount++;
                if (Beeped != null) Beeped(BeepTier);
                float rate = Config.BeepRatesPerSecond[BeepTier];
                _nextBeepElapsed += Math.Max(1,
                    Mathf.RoundToInt(TicksPerSecond / rate));
            }
            if (TicksRemaining <= 0) Detonate();
        }

        public int TierAt(int elapsedTicks)
        {
            for (int i = 0; i < Config.BeepTierEndSeconds.Length; i++)
                if (elapsedTicks < Config.SecondsToTicks(
                        Config.BeepTierEndSeconds[i], TicksPerSecond))
                    return i;
            return Config.BeepTierEndSeconds.Length;
        }

        // ---- ISpikeState completions (debug verbs share these) ------------

        public bool Plant(int site, int playerId, int detonationTicks)
        {
            if (IsPlanted) return false;
            CancelActiveChannel();
            CompletePlant(site, playerId,
                detonationTicks > 0 ? detonationTicks : DetonationTicks);
            return true;
        }

        private void CompletePlant(int site, int playerId, int ticks)
        {
            Phase = SpikePhase.Planted;
            PlantedSite = site;
            PlantedByPlayerId = playerId;
            CarrierPlayerId = -1;
            TicksRemaining = Math.Max(1, ticks);
            PlantedElapsedTicks = 0;
            DefuseSavedTicks = 0;
            BeepCount = 0; LastBeepElapsedTicks = -1; BeepTier = 0;
            TeamPlantedLatch = true;
            // First pulse one tier-0 interval after the plant, so it never
            // stacks on the planted cue; the detonation tick never beeps.
            _nextBeepElapsed = Math.Max(1, Mathf.RoundToInt(
                TicksPerSecond / Config.BeepRatesPerSecond[0]));
            if (Planted != null) Planted(site, playerId);
        }

        public bool Defuse(int playerId)
        {
            if (Phase != SpikePhase.Planted) return false;
            Phase = SpikePhase.Defused;
            DefusedByPlayerId = playerId;
            ActiveChannel = SpikeChannel.None; ChannelPlayerId = -1;
            if (Defused != null) Defused(playerId);
            return true;
        }

        public void Detonate()
        {
            if (Phase != SpikePhase.Planted) return;
            Phase = SpikePhase.Exploded;
            TicksRemaining = 0;
            ActiveChannel = SpikeChannel.None; ChannelPlayerId = -1;
            // Synchronous on purpose: runtime applies explosion damage
            // inside this call, before the state machine adjudicates.
            if (Detonated != null) Detonated();
        }

        /// <summary>Core lethal, linear to zero at the outer radius,
        /// zero beyond. Project estimate, all numbers in the config.</summary>
        public int DamageAt(float distance)
        {
            if (distance <= Config.CoreRadiusMetres) return Config.CoreDamage;
            if (distance >= Config.OuterRadiusMetres) return 0;
            float t = (distance - Config.CoreRadiusMetres) /
                      (Config.OuterRadiusMetres - Config.CoreRadiusMetres);
            return Mathf.RoundToInt(Config.CoreDamage * (1f - t));
        }

        public float ChannelFraction
        {
            get
            {
                if (ActiveChannel == SpikeChannel.Plant)
                    return PlantTicks > 0 ? ChannelTicks / (float)PlantTicks : 0f;
                if (ActiveChannel == SpikeChannel.Defuse || DefuseSavedTicks > 0)
                    return DefuseTicks > 0
                        ? (ActiveChannel == SpikeChannel.Defuse
                            ? ChannelTicks : DefuseSavedTicks) / (float)DefuseTicks
                        : 0f;
                return 0f;
            }
        }
    }
}
