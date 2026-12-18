using System.Collections;
using System.IO;
using System.Text;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The human-entry hard gate, stage-5 replacement for the retired
    /// -humanEntryProbe (which deliberately wrote a polluted
    /// match.settings into the human PlayerPrefs and clicked the old
    /// Chinese menu by label; MatchProbes now refuses that flag).
    ///
    ///   Dockyard5v5.exe -humanEntry5 -stage5Sandbox &lt;dir&gt;
    ///
    /// No sandbox, no start. Real window, the real new shell, real uGUI
    /// callbacks by stable button id (menu.match, setup.start,
    /// pause.menu, confirm.yes) - never a direct StartMatchWith. The
    /// only stand-ins for a person: callbacks instead of OS mouse
    /// clicks, PauseGame instead of Esc, and the existing debug verb to
    /// end the buy phase so bot movement can be measured without
    /// waiting out the clock. Asserts, twice: 1 human + 4 team-mate
    /// bots + 5 enemy bots, not bot-only, player at the Dockyard spawn,
    /// stage-5 HUD present, presentation (5B) wired; then bots actually
    /// move in the live round and the pause door returns to the menu.
    /// Polluted-save cleaning itself is covered by EditMode tests over
    /// AsHumanMatch, because recreating the pollution would mean
    /// writing the human PlayerPrefs this probe exists to protect.
    /// Exit 0 pass, 2 refused, 3 ran and failed.
    /// </summary>
    public sealed class HumanEntry5 : MonoBehaviour
    {
        public const string Flag = "-humanEntry5";
        private string _sandbox;
        private readonly StringBuilder _log = new StringBuilder();
        private bool _pass = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            ProbeArgs5.Bootstrap<HumanEntry5>(Flag, null);
        }

        private void Start()
        {
            if (!ProbeArgs5.TryGate("HumanEntry5", out _sandbox))
            {
                Application.Quit(ProbeArgs5.ExitRefused);
                return;
            }
            StartCoroutine(Run());
        }

        private Button Find(string id)
        {
            Button[] buttons = FindObjectsOfType<Button>();
            for (int i = 0; i < buttons.Length; i++)
                if (buttons[i].gameObject.activeInHierarchy &&
                    buttons[i].gameObject.name == id)
                    return buttons[i];
            return null;
        }

        private IEnumerator Click(string id, float timeoutSeconds)
        {
            float waited = 0f;
            while (waited < timeoutSeconds)
            {
                Button button = Find(id);
                if (button != null)
                {
                    _log.AppendLine("click=" + id);
                    button.onClick.Invoke();
                    yield break;
                }
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
            _log.AppendLine("MISSING_BUTTON=" + id);
            _pass = false;
        }

        private IEnumerator WaitFor(System.Func<bool> ready,
            float timeoutSeconds, string what)
        {
            float waited = 0f;
            while (waited < timeoutSeconds)
            {
                if (ready()) yield break;
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
            _log.AppendLine("TIMEOUT=" + what);
            _pass = false;
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_sandbox, name));
            yield return null;
            yield return null;
        }

        private void Snapshot(string tag, MatchMode mode)
        {
            if (mode == null || mode.Match == null)
            {
                _log.AppendLine(tag + " match=null ok=False");
                _pass = false;
                return;
            }
            int humans = 0, ally = 0, enemy = 0;
            for (int i = 0; i < mode.Actors.Count; i++)
                if (mode.Actors[i].IsHuman) humans++;
                else if (mode.Actors[i].State.Team == MatchTeam.Alpha) ally++;
                else enemy++;
            MatchActorRuntime human = mode.ActorById(0);
            float spawnDist = human != null
                ? Vector3.Distance(mode.Motor.SimulationPosition, human.Spawn)
                : 999f;
            bool hud = GameObject.Find("MatchHud") != null;
            bool presentation = mode.Presentation5 != null &&
                                mode.Presentation5.Spectate != null;
            bool ok = mode.IsActive && !mode.Match.Settings.BotOnlyMatch &&
                      mode.Match.Phase == MatchPhase.BuyPhase &&
                      mode.Actors.Count == 10 && humans == 1 && ally == 4 &&
                      enemy == 5 && spawnDist < 1f && hud && presentation;
            _log.AppendLine(tag + " active=" + mode.IsActive +
                " botOnly=" + mode.Match.Settings.BotOnlyMatch +
                " phase=" + mode.Match.Phase +
                " actors=" + mode.Actors.Count + " humans=" + humans +
                " allyBots=" + ally + " enemyBots=" + enemy +
                " player=" + mode.Motor.SimulationPosition +
                " spawn=" + (human != null ? human.Spawn.ToString() : "none") +
                " spawnDist=" + spawnDist.ToString("0.###") +
                " hud=" + hud + " presentation5=" + presentation +
                " sandbox=" + mode.ProbeSandboxRoot + " ok=" + ok);
            _pass &= ok;
        }

        private static Vector2 CenterOnScreen(RectTransform rect)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector3 center = (corners[0] + corners[2]) * 0.5f;
            return RectTransformUtility.WorldToScreenPoint(null, center);
        }

        private static bool CenterIn(RectTransform rect, RectTransform area)
        {
            Vector3[] corners = new Vector3[4];
            area.GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(
                null, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(
                null, corners[2]);
            Vector2 center = CenterOnScreen(rect);
            return center.x >= min.x && center.x <= max.x &&
                   center.y >= min.y && center.y <= max.y;
        }

        private ScrollRect FindScroll(string name)
        {
            ScrollRect[] rects = FindObjectsOfType<ScrollRect>();
            for (int i = 0; i < rects.Length; i++)
                if (rects[i].gameObject.activeInHierarchy &&
                    rects[i].gameObject.name == name)
                    return rects[i];
            return null;
        }

        /// <summary>Settings pages must actually show rows. The first
        /// human playtest (2026-12-17) found all seven pages empty:
        /// scroll rows were centre-anchored while their coordinates
        /// were written from the top, and no probe had ever opened
        /// settings. Clicking a button id proves nothing about what a
        /// person can see, so assert visible rows in the viewport.</summary>
        private IEnumerator CheckSettings()
        {
            yield return Click("menu.settings", 10f);
            for (int page = 0; page < 7; page++)
            {
                yield return Click("settings.tab." + page, 5f);
                yield return null;
                yield return null;
                ScrollRect scroll = FindScroll("Page");
                int rows = 0, visible = 0;
                if (scroll != null && scroll.content != null)
                {
                    rows = scroll.content.childCount;
                    for (int i = 0; i < rows; i++)
                    {
                        RectTransform child =
                            scroll.content.GetChild(i) as RectTransform;
                        if (child != null && child.rect.width > 1f &&
                            child.rect.height > 1f &&
                            CenterIn(child, scroll.viewport))
                            visible++;
                    }
                }
                bool ok = scroll != null && rows > 0 && visible >= 3;
                _log.AppendLine("settings page=" + page + " rows=" + rows +
                    " visibleInViewport=" + visible + " ok=" + ok);
                _pass &= ok;
                if (page == 0) yield return Shot("00-settings-general.png");
            }
            yield return Click("settings.back", 5f);
            yield return null;
        }

        /// <summary>Match setup: the start button must be on screen
        /// without scrolling, and the wheel must actually move the
        /// list to its bottom (same playtest: start was unreachable).</summary>
        private IEnumerator CheckSetup()
        {
            yield return null;
            yield return null;
            Button start = Find("setup.start");
            bool startVisible = start != null;
            Vector2 center = start != null
                ? CenterOnScreen((RectTransform)start.transform)
                : Vector2.zero;
            if (start != null)
            {
                Vector3[] corners = new Vector3[4];
                ((RectTransform)start.transform).GetWorldCorners(corners);
                for (int i = 0; i < 4; i++)
                {
                    Vector2 corner = RectTransformUtility
                        .WorldToScreenPoint(null, corners[i]);
                    startVisible &= corner.x >= 0f &&
                        corner.x <= Screen.width && corner.y >= 0f &&
                        corner.y <= Screen.height;
                }
            }
            ScrollRect scroll = FindScroll("Rows");
            float before = scroll != null
                ? scroll.verticalNormalizedPosition : -1f;
            if (scroll != null)
            {
                PointerEventData wheel =
                    new PointerEventData(EventSystem.current);
                wheel.scrollDelta = new Vector2(0f, -5f);
                scroll.OnScroll(wheel);
            }
            yield return null;
            float afterWheel = scroll != null
                ? scroll.verticalNormalizedPosition : -1f;
            bool wheelMoved = scroll != null && afterWheel < before - 0.01f;
            bool bottomVisible = false;
            if (scroll != null && scroll.content.childCount > 0)
            {
                scroll.verticalNormalizedPosition = 0f;
                Canvas.ForceUpdateCanvases();
                yield return null;
                yield return null;
                RectTransform last = scroll.content.GetChild(
                    scroll.content.childCount - 1) as RectTransform;
                bottomVisible = last != null &&
                    CenterIn(last, scroll.viewport);
            }
            bool ok = startVisible && wheelMoved && bottomVisible;
            _log.AppendLine("setup startVisible=" + startVisible +
                " startCenter=" + center + " screen=" + Screen.width +
                "x" + Screen.height + " wheel " + before.ToString("0.###") +
                "->" + afterWheel.ToString("0.###") +
                " bottomVisible=" + bottomVisible + " ok=" + ok);
            _pass &= ok;
            yield return Shot("00-setup-bottom.png");
        }

        private IEnumerator EnterOnce(string tag, MatchMode mode)
        {
            yield return Click("menu.match", 60f);
            yield return CheckSetup();
            yield return Click("setup.start", 10f);
            yield return WaitFor(delegate
            {
                return mode.IsActive && mode.Match != null &&
                       mode.Match.Phase == MatchPhase.BuyPhase;
            }, 120f, tag + " match start (map build included)");
            Snapshot(tag, mode);
        }

        private IEnumerator Run()
        {
            ProbeArgs5.Systems systems = new ProbeArgs5.Systems();
            yield return ProbeArgs5.WaitForSystems(systems, 30f);
            if (!systems.Ready)
            {
                _log.AppendLine("systems not ready");
                Finish(false);
                yield break;
            }
            MatchMode mode = systems.Match;
            ModeManager modes = systems.Modes;
            if (!mode.SetProbeSandboxRoot(_sandbox))
            {
                Finish(false);
                yield break;
            }

            yield return CheckSettings();
            yield return EnterOnce("first", mode);
            yield return Shot("01-first-buy.png");
            if (mode.Match != null)
            {
                Vector3[] before = new Vector3[mode.Actors.Count];
                for (int i = 0; i < mode.Actors.Count; i++)
                    before[i] = mode.ActorPosition(mode.Actors[i]);
                mode.DebugVerb("end-phase");
                yield return new WaitForSecondsRealtime(4f);
                int moved = 0;
                float maxMove = 0f;
                for (int i = 0; i < mode.Actors.Count; i++)
                    if (!mode.Actors[i].IsHuman)
                    {
                        float d = Vector3.Distance(before[i],
                            mode.ActorPosition(mode.Actors[i]));
                        maxMove = Mathf.Max(maxMove, d);
                        if (d > 0.5f) moved++;
                    }
                bool live = mode.Match != null &&
                            mode.Match.Phase == MatchPhase.RoundLive &&
                            moved > 0;
                _log.AppendLine("live phase=" +
                    (mode.Match != null ? mode.Match.Phase.ToString() : "null") +
                    " botsMovedOver0.5m=" + moved +
                    " maxMove=" + maxMove.ToString("0.###") + " ok=" + live);
                _pass &= live;
            }
            yield return Shot("02-first-live.png");

            modes.PauseGame();
            yield return null;
            yield return Click("pause.menu", 10f);
            // ConfirmBeforeLeaving defaults on; the confirm may not
            // exist if the sandbox settings turned it off.
            if (Find("confirm.yes") != null)
                yield return Click("confirm.yes", 5f);
            yield return WaitFor(delegate
            {
                return modes.Phase == ModePhase.Menu && !mode.IsActive;
            }, 15f, "back to menu");
            _log.AppendLine("backToMenu phase=" + modes.Phase +
                            " matchActive=" + mode.IsActive);

            yield return EnterOnce("second", mode);
            yield return Shot("03-second-buy.png");
            Finish(_pass);
        }

        private void Finish(bool pass)
        {
            _log.AppendLine("PASS=" + pass);
            ProbeArgs5.WriteReport(_sandbox, "human-entry5.txt",
                _log.ToString());
            Debug.Log("[HumanEntry5]\n" + _log);
            Application.Quit(pass ? ProbeArgs5.ExitPass
                                  : ProbeArgs5.ExitFailed);
        }
    }
}
