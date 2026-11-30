using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using BattleForYourSoul.Combat;
using BattleForYourSoul.Enemies;
using BattleForYourSoul.Player;
using BattleForYourSoul.Progression;
using BattleForYourSoul.Superpowers;
using BattleForYourSoul.VFX;

namespace BattleForYourSoul.Tests.PlayMode
{
    /// <summary>
    /// Minimal object and asset factory for mechanics tests. Objects start inactive so every
    /// serialized field can be set before Awake runs, then one Activate call starts the component
    /// with the intended configuration. Nothing here loads the generated game scene.
    /// </summary>
    internal sealed class PlayModeFixtures : IDisposable
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<ScriptableObject> _assets = new List<ScriptableObject>();
        private readonly List<UnityEngine.Object> _extraObjects = new List<UnityEngine.Object>();

        public GameObject NewObject(string name)
        {
            GameObject go = new GameObject(name);
            go.SetActive(false);
            _objects.Add(go);
            return go;
        }

        public void Activate(GameObject go)
        {
            go.SetActive(true);
        }

        public Canvas NewCanvas()
        {
            GameObject go = new GameObject("Canvas", typeof(Canvas));
            _objects.Add(go);
            return go.GetComponent<Canvas>();
        }

        public Image NewImage(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            _objects.Add(go);
            return go.GetComponent<Image>();
        }

        public T CreateAsset<T>(params (string Name, object Value)[] fields) where T : ScriptableObject
        {
            T asset = ScriptableObject.CreateInstance<T>();
            _assets.Add(asset);
            foreach ((string name, object value) in fields)
            {
                SetField(asset, name, value);
            }

            return asset;
        }

        public Sprite CreateSprite(string name)
        {
            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            _extraObjects.Add(texture);

            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            sprite.name = name;
            _extraObjects.Add(sprite);
            return sprite;
        }

        public SuperpowerActionDefinition CreateSuperpowerAction(
            SuperpowerAttackShape shape,
            float cooldown = 0.4f,
            float damage = 5f,
            float range = 3f,
            float arcDegrees = 90f,
            float lineWidth = 0.4f,
            int projectilesPerShot = 1,
            float spreadDegrees = 0f,
            float projectileSpeed = 10f,
            float projectileLifetime = 0.5f,
            Sprite projectileSprite = null,
            Sprite hitVfxSprite = null,
            Color? hitVfxColor = null,
            float hitVfxSize = 1f,
            float hitVfxDuration = 0.2f,
            float hitVfxSweep = 0f)
        {
            return CreateAsset<SuperpowerActionDefinition>(
                ("shape", shape),
                ("cooldown", cooldown),
                ("damage", damage),
                ("range", range),
                ("arcDegrees", arcDegrees),
                ("lineWidth", lineWidth),
                ("projectilesPerShot", projectilesPerShot),
                ("spreadDegrees", spreadDegrees),
                ("projectileSpeed", projectileSpeed),
                ("projectileLifetime", projectileLifetime),
                ("projectileSprite", projectileSprite),
                ("hitVfxSprite", hitVfxSprite),
                ("hitVfxColor", hitVfxColor ?? Color.white),
                ("hitVfxSize", hitVfxSize),
                ("hitVfxDuration", hitVfxDuration),
                ("hitVfxSweep", hitVfxSweep));
        }

        public SuperpowerDefinition CreateSuperpower(
            SuperpowerActionDefinition primary,
            SuperpowerActionDefinition special = null,
            string id = "test")
        {
            return CreateAsset<SuperpowerDefinition>(
                ("id", id),
                ("primaryAction", primary),
                ("specialAction", special));
        }

        public PowerBehaviorDefinition CreateBehavior(
            PowerBehaviorKind kind,
            params (string Name, object Value)[] fields)
        {
            var seed = new List<(string Name, object Value)>
            {
                ("id", kind.ToString()),
                ("kind", kind),
            };
            seed.AddRange(fields);
            return CreateAsset<PowerBehaviorDefinition>(seed.ToArray());
        }

