using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BattleForYourSoul.Combat;
using BattleForYourSoul.Core;
using BattleForYourSoul.Enemies;
using BattleForYourSoul.Infrastructure;
using BattleForYourSoul.Player;
using BattleForYourSoul.VFX;

namespace BattleForYourSoul.Superpowers
{
    /// <summary>
    /// Executes the currently equipped superpower's two actions. Attacks are triggered by
    /// <see cref="ISuperpowerActions"/> presses, never by auto-fire, and the facing direction comes
    /// from the player's movement component. Melee and line attacks use non-allocating physics
    /// queries; projectile attacks use the pooled <see cref="Projectile"/> prefab.
    ///
    /// Telekinesis layers hold-to-charge, pierce, homing chains and Kinetic Tether on top of the same
    /// action pipeline. Those effects live in typed <see cref="PowerBehaviorDefinition"/> assets, so
    /// this class only reads active flags and never guesses at upgrade-specific numbers.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SuperpowerController : MonoBehaviour
    {
        private const string TelekinesisId = "telekinesis";
        private const float DefaultTetherStandoff = 2.2f;
        private const float DefaultTetherDuration = 0.25f;

        [Header("Definition")]
        [SerializeField] private SuperpowerDefinition definition;

        [Header("Wiring")]
        [SerializeField] private Projectile projectilePrefab;
        [SerializeField] private SuperpowerInputReader superpowerInput;
        [SerializeField] private PlayerMovement movement;
        [SerializeField] private AttackMovement attackMove;
        [SerializeField] private PlayerStats playerStats;
        [SerializeField] private SuperpowerPosePlayer posePlayer;
        [SerializeField] private LayerMask enemyMask;
        [SerializeField] private Health health;
        [SerializeField] private Collider2D bodyCollider;
        [SerializeField] private EnemyRegistry enemyRegistry;
        [SerializeField] private PlayerDash dash;
        [SerializeField] private StealthController stealth;
        [SerializeField] private KineticTether kineticTether;

        [Header("Telekinesis")]
        [SerializeField] private PowerBehaviorDefinition tetherProfile;
        [SerializeField] private LineRenderer chargePreview;

        [Header("Hit VFX")]
        [SerializeField] private AttackVfx attackVfxPrefab;
        [SerializeField, Min(0)] private int vfxPrewarmCount = 8;

        [Header("Pool")]
        [SerializeField, Min(0)] private int prewarmCount = 24;
        [SerializeField, Min(1)] private int maxPoolSize = 256;

        /// <summary>Per-attack data derived from active behaviours. Never stored on an action asset.</summary>
        private struct AttackContext
        {
            public float DamageMultiplier;
            public float RangeMultiplier;
            public float RangeBonus;
            public float StaggerDuration;
            public int VolleyCount;
            public float VolleySpread;
            public float VolleyDamageMultiplier;
            public int PierceLimit;
            public float PierceFalloff;
            public float PierceFloor;
            public int HomingHops;
            public float HomingRadius;
            public bool NoWallReflection;
            public Action<Enemy, Vector2> EnemyHit;
            public PowerBehaviorDefinition ParallaxProfile;

            public static AttackContext Neutral => new AttackContext
            {
                DamageMultiplier = 1f,
                RangeMultiplier = 1f,
                VolleyDamageMultiplier = 1f,
                PierceFloor = 0.5f,
            };
        }

        private readonly List<Collider2D> _hits = new List<Collider2D>(32);
        private readonly List<Collider2D> _impactHits = new List<Collider2D>(32);
        private readonly List<AimAssist.Target> _aimTargets = new List<AimAssist.Target>(32);
        private readonly HashSet<IDamageable> _damaged = new HashSet<IDamageable>();
        private readonly HashSet<IDamageable> _persistentHits = new HashSet<IDamageable>();
        private ContactFilter2D _enemyFilter;

        private PrefabPool<Projectile> _pool;
        private Transform _poolRoot;
        private PrefabPool<AttackVfx> _vfxPool;
        private Transform _vfxRoot;
        private SuperpowerModifiers _modifiers = SuperpowerModifiers.Default;
        private Coroutine _attackRoutine;
        private SuperpowerActionDefinition _primaryAction;
        private SuperpowerActionDefinition _specialAction;
        private bool _attackStepActive;
        private bool _sweeping;

        // Mind Pierce hold state. Charging is not an attack: stealth survives until the bolt fires.
        private bool _primaryCharging;
        private float _primaryChargeElapsed;
        private SuperpowerActionDefinition _chargedAction;
        private Vector2 _chargeDirection;
        private Action<Enemy, Vector2> _tetherCallback;
        private Material _previewMaterial;

        // Shared by both actions: while one attack is cooling down, the other cannot fire either.
        private float _attackCooldown;

        private bool IsTelekinesis => definition != null &&
                                      string.Equals(definition.Id, TelekinesisId, StringComparison.OrdinalIgnoreCase);

        /// <summary>True while either attack is still on cooldown. Used to gate the touch buttons.</summary>
        public bool IsAttackOnCooldown => _attackCooldown > 0f;

        private void Awake()
        {
            _enemyFilter.useLayerMask = true;
            _enemyFilter.layerMask = enemyMask;

            // Projectiles must live in world space. Parenting the pool under the player would drag
            // every in-flight bolt along with the body, collapsing a MultiShot fan or HyperShot ring
            // toward the direction of travel. The VFX pool below follows the same rule.
            _poolRoot = new GameObject("Projectiles").transform;
            _pool = new PrefabPool<Projectile>(
                projectilePrefab,
                _poolRoot,
                prewarmCount,
                maxPoolSize,
                projectile => projectile.SetReleaseCallback(ReleaseProjectile));

            if (attackVfxPrefab != null)
            {
                // Effects stay where the hit happened, so this root lives in world space rather than
                // under the player; parenting it would drag every slash along with movement.
                _vfxRoot = new GameObject("Attack Vfx").transform;
                _vfxPool = new PrefabPool<AttackVfx>(
                    attackVfxPrefab,
                    _vfxRoot,
                    vfxPrewarmCount,
                    maxPoolSize,
                    vfx => vfx.SetReleaseCallback(ReleaseVfx));
            }

            if (movement == null)
            {
                movement = GetComponent<PlayerMovement>();
            }

            if (superpowerInput == null)
            {
                superpowerInput = GetComponent<SuperpowerInputReader>();
            }

            if (playerStats == null)
            {
                playerStats = GetComponent<PlayerStats>();
            }

            if (posePlayer == null)
            {
                posePlayer = GetComponent<SuperpowerPosePlayer>();
            }

            if (health == null)
            {
                health = GetComponent<Health>();
            }

            if (bodyCollider == null)
            {
                bodyCollider = GetComponent<Collider2D>();
            }

            if (attackMove == null)
            {
                attackMove = GetComponent<AttackMovement>();
            }

            if (dash == null)
            {
                dash = GetComponent<PlayerDash>();
            }

            if (stealth == null)
            {
                stealth = GetComponent<StealthController>();
            }

            if (kineticTether == null)
            {
                kineticTether = GetComponent<KineticTether>();
            }

            EnsureTetherCallback();

            // A stage teleport or dash cancels the body's attack step; cancel the attack and any
            // held charge too, so nothing lands in a room the player has already left.
            if (movement != null)
            {
                movement.Teleported += CancelAll;
            }

            RefreshActions(definition);
        }

        private void OnEnable()
        {
            if (superpowerInput != null)
            {
                superpowerInput.PrimaryPressed += TryUsePrimary;
                superpowerInput.PrimaryReleased += ReleasePrimary;
                superpowerInput.SecondaryPressed += TryUseSpecial;
            }

            if (dash != null)
            {
                dash.DashStarted += CancelPrimaryCharge;
            }
        }

        private void OnDisable()
        {
            if (superpowerInput != null)
            {
                superpowerInput.PrimaryPressed -= TryUsePrimary;
                superpowerInput.PrimaryReleased -= ReleasePrimary;
                superpowerInput.SecondaryPressed -= TryUseSpecial;
            }

            if (dash != null)
            {
                dash.DashStarted -= CancelPrimaryCharge;
            }

            CancelAll();
        }

        private void OnDestroy()
        {
            if (movement != null)
            {
                movement.Teleported -= CancelAll;
            }

            if (_poolRoot != null)
            {
                Destroy(_poolRoot.gameObject);
            }

            if (_vfxRoot != null)
            {
                Destroy(_vfxRoot.gameObject);
            }

            if (_previewMaterial != null)
            {
                Destroy(_previewMaterial);
            }
        }

        /// <summary>
        /// Swaps the active superpower. Upgrade totals live on this component, so changing the
        /// definition during Samsara keeps every already-purchased modifier for that room. Action
        /// replacements from upgrades are re-evaluated here.
        /// </summary>
        public void SetDefinition(SuperpowerDefinition value)
        {
            definition = value;
            _attackCooldown = 0f;
            CancelAll();
            RefreshActions(value);
        }

        /// <summary>Rebuilds the effective actions from the definition plus purchased overrides.</summary>
        public void RefreshActions(SuperpowerDefinition value)
        {
            if (value == null)
            {
                _primaryAction = null;
                _specialAction = null;
                return;
            }

            _primaryAction = _modifiers.PrimaryOverride != null ? _modifiers.PrimaryOverride : value.PrimaryAction;
            _specialAction = _modifiers.SpecialOverride != null ? _modifiers.SpecialOverride : value.SpecialAction;
        }

        public void SetModifiers(SuperpowerModifiers modifiers)
        {
            _modifiers = modifiers;
            CancelPrimaryCharge();
            RefreshActions(definition);
        }

        private void Update()
        {
            if (definition == null)
            {
                return;
            }

            _attackCooldown -= Time.deltaTime;

            if (!_primaryCharging)
            {
                return;
            }

            if (Time.timeScale <= 0f)
            {
                CancelPrimaryCharge();
                return;
            }

            PowerBehaviorDefinition pierce = _modifiers.GetBehavior(PowerBehaviorKind.MindPierce);
            float duration = pierce != null ? pierce.ChargeDuration : 0.8f;
            _primaryChargeElapsed = Mathf.Min(duration, _primaryChargeElapsed + Time.deltaTime);
            UpdateChargePreview(pierce, Mathf.Clamp01(_primaryChargeElapsed / Mathf.Max(0.05f, duration)));
        }

        public void TryUsePrimary()
        {
            if (_primaryCharging)
            {
                return;
            }

            PowerBehaviorDefinition pierce = _modifiers.GetBehavior(PowerBehaviorKind.MindPierce);
            if (IsTelekinesis && pierce != null && _primaryAction != null &&
                _primaryAction.Shape == SuperpowerAttackShape.Projectile && _attackCooldown <= 0f && Time.timeScale > 0f)
            {
                BeginPrimaryCharge(pierce);
                return;
            }

            FireAction(_primaryAction, BuildContext(_primaryAction, true, 0f, pierce));
        }

        /// <summary>Releases a held Mind Pierce shot. Other powers ignore primary release.</summary>
        public void ReleasePrimary()
        {
            if (!_primaryCharging)
            {
                return;
            }

            PowerBehaviorDefinition pierce = _modifiers.GetBehavior(PowerBehaviorKind.MindPierce);
            float duration = pierce != null ? pierce.ChargeDuration : 0.8f;
            float progress = Mathf.Clamp01(_primaryChargeElapsed / Mathf.Max(0.05f, duration));
            SuperpowerActionDefinition action = _chargedAction;
            Vector2 direction = _chargeDirection;
            CancelPrimaryCharge();
            FireAction(action, BuildContext(action, true, progress, pierce), direction);
        }

        public void TryUseSpecial()
        {
            CancelPrimaryCharge();
            FireAction(_specialAction, BuildContext(_specialAction, false, 0f, null));
        }

        private void BeginPrimaryCharge(PowerBehaviorDefinition pierce)
        {
            _primaryCharging = true;
            _primaryChargeElapsed = 0f;
            _chargedAction = _primaryAction;
            // A charged shot commits to its aim on press. Turning while holding must not silently
            // rotate the preview or the bolt that eventually fires.
            _chargeDirection = ResolveFireDirection(_primaryAction);
            ShowChargePreview();
            UpdateChargePreview(pierce, 0f);
        }

        private void CancelPrimaryCharge()
        {
            if (!_primaryCharging)
            {
                return;
            }

            _primaryCharging = false;
            _primaryChargeElapsed = 0f;
            _chargedAction = null;
            _chargeDirection = Vector2.zero;
            HideChargePreview();
        }

        private void CancelAll()
        {
            CancelPrimaryCharge();
            CancelAttack();
            if (kineticTether != null)
            {
                kineticTether.Clear();
            }
        }

        private void FireAction(SuperpowerActionDefinition action, AttackContext context)
        {
            FireAction(action, context, ResolveFireDirection(action));
        }

        /// <summary>
        /// Fires one action with an explicit world direction. Mind Pierce uses this so a charged
        /// bolt keeps the aim locked when the button was pressed.
        /// </summary>
        private void FireAction(SuperpowerActionDefinition action, AttackContext context, Vector2 direction)
        {
            if (action == null || _attackCooldown > 0f || Time.timeScale <= 0f)
            {
                return;
            }

            // One attack at a time. Cancelling restores the previous pose and releases every lease
            // before the next attack captures its own direction and body step.
            CancelAttack();

            if (stealth != null)
            {
                StealthController.AttackBonus bonus = stealth.NotifyAttack();
                context.DamageMultiplier *= bonus.DamageMultiplier;
                context.StaggerDuration = Mathf.Max(context.StaggerDuration, bonus.StaggerDuration);
            }

            _attackCooldown = action.Cooldown / Mathf.Max(0.01f, _modifiers.FireRateMultiplier);
            _attackRoutine = StartCoroutine(AttackRoutine(action, context, direction));
        }

        private void CancelAttack()
        {
            if (_attackRoutine != null)
            {
                StopCoroutine(_attackRoutine);
                _attackRoutine = null;
            }

            FinishAttackStep();

            if (attackMove != null)
            {
                attackMove.Cancel();
            }

            if (posePlayer != null)
            {
                posePlayer.Stop();
            }
        }

        /// <summary>
        /// The whole attack lifecycle. Nothing here writes the player's transform: the body is
        /// moved only by <see cref="AttackMovement"/>, and sprites only by <see cref="SuperpowerPosePlayer"/>.
        /// </summary>
        private IEnumerator AttackRoutine(SuperpowerActionDefinition action, AttackContext context, Vector2 direction)
        {
            AttackAnimation animation = action.Animation;

            bool stepped = attackMove != null && animation.LungeDistance > 0f &&
                           attackMove.Begin(direction, animation.LungeDistance, animation.LungeDuration);
            if (stepped)
            {
                BeginAttackStep();
            }

            if (posePlayer != null)
            {
                posePlayer.Play(animation, direction);
            }

            bool sweeping = stepped && action.SweepHitsWhileLunging;
            if (sweeping)
            {
                _persistentHits.Clear();
            }

            try
            {
                if (action.HitDelay > 0f)
                {
                    yield return new WaitForSeconds(action.HitDelay);
                }

                if (sweeping)
                {
                    yield return SweepHits(action, direction, animation.LungeDuration, context);
                }
                else
                {
                    yield return FixedHits(action, direction, context);
                }
            }
            finally
            {
                FinishAttackStep();
                _attackRoutine = null;
            }
        }

        private IEnumerator SweepHits(SuperpowerActionDefinition action, Vector2 direction, float stepDuration, AttackContext context)
        {
            _sweeping = true;
            float deadline = Mathf.Max(0.01f, stepDuration) + 0.25f;
            float elapsed = 0f;

            while (attackMove != null && attackMove.IsActive && elapsed <= deadline)
            {
                if (PerformHit(action, direction, false, context, out bool critical))
                {
                    Vector2 center = (Vector2)transform.position +
                                     direction * ((action.Range + _modifiers.RangeFlat + context.RangeBonus) * 0.5f);
                    PlayHitVfx(action, center, direction, critical);
                }

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private IEnumerator FixedHits(SuperpowerActionDefinition action, Vector2 direction, AttackContext context)
        {
            for (int hit = 0; hit < action.HitCount; hit++)
            {
                PerformHit(action, direction, true, context, out _);
                if (hit < action.HitCount - 1 && action.HitInterval > 0f)
                {
                    yield return new WaitForSeconds(action.HitInterval);
                }
            }
        }

        private void BeginAttackStep()
        {
            if (_attackStepActive)
            {
                return;
            }

            _attackStepActive = true;
            if (health != null)
            {
                health.AddDamageImmunity(this);
            }

            if (bodyCollider != null && enemyRegistry != null)
            {
                enemyRegistry.SuppressEnemyCollisions(this, bodyCollider);
            }
        }

        private void FinishAttackStep()
        {
            _sweeping = false;
            _persistentHits.Clear();

            if (!_attackStepActive)
            {
                return;
            }

            _attackStepActive = false;
            if (health != null)
            {
                health.RemoveDamageImmunity(this);
            }

            if (bodyCollider != null && enemyRegistry != null)
            {
                enemyRegistry.RestoreEnemyCollisions(this, bodyCollider);
            }
        }

        /// <summary>
        /// Launch direction for one action. Projectiles get a clamped snap toward the best target
        /// inside the assist cone; melee actions keep the raw movement facing.
        /// </summary>
        private Vector2 ResolveFireDirection(SuperpowerActionDefinition action)
        {
            Vector2 aim = ResolveDirection();
            if (action == null || action.Shape != SuperpowerAttackShape.Projectile || enemyRegistry == null)
            {
                return aim;
            }

            float speed = action.ProjectileSpeed * _modifiers.ProjectileSpeedMultiplier;
            if (speed <= 0f)
            {
                return aim;
            }

            _aimTargets.Clear();
            IReadOnlyList<Enemy> enemies = enemyRegistry.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy enemy = enemies[i];
                if (enemy == null || enemy.Health == null || !enemy.Health.IsAlive)
                {
                    continue;
                }

                _aimTargets.Add(new AimAssist.Target(enemy.AimPoint, enemy.Velocity));
            }

            return AimAssist.ResolveDirection(transform.position, aim, speed, _aimTargets);
        }

        private Vector2 ResolveDirection()
        {
            Vector2 facing = movement != null ? movement.Facing : Vector2.right;
            Vector2 direction = IsometricUtility.ScreenDirectionToWorld(facing);
            if (direction.sqrMagnitude < 0.0001f)
            {
                direction = Vector2.right;
            }

            return direction.normalized;
        }

        /// <summary>
        /// Builds the per-shot data for one action from the active behaviour flags. Mind Pierce and
        /// Homing Chain share one exclusive group, so a debug build that enables both uses piercing.
        /// </summary>
        private AttackContext BuildContext(SuperpowerActionDefinition action, bool primary, float chargeProgress, PowerBehaviorDefinition pierceProfile)
        {
            AttackContext context = AttackContext.Neutral;
            if (!IsTelekinesis || action == null)
            {
                return context;
            }

            context.NoWallReflection = true;
            context.EnemyHit = _tetherCallback;

            if (primary && action.Shape == SuperpowerAttackShape.Projectile)
            {
                if (pierceProfile != null)
                {
                    float scale = Mathf.Lerp(pierceProfile.MinMultiplier, pierceProfile.MaxMultiplier, Mathf.Clamp01(chargeProgress));
                    context.DamageMultiplier *= scale;
                    context.RangeMultiplier = scale;
                    context.PierceLimit = pierceProfile.PierceCount;
                    context.PierceFalloff = pierceProfile.FalloffPerHit;
                    context.PierceFloor = pierceProfile.MinDamageMultiplier;
                }

                PowerBehaviorDefinition chain = _modifiers.GetBehavior(PowerBehaviorKind.HomingChain);
                if (chain != null && pierceProfile == null)
                {
                    context.HomingHops = chain.MaxHops;
                    context.HomingRadius = chain.SearchRadius;
                    float loss = chain.FalloffPerHit;
                    if (_modifiers.HasBehavior(PowerBehaviorFlags.HyperShot))
                    {
                        loss += 0.2f;
                    }
                    else if (_modifiers.HasBehavior(PowerBehaviorFlags.MultiShot))
                    {
                        loss += 0.1f;
                    }

                    context.PierceFalloff = Mathf.Clamp01(loss);
                    context.PierceFloor = chain.MinDamageMultiplier;
                }

                PowerBehaviorDefinition multi = _modifiers.GetBehavior(PowerBehaviorKind.MultiShot);
                PowerBehaviorDefinition hyper = _modifiers.GetBehavior(PowerBehaviorKind.HyperShot);
                if (hyper != null && multi != null)
                {
                    context.VolleyCount = hyper.ProjectileCount;
                    context.VolleySpread = hyper.SpreadDegrees;
                    context.VolleyDamageMultiplier = hyper.VolleyDamageMultiplier;
                }
                else if (multi != null)
                {
                    context.VolleyCount = multi.ProjectileCount;
                    context.VolleySpread = multi.SpreadDegrees;
                    context.VolleyDamageMultiplier = multi.VolleyDamageMultiplier;
                }
            }

            if (!primary && action.Shape == SuperpowerAttackShape.MeleeArc)
            {
                PowerBehaviorDefinition parallax = _modifiers.GetBehavior(PowerBehaviorKind.ParallaxWave);
                if (parallax != null)
                {
                    context.RangeBonus = parallax.RangeBonus;
                    context.ParallaxProfile = parallax;
                }
            }

            return context;
        }

        private void EnsureTetherCallback()
        {
            if (_tetherCallback != null || kineticTether == null)
            {
                return;
            }

            PowerBehaviorDefinition profile = tetherProfile != null
                ? tetherProfile
                : _modifiers.GetBehavior(PowerBehaviorKind.KineticTether);
            float standoff = profile != null ? profile.StandoffDistance : DefaultTetherStandoff;
            float duration = profile != null && profile.TetherDuration > 0f ? profile.TetherDuration : DefaultTetherDuration;

            _tetherCallback = (enemy, point) => kineticTether.Pull(enemy, point, standoff, duration);
        }

        private void ShowChargePreview()
        {
            if (chargePreview == null)
            {
                var holder = new GameObject("Charge Preview");
                holder.transform.SetParent(transform, false);
                chargePreview = holder.AddComponent<LineRenderer>();
                chargePreview.useWorldSpace = true;
                chargePreview.positionCount = 2;
                chargePreview.startWidth = 0.06f;
                chargePreview.endWidth = 0.06f;
                chargePreview.numCornerVertices = 2;
                chargePreview.numCapVertices = 2;

                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    _previewMaterial = new Material(shader);
                    chargePreview.material = _previewMaterial;
                }
            }

            chargePreview.enabled = true;
        }

        private void UpdateChargePreview(PowerBehaviorDefinition pierce, float progress)
        {
            if (chargePreview == null || !chargePreview.enabled || _chargedAction == null)
            {
                return;
            }

            Vector2 direction = _chargeDirection.sqrMagnitude > 0.0001f
                ? _chargeDirection
                : ResolveDirection();
            Vector2 origin = (Vector2)transform.position + direction * 0.2f;
            float scale = pierce != null
                ? Mathf.Lerp(pierce.MinMultiplier, pierce.MaxMultiplier, progress)
                : 1f;
            float range = (_chargedAction.Range + _modifiers.RangeFlat) * scale;
            Color color = Color.Lerp(new Color(0.45f, 0.65f, 1f, 0.45f), new Color(0.75f, 0.95f, 1f, 0.95f), progress);
            chargePreview.startColor = color;
            chargePreview.endColor = color;
            chargePreview.SetPosition(0, origin);
            chargePreview.SetPosition(1, origin + direction * range);
        }

        private void HideChargePreview()
        {
            if (chargePreview != null)
            {
                chargePreview.enabled = false;
            }
        }

        /// <summary>
        /// Runs one damage frame. Returns true when a melee target was freshly hit, so a sweeping
        /// attack can show its VFX only on contact instead of once per frame along the path.
        /// </summary>
        private bool PerformHit(SuperpowerActionDefinition action, Vector2 direction, bool playVfx, in AttackContext context, out bool critical)
        {
            critical = false;
            float damage = playerStats != null
                ? playerStats.RollDamage(action.Damage, out critical)
                : (action.Damage + _modifiers.DamageFlat) * _modifiers.DamageMultiplier;
            damage *= context.DamageMultiplier;
            bool crit = playerStats != null && critical;

            HitEffects effects = action.OnHit;
            if (context.StaggerDuration > 0f)
            {
                effects.StunDuration = Mathf.Max(effects.StunDuration, context.StaggerDuration);
            }

            if (playerStats != null && playerStats.RollBonusStun())
            {
                effects.StunDuration = Mathf.Max(effects.StunDuration, 0.25f);
            }

            Vector2 origin = transform.position;
            float range = action.Range + _modifiers.RangeFlat + context.RangeBonus;
            Vector2 center = origin + direction * (range * 0.5f);

            switch (action.Shape)
            {
                case SuperpowerAttackShape.Projectile:
                    FireProjectiles(action, origin, direction, damage, effects, crit, context);
                    return false;
                case SuperpowerAttackShape.Line:
                    int lineHits = HitLine(origin, center, direction, range, action.LineWidth, damage, effects, crit, context);
                    if (playVfx)
                    {
                        PlayHitVfx(action, center, direction, crit);
                    }

                    return lineHits > 0;
                default:
                    int areaHits = HitArea(origin, range, direction, action.ArcDegrees, damage, effects, crit, context);
                    if (playVfx)
                    {
                        PlayHitVfx(action, center, direction, crit);
                    }

                    return areaHits > 0;
            }
        }

        private void PlayHitVfx(SuperpowerActionDefinition action, Vector2 center, Vector2 direction, bool critical)
        {
            if (_vfxPool == null || action.HitVfxSprite == null)
            {
                return;
            }

            Color color = critical ? Color.Lerp(action.HitVfxColor, Color.yellow, 0.65f) : action.HitVfxColor;
            AttackVfx vfx = _vfxPool.Get();
            vfx.Play(
                center,
                direction,
                action.HitVfxSprite,
                color,
                critical ? action.HitVfxSize * 1.2f : action.HitVfxSize,
                action.HitVfxDuration,
                action.HitVfxSweep);
        }

        private void ReleaseVfx(AttackVfx vfx)
        {
            _vfxPool.Release(vfx);
        }

        private void FireProjectiles(
            SuperpowerActionDefinition action,
            Vector2 origin,
            Vector2 direction,
            float damage,
            in HitEffects effects,
            bool critical,
            in AttackContext context)
        {
            if (_pool == null || action.ProjectileSprite == null)
            {
                return;
            }

            int count = context.VolleyCount > 0
                ? context.VolleyCount
                : Mathf.Max(1, action.ProjectilesPerShot + Mathf.RoundToInt(_modifiers.ExtraProjectiles));
            float spread = context.VolleyCount > 0 ? context.VolleySpread : action.SpreadDegrees;
            float baseAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            float speed = action.ProjectileSpeed * _modifiers.ProjectileSpeedMultiplier;
            float lifetime = action.ProjectileLifetime * Mathf.Max(0.01f, context.RangeMultiplier);
            float damagePerShot = damage * Mathf.Max(0f, context.VolleyDamageMultiplier);
            int bounces = context.NoWallReflection ? 0 : Mathf.RoundToInt(_modifiers.RicochetBounces);

            var options = new ProjectileOptions
            {
                PierceLimit = context.PierceLimit,
                FalloffPerHit = context.PierceFalloff,
                MinDamageMultiplier = context.PierceFloor,
                HomingHops = context.HomingHops,
                HomingSearchRadius = context.HomingRadius,
                EnemyRegistry = enemyRegistry,
                EnemyHit = context.EnemyHit,
                NoWallReflection = context.NoWallReflection,
            };

            for (int i = 0; i < count; i++)
            {
                float offset;
                if (spread >= 359f)
                {
                    // Even ring: eight bolts land exactly 45 degrees apart, including one straight ahead.
                    offset = -spread * 0.5f + i * (spread / count);
                }
                else
                {
                    offset = count > 1
                        ? Mathf.Lerp(-spread * 0.5f, spread * 0.5f, i / (float)(count - 1))
                        : 0f;
                }

                float radians = (baseAngle + offset) * Mathf.Deg2Rad;
                var shotDirection = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));

                Projectile projectile = _pool.Get();
                projectile.SetSprite(action.ProjectileSprite);
                projectile.Launch(
                    origin,
                    shotDirection,
                    speed,
                    damagePerShot,
                    lifetime,
                    gameObject,
                    bounces,
                    _modifiers.ImpactRadius,
                    enemyMask,
                    effects,
                    critical,
                    options);
            }
        }

        private int HitLine(Vector2 origin, Vector2 center, Vector2 direction, float range, float width, float damage, in HitEffects effects, bool critical, in AttackContext context)
        {
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            int count = Physics2D.OverlapBox(center, new Vector2(range, width), angle, _enemyFilter, _hits);
            return ApplyMeleeHits(count, origin, center, direction, 360f, damage, effects, critical, context);
        }

        private int HitArea(Vector2 origin, float radius, Vector2 direction, float arcDegrees, float damage, in HitEffects effects, bool critical, in AttackContext context)
        {
            // Query from the attacker so the authored range and cone share the same origin.
            int count = Physics2D.OverlapCircle(origin, radius, _enemyFilter, _hits);
            return ApplyMeleeHits(count, origin, origin, direction, arcDegrees, damage, effects, critical, context);
        }

        private int ApplyMeleeHits(int count, Vector2 origin, Vector2 center, Vector2 direction, float arcDegrees, float damage, in HitEffects effects, bool critical, in AttackContext context)
        {
            _damaged.Clear();
            int freshHits = 0;

            for (int i = 0; i < count; i++)
            {
                Collider2D hit = _hits[i];
                if (hit == null || !hit.TryGetComponent(out IDamageable damageable) || !damageable.IsAlive)
                {
                    continue;
                }

                if (arcDegrees < 359f)
                {
                    // Measure the cone from the attacker, not the query centre; otherwise a foe
                    // standing right next to the player falls behind the centre and gets skipped.
                    Vector2 offset = (Vector2)hit.transform.position - origin;
                    if (offset.sqrMagnitude > 0.0001f && Vector2.Angle(direction, offset) > arcDegrees * 0.5f)
                    {
                        continue;
                    }
                }

                if (!_damaged.Add(damageable) || (_sweeping && !_persistentHits.Add(damageable)))
                {
                    continue;
                }

                freshHits++;
                float amount = damage;
                Enemy enemy = null;
                if (hit.TryGetComponent(out enemy) && enemy.Rank == EnemyRank.Boss && effects.GuardBreak)
                {
                    // EXPERIMENT: bosses cannot be knocked back, so Guard Break pays in damage.
                    amount *= 1.25f;
                }

                // Knockback is radial: away from the attacker, not merely along the facing arrow.
                // Keep the authored facing direction for arc filtering and VFX only.
                Vector2 hitDirection = (Vector2)hit.transform.position - origin;
                if (hitDirection.sqrMagnitude < 0.0001f)
                {
                    hitDirection = direction;
                }

                hitDirection.Normalize();
                Vector2 hitPoint = hit.ClosestPoint(center);
                damageable.TakeDamage(new DamageInfo(amount, hitPoint, hitDirection, gameObject, effects, critical));
                enemy?.ApplyHitEffects(effects, hitDirection);
                if (enemy != null && context.ParallaxProfile != null && kineticTether != null)
                {
                    kineticTether.PushToRadius(
                        enemy,
                        origin,
                        context.ParallaxProfile.Radius,
                        context.ParallaxProfile.Duration);
                }

                ApplyImpact(hitPoint, damage, damageable, effects, critical, context);
            }

            return freshHits;
        }

        /// <summary>Dash damage entry point. Damage is already scaled by the Super Charge multiplier.</summary>
        public void ApplyDashHit(IDamageable target, Vector2 origin, float amount, in HitEffects effects)
        {
            if (target == null || !target.IsAlive)
            {
                return;
            }

            bool critical = false;
            float damage = playerStats != null
                ? playerStats.RollDamage(amount, out critical)
                : amount;
            bool crit = playerStats != null && critical;

            // IDamageable is implemented by Health, which shares its GameObject with Enemy. Derive
            // the enemy from the damageable component so dash hits get the same control effects as
            // melee hits without forcing the interface to expose enemy-only concepts.
            Enemy enemy = null;
            var componentTarget = target as Component;
            if (componentTarget != null)
            {
                enemy = componentTarget.GetComponent<Enemy>();
            }

            if (enemy != null && enemy.Rank == EnemyRank.Boss && effects.GuardBreak)
            {
                damage *= 1.25f;
            }

            Vector2 direction = componentTarget != null
                ? (Vector2)componentTarget.transform.position - origin
                : Vector2.right;
            if (direction.sqrMagnitude < 0.0001f)
            {
                direction = Vector2.right;
            }

            target.TakeDamage(new DamageInfo(damage, origin, direction.normalized, gameObject, effects, crit));
            enemy?.ApplyHitEffects(effects, direction.normalized);
        }

        private void ApplyImpact(Vector2 point, float damage, IDamageable primaryTarget, in HitEffects effects, bool critical, in AttackContext context)
        {
            if (_modifiers.ImpactRadius <= 0f)
            {
                return;
            }

            int count = Physics2D.OverlapCircle(point, _modifiers.ImpactRadius, _enemyFilter, _impactHits);
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = _impactHits[i];
                if (hit == null || !hit.TryGetComponent(out IDamageable damageable) || damageable == primaryTarget)
                {
                    continue;
                }

                if (!damageable.IsAlive || !_damaged.Add(damageable) ||
                    (_sweeping && !_persistentHits.Add(damageable)))
                {
                    continue;
                }

                Vector2 hitDirection = (Vector2)hit.transform.position - point;
                if (hitDirection.sqrMagnitude < 0.0001f)
                {
                    hitDirection = Vector2.up;
                }

                hitDirection.Normalize();

                float amount = damage;
                Enemy enemy = null;
                if (hit.TryGetComponent(out enemy) && enemy.Rank == EnemyRank.Boss && effects.GuardBreak)
                {
                    amount *= 1.25f;
                }

                damageable.TakeDamage(new DamageInfo(amount, point, hitDirection, gameObject, effects, critical));
                enemy?.ApplyHitEffects(effects, hitDirection);
                if (enemy != null && context.ParallaxProfile != null && kineticTether != null)
                {
                    kineticTether.PushToRadius(enemy, point, context.ParallaxProfile.Radius, context.ParallaxProfile.Duration);
                }
            }
        }

        private void ReleaseProjectile(Projectile projectile)
        {
            _pool.Release(projectile);
        }
    }
}
