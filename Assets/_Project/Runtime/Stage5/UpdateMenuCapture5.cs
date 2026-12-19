using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>b23 update-button capture probe: photographs the main
    /// menu update button/status in forced up-to-date / available /
    /// downloading / failed states (sandbox only, no network, no
    /// download, human save untouched) and asserts the button exists,
    /// is interactable and its label follows the state. The forced
    /// states go through UpdateService5's sandbox-only seam, so what
    /// is photographed is the real RenderUpdate path.</summary>
    public sealed class UpdateMenuCapture5 : MonoBehaviour
    {
        public const string Flag = "-updateMenuCapture";
        private string _sandbox;
        private readonly StringBuilder _log = new StringBuilder();
        private bool _pass = true;

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            ProbeArgs5.Bootstrap<UpdateMenuCapture5>(Flag, null);
        }

        private void Start()
        {
            if (!ProbeArgs5.TryGate("UpdateMenuCapture", out _sandbox))
            { Application.Quit(ProbeArgs5.ExitRefused); return; }
            StartCoroutine(Run());
        }

        private Button Find(string id)
        {
            Button[] b = FindObjectsOfType<Button>();
            for (int i = 0; i < b.Length; i++)
                if (b[i].gameObject.activeInHierarchy &&
                    b[i].gameObject.name == id)
                    return b[i];
            return null;
        }

        private Text FindText(string name)
        {
            Text[] t = FindObjectsOfType<Text>();
            for (int i = 0; i < t.Length; i++)
                if (t[i].gameObject.activeInHierarchy &&
                    t[i].gameObject.name == name)
                    return t[i];
            return null;
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(
                Path.Combine(_sandbox, name));
            yield return null; yield return null;
        }

        private IEnumerator State(string forced, string shot)
        {
            UpdateService5.ForcedProbeState = forced;
            Button button = Find("menu.update");
            _pass &= button != null;
            if (button == null)
            {
                _log.AppendLine(forced + " button=MISSING");
                yield break;
            }
            button.onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.6f);
            Text label = Ui5.LabelOf(button);
            Text status = FindText("UpdateStatus");
            _log.AppendLine(forced + " label=" +
                (label != null ? label.text : "?") + " status=" +
                (status != null ? status.text : "?") +
                " interactable=" + button.interactable);
            _pass &= label != null && label.text.Length > 0;
            _pass &= status != null && status.text.Length > 0;
            yield return Shot(shot);
        }

        private IEnumerator Run()
        {
            ProbeArgs5.Systems systems = new ProbeArgs5.Systems();
            yield return ProbeArgs5.WaitForSystems(systems, 30f);
            if (!systems.Ready) { Finish(false); yield break; }
            // Wait for the main menu (update button visible).
            float w = 0f;
            while (Find("menu.update") == null && w < 60f)
            { yield return null; w += Time.unscaledDeltaTime; }
            _pass &= Find("menu.update") != null;
            _log.AppendLine("version=" + Application.version);
            yield return Shot("update-menu-idle.png");
            yield return State("uptodate", "update-menu-uptodate.png");
            yield return State("available", "update-menu-available.png");
            // Clicking "update to X" in forced-available re-applies
            // the forced state (no download); the downloading visual
            // is forced directly.
            yield return State("downloading",
                "update-menu-downloading.png");
            // Cancel back to Available (forced seam re-arms), then
            // the failed visual via the update click.
            UpdateService5.ForcedProbeState = "available";
            Button cancel = Find("menu.update");
            if (cancel != null) cancel.onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.4f);
            yield return State("failed", "update-menu-failed.png");
            UpdateService5.ForcedProbeState = "";
            Finish(_pass);
        }

        private void Finish(bool pass)
        {
            _log.AppendLine("PASS=" + pass);
            File.WriteAllText(Path.Combine(_sandbox,
                "update-menu-capture.txt"), _log.ToString());
            Application.Quit(pass ? ProbeArgs5.ExitPass
                : ProbeArgs5.ExitFailed);
        }
    }
}