        public EnemyDefinition CreateEnemyDefinition(
            EnemyRank rank = EnemyRank.Foe,
            float maxHealth = 100f,
            float moveSpeed = 0f,
            float aggroRadius = 0f,
            float colliderRadius = 0.3f)
        {
            return CreateAsset<EnemyDefinition>(
                ("rank", rank),
                ("maxHealth", maxHealth),
                ("moveSpeed", moveSpeed),
                ("aggroRadius", aggroRadius),
                ("colliderRadius", colliderRadius));
        }

        public EnemyRegistry CreateEnemyRegistry()
        {
            GameObject go = NewObject("Enemy Registry");
            EnemyRegistry registry = go.AddComponent<EnemyRegistry>();
            Activate(go);
            return registry;
        }

        public RunUpgradeState CreateRunUpgrades(params UpgradeDefinition[] taken)
        {
            GameObject go = NewObject("Run Upgrades");
            RunUpgradeState state = go.AddComponent<RunUpgradeState>();
            for (int i = 0; i < taken.Length; i++)
            {
                state.MarkTaken(taken[i]);
            }

            Activate(go);
            return state;
        }

        public UpgradeDefinition CreateBehaviorUpgrade(
            string id,
            SuperpowerDefinition superpower,
            SuperpowerUpgradeBehavior behavior,
            PowerBehaviorDefinition profile,
            UpgradeSource source = UpgradeSource.StageClear,
            params (string Name, object Value)[] fields)
        {
            var seed = new List<(string Name, object Value)>
            {
                ("id", id),
                ("source", source),
                ("superpowerFilter", superpower != null ? new[] { superpower } : new SuperpowerDefinition[0]),
                ("maxStacks", 1),
                ("behavior", behavior),
                ("behaviorProfile", profile),
            };
            seed.AddRange(fields);
            return CreateAsset<UpgradeDefinition>(seed.ToArray());
        }

        /// <summary>Creates an initialized non-boss or boss body in the registry.</summary>
        public Enemy CreateEnemy(
            string name,
            Vector2 position,
            EnemyRegistry registry,
            Transform target,
            EnemyRank rank = EnemyRank.Foe,
            float maxHealth = 100f,
            float colliderRadius = 0.3f,
            EnemyDefinition definition = null,
            EnemyProjectileController projectiles = null)
        {
            GameObject go = NewObject(name);
            go.layer = LayerMask.NameToLayer("Enemy");
            go.transform.position = new Vector3(position.x, position.y, 0f);

            Rigidbody2D body = go.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Dynamic;
            body.gravityScale = 0f;

            CircleCollider2D collider = go.AddComponent<CircleCollider2D>();
            collider.radius = colliderRadius;

            Health health = go.AddComponent<Health>();
            SetField(health, "maxHealth", maxHealth);

            Enemy enemy = go.AddComponent<Enemy>();
            SetField(enemy, "health", health);
            SetField(enemy, "bodyCollider", collider);

            Activate(go);
            enemy.ConfigureProjectiles(projectiles);
            enemy.Initialize(
                definition ?? CreateEnemyDefinition(rank, maxHealth, colliderRadius: colliderRadius),
                1,
                null,
                target,
                registry);

            Physics2D.SyncTransforms();
            return enemy;
        }

        /// <summary>Static geometry for projectile reflection tests.</summary>
        public Collider2D CreateWall(string name, Vector2 position, Vector2 size)
        {
            GameObject go = NewObject(name);
            go.transform.position = new Vector3(position.x, position.y, 0f);
            BoxCollider2D collider = go.AddComponent<BoxCollider2D>();
            collider.size = size;
            Activate(go);
            Physics2D.SyncTransforms();
            return collider;
        }

