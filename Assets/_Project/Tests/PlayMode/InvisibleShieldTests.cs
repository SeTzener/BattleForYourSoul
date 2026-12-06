using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using BattleForYourSoul.Combat;
using BattleForYourSoul.Enemies;
using BattleForYourSoul.Player;
using BattleForYourSoul.Progression;
using BattleForYourSoul.Superpowers;

namespace BattleForYourSoul.Tests.PlayMode
{
    /// <summary>
    /// Slice 2 invariants: Invisible Shield only reacts to hostile bolts, its pity timer is honoured,
    /// blocked bolts pay XP, and shooters are authored on stages but gated by shield ownership.
    /// </summary>
    public sealed class InvisibleShieldTests
    {
        private const int PlayerLayer = 8;
        private const int EnemyLayer = 9;
        private const int ProjectileLayer = 10;

        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private PlayModeFixtures _fixtures;

        [SetUp]
        public void SetUp()
        {
            _fixtures = new PlayModeFixtures();
        }

        [TearDown]
        public void TearDown()
        {
            _fixtures.Dispose();
        }

        [UnityTest]
        public IEnumerator ShieldDeflectsHostileBoltAndGrantsBonusXp()
        {
            TestPlayer player = CreateShieldedPlayer(1f, 4, 3f);
            EnemyProjectileController bolts = CreateEnemyProjectiles();
            GameObject shooter = CreateSource("Shooter", new Vector2(-2f, 0f));

            Assert.IsTrue(bolts.Fire(new Vector2(-1.5f, 0f), Vector2.right, 6f, 5f, 2f, shooter));

            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(player.Shield.IsActive, "Shield should be active while the profile is owned.");
            Projectile deflected = FindProjectile(projectile => projectile.IsDeflected);
            Assert.IsNotNull(deflected, "A guaranteed deflect should turn the bolt friendly.");
            Assert.IsFalse(deflected.IsHostile);
            Assert.AreEqual(3f, player.Experience.CurrentXp, 0.0001f);
            Assert.AreEqual(0, player.Shield.Misses, "A successful deflect resets the pity counter.");
        }

        [UnityTest]
        public IEnumerator PityTimerForcesDeflectAfterConfiguredMisses()
        {
            TestPlayer player = CreateShieldedPlayer(0f, 2, 1f);
            EnemyProjectileController bolts = CreateEnemyProjectiles();
            GameObject shooter = CreateSource("Shooter", new Vector2(-2f, 0f));

            bolts.Fire(new Vector2(-1.6f, 0f), Vector2.right, 4f, 5f, 2f, shooter);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(1, player.Shield.Misses, "The first bolt should miss the zero-chance roll.");
            Assert.AreEqual(0f, player.Experience.CurrentXp, 0.0001f);

            bolts.Fire(new Vector2(-1.6f, 0f), Vector2.right, 4f, 5f, 2f, shooter);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(1f, player.Experience.CurrentXp, 0.0001f, "Only the pity-deflected bolt pays XP.");
            Assert.AreEqual(0, player.Shield.Misses);
            Assert.IsNotNull(FindProjectile(projectile => projectile.IsDeflected));
        }

        [Test]
        public void ShieldGatedPlacementsSpawnOnlyWhenShieldIsOwned()
        {
            TestPlayer player = _fixtures.CreatePlayer(false);
            EnemyRegistry registry = _fixtures.CreateEnemyRegistry();
            EnemySpawner spawner = CreateSpawner(player.GameObject.transform, registry);

            EnemyDefinition shooter = _fixtures.CreateEnemyDefinition();
            StageDefinition stage = _fixtures.CreateAsset<StageDefinition>(
                ("enemyPlacements", new[]
                {
                    CreatePlacement(shooter, new Vector2(2f, 0f), true),
                }));

            spawner.Configure(stage, 1, null, false);
            Assert.AreEqual(0, spawner.Remaining, "Unowned shield shooters must stay off the map.");

            spawner.Configure(stage, 1, null, true);
            Assert.AreEqual(1, spawner.Remaining, "Owning the shield should unlock shooter counterplay.");
        }

        [UnityTest]
        public IEnumerator ShooterBoltDamagesPlayer()
        {
            TestPlayer player = _fixtures.CreatePlayer(false);
            EnemyProjectileController bolts = CreateEnemyProjectiles();
            EnemyRegistry registry = _fixtures.CreateEnemyRegistry();

            EnemyDefinition shooter = _fixtures.CreateAsset<EnemyDefinition>(
                ("rank", EnemyRank.Foe),
                ("maxHealth", 100f),
                ("moveSpeed", 0f),
                ("aggroRadius", 10f),
                ("colliderRadius", 0.3f),
                ("canShoot", true),
                ("shootInterval", 0.1f),
                ("shootRange", 10f),
                ("shotDamage", 4f),
                ("shotSpeed", 8f),
                ("shotLifetime", 2f));

            _fixtures.CreateEnemy(
                "Shooter",
                new Vector2(3f, 0f),
                registry,
                player.GameObject.transform,
                definition: shooter,
                projectiles: bolts);

            yield return new WaitForSeconds(1f);

            Assert.Less(player.Health.Current, player.Health.Max, "A shooter's hostile bolt should reach the player.");
        }

