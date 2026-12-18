using System.Collections;
using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using FpsTraining.MatchUI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace FpsTraining.Tests
{
    /// <summary>Component integration that PlayMode can judge without
    /// pretending a rendered exe: uGUI/EventSystem, focus holder,
    /// spectate ordering, drop pool mirroring, phase damage gate with
    /// bot-vs-bot identity, and JSON wrapper round-trip. Full scene,
    /// clicks and screenshots are -matchCapture on the real machine.</summary>
    public sealed class MatchRuntimeTests
    {
        private readonly List<Object> _made=new List<Object>();
        [TearDown] public void TearDown(){for(int i=0;i<_made.Count;i++)if(_made[i]!=null)Object.DestroyImmediate(_made[i]);_made.Clear();
            while(GameState.UiFocusHeld)GameState.ReleaseUiFocus();}
        private MatchStateMachine NewMatch()
        {
            MatchConfig c=ScriptableObject.CreateInstance<MatchConfig>();_made.Add(c);
            EconomyConfig e=EconomyConfig.CreateDefault();_made.Add(e);
            BuyCatalog b=BuyCatalog.CreateDefault();_made.Add(b);
            MatchStateMachine m=new MatchStateMachine(c,e,b,new MatchSettings{Seed=42,AutoBotPurchases=false});
            m.StartMatch();return m;
        }
        [UnityTest] public IEnumerator UiBuildsOneEventSystemAndPanels()
        {
            GameObject go=new GameObject("ui");_made.Add(go);
            MatchUi ui=go.AddComponent<MatchUi>();ui.Initialize(UiFont.Load(),new MatchUiCallbacks());
            yield return null;
            Assert.AreEqual(1,Object.FindObjectsOfType<EventSystem>().Length);
            ui.ShowSetup(new MatchSettings(),new MatchSetupDefaults());Assert.IsTrue(ui.SetupOpen);
            ui.HideSetup();Assert.IsFalse(ui.SetupOpen);
        }
        [Test] public void FocusHolderCounts()
        {
            Assert.IsFalse(GameState.UiFocusHeld);GameState.AcquireUiFocus();GameState.AcquireUiFocus();
            GameState.ReleaseUiFocus();Assert.IsTrue(GameState.UiFocusHeld);GameState.ReleaseUiFocus();
            Assert.IsFalse(GameState.UiFocusHeld);
        }
        [Test] public void DamageGateAndBotIdentity()
        {
            MatchStateMachine m=NewMatch();
            Assert.IsFalse(m.ApplyDamage(1,100,40,0,ItemIds.Ghost,false,Vector3.zero).Applied,"buy phase");
            m.EndPhaseNow();
            DamageOutcome o=m.ApplyDamage(1,100,40,0,ItemIds.Ghost,false,Vector3.zero);
            Assert.IsTrue(o.Applied);Assert.AreEqual(60,m.PlayerById(100).Health);
            Assert.AreEqual(40,m.PlayerById(1).DamageDealt);
            Assert.IsFalse(m.ApplyDamage(1,2,40,0,ItemIds.Ghost,false,Vector3.zero).Applied,"friendly fire off");
            m.ForceRoundWin(MatchTeam.Alpha);
            Assert.IsFalse(m.ApplyDamage(1,100,40,0,ItemIds.Ghost,false,Vector3.zero).Applied,"round end");
        }
        [Test] public void SpectateOrderAndFallback()
        {
            MatchStateMachine m=NewMatch();m.PlayerById(0).Alive=false;
            CollectionAssert.AreEqual(new[]{1,2,3,4},MatchMode.SpectateCandidatesFor(m.Players,100));
            // Stage 5: the killer / any-bot fallbacks leaked enemy
            // information and are retired; Spectate5 owns the camera.
            for(int i=1;i<5;i++)m.PlayerById(i).Alive=false;
            Assert.IsEmpty(MatchMode.SpectateCandidatesFor(m.Players,100));
            m.PlayerById(100).Alive=false;
            Assert.IsEmpty(MatchMode.SpectateCandidatesFor(m.Players,100));
        }
        [Test] public void DropPoolMirrorsLedger()
        {
            GameObject root=new GameObject("drops");_made.Add(root);
            MatchDropPool pool=new MatchDropPool(root.transform);
            List<DroppedWeapon> drops=new List<DroppedWeapon>{new DroppedWeapon{DropId=7,
                Weapon=new WeaponInstance(1,ItemIds.Ghost,5,9),Position=Vector3.one}};
            pool.Sync(drops,id=>null,null);Assert.AreEqual(1,pool.ShownCount);
            pool.Sync(new List<DroppedWeapon>(),id=>null,null);Assert.AreEqual(0,pool.ShownCount);
        }
        [Test] public void HistoryWrapperJsonRoundTrip()
        {
            MatchStateMachine m=NewMatch();m.ForceRoundWin(MatchTeam.Alpha);
            MatchMode.MatchHistoryFile h=new MatchMode.MatchHistoryFile();
            h.Matches.Add(MatchSave.Capture(m,"2026-12-16T00:00:00Z"));
            MatchMode.MatchHistoryFile back=JsonUtility.FromJson<MatchMode.MatchHistoryFile>(JsonUtility.ToJson(h));
            Assert.AreEqual(1,back.Matches.Count);Assert.AreEqual(42L,back.Matches[0].Seed);
            Assert.AreEqual(1,back.Matches[0].Rounds.Count);Assert.AreEqual(10,back.Matches[0].Players.Count);
        }
    }
}
