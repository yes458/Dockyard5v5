using NUnit.Framework;
using UnityEngine.InputSystem;

namespace FpsTraining.Tests
{
    /// <summary>Patch v2 item 4: the four-slot inventory state
    /// machine. Whole key sequences (4 then 1/2/3/Q/4/wheel), channel
    /// cancels, equip-lock fallback, drops and lock residue, driven
    /// as pure logic with hand-passed time.</summary>
    public sealed class PatchV2InventoryTests
    {
        private static InventoryController New(bool primary = true,
            bool sidearm = true, bool spike = true,
            InventoryConfig config = null)
        {
            InventoryController inv = new InventoryController();
            if (config != null)
                inv.ApplyConfig(config);
            inv.EquipSecondsFor = slot =>
                slot == InventorySlot.Primary ? 1.0f :
                slot == InventorySlot.Sidearm ? 0.75f :
                slot == InventorySlot.Knife ? 1.0f : 0.45f;
            inv.OnRoundReset(primary, sidearm, spike, 0f);
            return inv;
        }

        private static void EquipSpike(InventoryController inv, float now)
        {
            InventoryResult r = inv.RequestSlot(InventorySlot.Spike, now);
            Assert.IsTrue(r.Accepted && r.Changed, r.Reason);
            Assert.AreEqual(InventorySlot.Spike, inv.Current);
            inv.NotifyEquipComplete();
        }

        private static void AssertNoLocks(InventoryController inv, float now)
        {
            InventoryDebugSnapshot s = inv.GetDebugSnapshot(now);
            Assert.IsFalse(s.EquipLocked, "equip lock residue");
            Assert.IsFalse(s.MovementLocked, "movement lock residue");
            Assert.AreEqual(InventoryChannel.None, s.Channel);
            if (inv.Current != InventorySlot.Spike)
                Assert.IsFalse(s.WeaponLocked, "weapon lock residue");
        }

        [Test]
        public void ConfigDefaultsAreHoldFirePlantHoldInteractDefuse()
        {
            InventoryConfig config = new InventoryConfig();
            Assert.AreEqual(PlantInputMode.HoldFire, config.PlantInput);
            Assert.AreEqual(DefuseInputMode.HoldInteract, config.DefuseInput);
            Assert.IsTrue(config.ToggleSpikeReturnsToPrevious);
            Assert.IsTrue(config.CanDropStartingPistol);
            Assert.AreEqual(0.3f, config.EquipLockGraceSeconds);
        }

        [Test]
        public void SequenceFourThenOneTwoThreeAlwaysSwitchesBack()
        {
            InventoryController inv = New();
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
            EquipSpike(inv, 1f);
            // The original bug: these were consumed and dropped.
            Assert.IsTrue(inv.RequestSlot(InventorySlot.Primary, 2f).Changed);
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
            EquipSpike(inv, 3f);
            Assert.IsTrue(inv.RequestSlot(InventorySlot.Sidearm, 4f).Changed);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
            EquipSpike(inv, 5f);
            Assert.IsTrue(inv.RequestSlot(InventorySlot.Knife, 6f).Changed);
            Assert.AreEqual(InventorySlot.Knife, inv.Current);
            inv.NotifyEquipComplete();
            AssertNoLocks(inv, 6f);
        }

        [Test]
        public void SequenceFourThenQThenFourTogglesPrevious()
        {
            InventoryController inv = New();
            inv.RequestSlot(InventorySlot.Sidearm, 1f);
            EquipSpike(inv, 2f);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Previous);
            Assert.IsTrue(inv.RequestPrevious(3f).Changed);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
            Assert.AreEqual(InventorySlot.Spike, inv.Previous);
            // Q again goes back to the device.
            Assert.IsTrue(inv.RequestPrevious(4f).Changed);
            Assert.AreEqual(InventorySlot.Spike, inv.Current);
            inv.NotifyEquipComplete();
            // Pressing 4 with the device out returns to the gun.
            Assert.IsTrue(inv.RequestSlot(InventorySlot.Spike, 5f).Changed);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
        }

