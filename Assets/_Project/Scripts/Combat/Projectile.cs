using System;
using System.Collections.Generic;
using UnityEngine;
using BattleForYourSoul.Enemies;

namespace BattleForYourSoul.Combat
{
    /// <summary>
    /// Opt-in per-shot behaviour for a projectile. Defaults leave the original straight bolt and
    /// geometry reflection intact; Telekinesis supplies pierce, homing and tether data here instead
    /// of adding magic fields to every shooter.
    /// </summary>
    public struct ProjectileOptions
    {
        [Tooltip("Total enemies one bolt may hit, including the first. 0 means a single hit.")]
        public int PierceLimit;

        [Tooltip("Damage lost after each extra enemy. 0.1 means 10% per hit.")]
        [Range(0f, 1f)] public float FalloffPerHit;

        [Tooltip("Damage floor as a fraction of the bolt's initial damage.")]
        [Range(0f, 1f)] public float MinDamageMultiplier;

        [Tooltip("Enemy-to-enemy hops. 0 disables homing.")]
        public int HomingHops;

        [Tooltip("Maximum distance used when looking for the next homing target.")]
        public float HomingSearchRadius;

        [Tooltip("Scene-scoped enemy index used for homing. Optional.")]
        public EnemyRegistry EnemyRegistry;

        [Tooltip("Called after an enemy is hit, e.g. to attach a Kinetic Tether.")]
        public Action<Enemy, Vector2> EnemyHit;

        [Tooltip("Telekinesis bolts expire on walls instead of reflecting. Bow keeps reflection.")]
        public bool NoWallReflection;

        [Tooltip("Enemy shot: damages the player instead of enemies and ignores enemy bodies.")]
        public bool Hostile;

        [Tooltip("Direct-hit layer mask. Friendly bolts use the enemy mask, hostile bolts the player mask.")]
        public LayerMask TargetMask;

        public int EffectivePierceLimit => Mathf.Max(1, PierceLimit);
    }

