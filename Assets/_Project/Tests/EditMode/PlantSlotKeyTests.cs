using FpsTraining.Loadout;
using FpsTraining.Match;
using FpsTraining.Stage5;
using NUnit.Framework;

namespace FpsTraining.Tests
{
    /// <summary>b21 regression: "按4下不了包". Equipping with 4 and
    /// then holding 4 in the site must plant in BOTH saved
    /// plant-input modes, a tap of 4 with the device out must still
    /// swap back (on release), and the objective prompt must name
    /// the hold the channel logic actually accepts. Driven as pure
    /// logic in SpikeRuntime's tick order: selection (press arm /
    /// release judgement) first, channel submission after.</summary>
    public sealed class PlantSlotKeyTests
    {
        [Test]
        public void SlotKeyPlantsInBothModesFireOnlyWhenAllowed()
        {
            // The bug: default HoldFire ignored a held 4 entirely.
            Assert.IsTrue(PlantInputLogic.PlantHeld(
                PlantInputMode.HoldFire, fireHeld: false,
                slotKeyHeld: true), "hold 4 plants under the default");
            Assert.IsTrue(PlantInputLogic.PlantHeld(
                PlantInputMode.HoldFire, fireHeld: true,
                slotKeyHeld: false), "fire still plants by default");
            Assert.IsTrue(PlantInputLogic.PlantHeld(
                PlantInputMode.HoldSlotKey, fireHeld: false,
                slotKeyHeld: true));
            Assert.IsFalse(PlantInputLogic.PlantHeld(
                PlantInputMode.HoldSlotKey, fireHeld: true,
                slotKeyHeld: false), "4-only mode: fire does nothing");
            Assert.IsFalse(PlantInputLogic.PlantHeld(
                PlantInputMode.HoldFire, fireHeld: false,
                slotKeyHeld: false));
            Assert.IsTrue(PlantInputLogic.SlotKeyPlants(
                PlantInputMode.HoldFire));
            Assert.IsTrue(PlantInputLogic.SlotKeyPlants(
                PlantInputMode.HoldSlotKey));
            Assert.IsTrue(PlantInputLogic.FirePlants(
                PlantInputMode.HoldFire));
            Assert.IsFalse(PlantInputLogic.FirePlants(
                PlantInputMode.HoldSlotKey));
        }

        [Test]
        public void TapFourWithDeviceOutSwapsBackOnReleaseNotPress()
        {
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            Assert.IsFalse(key.OnPress(spikeEquipped: true,
                toggleEnabled: true, now: 1f),
                "press is absorbed, no instant swap-away");
            Assert.IsTrue(key.TogglePending);
            Assert.IsFalse(key.OnTick(slotKeyHeld: true,
                spikeEquipped: true, plantChannelActive: false),
                "still held: no swap yet");
            Assert.IsTrue(key.OnTick(slotKeyHeld: false,
                spikeEquipped: true, plantChannelActive: false),
                "release after a tap swaps back");
            Assert.IsFalse(key.TogglePending);
            Assert.IsFalse(key.OnTick(slotKeyHeld: false,
                spikeEquipped: true, plantChannelActive: false),
                "toggle fires exactly once");
        }

        [Test]
        public void LongHoldFourOutsideZoneStaysOnDevice()
        {
            // Opus P1-5: holding 4 trying to plant (outside the
            // zone, no channel ever seen) must not swap back on
            // release; only a tap under TapMaxSeconds toggles.
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            key.OnPress(true, true, 1f);
            Assert.IsFalse(key.OnTick(true, true, false, 1.5f));
            Assert.IsFalse(key.OnTick(false, true, false, 2f),
                "long hold release stays on the device");
            Assert.IsFalse(key.TogglePending);

            key.OnPress(true, true, 3f);
            Assert.IsTrue(key.OnTick(false, true, false, 3.1f),
                "tap still swaps back");
        }