        [Test]
        public void ToggleOffKeepsFourEquipOnlyButQStillWorks()
        {
            InventoryController inv = New(config: new InventoryConfig
            {
                ToggleSpikeReturnsToPrevious = false
            });
            EquipSpike(inv, 1f);
            InventoryResult again = inv.RequestSlot(InventorySlot.Spike, 2f);
            Assert.IsTrue(again.Accepted);
            Assert.IsFalse(again.Changed);
            Assert.AreEqual(InventorySlot.Spike, inv.Current);
            Assert.IsTrue(inv.RequestPrevious(3f).Changed);
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
        }

        [Test]
        public void WheelIncludesSpikeAndSkipsEmptySlots()
        {
            InventoryController inv = New(primary: false);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
            // Sidearm -> knife -> spike -> (primary empty) sidearm.
            Assert.IsTrue(inv.RequestCycle(1, 1f).Changed);
            Assert.AreEqual(InventorySlot.Knife, inv.Current);
            Assert.IsTrue(inv.RequestCycle(1, 2f).Changed);
            Assert.AreEqual(InventorySlot.Spike, inv.Current);
            Assert.IsTrue(inv.RequestCycle(1, 3f).Changed);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
            // Backwards from sidearm wraps past the empty primary.
            Assert.IsTrue(inv.RequestCycle(-1, 4f).Changed);
            Assert.AreEqual(InventorySlot.Spike, inv.Current);
            // Two notches are two steps, never merged.
            Assert.IsTrue(inv.RequestCycle(2, 5f).Changed);
            Assert.AreEqual(InventorySlot.Knife, inv.Current);
        }

        [Test]
        public void WheelWithoutSpikeCyclesWeaponsOnly()
        {
            InventoryController inv = New(spike: false);
            inv.RequestCycle(1, 1f);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
            inv.RequestCycle(1, 2f);
            Assert.AreEqual(InventorySlot.Knife, inv.Current);
            inv.RequestCycle(1, 3f);
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
            Assert.IsFalse(inv.RequestSlot(InventorySlot.Spike, 4f).Accepted);
        }

        [Test]
        public void SwitchingMidPlantCancelsChannelAndLocks()
        {
            InventoryController inv = New();
            EquipSpike(inv, 1f);
            Assert.IsTrue(inv.BeginChannel(InventoryChannel.Plant, 2f));
            Assert.IsTrue(inv.MovementLocked);
            Assert.IsFalse(inv.FireAllowed(2f));
            InventoryResult r = inv.RequestSlot(InventorySlot.Primary, 2.5f);
            Assert.IsTrue(r.Changed);
            Assert.IsTrue(r.CancelChannel);
            Assert.AreEqual(InventoryChannel.None, inv.Channel);
            Assert.IsFalse(inv.MovementLocked);
            inv.NotifyEquipComplete();
            AssertNoLocks(inv, 2.5f);
            Assert.IsTrue(inv.FireAllowed(2.5f));
        }

        [Test]
        public void LeavingZoneReleaseLocksClearsEverythingIdempotently()
        {
            InventoryController inv = New();
            EquipSpike(inv, 1f);
            Assert.IsTrue(inv.BeginChannel(InventoryChannel.Plant, 2f));
            InventoryResult r = inv.ReleaseLocks(3f);
            Assert.IsTrue(r.CancelChannel);
            Assert.AreEqual(InventorySlot.Spike, inv.Current,
                "releasing locks does not change the slot in hand");
            AssertNoLocks(inv, 3f);
            // Second release is a no-op, not an error or a re-lock.
            Assert.IsFalse(inv.ReleaseLocks(4f).CancelChannel);
            AssertNoLocks(inv, 4f);
            // And the channel can start again back inside the zone.
            Assert.IsTrue(inv.BeginChannel(InventoryChannel.Plant, 5f));
        }

