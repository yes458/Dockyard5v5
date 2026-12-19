using System.Collections;
using System.IO;
using System.Text;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>b24 outline capture probe (sandbox only): stages one
    /// teammate and one enemy side by side in front of the human in a
    /// real match and photographs them with the enemy-outline setting
    /// on and off. Asserts the relation stamps and shell visibility:
    /// enemy rim shown only while the setting is on, teammate shell
    /// never shown. Staging teleports are probe-only; the shells
    /// photographed are the real pooled match bots.</summary>
    public sealed class OutlineCapture5 : MonoBehaviour
    {
        public const string Flag = "-outlineCapture";
        private string _sandbox;
        private readonly StringBuilder _log = new StringBuilder();
        private bool _pass = true;

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            ProbeArgs5.Bootstrap<OutlineCapture5>(Flag, null);
        }

        private void Start()
        {
            if (!ProbeArgs5.TryGate("OutlineCapture", out _sandbox))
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

        private IEnumerator Click(string id)
        {
            float w = 0f;
            while (w < 60f)
            {
                Button b = Find(id);
                if (b != null) { b.onClick.Invoke(); yield break; }
                yield return null; w += Time.unscaledDeltaTime;
            }
            _log.AppendLine("MISSING=" + id); _pass = false;
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(
                Path.Combine(_sandbox, name));
            yield return null; yield return null;
        }

        private static EnemyHighlight ShellOf(MatchActorRuntime a)
        {
            return a.Root.GetComponentInChildren<EnemyHighlight>(true);
        }

        private void Stage(MatchMode mode, MatchActorRuntime a,
            Vector3 at, float faceYaw)
        {
            a.Root.transform.position = at;
            a.Spawn = at;
            a.SpawnYaw = faceYaw;
            a.Root.transform.rotation =
                Quaternion.Euler(0f, faceYaw, 0f);
            mode.Ai.TeleportBotForProbe(a, at);
        }

        private void AssertAll(MatchMode mode, bool settingOn,
            string label)
        {
            int allies = 0, enemies = 0, allyShown = 0, enemyShown = 0;
            for (int i = 0; i < mode.Actors.Count; i++)
            {
                MatchActorRuntime a = mode.Actors[i];
                if (a.IsHuman) continue;
                EnemyHighlight h = ShellOf(a);
                _pass &= h != null;
                if (h == null) continue;
                bool ally = a.State.Team == MatchTeam.Alpha;
                _pass &= h.Relation == (ally
                    ? OutlineRelation.Ally : OutlineRelation.Enemy);
                if (ally) { allies++; if (h.ShellShown) allyShown++; }
                else { enemies++; if (h.ShellShown) enemyShown++; }
            }
            _log.AppendLine(label + " allies=" + allies +
                " allyShown=" + allyShown + " enemies=" + enemies +
                " enemyShown=" + enemyShown);
            _pass &= allies == 4 && enemies == 5;
            _pass &= allyShown == 0;
            _pass &= enemyShown == (settingOn ? 5 : 0);
        }

        private IEnumerator Run()
        {
            ProbeArgs5.Systems systems = new ProbeArgs5.Systems();
            yield return ProbeArgs5.WaitForSystems(systems, 30f);
            if (!systems.Ready) { Finish(false); yield break; }
            MatchMode mode = systems.Match;
            if (!mode.SetProbeSandboxRoot(_sandbox))
            { Finish(false); yield break; }
            yield return Click("menu.match");
            yield return Click("setup.start");
            float w = 0f;
            while ((mode.Match == null ||
                    mode.Match.Phase != MatchPhase.BuyPhase) && w < 120f)
            { yield return null; w += Time.unscaledDeltaTime; }
            _pass &= mode.Match != null &&
                mode.Match.Phase == MatchPhase.BuyPhase;
            
            mode.SetBuyOpen(false);

            MatchActorRuntime ally = null, enemy = null;
            for (int i = 0; i < mode.Actors.Count; i++)
            {
                MatchActorRuntime a = mode.Actors[i];
                if (a.IsHuman) continue;
                if (a.State.Team == MatchTeam.Alpha && ally == null)
                    ally = a;
                if (a.State.Team != MatchTeam.Alpha && enemy == null)
                    enemy = a;
            }
            _pass &= ally != null && enemy != null;
            if (ally == null || enemy == null)
            { Finish(false); yield break; }

            // Open attack yard (ForceFight's proven line): human at
            // the spawn line looking north, ally left, enemy right.
            mode.Look.SetView(180f, 0f);
            mode.Motor.Teleport(mode.Map.ToWorld(
                new Vector3(0f, 0.05f, -29f)));
            yield return new WaitForSecondsRealtime(0.6f);
            Stage(mode, ally, mode.Map.ToWorld(
                new Vector3(1.1f, 0f, -33.5f)), 0f);
            Stage(mode, enemy, mode.Map.ToWorld(
                new Vector3(-1.1f, 0f, -33.5f)), 0f);
            mode.RefreshOutlines();

            EnemyHighlight.SetEnabled(true);
            yield return new WaitForSecondsRealtime(0.8f);
            AssertAll(mode, true, "settingOn");
            yield return Shot("outline-on-ally-left-enemy-right.png");

            EnemyHighlight.SetEnabled(false);
            yield return new WaitForSecondsRealtime(0.8f);
            AssertAll(mode, false, "settingOff");
            yield return Shot("outline-off.png");

            // Relation re-stamp (side swap / pooled reuse path): flip
            // the staged pair's stamps, verify, then restore through
            // the real RefreshOutlines door.
            ShellOf(ally).SetRelation(OutlineRelation.Enemy);
            ShellOf(enemy).SetRelation(OutlineRelation.Ally);
            EnemyHighlight.SetEnabled(true);
            yield return new WaitForSecondsRealtime(0.3f);
            _log.AppendLine("flipped allyShown=" +
                ShellOf(ally).ShellShown + " enemyShown=" +
                ShellOf(enemy).ShellShown);
            _pass &= ShellOf(ally).ShellShown;
            _pass &= !ShellOf(enemy).ShellShown;
            mode.RefreshOutlines();
            yield return new WaitForSecondsRealtime(0.3f);
            AssertAll(mode, true, "restored");
            Finish(_pass);
        }

        private void Finish(bool pass)
        {
            _log.AppendLine("PASS=" + pass);
            File.WriteAllText(Path.Combine(_sandbox,
                "outline-capture.txt"), _log.ToString());
            Application.Quit(pass
                ? ProbeArgs5.ExitPass : ProbeArgs5.ExitFailed);
        }
    }
}
