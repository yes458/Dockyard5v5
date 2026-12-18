using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>What one hit did to a target, decided inside ApplyDamage
    /// and handed back, because a Damaged handler may already have moved
    /// or reset the target by the time the caller could look at it.
    /// Applied is false for a hit that was refused (already dead, or no
    /// damage), and the remainders then say what the target still has.
    /// </summary>
    public struct TargetDamageResult
    {
        public bool Applied;
        public int Damage;
        public int ArmorDamage;
        public int HealthDamage;
        public float RemainingHealth;
        public int RemainingArmor;
        public bool Killed;
    }

    /// <summary>
    /// Health for anything shootable: range dummies, bots, clicking and
    /// tracking spheres. Flashes when hit, drops out at zero, optionally
    /// respawns on a timer, and reports every hit through
    /// <see cref="Damaged"/> so the mode manager can score it without the
    /// weapon knowing what mode it is in.
    ///
    /// Stage 3 builds its targets at runtime and pools them, so parts are
    /// cached by an explicit <see cref="Initialize"/> once the geometry
    /// exists (Awake calls it too, for anything placed in a scene), and a
    /// pooled target is brought back with <see cref="ResetTarget"/> instead
    /// of being destroyed and rebuilt.
    /// </summary>
    public sealed class TargetHealth : MonoBehaviour
    {
        [SerializeField] private float _maxHealth = 100f;
        [SerializeField] private float _respawnDelay = 2f;
        [SerializeField] private bool _autoRespawn = true;

        private Renderer[] _renderers;
        private Collider[] _colliders;
        private Material[] _materials;
        private Color[] _baseColors;
        private bool _initialized;
        private float _health;
        private int _maxArmor;
        private int _armor;
        private float _flashRemaining;
        private float _respawnRemaining;
        private bool _alive = true;
        private bool _highlighted;
        private bool _hasDistinctHead;
        private Color _highlightColor;
        // URP Lit's main colour; Material.color alone is shader-dependent.
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public bool IsAlive { get { return _alive; } }

        /// <summary>An invulnerable training bot: hits still flash and
        /// report (the statistics want them) but health never moves
        /// and it cannot die.</summary>
        public bool Invulnerable { get; set; }

        /// <summary>Bots fall over instead of vanishing: colliders go
        /// off at death as always, renderers stay for the agent's
        /// death animation. Dummies keep the old instant hide.</summary>
        public bool KeepVisibleWhenDead { get; set; }
        public float Health { get { return _health; } }
        public float MaxHealth { get { return _maxHealth; } }
        /// <summary>Armour points left. 0 unless a mode configured some;
        /// the split rule is DamageCalculator's, never restated here.</summary>
        public int Armor { get { return _armor; } }
        public int MaxArmor { get { return _maxArmor; } }

        /// <summary>A head zone and a body to miss it with. The clicking
        /// sphere is head zone all over, so without this every clicking
        /// kill would wear the headshot marker and ping.</summary>
        public bool HasDistinctHead
        {
            get { Initialize(); return _hasDistinctHead; }
        }

        /// <summary>World bounds of what is currently drawn, for sizing a
        /// kill burst. Read before the damage lands: afterwards the parts
        /// are off and a Damaged handler may already have moved the target.
        /// Structs only, no allocation.</summary>
        public bool TryGetWorldBounds(out Bounds bounds)
        {
            bounds = new Bounds(transform.position, Vector3.one * 0.5f);
            Initialize();
            if (!_initialized)
                return false;
            bool any = false;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (!_renderers[i].enabled)
                    continue;
                if (any)
                    bounds.Encapsulate(_renderers[i].bounds);
                else
                    bounds = _renderers[i].bounds;
                any = true;
            }
            return any;
        }

        /// <summary>(target, zone, whole-number damage, killed). Fired after the hit has
        /// been applied, so a handler may reset or move the target at once -
        /// clicking respawns its sphere from inside this call.</summary>
        public event Action<TargetHealth, HitZone, int, bool> Damaged;

        /// <summary>The same landed hit with its bullet source: the
        /// tagging seam a bot's motor subscribes to. Raised before
        /// Damaged, because a Damaged handler may move or reset the
        /// target inside that call and the tag belongs to the victim
        /// that was actually hit. Refused hits raise neither. The
        /// older ApplyDamage shapes are direct bullets.</summary>
        public event Action<TargetHealth, HitZone, int, bool, BulletSource>
            DamagedWithSource;

        private void Awake()
        {
            Initialize();
        }

        public void Initialize()
        {
            if (_initialized)
                return;
            _renderers = GetComponentsInChildren<Renderer>(true);
            if (_renderers.Length == 0)
                return; // geometry not built yet; the builder calls again
            _colliders = GetComponentsInChildren<Collider>(true);
            _materials = new Material[_renderers.Length];
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                // Per-target instance so flashing one target tints nothing else.
                _materials[i] = _renderers[i].material;
                _baseColors[i] = _materials[i].HasProperty(BaseColorId)
                    ? _materials[i].GetColor(BaseColorId) : _materials[i].color;
            }
            Hitbox[] hitboxes = GetComponentsInChildren<Hitbox>(true);
            bool head = false;
            bool body = false;
            for (int i = 0; i < hitboxes.Length; i++)
            {
                head |= hitboxes[i].Zone == HitZone.Head;
                body |= hitboxes[i].Zone != HitZone.Head;
            }
            _hasDistinctHead = head && body;
            _health = _maxHealth;
            _armor = _maxArmor;
            _initialized = true;
        }

        /// <summary>Maxima and respawn behaviour; ResetTarget applies
        /// them, as every caller already does right after configuring.
        /// Armour is points, not a tier, so the tier-to-points table
        /// stays in DamageCalculator and a test may configure any amount.
        /// </summary>
        public void ConfigureHealth(float maxHealth, int maxArmor,
            float respawnDelay, bool autoRespawn)
        {
            _maxHealth = Mathf.Max(1f, maxHealth);
            _maxArmor = Mathf.Max(0, maxArmor);
            _respawnDelay = Mathf.Max(0f, respawnDelay);
            _autoRespawn = autoRespawn;
        }

        /// <summary>No armour, the shape every pre-armour caller uses.</summary>
        public void ConfigureHealth(float maxHealth, float respawnDelay, bool autoRespawn)
        {
            ConfigureHealth(maxHealth, 0, respawnDelay, autoRespawn);
        }

        /// <summary>Back to full health and armour and visible, whatever
        /// state it was in.</summary>
        public void ResetTarget()
        {
            Initialize();
            _health = _maxHealth;
            _armor = _maxArmor;
            _alive = true;
            _flashRemaining = 0f;
            _respawnRemaining = 0f;
            _highlighted = false;
            RestoreColors();
            SetPartsEnabled(true);
        }

        /// <summary>Steady tint while the crosshair is on it (tracking).
        /// A hit flash still wins for its 80 ms.</summary>
        public void SetHighlighted(bool highlighted, Color color)
        {
            bool changed = highlighted != _highlighted;
            _highlighted = highlighted;
            _highlightColor = color;
            if (_initialized && changed && _flashRemaining <= 0f)
                RestoreColors();
        }

        /// <summary>Would this whole-number hit drop the target, armour
        /// and all? The same split ApplyDamage will use, asked first, so
        /// the weapon can capture kill feedback before the damage lands
        /// without guessing at the armour rule.</summary>
        public bool WouldKill(int damage)
        {
            if (!_alive || damage <= 0 || Invulnerable)
                return false;
            Initialize();
            int healthDamage;
            int armorDamage;
            DamageCalculator.SplitArmor(damage, _armor,
                out healthDamage, out armorDamage);
            return healthDamage >= _health;
        }

        /// <returns>True if this hit dropped the target.</returns>
        public bool ApplyDamage(int damage, HitZone zone)
        {
            TargetDamageResult result;
            return ApplyDamage(damage, zone, out result);
        }

        /// <summary>Apply one whole-number hit and say exactly what it
        /// did: the armour/health split and both remainders, captured
        /// before <see cref="Damaged"/> fires. A target dies once - a
        /// hit on a dead target is refused outright, no event, no second
        /// kill - and health never goes below 0, however far past it the
        /// damage reached.</summary>
        /// <returns>True if this hit dropped the target.</returns>
        public bool ApplyDamage(int damage, HitZone zone, out TargetDamageResult result)
        {
            return ApplyDamage(damage, zone, BulletSource.Direct, out result);
        }

        /// <summary>Apply one whole-number hit from a known source.
        /// Damage, armour, death and flash behave exactly as the shape
        /// above; the source rides out on DamagedWithSource for tagging
        /// and changes no number here.</summary>
        public bool ApplyDamage(int damage, HitZone zone, BulletSource source,
            out TargetDamageResult result)
        {
            result = new TargetDamageResult
            {
                RemainingHealth = _health,
                RemainingArmor = _armor
            };
            if (!_alive || damage <= 0 || Invulnerable)
                return false;
            Initialize();

            int healthDamage;
            int armorDamage;
            DamageCalculator.SplitArmor(damage, _armor,
                out healthDamage, out armorDamage);
            if (!Invulnerable)
            {
                _armor -= armorDamage;
                _health = Mathf.Max(0f, _health - healthDamage);
            }
            bool killed = !Invulnerable && _health <= 0f;
            result.Applied = true;
            result.Damage = damage;
            result.ArmorDamage = armorDamage;
            result.HealthDamage = healthDamage;
            result.RemainingHealth = _health;
            result.RemainingArmor = _armor;
            result.Killed = killed;
            if (killed)
            {
                _alive = false;
                _respawnRemaining = _respawnDelay;
                _flashRemaining = 0f;
                RestoreColors();
                if (KeepVisibleWhenDead)
                    SetCollidersEnabled(false);
                else
                    SetPartsEnabled(false);
            }
            else if (_initialized)
            {
                // Past 1.0 on purpose: the people are textured now, with
                // a 0.76 tint, so plain white was only a third brighter
                // than the jacket and easy to miss in a spray. HDR white
                // (gold for a head) reads as a flash again and catches a
                // little bloom where the tier has it; 80 ms either way.
                Color flash = zone == HitZone.Head
                    ? new Color(2.2f, 1.6f, 0.35f) : new Color(1.9f, 1.9f, 1.9f);
                for (int i = 0; i < _materials.Length; i++)
                    SetColor(_materials[i], flash);
                _flashRemaining = 0.08f;
            }

            if (DamagedWithSource != null)
                DamagedWithSource(this, zone, damage, killed, source);
            if (Damaged != null)
                Damaged(this, zone, damage, killed);
            return killed;
        }

        /// <summary>Presentation mirror for a body whose health is owned
        /// elsewhere (a match PlayerState behind the one damage gate).
        /// Numbers, colliders and the hit flash follow the owner; no
        /// event fires and nothing is decided here, so the mirror can
        /// never become a second bookkeeper. Dead keeps the renderers
        /// when KeepVisibleWhenDead says so, exactly as ApplyDamage.</summary>
        public void MirrorExternalState(int health, int armor, bool alive,
            bool flash, HitZone zone)
        {
            Initialize();
            _health = Mathf.Max(0f, health);
            _armor = Mathf.Max(0, armor);
            _maxArmor = Mathf.Max(_maxArmor, _armor);
            _alive = alive && _health > 0f;
            _autoRespawn = false;
            if (!_alive)
            {
                _flashRemaining = 0f;
                RestoreColors();
                if (KeepVisibleWhenDead)
                    SetCollidersEnabled(false);
                else
                    SetPartsEnabled(false);
                return;
            }
            SetPartsEnabled(true);
            if (flash && _initialized)
            {
                Color colour = zone == HitZone.Head
                    ? new Color(2.2f, 1.6f, 0.35f)
                    : new Color(1.9f, 1.9f, 1.9f);
                for (int i = 0; i < _materials.Length; i++)
                    SetColor(_materials[i], colour);
                _flashRemaining = 0.08f;
            }
        }

        private void Update()
        {
            if (_flashRemaining > 0f)
            {
                _flashRemaining -= Time.deltaTime;
                if (_flashRemaining <= 0f)
                    RestoreColors();
            }

            if (!_alive && _autoRespawn)
            {
                _respawnRemaining -= Time.deltaTime;
                if (_respawnRemaining <= 0f)
                    ResetTarget();
            }
        }

        private void RestoreColors()
        {
            if (!_initialized)
                return;
            for (int i = 0; i < _materials.Length; i++)
                SetColor(_materials[i], _highlighted ? _highlightColor : _baseColors[i]);
        }

        private static void SetColor(Material material, Color color)
        {
            if (material.HasProperty(BaseColorId))
                material.SetColor(BaseColorId, color);
            material.color = color;
        }

        private void SetCollidersEnabled(bool value)
        {
            if (!_initialized)
                return;
            for (int i = 0; i < _colliders.Length; i++)
                _colliders[i].enabled = value;
        }

        private void SetPartsEnabled(bool value)
        {
            if (!_initialized)
                return;
            for (int i = 0; i < _renderers.Length; i++)
                _renderers[i].enabled = value;
            for (int i = 0; i < _colliders.Length; i++)
                _colliders[i].enabled = value;
        }
    }
}
