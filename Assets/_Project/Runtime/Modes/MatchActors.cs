using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>One match participant's body. PlayerState is the truth
    /// (health, armour, credits, weapon instances); this is only where
    /// it stands, what it looks like and, for a bot, its combat state.
    /// The human's runtime has no TargetHealth - the capsule is on
    /// Ignore Raycast and bot shots test the analytic PlayerBody, the
    /// training bots' own contract.</summary>
    public sealed class MatchActorRuntime
    {
        public PlayerState State;
        public GameObject Root;
        public TargetHealth Health;
        public Transform Muzzle;
        public BotWeaponMount Mount;
        public readonly BotCombatState Combat = new BotCombatState();
        public Vector3 Spawn;
        public float SpawnYaw;
        /// <summary>Instance in the bot's hands, so a purchase, pickup
        /// or round reset is noticed by identity, not by polling names.</summary>
        public long EquippedInstance = -1;
        public string EquippedId = "";
        /// <summary>Sensor-written presentation flag only (a snapshot
        /// is currently visible); carries no identity.</summary>
        public bool TargetVisible;
        public bool Crouching;
        /// <summary>Authored-humanoid Y scale for the actor's
        /// CURRENT capsule height (0.90 standing, 0.65 crouched,
        /// through the transition). 0 = not written yet; readers
        /// fall back to the Crouching boolean. Writers: MatchMode
        /// (human, from the player motor) and TacticalOrders (bots,
        /// from their motors) - see patch v2 report.</summary>
        public float HeightScale;
        private Transform _body;

        /// <summary>Scale the bot Body (mesh + hitbox colliders
        /// together) to HeightScale. Training bots get this from
        /// BotAgent every tick; match bots had nobody doing it, so a
        /// crouching match bot kept standing hitboxes. Settlement
        /// calls this before raycasting; the per-tick visual sync
        /// belongs to the orders layer.</summary>
        public void SyncBodyScale()
        {
            if (IsHuman || Root == null || HeightScale <= 0f)
                return;
            if (_body == null)
                _body = Root.transform.Find("Body");
            if (_body != null)
                _body.localScale = new Vector3(1f, HeightScale, 1f);
        }

        /// <summary>The scale settlement/perception should use:
        /// the real current scale when written, else the boolean.</summary>
        public float EffectiveHeightScale(BotConfig config)
        {
            return HeightScale > 0f ? HeightScale
                : PlayerBody.HeightScale(Crouching, config);
        }
        public BotSkill Skill;
        public bool SkillReady;

        public int Id { get { return State != null ? State.PlayerId : -1; } }
        public bool IsHuman { get { return State != null && State.IsHuman; } }
    }

    /// <summary>
    /// Shot SETTLEMENT only (stage 4 fairness boundary): physics may
    /// read bodies to decide what a bullet hit, but nothing here is
    /// returned to any AI - no hit/miss, no damage, no hit point. The
    /// AI knows it fired; the sink and the effects know the rest. The
    /// old MatchBotBrain that fed a target's live position into combat
    /// every tick is gone; perception lives in TacticalPerception.cs,
    /// the one sensor file allowed to look at enemy bodies, and combat
    /// eats only its snapshots.
    /// </summary>
    public static class MatchShotSettlement
    {
        // One reusable wallbang trace: bots settle through the same
        // PenetrationSolver the player's gun uses, same tiers, same
        // ceilings, same retention. Nothing from the trace is
        // returned to any AI.
        private static readonly PenetrationTrace Trace =
            new PenetrationTrace();

        public static void Resolve(MatchActorRuntime bot,
            List<MatchActorRuntime> actors, IActorDamageSink sink,
            EffectsPool effects, BotShot shot,
            Func<MatchActorRuntime, Vector3> positionOf,
            Func<MatchActorRuntime, float> yawOf)
        {
            WeaponData weapon = bot.Combat.Weapon;
            if (weapon == null || sink == null)
                return;
            // Crouch-true hitboxes at settlement time (patch v2):
            // scale every bot body to its current capsule height
            // before any ray is cast. Installing/defusing changes
            // nothing here - a channeling actor settles exactly
            // like a standing one, by design.
            for (int a = 0; a < actors.Count; a++)
                actors[a].SyncBodyScale();
            Physics.SyncTransforms();
            float range = shot.Melee ? weapon.Range + 0.4f : weapon.Range;
            // The human has no shootable collider (Ignore Raycast),
            // so the analytic body is the solver's candidate and
            // competes with walls and bot hitboxes on distance -
            // including behind a wall the bullet can pass. Crouch
            // truth (patch v2): the real current scale, never a
            // phantom standing body.
            float analyticDistance = float.MaxValue;
            HitZone analyticZone = HitZone.Body;
            int humanId = -1;
            Vector3 humanRoot = Vector3.zero;
            float humanYaw = 0f;
            for (int a = 0; a < actors.Count; a++)
            {
                MatchActorRuntime human = actors[a];
                if (!human.IsHuman || !human.State.Alive)
                    continue;
                // Friendly fire off: a team-mate human is not a
                // candidate and does not stop the bullet either
                // (the analytic twin of the solver's skipTeam).
                if (!sink.FriendlyFireEnabled &&
                    human.State.Team == bot.State.Team)
                    continue;
                HitZone zone;
                float bodyDistance;
                if (PlayerBody.TryRaycast(shot.Origin, shot.Direction,
                        positionOf(human), yawOf(human),
                        human.EffectiveHeightScale(null),
                        out zone, out bodyDistance) &&
                    bodyDistance <= range)
                {
                    analyticDistance = bodyDistance;
                    analyticZone = zone;
                    humanId = human.Id;
                    humanRoot = positionOf(human);
                    humanYaw = yawOf(human);
                }
            }
            PenetrationSolver.Trace(Trace, shot.Origin, shot.Direction,
                range, weapon, PenetrationConfig.Current,
                bot.Root != null ? bot.Root.transform : null,
                analyticDistance, analyticZone,
                sink.FriendlyFireEnabled
                    ? PenetrationSolver.SkipTeamNone
                    : (int)bot.State.Team);
            Vector3 end = Trace.EndPoint;
            if (effects != null && !shot.Melee)
                effects.SpawnPenetrationFeedback(Trace, shot.Direction);

            if (Trace.ActorHitCount > 0)
                AimDiagnostics.RecordHit(Trace.ActorHits[0].Zone);
            else
                AimDiagnostics.RecordMiss(
                    Trace.SegmentCount > 0
                        ? AimMissReason.BlockedByWorld
                        : AimMissReason.AimOrSpreadError);
            for (int i = 0; i < Trace.ActorHitCount; i++)
            {
                PenetrationActorHit actor = Trace.ActorHits[i];
                int victimId;
                Vector3 victimRoot;
                float victimYaw;
                if (actor.Analytic)
                {
                    victimId = humanId;
                    victimRoot = humanRoot;
                    victimYaw = humanYaw;
                }
                else
                {
                    MatchActorTag tag = actor.Hitbox != null &&
                        actor.Hitbox.Target != null
                        ? actor.Hitbox.Target
                            .GetComponentInParent<MatchActorTag>()
                        : null;
                    if (tag == null)
                        continue;
                    victimId = tag.ActorId;
                    victimRoot = Vector3.zero;
                    victimYaw = 0f;
                    for (int a = 0; a < actors.Count; a++)
                        if (actors[a].Id == victimId)
                        {
                            victimRoot = positionOf(actors[a]);
                            victimYaw = yawOf(actors[a]);
                        }
                }
                if (victimId < 0)
                    continue;
                bool backstab = shot.Melee &&
                    DamageCalculator.IsBackstab(weapon,
                        BotLogic.DirectionOf(victimYaw, 0f), victimRoot,
                        positionOf(bot));
                // Total travel reads the staircase; the layers'
                // retention scales it. Armour/headshot downstream
                // in the sink, unchanged. Settlement/buy-phase
                // refusal is the sink's, penetration or not.
                int damage = PenetrationLogic.ScaledDamage(
                    DamageCalculator.GetHitDamage(weapon, actor.Zone,
                        actor.Distance, false, backstab),
                    shot.Melee ? 1f : actor.DamageMultiplier);
                if (damage > 0)
                    sink.ApplyActorDamage(new ActorDamageRequest
                    {
                        AttackerId = bot.Id,
                        AttackerTeam = bot.State.Team,
                        VictimId = victimId,
                        WeaponId = weapon.WeaponId,
                        RawDamage = damage,
                        Zone = actor.Zone,
                        Distance = actor.Distance,
                        Headshot = !shot.Melee &&
                            actor.Zone == HitZone.Head,
                        Melee = shot.Melee,
                        Backstab = backstab,
                        Tick = sink.CurrentTick,
                        Point = actor.Point,
                        Direction = shot.Direction,
                        Source = shot.Melee ? BulletSource.Knife
                            : actor.ThroughWall
                                ? BulletSource.Penetrating
                                : BulletSource.Direct
                    });
            }
            if (effects != null && !shot.Melee)
            {
                Vector3 muzzle = bot.Muzzle != null
                    ? bot.Muzzle.position : shot.Origin;
                effects.SpawnTracer(muzzle, end);
                effects.PlayBotShot(muzzle, weapon.Sound);
            }
        }
    }

    /// <summary>
    /// Dropped weapons on the floor, mirrored from the loadout ledger
    /// and never invented here: Active drops get a pooled low model
    /// (the bot mount's own geometry, starting pistol included), a
    /// picked-up or cleared drop returns its model to the pool. The
    /// ledger caps active drops at 32 and evicts deterministically;
    /// this pool just follows.
    /// </summary>
    public sealed class MatchDropPool
    {
        private readonly Transform _parent;
        private readonly Dictionary<long, GameObject> _shown =
            new Dictionary<long, GameObject>();
        private readonly Dictionary<string, List<GameObject>> _free =
            new Dictionary<string, List<GameObject>>();
        private readonly List<long> _stale = new List<long>();

        public MatchDropPool(Transform parent)
        {
            _parent = parent;
        }

        public int ShownCount { get { return _shown.Count; } }

        public void Sync(List<DroppedWeapon> active,
            Func<string, WeaponData> weaponById, BotWeaponMount template)
        {
            _stale.Clear();
            foreach (KeyValuePair<long, GameObject> pair in _shown)
            {
                bool alive = false;
                for (int i = 0; i < active.Count; i++)
                    if (active[i].DropId == pair.Key)
                        alive = true;
                if (!alive)
                    _stale.Add(pair.Key);
            }
            for (int i = 0; i < _stale.Count; i++)
            {
                GameObject go = _shown[_stale[i]];
                _shown.Remove(_stale[i]);
                Release(go);
            }
            for (int i = 0; i < active.Count; i++)
            {
                DroppedWeapon drop = active[i];
                if (drop.Weapon == null || _shown.ContainsKey(drop.DropId))
                    continue;
                GameObject go = Take(drop.Weapon.WeaponId, weaponById,
                    template);
                if (go == null)
                    continue;
                go.name = "Drop_" + drop.Weapon.WeaponId;
                go.transform.position = drop.Position + Vector3.up * 0.10f;
                // On its side, turned by id so two drops never stack
                // into one silhouette. Presentation only.
                go.transform.rotation = Quaternion.Euler(0f,
                    (drop.DropId * 47L) % 360L, 88f);
                go.SetActive(true);
                _shown[drop.DropId] = go;
            }
        }

        public void Clear()
        {
            foreach (KeyValuePair<long, GameObject> pair in _shown)
                Release(pair.Value);
            _shown.Clear();
        }

        private GameObject Take(string weaponId,
            Func<string, WeaponData> weaponById, BotWeaponMount template)
        {
            List<GameObject> list;
            if (_free.TryGetValue(weaponId, out list) && list.Count > 0)
            {
                GameObject go = list[list.Count - 1];
                list.RemoveAt(list.Count - 1);
                return go;
            }
            WeaponData weapon = weaponById != null ? weaponById(weaponId) : null;
            GameObject model = template != null && weapon != null
                ? template.CloneWorldModel(weapon, _parent) : null;
            if (model == null)
            {
                // The FBX is missing and the mount already warned once;
                // a plain marker beats an invisible pickup.
                model = GameObject.CreatePrimitive(PrimitiveType.Cube);
                model.transform.SetParent(_parent, false);
                model.transform.localScale = new Vector3(0.08f, 0.08f, 0.7f);
                Collider collider = model.GetComponent<Collider>();
                if (collider != null)
                    UnityEngine.Object.Destroy(collider);
            }
            model.name = "Drop_" + weaponId;
            return model;
        }

        private void Release(GameObject go)
        {
            if (go == null)
                return;
            go.SetActive(false);
            string id = go.name.StartsWith("Drop_")
                ? go.name.Substring(5) : go.name;
            List<GameObject> list;
            if (!_free.TryGetValue(id, out list))
            {
                list = new List<GameObject>();
                _free[id] = list;
            }
            list.Add(go);
        }
    }
}
