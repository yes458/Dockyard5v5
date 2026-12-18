using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    public sealed class LoadStep5
    {
        public readonly string LabelKey;
        public readonly Action Work;
        public LoadStep5(string labelKey, Action work)
        { LabelKey = labelKey; Work = work; }
    }

    /// <summary>Loading page with REAL subtask progress: the bar is
    /// completed steps / total steps, the label is the step about to
    /// run, and a synchronous heavy step (Dockyard build + NavMesh
    /// bake) is one step that honestly holds the bar still - the page
    /// is rendered for a frame first, no fake creep, no claimed async
    /// scene load in a one-scene game. Tips are original, from the
    /// localization table, and can be turned off in settings.</summary>
    public sealed class Loading5
    {
        private static readonly string[] TipKeys =
        {
            "tip.walk", "tip.stop_to_shoot", "tip.crosshair_placement",
            "tip.economy", "tip.armor", "tip.minimap", "tip.device",
            "tip.defuse_checkpoint", "tip.knife", "tip.recoil",
            "tip.sound", "tip.save", "tip.sidearm", "tip.halftime"
        };

        public readonly GameObject Root;
        private readonly AppFlow5 _flow;
        private readonly Text _title, _step, _percent, _tip;
        private readonly RectTransform _fill;
        private static int _tipCursor;

        public Loading5(AppFlow5 flow, Transform parent)
        {
            _flow = flow;
            Root = Ui5.Screen(parent, "Loading5", 1f);
            Transform r = Root.transform;
            _title = Ui5.RawText("Title", r, "", 44, TextAnchor.MiddleCenter,
                new Vector2(0f, 150f), new Vector2(1200f, 64f));
            _step = Ui5.RawText("Step", r, "", 22, TextAnchor.MiddleCenter,
                new Vector2(0f, 70f), new Vector2(1200f, 40f));
            _step.color = Ui5.Muted;
            Image track = Ui5.Image("Track", r,
                new Color(0.22f, 0.27f, 0.33f, 1f),
                new Vector2(0f, 10f), new Vector2(900f, 18f));
            track.raycastTarget = false;
            Image fill = Ui5.Image("Fill", track.transform, Ui5.Accent,
                Vector2.zero, Vector2.zero);
            fill.raycastTarget = false;
            _fill = fill.rectTransform;
            _fill.anchorMin = new Vector2(0f, 0f);
            _fill.anchorMax = new Vector2(0f, 1f);
            _fill.pivot = new Vector2(0f, 0.5f);
            _fill.offsetMin = Vector2.zero; _fill.offsetMax = Vector2.zero;
            _percent = Ui5.RawText("Percent", r, "", 20,
                TextAnchor.MiddleCenter, new Vector2(0f, -34f),
                new Vector2(300f, 34f));
            _tip = Ui5.RawText("Tip", r, "", 20, TextAnchor.MiddleCenter,
                new Vector2(0f, -190f), new Vector2(1100f, 70f));
            _tip.color = Ui5.Muted;
            Root.SetActive(false);
        }

        public void Hide() { Root.SetActive(false); }

        private void ShowProgress(int done, int total, string stepKey)
        {
            float f = total <= 0 ? 1f : (float)done / total;
            _fill.anchorMax = new Vector2(f, 1f);
            _percent.text = Localization.Format("loading.progress",
                Mathf.RoundToInt(f * 100f));
            _step.text = stepKey == null
                ? Localization.Get("loading.ready")
                : Localization.Get(stepKey);
        }

        public IEnumerator Run(string titleKey, List<LoadStep5> steps)
        {
            yield return Run(titleKey, steps, null);
        }

        public IEnumerator Run(string titleKey, List<LoadStep5> steps,
            Action<string> onFailure)
        {
            Root.SetActive(true);
            _title.text = Localization.Get(titleKey);
            bool tips = Stage5App.Settings == null ||
                        Stage5App.Settings.ShowLoadingTips;
            _tip.text = tips
                ? Localization.Get("loading.tip_label") + "  " +
                  Localization.Get(TipKeys[_tipCursor++ % TipKeys.Length])
                : "";
            int total = steps != null ? steps.Count : 0;
            ShowProgress(0, total, total > 0 ? steps[0].LabelKey : null);
            yield return null; // the page really renders before any work
            for (int i = 0; i < total; i++)
            {
                ShowProgress(i, total, steps[i].LabelKey);
                yield return null;
                string failure = null;
                System.Diagnostics.Stopwatch clock =
                    System.Diagnostics.Stopwatch.StartNew();
                try { if (steps[i].Work != null) steps[i].Work(); }
                catch (Exception e)
                {
                    failure = e.Message;
                    GameLog.Exception("loading", e);
                }
                clock.Stop();
                GameLog.Info("loading", steps[i].LabelKey + " " +
                    clock.ElapsedMilliseconds + " ms" +
                    (failure != null ? " FAILED" : ""));
                if (failure != null)
                {
                    Root.SetActive(false);
                    if (onFailure != null) onFailure(failure);
                    yield break;
                }
                ShowProgress(i + 1, total,
                    i + 1 < total ? steps[i + 1].LabelKey : null);
                yield return null;
            }
            Root.SetActive(false);
        }
    }
}
