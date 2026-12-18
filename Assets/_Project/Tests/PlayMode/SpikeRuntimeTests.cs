using System.Collections;
using System.Collections.Generic;
using FpsTraining.Match;
using FpsTraining.MatchUI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FpsTraining.Tests
{
    /// <summary>Component-level stage-3 checks: original model budget,
    /// channel bar/minimap UI, pooled audio, and bot-path channel timing
    /// through the same submissions (512/896 ticks, no completion API).
    /// Real NavMesh bot travel, screenshots and frame times are the
    /// -spikeCapture/-spikeBot/-spikePerf real-window probes.</summary>
    public sealed class SpikeRuntimeTests
    {
        private readonly List<Object> _made = new List<Object>();
        [TearDown] public void TearDown()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null) Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        [Test] public void ModelOneMeshOneMaterialInBudget()
        {
            GameObject go = SpikeArt.BuildDevice("probe");
            _made.Add(go);
            Assert.AreEqual(1, go.GetComponentsInChildren<Renderer>().Length);
            Assert.AreEqual(1, go.GetComponent<Renderer>().sharedMaterials.Length);
            Assert.That(SpikeArt.TriangleCount, Is.InRange(800, 2000));
            Assert.IsTrue(SpikeArt.DeviceMaterial().HasProperty("_EmissionColor"));
        }

        [UnityTest] public IEnumerator ChannelBarAndMinimapMarkerBuild()
        {
            GameObject go = new GameObject("ui");
            _made.Add(go);
            MatchUi ui = go.AddComponent<MatchUi>();
            ui.Initialize(UiFont.Load(), new MatchUiCallbacks());
            ui.ShowHud(new MatchHudData
            {
                ChannelVisible = true, ChannelFraction = 0.5f,
                ChannelLabel = "拆除中", ChannelCheckpoint = 0.5f,
                SpikeMapVisible = true, SpikeMapX = 0.3f, SpikeMapY = 0.7f,
                SpikeKillRadius = true, SpikeCoreMapRadius = 0.3f,
                SpikeOuterMapRadius = 0.42f
            });
            yield return null;
            Assert.IsNotNull(GameObject.Find("ChannelBar"));
            Assert.IsTrue(GameObject.Find("ChannelBar").activeInHierarchy);
            Assert.IsTrue(GameObject.Find("SpikeDot").activeInHierarchy);
        }

        [Test] public void BotIntentionsTakeExactTicksAndAudioPools()
        {
            SpikeConfig config = SpikeConfig.CreateDefault();
            _made.Add(config);
            SpikeController s = new SpikeController(config, 128);
            s.Reset(1); // a bot carrier, same submission path as the human
            for (int i = 0; i < 512; i++)
            {
                Assert.IsTrue(s.SubmitPlant(1, true, 1, Vector3.zero, 100000));
                s.Tick();
            }
            Assert.AreEqual(SpikePhase.Planted, s.Phase);
            for (int i = 0; i < 896; i++)
            {
                Assert.IsTrue(s.SubmitDefuse(100, true, true, 1.5f));
                s.Tick();
            }
            Assert.AreEqual(SpikePhase.Defused, s.Phase);
            GameObject root = new GameObject("audio");
            _made.Add(root);
            SpikeAudio audio = new SpikeAudio(root.transform);
            for (int i = 0; i < 30; i++) audio.Beep(Vector3.zero, 30f, i % 4);
            // Stage 5D: no private device pool; the one 40-voice bus
            // owns every source, and beeps build nothing new.
            Assert.AreEqual(0, root.GetComponentsInChildren<AudioSource>().Length);
            Assert.IsNotNull(FpsTraining.Stage5.AudioBus5.Instance);
            Assert.AreEqual(40, FpsTraining.Stage5.AudioBus5.Instance
                .GetComponentsInChildren<AudioSource>().Length);
        }
    }
}
