using System;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>First-run guide, new saves only (FirstRunLogic: no
    /// legacy PlayerPrefs/history/backups, never a probe). Language,
    /// sensitivity + DPI with cm/360, crosshair colour, an auto
    /// quality recommendation the player can override, and the keys
    /// that matter - read from the real bindings, not hardcoded
    /// (defuse is the fixed F in this build, 4 equips/plants).
    /// Finishing or skipping marks it completed and saves.</summary>
    public sealed class FirstRun5
    {
        public readonly GameObject Root;
        private readonly AppFlow5 _flow;
        private Text _cm;

        public FirstRun5(AppFlow5 flow, Transform parent)
        {
            _flow = flow;
            Root = Ui5.Screen(parent, "FirstRun5", 0.9f);
            Root.SetActive(false);
        }

        public void Show()
        {
            for (int i = Root.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(Root.transform.GetChild(i).gameObject);
            Stage5Settings s = Stage5App.Settings;
            GameSettings l = _flow.Refs.Legacy;
            Image panel = Ui5.Image("Panel", Root.transform, Ui5.Panel,
                Vector2.zero, new Vector2(1180f, 920f));
            Transform r = panel.transform;
            Ui5.KeyText(r, "firstrun.title", 40, TextAnchor.MiddleCenter,
                new Vector2(0f, 398f), new Vector2(1000f, 60f));
            Text intro = Ui5.KeyText(r, "firstrun.intro", 20,
                TextAnchor.MiddleCenter, new Vector2(0f, 330f),
                new Vector2(1000f, 64f));
            intro.color = Ui5.Muted;

            RowCursor5 c = new RowCursor5(Ui5.Scroll(r, "Rows",
                new Vector2(0f, -30f), new Vector2(1060f, 600f)), 1000f);
            Cycle(c, "settings.language",
                new[] { Localization.Get("settings.language.zh_cn"),
                        Localization.Get("settings.language.en") },
                delegate { return s.Language == Localization.English ? 1 : 0; },
                delegate(int i)
                {
                    s.Language = i == 1 ? Localization.English
                                        : Localization.Chinese;
                    Localization.SetLanguage(s.Language);
                    Stage5App.MarkDirty();
                    _flow.Rebuild(); // re-shows this guide
                });
            Slider(c, "settings.sensitivity", 0.05f, 1.5f,
                delegate { return l.Sensitivity; },
                delegate(float v) { l.SetSensitivity(v); },
                delegate(float v) { return v.ToString("0.000"); });
            Slider(c, "settings.dpi", 400f, 3200f,
                delegate { return l.Dpi; },
                delegate(float v) { l.SetDpi(Mathf.RoundToInt(v / 50f) * 50); },
                delegate(float v) { return Mathf.RoundToInt(v).ToString(); });
            float cmY = c.Next(48f);
            _cm = Ui5.RawText("Cm", c.Root, "", 20, TextAnchor.MiddleLeft,
                new Vector2(0f, cmY), new Vector2(940f, 42f));
            _cm.color = Ui5.Accent;
            RefreshCm();
            c.Note("firstrun.sensitivity");
            string[] colours = { "#33FF99", "#00E5FF", "#FFEB3B", "#FF4081" };
            Cycle(c, "settings.crosshair_color",
                new[] { Localization.Get("color.green"),
                        Localization.Get("color.cyan"),
                        Localization.Get("color.yellow"),
                        Localization.Get("color.red") },
                delegate { return Mathf.Max(0, Array.IndexOf(colours, l.Crosshair.ColourHex)); },
                delegate(int i)
                {
                    l.Crosshair.ColourHex = colours[i];
                    l.SaveCrosshair();
                });
            int recommended = FirstRunLogic.RecommendTier(
                SystemInfo.graphicsMemorySize, SystemInfo.systemMemorySize,
                SystemInfo.processorCount);
            Cycle(c, "settings.quality",
                new[] { Localization.Get("settings.quality_low"),
                        Localization.Get("settings.quality_medium"),
                        Localization.Get("settings.quality_high") },
                delegate { return l.GraphicsQuality; },
                delegate(int i)
                {
                    QualityPresets.Apply(QualityPresets.For(
                        QualityPresets.FromLegacyTier(i)), l,
                        _flow.Refs.Camera, s.DisableBlurAndPost);
                });
            float recY = c.Next(48f);
            Text rec = Ui5.RawText("Recommended", c.Root,
                Localization.Format("firstrun.quality_recommended",
                    Localization.Get(QualityPresets.NameKey(
                        QualityPresets.FromLegacyTier(recommended)))),
                19, TextAnchor.MiddleLeft, new Vector2(0f, recY),
                new Vector2(940f, 42f));
            rec.color = Ui5.Muted;
            QualityPresets.Apply(QualityPresets.For(
                QualityPresets.FromLegacyTier(recommended)), l,
                _flow.Refs.Camera, s.DisableBlurAndPost);

            string[] lines =
            {
                Localization.Format("firstrun.move",
                    KeyBindings.Display(KeyBindings.For(BindableAction.Forward)) +
                    KeyBindings.Display(KeyBindings.For(BindableAction.Left)) +
                    KeyBindings.Display(KeyBindings.For(BindableAction.Back)) +
                    KeyBindings.Display(KeyBindings.For(BindableAction.Right))),
                Localization.Format("firstrun.buy",
                    KeyBindings.Display(KeyBindings.For(BindableAction.CyclePrimary))),
                Localization.Format("firstrun.plant",
                    KeyBindings.Display(KeyBindings.For(BindableAction.SlotSpike))),
                Localization.Format("firstrun.defuse", "F"),
                Localization.Get("firstrun.training")
            };
            for (int i = 0; i < lines.Length; i++)
            {
                float y = c.Next(50f);
                Ui5.RawText("Guide", c.Root, lines[i], 20,
                    TextAnchor.MiddleLeft, new Vector2(0f, y),
                    new Vector2(940f, 46f));
            }
            c.Finish();

            Ui5.KeyButton(r, "firstrun.done", "firstrun.done",
                new Vector2(-200f, -392f), new Vector2(360f, 64f),
                delegate { Finish(); }, 24);
            Ui5.KeyButton(r, "firstrun.skip", "firstrun.skip",
                new Vector2(200f, -392f), new Vector2(360f, 64f),
                delegate { Finish(); }, 24);
            Root.SetActive(true);
        }

        private void Finish()
        {
            Stage5App.Settings.FirstRunGuideCompleted = true;
            Stage5App.MarkDirty();
            Stage5App.FlushIfDue(_flow.Refs.Legacy, true);
            _flow.CloseFirstRun();
        }

        private void RefreshCm()
        {
            if (_cm != null && _flow.Refs.Legacy != null)
                _cm.text = Localization.Format("settings.cm_per_360",
                    SensitivityMath.CmPer360(_flow.Refs.Legacy.Sensitivity,
                        _flow.Refs.Legacy.Dpi).ToString("0.0"));
        }

        private void Cycle(RowCursor5 c, string key, string[] labels,
            Func<int> get, Action<int> set)
        {
            float y = c.Next(58f);
            c.Label(key, y, 460f);
            Button b = null;
            b = Ui5.Button(c.Root, key + ".cycle",
                labels[Mathf.Clamp(get(), 0, labels.Length - 1)],
                new Vector2(260f, y), new Vector2(340f, 50f), delegate
                {
                    int next = (get() + 1) % labels.Length;
                    set(next);
                    if (b != null) Ui5.LabelOf(b).text = labels[next];
                });
        }

        private void Slider(RowCursor5 c, string key, float min, float max,
            Func<float> get, Action<float> set, Func<float, string> format)
        {
            float y = c.Next(58f);
            c.Label(key, y, 460f);
            Text value = Ui5.RawText("Value", c.Root, format(get()), 20,
                TextAnchor.MiddleLeft, new Vector2(430f, y),
                new Vector2(180f, 40f));
            Ui5.Slider(c.Root, new Vector2(120f, y), 420f, min, max, get(),
                delegate(float v)
                {
                    set(v); value.text = format(get()); RefreshCm();
                });
        }
    }
}
