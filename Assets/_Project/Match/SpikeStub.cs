using System;

namespace FpsTraining.Match
{
    /// <summary>
    /// The device as the match state machine sees it. Stage 3's real
    /// carry / plant / defuse interaction implements this same seam and
    /// calls Plant or Defuse only when a channel has actually completed;
    /// stage 2 drives it through SpikeStub and the debug panel. Times
    /// are whole ticks, sites are -1 or (int)SiteId, and Tick is called
    /// by the state machine alone, once per match tick while planted.
    /// </summary>
    public interface ISpikeState
    {
        int CarrierPlayerId { get; }
        bool DeviceDropped { get; }
        bool IsPlanted { get; }
        int PlantedSite { get; }
        int PlantedByPlayerId { get; }
        int DefusedByPlayerId { get; }
        bool IsDefused { get; }
        bool HasDetonated { get; }
        int TicksRemaining { get; }

        void Reset(int carrierPlayerId);
        void CarrierDied();
        void SetCarrier(int playerId);
        bool Plant(int site, int playerId, int detonationTicks);
        bool Defuse(int playerId);
        void Detonate();
        void Tick();
    }

    /// <summary>
    /// A test stub, honestly named: no model, no channel, no sound, no
    /// pickup interaction. It holds the carrier, the planted site and
    /// the detonation clock so round adjudication, income and the HUD
    /// reservation can be finished and tested before stage 3 exists.
    /// Detonation happens when the clock reaches zero on a Tick; a
    /// defuse submitted before that tick has already ended the round,
    /// which is the state machine's boundary rule, not luck.
    /// </summary>
    public sealed class SpikeStub : ISpikeState
    {
        public int CarrierPlayerId { get; private set; }
        public bool DeviceDropped { get; private set; }
        public bool IsPlanted { get; private set; }
        public int PlantedSite { get; private set; }
        public int PlantedByPlayerId { get; private set; }
        public int DefusedByPlayerId { get; private set; }
        public bool IsDefused { get; private set; }
        public bool HasDetonated { get; private set; }
        public int TicksRemaining { get; private set; }

        public SpikeStub()
        {
            Reset(-1);
        }

        public void Reset(int carrierPlayerId)
        {
            CarrierPlayerId = carrierPlayerId;
            DeviceDropped = false;
            IsPlanted = false;
            PlantedSite = -1;
            PlantedByPlayerId = -1;
            DefusedByPlayerId = -1;
            IsDefused = false;
            HasDetonated = false;
            TicksRemaining = 0;
        }

        public void CarrierDied()
        {
            if (IsPlanted) return;
            CarrierPlayerId = -1;
            DeviceDropped = true;
        }

        public void SetCarrier(int playerId)
        {
            if (IsPlanted) return;
            CarrierPlayerId = playerId;
            DeviceDropped = playerId < 0;
        }

        public bool Plant(int site, int playerId, int detonationTicks)
        {
            if (IsPlanted || IsDefused || HasDetonated) return false;
            IsPlanted = true;
            PlantedSite = site;
            PlantedByPlayerId = playerId;
            CarrierPlayerId = -1;
            DeviceDropped = false;
            TicksRemaining = Math.Max(1, detonationTicks);
            return true;
        }

        public bool Defuse(int playerId)
        {
            if (!IsPlanted || IsDefused || HasDetonated) return false;
            IsDefused = true;
            DefusedByPlayerId = playerId;
            return true;
        }

        public void Detonate()
        {
            if (!IsPlanted || IsDefused) return;
            HasDetonated = true;
            TicksRemaining = 0;
        }

        public void Tick()
        {
            if (!IsPlanted || IsDefused || HasDetonated) return;
            TicksRemaining--;
            if (TicksRemaining <= 0) Detonate();
        }
    }
}