        public Health CreateTarget(string name, Vector2 position, int layer, float maxHealth = 100f, float radius = 0.5f)
        {
            GameObject go = NewObject(name);
            go.layer = layer;
            go.transform.position = new Vector3(position.x, position.y, 0f);
            CircleCollider2D collider = go.AddComponent<CircleCollider2D>();
            collider.radius = radius;

            Health health = go.AddComponent<Health>();
            SetField(health, "maxHealth", maxHealth);
            Activate(go);
            return health;
        }

        public Projectile CreateProjectilePrefab()
        {
            GameObject prefab = NewObject("ProjectilePrefab");
            prefab.layer = LayerMask.NameToLayer("Projectile");
            Rigidbody2D body = prefab.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            CircleCollider2D collider = prefab.AddComponent<CircleCollider2D>();
            collider.isTrigger = true;
            collider.radius = 0.12f;
            prefab.AddComponent<SpriteRenderer>();
            return prefab.AddComponent<Projectile>();
        }

        public AttackVfx CreateVfxPrefab(float growth = 1.5f)
        {
            GameObject prefab = NewObject("VfxPrefab");
            prefab.AddComponent<SpriteRenderer>();
            AttackVfx vfx = prefab.AddComponent<AttackVfx>();
            SetField(vfx, "growth", growth);
            return vfx;
        }

        /// <summary>
        /// Builds a player with only the components a mechanics test needs. Everything is configured
        /// before activation so Awake sees the intended values.
        /// </summary>
        public TestPlayer CreatePlayer(
            bool withSuperpower,
            float maxHealth = 100f,
            float dashCooldown = 5f,
            float dashDuration = 0.05f,
            float dashGrace = 0.1f,
            LayerMask enemyMask = default,
            AttackVfx vfxPrefab = null,
            int prewarmCount = 0,
            SuperpowerDefinition equippedDefinition = null,
            EnemyRegistry enemyRegistry = null,
            RunUpgradeState runUpgrades = null,
            PowerBehaviorDefinition tetherProfile = null,
            bool withShield = false,
            Experience experience = null,
            LayerMask projectileMask = default,
            LayerMask shieldEnemyMask = default)
        {
            GameObject go = NewObject("Player");
            go.layer = LayerMask.NameToLayer("Player");
            Rigidbody2D body = go.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            Collider2D collider = go.AddComponent<CircleCollider2D>();

            Health health = go.AddComponent<Health>();
            SetField(health, "maxHealth", maxHealth);

            PlayerMovement movement = go.AddComponent<PlayerMovement>();
            TestPlayerInput input = go.AddComponent<TestPlayerInput>();

            PlayerDash dash = go.AddComponent<PlayerDash>();
            SetField(dash, "bodyCollider", collider);
            SetField(dash, "health", health);
            SetField(dash, "dashCooldown", dashCooldown);
            SetField(dash, "dashDuration", dashDuration);
            SetField(dash, "invulnerabilityGrace", dashGrace);
            if (enemyRegistry != null)
            {
                SetField(dash, "enemyRegistry", enemyRegistry);
            }

            StealthController stealth = go.AddComponent<StealthController>();
            KineticTether tether = go.AddComponent<KineticTether>();
            if (enemyRegistry != null)
            {
                SetField(stealth, "enemyRegistry", enemyRegistry);
            }

            if (runUpgrades == null)
            {
                runUpgrades = go.AddComponent<RunUpgradeState>();
            }

            SuperpowerController superpower = null;
            if (withSuperpower)
            {
                Projectile projectile = CreateProjectilePrefab();

                superpower = go.AddComponent<SuperpowerController>();
                SetField(superpower, "projectilePrefab", projectile);
                SetField(superpower, "enemyMask", enemyMask);
                SetField(superpower, "attackVfxPrefab", vfxPrefab);
                SetField(superpower, "prewarmCount", prewarmCount);
                SetField(superpower, "maxPoolSize", 16);
                SetField(superpower, "movement", movement);
                SetField(superpower, "enemyRegistry", enemyRegistry);
                SetField(superpower, "dash", dash);
                SetField(superpower, "stealth", stealth);
                SetField(superpower, "kineticTether", tether);
                SetField(superpower, "tetherProfile", tetherProfile);
                if (equippedDefinition != null)
                {
                    SetField(superpower, "definition", equippedDefinition);
                }
            }

            PlayerStats stats = go.AddComponent<PlayerStats>();
            SetField(stats, "health", health);
            SetField(stats, "movement", movement);
            SetField(stats, "dash", dash);
            SetField(stats, "runUpgrades", runUpgrades);
            SetField(stats, "_equipped", equippedDefinition);
            if (superpower != null)
            {
                SetField(stats, "superpower", superpower);
            }

            InvisibleShieldController shield = null;
            if (withShield)
            {
                if (experience == null)
                {
                    experience = go.AddComponent<Experience>();
                }

                shield = go.AddComponent<InvisibleShieldController>();
                SetField(shield, "stats", stats);
                SetField(shield, "experience", experience);
                SetField(shield, "projectileMask", projectileMask);
                SetField(shield, "enemyMask", shieldEnemyMask);
            }

            Activate(go);
            return new TestPlayer(
                go, health, superpower, movement, dash, stats, input, stealth, tether, runUpgrades, shield, experience);
        }