        [Test]
        public void EquipLockGatesPlantButNeverSelectionAndForceReleases()
        {
            InventoryController inv = New();
            InventoryResult r = inv.RequestSlot(InventorySlot.Spike, 10f);
            Assert.IsTrue(r.Changed);
            Assert.IsTrue(inv.IsEquipLocked(10.2f));
            Assert.IsFalse(inv.BeginChannel(InventoryChannel.Plant, 10.2f),
                "plant waits for the raise");
            // Selection is never locked, even mid-equip.
            Assert.IsTrue(inv.SelectionAllowed);
            // Completion notice lost: still locked at duration end,
            // force-released at start + duration + 0.3 grace.
            Assert.IsTrue(inv.IsEquipLocked(10.45f));
            Assert.IsFalse(inv.Tick(10.7f));
            Assert.IsTrue(inv.Tick(10.76f), "stuck lock force-releases");
            Assert.IsFalse(inv.IsEquipLocked(10.76f));
            Assert.IsTrue(inv.BeginChannel(InventoryChannel.Plant, 10.8f));
        }

        [Test]
        public void EquipCompleteNoticeReleasesBeforeGrace()
        {
            InventoryController inv = New();
            inv.RequestSlot(InventorySlot.Sidearm, 0f);
            Assert.IsTrue(inv.IsEquipLocked(0.5f));
            inv.NotifyEquipComplete();
            Assert.IsFalse(inv.IsEquipLocked(0.5f));
            Assert.IsTrue(inv.FireAllowed(0.5f));
        }

        [Test]
        public void DeathDropsSpikeSlotAndLeavesNoLocks()
        {
            InventoryController inv = New();
            EquipSpike(inv, 1f);
            Assert.IsTrue(inv.BeginChannel(InventoryChannel.Plant, 2f));
            InventoryResult r = inv.OnDeath(3f);
            Assert.IsTrue(r.CancelChannel);
            Assert.IsFalse(inv.Alive);
            Assert.IsFalse(inv.IsOccupied(InventorySlot.Spike));
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
            AssertNoLocks(inv, 3f);
            Assert.IsFalse(inv.RequestSlot(InventorySlot.Knife, 4f).Accepted,
                "dead hands do not switch");
            Assert.IsFalse(inv.FireAllowed(4f));
        }

        [Test]
        public void RoundResetRestoresBestWeaponAndClearsLocks()
        {
            InventoryController inv = New();
            EquipSpike(inv, 1f);
            inv.BeginChannel(InventoryChannel.Plant, 2f);
            inv.OnDeath(3f);
            InventoryResult r = inv.OnRoundReset(false, true, true, 4f);
            Assert.IsTrue(inv.Alive);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
            Assert.IsTrue(inv.IsOccupied(InventorySlot.Spike));
            AssertNoLocks(inv, 4f);
            Assert.IsTrue(inv.FireAllowed(4f));
            Assert.AreEqual(InventoryInput.RoundReset, inv.LastInput);
        }

        [Test]
        public void DropSpikeInHandDrawsBestWeapon()
        {
            InventoryController inv = New();
            EquipSpike(inv, 1f);
            InventoryResult r = inv.OnDrop(InventorySlot.Spike, 2f);
            Assert.IsTrue(r.Accepted && r.Changed);
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
            Assert.IsFalse(inv.IsOccupied(InventorySlot.Spike));
            Assert.AreNotEqual(InventorySlot.Spike, inv.Previous,
                "dropped device is not the Q target");
            inv.NotifyEquipComplete();
            AssertNoLocks(inv, 2f);
        }

        [Test]
        public void DropCarriedSpikeKeepsGunInHand()
        {
            InventoryController inv = New();
            InventoryResult r = inv.OnDrop(InventorySlot.Spike, 1f);
            Assert.IsTrue(r.Accepted);
            Assert.IsFalse(r.Changed);
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
        }

        [Test]
        public void DropGunFallsBackAndKnifeRefuses()
        {
            InventoryController inv = New();
            InventoryResult r = inv.OnDrop(InventorySlot.Primary, 1f);
            Assert.IsTrue(r.Changed);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
            r = inv.OnDrop(InventorySlot.Sidearm, 2f);
            Assert.IsTrue(r.Changed);
            Assert.AreEqual(InventorySlot.Knife, inv.Current,
                "best remaining weapon, not the carried device");
            Assert.IsTrue(inv.IsOccupied(InventorySlot.Spike));
            Assert.IsFalse(inv.OnDrop(InventorySlot.Knife, 3f).Accepted);
            Assert.AreEqual(InventorySlot.Knife, inv.Current);
        }

