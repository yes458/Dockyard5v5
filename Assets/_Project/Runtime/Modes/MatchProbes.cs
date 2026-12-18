using System;
using System.Collections;
using System.IO;
using FpsTraining.Match;
using FpsTraining.Loadout;
using FpsTraining.Stage5;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>Real-player probes (not batchmode rendering):
    /// -matchCapture [-matchCaptureOutput dir]
    /// -matchPerf [-matchPerfSeconds 10] [-matchPerfWarmup 2.5] [-matchPerfOutput path]
    /// -matchFast [-matchFastOutput path]
    /// Perf is labelled forced-fight 5v5; stationary bots may die, alive
    /// count is reported and no stable-144fps claim is made.</summary>
    public sealed class MatchProbes : MonoBehaviour
    {
        private MatchMode _m;
        private string _sandbox;
        private static bool Has(string f){string[] a=Environment.GetCommandLineArgs();for(int i=0;i<a.Length;i++)if(a[i]==f)return true;return false;}
        private static string Val(string f,string d){string[] a=Environment.GetCommandLineArgs();for(int i=0;i<a.Length-1;i++)if(a[i]==f)return a[i+1];return d;}
        private static float Num(string f,float d){float v;return float.TryParse(Val(f,""),out v)?v:d;}
        private void Start()
        {
            if(!Has("-matchCapture")&&!Has("-matchPerf")&&!Has("-matchFast")&&!Has("-matchClick")&&!Has("-spikeCapture")&&!Has("-spikeBot")&&!Has("-spikePerf")&&!Has("-humanEntryProbe"))return;
            // Stage 5 hard gate: every legacy probe needs -stage5Sandbox
            // outside the human root, or it does not start at all. The
            // old human-entry probe deliberately wrote a polluted
            // match.settings into the human PlayerPrefs, so it is refused
            // outright even sandboxed; -humanEntry5 is its replacement
            // (new menu, stable ids, sandbox only).
            if(Has("-humanEntryProbe")){Debug.LogError("[MatchProbe] REFUSED: -humanEntryProbe wrote the human match.settings and is retired. Use -humanEntry5 -stage5Sandbox <dir>.");Application.Quit(ProbeArgs5.ExitRefused);return;}
            if(!ProbeArgs5.TryGate("MatchProbe",out _sandbox)){Application.Quit(ProbeArgs5.ExitRefused);return;}
            _m=FindObjectOfType<MatchMode>(); if(_m==null){Debug.LogError("[MatchProbe] no MatchMode");return;}
            if(!_m.SetProbeSandboxRoot(_sandbox)){Application.Quit(ProbeArgs5.ExitRefused);return;}
            if(Has("-spikeCapture"))StartCoroutine(SpikeCapture());
            else if(Has("-spikeBot"))StartCoroutine(SpikeBot());
            else if(Has("-spikePerf"))StartCoroutine(SpikePerf());
            else if(Has("-matchCapture"))StartCoroutine(Capture());
            else if(Has("-matchPerf"))StartCoroutine(Perf());
            else if(Has("-matchClick"))StartCoroutine(Click());
            else StartCoroutine(Fast());
        }
        private static MatchSettings Settings(){return new MatchSettings{Format=MatchFormat.Short,TeamSize=5,Seed=20261216L,Side=SideChoice.Attack};}
        private IEnumerator Shot(string dir,string name)
        {
            _m.RefreshUiNow(); yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir,name));
            yield return null; yield return null;
            Debug.Log("[MatchCapture] "+name);
        }

        private IEnumerator Capture()
        {
            string dir=Val("-matchCaptureOutput",Path.Combine(_sandbox,"match-capture"));
            Directory.CreateDirectory(dir); yield return null;
            _m.OpenSetup(); yield return Shot(dir,"01-setup.png");
            _m.StartMatchWith(Settings()); _m.SetBuyOpen(true); yield return Shot(dir,"02-buy.png");
            _m.SetBuyOpen(false); _m.DebugVerb("win-alpha"); yield return Shot(dir,"06-round-result.png");
            _m.DebugVerb("end-phase"); _m.SetBuyOpen(true); _m.Ui.ShowIncome(true); yield return Shot(dir,"03-income.png");
            _m.SetBuyOpen(false); _m.DebugVerb("end-phase"); _m.DebugVerb("teleport-enemy"); yield return Shot(dir,"04-hud-live.png");
            _m.Ui.ShowScoreboard(_m.ScoreboardData()); yield return Shot(dir,"05-scoreboard.png");
            _m.Ui.HideScoreboard(); _m.Ui.ShowDebug(_m.DebugText()); yield return Shot(dir,"08-debug.png");
            _m.Ui.HideDebug(); Debug.Log("[MatchCapture] fast "+_m.FastMatch()); yield return Shot(dir,"07-match-end.png");
            File.WriteAllText(Path.Combine(dir,"capture.txt"),"real MatchMode/core actions; debug force-win/fast-match labelled\n"+_m.SaveLine+"\n");
            Application.Quit();
        }
        private IEnumerator Click()
        {
            string dir=Val("-matchClickOutput",Path.Combine(_sandbox,"match-click"));
            Directory.CreateDirectory(dir); yield return null;
            _m.StartMatchWith(Settings()); _m.SetBuyOpen(true);
            yield return null; yield return null; _m.RefreshUiNow(); yield return new WaitForEndOfFrame();
            GameObject card=GameObject.Find("Card0_0");
            Vector3 pos=card!=null?card.transform.position:Vector3.zero;
            int before=_m.Human.Credits; string gunBefore=_m.Human.Sidearm.WeaponId;
            // Client pixels, y from top, for an external OS mouse click.
            File.WriteAllText(Path.Combine(dir,"ready.txt"),((int)pos.x)+" "+((int)(Screen.height-pos.y))+" "+Screen.width+" "+Screen.height+" credits="+before+" sidearm="+gunBefore+" card="+(card!=null));
            float t=0f; while(t<25f&&_m.Human.Credits==before){yield return null;t+=Time.unscaledDeltaTime;}
            yield return Shot(dir,"click-after.png");
            File.WriteAllText(Path.Combine(dir,"click.txt"),"OS mouse click on uGUI Card0_0 (Ghost)\nbefore credits="+before+" sidearm="+gunBefore+"\nafter credits="+_m.Human.Credits+" sidearm="+_m.Human.Sidearm.WeaponId+" waited="+t.ToString("0.0")+"s\nPASS="+(_m.Human.Credits==before-500&&_m.Human.Sidearm.WeaponId=="Ghost")+"\n");
            Application.Quit();
        }
        private IEnumerator Fast()
        {
            yield return null; _m.StartMatchWith(Settings());
            System.Diagnostics.Stopwatch w=System.Diagnostics.Stopwatch.StartNew();
            string result=_m.FastMatch(); w.Stop();
            string path=Val("-matchFastOutput",Path.Combine(_sandbox,"match-fast.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path,result+"\nelapsedMs="+w.ElapsedMilliseconds+"\nhistory="+_m.HistoryPath+"\n");
            Debug.Log("[MatchFast] "+result); Application.Quit();
        }
        private IEnumerator Perf()
        {
            yield return null; _m.StartMatchWith(Settings());
            _m.DebugVerb("credits"); _m.DebugVerb("end-phase"); _m.ForceFight();
            float warm=Num("-matchPerfWarmup",2.5f),seconds=Num("-matchPerfSeconds",10f);
            yield return new WaitForSecondsRealtime(warm);
            GC.Collect(); yield return null;
            long heap=GC.GetTotalMemory(false),mono=Profiler.GetMonoUsedSizeLong();
            int coll=GC.CollectionCount(0)+GC.CollectionCount(1)+GC.CollectionCount(2);
            float[] frames=new float[1<<15];int n=0;float t=0f;
            while(t<seconds){yield return null;t+=Time.unscaledDeltaTime;if(n<frames.Length)frames[n++]=Time.unscaledDeltaTime*1000f;}
            float[] sorted=new float[n];Array.Copy(frames,sorted,n);Array.Sort(sorted);
            float total=0f;for(int i=0;i<n;i++)total+=sorted[i];
            int alive=0;for(int i=0;i<_m.Match.Players.Count;i++)if(_m.Match.Players[i].Alive)alive++;
            Func<float,float> q=delegate(float x){return n==0?0f:sorted[Mathf.Clamp(Mathf.FloorToInt(x*n),0,n-1)];};
            string json="{\n \"scenario\":\"Dockyard 5v5 forced-fight stationary bots (probe only)\",\n"+
                " \"frames\":"+n+", \"meanMs\":"+(n>0?total/n:0f).ToString("0.###")+", \"p50Ms\":"+q(.5f).ToString("0.###")+
                ", \"p99Ms\":"+q(.99f).ToString("0.###")+", \"worstMs\":"+(n>0?sorted[n-1]:0f).ToString("0.###")+
                ",\n \"aliveAtEnd\":"+alive+", \"gcCollections\":"+((GC.CollectionCount(0)+GC.CollectionCount(1)+GC.CollectionCount(2))-coll)+
                ", \"heapDelta\":"+(GC.GetTotalMemory(false)-heap)+", \"monoDelta\":"+(Profiler.GetMonoUsedSizeLong()-mono)+
                ",\n \"width\":"+Screen.width+", \"height\":"+Screen.height+", \"quality\":\""+QualitySettings.names[QualitySettings.GetQualityLevel()]+"\", \"vSync\":"+QualitySettings.vSyncCount+
                ",\n \"note\":\"release Mono: collections/heap only, no per-frame allocated bytes; not a stable fps claim\"\n}\n";
            string path=Val("-matchPerfOutput",Path.Combine(_sandbox,"match-perf.json"));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));File.WriteAllText(path,json);
            Debug.Log("[MatchPerf] "+json); Application.Quit();
        }

        // ---- stage 3 spike probes ----
        private void LookAt(Vector3 at)
        {
            Vector3 d=at-(_m.Motor.SimulationPosition+Vector3.up*1.6f);
            float yaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
            float pitch=-Mathf.Asin(Mathf.Clamp(d.normalized.y,-1f,1f))*Mathf.Rad2Deg;
            _m.Look.SetView(yaw,pitch);
        }
        private IEnumerator WaitFor(Func<bool> done,float timeout)
        {
            float t=0f; while(t<timeout&&!done()){yield return null;t+=Time.unscaledDeltaTime;}
        }
        private IEnumerator SpikeCapture()
        {
            string dir=Val("-spikeCaptureOutput",Path.Combine(_sandbox,"spike-capture"));
            Directory.CreateDirectory(dir); yield return null;
            System.Text.StringBuilder log=new System.Text.StringBuilder();
            _m.StartMatchWith(Settings()); _m.DebugVerb("end-phase");
            SpikeRuntime spike=_m.Spike; SpikeController c=spike.Controller;
            // Bot back-carry, staged in front of the human.
            c.SetCarrier(1);
            MatchActorRuntime bot=_m.ActorById(1);
            Vector3 front=_m.Motor.SimulationPosition+Quaternion.Euler(0f,_m.Look.YawDegrees,0f)*Vector3.forward*3.2f;
            bot.Root.transform.position=spike.GroundSnap(front);
            bot.Root.transform.rotation=Quaternion.Euler(0f,_m.Look.YawDegrees,0f);
            yield return new WaitForSecondsRealtime(0.4f);
            LookAt(bot.Root.transform.position+Vector3.up*1.1f);
            yield return Shot(dir,"01-bot-carry.png");
            // Drill: real plant channel through the real predicates.
            spike.StartDrill(); yield return new WaitForSecondsRealtime(0.7f);
            _m.Look.SetView(_m.Look.YawDegrees,6f);
            yield return Shot(dir,"02-first-person.png");
            spike.ProbeTick=delegate{spike.ProbeSubmitPlant();};
            yield return WaitFor(delegate{return c.ChannelTicks>280||c.IsPlanted;},8f);
            log.AppendLine("planting ticks="+c.ChannelTicks+" phase="+c.Phase);
            yield return Shot(dir,"03-planting-progress.png");
            yield return WaitFor(delegate{return c.Phase==SpikePhase.Planted;},8f);
            spike.ProbeTick=null;
            log.AppendLine("planted="+c.Phase+" site="+c.PlantedSite+" fuse="+c.TicksRemaining+" pos="+c.DevicePosition);
            _m.Motor.Teleport(spike.GroundSnap(c.DevicePosition+new Vector3(3.5f,0f,-3.5f))+Vector3.up*0.05f);
            yield return new WaitForSecondsRealtime(1.15f);
            LookAt(c.DevicePosition+Vector3.up*0.45f);
            yield return Shot(dir,"04-planted-light-minimap.png");
            _m.Ui.ShowDebug(_m.DebugText()); yield return Shot(dir,"08-debug.png"); _m.Ui.HideDebug();
            // Defence: real defuse to past checkpoint, release, bar stays.
            MatchSettings def=Settings(); def.Side=SideChoice.Defense;
            _m.StartMatchWith(def); _m.DebugVerb("end-phase");
            spike=_m.Spike; c=spike.Controller; spike.DebugPlant(0);
            _m.Motor.Teleport(spike.GroundSnap(c.DevicePosition+new Vector3(1.1f,0f,-0.6f))+Vector3.up*0.05f);
            yield return new WaitForSecondsRealtime(0.4f);
            LookAt(c.DevicePosition+Vector3.up*0.4f);
            spike.ProbeTick=delegate{spike.ProbeSubmitDefuse();};
            yield return WaitFor(delegate{return c.ChannelTicks>520;},10f);
            spike.ProbeTick=null; yield return new WaitForSecondsRealtime(0.3f);
            log.AppendLine("defuse saved="+c.DefuseSavedTicks+" checkpoint="+c.CheckpointTicks);
            LookAt(c.DevicePosition+Vector3.up*0.4f);
            yield return Shot(dir,"05-defuse-checkpoint.png");
            // Explosion effects: damage lowered for this staged shot only
            // (damage table is EditMode-tested), so the camera survives.
            spike.Config.CoreDamage=10;
            _m.Motor.Teleport(spike.GroundSnap(c.DevicePosition+new Vector3(3.5f,0f,-3.5f))+Vector3.up*0.05f);
            yield return new WaitForSecondsRealtime(0.3f);
            LookAt(c.DevicePosition+Vector3.up*0.8f);
            _m.DebugVerb("detonate");
            yield return new WaitForSecondsRealtime(0.18f);
            LookAt(c.DevicePosition+Vector3.up*1.2f);
            yield return Shot(dir,"06-explosion.png");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot(dir,"07-explosion-late.png");
            log.AppendLine("explosion staged CoreDamage=10 for camera survival; kills="+spike.ExplosionKills+" detonationMs="+spike.LastExplosionFrameMs.ToString("0.###"));
            log.AppendLine("model triangles="+SpikeArt.TriangleCount);
            File.WriteAllText(Path.Combine(dir,"capture.txt"),log.ToString());
            Application.Quit();
        }
        private IEnumerator SpikeBot()
        {
            string path=Val("-spikeBotOutput",Path.Combine(_sandbox,"spike-bot.txt"));
            yield return null;
            System.Text.StringBuilder log=new System.Text.StringBuilder();
            Time.timeScale=2f;
            _m.StartMatchWith(Settings()); _m.DebugVerb("end-phase");
            SpikeRuntime spike=_m.Spike; SpikeController c=spike.Controller;
            c.SetCarrier(1);
            for(int i=0;i<_m.Match.Players.Count;i++)_m.Match.Players[i].HasDevice=_m.Match.Players[i].PlayerId==1;
            float t0=Time.time;
            yield return WaitFor(delegate{return c.IsPlanted||_m.Match.Phase!=MatchPhase.RoundLive;},70f);
            log.AppendLine("bot carrier phase="+c.Phase+" site="+c.PlantedSite+" gameSeconds="+(Time.time-t0).ToString("0.0")+" action="+spike.Bots.LastAction+" match="+_m.Match.Phase+" carrierAlive="+_m.Match.PlayerById(1).Alive);
            if(!c.IsPlanted&&_m.Match.Phase==MatchPhase.RoundLive){spike.DebugPlant(0);log.AppendLine("carrier did not plant in window; debug plant for defender test");}
            float t1=Time.time;
            for(int k=0;k<9;k++){yield return WaitFor(delegate{return c.Phase==SpikePhase.Defused||c.Phase==SpikePhase.Exploded||_m.Match.Phase!=MatchPhase.RoundLive;},5f);
                string pos="";for(int i=0;i<_m.Actors.Count;i++){MatchActorRuntime a=_m.Actors[i];if(!a.IsHuman&&a.State.Side==MatchSide.Defense)pos+=" "+a.Id+":"+(a.State.Alive?Vector3.Distance(_m.ActorPosition(a),c.DevicePosition).ToString("0.0")+(a.TargetVisible?"V":""):"dead");}
                log.AppendLine("t="+(Time.time-t1).ToString("0")+" action="+spike.Bots.LastAction+" defDist="+pos);
                if(c.Phase==SpikePhase.Defused||c.Phase==SpikePhase.Exploded||_m.Match.Phase!=MatchPhase.RoundLive)break;}
            log.AppendLine("defender phase="+c.Phase+" defusedBy="+c.DefusedByPlayerId+" saved="+c.DefuseSavedTicks+" gameSeconds="+(Time.time-t1).ToString("0.0")+" action="+spike.Bots.LastAction+" match="+_m.Match.Phase);
            Time.timeScale=1f;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path,log.ToString()); Debug.Log("[SpikeBot] "+log);
            Application.Quit();
        }
        private IEnumerator SpikePerf()
        {
            yield return null;
            _m.StartMatchWith(Settings()); _m.DebugVerb("end-phase");
            SpikeRuntime spike=_m.Spike; spike.DebugPlant(0);
            yield return new WaitForSecondsRealtime(2.5f);
            GC.Collect(); yield return null;
            long heap=GC.GetTotalMemory(false);
            int coll=GC.CollectionCount(0)+GC.CollectionCount(1)+GC.CollectionCount(2);
            float[] frames=new float[1<<15];int n=0;float t=0f;
            while(t<10f){yield return null;t+=Time.unscaledDeltaTime;if(n<frames.Length)frames[n++]=Time.unscaledDeltaTime*1000f;}
            float[] sorted=new float[n];Array.Copy(frames,sorted,n);Array.Sort(sorted);
            float total=0f;for(int i=0;i<n;i++)total+=sorted[i];
            Func<float,float> q=delegate(float x){return n==0?0f:sorted[Mathf.Clamp(Mathf.FloorToInt(x*n),0,n-1)];};
            int alive=0;for(int i=0;i<_m.Match.Players.Count;i++)if(_m.Match.Players[i].Alive)alive++;
            // Explosion frames measured separately.
            float boomWorst=0f; _m.DebugVerb("detonate");
            for(int i=0;i<90;i++){yield return null;boomWorst=Mathf.Max(boomWorst,Time.unscaledDeltaTime*1000f);}
            string json="{\n \"scenario\":\"Dockyard 5v5 planted device, normal bots (probe)\",\n"+
                " \"frames\":"+n+", \"meanMs\":"+(n>0?total/n:0f).ToString("0.###")+", \"p50Ms\":"+q(.5f).ToString("0.###")+
                ", \"p99Ms\":"+q(.99f).ToString("0.###")+", \"worstMs\":"+(n>0?sorted[n-1]:0f).ToString("0.###")+
                ",\n \"aliveAtSampleEnd\":"+alive+", \"gcCollections\":"+((GC.CollectionCount(0)+GC.CollectionCount(1)+GC.CollectionCount(2))-coll)+
                ", \"heapDelta\":"+(GC.GetTotalMemory(false)-heap)+
                ",\n \"explosionLogicMs\":"+spike.LastExplosionFrameMs.ToString("0.###")+", \"explosionWorstFrameMs90\":"+boomWorst.ToString("0.###")+
                ", \"explosionKills\":"+spike.ExplosionKills+
                ",\n \"width\":"+Screen.width+", \"height\":"+Screen.height+", \"quality\":\""+QualitySettings.names[QualitySettings.GetQualityLevel()]+"\", \"vSync\":"+QualitySettings.vSyncCount+
                ",\n \"note\":\"no human play, bot fire not counted; not a stable fps claim\"\n}\n";
            string path=Val("-spikePerfOutput",Path.Combine(_sandbox,"spike-perf.json"));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));File.WriteAllText(path,json);
            Debug.Log("[SpikePerf] "+json); Application.Quit();
        }
    }
}