        [Test]
        public void CancelledPressReleaseNeverSwaps()
        {
            // Opus P1-4: panel/death Cancel() between press and
            // release - the release must be inert.
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            key.OnPress(true, true, 1f);
            key.Cancel();
            Assert.IsFalse(key.OnTick(false, true, false, 1.1f));
            Assert.IsFalse(key.TogglePending);
        }

        [Test]
        public void HoldFourThroughPlantChannelNeverSwapsBack()
        {
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            key.OnPress(true, true, 1f);
            // Channel starts after the press tick; the next tick's
            // carried-in channel state marks this press as planting.
            Assert.IsFalse(key.OnTick(true, true, false));
            Assert.IsFalse(key.OnTick(true, true, true));
            Assert.IsTrue(key.PlantChannelSeen);
            // Release ends the channel: stay on the device.
            Assert.IsFalse(key.OnTick(false, true, true));
            Assert.IsFalse(key.TogglePending);
        }

        [Test]
        public void PlantSeenSurvivesLeavingZoneBeforeRelease()
        {
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            key.OnPress(true, true, 1f);
            key.OnTick(true, true, true);   // planting
            key.OnTick(true, true, false);  // left zone, channel cut
            Assert.IsFalse(key.OnTick(false, true, false),
                "a press that planted never swaps back");
        }

        [Test]
        public void EquipPressFromGunArmsNothingHoldPlants()
        {
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            Assert.IsTrue(key.OnPress(spikeEquipped: false,
                toggleEnabled: true, now: 1f),
                "caller equips the device now");
            Assert.IsFalse(key.TogglePending,
                "one unbroken hold equips then plants");
            Assert.IsFalse(key.OnTick(true, true, true));
            Assert.IsFalse(key.OnTick(false, true, true));
        }

        [Test]
        public void ToggleOffPressIsPlantOnly()
        {
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            Assert.IsFalse(key.OnPress(true, toggleEnabled: false,
                now: 1f));
            Assert.IsFalse(key.TogglePending);
            Assert.IsFalse(key.OnTick(false, true, false),
                "no swap-back when the option is off; Q still works");
        }

        [Test]
        public void SupersededOrDeviceLostPressNeverSwaps()
        {
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            key.OnPress(true, true, 1f);
            key.Cancel(); // 1/2/3/Q/wheel/panel/phase superseded it
            Assert.IsFalse(key.OnTick(false, true, false));

            key.OnPress(true, true, 2f);
            Assert.IsFalse(key.OnTick(false, spikeEquipped: false,
                plantChannelActive: false),
                "planted/dropped/dead: release swaps nothing");
            Assert.IsFalse(key.TogglePending);
        }

        [Test]
        public void TapDuringFirePlantDoesNotCancelIt()
        {
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            key.OnPress(true, true, 1f);
            Assert.IsFalse(key.OnTick(false, true,
                plantChannelActive: true),
                "tapping 4 mid fire-plant stays on the device");
        }

        [Test]
        public void RepressRearmsAndForgetsEarlierPlant()
        {
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            key.OnPress(true, true, 1f);
            key.OnTick(true, true, true);
            Assert.IsTrue(key.PlantChannelSeen);
            key.OnPress(true, true, 3f); // lost release, pressed again
            Assert.IsFalse(key.PlantChannelSeen);
            Assert.IsTrue(key.OnTick(false, true, false),
                "the new press is judged on its own: tap swaps back");
        }