        [Test]
        public void StartingPistolDropFollowsOption()
        {
            InventoryController inv = New(primary: false);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
            Assert.IsTrue(inv.OnDrop(InventorySlot.Sidearm, 1f,
                isStartingPistol: true).Accepted);

            InventoryController strict = New(primary: false,
                config: new InventoryConfig
                {
                    CanDropStartingPistol = false
                });
            Assert.IsFalse(strict.OnDrop(InventorySlot.Sidearm, 1f,
                isStartingPistol: true).Accepted);
            Assert.IsTrue(strict.IsOccupied(InventorySlot.Sidearm));
            // A bought sidearm still drops under the same option.
            Assert.IsTrue(strict.OnDrop(InventorySlot.Sidearm, 2f,
                isStartingPistol: false).Accepted);
        }

        [Test]
        public void DropMidChannelCancelsIt()
        {
            InventoryController inv = New();
            EquipSpike(inv, 1f);
            inv.BeginChannel(InventoryChannel.Plant, 2f);
            InventoryResult r = inv.OnDrop(InventorySlot.Spike, 3f);
            Assert.IsTrue(r.CancelChannel);
            Assert.AreEqual(InventoryChannel.None, inv.Channel);
            Assert.IsFalse(inv.MovementLocked);
        }

        [Test]
        public void PickupSpikeCarriesWithoutEquippingWeaponDraws()
        {
            InventoryController inv = New(spike: false);
            InventoryResult r = inv.OnPickup(InventorySlot.Spike, 1f,
                autoEquip: false);
            Assert.IsTrue(r.Accepted);
            Assert.IsFalse(r.Changed);
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
            Assert.IsTrue(inv.IsOccupied(InventorySlot.Spike));

            InventoryController inv2 = New(primary: false);
            inv2.RequestSlot(InventorySlot.Knife, 1f);
            r = inv2.OnPickup(InventorySlot.Primary, 2f, autoEquip: true);
            Assert.IsTrue(r.Changed);
            Assert.AreEqual(InventorySlot.Primary, inv2.Current);
        }

        [Test]
        public void PickupCancelsChannel()
        {
            InventoryController inv = New();
            EquipSpike(inv, 1f);
            inv.BeginChannel(InventoryChannel.Plant, 2f);
            InventoryResult r = inv.OnPickup(InventorySlot.Sidearm, 3f,
                autoEquip: true);
            Assert.IsTrue(r.CancelChannel);
            Assert.AreEqual(InventoryChannel.None, inv.Channel);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
        }

        [Test]
        public void PlantedSyncReturnsToPreviousWeaponNotBest()
        {
            InventoryController inv = New();
            inv.RequestSlot(InventorySlot.Knife, 1f);
            EquipSpike(inv, 2f);
            // Plant completes: carrier clears in the match layer.
            InventoryResult r = inv.SyncOccupancy(true, true, false, 3f);
            Assert.IsTrue(r.Changed);
            Assert.AreEqual(InventorySlot.Knife, inv.Current);
            inv.NotifyEquipComplete();
            AssertNoLocks(inv, 3f);
        }

        [Test]
        public void PreviousFallsBackWhenPreviousSlotEmptied()
        {
            InventoryController inv = New();
            EquipSpike(inv, 1f);
            inv.OnDrop(InventorySlot.Primary, 2f); // carried primary gone
            Assert.IsTrue(inv.RequestPrevious(3f).Changed);
            Assert.AreEqual(InventorySlot.Sidearm, inv.Current);
        }

        [Test]
        public void DefuseChannelLocksMovementAndSwitchCancels()
        {
            InventoryController inv = New(spike: false);
            Assert.IsTrue(inv.BeginChannel(InventoryChannel.Defuse, 1f));
            Assert.IsTrue(inv.MovementLocked);
            Assert.IsFalse(inv.FireAllowed(1f));
            InventoryResult r = inv.RequestSlot(InventorySlot.Knife, 2f);
            Assert.IsTrue(r.CancelChannel);
            Assert.IsFalse(inv.MovementLocked);
        }

