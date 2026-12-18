using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Player health for the modes where bots shoot back. Disabled (and
    /// hidden) in clicking, tracking, free practice and the range: damage
    /// is refused outright while <see cref="IsEnabled"/> is false, so a bot
    /// left over from another mode can never hurt anyone. Whether a mode
    /// enables it at all is the mode manager's call, never this class's.
    /// The HUD polls <see cref="DamageSequence"/> for the red flash, the
    /// same pattern the weapon hitmarker already uses.
    ///
    /// Armour defaults to none and nothing gives the player any today;
    /// the points and the split are DamageCalculator's, so if a mode ever
    /// does, a bot hit splits exactly the way a weapon hit on an armoured
    /// target does.
    /// </summary>
    public sealed class PlayerHealth : MonoBehaviour
    {
        private float _maxHealth = 100f;
        private float _health = 100f;
        private int _maxArmor;
        private int _armor;
        private float _lastDamageTime = -100f;

        public bool IsEnabled { get; private set; }
        public float Health { get { return _health; } }
        public float MaxHealth { get { return _maxHealth; } }
        public int Armor { get { return _armor; } }
        public int MaxArmor { get { return _maxArmor; } }
        public bool IsAlive { get { return _health > 0f; } }
        public int DamageSequence { get; private set; }

        /// <summary>Every hit that actually landed, with its source and
        /// whether it dropped the player: the tagging seam. The motor
        /// subscribes and reads BulletSource.ThroughWall; refused hits
        /// (disabled, already dead, no damage) never raise it. The
        /// older ApplyDamage shapes are direct bullets, which is all
        /// the shipped bot raycast can produce.</summary>
        public event Action<BulletSource, bool> DamagedWithSource;
        public float SecondsSinceDamage { get { return Time.time - _lastDamageTime; } }

        public void Configure(float maxHealth)
        {
            Configure(maxHealth, 0);
        }

        /// <summary>Armour is points, not a tier: callers read the tier
        /// table in DamageCalculator.</summary>
        public void Configure(float maxHealth, int maxArmor)
        {
            _maxHealth = Mathf.Max(1f, maxHealth);
            _health = _maxHealth;
            _maxArmor = Mathf.Max(0, maxArmor);
            _armor = _maxArmor;
        }

        /// <summary>Full health and armour, and whether bots may hurt the
        /// player at all.</summary>
        public void ResetHealth(bool damageEnabled)
        {
            IsEnabled = damageEnabled;
            _health = _maxHealth;
            _armor = _maxArmor;
            _lastDamageTime = -100f;
        }

        /// <summary>Full health, this much armour, and whether bots may
        /// hurt the player at all - the shape a mode that hands out armour
        /// per round would use. Sets the maximum too, so a plain
        /// ResetHealth afterwards restores the same armour.</summary>
        public void ResetHealth(bool damageEnabled, int maxArmor)
        {
            _maxArmor = Mathf.Max(0, maxArmor);
            ResetHealth(damageEnabled);
        }

        /// <summary>One whole-number hit, split by armour exactly as a
        /// target's is.</summary>
        /// <returns>True if this hit dropped the player.</returns>
        public bool ApplyDamage(int damage)
        {
            return ApplyDamage(damage, BulletSource.Direct);
        }

        /// <summary>One whole-number hit from a known source. Damage and
        /// armour behave exactly as the shape above; the source rides
        /// out on DamagedWithSource for tagging and changes no number
        /// here (a through-wall damage falloff, if penetration ever
        /// lands, belongs to the bullet, not the victim).</summary>
        public bool ApplyDamage(int damage, BulletSource source)
        {
            if (!IsEnabled || _health <= 0f || damage <= 0)
                return false;
            int healthDamage;
            int armorDamage;
            DamageCalculator.SplitArmor(damage, _armor,
                out healthDamage, out armorDamage);
            _armor -= armorDamage;
            _health = Mathf.Max(0f, _health - healthDamage);
            _lastDamageTime = Time.time;
            DamageSequence++;
            if (DamagedWithSource != null)
                DamagedWithSource(source, _health <= 0f);
            return _health <= 0f;
        }

        /// <summary>
        /// The bots' hit: a fixed profile damage times the mode's scale,
        /// which is why it arrives as a float. With no armour - every mode
        /// today - it lands exactly as it always has, fraction and all,
        /// so bot tuning is untouched. With armour up the hit has to enter
        /// the whole-number split, so it is rounded to the nearest whole
        /// point first (the shipped profile damages at scale 1 already
        /// are whole, so nothing changes there either) and then split
        /// with no further rounding.
        /// </summary>
        /// <returns>True if this hit dropped the player.</returns>
        public bool ApplyDamage(float damage)
        {
            if (!IsEnabled || _health <= 0f || damage <= 0f)
                return false;
            if (_armor > 0)
                return ApplyDamage(Mathf.RoundToInt(damage));
            _health = Mathf.Max(0f, _health - damage);
            _lastDamageTime = Time.time;
            DamageSequence++;
            if (DamagedWithSource != null)
                DamagedWithSource(BulletSource.Direct, _health <= 0f);
            return _health <= 0f;
        }

        /// <summary>Presentation mirror for a match, where PlayerState
        /// behind the one damage gate owns health and armour. The HUD
        /// flash sequence still advances on a real landed hit and the
        /// tagging event still fires, so the motor slows exactly as it
        /// does in the ranges; no number is decided here.</summary>
        public void MirrorExternalState(int health, int armor, bool alive,
            bool landedHit, BulletSource source)
        {
            IsEnabled = true;
            _maxHealth = 100f;
            _health = alive ? Mathf.Clamp(health, 0f, _maxHealth) : 0f;
            _armor = Mathf.Max(0, armor);
            _maxArmor = Mathf.Max(_maxArmor, _armor);
            if (landedHit)
            {
                _lastDamageTime = Time.time;
                DamageSequence++;
                if (DamagedWithSource != null)
                    DamagedWithSource(source, _health <= 0f);
            }
        }

        public void Heal(float amount)
        {
            if (_health > 0f)
                _health = Mathf.Min(_maxHealth, _health + Mathf.Max(0f, amount));
        }
    }
}
