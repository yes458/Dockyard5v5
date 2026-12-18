using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The stage-5B owner: one component integration adds beside
    /// MatchMode and configures once. It holds the recorder, the
    /// spectate camera, the death recap and the results screens, and it
    /// is the only place that knows the per-match subscription dance -
    /// MatchMode builds a new state machine and a new device controller
    /// every match, so this watches for the match object to change (one
    /// reference comparison a frame, no polling of game state), detaches
    /// the old recorder whole and attaches a new one. Every subscription
    /// made here is unmade here; MatchMode.DamageApplied (stage 5A's
    /// event on the one damage door) is subscribed once the mode is
    /// known and released in OnDisable, so 5B needs no MatchMode edit.
    ///
    /// The save gate is also here, in one place, because stage 4 already
    /// had the accident once: a recording is written only under a probe
    /// sandbox, or for a real human match that is neither bot-only nor
    /// manually driven. An unsandboxed batch or probe run records in
    /// memory at most and writes nothing; suppressed presentation (the
    /// 200-match batch) does not even record.
    ///
    /// The old MatchUi round and match-end panels are hidden by these
    /// handlers, which run after MatchMode's own phase handler because
    /// they subscribed later. That keeps the stage-2 file untouched for
    /// 5B, at the cost of the old panel existing for the length of one
    /// event dispatch, never a frame.
    /// </summary>
    [DefaultExecutionOrder(55)]
    public sealed class MatchPresentation5 : MonoBehaviour
    {
        private MatchMode _mode;
        private Stage5Settings _settings;
        private Spectate5 _spectate;
        private DeathRecap5 _recap;
        private Results5 _results;
        private VisualAudioCues5 _cues;
        private MatchStateMachine _match;
        private MatchRecorder5 _recorder;
        private MatchSettings _lastSettings;
        private MatchResultEntry5 _lastEntry;
        private int _humanId = -1;
        private int _humanTeam;
        private bool _hookSubscribed;

        public Spectate5 Spectate { get { return _spectate; } }
        public Results5 Results { get { return _results; } }
        public MatchRecorder5 Recorder { get { return _recorder; } }
        public bool ResultsOpen
        {
            get { return _results != null && _results.ScreenOpen; }
        }

        public void Configure(MatchMode mode, Stage5Settings settings = null)
        {
            _mode = mode;
            _settings = settings ?? Stage5App.Settings ?? new Stage5Settings();
            EnsureChildren();
            _spectate.Bind(_mode, _settings);
            _spectate.SetSettings(_settings);
            _recap.Bind(_mode);
            _cues.Bind(_mode);
            _results.SaveRoot = SaveRoot;
            SubscribeDamage();
        }

        private void EnsureChildren()
        {
            if (_spectate == null)
                _spectate = gameObject.GetComponent<Spectate5>() ??
                            gameObject.AddComponent<Spectate5>();
            if (_recap == null)
                _recap = gameObject.GetComponent<DeathRecap5>() ??
                         gameObject.AddComponent<DeathRecap5>();
            if (_cues == null)
                _cues = gameObject.GetComponent<VisualAudioCues5>() ??
                        gameObject.AddComponent<VisualAudioCues5>();
            if (_results == null)
            {
                _results = gameObject.GetComponent<Results5>() ??
                           gameObject.AddComponent<Results5>();
                _results.RematchRequested = Rematch;
                _results.MenuRequested = ReturnToMenu;
                _results.StatisticsRequested = delegate
                {
                    OpenStatistics(delegate
                    {
                        if (_lastEntry != null)
                            _results.ShowMatch(_lastEntry, _humanTeam);
                        else
                            _results.CloseScreen();
                    });
                };
            }
        }

        private string SaveRoot
        {
            get
            {
                if (_mode != null &&
                    !string.IsNullOrEmpty(_mode.ProbeSandboxRoot))
                    return _mode.ProbeSandboxRoot;
                return Stage5App.SaveRoot;
            }
        }

        private bool Sandboxed
        {
            get
            {
                return (_mode != null &&
                        !string.IsNullOrEmpty(_mode.ProbeSandboxRoot)) ||
                       !string.IsNullOrEmpty(Stage5App.SandboxRoot);
            }
        }

        /// <summary>The one write gate. Sandbox always; otherwise only a
        /// real human match, not bot-only, not manually driven.</summary>
        private bool CanWrite
        {
            get
            {
                if (Sandboxed) return true;
                if (ProbeArgs5.AnyProbeRun()) return false; // no sandbox, no write
                return _mode != null && _match != null && _humanId >= 0 &&
                       !_match.Settings.BotOnlyMatch && !_mode.ManualDrive;
            }
        }

        private void SubscribeDamage()
        {
            if (_hookSubscribed || _mode == null) return;
            _mode.DamageApplied += OnDamageJudged;
            _hookSubscribed = true;
        }

        private void OnEnable()
        {
            SubscribeDamage();
        }

        private void OnDisable()
        {
            if (_hookSubscribed && _mode != null)
                _mode.DamageApplied -= OnDamageJudged;
            _hookSubscribed = false;
            DetachMatch();
        }

        private void OnDamageJudged(ActorDamageRequest request,
            ActorDamageResult result)
        {
            if (_recorder == null || _match == null ||
                _recorder.Match != _match)
                return;
            _recorder.OnDamageJudged(request, result);
        }

        private void Update()
        {
            if (_mode == null) return;
            if (Stage5App.Settings != null &&
                Stage5App.Settings != _settings)
            {
                _settings = Stage5App.Settings;
                EnsureChildren();
                _spectate.SetSettings(_settings);
            }
            MatchStateMachine current = _mode.IsActive ? _mode.Match : null;
            if (current != _match)
            {
                DetachMatch();
                if (current != null) AttachMatch(current);
            }
            if (_recorder != null) _recorder.FlushPending();
        }

        private void AttachMatch(MatchStateMachine match)
        {
            EnsureChildren();
            _match = match;
            _lastSettings = match.Settings;
            _humanId = -1;
            _humanTeam = (int)MatchTeam.Alpha;
            for (int i = 0; i < match.Players.Count; i++)
                if (match.Players[i].IsHuman)
                {
                    _humanId = match.Players[i].PlayerId;
                    _humanTeam = (int)match.Players[i].Team;
                }
            _results.SaveRoot = SaveRoot;
            _results.CloseScreen();
            _recap.Hide();
            _spectate.Bind(_mode, _settings);
            _spectate.ResetForRound();
            if (_mode.SuppressPresentation) return;
            _recorder = new MatchRecorder5(match, _humanId);
            _recorder.Attach();
            _recorder.HumanKilled += OnHumanKilled;
            match.PhaseChanged += OnPhaseChanged;
            match.PlayerDied += OnPlayerDied;
            match.RoundEnded += OnRoundEnded;
        }

        private void DetachMatch()
        {
            if (_match != null)
            {
                _match.PhaseChanged -= OnPhaseChanged;
                _match.PlayerDied -= OnPlayerDied;
                _match.RoundEnded -= OnRoundEnded;
            }
            if (_recorder != null)
            {
                _recorder.HumanKilled -= OnHumanKilled;
                _recorder.Detach();
                _recorder = null;
            }
            _match = null;
            if (_recap != null) _recap.Hide();
            if (_spectate != null) _spectate.ResetForRound();
        }

        private void OnPlayerDied(KillFeedEntry entry)
        {
            if (_spectate != null) _spectate.NotifyDeath(entry);
        }

        private void OnHumanKilled(KillFeedEntry entry)
        {
            if (_settings == null || !_settings.DeathRecapEnabled ||
                _recorder == null || _mode.SuppressPresentation)
                return;
            DeathRecapData5 data = DeathRecapLogic5.Build(
                _recorder.Recording, entry, _humanId);
            PlayerState killer = _match != null
                ? _match.PlayerById(entry.KillerId) : null;
            _recap.Show(data, killer != null ? killer.DisplayName : "");
        }

        private void OnRoundEnded(RoundRecord record)
        {
            if (_humanId < 0 || _mode.SuppressPresentation) return;
            _recap.Hide();
            // About five seconds by configuration; a skipped round-end
            // delay still gets a brief banner instead of none (estimate).
            float seconds = _match.Settings.SkipRoundEndDelay
                ? 1.5f : _match.Config.RoundEndSeconds;
            MatchStateMachine match = _match;
            _results.ShowRound(record, delegate(int id)
            {
                PlayerState p = match.PlayerById(id);
                return p != null ? p.DisplayName : "";
            }, _humanTeam, seconds);
        }

        private void OnPhaseChanged(MatchPhase before, MatchPhase after)
        {
            if (_mode == null || _match == null) return;
            if (after == MatchPhase.BuyPhase)
            {
                _spectate.ResetForRound();
                _recap.Hide();
                _results.HideRound();
            }
            else if (after == MatchPhase.RoundEnd)
            {
                // MatchMode's handler ran first and showed the stage-2
                // panel; the 5B panel from RoundEnded is the one that
                // stays.
                if (_mode.Ui != null) _mode.Ui.HideRoundResult();
            }
            else if (after == MatchPhase.MatchEnd)
            {
                FinishMatch();
            }
        }

        private void FinishMatch()
        {
            if (_mode.Ui != null) _mode.Ui.HideMatchEnd();
            _recap.Hide();
            _spectate.ResetForRound();
            string iso = DateTime.UtcNow.ToString("o");
            MatchSaveData save = MatchSave.Capture(_match, iso);
            MatchRecording5 recording = _recorder != null
                ? _recorder.Finish(save, iso) : null;
            if (recording != null && CanWrite)
            {
                string error;
                if (!MatchResultsStore5.AppendRecording(SaveRoot, recording,
                        out error))
                    GameLog.Warn("results",
                        "recording not written: " + error);
            }
            _lastEntry = new MatchResultEntry5
            {
                Save = save,
                Recording = recording
            };
            _results.SaveRoot = SaveRoot;
            if (_humanId >= 0 && !_mode.SuppressPresentation)
                _results.ShowMatch(_lastEntry, _humanTeam);
        }

        // ---- buttons and the menu's statistics door ---------------------------

        private void Rematch()
        {
            _results.CloseScreen();
            // The same settings object the old restart used, seed
            // included: a rematch of this match, not a silently
            // re-rolled one. Changing the seed is the setup screen's job.
            if (_mode != null && _lastSettings != null)
                _mode.StartMatchWith(_lastSettings);
        }

        private void ReturnToMenu()
        {
            _results.CloseScreen();
            if (_mode != null) _mode.ExitToMenu();
        }

        /// <summary>The statistics page for the main menu as well as the
        /// results page: history and recordings joined under the current
        /// root, training history from the same root.</summary>
        public void OpenStatistics(Action onBack)
        {
            EnsureChildren();
            _results.SaveRoot = SaveRoot;
            string error;
            List<MatchResultEntry5> entries =
                MatchResultsStore5.LoadAll(SaveRoot, out error);
            if (!string.IsNullOrEmpty(error))
                GameLog.Warn("results", "statistics load: " + error);
            _results.ShowStatistics(entries, onBack);
        }
    }
}
