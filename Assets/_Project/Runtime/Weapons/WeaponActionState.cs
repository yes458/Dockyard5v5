using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>The one primary action the weapon in hand can be in.
    /// Bolt lockout and the fire interval are deliberately not in here:
    /// they are per-weapon deadlines that can overlap an equip (switch
    /// away mid-bolt and straight back) and outlive a holster, while an
    /// equip, a reload and an inspect can never overlap each other.
    /// One enum instead of three remaining-time floats is what makes
    /// that a fact of the type rather than a habit of the call sites.</summary>
    public enum WeaponActionKind
    {
        Ready,
        Equipping,
        Reloading,
        Inspecting
    }

    /// <summary>What one tick (or one committed shot) changed, so the
    /// controller can start the matching presentation exactly once.
    /// Presentation never flows back: no clip, curve or AnimationEvent
    /// can refill a magazine or unlock a trigger.</summary>
    [Flags]
    public enum WeaponActionEvents
    {
        None = 0,
        EquipCompleted = 1,
        ReloadStarted = 2,
        ReloadCompleted = 4,
        InspectCompleted = 8,
        BoltStarted = 16
    }

    /// <summary>One weapon's action numbers, copied out of its
    /// WeaponData by the controller every tick, so a Play-mode Inspector
    /// edit still lands on the next action and this file needs no asset,
    /// scene or input device to be tested. InspectSeconds comes from
    /// the animation logic's one duration table; the state machine owns
    /// when it runs, the curves own how long their theatre is.</summary>
    public struct WeaponActionSpec
    {
        public bool IsMelee;
        public int MagazineSize;
        /// <summary>Full reserve behind the magazine. 0 in a spec a test
        /// built by hand, which is safe: the default policy is an
        /// infinite reserve and never reads it.</summary>
        public int ReserveAmmo;
        public float EquipSeconds;
        public float ReloadSeconds;
        public float BoltSeconds;
        public float InspectSeconds;
        /// <summary>Patch v2 per-shell reload (Marshal/Outlaw): seconds
        /// per shell, 0 = whole-magazine reload as before.</summary>
        public float ReloadPerShellSeconds;
        public int ReloadShellsPerCycle;
    }

    /// <summary>Everything the viewmodel may know, read-only, at one
    /// 128 Hz instant. The animation layer polls this (through
    /// WeaponController.ActionSnapshot) and samples its curves from
    /// ActionElapsed / SecondsSinceFire; it keeps no combat timer of
    /// its own, so a slow frame can show a pose late but can never make
    /// a reload finish late.</summary>
    public struct WeaponActionSnapshot
    {
        public int WeaponIndex;
        public WeaponActionKind Action;
        /// <summary>Incremented every time a primary action starts, so
        /// a renderer can tell a new reload from the one it was already
        /// showing and drop stale presentation. A struct, copied, no
        /// allocation on the tick or the frame.</summary>
        public int ActionSequence;
        public float ActionElapsed;
        public float ActionRemaining;
        public float ActionDuration;
        /// <summary>0..1 through the primary action, 0 when Ready.</summary>
        public float ActionProgress;
        /// <summary>The running reload started on an empty magazine
        /// (ReloadEmpty presentation); false at all other times.</summary>
        public bool ReloadEmpty;
        public int Ammo;
        public int MagazineSize;
        /// <summary>Rounds behind the magazine and the asset's full
        /// reserve. Under the training modes' infinite reserve these are
        /// the issued numbers, unspent; a HUD that shows a reserve must
        /// check FiniteReserve first.</summary>
        public int Reserve;
        public int ReserveSize;
        public bool FiniteReserve;
        public bool IsCyclingBolt;
        public float BoltRemaining;
        /// <summary>Seconds until the fire interval allows a shot, 0 if
        /// it already does. The Operator's bolt presentation spans the
        /// interval, its combat lockout is BoltRemaining.</summary>
        public float NextShotIn;
        /// <summary>Incremented per committed shot or swing. One active
        /// Fire overlay, restarted by each shot: a new sequence with
        /// SecondsSinceFire back at zero, never a queue and never a sum.</summary>
        public int FireSequence;
        public float SecondsSinceFire;
        public float LastFireInterval;
        public bool LastAttackHeavy;
    }

    /// <summary>
    /// The weapon action state machine, pure and actually in charge:
    /// WeaponController keeps no ammo, equip, reload, bolt or cadence
    /// field of its own any more, it feeds this class the 128 Hz tick
    /// and the player's intent and plays back whatever changed. Time
    /// only moves when Advance is called with simulation dt, and the
    /// controller returns before that while paused, so a pause freezes
    /// every timer here (dt of zero changes nothing, which the tests
    /// pin). Deadlines (bolt, next shot) are in the same fixed time the
    /// caller passes in; nothing reads a clock.
    ///
    /// The rules, in one place:
    ///
    /// - Switching wins the tick. The controller handles selection
    ///   before Advance, so a switch on the very tick a reload would
    ///   have completed cancels it with the magazine untouched, and a
    ///   switch plus a fire press in one tick equips and does not fire.
    ///   Equip drops any reload or inspect, keeps every magazine, bolt
    ///   deadline and fire interval exactly as left, and tapping the
    ///   weapon already in hand changes nothing.
    /// - An empty magazine is itself the pending auto-reload; there is
    ///   no flag to lose. The last round of a non-bolt gun starts the
    ///   reload on the shot's own tick. The Operator works its bolt
    ///   first and the reload starts on the tick the bolt lockout ends
    ///   (it does not also wait out the longer fire interval, which the
    ///   3.7 s reload covers many times over). Switching away from an
    ///   empty gun and back starts the reload on the tick the equip
    ///   completes. Interrupting any reload by switching therefore
    ///   cannot strand the player: the gun is still empty, and empty
    ///   always re-arms the auto-reload. Before this class the empty
    ///   gun only reloaded if the player pulled the trigger again.
    /// - A manual reload needs a gun, a finished equip, no bolt lockout
    ///   and a magazine that is not full; it interrupts an inspect. A
    ///   reload press during the bolt lockout or an equip is dropped,
    ///   not queued - the empty case is already covered above, and a
    ///   queued press firing seconds later is a surprise, not a help.
    /// - Inspect starts only from Ready, with the bolt closed, the fire
    ///   interval already served and a round chambered (or a knife), so
    ///   it never overlaps a swing, a bolt or an auto-reload. Fire
    ///   intent, a knife swing, a manual reload and a switch all end it
    ///   at once; it locks aiming while it runs (the controller's
    ///   CanAim) and nothing else.
    /// - Cadence is the old one, unchanged: automatic fire keeps its
    ///   anchor so the interval does not quantise to whole ticks and
    ///   never banks catch-up shots while idle; semi-automatic, bolt
    ///   and melee measure from the shot. One shot per tick at most is
    ///   the controller's shape, and every interval is many ticks long,
    ///   so a spray is one Fire overlay re-struck, never a stack.
    /// - Durations are spent in whole ticks, as the old timers spent
    ///   them: remaining time loses one dt per Advance and the action
    ///   completes on the tick that takes it to zero or under, so the
    ///   Operator's 3.7 s reload (473.6 ticks at 128 Hz) completes on
    ///   the 474th tick after it started and a 2.5 s reload on the
    ///   320th. Nothing is rounded to a clip length; the animation
    ///   reads the snapshot and inherits the actual ticks. A switch
    ///   likewise takes the new weapon's EquipTime whole: a holster
    ///   pose lives inside that time, never in front of it.
    /// - The Operator's bolt lockout (BoltTime) is shorter than its
    ///   fire interval on purpose: re-scoping is allowed once the bolt
    ///   closes, the next shot is not.
    /// </summary>
    public sealed class WeaponActionStateMachine
    {
        private readonly WeaponActionSpec[] _specs;
        private readonly int[] _ammo;
        private readonly int[] _reserve;
        // Training by default, and the default is load-bearing: every
        // existing mode, test and capture builds this machine and expects
        // a reload to fill the magazine forever. A match turns the
        // reserve finite explicitly (SetFiniteReserve).
        private bool _finiteReserve;
        private readonly float[] _nextShotTime;
        private readonly float[] _boltUntil;

        private int _current = -1;
        private WeaponActionKind _action = WeaponActionKind.Ready;
        private float _actionRemaining;
        private float _actionDuration;
        private bool _reloadEmpty;
        private int _fireSequence;
        private int _actionSequence;
        private float _secondsSinceFire = 999f;
        private float _lastFireInterval;
        private bool _lastAttackHeavy;

        public WeaponActionStateMachine(WeaponActionSpec[] specs)
        {
            _specs = specs ?? new WeaponActionSpec[0];
            _ammo = new int[_specs.Length];
            _reserve = new int[_specs.Length];
            _nextShotTime = new float[_specs.Length];
            _boltUntil = new float[_specs.Length];
            for (int i = 0; i < _specs.Length; i++)
            {
                _ammo[i] = MagazineOf(i);
                _reserve[i] = ReserveOf(i);
            }
        }

        public int CurrentIndex { get { return _current; } }
        public WeaponActionKind Action { get { return _action; } }
        public bool IsEquipping { get { return _action == WeaponActionKind.Equipping; } }
        public bool IsReloading { get { return _action == WeaponActionKind.Reloading; } }
        public bool IsInspecting { get { return _action == WeaponActionKind.Inspecting; } }
        public bool ReloadEmpty { get { return _reloadEmpty; } }
        public int Ammo { get { return _current >= 0 ? _ammo[_current] : 0; } }
        public float NextShotTime
        {
            get { return _current >= 0 ? _nextShotTime[_current] : 0f; }
        }

        public int AmmoAt(int index)
        {
            return index >= 0 && index < _ammo.Length ? _ammo[index] : 0;
        }

        /// <summary>Reserve behind the weapon in hand, and behind any
        /// weapon (a drop, a scoreboard, a round reset reading what was
        /// kept). Unspent issued numbers while the reserve is infinite.</summary>
        public int Reserve { get { return _current >= 0 ? _reserve[_current] : 0; } }
        public bool FiniteReserve { get { return _finiteReserve; } }

        public int ReserveAt(int index)
        {
            return index >= 0 && index < _reserve.Length ? _reserve[index] : 0;
        }

        /// <summary>The mode's reserve policy. Switching it moves no
        /// rounds: a match sets the loadout's ammunition itself, and
        /// leaving a match for the range must not leave a half-spent
        /// reserve refusing a training reload (infinite never reads it,
        /// and ResetAll reissues it besides).</summary>
        public void SetFiniteReserve(bool finite)
        {
            _finiteReserve = finite;
        }

        /// <summary>Put one weapon's ammunition exactly as a loadout,
        /// pickup or round reset says, clamped to the asset. Timers are
        /// not touched, so call it before equipping the weapon or while
        /// it is holstered - setting rounds under a running reload would
        /// let that reload transfer from a reserve it did not start
        /// with.</summary>
        public void SetAmmo(int index, int magazine, int reserve)
        {
            if (index < 0 || index >= _specs.Length)
                return;
            _ammo[index] = Mathf.Clamp(magazine, 0, MagazineOf(index));
            _reserve[index] = Mathf.Clamp(reserve, 0, ReserveOf(index));
        }

        /// <summary>Issued ammunition again: full magazine, full reserve.
        /// A purchase and a per-round refill, one weapon at a time, so a
        /// kept weapon is never refilled by buying its neighbour.</summary>
        public void RefillAmmo(int index)
        {
            if (index < 0 || index >= _specs.Length)
                return;
            _ammo[index] = MagazineOf(index);
            _reserve[index] = ReserveOf(index);
        }

        public bool IsCyclingBolt(float now)
        {
            return _current >= 0 && now < _boltUntil[_current];
        }

        /// <summary>An equip, a reload or the bolt lockout is in the way
        /// of the trigger. An inspect is not in here on purpose: fire
        /// intent ends it, so it must not swallow the shot that does.</summary>
        public bool IsFireBlocked(float now)
        {
            return IsEquipping || IsReloading || IsCyclingBolt(now);
        }

        /// <summary>Whether a gun shot may be committed at this instant,
        /// inspect included (the caller cancels it on the intent).</summary>
        public bool CanShoot(float now)
        {
            return _current >= 0 && !_specs[_current].IsMelee &&
                _ammo[_current] > 0 && !IsFireBlocked(now) &&
                now >= _nextShotTime[_current];
        }

        /// <summary>Fresh numbers for one weapon (every tick, from the
        /// asset). A magazine edited smaller clamps what is in it; one
        /// edited larger does not conjure rounds.</summary>
        public void UpdateSpec(int index, WeaponActionSpec spec)
        {
            if (index < 0 || index >= _specs.Length)
                return;
            _specs[index] = spec;
            _ammo[index] = Mathf.Clamp(_ammo[index], 0, MagazineOf(index));
            _reserve[index] = Mathf.Clamp(_reserve[index], 0, ReserveOf(index));
        }

        /// <summary>Spawn: in hand and already raised, no equip wait.</summary>
        public void SetCurrentReady(int index)
        {
            if (index < 0 || index >= _specs.Length)
                return;
            _current = index;
            ClearAction();
            _secondsSinceFire = 999f;
        }

        /// <summary>Switch to a weapon. False (and nothing touched) for
        /// the weapon already in hand, so tapping the current slot never
        /// restarts an equip or cancels a reload. A real switch cancels
        /// the reload or inspect it leaves, magazine untouched, and
        /// drops the Fire overlay so no gun is raised mid-kick.</summary>
        public bool Equip(int index)
        {
            if (index < 0 || index >= _specs.Length || index == _current)
                return false;
            _current = index;
            _reloadEmpty = false;
            _secondsSinceFire = 999f;
            _lastAttackHeavy = false;
            StartAction(WeaponActionKind.Equipping,
                _specs[_current].EquipSeconds);
            return true;
        }

        /// <summary>One 128 Hz tick of timers. Selection has already had
        /// its say this tick (the controller's order), which is what
        /// makes a same-tick switch beat a completing reload. An action
        /// that completes here does not also spend this tick on whatever
        /// follows it: an auto-reload armed by a finished equip or a
        /// closed bolt starts whole.</summary>
        public WeaponActionEvents Advance(float now, float dt)
        {
            if (_current < 0 || dt <= 0f)
                return WeaponActionEvents.None;
            _secondsSinceFire = Mathf.Min(999f, _secondsSinceFire + dt);
            WeaponActionEvents events = WeaponActionEvents.None;

            if (_action != WeaponActionKind.Ready)
            {
                _actionRemaining -= dt;
                if (_actionRemaining <= 0f)
                {
                    WeaponActionKind finished = _action;
                    ClearAction();
                    if (finished == WeaponActionKind.Equipping)
                        events |= WeaponActionEvents.EquipCompleted;
                    else if (finished == WeaponActionKind.Inspecting)
                        events |= WeaponActionEvents.InspectCompleted;
                    else
                    {
                        // The only refill in the game, from the asset's
                        // magazine as it stands on this tick: whole under
                        // the training modes' infinite reserve, and in a
                        // match only the rounds the reserve actually had.
                        int magazine, reserve;
                        WeaponAmmoLogic.ReloadTransfer(_ammo[_current],
                            _reserve[_current], MagazineOf(_current),
                            _finiteReserve, out magazine, out reserve);
                        _ammo[_current] = magazine;
                        _reserve[_current] = reserve;
                        events |= WeaponActionEvents.ReloadCompleted;
                    }
                }
            }

            if (_action == WeaponActionKind.Ready && NeedsAutoReload &&
                !IsCyclingBolt(now))
            {
                StartReload();
                events |= WeaponActionEvents.ReloadStarted;
            }
            return events;
        }

        /// <summary>The player's reload key. Interrupts an inspect;
        /// refused whole (inspect included, still running) when there
        /// is nothing to reload.</summary>
        public bool TryStartReload(float now)
        {
            if (_current < 0 || _specs[_current].IsMelee ||
                IsEquipping || IsReloading || IsCyclingBolt(now) ||
                !WeaponAmmoLogic.CanReload(_ammo[_current],
                    _reserve[_current], MagazineOf(_current),
                    _finiteReserve))
                return false;
            StartReload();
            return true;
        }

        public bool TryStartInspect(float now)
        {
            if (_current < 0 || _action != WeaponActionKind.Ready ||
                IsCyclingBolt(now) || now < _nextShotTime[_current] ||
                NeedsAutoReload || _specs[_current].InspectSeconds <= 0f)
                return false;
            StartAction(WeaponActionKind.Inspecting,
                _specs[_current].InspectSeconds);
            return true;
        }

        /// <summary>Fire intent, a swing, anything the player does that
        /// matters more than looking at the gun. True if one was running.</summary>
        public bool CancelInspect()
        {
            if (!IsInspecting)
                return false;
            ClearAction();
            return true;
        }

        /// <summary>One gun shot, committed after the raycast it belongs
        /// to: the round leaves, the cadence anchor moves, the bolt
        /// lockout starts if the weapon has one, the Fire overlay is
        /// re-struck from zero, and an empty non-bolt gun is already
        /// reloading when this returns. The interval is the caller's,
        /// read before the shot (aiming as it was when the trigger was
        /// pulled, not after a bolt or an auto-reload dropped the aim).</summary>
        public WeaponActionEvents CommitShot(float now, float interval,
            bool automatic)
        {
            if (_current < 0 || _specs[_current].IsMelee ||
                _ammo[_current] <= 0)
                return WeaponActionEvents.None;
            CancelInspect(); // the caller already did, on the intent
            _ammo[_current]--;
            interval = Mathf.Max(0.001f, interval);
            if (automatic)
            {
                // Keep the cadence anchored so the interval does not
                // quantise to whole ticks, but never bank catch-up
                // shots while idle.
                if (_nextShotTime[_current] < now - interval)
                    _nextShotTime[_current] = now;
                _nextShotTime[_current] += interval;
            }
            else
            {
                _nextShotTime[_current] = now + interval;
            }
            StrikeFire(interval, false);

            WeaponActionEvents events = WeaponActionEvents.None;
            if (_specs[_current].BoltSeconds > 0f)
            {
                _boltUntil[_current] = now + _specs[_current].BoltSeconds;
                events |= WeaponActionEvents.BoltStarted;
                // Empty or not, the bolt is worked first; Advance starts
                // the reload on the tick the lockout ends.
            }
            else if (NeedsAutoReload)
            {
                StartReload();
                events |= WeaponActionEvents.ReloadStarted;
            }
            return events;
        }

        /// <summary>One knife swing: its interval, light or heavy, and
        /// the same single overlay clock a shot re-strikes.</summary>
        public void CommitMelee(float now, float interval, bool heavy)
        {
            if (_current < 0)
                return;
            CancelInspect();
            interval = Mathf.Max(0.001f, interval);
            _nextShotTime[_current] = now + interval;
            StrikeFire(interval, heavy);
        }

        /// <summary>Mode, round or attempt start: every magazine full,
        /// no action, bolt or cadence carried over, the weapon in hand
        /// stays in hand. The fire sequence keeps counting (a poller
        /// must never see it go backwards); its age is what resets.</summary>
        public void ResetAll()
        {
            for (int i = 0; i < _specs.Length; i++)
            {
                _ammo[i] = MagazineOf(i);
                _reserve[i] = ReserveOf(i);
                _nextShotTime[i] = 0f;
                _boltUntil[i] = 0f;
            }
            ClearAction();
            _secondsSinceFire = 999f;
            _lastAttackHeavy = false;
        }

        public WeaponActionSnapshot Snapshot(float now)
        {
            WeaponActionSnapshot snapshot = new WeaponActionSnapshot
            {
                WeaponIndex = _current,
                Action = _action,
                ActionSequence = _actionSequence,
                ActionRemaining = Mathf.Max(0f, _actionRemaining),
                ActionDuration = _actionDuration,
                ReloadEmpty = _reloadEmpty,
                Ammo = Ammo,
                Reserve = Reserve,
                FiniteReserve = _finiteReserve,
                FireSequence = _fireSequence,
                SecondsSinceFire = _secondsSinceFire,
                LastFireInterval = _lastFireInterval,
                LastAttackHeavy = _lastAttackHeavy
            };
            snapshot.ActionElapsed = Mathf.Clamp(
                _actionDuration - snapshot.ActionRemaining, 0f,
                Mathf.Max(0f, _actionDuration));
            snapshot.ActionProgress = _actionDuration > 0f
                ? Mathf.Clamp01(snapshot.ActionElapsed / _actionDuration)
                : 0f;
            if (_current >= 0)
            {
                snapshot.MagazineSize = MagazineOf(_current);
                snapshot.ReserveSize = ReserveOf(_current);
                snapshot.IsCyclingBolt = IsCyclingBolt(now);
                snapshot.BoltRemaining =
                    Mathf.Max(0f, _boltUntil[_current] - now);
                snapshot.NextShotIn =
                    Mathf.Max(0f, _nextShotTime[_current] - now);
            }
            return snapshot;
        }

        private bool NeedsAutoReload
        {
            get
            {
                // Empty and feedable. A match gun with nothing behind it
                // stays empty and ready - no auto-reload loop, and the
                // inspect gate that reads this lets the player look at
                // the gun that has run dry.
                return _current >= 0 && !_specs[_current].IsMelee &&
                    MagazineOf(_current) > 0 && _ammo[_current] <= 0 &&
                    (!_finiteReserve || _reserve[_current] > 0);
            }
        }

        private int MagazineOf(int index)
        {
            return _specs[index].IsMelee
                ? 0 : Mathf.Max(0, _specs[index].MagazineSize);
        }

        private int ReserveOf(int index)
        {
            return _specs[index].IsMelee
                ? 0 : Mathf.Max(0, _specs[index].ReserveAmmo);
        }

        private void StartReload()
        {
            _reloadEmpty = _ammo[_current] <= 0;
            float seconds = _specs[_current].ReloadSeconds;
            if (_specs[_current].ReloadPerShellSeconds > 0f)
            {
                int missing = Mathf.Max(1,
                    MagazineOf(_current) - _ammo[_current]);
                if (!_finiteReserve || _reserve[_current] > 0)
                    missing = Mathf.Min(missing, _finiteReserve
                        ? Mathf.Max(1, _reserve[_current]) : missing);
                seconds = missing *
                    _specs[_current].ReloadPerShellSeconds;
            }
            StartAction(WeaponActionKind.Reloading, seconds);
        }

        /// <summary>Patch v2: fire intent during a per-shell reload
        /// keeps the shells already seated and ends the reload, once
        /// at least one cycle is in. False for whole-magazine reloads
        /// (the trigger stays blocked, as before).</summary>
        public bool InterruptPerShellReload()
        {
            if (!IsReloading || _current < 0 ||
                _specs[_current].ReloadPerShellSeconds <= 0f)
                return false;
            float elapsed = _actionDuration - _actionRemaining;
            int shells = Mathf.FloorToInt(elapsed /
                _specs[_current].ReloadPerShellSeconds);
            int cycle = Mathf.Max(1, _specs[_current].ReloadShellsPerCycle);
            if (shells < cycle) return false;
            int room = MagazineOf(_current) - _ammo[_current];
            shells = Mathf.Min(shells, room);
            if (_finiteReserve)
                shells = Mathf.Min(shells, _reserve[_current]);
            if (shells <= 0 && _ammo[_current] <= 0) return false;
            _ammo[_current] += shells;
            if (_finiteReserve) _reserve[_current] -= shells;
            ClearAction();
            return _ammo[_current] > 0;
        }

        private void StartAction(WeaponActionKind kind, float seconds)
        {
            if (kind != WeaponActionKind.Reloading)
                _reloadEmpty = false;
            // A hand-edited zero still takes a tick or two, rather than
            // an empty gun re-arming its auto-reload forever.
            _actionDuration = Mathf.Max(0.01f, seconds);
            _actionRemaining = _actionDuration;
            _action = kind;
            _actionSequence++;
        }

        private void ClearAction()
        {
            _action = WeaponActionKind.Ready;
            _actionRemaining = 0f;
            _actionDuration = 0f;
            _reloadEmpty = false;
        }

        private void StrikeFire(float interval, bool heavy)
        {
            _fireSequence++;
            _secondsSinceFire = 0f;
            _lastFireInterval = interval;
            _lastAttackHeavy = heavy;
        }
    }
}
