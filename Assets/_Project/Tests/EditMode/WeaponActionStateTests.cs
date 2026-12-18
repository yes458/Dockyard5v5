using NUnit.Framework;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The weapon action state machine WeaponController actually runs,
    /// driven tick by tick at 128 Hz in the controller's own order:
    /// selection first, then Advance, then intent. Durations are the
    /// assets' (Vandal 2.5/1.0, Operator 3.7/1.5 with a 1.2 s bolt
    /// inside a 1/0.6 s interval, knife 1.0), magazines are shrunk
    /// where a test is about the last round and not about counting to
    /// twenty-five. What is pinned here: the last round reloads by
    /// itself, the Operator's bolt goes before its auto-reload and its
    /// 3.7 s is the combat layer's actual 474 ticks, a same-tick switch
    /// beats a completing reload and never refills, an empty gun
    /// switched back to reloads when the equip finishes, inspect's
    /// gates and interrupts, anchored automatic cadence with one Fire
    /// overlay re-struck rather than stacked, the equip taking its
    /// EquipTime whole (no holster seconds in front of it), and
    /// pause/reset.
    /// </summary>
    public sealed class WeaponActionStateTests
    {
        private const float Dt = 1f / 128f;
        private const int Rifle = 0;
        private const int Sidearm = 1;
        private const int Operator = 2;
        private const int Knife = 3;
        private const float RifleInterval = 1f / 9.75f;
        private const float OperatorInterval = 1f / 0.6f;

        private static WeaponActionStateMachine Machine(int rifleMagazine = 25,
            int operatorMagazine = 5)
        {
            WeaponActionStateMachine machine = new WeaponActionStateMachine(new[]
            {
                new WeaponActionSpec
                {
                    MagazineSize = rifleMagazine, EquipSeconds = 1.0f,
                    ReloadSeconds = 2.5f, InspectSeconds = 2.4f
                },
                new WeaponActionSpec
                {
                    MagazineSize = 13, EquipSeconds = 0.75f,
                    ReloadSeconds = 1.5f, InspectSeconds = 2.4f
                },
                new WeaponActionSpec
                {
                    MagazineSize = operatorMagazine, EquipSeconds = 1.5f,
                    ReloadSeconds = 3.7f, BoltSeconds = 1.2f,
                    InspectSeconds = 2.4f
                },
                new WeaponActionSpec
                {
                    IsMelee = true, EquipSeconds = 1.0f, InspectSeconds = 2.2f
                }
            });
            machine.SetCurrentReady(Rifle);
            return machine;
        }

        /// <summary>Ticks of simulation time, Advance once per tick as
        /// the controller does. Returns everything that happened.</summary>
        private static WeaponActionEvents Ticks(WeaponActionStateMachine machine,
            ref float now, int ticks)
        {
            WeaponActionEvents events = WeaponActionEvents.None;
            for (int i = 0; i < ticks; i++)
            {
                now += Dt;
                events |= machine.Advance(now, Dt);
            }
            return events;
        }

        private static void EquipAndRaise(WeaponActionStateMachine machine,
            ref float now, int index, int equipTicks)
        {
            Assert.IsTrue(machine.Equip(index));
            Ticks(machine, ref now, equipTicks);
            Assert.IsFalse(machine.IsEquipping);
        }

        [Test]
        public void LastRoundAutoReloadsOnTheShotsOwnTick()
        {
            WeaponActionStateMachine m = Machine(rifleMagazine: 2);
            float now = 0f;
            Assert.AreEqual(WeaponActionEvents.None,
                m.CommitShot(now, RifleInterval, true));
            now = RifleInterval;
            WeaponActionEvents events = m.CommitShot(now, RifleInterval, true);
            Assert.AreEqual(WeaponActionEvents.ReloadStarted, events,
                "no second trigger pull is asked for");
            Assert.IsTrue(m.IsReloading);
            Assert.IsTrue(m.ReloadEmpty);
            Assert.AreEqual(0, m.Ammo);
            Assert.IsTrue(m.IsFireBlocked(now));
            Assert.IsFalse(m.TryStartInspect(now), "no inspect over a reload");

            Ticks(m, ref now, 319);
            Assert.IsTrue(m.IsReloading, "2.5 s is 320 ticks, not 319");
            Assert.AreEqual(0, m.Ammo, "nothing refills early");
            Assert.AreEqual(WeaponActionEvents.ReloadCompleted,
                Ticks(m, ref now, 1));
            Assert.AreEqual(2, m.Ammo);
            Assert.AreEqual(WeaponActionKind.Ready, m.Action);
            Assert.IsFalse(m.ReloadEmpty);
        }

        [Test]
        public void OperatorLastRoundWorksTheBoltFirstThenReloads474Ticks()
        {
            WeaponActionStateMachine m = Machine(operatorMagazine: 1);
            float now = 0f;
            EquipAndRaise(m, ref now, Operator, 192);
            now = 10f; // a clean clock for the deadlines below
            WeaponActionEvents events =
                m.CommitShot(now, OperatorInterval, false);
            Assert.AreEqual(WeaponActionEvents.BoltStarted, events,
                "bolt first, reload not yet");
            Assert.AreEqual(0, m.Ammo);
            Assert.IsTrue(m.IsCyclingBolt(now));
            Assert.IsFalse(m.IsReloading);
            Assert.IsFalse(m.TryStartReload(now),
                "a manual press during the bolt is dropped, not queued");
            Assert.IsFalse(m.TryStartInspect(now));

            // 1.2 s is 153.6 ticks: still cycling at 153, closed at 154,
            // and the auto-reload starts on that tick without also
            // waiting out the 1.667 s fire interval.
            Ticks(m, ref now, 153);
            Assert.IsTrue(m.IsCyclingBolt(now));
            Assert.IsFalse(m.IsReloading);
            Assert.AreEqual(WeaponActionEvents.ReloadStarted,
                Ticks(m, ref now, 1));
            Assert.IsTrue(m.ReloadEmpty);
            Assert.Less(now, 10f + OperatorInterval,
                "reloading before the interval would have allowed a shot");

            // 3.7 s = 473.6 ticks. The combat layer completes it on the
            // 474th tick after it started; the animation reads the
            // snapshot and inherits that, it does not round the data.
            Ticks(m, ref now, 473);
            Assert.IsTrue(m.IsReloading);
            Assert.AreEqual(0, m.Ammo);
            Assert.AreEqual(WeaponActionEvents.ReloadCompleted,
                Ticks(m, ref now, 1));
            Assert.AreEqual(1, m.Ammo);
        }

        [Test]
        public void OperatorCanRescopeAfterTheBoltButNotShoot()
        {
            WeaponActionStateMachine m = Machine();
            float now = 0f;
            EquipAndRaise(m, ref now, Operator, 192);
            now = 10f;
            m.CommitShot(now, OperatorInterval, false);
            Ticks(m, ref now, 154);
            Assert.IsFalse(m.IsCyclingBolt(now), "bolt closed: scope allowed");
            Assert.IsFalse(m.IsFireBlocked(now));
            Assert.IsFalse(m.CanShoot(now), "the interval is longer still");
            Assert.Greater(m.Snapshot(now).NextShotIn, 0.4f);
            Assert.IsFalse(m.TryStartInspect(now),
                "no inspect inside the fire interval");
            Ticks(m, ref now, 60); // 214 ticks = 1.671875 s > 1/0.6
            Assert.IsTrue(m.CanShoot(now));
        }

        [Test]
        public void SwitchCancelsReloadUnfilledAndEmptySwitchBackReloads()
        {
            WeaponActionStateMachine m = Machine(rifleMagazine: 1);
            float now = 0f;
            m.CommitShot(now, RifleInterval, true);
            Assert.IsTrue(m.IsReloading);
            Ticks(m, ref now, 100);

            Assert.IsTrue(m.Equip(Knife), "cut to the knife mid-reload");
            Assert.AreEqual(0, m.AmmoAt(Rifle), "interrupted means unfilled");
            Ticks(m, ref now, 128);
            Assert.AreEqual(WeaponActionKind.Ready, m.Action);

            Assert.IsTrue(m.Equip(Rifle));
            Ticks(m, ref now, 127);
            Assert.IsTrue(m.IsEquipping);
            Assert.IsFalse(m.IsReloading,
                "empty switch-back reloads at equip end, not during it");
            WeaponActionEvents events = Ticks(m, ref now, 1);
            Assert.AreEqual(WeaponActionEvents.EquipCompleted |
                WeaponActionEvents.ReloadStarted, events);
            Assert.IsTrue(m.ReloadEmpty);
            Ticks(m, ref now, 320);
            Assert.AreEqual(1, m.Ammo, "and it is never stranded empty");
        }

        [Test]
        public void SameTickSwitchBeatsACompletingReloadAndTheTrigger()
        {
            WeaponActionStateMachine m = Machine(rifleMagazine: 1);
            float now = 0f;
            m.CommitShot(now, RifleInterval, true);
            Ticks(m, ref now, 319);
            // The controller's order: selection, then Advance. This is
            // the tick the reload would have completed on.
            Assert.IsTrue(m.Equip(Sidearm));
            now += Dt;
            WeaponActionEvents events = m.Advance(now, Dt);
            Assert.AreEqual(WeaponActionEvents.None, events,
                "no completion was reported for a cancelled reload");
            Assert.AreEqual(0, m.AmmoAt(Rifle), "a switch never refills");
            Assert.IsTrue(m.IsEquipping);
            Assert.IsTrue(m.IsFireBlocked(now),
                "a fire press in the switch's tick does not fire");
            Assert.IsFalse(m.CanShoot(now));
        }

        [Test]
        public void ManualReloadRulesAndInspectInterrupt()
        {
            WeaponActionStateMachine m = Machine();
            float now = 0f;
            Assert.IsFalse(m.TryStartReload(now), "a full magazine");
            Assert.IsTrue(m.TryStartInspect(now));
            Assert.IsFalse(m.TryStartReload(now), "still full");
            Assert.IsTrue(m.IsInspecting,
                "a refused reload does not end the inspect either");
            m.CancelInspect();

            m.CommitShot(now, RifleInterval, true);
            Ticks(m, ref now, 14); // interval served
            Assert.IsTrue(m.TryStartInspect(now));
            Assert.IsTrue(m.TryStartReload(now), "reload interrupts inspect");
            Assert.IsTrue(m.IsReloading);
            Assert.IsFalse(m.ReloadEmpty, "24 left is not an empty reload");
            Assert.IsFalse(m.TryStartReload(now), "already reloading");

            Assert.IsTrue(m.Equip(Knife));
            Assert.IsFalse(m.TryStartReload(now), "mid-equip");
            Ticks(m, ref now, 128);
            Assert.IsFalse(m.TryStartReload(now), "a knife has no magazine");
            Assert.AreEqual(24, m.AmmoAt(Rifle),
                "the interrupted manual reload filled nothing");
        }

        [Test]
        public void InspectGatesInterruptsAndItsOwnEnd()
        {
            WeaponActionStateMachine m = Machine();
            float now = 0f;
            Assert.IsTrue(m.TryStartInspect(now));
            Assert.AreEqual(2.4f, m.Snapshot(now).ActionDuration, 0.0001f);
            Assert.IsFalse(m.TryStartInspect(now), "already inspecting");
            Assert.IsTrue(m.CancelInspect(), "fire intent ends it at once");
            Assert.AreEqual(WeaponActionKind.Ready, m.Action);

            m.CommitShot(now, RifleInterval, true);
            Assert.IsFalse(m.TryStartInspect(now), "inside the fire interval");
            Ticks(m, ref now, 14);
            Assert.IsTrue(m.TryStartInspect(now));
            Assert.IsTrue(m.Equip(Sidearm), "a switch ends it");
            Assert.IsTrue(m.IsEquipping);
            Assert.IsFalse(m.TryStartInspect(now), "mid-equip");
            Ticks(m, ref now, 96);

            // Left alone it ends by itself, on its actual ticks
            // (2.4 s = 307.2, so the 308th), and the gun is simply ready.
            Assert.IsTrue(m.TryStartInspect(now));
            Ticks(m, ref now, 307);
            Assert.IsTrue(m.IsInspecting);
            Assert.AreEqual(WeaponActionEvents.InspectCompleted,
                Ticks(m, ref now, 1));
            Assert.AreEqual(WeaponActionKind.Ready, m.Action);
            Assert.IsTrue(m.CanShoot(now));
        }

        [Test]
        public void KnifeSwingIntervalsGateAndEndInspect()
        {
            WeaponActionStateMachine m = Machine();
            float now = 0f;
            EquipAndRaise(m, ref now, Knife, 128);
            m.CommitMelee(now, 0.4f, false);
            Assert.IsFalse(m.TryStartInspect(now),
                "no inspect over the light swing's interval");
            Ticks(m, ref now, 52); // 0.40625 s
            Assert.IsTrue(m.TryStartInspect(now));
            Assert.AreEqual(2.2f, m.Snapshot(now).ActionDuration, 0.0001f);
            m.CommitMelee(now, 1.0f, true);
            Assert.AreEqual(WeaponActionKind.Ready, m.Action,
                "the heavy swing ends the inspect");
            Assert.IsTrue(m.Snapshot(now).LastAttackHeavy);
            Assert.AreEqual(now + 1.0f, m.NextShotTime, 0.0001f,
                "the heavy interval is the data's, whatever the arc shows");
        }

        [Test]
        public void AutomaticCadenceStaysAnchoredAndFireNeverStacks()
        {
            WeaponActionStateMachine m = Machine();
            float now = 0f;
            m.CommitShot(now, 0.1f, true);
            Assert.AreEqual(0.1f, m.NextShotTime, 0.0001f);
            // The tick that first allows the next shot is late by up to a
            // tick; the anchor must not drift with it.
            Ticks(m, ref now, 13); // 0.1015625
            m.CommitShot(now, 0.1f, true);
            Assert.AreEqual(0.2f, m.NextShotTime, 0.0001f,
                "anchored, not quantised to whole ticks");
            // Idle for seconds: one shot, no banked catch-up burst.
            now = 5f;
            m.CommitShot(now, 0.1f, true);
            Assert.AreEqual(5.1f, m.NextShotTime, 0.0001f);

            // One Fire overlay: every shot re-strikes the same clock.
            int sequence = m.Snapshot(now).FireSequence;
            for (int shot = 0; shot < 10; shot++)
            {
                Ticks(m, ref now, 13);
                Assert.LessOrEqual(m.Snapshot(now).SecondsSinceFire, 0.11f);
                m.CommitShot(now, 0.1f, true);
                WeaponActionSnapshot s = m.Snapshot(now);
                Assert.AreEqual(0f, s.SecondsSinceFire,
                    "restarted, never summed with the last kick");
                Assert.AreEqual(++sequence, s.FireSequence);
                Assert.AreEqual(0.1f, s.LastFireInterval, 0.0001f);
            }
            // A switch drops the overlay: no gun is raised mid-kick.
            Assert.IsTrue(m.Equip(Sidearm));
            Assert.Greater(m.Snapshot(now).SecondsSinceFire, 1f);
        }

        [Test]
        public void EquipTakesEquipTimeWholeAndSameWeaponIsNoOp()
        {
            WeaponActionStateMachine m = Machine(rifleMagazine: 1);
            float now = 0f;
            m.CommitShot(now, RifleInterval, true);
            Assert.IsFalse(m.Equip(Rifle),
                "tapping the current slot restarts nothing");
            Assert.IsTrue(m.IsReloading, "and cancels nothing either");

            int sequence = m.Snapshot(now).ActionSequence;
            Assert.IsTrue(m.Equip(Operator));
            WeaponActionSnapshot s = m.Snapshot(now);
            Assert.AreEqual(1.5f, s.ActionDuration, 0.0001f,
                "EquipTime whole: a holster pose lives inside it, " +
                "never seconds in front of it");
            Assert.Greater(s.ActionSequence, sequence);
            Ticks(m, ref now, 191);
            Assert.IsTrue(m.IsEquipping);
            Assert.AreEqual(WeaponActionEvents.EquipCompleted,
                Ticks(m, ref now, 1));
            Assert.AreEqual(WeaponActionKind.Ready, m.Action);
        }

        [Test]
        public void PerWeaponMagazinesAndDeadlinesSurviveSwitches()
        {
            WeaponActionStateMachine m = Machine();
            float now = 0f;
            m.CommitShot(now, RifleInterval, true);
            Ticks(m, ref now, 14);
            m.CommitShot(now, RifleInterval, true);
            EquipAndRaise(m, ref now, Sidearm, 96);
            m.CommitShot(now, 1f / 6.75f, false);
            EquipAndRaise(m, ref now, Rifle, 128);
            Assert.AreEqual(23, m.Ammo);
            Assert.AreEqual(12, m.AmmoAt(Sidearm));
            Assert.AreEqual(5, m.AmmoAt(Operator));
            Assert.IsTrue(m.CanShoot(now));
        }

        [Test]
        public void PauseFreezesAndResetRestores()
        {
            WeaponActionStateMachine m = Machine(rifleMagazine: 1);
            float now = 0f;
            m.CommitShot(now, RifleInterval, true);
            Ticks(m, ref now, 100);
            float remaining = m.Snapshot(now).ActionRemaining;
            // The controller returns before Advance while paused; a zero
            // dt is the same fact from this side, however often it comes.
            for (int i = 0; i < 1000; i++)
                Assert.AreEqual(WeaponActionEvents.None, m.Advance(now, 0f));
            Assert.AreEqual(remaining, m.Snapshot(now).ActionRemaining);
            Assert.IsTrue(m.IsReloading);

            m.ResetAll();
            Assert.AreEqual(WeaponActionKind.Ready, m.Action);
            Assert.AreEqual(1, m.Ammo);
            Assert.AreEqual(0f, m.NextShotTime);
            Assert.IsFalse(m.IsCyclingBolt(now));
            Assert.AreEqual(Rifle, m.CurrentIndex,
                "the weapon in hand stays in hand");
            Assert.Greater(m.Snapshot(now).SecondsSinceFire, 1f);
            Assert.IsTrue(m.CanShoot(now));
        }

        [Test]
        public void SnapshotProgressFollowsActualTicks()
        {
            WeaponActionStateMachine m = Machine();
            float now = 0f;
            EquipAndRaise(m, ref now, Operator, 192);
            m.CommitShot(now, OperatorInterval, false);
            Ticks(m, ref now, 154);
            Assert.IsTrue(m.TryStartReload(now));
            Ticks(m, ref now, 237);
            WeaponActionSnapshot s = m.Snapshot(now);
            Assert.AreEqual(3.7f, s.ActionDuration, 0.0001f);
            Assert.AreEqual(237f / 128f, s.ActionElapsed, 0.001f);
            Assert.AreEqual(s.ActionElapsed / 3.7f, s.ActionProgress, 0.001f);
            Assert.AreEqual(4, s.Ammo);
            Assert.AreEqual(5, s.MagazineSize);
            Ticks(m, ref now, 237); // 474 in all
            Assert.AreEqual(WeaponActionKind.Ready, m.Action);
            Assert.AreEqual(0f, m.Snapshot(now).ActionProgress);
        }
    }
}