        private TestPlayer CreateShieldedPlayer(float chance, int pity, float blockedXp)
        {
            PowerBehaviorDefinition profile = _fixtures.CreateBehavior(
                PowerBehaviorKind.InvisibleShield,
                ("radius", 2f),
                ("deflectChance", chance),
                ("pityThreshold", pity),
                ("blockedXp", blockedXp));
            SuperpowerDefinition equipped = _fixtures.CreateAsset<SuperpowerDefinition>(("id", "shield-test"));
            UpgradeDefinition upgrade = _fixtures.CreateBehaviorUpgrade(
                "invisible-shield", equipped, SuperpowerUpgradeBehavior.InvisibleShield, profile);
            RunUpgradeState run = _fixtures.CreateRunUpgrades(upgrade);

            TestPlayer player = _fixtures.CreatePlayer(
                false,
                equippedDefinition: equipped,
                runUpgrades: run,
                withShield: true,
                projectileMask: (LayerMask)(1 << ProjectileLayer),
                shieldEnemyMask: (LayerMask)(1 << EnemyLayer));

            Assert.IsTrue(player.Stats.CurrentModifiers.HasBehavior(PowerBehaviorFlags.InvisibleShield),
                "Test setup should aggregate the shield flag.");
            Assert.IsNotNull(player.Stats.CurrentModifiers.GetBehavior(PowerBehaviorKind.InvisibleShield),
                "Test setup should aggregate the shield profile.");
            return player;
        }

        private EnemyProjectileController CreateEnemyProjectiles()
        {
            Projectile prefab = _fixtures.CreateProjectilePrefab();
            GameObject go = _fixtures.NewObject("Enemy Projectiles");
            EnemyProjectileController controller = go.AddComponent<EnemyProjectileController>();
            PlayModeFixtures.SetField(controller, "projectilePrefab", prefab);
            PlayModeFixtures.SetField(controller, "playerMask", (LayerMask)(1 << PlayerLayer));
            PlayModeFixtures.SetField(controller, "enemyMask", (LayerMask)(1 << EnemyLayer));
            PlayModeFixtures.SetField(controller, "prewarmCount", 0);
            _fixtures.Activate(go);
            return controller;
        }

        private GameObject CreateSource(string name, Vector2 position)
        {
            GameObject go = _fixtures.NewObject(name);
            go.layer = EnemyLayer;
            go.transform.position = new Vector3(position.x, position.y, 0f);
            _fixtures.Activate(go);
            return go;
        }

        private EnemySpawner CreateSpawner(Transform target, EnemyRegistry registry)
        {
            GameObject prefabGo = _fixtures.NewObject("Enemy Prefab");
            prefabGo.layer = EnemyLayer;
            prefabGo.AddComponent<Rigidbody2D>();
            CircleCollider2D collider = prefabGo.AddComponent<CircleCollider2D>();
            Health health = prefabGo.AddComponent<Health>();
            Enemy prefab = prefabGo.AddComponent<Enemy>();
            PlayModeFixtures.SetField(prefab, "health", health);
            PlayModeFixtures.SetField(prefab, "bodyCollider", collider);

            GameObject go = _fixtures.NewObject("Enemy Spawner");
            EnemySpawner spawner = go.AddComponent<EnemySpawner>();
            PlayModeFixtures.SetField(spawner, "enemyPrefab", prefab);
            PlayModeFixtures.SetField(spawner, "definition", _fixtures.CreateEnemyDefinition());
            PlayModeFixtures.SetField(spawner, "registry", registry);
            PlayModeFixtures.SetField(spawner, "target", target);
            _fixtures.Activate(go);
            return spawner;
        }

        private static EnemyPlacement CreatePlacement(EnemyDefinition enemy, Vector2 position, bool requiresShield)
        {
            object boxed = new EnemyPlacement();
            System.Type type = typeof(EnemyPlacement);
            type.GetField("enemy", Fields)!.SetValue(boxed, enemy);
            type.GetField("position", Fields)!.SetValue(boxed, position);
            type.GetField("requiresInvisibleShield", Fields)!.SetValue(boxed, requiresShield);
            return (EnemyPlacement)boxed;
        }

        private static Projectile FindProjectile(System.Func<Projectile, bool> predicate)
        {
            Projectile[] projectiles = Object.FindObjectsByType<Projectile>();
            for (int i = 0; i < projectiles.Length; i++)
            {
                if (predicate(projectiles[i]))
                {
                    return projectiles[i];
                }
            }

            return null;
        }
    }
}