        /// <summary>Whole sequence in SpikeRuntime's order, for one
        /// saved mode: tap 4 to equip, release, press-and-hold 4 in
        /// the site (the exact user report), release, tap 4 back.</summary>
        private static void EquipThenHoldFourPlants(PlantInputMode mode)
        {
            InventoryController inv = new InventoryController();
            inv.ApplyConfig(new InventoryConfig { PlantInput = mode });
            inv.EquipSecondsFor = slot => 0.45f;
            inv.OnRoundReset(true, true, true, 0f);
            SpikeKeyHoldTracker key = new SpikeKeyHoldTracker();
            Assert.AreEqual(InventorySlot.Primary, inv.Current);

            // Tap 4: equip. Release arms nothing.
            Assert.IsTrue(key.OnPress(inv.SpikeEquipped,
                inv.Config.ToggleSpikeReturnsToPrevious, 1f));
            Assert.IsTrue(inv.RequestSlot(InventorySlot.Spike, 1f)
                .Changed);
            inv.NotifyEquipComplete();
            Assert.IsFalse(key.OnTick(false, inv.SpikeEquipped,
                inv.Channel == InventoryChannel.Plant));
            Assert.AreEqual(InventorySlot.Spike, inv.Current);

            // Press and hold 4 again in the site: no swap-away on
            // the press tick, the hold counts as planting, and the
            // channel starts.
            Assert.IsFalse(key.OnPress(inv.SpikeEquipped,
                inv.Config.ToggleSpikeReturnsToPrevious, 2f));
            Assert.AreEqual(InventorySlot.Spike, inv.Current,
                "pressing 4 to plant must not swap to the gun");
            Assert.IsFalse(key.OnTick(true, inv.SpikeEquipped,
                inv.Channel == InventoryChannel.Plant));
            Assert.IsTrue(PlantInputLogic.PlantHeld(mode,
                fireHeld: false, slotKeyHeld: true));
            Assert.IsTrue(inv.BeginChannel(InventoryChannel.Plant,
                2f), "hold-4 channel starts in mode " + mode);
            Assert.IsFalse(key.OnTick(true, inv.SpikeEquipped,
                inv.Channel == InventoryChannel.Plant));

            // Release: channel cancels, device stays out.
            Assert.IsFalse(key.OnTick(false, inv.SpikeEquipped,
                inv.Channel == InventoryChannel.Plant));
            Assert.IsTrue(inv.ReleaseLocks(3f).CancelChannel);
            Assert.AreEqual(InventorySlot.Spike, inv.Current);

            // Tap 4 with no plant: swap back to the previous gun.
            Assert.IsFalse(key.OnPress(inv.SpikeEquipped,
                inv.Config.ToggleSpikeReturnsToPrevious, 4f));
            Assert.IsTrue(key.OnTick(false, inv.SpikeEquipped,
                inv.Channel == InventoryChannel.Plant));
            Assert.IsTrue(inv.RequestSlot(InventorySlot.Spike, 4f)
                .Changed);
            Assert.AreEqual(InventorySlot.Primary, inv.Current);
        }

        [Test]
        public void EquipThenHoldFourPlantsUnderDefaultHoldFire()
        {
            EquipThenHoldFourPlants(PlantInputMode.HoldFire);
        }

        [Test]
        public void EquipThenHoldFourPlantsUnderHoldSlotKey()
        {
            EquipThenHoldFourPlants(PlantInputMode.HoldSlotKey);
        }

        [Test]
        public void ObjectivePromptNamesTheHoldThatActuallyPlants()
        {
            ObjectiveFacts5 facts = new ObjectiveFacts5
            {
                Phase = MatchPhase.RoundLive,
                Side = MatchSide.Attack,
                Alive = true,
                Carrying = true,
                InPlantZone = true,
                PlantTimeEnough = true,
                PlantedSite = -1
            };
            // Gun out in the site: only holding 4 is true (equip +
            // plant); holding fire would just shoot.
            facts.DeviceEquipped = false;
            ObjectivePrompt5 prompt = ObjectivePrompts5.Resolve(facts,
                "鼠标左键 / 4", "F", "B", "A", "B-site", "4");
            Assert.AreEqual(ObjectiveKind5.Plant, prompt.Kind);
            Assert.AreEqual("4", prompt.Argument);
            // Device out: the full configured hold.
            facts.DeviceEquipped = true;
            prompt = ObjectivePrompts5.Resolve(facts,
                "鼠标左键 / 4", "F", "B", "A", "B-site", "4");
            Assert.AreEqual("鼠标左键 / 4", prompt.Argument);
            // 4-only setting: PlantKeyLabel is the slot key alone.
            prompt = ObjectivePrompts5.Resolve(facts,
                "4", "F", "B", "A", "B-site", "4");
            Assert.AreEqual("4", prompt.Argument);
        }
    }
}
