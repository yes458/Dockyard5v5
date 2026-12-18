using FpsTraining.Stage5;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FpsTraining.Tests
{
    /// <summary>Stage-5C pure logic only: key conflicts, the 15 s
    /// resolution confirmation, application-state transitions and the
    /// first-run decision. No panel renders here, no screen changes
    /// size, no save is touched - those are real-window checks.</summary>
    public sealed class Stage5MenuTests
    {
        [Test]
        public void KeyConflict_FreeKeyIsOk()
        {
            Key[] keys = KeyBindings.Defaults();
            int other;
            Assert.AreEqual(KeyBindVerdict.Ok, KeyConflictLogic.Evaluate(
                keys, (int)BindableAction.Jump, Key.K, out other));
            Assert.AreEqual(-1, other);
        }

        [Test]
        public void KeyConflict_HeldKeyNamesTheOtherAction()
        {
            Key[] keys = KeyBindings.Defaults();
            int other;
            Assert.AreEqual(KeyBindVerdict.Conflict,
                KeyConflictLogic.Evaluate(keys, (int)BindableAction.Jump,
                    Key.W, out other));
            Assert.AreEqual((int)BindableAction.Forward, other);
            // The confirmed bind swaps; nobody ends up keyless or doubled.
            Assert.IsTrue(KeyBindings.TryBind(keys,
                (int)BindableAction.Jump, Key.W));
            Assert.AreEqual(Key.W, keys[(int)BindableAction.Jump]);
            Assert.AreEqual(Key.Space, keys[(int)BindableAction.Forward]);
        }

        [Test]
        public void KeyConflict_ReservedAndFixedGameKeysRefused()
        {
            Key[] keys = KeyBindings.Defaults();
            int other;
            foreach (Key key in new[] { Key.Escape, Key.Tab, Key.F3,
                         Key.Enter, Key.None })
                Assert.AreEqual(KeyBindVerdict.Reserved,
                    KeyConflictLogic.Evaluate(keys, 0, key, out other), key.ToString());
            // F is use/defuse/pick up: binding it used to kill
            // interaction silently (audit 5.5).
            foreach (Key key in new[] { Key.F, Key.F8, Key.F9, Key.M,
                         Key.LeftArrow, Key.RightArrow })
                Assert.AreEqual(KeyBindVerdict.FixedGameKey,
                    KeyConflictLogic.Evaluate(keys, 0, key, out other), key.ToString());
            Assert.AreEqual(KeyBindVerdict.Reserved,
                KeyConflictLogic.Evaluate(keys, 999, Key.K, out other));
            Assert.AreEqual(KeyBindVerdict.Reserved,
                KeyConflictLogic.Evaluate(null, 0, Key.K, out other));
        }

        [Test]
        public void Resolution_TimeoutRevertsExactlyOnce()
        {
            ResolutionConfirm5 r = new ResolutionConfirm5();
            Assert.IsTrue(r.Begin(new ResolutionChoice5(1920, 1080, true),
                new ResolutionChoice5(2560, 1440, true), 100f));
            Assert.AreEqual(15f, r.SecondsLeft(100f), 0.001f);
            Assert.IsFalse(r.Tick(114.9f));
            Assert.IsTrue(r.Tick(115f));
            Assert.AreEqual(ResolutionConfirmState.Reverted, r.State);
            Assert.IsFalse(r.Tick(200f));
            Assert.AreEqual(1920, r.Previous.Width);
            Assert.IsNull(r.Confirm());
        }

        [Test]
        public void Resolution_ConfirmHandsBackCandidateOnlyWhilePending()
        {
            ResolutionConfirm5 r = new ResolutionConfirm5();
            Assert.IsFalse(r.Begin(new ResolutionChoice5(1920, 1080, true),
                new ResolutionChoice5(1920, 1080, true), 0f)); // same
            Assert.IsFalse(r.Begin(new ResolutionChoice5(1920, 1080, true),
                new ResolutionChoice5(320, 200, true), 0f)); // too small
            Assert.IsTrue(r.Begin(new ResolutionChoice5(1920, 1080, true),
                new ResolutionChoice5(1920, 1080, false), 0f));
            ResolutionChoice5 ok = r.Confirm();
            Assert.IsNotNull(ok);
            Assert.IsFalse(ok.FullScreen);
            Assert.IsFalse(r.Tick(100f)); // confirmed never reverts
        }

        [Test]
        public void Resolution_CancelReturnsPrevious()
        {
            ResolutionConfirm5 r = new ResolutionConfirm5();
            r.Begin(new ResolutionChoice5(1280, 720, false),
                new ResolutionChoice5(3840, 2160, true), 5f);
            Assert.AreEqual(1280, r.Cancel().Width);
            Assert.AreEqual(ResolutionConfirmState.Reverted, r.State);
        }

        [Test]
        public void Flow_LegalRoundTripAndIllegalJumps()
        {
            Assert.IsTrue(AppFlowLogic.CanGo(AppState5.Boot, AppState5.MainMenu));
            Assert.IsTrue(AppFlowLogic.CanGo(AppState5.MainMenu, AppState5.Loading));
            Assert.IsTrue(AppFlowLogic.CanGo(AppState5.Loading, AppState5.Match));
            Assert.IsTrue(AppFlowLogic.CanGo(AppState5.Loading, AppState5.Range));
            Assert.IsTrue(AppFlowLogic.CanGo(AppState5.Loading, AppState5.MainMenu));
            Assert.IsTrue(AppFlowLogic.CanGo(AppState5.Match, AppState5.Results));
            Assert.IsTrue(AppFlowLogic.CanGo(AppState5.Results, AppState5.MainMenu));
            Assert.IsTrue(AppFlowLogic.CanGo(AppState5.Results, AppState5.Loading));
            Assert.IsFalse(AppFlowLogic.CanGo(AppState5.Boot, AppState5.Match));
            Assert.IsFalse(AppFlowLogic.CanGo(AppState5.MainMenu, AppState5.Match));
            Assert.IsFalse(AppFlowLogic.CanGo(AppState5.MainMenu, AppState5.Results));
        }

        [Test]
        public void Flow_DeriveFromSessionMachinery()
        {
            Assert.AreEqual(AppState5.MainMenu,
                AppFlowLogic.Derive(ModePhase.Menu, true, false));
            Assert.AreEqual(AppState5.Match,
                AppFlowLogic.Derive(ModePhase.Playing, true, false));
            Assert.AreEqual(AppState5.Match,
                AppFlowLogic.Derive(ModePhase.Paused, true, false));
            Assert.AreEqual(AppState5.Range,
                AppFlowLogic.Derive(ModePhase.Playing, false, false));
            Assert.AreEqual(AppState5.Results,
                AppFlowLogic.Derive(ModePhase.Results, false, false));
            // A finished match is still ModePhase.Playing behind its panel.
            Assert.AreEqual(AppState5.Results,
                AppFlowLogic.Derive(ModePhase.Playing, true, true));
        }

        [Test]
        public void FirstRun_OnlyAGenuinelyNewPlayer()
        {
            Assert.IsTrue(FirstRunLogic.ShouldShow(true, false, false, false));
            Assert.IsFalse(FirstRunLogic.ShouldShow(false, false, false, false));
            Assert.IsFalse(FirstRunLogic.ShouldShow(true, true, false, false));
            // Old PlayerPrefs/history/backup: an upgrading player, never
            // a first run over their settings.
            Assert.IsFalse(FirstRunLogic.ShouldShow(true, false, true, false));
            Assert.IsFalse(FirstRunLogic.ShouldShow(true, false, false, true));
        }

        [Test]
        public void Settings_DeviceIconByDefaultAndTeamPanelField()
        {
            Stage5Settings s = new Stage5Settings();
            Assert.IsFalse(s.NumericCountdown); // spec/5A: icon, opt-in numbers
            Assert.IsFalse(s.TeamPanelOnRight);
            Assert.Contains("TeamPanelOnRight", Stage5Settings.KnownFieldsV1);
        }

        [Test]
        public void Scroll_RowsAnchorToContentTop()
        {
            // Regression (human playtest 2026-12-17): settings pages
            // rendered empty and match setup could not scroll to its
            // start button because scroll rows used centre anchors
            // while RowCursor5 writes y from the content top.
            GameObject host = new GameObject("Host", typeof(RectTransform));
            try
            {
                Transform content = Ui5.Scroll(host.transform, "Page",
                    Vector2.zero, new Vector2(800f, 600f));
                RowCursor5 cursor = new RowCursor5(content, 760f);
                float y = cursor.Next();
                Button row = Ui5.Button(content, "row", "Row",
                    new Vector2(0f, y), new Vector2(300f, 48f), null);
                RectTransform rect = (RectTransform)row.transform;
                Assert.AreEqual(1f, rect.anchorMin.y, 0.001f);
                Assert.AreEqual(1f, rect.anchorMax.y, 0.001f);
                Assert.AreEqual(y, rect.anchoredPosition.y, 0.001f);
                // Nested labels keep centre anchors inside their button.
                RectTransform label = (RectTransform)
                    row.transform.GetChild(0);
                Assert.AreEqual(0.5f, label.anchorMin.y, 0.001f);
                ScrollRect scroll =
                    host.GetComponentInChildren<ScrollRect>();
                Assert.IsNotNull(scroll);
                Assert.IsNotNull(scroll.verticalScrollbar);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void FirstRun_QualityRecommendationOrder()
        {
            Assert.AreEqual(0, FirstRunLogic.RecommendTier(2000, 8000, 4));
            Assert.AreEqual(1, FirstRunLogic.RecommendTier(4000, 8000, 4));
            Assert.AreEqual(2, FirstRunLogic.RecommendTier(8000, 16000, 8));
        }
    }
}
