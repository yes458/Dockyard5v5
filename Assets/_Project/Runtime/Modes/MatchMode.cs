using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using FpsTraining.MatchUI;
using FpsTraining.Stage5;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FpsTraining
{
    /// <summary>Stage-2 Dockyard match integration. Core state is truth;
    /// this owns bodies, input focus, ammo synchronisation and DTOs.
    /// Bots are deliberately stationary spawn-area perception/fire only:
    /// no tactical holding, rotation or pathfinding (stage 4). Device is
    /// SpikeStub/debug only (stage 3). One damage sink for human and bots.</summary>
    [DefaultExecutionOrder(-10)]
    public sealed class MatchMode : MonoBehaviour, IActorDamageSink
    {
        [SerializeField] private ModeManager _modes;
        [SerializeField] private DockyardEntry _dockyard;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private FirstPersonCamera _look;
        [SerializeField] private WeaponController _weapons;
        [SerializeField] private InputSampler _input;
        [SerializeField] private EffectsPool _effects;
        [SerializeField] private PlayerHealth _playerHealth;
        [SerializeField] private MatchConfig _config;
        [SerializeField] private EconomyConfig _economy;
        [SerializeField] private BuyCatalog _catalog;
        [SerializeField] private SpikeConfig _spikeConfig;
        private SpikeRuntime _spike;
        private readonly TacticalAiRuntime _ai = new TacticalAiRuntime();
        private bool _manualDrive,_suppressPresentation;

        private MatchUi _ui; private MatchHud5 _hud5; private MapInstance _map;
        private MatchStateMachine _match; private MatchSettings _settings;
        private readonly List<MatchActorRuntime> _actors = new List<MatchActorRuntime>();
        private readonly List<MatchActorRuntime> _botPool = new List<MatchActorRuntime>();
        private Transform _root; private MatchDropPool _drops;
        private bool _active,_starting,_focusHeld,_forceFight,_saved,_subscribed;
        private int _killerId=-1;
        private string _banner="",_subBanner="",_saveLine="";
        private string _giftStatus="";
        private float _bannerUntil,_nextUi;
        private InventoryConfig _inventoryConfig=new InventoryConfig();
        private float _nextAutoPickupAt;
        private readonly Dictionary<long,float> _selfDroppedAt=new Dictionary<long,float>();
        private int _countdownSecond=-1; // stage 5D presentation
        private readonly List<FeedItem> _feed = new List<FeedItem>();
        private Camera _viewmodelCamera;
        private sealed class FeedItem{public MatchFeedLine Line;public float Until;}
        [Serializable] public sealed class MatchHistoryFile{public int SchemaVersion=1;public List<MatchSaveData> Matches=new List<MatchSaveData>();}

        public bool IsActive{get{return _active;}}
        public MatchStateMachine Match{get{return _match;}}
        public MatchUi Ui{get{EnsureUi();return _ui;}}
        public List<MatchActorRuntime> Actors{get{return _actors;}}
        public PlayerState Human{get{return _match!=null?_match.PlayerById(0):null;}}
        /// <summary>Stage-5B owner, wired by AppFlow5.Configure.
        /// Spectate5 inside it is the ONLY spectate authority; the
        /// stage-2 camera/candidates/line below are retired.</summary>
        public MatchPresentation5 Presentation5{get;set;}
        public int SpectateId{get{return Presentation5!=null&&Presentation5.Spectate!=null?Presentation5.Spectate.CurrentTargetId:-1;}}
        public string SaveLine{get{return _saveLine;}}
        // Stage-5 probe sandbox (2026-12-17): set once, before any
        // match starts, only through SetProbeSandboxRoot, which refuses
        // the human root. While set, match history lives under the
        // sandbox and match.settings/match.preset are never written to
        // PlayerPrefs, so a probe with a human roster (smoke, fight
        // perf) cannot touch a human save. Production never sets it.
        private string _probeSandboxRoot="";
        public string ProbeSandboxRoot{get{return _probeSandboxRoot;}}
        public bool SetProbeSandboxRoot(string root)
        {
            if(!Stage5.SaveStore.IsIsolatedFromHuman(root)){Debug.LogError("[Match] probe sandbox refused: '"+root+"' is empty, the human save root, or inside it");return false;}
            _probeSandboxRoot=Path.GetFullPath(root);Directory.CreateDirectory(_probeSandboxRoot);return true;
        }
        public string HistoryPath{get{return Path.Combine(string.IsNullOrEmpty(_probeSandboxRoot)?Application.persistentDataPath:_probeSandboxRoot,"match-history.json");}}
        public int HumanActorId{get{return _active?0:-1;}}
        public MatchTeam HumanTeam{get{return MatchTeam.Alpha;}}
        public bool FriendlyFireEnabled{get{return _settings!=null&&_settings.FriendlyFire;}}
        public long CurrentTick{get{return _match!=null?_match.CurrentTick:0;}}
        public SpikeRuntime Spike{get{EnsureSpike();return _spike;}}
        public MapInstance Map{get{return _map;}}
        public PlayerMotor Motor{get{return _motor;}}
        public FirstPersonCamera Look{get{return _look;}}
        public WeaponController Weapons{get{return _weapons;}}
        public InputSampler Input{get{return _input;}}
        public bool PanelsOpen{get{return _ui!=null&&(_ui.BuyOpen||_ui.DebugOpen||_ui.SetupOpen||_ui.EndOpen);}}
        public Vector3 ActorPosition(MatchActorRuntime a){return PositionOf(a);}
        public float ActorYaw(MatchActorRuntime a){return YawOf(a);}
        public TacticalAiRuntime Ai{get{return _ai;}}
        public BotConfig BotConfiguration{get{return _modes!=null?_modes.BotConfiguration:null;}}
        public EffectsPool PresentationEffects{get{return _suppressPresentation?null:_effects;}}
        public bool ManualDrive{get{return _manualDrive;}set{_manualDrive=value;}}
        public bool SuppressPresentation{get{return _suppressPresentation;}set{_suppressPresentation=value;}}
        public bool TacticalEnabled{get{return _ai.Enabled&&_settings!=null&&_settings.TacticalAI;}}
        public void ShowBanner(string a,string b){Banner(a,b);}
        /// <summary>b19: settings saved inventory options - reload
        /// them here (weapon auto-pickup) and in SpikeRuntime
        /// (device auto-pickup, plant/defuse input) so a toggle
        /// applies immediately, mid-match included.</summary>
        public void RefreshInventoryConfig()
        {
            _inventoryConfig=InventorySettings.Load();
            if(_spike!=null)_spike.RefreshInventoryConfig();
        }
        /// <summary>Stage-5 HUD, built with the match UI. Read-only
        /// exposure so the integrator can hand it shared settings.</summary>
        public MatchHud5 Hud5{get{return _hud5;}}
        /// <summary>One applied hit, whole (stage 5): the only damage
        /// door is ApplyActorDamage, so directional feedback, damage
        /// numbers and the death recap all listen here instead of
        /// polling health. Presentation only; AI never subscribes.</summary>
        public event Action<ActorDamageRequest,ActorDamageResult> DamageApplied;
        private void EnsureSpike(){if(_spike!=null)return;_spike=gameObject.GetComponent<SpikeRuntime>();if(_spike==null)_spike=gameObject.AddComponent<SpikeRuntime>();_spike.Bind(this,_spikeConfig);}

        public void Configure(ModeManager modes,DockyardEntry dockyard,PlayerMotor motor,
            FirstPersonCamera look,WeaponController weapons,InputSampler input,EffectsPool effects,
            PlayerHealth health,MatchConfig config,EconomyConfig economy,BuyCatalog catalog,SpikeConfig spikeConfig=null)
        {_modes=modes;_dockyard=dockyard;_motor=motor;_look=look;_weapons=weapons;_input=input;
         _effects=effects;_playerHealth=health;_config=config;_economy=economy;_catalog=catalog;_spikeConfig=spikeConfig;}

        private void Awake(){Subscribe();}
        private void Subscribe(){if(_subscribed||_modes==null)return;_modes.SessionSetupCompleted+=OnSessionSetup;_subscribed=true;}
        private void OnDestroy(){if(_subscribed&&_modes!=null)_modes.SessionSetupCompleted-=OnSessionSetup;}
        private void OnSessionSetup(){if(_active&&!_starting&&_modes.IsMatchSession&&_settings!=null)StartMatchWith(_settings);}

        private void EnsureUi()
        {
            if(_ui!=null)return;
            GameObject go=new GameObject("Match UI"); _ui=go.AddComponent<MatchUi>();
            _ui.Initialize(UiFont.Load(),new MatchUiCallbacks{
                StartMatch=delegate(MatchSettings s){StartMatchWith(s);},CloseSetup=delegate{_ui.HideSetup();UpdateFocus();},
                SavePreset=delegate(MatchSettings s){if(string.IsNullOrEmpty(_probeSandboxRoot)){PlayerPrefs.SetString("match.preset",s.ToJson());PlayerPrefs.Save();}},
                BuyOrRefund=BuyOrRefund,BuyForTeammate=BuyForTeammate,RequestWeapon=RequestWeaponForSelf,
                CloseBuy=delegate{SetBuyOpen(false);},
                Debug=DebugVerb,RestartMatch=delegate{if(_settings!=null)StartMatchWith(_settings);},
                ExitToMenu=ExitToMenu});
            // Stage 5A: the old fallback "Dockyard/DockyardMinimap" was
            // dead (that image is under Maps/, not Resources); the base
            // image is the one real path, shared by old panels and 5A.
            Texture2D tex=Resources.Load<Texture2D>(Minimap5.BaseResource);
            if(tex!=null)_ui.SetMinimap(tex); else Debug.LogWarning("[Match] minimap texture not found in Resources; markers still work.");
            GameObject hudGo=new GameObject("Match HUD 5"); _hud5=hudGo.AddComponent<MatchHud5>(); _hud5.Bind(this,Stage5App.Settings);
        }
        private MatchConfig Cfg{get{return _config!=null?_config:ScriptableObject.CreateInstance<MatchConfig>();}}
        public void OpenSetup()
        {
            EnsureUi(); Subscribe();
            MatchSettings s=MatchSettings.FromJson(PlayerPrefs.GetString("match.settings","")).AsHumanMatch();
            MatchConfig c=Cfg; EconomyConfig e=_economy!=null?_economy:EconomyConfig.CreateDefault();
            MatchHistoryFile h=LoadHistory(false); string last="";
            if(h.Matches.Count>0){MatchSaveData m=h.Matches[h.Matches.Count-1];last="上一场 "+m.ScoreAlpha+" : "+m.ScoreBravo+"  seed "+m.Seed+"  ("+h.Matches.Count+" 场存档)";}
            string preset=PlayerPrefs.GetString("match.preset","");
            _ui.ShowSetup(s,new MatchSetupDefaults{BuySeconds=c.BuyPhaseSeconds,FirstBuySeconds=c.FirstRoundBuyPhaseSeconds,
                RoundSeconds=c.RoundSeconds,StartingCredits=e.StartingCredits,StandardRoundsToWin=c.RoundsToWin,
                StandardRoundsPerHalf=c.RoundsPerHalf,ShortRoundsToWin=c.ShortRoundsToWin,ShortRoundsPerHalf=c.ShortRoundsPerHalf,
                LastMatchLine=last,SavedPreset=string.IsNullOrEmpty(preset)?null:MatchSettings.FromJson(preset).AsHumanMatch()});
            UpdateFocus();
        }

        public void StartSpikeDrill()
        {
            MatchSettings s=MatchSettings.FromJson(PlayerPrefs.GetString("match.settings","")).AsHumanMatch();
            s.Side=SideChoice.Attack;
            if(StartMatchWith(s)&&_spike!=null){_ai.CombatOnly=true;_spike.StartDrill();}
        }
        public bool StartMatchWith(MatchSettings settings)
        {
            EnsureUi(); Subscribe();
            if(_modes==null||_dockyard==null||_weapons==null){Debug.LogError("[Match] not configured");return false;}
            if(_weapons.AllWeapons==null||_weapons.AllWeapons.Length<7||_weapons.WeaponById(ItemIds.StartingPistol)==null)
            {Debug.LogError("[Match] seven weapons not wired; rerun SetupProject");return false;}
            if(_config==null||_economy==null||_catalog==null)Debug.LogWarning("[Match] config asset missing, using core defaults; rerun SetupProject");
            _settings=(settings??new MatchSettings()).Normalize();
            // Batch/probes must never overwrite the person's setup:
            // bot-only never writes, and a sandboxed probe run does not
            // write PlayerPrefs even with a human roster.
            if(!_settings.BotOnlyMatch&&string.IsNullOrEmpty(_probeSandboxRoot)&&!ProbeArgs5.AnyProbeRun()){PlayerPrefs.SetString("match.settings",_settings.ToJson());PlayerPrefs.Save();}
            _starting=true;
            try{
                if(!_active||!_modes.IsMatchSession){
                    if(_modes.Phase==ModePhase.Playing||_modes.Phase==ModePhase.Paused)_modes.BackToMenu();
                    if(!_modes.StartMatchSession())return false;
                }
                _map=_dockyard.EnterForMatch(); if(_map==null)return false;
                if(!_suppressPresentation){AudioBus5 _bus=AudioBus5.Ensure();_bus.RegisterCallouts(_map.Callouts,_map.Root);_bus.SetPortAmbience(true);} // stage 5D bed+reverb, never in batch
                CleanupActors(false);
                EnsureSpike(); RefreshInventoryConfig();
                int tps=_config!=null?_config.TicksPerSecond:128;
                _match=new MatchStateMachine(_config,_economy,_catalog,_settings,null,_spike.CreateController(tps));
                int humans=0;for(int i=0;i<_match.Players.Count;i++)if(_match.Players[i].IsHuman)humans++;
                if(humans!=(_settings.BotOnlyMatch?0:1)){Debug.LogError("[MatchEntry] roster human count "+humans+" botOnly="+_settings.BotOnlyMatch);return false;}
                _weapons.InventoryDriven=true; // SpikeRuntime/InventoryController owns slot selection
                _active=true;_saved=false;_forceFight=false;_feed.Clear();_saveLine="";
                BuildActors();
                _ai.Bind(this);_ai.Enabled=_settings.TacticalAI;_ai.CombatOnly=false;_ai.OnMatchStart();
                _weapons.DamageSink=this;
                _match.PhaseChanged+=OnPhaseChanged; _match.PlayerDied+=OnPlayerDied;
                _match.WeaponRequested+=OnWeaponRequested;
                _match.WeaponRequestExpired+=OnWeaponRequestExpired;
                _match.GiftDelivered+=OnGiftDelivered;
                _ui.HideAll();
                _match.StartMatch(); // BuyPhase handler spawns everyone
                RefreshUiNow();
                int allyBots=0,enemyBots=0;for(int i=0;i<_actors.Count;i++)if(!_actors[i].IsHuman){if(_actors[i].State.Team==MatchTeam.Alpha)allyBots++;else enemyBots++;}
                Debug.Log("[MatchEntry] botOnly="+_settings.BotOnlyMatch+" humans="+humans+" allyBots="+allyBots+" enemyBots="+enemyBots+" phase="+_match.Phase+" player="+_motor.SimulationPosition+" spawn="+(humans>0?ActorById(0).Spawn.ToString():"none"));
                return true;
            } finally{_starting=false;}
        }

        private void BuildActors()
        {
            if(_root==null){_root=new GameObject("Match Actors").transform;_drops=new MatchDropPool(_root);}
            _actors.Clear(); int botIndex=0;
            for(int i=0;i<_match.Players.Count;i++)
            {
                PlayerState p=_match.Players[i]; MatchActorRuntime a;
                if(p.IsHuman){a=new MatchActorRuntime{State=p,Root=_motor.gameObject};
                    MatchActorTag tag=_motor.gameObject.GetComponent<MatchActorTag>();if(tag==null)tag=_motor.gameObject.AddComponent<MatchActorTag>();tag.Bind(p);}
                else{
                    if(botIndex>=_botPool.Count){
                        TargetHealth h;Transform muzzle;
                        GameObject root=ArenaFactory.BuildBot(_root,_modes.Materials,out h,out muzzle,
                            _motor.Config!=null?_motor.Config.StandingHeight:HumanoidHitboxes.DefaultActorHeight);
                        h.KeepVisibleWhenDead=true;
                        _botPool.Add(new MatchActorRuntime{Root=root,Health=h,Muzzle=muzzle,Mount=root.GetComponentInChildren<BotWeaponMount>(true)});
                    }
                    a=_botPool[botIndex++];a.State=p;a.Root.SetActive(true);a.EquippedInstance=-1;a.EquippedId="";
                    MatchActorTag tag=a.Root.GetComponent<MatchActorTag>();if(tag==null)tag=a.Root.AddComponent<MatchActorTag>();tag.Bind(p);
                    int diff=p.Team==MatchTeam.Alpha?_match.Settings.AllyDifficultyIndex:_match.Settings.EnemyDifficultyIndex;
                    if(diff==5){int[] real={0,1,2,3,6,7};diff=real[(int)(Math.Abs(_match.Settings.Seed+p.PlayerId*7919L)%6L)];}
                    BotDifficultyPreset preset=_modes.Bots!=null?_modes.Bots.PresetFor((BotDifficultyChoice)Mathf.Clamp(diff,0,7)):null;
                    a.Skill=BotSkill.From(preset);a.SkillReady=true;
                }
                _actors.Add(a);
            }
            for(int i=botIndex;i<_botPool.Count;i++)_botPool[i].Root.SetActive(false);
            RefreshOutlines();
        }
        /// <summary>b24: stamp every bot's outline relation from the
        /// LOCAL player's team (Alpha in bot-only probes). Enemies get
        /// the red rim (setting permitting); teammates never show a
        /// shell. Called at build and every round setup, so pooled-bot
        /// reuse, side swaps and spectating (still the local team)
        /// always read correctly. Shells are ordinary occluded
        /// geometry - no through-wall information.</summary>
        public void RefreshOutlines()
        {
            MatchTeam local=MatchTeam.Alpha;
            if(_match!=null)for(int i=0;i<_match.Players.Count;i++)
                if(_match.Players[i].IsHuman){local=_match.Players[i].Team;break;}
            for(int i=0;i<_actors.Count;i++)
            {
                MatchActorRuntime a=_actors[i];
                if(a==null||a.IsHuman||a.Root==null)continue;
                EnemyHighlight[] hs=a.Root.GetComponentsInChildren<EnemyHighlight>(true);
                for(int j=0;j<hs.Length;j++)hs[j].SetRelation(
                    OutlineLogic.RelationFor((int)a.State.Team,(int)local));
            }
        }
        public MatchActorRuntime ActorById(int id){for(int i=0;i<_actors.Count;i++)if(_actors[i].Id==id)return _actors[i];return null;}
        private Vector3 PositionOf(MatchActorRuntime a){return a.IsHuman?_motor.SimulationPosition:a.Root.transform.position;}
        private float YawOf(MatchActorRuntime a){return a.IsHuman?_look.YawDegrees:a.Root.transform.eulerAngles.y;}

        private void OnPhaseChanged(MatchPhase before,MatchPhase after)
        {
            if(!_active)return;
            if(after==MatchPhase.BuyPhase)SetupRound();
            else if(after==MatchPhase.RoundLive){_ui.HideBuy();_ui.HideRoundResult();_map.SetBarriersEnabled(false);
                SyncHumanFromInstances(false);for(int i=0;i<_actors.Count;i++)if(!_actors[i].IsHuman)SyncBotEquipment(_actors[i],true);
                _ai.OnLive();if(!_suppressPresentation)AudioBus5.RoundCue(0);Banner("回合 "+_match.RoundNumber,_match.IsPistolRound?"手枪局":"屏障已开");}
            else if(after==MatchPhase.RoundEnd){_ai.OnRoundEnded(_match.LastRound);_map.SetBarriersEnabled(false);ShowRoundResult();if(!_suppressPresentation&&_match.LastRound!=null)AudioBus5.RoundCue(_match.LastRound.WinnerTeam==0?1:2);Banner("回合结束","结算阶段不造成伤害");}
            else if(after==MatchPhase.Halftime){Banner("半场","换边重置");}
            else if(after==MatchPhase.MatchEnd){_map.SetBarriersEnabled(false);if(!_suppressPresentation){SaveOnce();ShowMatchEnd();}}
            UpdateFocus(); RefreshUiNow();
        }
        private void Banner(string a,string b){_banner=a;_subBanner=b;_bannerUntil=Time.unscaledTime+2.5f;
            if(_hud5!=null)_hud5.ShowBanner(a,b);}

        private void SetupRound()
        {
            _killerId=-1;_forceFight=false;_giftStatus="";
            _ui.HideRoundResult();_ui.HideMatchEnd();
            RestoreCamera(); _map.SetBarriersEnabled(true);
            if(_effects!=null)_effects.ClearFieldEffects();
            for(int i=0;i<_actors.Count;i++)
            {
                MatchActorRuntime a=_actors[i];PlayerState p=a.State;
                SpawnPoint sp=null;TeamId team=p.Side==MatchSide.Attack?TeamId.Attack:TeamId.Defense;
                for(int j=0;j<_map.Spawns.Count;j++)if(_map.Spawns[j].Team==team&&_map.Spawns[j].Index==p.RosterIndex)sp=_map.Spawns[j];
                a.Spawn=sp!=null?sp.transform.position:_map.ToWorld(Vector3.zero);
                a.SpawnYaw=sp!=null?sp.YawDegrees:0f;p.LastKnownPosition=a.Spawn;a.TargetVisible=false;
                if(p.IsHuman){_motor.Teleport(a.Spawn+Vector3.up*0.05f);_look.SetView(a.SpawnYaw,0f);}
                else{a.Root.SetActive(true);a.Root.transform.position=a.Spawn;a.Root.transform.rotation=Quaternion.Euler(0f,a.SpawnYaw,0f);
                    a.EquippedInstance=-1;SyncBotEquipment(a,true);}
                Mirror(a,false,HitZone.Body,BulletSource.Direct);
            }
            RefreshOutlines();
            SyncHumanFromInstances(true); SyncDrops(); if(_spike!=null)_spike.OnRoundSetup(); _ai.OnRoundSetup();
            string buyKey=KeyBindings.Display(KeyBindings.For(BindableAction.CyclePrimary));
            Banner(_match.IsOvertime?"加时 "+_match.OvertimeRound:"回合 "+_match.RoundNumber,
                _match.Spike!=null&&_match.Spike.CarrierPlayerId==0
                    ? Localization.Format("objective.carry_buy",buyKey)
                    : "购买阶段 · "+buyKey+" 打开商店");
        }
        private void Mirror(MatchActorRuntime a,bool hit,HitZone zone,BulletSource src)
        {
            if(a==null)return;PlayerState p=a.State;
            if(p.IsHuman)_playerHealth.MirrorExternalState(p.Health,p.ArmorValue,p.Alive,hit,src);
            else if(a.Health!=null){a.Health.MirrorExternalState(p.Health,p.ArmorValue,p.Alive,hit,zone);
                // Visible corpse: simple tilt, unverified until screenshots.
                a.Root.transform.rotation=Quaternion.Euler(p.Alive?0f:78f,a.Root.transform.eulerAngles.y,0f);}
        }

        // ---- ammo truth sync ----
        public void SyncHumanToInstances()
        {
            PlayerState p=Human;if(p==null||!p.IsHuman||!_weapons.MatchLoadoutActive)return;
            WriteInstance(p.Primary);WriteInstance(p.Sidearm);
        }
        private void WriteInstance(WeaponInstance w){if(w==null)return;int i=_weapons.IndexOfWeaponId(w.WeaponId);if(i>=0){w.Magazine=_weapons.AmmoAt(i);w.Reserve=_weapons.ReserveAt(i);}}
        private void ReadInstance(WeaponInstance w){if(w==null)return;int i=_weapons.IndexOfWeaponId(w.WeaponId);if(i>=0)_weapons.SetWeaponAmmo(i,w.Magazine,w.Reserve);}
        public void SyncHumanFromInstances(bool ready)
        {
            PlayerState p=Human;if(p==null||!p.IsHuman)return;
            ReadInstance(p.Primary);ReadInstance(p.Sidearm);
            _weapons.SetMatchLoadout(p.Primary!=null?p.Primary.WeaponId:null,
                p.Sidearm!=null?p.Sidearm.WeaponId:null,true);
            if(ready)_weapons.EquipSlotReady(p.Primary!=null?0:p.Sidearm!=null?1:2);
        }
        private static WeaponInstance DesiredBotWeapon(PlayerState p)
        {
            if(p.Primary!=null&&p.Primary.TotalRounds>0)return p.Primary;
            if(p.Sidearm!=null&&p.Sidearm.TotalRounds>0)return p.Sidearm;
            return p.Melee;
        }
        private void SyncBotToInstance(MatchActorRuntime a)
        {
            if(a==null||a.EquippedInstance<0)return;
            WeaponInstance w=a.State.Primary;
            if(w==null||w.InstanceId!=a.EquippedInstance)w=a.State.Sidearm;
            if(w!=null&&w.InstanceId==a.EquippedInstance&&w.WeaponId!=ItemIds.Knife)
            {w.Magazine=a.Combat.Ammo;w.Reserve=a.Combat.Reserve;}
        }
        private void SyncBotEquipment(MatchActorRuntime a,bool force)
        {
            if(a==null||a.IsHuman)return;
            if(!force)SyncBotToInstance(a);
            WeaponInstance w=DesiredBotWeapon(a.State);if(w==null)return;
            if(!force&&w.InstanceId==a.EquippedInstance)return;
            WeaponData data=_weapons.WeaponById(w.WeaponId);if(data==null)return;
            if(a.Combat.Weapon==null||force)
                a.Combat.Reset(_modes.BotConfiguration,a.Skill,data,(int)((_match.Settings.Seed+_match.RoundNumber*100003L)&0x7fffffff),a.Id,a.SpawnYaw,0f,false);
            else a.Combat.Equip(data);
            a.Combat.SetFiniteAmmo(w.Magazine,w.Reserve);
            a.EquippedInstance=w.InstanceId;a.EquippedId=w.WeaponId;
            if(a.Mount!=null)a.Mount.SetWeapon(data);
        }
        private void SyncAllToInstances(){SyncHumanToInstances();for(int i=0;i<_actors.Count;i++)if(!_actors[i].IsHuman)SyncBotToInstance(_actors[i]);}
        private void SyncDrops(){if(_drops!=null&&_match!=null)_drops.Sync(_match.Loadout.ActiveDrops(),id=>_weapons.WeaponById(id),
            _botPool.Count>0?_botPool[0].Mount:null);}

        // ---- damage ----
        public ActorDamageResult ApplyActorDamage(ActorDamageRequest r)
        {
            ActorDamageResult result=new ActorDamageResult{Handled=_active};
            if(!_active||_match==null)return result;
            PlayerState victim=_match.PlayerById(r.VictimId); if(victim==null)return result;
            MatchActorRuntime a=ActorById(r.VictimId);
            SyncAllToInstances(); if(a!=null)victim.LastKnownPosition=PositionOf(a);
            int hp,armor; DamageCalculator.SplitArmor(Math.Max(0,r.RawDamage),victim.ArmorValue,out hp,out armor);
            DamageOutcome o=_match.ApplyDamage(r.AttackerId,r.VictimId,hp,armor,r.WeaponId,r.Headshot,victim.LastKnownPosition,r.Source.ThroughWall);
            result.Applied=o.Applied;result.Killed=o.Died;result.HealthDamage=o.HealthDamage;result.ArmorDamage=o.ArmorDamage;
            result.RemainingHealth=victim.Health;result.RemainingArmor=victim.ArmorValue;
            if(o.Applied){Mirror(a,true,r.Zone,r.Source);if(o.Died)SyncDrops();else _ai.OnDamage(r);if(DamageApplied!=null)DamageApplied(r,result);}
            return result;
        }
        private void OnPlayerDied(KillFeedEntry k)
        {
            PlayerState killer=_match.PlayerById(k.KillerId),victim=_match.PlayerById(k.VictimId);
            string text=k.WeaponId=="Spike"?"爆能器  [爆炸]  "+(victim!=null?victim.DisplayName:"?"):(killer!=null?killer.DisplayName:"世界")+ "  ["+DisplayWeapon(k.WeaponId)+(k.Headshot?" 爆头":"")+(k.ThroughWall?" 穿墙":"")+"]  "+(victim!=null?victim.DisplayName:"?");
            _feed.Insert(0,new FeedItem{Line=new MatchFeedLine{Text=text,InvolvesHuman=k.KillerId==0||k.VictimId==0,HumanDied=k.VictimId==0},Until=Time.unscaledTime+5f});
            MatchActorRuntime a=ActorById(k.VictimId);Mirror(a,false,HitZone.Body,BulletSource.Direct);SyncDrops();
            _ai.OnDeath(k);
            if(k.VictimId==0&&Human!=null&&Human.IsHuman){_killerId=k.KillerId;_weapons.ExitAim();if(_spike!=null)_spike.NotifyHumanDeath();} // Spectate5 picks the target
            UpdateFocus();
        }
        private string DisplayWeapon(string id){return string.IsNullOrEmpty(id)?"—":FpsTraining.Stage5.DisplayNames.WeaponName(id);}

        private void FixedUpdate(){if(!_manualDrive)SimTick();}
        /// <summary>One 128 Hz simulation tick, callable by the headless
        /// batch loop with no Unity frame, UI or Time dependency in the
        /// gameplay path. Tactical AI moves/channels before the match
        /// tick (channel submissions land same-tick) and fights after.</summary>
        public void SimTick()
        {
            if(!_active||_match==null||_modes.Phase!=ModePhase.Playing)return;
            SyncAllToInstances();
            for(int i=0;i<_actors.Count;i++){_actors[i].State.LastKnownPosition=PositionOf(_actors[i]);
                if(_actors[i].IsHuman){_actors[i].Crouching=_motor.IsCrouching;
                    _actors[i].HeightScale=HumanoidHitboxes.ActorScale(_motor.CapsuleHeight);}}
            if(_spike!=null)_spike.BeforeTick();
            if(TacticalEnabled)_ai.BeforeMatchTick();
            _match.Tick();
            if(!_active)return;
            if(_spike!=null)_spike.AfterTick();
            for(int i=0;i<_actors.Count;i++)
                if(!_actors[i].IsHuman)SyncBotEquipment(_actors[i],false);
            if(TacticalEnabled)_ai.AfterMatchTick();
            SyncAllToInstances();
        }

        private void Update()
        {
            if(_manualDrive)return;
            Subscribe();
            if(_active&&(_modes==null||!_modes.IsMatchSession||_modes.Phase==ModePhase.Menu||_modes.Phase==ModePhase.Results)){CleanupMatch();return;}
            if(_ui!=null&&_ui.SetupOpen&&_input!=null&&_input.PausePressedThisFrame){_input.ConsumePausePress();_ui.HideSetup();UpdateFocus();return;}
            if(!_active||_match==null)return;
            if(_modes.Phase==ModePhase.Paused){_ui.HideHud();_ui.HideBuy();_ui.HideDebug();_ui.HideScoreboard();_nextUi=0f;return;}
            if(_input.PausePressedThisFrame&&(_ui.BuyOpen||_ui.DebugOpen)){_input.ConsumePausePress();_ui.HideBuy();_ui.HideDebug();UpdateFocus();}
            else{
                if(_input.MatchBuyPressedThisFrame){_input.TryConsumeCyclePrimary();if(_match.Phase==MatchPhase.BuyPhase&&Human.Alive)SetBuyOpen(!_ui.BuyOpen);}
                // Stage 5 review: F8 was missed when F9 was gated - DebugText carries carrier/device position/channel, so Release must not open it. Probes call ShowDebug directly and are unaffected.
                if(Debug.isDebugBuild&&_input.MatchDebugPressedThisFrame){if(_ui.DebugOpen)_ui.HideDebug();else _ui.ShowDebug(DebugText());UpdateFocus();}
                if(_ui.BuyOpen&&!string.IsNullOrEmpty(_input.MatchShortcutThisFrame))
                    for(int i=0;i<_match.Catalog.Entries.Count;i++)if(_match.Catalog.Entries[i].Shortcut==_input.MatchShortcutThisFrame)BuyOrRefund(_match.Catalog.Entries[i].ItemId);
                // F picks up and (hold) defuses: defuse wins the shared key.
                if(_input.MatchInteractPressedThisFrame&&Human.Alive&&!_ui.BuyOpen&&
                   (_spike==null||!_spike.DefusePriorityActive()))
                    {if(_spike==null||!_spike.TryManualPickup())TryPickupNearest();}
                // G (rebindable DropWeapon) is read directly here because
                // InputSampler is movement/input territory; every gate
                // that could make it fire in a panel, pause, death or
                // bot-only run is checked before the key is honoured.
                if(Keyboard.current!=null&&Human!=null&&Human.Alive&&
                   !_match.Settings.BotOnlyMatch&&!_ui.BuyOpen&&!_ui.DebugOpen&&
                   Cursor.lockState==CursorLockMode.Locked&&
                   (_match.Phase==MatchPhase.BuyPhase||_match.Phase==MatchPhase.RoundLive)&&
                   Keyboard.current[KeyBindings.For(BindableAction.DropWeapon)].wasPressedThisFrame)
                    TryDropCurrentWeapon();
                // Spectate input is Spectate5's alone (stage 5).
            }
            TryAutoPickupWeapon();
            // 5A scoreboard owns Tab; the old board is only reachable
            // when the stage-5 HUD is absent (probes may still show it
            // explicitly, so it is not force-hidden here).
            if(_hud5==null){if(_input.ScoreboardHeld&&!_ui.BuyOpen&&!_ui.DebugOpen)_ui.ShowScoreboard(ScoreboardData());else _ui.HideScoreboard();}
            // Stage 5D countdown ticks: buy phase last 3 s, live round
            // last 5 s, never over the device's own beeps once planted.
            if(!_suppressPresentation&&_effects!=null){
                int sec=Mathf.CeilToInt(_match.ClockSecondsRemaining);
                bool tick=(_match.Phase==MatchPhase.BuyPhase&&sec<=3)||
                    (_match.Phase==MatchPhase.RoundLive&&sec<=5&&!_match.Spike.IsPlanted);
                if(tick&&sec>0&&sec!=_countdownSecond){_countdownSecond=sec;_effects.PlayCountdown(sec==1);}
                else if(!tick)_countdownSecond=-1;
            }
            if(Time.unscaledTime>=_nextUi){_nextUi=Time.unscaledTime+0.1f;RefreshUiNow();}
        }
        public void SetBuyOpen(bool open){EnsureUi();if(open&&_match!=null&&_match.Phase==MatchPhase.BuyPhase){_ui.ShowBuy(BuyData());_ui.ShowIncome(_match.LastIncome.Count>0);}else _ui.HideBuy();UpdateFocus();}
        public bool InBuyZone()
        {
            if(_map==null||Human==null)return false;TeamId t=Human.Side==MatchSide.Attack?TeamId.Attack:TeamId.Defense;
            Vector3 local=_map.ToLocal(_motor.SimulationPosition);
            for(int i=0;i<_map.BuyZones.Count;i++)if(_map.BuyZones[i].Team==t&&_map.BuyZones[i].ContainsLocal(local))return true;
            return false;
        }
        public void BuyOrRefund(string itemId)
        {
            if(_match==null)return;SyncAllToInstances();Human.LastKnownPosition=_motor.SimulationPosition;
            BuyOffer offer=_match.OfferFor(0,itemId);LoadoutTransaction tx;
            if(offer.Status==BuyStatus.Refundable)tx=_match.TryRefund(0,itemId);
            else tx=_match.TryBuy(0,itemId,InBuyZone());
            if(tx.Success){SyncHumanFromInstances(false);BuyCatalog.Entry e=_match.Catalog.Find(itemId);
                if(e!=null&&!e.IsArmor){int slot=e.Slot==EquipmentSlot.Primary?0:1;_weapons.EquipLoadoutSlot(slot);if(_spike!=null)_spike.NotifyExternalEquip(slot);}SyncDrops();Mirror(ActorById(0),false,HitZone.Body,BulletSource.Direct);}
            if(!_suppressPresentation)AudioBus5.UiBuy(tx.Success); // stage 5D buy/refuse
            if(_ui.BuyOpen)_ui.ShowBuy(BuyData());RefreshUiNow();
        }
        /// <summary>b19: clicking a requesting team-mate's card buys
        /// the requested item with the human's credits; clicking
        /// again refunds that exact gift (which reopens the bot's
        /// request). Match layer re-judges team/alive/phase/zone, so
        /// a stale card cannot fund an opponent or a corpse.</summary>
        public void BuyForTeammate(string itemId,int recipientId)
        {
            if(_match==null||Human==null)return;
            SyncAllToInstances();Human.LastKnownPosition=_motor.SimulationPosition;
            PlayerState recipient=_match.PlayerById(recipientId);
            bool refund=_match.HasRefundableGift(0,recipientId,itemId);
            LoadoutTransaction tx=refund
                ? _match.TryRefundFor(0,recipientId,itemId)
                : _match.TryBuyFor(0,recipientId,itemId,InBuyZone());
            string mate=recipient!=null?recipient.DisplayName:"—";
            string item=DisplayNames.ItemName(itemId);
            _giftStatus=tx.Success
                ? Localization.Format(refund?"buy.gift_refunded":"buy.gift_done",mate,item)
                : Localization.Get("buy.gift_refused");
            if(tx.Success){
                MatchActorRuntime a=ActorById(recipientId);
                if(a!=null&&!a.IsHuman)SyncBotEquipment(a,false);
                SyncDrops();Mirror(a,false,HitZone.Body,BulletSource.Direct);
            }
            if(!_suppressPresentation)AudioBus5.UiBuy(tx.Success);
            if(_ui.BuyOpen)_ui.ShowBuy(BuyData());RefreshUiNow();
        }
        /// <summary>b19: shop right-click (Shift or not) always asks
        /// a team-mate to buy itemId for the human. The match layer
        /// prices it, reserves a bot payer with real surplus and
        /// fulfils after its seeded delay; fulfilment surfaces
        /// through the GiftDelivered announcement.</summary>
        public void RequestWeaponForSelf(string itemId)
        {
            if(_match==null||Human==null)return;
            WeaponRequest r=_match.RequestWeapon(0,itemId);
            _giftStatus=r!=null
                ? Localization.Format("buy.request_marker",
                    DisplayNames.ItemName(itemId),r.Price)
                    +(r.ReservedByPayerId>=0
                        ? " · "+Localization.Get("buy.request_reserved"):"")
                : Localization.Get("buy.gift_refused");
            if(!_suppressPresentation)AudioBus5.UiBuy(r!=null);
            if(_ui.BuyOpen)_ui.ShowBuy(BuyData());RefreshUiNow();
        }
        private void OnWeaponRequested(WeaponRequest r)
        {
            if(r==null||r.RequesterId==0||_match==null)return;
            PlayerState p=_match.PlayerById(r.RequesterId);
            if(p==null||p.Team!=MatchTeam.Alpha)return;
            if(r.State==WeaponRequestState.AwaitHumanPayer){
                // Poor bot asking the human: name + click-to-buy on
                // the card, and a banner so it is seen even with the
                // shop closed.
                _giftStatus=p.DisplayName+" "+Localization.Format(
                    "buy.request_click_help",
                    DisplayNames.ItemName(r.ItemId));
                Banner(_giftStatus,"");
            }else
                _giftStatus=Localization.Format("buy.request_marker",
                    DisplayNames.ItemName(r.ItemId),r.Price);
            if(_ui!=null&&_ui.BuyOpen)_ui.ShowBuy(BuyData());
        }
        /// <summary>b19: every gift landing is announced from the
        /// event, never polled. Enemy (Bravo) gifts stay silent -
        /// the human has no business knowing. Bot-to-bot Alpha gifts
        /// get their own line so the economy is visible.</summary>
        private void OnGiftDelivered(int payerId,int recipientId,string itemId)
        {
            if(_match==null)return;
            PlayerState payer=_match.PlayerById(payerId);
            PlayerState recipient=_match.PlayerById(recipientId);
            if(payer==null||recipient==null||payer.Team!=MatchTeam.Alpha)
                return;
            string item=DisplayNames.ItemName(itemId);
            if(recipientId==0){
                _giftStatus=Localization.Format("buy.gift_received",
                    payer.DisplayName,item);
                SyncHumanFromInstances(false);
            }else if(payerId==0){
                _giftStatus=Localization.Format("buy.gift_done",
                    recipient.DisplayName,item);
            }else{
                _giftStatus=Localization.Format("buy.gift_teammate",
                    payer.DisplayName,recipient.DisplayName,item);
            }
            Banner(_giftStatus,"");
            MatchActorRuntime a=ActorById(recipientId);
            if(a!=null&&!a.IsHuman)SyncBotEquipment(a,false);
            if(_ui!=null&&_ui.BuyOpen)_ui.ShowBuy(BuyData());
        }
        private void OnWeaponRequestExpired(WeaponRequest r)
        {
            if(r==null||r.RequesterId!=0)return;
            _giftStatus=Localization.Get("buy.request_expired");
            Banner(_giftStatus,"");
        }
        /// <summary>G: drop the item in hand - gun or device alike
        /// (patch v2 item 4; H still drops a carried device with a
        /// gun out). The knife refuses; the starting pistol may be
        /// dropped for a team-mate unless the inventory option says
        /// no, and is only reissued next round if the slot is still
        /// empty. The inventory decides and draws the best remaining
        /// weapon; the match layer owns the world drop.</summary>
        public bool TryDropCurrentWeapon()
        {
            if(_match==null||Human==null||!Human.Alive||
               (_match.Phase!=MatchPhase.BuyPhase&&_match.Phase!=MatchPhase.RoundLive))
                return false;
            if(_spike!=null&&_spike.HumanEquipped){
                if(!_spike.TryDropSpikeItem()){
                    Banner(Localization.Get("hud.weapon_drop_refused"),"");return false;}
                Banner(Localization.Format("hud.weapon_dropped",
                    "爆能器"),"");
                RefreshUiNow();return true;}
            int slot=_spike!=null?(int)_spike.Inventory.Current:_weapons.Slot;
            if(slot!=0&&slot!=1){
                Banner(Localization.Get("hud.weapon_drop_refused"),"");return false;}
            EquipmentSlot equip=slot==0?EquipmentSlot.Primary:EquipmentSlot.Sidearm;
            WeaponInstance held=Human.WeaponIn(equip);
            if(held==null||held.WeaponId==ItemIds.Knife){
                Banner(Localization.Get("hud.weapon_drop_refused"),"");return false;}
            SyncAllToInstances();Human.LastKnownPosition=_motor.SimulationPosition;
            if(_spike!=null){
                InventoryResult dropResult=_spike.Inventory.OnDrop(
                    (InventorySlot)slot,Time.time,
                    held.WeaponId==ItemIds.StartingPistol);
                if(!dropResult.Accepted){
                    Banner(Localization.Get("hud.weapon_drop_refused"),"");return false;}
                _spike.ApplyInventoryResult(dropResult);
            }
            Vector3 at=_motor.SimulationPosition+
                Quaternion.Euler(0f,_look.YawDegrees,0f)*Vector3.forward*0.9f;
            if(_spike!=null)at=_spike.GroundSnap(at);
            DroppedWeapon drop=_match.TryDropWeapon(0,equip,at);
            if(drop==null){
                Banner(Localization.Get("hud.weapon_drop_refused"),"");
                SyncHumanFromInstances(false);return false;
            }
            _selfDroppedAt[drop.DropId]=Time.time;
            SyncHumanFromInstances(false);SyncDrops();
            Banner(Localization.Format("hud.weapon_dropped",
                DisplayNames.WeaponName(drop.Weapon.WeaponId)),"");
            RefreshUiNow();return true;
        }
        /// <summary>Bot fetch of an own-team dropped weapon, called by
        /// the tactical layer on arrival. Distance and pickup rules are
        /// re-judged here; ammo truth syncs before the swap.</summary>
        public bool BotPickupDrop(int botId,long dropId)
        {
            if(_match==null)return false;
            MatchActorRuntime a=ActorById(botId);
            if(a==null||a.IsHuman||!a.State.Alive)return false;
            DroppedWeapon drop=null;
            List<DroppedWeapon> drops=_match.Loadout.ActiveDrops();
            for(int i=0;i<drops.Count;i++)if(drops[i].DropId==dropId)drop=drops[i];
            PlayerState origin=drop!=null?_match.PlayerById(drop.OriginPlayerId):null;
            if(drop==null||origin==null||origin.Team!=a.State.Team||
               Vector3.Distance(PositionOf(a),drop.Position)>2.2f)
                return false;
            SyncAllToInstances();a.State.LastKnownPosition=PositionOf(a);
            LoadoutTransaction tx=_match.TryPickup(botId,dropId);
            if(!tx.Success)return false;
            SyncBotEquipment(a,false);SyncDrops();RefreshUiNow();return true;
        }
        public DroppedWeapon NearestDrop(float maxDistance)
        {
            DroppedWeapon best=null;float d=maxDistance;List<DroppedWeapon> drops=_match.Loadout.ActiveDrops();
            for(int i=0;i<drops.Count;i++){float x=Vector3.Distance(_motor.SimulationPosition,drops[i].Position);if(x<d){d=x;best=drops[i];}}
            return best;
        }
        public bool TryPickupNearest()
        {
            DroppedWeapon drop=NearestDrop(2.2f);if(drop==null)return false; // F remains ladder's
            return TryPickupDrop(drop,true,true);
        }
        private bool TryPickupDrop(DroppedWeapon drop,bool manual,bool equip)
        {
            SyncAllToInstances();Human.LastKnownPosition=_motor.SimulationPosition;
            EquipmentSlot slot=drop.Slot;LoadoutTransaction tx=_match.TryPickup(0,drop.DropId);
            if(!tx.Success)return false;
            if(manual)_input.TryConsumeInteract();
            _selfDroppedAt.Remove(drop.DropId);
            SyncHumanFromInstances(false);
            int weaponSlot=slot==EquipmentSlot.Primary?0:1;
            if(equip)_weapons.EquipLoadoutSlot(weaponSlot);
            if(_spike!=null)_spike.NotifyWeaponPickup(weaponSlot,equip);
            SyncDrops();RefreshUiNow();return true;
        }
        /// <summary>b19 weapon auto-pickup: throttled scan of world
        /// drops, empty slot only, self-drop grace honoured (manual
        /// F ignores it). Gates: alive human, buy/live phase, not
        /// bot-only, no panel open, not in a plant/defuse channel.
        /// Draws the gun only when the knife was in hand.</summary>
        private void TryAutoPickupWeapon()
        {
            if(_match==null||Human==null||!Human.Alive||
               _match.Settings.BotOnlyMatch||PanelsOpen||
               (_match.Phase!=MatchPhase.BuyPhase&&
                _match.Phase!=MatchPhase.RoundLive))
                return;
            if(_spike!=null&&_spike.Inventory.Channel!=InventoryChannel.None)
                return;
            if(Time.time<_nextAutoPickupAt)return;
            _nextAutoPickupAt=Time.time+
                _inventoryConfig.AutoPickupIntervalSeconds;
            if(!_inventoryConfig.AutoPickup)return;
            List<DroppedWeapon> drops=_match.Loadout.ActiveDrops();
            DroppedWeapon best=null;float bestDistance=float.MaxValue;
            for(int i=0;i<drops.Count;i++){
                DroppedWeapon drop=drops[i];
                float droppedAt;
                if(!_selfDroppedAt.TryGetValue(drop.DropId,out droppedAt))
                    droppedAt=-1f;
                float distance=Vector3.Distance(
                    _motor.SimulationPosition,drop.Position);
                if(!AutoPickupLogic.ShouldAutoPickupWeapon(true,
                        Human.WeaponIn(drop.Slot)==null,distance,
                        _inventoryConfig.AutoPickupRadiusMetres,
                        droppedAt,Time.time,
                        _inventoryConfig.AutoPickupSelfDropGraceSeconds))
                    continue;
                if(distance<bestDistance){bestDistance=distance;best=drop;}
            }
            if(best==null)return;
            bool knifeInHand=_spike!=null
                ? _spike.Inventory.Current==InventorySlot.Knife
                : _weapons.Slot==2;
            TryPickupDrop(best,false,knifeInHand);
        }

        // ---- spectate: RETIRED in stage 5 ----
        // Spectate5 (MatchPresentation5) is authoritative: living
        // team-mates only, sphere-cast third person, first person on V,
        // whole-team-dead fixed anchor with no enemy panel. The stage-2
        // fallbacks (alive killer, then any bot including dead enemies),
        // the wall-clipping LateUpdate camera, CycleSpectate and the HUD
        // SpectateLine are gone. SpectateCandidatesFor survives only as
        // a fairness-clean query for old probes/tests: living Alpha
        // team-mates, nothing else, killerId deliberately ignored.
        public List<int> SpectateCandidates(){return SpectateCandidatesFor(_match.Players,_killerId);}
        public static List<int> SpectateCandidatesFor(List<PlayerState> players,int killerId)
        {
            List<int> ids=new List<int>();
            if(players!=null)for(int i=0;i<players.Count;i++)if(!players[i].IsHuman&&players[i].Team==MatchTeam.Alpha&&players[i].Alive)ids.Add(players[i].PlayerId);
            return ids;
        }
        private void RestoreCamera()
        {
            if(_look!=null&&_look.Camera!=null){_look.Camera.transform.localPosition=Vector3.zero;_look.Camera.transform.localRotation=Quaternion.identity;}
            if(_viewmodelCamera!=null)_viewmodelCamera.enabled=true;
        }

        private void UpdateFocus()
        {
            EnsureUi();
            bool panel=_ui.SetupOpen||_ui.BuyOpen||_ui.DebugOpen||_ui.EndOpen;
            if(panel&&!_focusHeld){GameState.AcquireUiFocus();_focusHeld=true;}
            if(!panel&&_focusHeld){GameState.ReleaseUiFocus();_focusHeld=false;}
            if(!_active)return;
            bool dead=Human!=null&&!Human.Alive;
            GameState.ControlsLocked=panel||dead||_match.Phase==MatchPhase.Halftime||_match.Phase==MatchPhase.MatchEnd;
            // Patch v2 item 4: fire and selection are separate locks.
            // The device in hand disables fire only; copying that into
            // selection ate 1/2/3/wheel and stranded the player on
            // slot 4. This is the single writer of both flags.
            bool canAct=!panel&&!dead&&_match.Phase!=MatchPhase.Halftime&&_match.Phase!=MatchPhase.MatchEnd;
            _weapons.SelectionInputEnabled=canAct;
            _weapons.FireInputEnabled=canAct&&!(_spike!=null&&_spike.HumanEquipped);
            if(_modes.Phase==ModePhase.Playing){
                Cursor.lockState=panel?CursorLockMode.None:CursorLockMode.Locked;Cursor.visible=panel;}
        }
        /// <summary>SpikeRuntime slot changes recompute fire/selection
        /// focus through the single writer above.</summary>
        public void RefreshInputFocus(){UpdateFocus();}
        public void ExitToMenu(){CleanupMatch();if(_modes!=null)_modes.BackToMenu();}
        private void CleanupActors(bool hide){for(int i=0;i<_botPool.Count;i++)_botPool[i].Root.SetActive(false);if(_drops!=null)_drops.Clear();_actors.Clear();}
        public void CleanupMatch()
        {
            if(AudioBus5.Instance!=null)AudioBus5.Instance.SetPortAmbience(false);
            _active=false;if(_weapons!=null){if(_weapons.DamageSink==(IActorDamageSink)this)_weapons.DamageSink=null;_weapons.ClearMatchLoadout();}
            if(_spike!=null)_spike.Cleanup();CleanupActors(true);RestoreCamera();if(_ui!=null)_ui.HideAll();
            if(_focusHeld){GameState.ReleaseUiFocus();_focusHeld=false;}
            GameState.ControlsLocked=false;if(_dockyard!=null&&_dockyard.IsMatchVisit)_dockyard.LeaveMatch();
            _match=null;
        }

        // ---- DTOs ----
        public void RefreshUiNow()
        {
            if(!_active||_match==null)return;
            if(_modes.Phase==ModePhase.Paused){_ui.HideHud();_ui.HideBuy();_ui.HideDebug();_ui.HideScoreboard();_nextUi=0f;return;}EnsureUi();
            // 5A HUD reads scalars with change detection; the old
            // 10 Hz string DTO is not built while it is up.
            if(_hud5!=null){_ui.HideHud();_hud5.RefreshNow();}else _ui.ShowHud(HudData());
            // Gift announcements come from GiftDelivered (b19); the
            // old purchase-record polling is gone.
            if(_ui.BuyOpen)_ui.ShowBuy(BuyData());
            if(_ui.DebugOpen)_ui.ShowDebug(DebugText());
        }
        private string Clock(){int s=Mathf.CeilToInt(Math.Max(0f,_match.ClockSecondsRemaining));return (s/60)+":"+(s%60).ToString("00");}
        private string PhaseName(){switch(_match.Phase){case MatchPhase.BuyPhase:return "购买";case MatchPhase.RoundLive:return _match.Spike.IsPlanted?"装置已安装":"进行中";
            case MatchPhase.RoundEnd:return "结算";case MatchPhase.Halftime:return "半场";case MatchPhase.MatchEnd:return "结束";default:return "准备";}}
        public MatchHudData HudData()
        {
            PlayerState p=Human;MatchHudData d=new MatchHudData();
            d.ScoreAlpha=_match.Score(MatchTeam.Alpha);d.ScoreBravo=_match.Score(MatchTeam.Bravo);d.Clock=Clock();
            d.PhaseLine=(_match.IsOvertime?"加时 "+_match.OvertimeRound:"第 "+_match.Half+" 半场 · 回合 "+_match.RoundNumber)+" · "+PhaseName()+" · "+(p.Side==MatchSide.Attack?"进攻":"防守");
            d.TeamSize=_match.Settings.TeamSize;
            for(int i=0;i<_match.Players.Count;i++)if(_match.Players[i].Alive){if(_match.Players[i].Team==MatchTeam.Alpha)d.AliveAlpha++;else d.AliveBravo++;}
            d.Health=p.Health;d.Armor=p.ArmorValue;d.ArmorName=p.Armor==ArmorKind.Heavy?"重甲":p.Armor==ArmorKind.Light?"轻甲":"无甲";d.Credits=p.Credits;
            d.WeaponName=_weapons.Current!=null?DisplayWeapon(_weapons.Current.WeaponId):"—";
            d.AmmoLine=_weapons.Current!=null&&_weapons.Current.WeaponId==ItemIds.Knife?"—":_weapons.Ammo+" / "+_weapons.Reserve;
            d.LoadoutLine="主 "+(p.Primary!=null?DisplayWeapon(p.Primary.WeaponId):"—")+" · 副 "+(p.Sidearm!=null?DisplayWeapon(p.Sidearm.WeaponId):"—")+" · 刀";
            ISpikeState s=_match.Spike;
            d.DeviceLine=s.IsPlanted?"装置（占位）"+(s.PlantedSite==0?"A":"B")+" 点 · "+Mathf.CeilToInt(s.TicksRemaining/(float)_match.TicksPerSecond)+"s"
                :s.DeviceDropped?"装置（占位）已掉落":s.CarrierPlayerId>=0?"装置（占位）携带者 "+NameOf(s.CarrierPlayerId):"";
            if(Time.unscaledTime<_bannerUntil){d.Banner=_banner;d.SubBanner=_subBanner;}
            DroppedWeapon drop=p.Alive?NearestDrop(2.2f):null;
            d.Prompt=drop!=null?"F 拾取 "+DisplayWeapon(drop.Weapon.WeaponId)+" ("+drop.Weapon.Magazine+"/"+drop.Weapon.Reserve+")"
                :_match.Phase==MatchPhase.BuyPhase&&p.Alive?KeyBindings.Display(KeyBindings.For(BindableAction.CyclePrimary))+" 商店 · 试枪会耗弹、不会造成伤害":"";
            // No SpectateLine: Spectate5 draws its own panel (stage 5).
            Vector3 at=p.Alive?_motor.SimulationPosition:(ActorById(SpectateId)!=null?PositionOf(ActorById(SpectateId)):_motor.SimulationPosition);
            Vector2 n=_map.WorldToMapNormalized(at);d.MinimapX=Mathf.Clamp01(n.x);d.MinimapY=Mathf.Clamp01(n.y);
            d.ClockUrgent=_match.ClockSecondsRemaining<=10f&&_match.Phase==MatchPhase.RoundLive;
            for(int i=_feed.Count-1;i>=0;i--)if(Time.unscaledTime>_feed[i].Until)_feed.RemoveAt(i);
            for(int i=0;i<Math.Min(6,_feed.Count);i++)d.Feed.Add(_feed[i].Line);
            if(_spike!=null)_spike.FillHud(d);
            return d;
        }
        private string NameOf(int id){PlayerState p=_match!=null?_match.PlayerById(id):null;return p!=null?p.DisplayName:"—";}
        public string IncomeText()
        {
            IncomeBreakdown b=null;for(int i=0;i<_match.LastIncome.Count;i++)if(_match.LastIncome[i].PlayerId==0)b=_match.LastIncome[i];
            if(b==null)return "暂无上一回合收益";
            return "基础（"+b.BaseKind+"） +"+b.Base+"\n击杀 +"+b.KillCredits+"\n安装 +"+b.PlantCredits+"\n拆除 +"+b.DefuseCredits+
                "\n毛收益 "+b.Gross+" · 上限截断 "+b.TruncatedByCap+"\n实到账 "+b.Credited+"（"+b.CreditsBefore+" → "+b.CreditsAfter+"）"+
                "\n连败 "+b.LossStreakBefore+" → "+b.LossStreakAfter+(b.SwallowedByReset?"\n重置吞掉，未发放":"")+(b.NotAppliedMatchEnd?"\n比赛结束，未发放":"");
        }
        public MatchBuyData BuyData()
        {
            MatchBuyData d=new MatchBuyData{Credits=Human.Credits,UnlimitedCredits=_match.Settings.UnlimitedCredits,
                InBuyZone=InBuyZone(),ClockLine=Clock()+" · 回合 "+_match.RoundNumber,IncomeText=IncomeText()};
            MinNextCredits m=_match.MinNextFor(0);
            d.MinNextLine="下回合：败且阵亡公式 "+m.Amount+" · 真实保底（含存活1000） "+m.AbsoluteFloor+(m.Situation==NextRoundSituation.HalfStart?" · 下回合半场首回合":m.Situation==NextRoundSituation.Overtime?" · 下回合加时":"")+(m.IsFormulaOnly?"（可能结束，仅公式）":"");
            List<string> team=new List<string>();
            for(int i=0;i<_match.Players.Count;i++){PlayerState p=_match.Players[i];if(p.Team==MatchTeam.Alpha)team.Add(p.DisplayName+" "+p.Credits+" "+DisplayWeapon(p.BestWeaponId));}
            string strat=_match.LastBuyPlans.Count>0?_match.LastBuyPlans[0].Strategy.ToString():"";
            d.TeamLine="我方策略 "+strat+" · "+string.Join(" | ",team.ToArray());
            d.GiftHint=Localization.Get("buy.for_teammate_hint");
            d.GiftSelectLabel=Localization.Get("buy.select_teammate");
            List<RequestMarker> markers=_match.RequestMarkersFor(MatchTeam.Alpha);
            for(int i=0;i<_match.Players.Count;i++){PlayerState p=_match.Players[i];
                if(p.IsHuman||p.Team!=MatchTeam.Alpha)continue;
                string status=Localization.Get(p.Primary==null
                        ?"buy.teammate_needs_rifle":"buy.teammate_has_rifle");
                bool hasRequest=false;string requestItem="";
                for(int mk=0;mk<markers.Count;mk++)if(markers[mk].PlayerId==p.PlayerId){
                    if(markers[mk].AwaitsHumanPayer){
                        hasRequest=true;requestItem=markers[mk].ItemId;
                        status=Localization.Format(
                            "buy.request_click_help",
                            DisplayNames.ItemName(markers[mk].ItemId));
                    }else
                        status=Localization.Format("buy.request_marker",
                            DisplayNames.ItemName(markers[mk].ItemId),markers[mk].Price)
                            +(markers[mk].Reserved
                                ?" · "+Localization.Get("buy.request_reserved"):"");}
                string refundItem="";
                if(!hasRequest){
                    string[] rifles={ItemIds.Vandal,ItemIds.Phantom};
                    for(int ri=0;ri<rifles.Length;ri++)
                        if(_match.HasRefundableGift(0,p.PlayerId,rifles[ri])){
                            refundItem=rifles[ri];
                            status=Localization.Format(
                                "buy.gift_click_refund",
                                DisplayNames.ItemName(refundItem));
                            break;}}
                d.Teammates.Add(new BuyTeammateData{PlayerId=p.PlayerId,
                    DisplayName=p.DisplayName,Credits=p.Credits,
                    WeaponName=DisplayNames.WeaponName(p.BestWeaponId),
                    NeedsPrimary=p.Primary==null,
                    HasHumanRequest=hasRequest,RequestItemId=requestItem,
                    RefundableItemId=refundItem,
                    StatusLine=status});}
            for(int mk=0;mk<markers.Count;mk++)if(markers[mk].PlayerId==0)
                d.TeamLine+=" · "+Localization.Format("buy.request_marker",
                    DisplayNames.ItemName(markers[mk].ItemId),markers[mk].Price)
                    +(markers[mk].Reserved
                        ?" · "+Localization.Get("buy.request_reserved"):"");
            d.Note=!string.IsNullOrEmpty(_giftStatus)?_giftStatus
                :d.InBuyZone?"点击已购物品退款 · 数字键快捷购买":"不在购买区：可以看，不能买";
            BuyCategory[] cats={BuyCategory.Sidearm,BuyCategory.Rifle,BuyCategory.Sniper,BuyCategory.Armor};
            for(int c=0;c<cats.Length;c++){List<BuyCatalog.Entry> es=_match.Catalog.ShopEntries(cats[c]);
                for(int i=0;i<es.Count;i++){BuyCatalog.Entry e=es[i];BuyOffer o=_match.OfferFor(0,e.ItemId);
                    d.Items.Add(new BuyItemData{ItemId=e.ItemId,DisplayName=FpsTraining.Stage5.DisplayNames.ItemName(e.ItemId),Category=e.Category,
                        Price=o.Status==BuyStatus.Refundable?o.RefundAmount:o.Price,Status=o.Status,Shortcut=e.Shortcut,
                        Detail=e.IsArmor?e.ArmorValue+" 甲 · 吸收66%":e.MagazineSize+" / "+e.ReserveAmmo,
                        StatusLine=o.Status==BuyStatus.Refundable?"点击退款":o.Status==BuyStatus.Purchasable?"可购买":o.Status==BuyStatus.InsufficientCredits?"点数不足":o.Status==BuyStatus.Equipped?"已装备":"当前不可买",
                        Clickable=(o.Status==BuyStatus.Purchasable&&d.InBuyZone)||o.Status==BuyStatus.Refundable});}}
            return d;
        }
        public MatchScoreboardData ScoreboardData()
        {
            MatchScoreboardData d=new MatchScoreboardData{Title="Dockyard  "+_match.Score(MatchTeam.Alpha)+" : "+_match.Score(MatchTeam.Bravo)+"  · 回合 "+_match.RoundNumber};
            d.Rows.AddRange(_match.ScoreboardFor(MatchTeam.Alpha));
            // Legacy scoreboard fallback must not leak internal ids
            // (screenshot: Phantom/Vandal/StartingPistol raw).
            for(int i=0;i<d.Rows.Count;i++)if(!string.IsNullOrEmpty(d.Rows[i].WeaponId))d.Rows[i].WeaponId=FpsTraining.Stage5.DisplayNames.WeaponName(d.Rows[i].WeaponId);
            List<string> h=new List<string>();for(int i=0;i<_match.History.Count;i++){RoundRecord r=_match.History[i];h.Add(r.RoundNumber+":"+(r.WinnerTeam==0?"我":"敌")+"/"+ReasonName(r.Reason));}
            d.HistoryText=string.Join("  ",h.ToArray());return d;
        }
        private void ShowRoundResult()
        {
            RoundRecord r=_match.LastRound;if(r==null)return;
            _ui.ShowRoundResult(new MatchResultData{Title=r.WinnerTeam==0?"我方赢下回合":"对方赢下回合",
                Subtitle="回合 "+r.RoundNumber+" · "+ReasonName(r.Reason)+" · "+r.ScoreAlphaAfter+" : "+r.ScoreBravoAfter,
                Lines="MVP "+NameOf(r.MvpPlayerId)+"\n你："+Human.RoundKills+" 杀 · "+Human.RoundDamage+" 伤害",
                IncomeText=IncomeText(),HumanWon=r.WinnerTeam==0});
        }
        private void ShowMatchEnd()
        {
            List<string> lines=new List<string>();
            for(int i=0;i<_match.Players.Count;i++){PlayerState p=_match.Players[i];
                lines.Add((p.Team==MatchTeam.Alpha?"[我方] ":"[对方] ")+p.DisplayName+"  "+p.Kills+"/"+p.Deaths+"/"+p.Assists+"  ADR "+_match.Adr(p).ToString("0.0")+"  首杀 "+p.FirstKills);}
            PlayerState mvp=MatchStats.MatchMvp(_match.Players);
            _ui.ShowMatchEnd(new MatchResultData{Title=_match.IsDraw?"平局":_match.WinnerTeam==0?"胜利":"失败",
                Subtitle=_match.Score(MatchTeam.Alpha)+" : "+_match.Score(MatchTeam.Bravo)+" · MVP "+(mvp!=null?mvp.DisplayName:"—")+" · seed "+_match.Settings.Seed,
                Lines=string.Join("\n",lines.ToArray()),IncomeText=_saveLine,HumanWon=_match.WinnerTeam==0});
        }
        private static string ReasonName(MatchRoundEndReason r){switch(r){case MatchRoundEndReason.Detonation:return "爆炸";case MatchRoundEndReason.Defused:return "拆除";case MatchRoundEndReason.DefendersEliminated:return "守方全灭";case MatchRoundEndReason.AttackersEliminated:return "攻方全灭";case MatchRoundEndReason.TimeExpired:return "超时";default:return "调试强制";}}
        public string DebugText()
        {
            if(_match==null)return "";
            return "F8 调试（爆能器真实机制）\n"+_match.Phase+" 回合"+_match.RoundNumber+" "+_match.Score(MatchTeam.Alpha)+":"+_match.Score(MatchTeam.Bravo)+
                " 时钟"+Clock()+" tick"+_match.CurrentTick+"\n连败 "+_match.LossStreak(MatchTeam.Alpha)+"/"+_match.LossStreak(MatchTeam.Bravo)+
                " 存活攻/防 "+_match.AliveCount(MatchSide.Attack)+"/"+_match.AliveCount(MatchSide.Defense)+
                "\n"+(_spike!=null?_spike.DebugText():"")+
                "\n你的点数 "+Human.Credits+" seed "+_match.Settings.Seed;
        }

        // ---- debug / probes ----
        public void DebugVerb(string verb)
        {
            if(_match==null)return;SyncAllToInstances();
            switch(verb){
                case "plant-a":if(_spike!=null)_spike.DebugPlant(0);else _match.DebugPlant(0,0);break;case "plant-b":if(_spike!=null)_spike.DebugPlant(1);else _match.DebugPlant(1,0);break;
                case "defuse":_match.DebugDefuse(0);_match.Adjudicate();break;
                case "detonate":_match.DebugDetonate();_match.Adjudicate();break;
                case "carrier-died":_match.DebugCarrierDied();break;
                case "win-alpha":_match.ForceRoundWin(MatchTeam.Alpha);break;
                case "win-bravo":_match.ForceRoundWin(MatchTeam.Bravo);break;
                case "credits":_match.AddCredits(0,3000);break;
                case "halftime":_match.SkipToHalftime();break;case "overtime":_match.SkipToOvertime();break;
                case "end-phase":_match.EndPhaseNow();break;case "fast-match":FastMatch();break;
                case "teleport-enemy":TeleportEnemy();break;case "force-fight":ForceFight();break;
                case "kill-self":if(_match.Phase==MatchPhase.RoundLive)_match.ReportDeath(0,-1,"",_motor.SimulationPosition);break;
                case "close":_ui.HideDebug();break;
                default:if(_spike!=null)_spike.DebugVerb(verb);break;
            }
            SyncDrops();UpdateFocus();RefreshUiNow();
        }
        public void TeleportEnemy()
        {
            for(int i=0;i<_actors.Count;i++)if(_actors[i].State.Team==MatchTeam.Bravo&&_actors[i].State.Alive){
                Vector3 at=_motor.SimulationPosition+Quaternion.Euler(0f,_look.YawDegrees,0f)*Vector3.forward*8f;
                _actors[i].Root.transform.position=at;_actors[i].Spawn=at;_actors[i].SpawnYaw=_look.YawDegrees+180f;
                _actors[i].Root.transform.rotation=Quaternion.Euler(0f,_actors[i].SpawnYaw,0f);_ai.TeleportBotForProbe(_actors[i],at);break;}
        }
        public void ForceFight()
        {
            // Probe/debug only: two facing lines on the open attack
            // yard (the old MidLink coordinates were inside geometry
            // with no line of sight - stage5 fight probe fired 0 shots).
            if(_manualDrive||(_settings!=null&&_settings.BotOnlyMatch))return; // debug only, unreachable in batch
            _forceFight=true;_ai.CombatOnly=true;int a=0,b=0;
            for(int i=0;i<_actors.Count;i++){MatchActorRuntime x=_actors[i];if(x.IsHuman)continue;
                bool alpha=x.State.Team==MatchTeam.Alpha;int n=alpha?a++:b++;
                Vector3 local=new Vector3(-4f+n*2f,0f,alpha?-43f:-35f);Vector3 world=_map.ToWorld(local);
                x.Root.transform.position=world;x.Spawn=world;x.SpawnYaw=alpha?0f:180f;
                x.Root.transform.rotation=Quaternion.Euler(0f,x.SpawnYaw,0f);x.Combat.SetAim(x.SpawnYaw,0f);_ai.TeleportBotForProbe(x,world);}
        }
        public string FastMatch()
        {
            int guard=0;
            while(_match.Phase!=MatchPhase.MatchEnd&&guard++<300){
                if(_match.Phase==MatchPhase.BuyPhase)_match.EndPhaseNow();
                else if(_match.Phase==MatchPhase.RoundLive){
                    // Alternate regulation to cover halftime; overtime same team twice.
                    MatchTeam w=_match.IsOvertime?MatchTeam.Alpha:(_match.RoundNumber%2==1?MatchTeam.Alpha:MatchTeam.Bravo);
                    _match.ForceRoundWin(w);}
                else if(!_match.EndPhaseNow())break;
            }
            return "rounds="+_match.History.Count+" score="+_match.Score(MatchTeam.Alpha)+":"+_match.Score(MatchTeam.Bravo)+
                " phase="+_match.Phase+" guard="+guard+" save="+_saveLine;
        }

        // ---- JSON history ----
        public MatchHistoryFile LoadHistory(bool backupCorrupt)
        {
            string path=HistoryPath;if(!File.Exists(path))return new MatchHistoryFile();
            try{MatchHistoryFile h=JsonUtility.FromJson<MatchHistoryFile>(File.ReadAllText(path));
                if(h!=null&&h.Matches!=null)return h;throw new Exception("empty history");}
            catch(Exception e){Debug.LogWarning("[Match] history corrupt: "+e.Message);
                if(backupCorrupt)try{File.Copy(path,path+".corrupt.bak",true);}catch(Exception){}
                return new MatchHistoryFile();}
        }
        private void SaveOnce()
        {
            if(_saved)return;_saved=true;
            try{
                MatchHistoryFile h=LoadHistory(true);
                MatchSaveData data=MatchSave.Capture(_match,DateTime.UtcNow.ToString("o"));h.Matches.Add(data);
                string path=HistoryPath;Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp=path+".tmp";File.WriteAllText(tmp,JsonUtility.ToJson(h,true));
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                MatchHistoryFile back=LoadHistory(false);MatchSaveData last=back.Matches[back.Matches.Count-1];
                bool ok=back.Matches.Count==h.Matches.Count&&last.Seed==data.Seed&&last.ScoreAlpha==data.ScoreAlpha&&
                    last.ScoreBravo==data.ScoreBravo&&last.Rounds.Count==data.Rounds.Count&&last.Players.Count==data.Players.Count;
                _saveLine=(ok?"JSON 已读回校验":"JSON 读回不一致")+" · "+back.Matches.Count+" 场 · "+path;
            }catch(Exception e){_saveLine="JSON 保存失败: "+e.Message;Debug.LogError("[Match] "+_saveLine);}
        }
    }
}