        [Test]
        public void DebugSnapshotReportsSlotsLocksAndLastInput()
        {
            InventoryController inv = New(primary: false);
            EquipSpike(inv, 7f);
            inv.BeginChannel(InventoryChannel.Plant, 8f);
            InventoryDebugSnapshot s = inv.GetDebugSnapshot(8f);
            Assert.AreEqual(InventorySlot.Spike, s.Current);
            Assert.AreEqual(InventorySlot.Sidearm, s.Previous);
            Assert.IsFalse(s.HasPrimary);
            Assert.IsTrue(s.HasSidearm && s.HasKnife && s.HasSpike);
            Assert.IsTrue(s.Alive);
            Assert.IsTrue(s.MovementLocked && s.WeaponLocked);
            Assert.AreEqual(InventoryChannel.Plant, s.Channel);
            Assert.AreEqual(InventoryInput.SlotKey, s.LastInput);
            Assert.AreEqual(7f, s.LastInputAt);
        }

        [Test]
        public void PreviousWeaponBindingDefaultsAndDistinctness()
        {
            Key[] keys = KeyBindings.Defaults();
            Assert.AreEqual(27, KeyBindings.ActionCount);
            Assert.AreEqual(KeyBindings.ActionCount, keys.Length);
            Assert.AreEqual(KeyBindings.ActionCount,
                KeyBindings.DisplayNames.Length);
            Assert.AreEqual(Key.Q,
                keys[(int)BindableAction.PreviousWeapon]);
            Assert.AreEqual(Key.C,
                keys[(int)BindableAction.DistanceDown]);
            for (int i = 0; i < keys.Length; i++)
            {
                Assert.IsFalse(KeyBindings.IsReserved(keys[i]),
                    "reserved default at " + i);
                for (int j = i + 1; j < keys.Length; j++)
                    Assert.AreNotEqual(keys[i], keys[j],
                        "duplicate default " + keys[i]);
            }
        }

        [Test]
        public void AutoPickupDefaultsOnAndLogicBoundaries()
        {
            InventoryConfig config = new InventoryConfig();
            Assert.IsTrue(config.AutoPickup, "b19 default on");
            Assert.AreEqual(2.2f, config.AutoPickupRadiusMetres);
            Assert.AreEqual(0.1f, config.AutoPickupIntervalSeconds);
            Assert.AreEqual(1f, config.AutoPickupSelfDropGraceSeconds);
            Assert.AreEqual("inventory.autoPickup",
                InventorySettings.AutoPickupKey);
            // Enabled, empty slot, inside radius, not self-dropped.
            Assert.IsTrue(AutoPickupLogic.ShouldAutoPickupWeapon(
                true, true, 2.2f, 2.2f, -1f, 10f, 1f),
                "radius boundary is inclusive");
            Assert.IsFalse(AutoPickupLogic.ShouldAutoPickupWeapon(
                false, true, 1f, 2.2f, -1f, 10f, 1f), "setting off");
            Assert.IsFalse(AutoPickupLogic.ShouldAutoPickupWeapon(
                true, false, 1f, 2.2f, -1f, 10f, 1f),
                "occupied slot never auto-swaps");
            Assert.IsFalse(AutoPickupLogic.ShouldAutoPickupWeapon(
                true, true, 2.21f, 2.2f, -1f, 10f, 1f),
                "outside radius");
            // Self-drop grace: inside 1 s no re-grab, at 1 s yes.
            Assert.IsFalse(AutoPickupLogic.ShouldAutoPickupWeapon(
                true, true, 0.5f, 2.2f, 10f, 10.99f, 1f));
            Assert.IsTrue(AutoPickupLogic.ShouldAutoPickupWeapon(
                true, true, 0.5f, 2.2f, 10f, 11f, 1f),
                "grace boundary releases");
        }

    }
}
