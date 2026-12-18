using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>The four human inventory slots. Values 0/1/2 are the
    /// weapon controller's slot indexes on purpose, so a request result
    /// hands straight to EquipLoadoutSlot; Spike is key 4.</summary>
    public enum InventorySlot
    {
        Primary = 0,
        Sidearm = 1,
        Knife = 2,
        Spike = 3
    }

    /// <summary>How a plant channel is held once the device is out.
    /// The slot-4 key ALWAYS plants while held (b21 fix: equipping
    /// with 4 and then holding 4 is the muscle memory players bring,
    /// and the old fire-only default made that a dead key - worse,
    /// re-pressing 4 toggled straight back to the gun). The setting
    /// only decides whether the fire button ALSO plants: HoldFire
    /// (the patch-v2 default, value kept for saved prefs) means
    /// fire-or-4; HoldSlotKey means 4 only, fire does nothing with
    /// the device out.</summary>
    public enum PlantInputMode
    {
        HoldFire = 0,
        HoldSlotKey = 1
    }

    /// <summary>How a defuse channel is held. HoldInteract is the
    /// long-standing hold-F; HoldSlotKey holds the slot-4 key instead.
    /// Pickup stays on F either way, and defuse wins a shared key.</summary>
    public enum DefuseInputMode
    {
        HoldInteract = 0,
        HoldSlotKey = 1
    }

    /// <summary>The last thing that asked the inventory to change,
    /// for the debug overlay. Recorded on every request, accepted or
    /// not, so a swallowed key is visible instead of silent.</summary>
    public enum InventoryInput
    {
        None = 0,
        SlotKey = 1,
        PreviousKey = 2,
        Cycle = 3,
        Pickup = 4,
        Drop = 5,
        Death = 6,
        RoundReset = 7,
        ExternalEquip = 8,
        ReleaseLocks = 9
    }

    public enum InventoryChannel
    {
        None = 0,
        Plant = 1,
        Defuse = 2
    }

    /// <summary>Player-facing inventory options. Persisted by
    /// InventorySettings (PlayerPrefs) until the settings UI grows
    /// rows for them; GameSettings and Stage5Settings live in other
    /// owners' files, so nothing here reaches into either.</summary>
    public sealed class InventoryConfig
    {
        /// <summary>Pressing 4 with the device out returns to the
        /// previous weapon - on RELEASE, and only if that press did
        /// not start a plant channel, so holding 4 in a site plants
        /// instead of swapping away (SpikeKeyHoldTracker). Off keeps
        /// 4 as equip/plant-only (Q still works).</summary>
        public bool ToggleSpikeReturnsToPrevious = true;
        /// <summary>The starting pistol may be dropped with G for a
        /// team-mate. Bought sidearms always may; the knife never.</summary>
        public bool CanDropStartingPistol = true;
        public PlantInputMode PlantInput = PlantInputMode.HoldFire;
        public DefuseInputMode DefuseInput = DefuseInputMode.HoldInteract;
        /// <summary>b19 auto-pickup, default ON: walking over a
        /// dropped weapon whose slot is empty picks it up, and the
        /// dropped device is picked up by walking over it. OFF: both
        /// need a manual F (bots still auto-pick the device).</summary>
        public bool AutoPickup = true;
        /// <summary>Estimated: weapon auto-pickup radius, metres
        /// (matches the manual-F reach).</summary>
        public float AutoPickupRadiusMetres = 2.2f;
        /// <summary>Estimated: weapon auto-pickup scan throttle.</summary>
        public float AutoPickupIntervalSeconds = 0.1f;
        /// <summary>Estimated: after the human drops a weapon with
        /// G, auto-pickup ignores that drop this long so it is not
        /// instantly re-grabbed. Manual F never checks this.</summary>
        public float AutoPickupSelfDropGraceSeconds = 1f;
        /// <summary>Equip-lock fallback: a lock whose completion
        /// notice never arrives force-releases this long after the
        /// equip should have finished. Never blocks slot switching.</summary>
        public float EquipLockGraceSeconds = 0.3f;

        public InventoryConfig Clone()
        {
            return (InventoryConfig)MemberwiseClone();
        }
    }

    /// <summary>What one request did. CancelChannel tells the runtime
    /// to cancel the device channel and drop the movement lock in the
    /// same tick; the inventory has already cleared its own flags.</summary>
    public struct InventoryResult
    {
        public bool Accepted;
        public bool Changed;
        public bool CancelChannel;
        public InventorySlot From;
        public InventorySlot To;
        public string Reason;

        public static InventoryResult Refused(InventorySlot at, string reason)
        {
            return new InventoryResult
            {
                Accepted = false, Changed = false, CancelChannel = false,
                From = at, To = at, Reason = reason
            };
        }
    }

    /// <summary>Debug-overlay data: current/previous slot, every
    /// slot's occupancy, the three lock flags, the live channel and
    /// the most recent input. A plain struct, built on demand, so the
    /// overlay and EditMode tests read the same truth.</summary>
    public struct InventoryDebugSnapshot
    {
        public InventorySlot Current;
        public InventorySlot Previous;
        public bool HasPrimary;
        public bool HasSidearm;
        public bool HasKnife;
        public bool HasSpike;
        public bool Alive;
        public bool EquipLocked;
        public bool MovementLocked;
        public bool WeaponLocked;
        public InventoryChannel Channel;
        public InventoryInput LastInput;
        public float LastInputAt;
        /// <summary>When a stuck equip lock force-releases, -1 when
        /// no equip lock is held.</summary>
        public float EquipLockForceReleaseAt;
    }

    /// <summary>
    /// The human player's four slots as one request-driven state
    /// machine: primary / sidearm / knife / spike, single source of
    /// truth for what is in hand. Pure logic - no Unity objects, time
    /// is passed in - so EditMode tests drive whole key sequences
    /// (4 then 1/2/3/Q/4/wheel) without a scene.
    ///
    /// Rules that fix patch v2 item 4:
    /// - Selection is never locked. 1/2/3, Q, 4 and the wheel switch
    ///   immediately, mid-equip and mid-channel; switching cancels
    ///   the channel instead of the input being eaten.
    /// - The equip lock only gates actions (fire / starting a
    ///   channel), expires on the equip-complete notice, and
    ///   force-releases at equip start + duration + grace if that
    ///   notice is ever lost.
    /// - ReleaseLocks is the one door that clears the weapon lock,
    ///   the movement lock and channel progress. Cancel, leaving the
    ///   plant zone, switching slots, death, round reset, pickup and
    ///   drop all pass through it. A switch releases the channel and
    ///   movement locks first and only then starts the new equip
    ///   lock, so releasing can never clear a fresh equip.
    /// - The wheel steps through occupied slots only, spike included;
    ///   empty slots never eat a notch.
    /// Occupancy itself (bought, dropped, carrier) is owned by the
    /// match layer; SyncOccupancy mirrors it in and repairs the
    /// current slot if the item in hand vanished (planted, dropped
    /// on death, refunded).
    /// </summary>
    public sealed class InventoryController
    {
        private readonly bool[] _occupied = new bool[4];
        private InventoryConfig _config = new InventoryConfig();
        private bool _equipLockHeld;
        private float _equipStartedAt;
        private float _equipDuration;

        public InventorySlot Current { get; private set; }
        public InventorySlot Previous { get; private set; }
        public bool Alive { get; private set; }
        public InventoryChannel Channel { get; private set; }
        public InventoryInput LastInput { get; private set; }
        public float LastInputAt { get; private set; }
        public InventoryConfig Config { get { return _config; } }

        /// <summary>Equip seconds per slot, supplied by the runtime
        /// (weapon asset / SpikeConfig). Defaults to instant so pure
        /// tests that do not care about timing stay simple.</summary>
        public Func<InventorySlot, float> EquipSecondsFor;

        public InventoryController()
        {
            _occupied[(int)InventorySlot.Knife] = true;
            Current = InventorySlot.Knife;
            Previous = InventorySlot.Knife;
            Alive = true;
            Channel = InventoryChannel.None;
            LastInput = InventoryInput.None;
            LastInputAt = -1f;
        }

        public void ApplyConfig(InventoryConfig config)
        {
            if (config != null)
                _config = config.Clone();
        }

        public bool IsOccupied(InventorySlot slot)
        {
            return _occupied[(int)slot];
        }

        public bool SpikeEquipped
        {
            get { return Current == InventorySlot.Spike && IsOccupied(InventorySlot.Spike); }
        }

        /// <summary>Best gun slot: primary, else sidearm, else knife.
        /// The spike is never the "best weapon" a drop falls back to.</summary>
        public InventorySlot BestWeaponSlot
        {
            get
            {
                if (_occupied[(int)InventorySlot.Primary]) return InventorySlot.Primary;
                if (_occupied[(int)InventorySlot.Sidearm]) return InventorySlot.Sidearm;
                return InventorySlot.Knife;
            }
        }

        // ---- locks ---------------------------------------------------

        public bool IsEquipLocked(float now)
        {
            if (!_equipLockHeld)
                return false;
            if (now >= EquipLockForceReleaseAt)
            {
                // The completion notice never came (interrupted equip,
                // presentation hiccup): release rather than strand the
                // player with a dead trigger.
                _equipLockHeld = false;
                return false;
            }
            return true;
        }

        public float EquipLockForceReleaseAt
        {
            get
            {
                return _equipLockHeld
                    ? _equipStartedAt + _equipDuration +
                      Math.Max(0f, _config.EquipLockGraceSeconds)
                    : -1f;
            }
        }

        /// <summary>Per-tick housekeeping: enforce the equip-lock
        /// deadline. Returns true on the tick a stuck lock was
        /// force-released, so the runtime can refresh presentation.</summary>
        public bool Tick(float now)
        {
            bool wasHeld = _equipLockHeld;
            bool locked = IsEquipLocked(now);
            return wasHeld && !locked && now >= _equipStartedAt + _equipDuration;
        }

        public void NotifyEquipComplete()
        {
            _equipLockHeld = false;
        }

        /// <summary>Movement is locked exactly while a channel runs;
        /// derived, so it cannot outlive the channel that took it.</summary>
        public bool MovementLocked
        {
            get { return Channel != InventoryChannel.None; }
        }

        /// <summary>Fire is locked by the device in hand, a running
        /// channel or an unfinished equip. Selection never is.</summary>
        public bool WeaponLocked(float now)
        {
            return SpikeEquipped || Channel != InventoryChannel.None ||
                   IsEquipLocked(now);
        }

        public bool FireAllowed(float now)
        {
            return Alive && !WeaponLocked(now);
        }

        public bool SelectionAllowed
        {
            get { return Alive; }
        }

        /// <summary>Start a channel lock. Plant needs the device out
        /// and its equip finished; defuse works with any slot out
        /// (the defender never carries the device). The runtime owns
        /// zone/distance eligibility and the SpikeController itself.</summary>
        public bool BeginChannel(InventoryChannel kind, float now)
        {
            if (!Alive || kind == InventoryChannel.None ||
                Channel != InventoryChannel.None)
                return false;
            if (kind == InventoryChannel.Plant &&
                (!SpikeEquipped || IsEquipLocked(now)))
                return false;
            Channel = kind;
            return true;
        }

        /// <summary>The one lock-release door: weapon lock, movement
        /// lock and channel progress all clear together, idempotently.
        /// Callers that then equip something (pickup, drop fallback)
        /// release first and begin the new equip lock after.</summary>
        public InventoryResult ReleaseLocks(float now)
        {
            Record(InventoryInput.ReleaseLocks, now);
            bool hadChannel = Channel != InventoryChannel.None;
            Channel = InventoryChannel.None;
            _equipLockHeld = false;
            return new InventoryResult
            {
                Accepted = true, Changed = hadChannel,
                CancelChannel = hadChannel,
                From = Current, To = Current, Reason = "locks released"
            };
        }

        // ---- requests --------------------------------------------------

        /// <summary>1/2/3/4. Any time, including mid-channel and
        /// mid-equip. Pressing 4 with the device already out returns
        /// to the previous weapon when the toggle option is on;
        /// pressing the current weapon slot is a harmless no-op.</summary>
        public InventoryResult RequestSlot(InventorySlot slot, float now)
        {
            Record(InventoryInput.SlotKey, now);
            if (!Alive)
                return InventoryResult.Refused(Current, "dead");
            if (slot == Current)
            {
                if (slot == InventorySlot.Spike &&
                    _config.ToggleSpikeReturnsToPrevious)
                    return SwitchTo(Previous, now, "4 toggles back");
                return new InventoryResult
                {
                    Accepted = true, Changed = false, CancelChannel = false,
                    From = Current, To = Current, Reason = "already in hand"
                };
            }
            if (!IsOccupied(slot))
                return InventoryResult.Refused(Current, "empty slot");
            return SwitchTo(slot, now, "slot key");
        }

        /// <summary>Q: back to the previous slot, spike included, so
        /// Q toggles gun/device and gun/gun alike. Falls back to the
        /// best weapon when the previous slot has emptied since.</summary>
        public InventoryResult RequestPrevious(float now)
        {
            Record(InventoryInput.PreviousKey, now);
            if (!Alive)
                return InventoryResult.Refused(Current, "dead");
            InventorySlot target = Previous;
            if (target == Current || !IsOccupied(target))
                target = BestWeaponSlot;
            if (target == Current)
                return InventoryResult.Refused(Current, "nothing to switch to");
            return SwitchTo(target, now, "previous weapon");
        }

        /// <summary>Wheel: step through occupied slots, spike
        /// included, skipping empty ones. Sign is direction; every
        /// notch is a step, never merged away.</summary>
        public InventoryResult RequestCycle(int steps, float now)
        {
            Record(InventoryInput.Cycle, now);
            if (!Alive)
                return InventoryResult.Refused(Current, "dead");
            if (steps == 0)
                return InventoryResult.Refused(Current, "no wheel step");
            int direction = steps > 0 ? 1 : -1;
            InventorySlot at = Current;
            for (int i = 0; i < Math.Abs(steps); i++)
            {
                InventorySlot next = at;
                for (int probe = 1; probe <= 4; probe++)
                {
                    InventorySlot candidate =
                        (InventorySlot)(((int)at + direction * probe) & 3);
                    if (IsOccupied(candidate))
                    {
                        next = candidate;
                        break;
                    }
                }
                at = next;
            }
            if (at == Current)
                return InventoryResult.Refused(Current, "only one slot occupied");
            return SwitchTo(at, now, "wheel");
        }

        /// <summary>An equip the match layer already performed (buy,
        /// weapon pickup, debug grant): mirror it so Current stays
        /// the single truth instead of a second copy drifting.</summary>
        public InventoryResult ForceCurrent(InventorySlot slot, float now)
        {
            Record(InventoryInput.ExternalEquip, now);
            _occupied[(int)slot] = true;
            if (slot == Current)
            {
                BeginEquip(slot, now);
                return new InventoryResult
                {
                    Accepted = true, Changed = false, CancelChannel = false,
                    From = Current, To = Current, Reason = "external equip"
                };
            }
            return SwitchTo(slot, now, "external equip");
        }

        /// <summary>Picked an item up. Releases locks first (a pickup
        /// never runs under a channel), then optionally draws it:
        /// weapon pickups draw, the device is only carried until 4.</summary>
        public InventoryResult OnPickup(InventorySlot slot, float now,
            bool autoEquip)
        {
            Record(InventoryInput.Pickup, now);
            bool hadChannel = Channel != InventoryChannel.None;
            Channel = InventoryChannel.None;
            _equipLockHeld = false;
            _occupied[(int)slot] = true;
            if (!autoEquip || slot == Current || !Alive)
            {
                // Same-slot swap still pays the new weapon's equip.
                if (autoEquip && slot == Current && Alive)
                    BeginEquip(slot, now);
                return new InventoryResult
                {
                    Accepted = true, Changed = false,
                    CancelChannel = hadChannel,
                    From = Current, To = Current, Reason = "picked up"
                };
            }
            InventoryResult result = SwitchTo(slot, now, "pickup draw");
            result.CancelChannel = result.CancelChannel || hadChannel;
            return result;
        }

        /// <summary>Dropped an item (G, or H for the device). The
        /// knife refuses; the starting pistol refuses only when the
        /// option says so. Dropping what is in hand draws the best
        /// remaining weapon; dropping a carried slot changes nothing
        /// in hand. Occupancy clears here, the world drop itself is
        /// the match layer's.</summary>
        public InventoryResult OnDrop(InventorySlot slot, float now,
            bool isStartingPistol = false)
        {
            Record(InventoryInput.Drop, now);
            if (slot == InventorySlot.Knife)
                return InventoryResult.Refused(Current, "knife cannot be dropped");
            if (!IsOccupied(slot))
                return InventoryResult.Refused(Current, "slot already empty");
            if (isStartingPistol && !_config.CanDropStartingPistol)
                return InventoryResult.Refused(Current,
                    "starting pistol drop disabled");
            bool hadChannel = Channel != InventoryChannel.None;
            Channel = InventoryChannel.None;
            _equipLockHeld = false;
            _occupied[(int)slot] = false;
            if (Previous == slot)
                Previous = FirstOccupiedExcept(Current);
            if (Current != slot)
            {
                return new InventoryResult
                {
                    Accepted = true, Changed = false,
                    CancelChannel = hadChannel,
                    From = Current, To = Current, Reason = "dropped carried slot"
                };
            }
            InventoryResult result =
                SwitchTo(BestWeaponSlot, now, "drop fallback");
            result.CancelChannel = result.CancelChannel || hadChannel;
            return result;
        }

        /// <summary>Death: device leaves the inventory (the match
        /// drops it in the world), every lock releases, and the
        /// recorded slot falls back to the best weapon so respawn
        /// and spectate never show a device in a dead hand.</summary>
        public InventoryResult OnDeath(float now)
        {
            Record(InventoryInput.Death, now);
            bool hadChannel = Channel != InventoryChannel.None;
            Channel = InventoryChannel.None;
            _equipLockHeld = false;
            _occupied[(int)InventorySlot.Spike] = false;
            Alive = false;
            InventorySlot from = Current;
            Current = BestWeaponSlot;
            Previous = FirstOccupiedExcept(Current);
            return new InventoryResult
            {
                Accepted = true, Changed = from != Current,
                CancelChannel = hadChannel,
                From = from, To = Current, Reason = "death"
            };
        }

        /// <summary>Round setup: fresh occupancy, best weapon in
        /// hand, no locks survive the reset.</summary>
        public InventoryResult OnRoundReset(bool hasPrimary,
            bool hasSidearm, bool carriesSpike, float now)
        {
            Record(InventoryInput.RoundReset, now);
            bool hadChannel = Channel != InventoryChannel.None;
            Channel = InventoryChannel.None;
            _equipLockHeld = false;
            Alive = true;
            _occupied[(int)InventorySlot.Primary] = hasPrimary;
            _occupied[(int)InventorySlot.Sidearm] = hasSidearm;
            _occupied[(int)InventorySlot.Knife] = true;
            _occupied[(int)InventorySlot.Spike] = carriesSpike;
            InventorySlot from = Current;
            Current = BestWeaponSlot;
            Previous = FirstOccupiedExcept(Current);
            return new InventoryResult
            {
                Accepted = true, Changed = from != Current,
                CancelChannel = hadChannel,
                From = from, To = Current, Reason = "round reset"
            };
        }

        /// <summary>Mirror match-layer occupancy (buy, refund, plant,
        /// carrier change). If the item in hand vanished, fall back
        /// to the best weapon and cancel any channel; otherwise this
        /// is a silent no-op safe to call every tick.</summary>
        public InventoryResult SyncOccupancy(bool hasPrimary,
            bool hasSidearm, bool carriesSpike, float now)
        {
            _occupied[(int)InventorySlot.Primary] = hasPrimary;
            _occupied[(int)InventorySlot.Sidearm] = hasSidearm;
            _occupied[(int)InventorySlot.Knife] = true;
            _occupied[(int)InventorySlot.Spike] = carriesSpike;
            if (IsOccupied(Current))
            {
                if (Previous == Current || !IsOccupied(Previous))
                    Previous = FirstOccupiedExcept(Current);
                return new InventoryResult
                {
                    Accepted = true, Changed = false, CancelChannel = false,
                    From = Current, To = Current, Reason = "occupancy synced"
                };
            }
            bool hadChannel = Channel != InventoryChannel.None;
            Channel = InventoryChannel.None;
            _equipLockHeld = false;
            InventorySlot from = Current;
            // Back to the weapon that was out before (a plant returns
            // to the gun in hand before slot 4, not the best gun).
            Current = IsOccupied(Previous) &&
                      Previous != InventorySlot.Spike
                ? Previous
                : BestWeaponSlot;
            Previous = FirstOccupiedExcept(Current);
            BeginEquip(Current, now);
            return new InventoryResult
            {
                Accepted = true, Changed = true,
                CancelChannel = hadChannel,
                From = from, To = Current, Reason = "held item vanished"
            };
        }

        public InventoryDebugSnapshot GetDebugSnapshot(float now)
        {
            return new InventoryDebugSnapshot
            {
                Current = Current,
                Previous = Previous,
                HasPrimary = IsOccupied(InventorySlot.Primary),
                HasSidearm = IsOccupied(InventorySlot.Sidearm),
                HasKnife = IsOccupied(InventorySlot.Knife),
                HasSpike = IsOccupied(InventorySlot.Spike),
                Alive = Alive,
                EquipLocked = IsEquipLocked(now),
                MovementLocked = MovementLocked,
                WeaponLocked = WeaponLocked(now),
                Channel = Channel,
                LastInput = LastInput,
                LastInputAt = LastInputAt,
                EquipLockForceReleaseAt = EquipLockForceReleaseAt
            };
        }

        // ---- internals ---------------------------------------------------

        private InventoryResult SwitchTo(InventorySlot slot, float now,
            string reason)
        {
            if (slot == Current || !IsOccupied(slot))
                return InventoryResult.Refused(Current,
                    slot == Current ? "already in hand" : "empty slot");
            // ReleaseLocks order: channel/movement/weapon locks clear
            // before the new equip lock starts, so the release can
            // never eat the fresh equip.
            bool hadChannel = Channel != InventoryChannel.None;
            Channel = InventoryChannel.None;
            _equipLockHeld = false;
            InventorySlot from = Current;
            Current = slot;
            // A just-dropped slot must not become the Q target.
            Previous = IsOccupied(from) ? from : FirstOccupiedExcept(slot);
            BeginEquip(slot, now);
            return new InventoryResult
            {
                Accepted = true, Changed = true,
                CancelChannel = hadChannel,
                From = from, To = slot, Reason = reason
            };
        }

        private void BeginEquip(InventorySlot slot, float now)
        {
            float seconds = EquipSecondsFor != null
                ? Math.Max(0f, EquipSecondsFor(slot)) : 0f;
            _equipStartedAt = now;
            _equipDuration = seconds;
            _equipLockHeld = seconds > 0f;
        }

        private InventorySlot FirstOccupiedExcept(InventorySlot except)
        {
            InventorySlot[] order =
            {
                InventorySlot.Primary, InventorySlot.Sidearm,
                InventorySlot.Knife, InventorySlot.Spike
            };
            for (int i = 0; i < order.Length; i++)
                if (order[i] != except && IsOccupied(order[i]))
                    return order[i];
            return except;
        }

        private void Record(InventoryInput input, float now)
        {
            LastInput = input;
            LastInputAt = now;
        }
    }

    /// <summary>Which held inputs count as "planting" (b21 fix).
    /// The slot key always counts, in both saved modes, so a player
    /// who equipped with 4 can simply keep / again hold 4 in the
    /// site; the setting only adds or removes the fire button.
    /// Pure so EditMode pins both modes and the HUD label builder
    /// in SpikeRuntime/MatchHud5 can be checked against it.</summary>
    public static class PlantInputLogic
    {
        public static bool SlotKeyPlants(PlantInputMode mode)
        {
            return true; // both modes; see PlantInputMode
        }

        public static bool FirePlants(PlantInputMode mode)
        {
            return mode == PlantInputMode.HoldFire;
        }

        public static bool PlantHeld(PlantInputMode mode,
            bool fireHeld, bool slotKeyHeld)
        {
            return slotKeyHeld || (FirePlants(mode) && fireHeld);
        }
    }

    /// <summary>
    /// One press of the slot-4 key, resolved over time (b21 fix for
    /// "按4下不了包"). The old code answered a press with the device
    /// out by toggling back to the gun on the press tick, so holding
    /// 4 to plant swapped the device away before the channel logic
    /// ever saw the hold - in HoldSlotKey mode too, unless the whole
    /// equip+plant was one unbroken hold from the gun.
    ///
    /// Now: a press with the device out only ARMS a pending toggle.
    /// The toggle fires on release, and only if no plant channel
    /// ran during that press. Holding 4 in a site therefore plants
    /// (PlantInputLogic makes the hold count) and releasing after
    /// the channel cancels/completes stays on the device; a tap
    /// anywhere else still swaps back, just on release instead of
    /// press. A press from a gun is a plain equip and never arms
    /// anything, so one unbroken hold equips and then plants.
    /// Pure logic, time passed in, so EditMode drives whole
    /// press/hold/release sequences without a scene; SpikeRuntime
    /// feeds it the queued press, the held snapshot and whether a
    /// plant channel is live, once per tick.
    /// </summary>
    public sealed class SpikeKeyHoldTracker
    {
        /// <summary>Release-toggle only for a tap (Opus P1-5):
        /// holding 4 longer than this - planting, or trying to
        /// plant outside the zone / airborne - stays on the
        /// device when released.</summary>
        public const float TapMaxSeconds = 0.25f;

        private bool _pendingToggle;
        private bool _plantChannelSeen;
        private float _pressedAt = -1f;

        public bool TogglePending { get { return _pendingToggle; } }
        public bool PlantChannelSeen { get { return _plantChannelSeen; } }
        public float PressedAt { get { return _pressedAt; } }

        /// <summary>A queued slot-4 press arrived. Returns true when
        /// the caller should equip the device now (it was not out);
        /// false when the press was absorbed here - either it armed
        /// the release-toggle, or the toggle option is off and the
        /// press is equip/plant-only. A second press while one is
        /// already armed (key repeat never queues, but a re-press
        /// after a lost release can) re-arms and clears the plant
        /// memory: the new press is judged on its own.</summary>
        public bool OnPress(bool spikeEquipped, bool toggleEnabled,
            float now)
        {
            if (!spikeEquipped)
            {
                Cancel();
                return true;
            }
            _pendingToggle = toggleEnabled;
            _plantChannelSeen = false;
            _pressedAt = now;
            return false;
        }

        /// <summary>Per-tick feed, after selection and before the
        /// channel submission of the same tick is judged elsewhere:
        /// plantChannelActive is the channel state carried INTO this
        /// tick, which is exactly what a release this tick must not
        /// undo. Returns true on the one tick the caller should
        /// toggle back to the previous weapon. Losing the device
        /// (planted, dropped, death, another slot chosen) cancels
        /// the pending toggle silently instead of swapping a gun
        /// the player already chose.</summary>
        public bool OnTick(bool slotKeyHeld, bool spikeEquipped,
            bool plantChannelActive, float now = -1f)
        {
            if (!_pendingToggle)
                return false;
            if (!spikeEquipped)
            {
                Cancel();
                return false;
            }
            if (plantChannelActive)
                _plantChannelSeen = true;
            if (slotKeyHeld)
                return false;
            bool tap = now < 0f || _pressedAt < 0f ||
                now - _pressedAt < TapMaxSeconds;
            bool toggle = !_plantChannelSeen && tap;
            Cancel();
            return toggle;
        }

        /// <summary>Forget any armed press: another selection input,
        /// a panel, a phase change, death or a drop superseded it,
        /// so its later release must not swap weapons.</summary>
        public void Cancel()
        {
            _pendingToggle = false;
            _plantChannelSeen = false;
            _pressedAt = -1f;
        }
    }

    /// <summary>b19 weapon auto-pickup judgement, pure so EditMode
    /// pins the boundaries: enabled, slot empty, inside radius, and
    /// not inside the self-drop grace (selfDroppedAt &lt; 0 = not a
    /// self drop). Manual F bypasses this entirely.</summary>
    public static class AutoPickupLogic
    {
        public static bool ShouldAutoPickupWeapon(bool enabled,
            bool slotEmpty, float distance, float radius,
            float selfDroppedAt, float now, float graceSeconds)
        {
            if (!enabled || !slotEmpty) return false;
            if (distance > radius) return false;
            if (selfDroppedAt >= 0f &&
                now - selfDroppedAt < graceSeconds) return false;
            return true;
        }
    }

    /// <summary>
    /// PlayerPrefs home for the inventory options, next to the
    /// controller they configure. GameSettings / Stage5Settings are
    /// other owners' files (Stage5Settings even has a frozen field
    /// table), so these four keys live here until the settings UI
    /// grows rows that call Load/Save and then
    /// SpikeRuntime.RefreshInventoryConfig.
    /// </summary>
    public static class InventorySettings
    {
        public const string PlantInputKey = "inventory.plantInput";
        public const string DefuseInputKey = "inventory.defuseInput";
        public const string ToggleSpikeKey = "inventory.toggleSpike";
        public const string DropStartingPistolKey =
            "inventory.dropStartingPistol";
        public const string AutoPickupKey = "inventory.autoPickup";

        public static InventoryConfig Load()
        {
            InventoryConfig config = new InventoryConfig();
            config.PlantInput = (PlantInputMode)Mathf.Clamp(
                PlayerPrefs.GetInt(PlantInputKey, (int)config.PlantInput),
                0, 1);
            config.DefuseInput = (DefuseInputMode)Mathf.Clamp(
                PlayerPrefs.GetInt(DefuseInputKey, (int)config.DefuseInput),
                0, 1);
            config.ToggleSpikeReturnsToPrevious =
                PlayerPrefs.GetInt(ToggleSpikeKey,
                    config.ToggleSpikeReturnsToPrevious ? 1 : 0) != 0;
            config.CanDropStartingPistol =
                PlayerPrefs.GetInt(DropStartingPistolKey,
                    config.CanDropStartingPistol ? 1 : 0) != 0;
            config.AutoPickup =
                PlayerPrefs.GetInt(AutoPickupKey,
                    config.AutoPickup ? 1 : 0) != 0;
            return config;
        }

        public static void Save(InventoryConfig config)
        {
            if (config == null)
                return;
            PlayerPrefs.SetInt(PlantInputKey, (int)config.PlantInput);
            PlayerPrefs.SetInt(DefuseInputKey, (int)config.DefuseInput);
            PlayerPrefs.SetInt(ToggleSpikeKey,
                config.ToggleSpikeReturnsToPrevious ? 1 : 0);
            PlayerPrefs.SetInt(DropStartingPistolKey,
                config.CanDropStartingPistol ? 1 : 0);
            PlayerPrefs.SetInt(AutoPickupKey,
                config.AutoPickup ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
