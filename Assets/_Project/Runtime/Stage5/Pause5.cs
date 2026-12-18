using System;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>Esc pause. The pause itself is ModeManager's
    /// (ApplyPhase: timeScale 0, IsPaused, ADS exited, cursor freed) -
    /// a real pause of the 128 Hz simulation, not a panel over a live
    /// match. This screen only offers the doors: resume, settings,
    /// restart / end for training, and for a match abandon or return
    /// to the main menu, both behind a confirmation because an
    /// abandoned match is not saved. Title is localized and says
    /// "match" for a match (the old panel said the range's name,
    /// because a match rides the range session).</summary>
    public sealed class Pause5
    {
        public readonly GameObject Root;
        private readonly AppFlow5 _flow;
        private readonly Text _title;
        private readonly GameObject _matchButtons, _trainingButtons, _confirm;
        private readonly Text _confirmText;
        private Action _confirmed;

        public bool ConfirmUp { get { return _confirm.activeSelf; } }
        public void HideConfirm() { _confirm.SetActive(false); _confirmed = null; }

        public Pause5(AppFlow5 flow, Transform parent)
        {
            _flow = flow;
            Root = Ui5.Screen(parent, "Pause5", 0.82f);
            Image panel = Ui5.Image("Panel", Root.transform, Ui5.Panel,
                Vector2.zero, new Vector2(560f, 680f));
            Transform r = panel.transform;
            _title = Ui5.RawText("Title", r, "", 38, TextAnchor.MiddleCenter,
                new Vector2(0f, 282f), new Vector2(480f, 56f));
            Text paused = Ui5.KeyText(r, "menu.paused", 19,
                TextAnchor.MiddleCenter, new Vector2(0f, 238f),
                new Vector2(480f, 32f));
            paused.color = Ui5.Muted;

            Ui5.KeyButton(r, "pause.resume", "menu.resume",
                new Vector2(0f, 172f), new Vector2(400f, 62f),
                delegate { _flow.Refs.Modes.ResumeGame(); }, 24);
            Ui5.KeyButton(r, "pause.settings", "menu.settings",
                new Vector2(0f, 94f), new Vector2(400f, 62f),
                delegate { _flow.OpenSettings(); }, 24);

            _trainingButtons = Ui5.Rect("Training", r).gameObject;
            Ui5.KeyButton(_trainingButtons.transform, "pause.restart",
                "menu.restart", new Vector2(0f, 16f), new Vector2(400f, 62f),
                delegate { _flow.Refs.Modes.RestartMode(); }, 24);
            Ui5.KeyButton(_trainingButtons.transform, "pause.end",
                "pause.end_session", new Vector2(0f, -62f),
                new Vector2(400f, 62f),
                delegate { _flow.Refs.Modes.EndSession(); }, 24);

            _matchButtons = Ui5.Rect("Match", r).gameObject;
            Ui5.KeyButton(_matchButtons.transform, "pause.abandon",
                "pause.abandon_match", new Vector2(0f, 16f),
                new Vector2(400f, 62f), delegate
                {
                    Ask("menu.leave_match_confirm", delegate
                    { _flow.ReturnToMenu("match abandoned"); });
                }, 24);
            Ui5.KeyButton(_matchButtons.transform, "pause.restartMatch",
                "menu.restart", new Vector2(0f, -62f),
                new Vector2(400f, 62f),
                delegate { _flow.Refs.Modes.RestartMode(); }, 24);

            Ui5.KeyButton(r, "pause.menu", "menu.return_to_menu",
                new Vector2(0f, -150f), new Vector2(400f, 62f), delegate
                {
                    if (_flow.Refs.Modes.IsMatchSession &&
                        Stage5App.Settings.ConfirmBeforeLeaving)
                        Ask("menu.leave_match_confirm", delegate
                        { _flow.ReturnToMenu("pause menu"); });
                    else _flow.ReturnToMenu("pause menu");
                }, 24);
            Text hint = Ui5.KeyText(r, "pause.esc_hint", 18,
                TextAnchor.MiddleCenter, new Vector2(0f, -250f),
                new Vector2(440f, 30f));
            hint.color = Ui5.Muted;

            _confirm = Ui5.Screen(Root.transform, "Confirm", 0.7f);
            Image box = Ui5.Image("Box", _confirm.transform, Ui5.Panel,
                Vector2.zero, new Vector2(640f, 300f));
            _confirmText = Ui5.RawText("Text", box.transform, "", 23,
                TextAnchor.MiddleCenter, new Vector2(0f, 60f),
                new Vector2(560f, 110f));
            Ui5.KeyButton(box.transform, "confirm.yes", "common.confirm",
                new Vector2(-140f, -80f), new Vector2(240f, 60f), delegate
                {
                    Action a = _confirmed; HideConfirm();
                    if (a != null) a();
                }, 23);
            Ui5.KeyButton(box.transform, "confirm.no", "common.cancel",
                new Vector2(140f, -80f), new Vector2(240f, 60f),
                delegate { HideConfirm(); }, 23);
            _confirm.SetActive(false);
            Root.SetActive(false);
        }

        private void Ask(string key, Action confirmed)
        {
            _confirmText.text = Localization.Get(key);
            _confirmed = confirmed;
            _confirm.SetActive(true);
        }

        public void Refresh()
        {
            bool match = _flow.Refs.Modes.IsMatchSession;
            _matchButtons.SetActive(match);
            _trainingButtons.SetActive(!match);
            _title.text = match
                ? DisplayNames.ModeName("Match")
                : _flow.Refs.Modes.HasMode
                    ? DisplayNames.ModeName(_flow.Refs.Modes.Mode)
                    : Localization.Get("menu.paused");
            if (!Root.activeSelf) HideConfirm();
        }
    }
}