        public static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, Fields);
            if (field == null)
            {
                throw new InvalidOperationException($"Field {name} was not found on {target.GetType().Name}.");
            }

            field.SetValue(target, value);
        }

        public static T GetField<T>(object target, string name)
        {
            FieldInfo field = target.GetType().GetField(name, Fields);
            if (field == null)
            {
                throw new InvalidOperationException($"Field {name} was not found on {target.GetType().Name}.");
            }

            return (T)field.GetValue(target);
        }

        public void Dispose()
        {
            for (int i = 0; i < _objects.Count; i++)
            {
                if (_objects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_objects[i]);
                }
            }

            for (int i = 0; i < _assets.Count; i++)
            {
                if (_assets[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_assets[i]);
                }
            }

            for (int i = 0; i < _extraObjects.Count; i++)
            {
                if (_extraObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_extraObjects[i]);
                }
            }

            _objects.Clear();
            _assets.Clear();
            _extraObjects.Clear();
        }
    }

    internal sealed class TestPlayer
    {
        public TestPlayer(
            GameObject gameObject,
            Health health,
            SuperpowerController superpower,
            PlayerMovement movement,
            PlayerDash dash,
            PlayerStats stats,
            TestPlayerInput input,
            StealthController stealth,
            KineticTether tether,
            RunUpgradeState runUpgrades,
            InvisibleShieldController shield = null,
            Experience experience = null)
        {
            GameObject = gameObject;
            Health = health;
            Superpower = superpower;
            Movement = movement;
            Dash = dash;
            Stats = stats;
            Input = input;
            Stealth = stealth;
            Tether = tether;
            RunUpgrades = runUpgrades;
            Shield = shield;
            Experience = experience;
        }

        public GameObject GameObject { get; }
        public Health Health { get; }
        public SuperpowerController Superpower { get; }
        public PlayerMovement Movement { get; }
        public PlayerDash Dash { get; }
        public PlayerStats Stats { get; }
        public TestPlayerInput Input { get; }
        public StealthController Stealth { get; }
        public KineticTether Tether { get; }
        public RunUpgradeState RunUpgrades { get; }
        public InvisibleShieldController Shield { get; }
        public Experience Experience { get; }
    }

    /// <summary>A gameplay input source the tests can trigger without touching the Input System.</summary>
    internal sealed class TestPlayerInput : MonoBehaviour, IPlayerInput
    {
        public Vector2 Move { get; set; }

        public bool DashHeld { get; set; }

        public event Action DashPressed;
        public event Action DashReleased;

        public void PressDash()
        {
            DashHeld = true;
            DashPressed?.Invoke();
        }

        public void ReleaseDash()
        {
            DashHeld = false;
            DashReleased?.Invoke();
        }
    }
}