    /// <summary>
    /// A pooled projectile: travels in a straight line, damages what it hits, and can optionally
    /// pierce foes, home to the next foe, tether a struck foe or leave an impact burst. The extra
    /// effects default to zero, so the basic bolt behaves exactly like the original placeholder.
    ///
    /// It owns no spawning logic. The pool hands it out and gives it a release callback, so a
    /// projectile never needs to know who fired it or where it came from.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class Projectile : MonoBehaviour
    {
        [Tooltip("Radius used to nudge the projectile away from its muzzle when it spawns.")]
        [SerializeField, Min(0f)] private float spawnRadius = 0.2f;

        [Tooltip("Renderer the firing superpower's projectile sprite is applied to.")]
        [SerializeField] private SpriteRenderer spriteRenderer;

        private readonly List<Collider2D> _impactHits = new List<Collider2D>(16);
        private readonly HashSet<Collider2D> _hitColliders = new HashSet<Collider2D>();
        private ContactFilter2D _impactFilter;

        private Rigidbody2D _body;
        private Action<Projectile> _release;
        private GameObject _owner;
        private GameObject _source;
        private ProjectileOptions _options;
        private LayerMask _targetMask;
        private Enemy _homingTarget;
        private float _damage;
        private float _initialDamage;
        private float _speed;
        private float _remainingLife;
        private float _impactRadius;
        private int _bounces;
        private int _pierceHits;
        private HitEffects _effects;
        private bool _critical;
        private bool _active;
        private bool _hostile;
        private bool _deflected;
        private bool _shieldEvaluated;

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }
        }

        /// <summary>Injected by the owning pool so the projectile can return itself.</summary>
        public void SetReleaseCallback(Action<Projectile> release)
        {
            _release = release;
        }

        /// <summary>Applies the firing superpower's projectile sprite. Called before <see cref="Launch"/>.</summary>
        public void SetSprite(Sprite sprite)
        {
            if (spriteRenderer != null && sprite != null)
            {
                spriteRenderer.sprite = sprite;
            }
        }

        /// <summary>True while this bolt can damage the player.</summary>
        public bool IsHostile => _active && _hostile;

        /// <summary>True after Invisible Shield has turned a hostile bolt back on its shooter.</summary>
        public bool IsDeflected => _deflected;

        /// <summary>True once the shield has rolled once for this shot.</summary>
        public bool ShieldEvaluated => _shieldEvaluated;

        /// <summary>Original shooter, preserved through deflection so the shield can aim the return shot.</summary>
        public GameObject Source => _source;

        /// <summary>Current velocity, used by the shield when no shooter reference is available.</summary>
        public Vector2 Velocity => _body != null ? _body.linearVelocity : Vector2.zero;

        public void MarkShieldEvaluated()
        {
            _shieldEvaluated = true;
        }

        /// <summary>
        /// Arms an enemy bolt. Hostile bolts ignore enemy bodies and only damage layers in
        /// <paramref name="playerMask"/>, so a shooter cannot wound its own squad.
        /// </summary>
        public void LaunchHostile(
            Vector2 origin,
            Vector2 direction,
            float speed,
            float damage,
            float lifetime,
            GameObject source,
            LayerMask playerMask)
        {
            Launch(
                origin,
                direction,
                speed,
                damage,
                lifetime,
                source,
                0,
                0f,
                default,
                default(HitEffects),
                false,
                new ProjectileOptions { Hostile = true, TargetMask = playerMask });
        }

        /// <summary>
        /// Flips a hostile bolt into a friendly one. The player owns it now, so it can hit the
        /// original shooter; hit state is cleared for exactly that reason.
        /// </summary>
        public bool Deflect(Vector2 direction, GameObject newOwner, LayerMask enemyMask)
        {
            if (!_active || !_hostile || direction.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            direction.Normalize();
            _hostile = false;
            _deflected = true;
            _shieldEvaluated = true;
            _owner = newOwner;
            _source = newOwner;
            _targetMask = enemyMask;
            _options.Hostile = false;
            _options.TargetMask = enemyMask;
            _options.HomingHops = 0;
            _options.EnemyHit = null;
            _options.NoWallReflection = true;
            _impactRadius = 0f;
            _bounces = 0;
            _pierceHits = 0;
            _hitColliders.Clear();
            _impactHits.Clear();
            _remainingLife = Mathf.Max(_remainingLife, 1.5f);

            if (_body != null)
            {
                _body.linearVelocity = direction * _speed;
            }

            return true;
        }

        public void Launch(Vector2 origin, Vector2 direction, float speed, float damage, float lifetime, GameObject owner)
        {
            Launch(origin, direction, speed, damage, lifetime, owner, 0, 0f, default, default(HitEffects), false);
        }

        /// <summary>
        /// Arms the projectile. Called immediately after the pool hands it out, so all per-shot
        /// state is reset here (important for reuse).
        /// </summary>
        public void Launch(
            Vector2 origin,
            Vector2 direction,
            float speed,
            float damage,
            float lifetime,
            GameObject owner,
            int bounces,
            float impactRadius,
            LayerMask impactMask,
            in HitEffects effects,
            bool critical,
            ProjectileOptions options = default)
        {
            if (direction.sqrMagnitude < 0.0001f)
            {
                direction = Vector2.right;
            }

            direction.Normalize();

            transform.position = origin + direction * spawnRadius;
            transform.rotation = Quaternion.identity;

            _owner = owner;
            _source = owner;
            _options = options;
            _targetMask = options.TargetMask;
            _damage = damage;
            _initialDamage = damage;
            _speed = Mathf.Max(0f, speed);
            _remainingLife = lifetime;
            _bounces = Mathf.Max(0, bounces);
            _impactRadius = Mathf.Max(0f, impactRadius);
            _effects = effects;
            _critical = critical;
            _impactFilter.useLayerMask = true;
            _impactFilter.layerMask = impactMask;
            _hitColliders.Clear();
            _impactHits.Clear();
            _homingTarget = null;
            _pierceHits = 0;
            _hostile = options.Hostile;
            _deflected = false;
            _shieldEvaluated = false;
            _active = true;

            if (_body != null)
            {
                _body.linearVelocity = direction * _speed;
            }
        }

        private void FixedUpdate()
        {
            if (!_active)
            {
                return;
            }

            _remainingLife -= Time.fixedDeltaTime;
            if (_remainingLife <= 0f)
            {
                Release();
                return;
            }

            // Homing Chain is enemy-to-enemy: a bolt keeps its launched course until it actually
            // hits a foe. Acquiring a target on frame one would steer every bolt of a volley toward
            // the same nearest enemy and erase the authored spread.
            if (_options.HomingHops > 0 && _homingTarget != null)
            {
                TrackHomingTarget();
            }
        }

        private void TrackHomingTarget()
        {
            if (!_homingTarget.gameObject.activeInHierarchy ||
                _homingTarget.Health == null || !_homingTarget.Health.IsAlive)
            {
                _homingTarget = FindHomingTarget();
                if (_homingTarget == null)
                {
                    Release();
                    return;
                }
            }

            if (_body == null)
            {
                return;
            }

            Vector2 toTarget = (Vector2)_homingTarget.transform.position - _body.position;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                _body.linearVelocity = toTarget.normalized * _speed;
            }
        }

        private Enemy FindHomingTarget()
        {
            if (_options.EnemyRegistry == null || _options.HomingSearchRadius <= 0f)
            {
                return null;
            }

            IReadOnlyList<Enemy> enemies = _options.EnemyRegistry.Enemies;
            float bestSqr = _options.HomingSearchRadius * _options.HomingSearchRadius;
            Enemy best = null;
            Vector2 from = transform.position;

            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy candidate = enemies[i];
                if (candidate == null || !candidate.gameObject.activeInHierarchy ||
                    candidate.Health == null || !candidate.Health.IsAlive ||
                    candidate.BodyCollider == null || _hitColliders.Contains(candidate.BodyCollider))
                {
                    continue;
                }

                float sqr = ((Vector2)candidate.transform.position - from).sqrMagnitude;
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = candidate;
                }
            }

            return best;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!_active || other.isTrigger || _hitColliders.Contains(other))
            {
                return;
            }

            // Never collide with whoever fired us (the muzzle overlaps its own collider on spawn).
            if (_owner != null && other.gameObject == _owner)
            {
                return;
            }

            // Hostile bolts only care about player-layer targets. Enemy bodies and other projectiles
            // must not block a shot that is meant for the player.
            if (_hostile)
            {
                if (((1 << other.gameObject.layer) & _targetMask.value) == 0)
                {
                    return;
                }

                _hitColliders.Add(other);
                if (other.TryGetComponent(out IDamageable target) && target.IsAlive)
                {
                    Vector2 shotDirection = Velocity;
                    if (shotDirection.sqrMagnitude < 0.0001f)
                    {
                        shotDirection = Vector2.up;
                    }

                    shotDirection.Normalize();
                    target.TakeDamage(new DamageInfo(_damage, transform.position, shotDirection, _source, default(HitEffects), false));
                }

                Release();
                return;
            }

            _hitColliders.Add(other);

            bool isEnemy = other.TryGetComponent(out Enemy enemy);
            if (isEnemy && enemy.Health != null && enemy.Health.IsAlive)
            {
                _pierceHits++;
                ApplyFalloff();

                Vector2 direction = _body != null ? _body.linearVelocity.normalized : Vector2.up;
                if (direction.sqrMagnitude < 0.0001f)
                {
                    direction = Vector2.up;
                }

                direction.Normalize();

                float amount = _damage;
                if (enemy.Rank == EnemyRank.Boss && _effects.GuardBreak)
                {
                    // EXPERIMENT: bosses cannot be knocked back, so Guard Break pays in damage.
                    amount *= 1.25f;
                }

                enemy.Health.TakeDamage(new DamageInfo(amount, transform.position, direction, _owner, _effects, _critical));
                enemy.ApplyHitEffects(_effects, direction);
                _options.EnemyHit?.Invoke(enemy, transform.position);
                ApplyImpact(transform.position, enemy.Health);

                // Homing replaces wall reflection entirely: the bolt dies when no next foe is in range.
                if (_options.HomingHops > 0)
                {
                    Enemy next = FindHomingTarget();
                    if (next == null)
                    {
                        Release();
                        return;
                    }

                    _homingTarget = next;
                    if (_body != null)
                    {
                        Vector2 toward = (Vector2)next.transform.position - _body.position;
                        if (toward.sqrMagnitude > 0.0001f)
                        {
                            _body.linearVelocity = toward.normalized * _speed;
                        }
                    }

                    return;
                }

                if (_pierceHits >= _options.EffectivePierceLimit)
                {
                    Release();
                    return;
                }

                // Mind Pierce keeps its original course through the first foe.
                return;
            }

            if (_bounces > 0 && !_options.NoWallReflection && TryBounce(other))
            {
                _bounces--;
                return;
            }

            Release();
        }

        private void ApplyFalloff()
        {
            if (_options.FalloffPerHit <= 0f || _pierceHits <= 1)
            {
                return;
            }

            float floor = _initialDamage * Mathf.Clamp01(_options.MinDamageMultiplier);
            float scaled = _initialDamage * Mathf.Pow(1f - Mathf.Clamp01(_options.FalloffPerHit), _pierceHits - 1);
            _damage = Mathf.Max(floor, scaled);
        }

        private bool TryBounce(Collider2D hit)
        {
            if (_body == null)
            {
                return false;
            }

            Vector2 velocity = _body.linearVelocity;
            if (velocity.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            Vector2 surfaceNormal = (Vector2)transform.position - hit.ClosestPoint(transform.position);
            if (surfaceNormal.sqrMagnitude < 0.0001f)
            {
                surfaceNormal = -velocity.normalized;
            }

            surfaceNormal.Normalize();
            Vector2 reflected = Vector2.Reflect(velocity.normalized, surfaceNormal).normalized;
            if (reflected.sqrMagnitude < 0.0001f)
            {
                reflected = -velocity.normalized;
            }

            _body.linearVelocity = reflected * velocity.magnitude;
            transform.position = (Vector2)transform.position + reflected * (spawnRadius + 0.05f);
            return true;
        }

        private void ApplyImpact(Vector2 point, IDamageable primaryTarget)
        {
            if (_impactRadius <= 0f)
            {
                return;
            }

            int count = Physics2D.OverlapCircle(point, _impactRadius, _impactFilter, _impactHits);
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = _impactHits[i];
                if (hit == null || _hitColliders.Contains(hit) || !hit.TryGetComponent(out IDamageable damageable))
                {
                    continue;
                }

                if (damageable == primaryTarget || !damageable.IsAlive)
                {
                    continue;
                }

                _hitColliders.Add(hit);

                Vector2 direction = (Vector2)hit.transform.position - point;
                if (direction.sqrMagnitude < 0.0001f)
                {
                    direction = Vector2.up;
                }

                direction.Normalize();

                float amount = _damage;
                Enemy enemy = null;
                if (hit.TryGetComponent(out enemy) && enemy.Rank == EnemyRank.Boss && _effects.GuardBreak)
                {
                    amount *= 1.25f;
                }

                damageable.TakeDamage(new DamageInfo(amount, point, direction, _owner, _effects, _critical));
                enemy?.ApplyHitEffects(_effects, direction);
                _options.EnemyHit?.Invoke(enemy, point);
            }
        }

        private void Release()
        {
            _active = false;
            _homingTarget = null;
            if (_body != null)
            {
                _body.linearVelocity = Vector2.zero;
            }

            _release?.Invoke(this);
        }

        private void OnDisable()
        {
            _active = false;
            _homingTarget = null;
            if (_body != null)
            {
                _body.linearVelocity = Vector2.zero;
            }
        }
    }
}
