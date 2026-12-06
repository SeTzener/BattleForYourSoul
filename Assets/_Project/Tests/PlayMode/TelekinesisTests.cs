using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using BattleForYourSoul.Combat;
using BattleForYourSoul.Enemies;
using BattleForYourSoul.Infrastructure;
using BattleForYourSoul.Progression;
using BattleForYourSoul.Superpowers;

namespace BattleForYourSoul.Tests.PlayMode
{
    /// <summary>
    /// Telekinesis-specific invariants. The rig uses the real projectile/enemy components but no
    /// generated scene, so every behaviour profile is injected explicitly and the tests stay stable
    /// when the authored tuning assets change.
    /// </summary>
    public sealed class TelekinesisTests
    {
        private const int EnemyLayer = 9;

        private PlayModeFixtures _fixtures;
        private float _previousTimeScale;

        [SetUp]
        public void SetUp()
        {
            _fixtures = new PlayModeFixtures();
            _previousTimeScale = Time.timeScale;
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = _previousTimeScale;
            _fixtures.Dispose();
        }

        [UnityTest]
        public IEnumerator ThoughtBoltPullsFoeToStandoffThenReleases()
        {
            TelekinesisRig rig = CreateRig();
            Enemy foe = CreateEnemy("Foe", new Vector2(4f, 0f), rig);

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUsePrimary();
            yield return new WaitForSeconds(0.5f);

            Assert.AreEqual(98f, foe.Health.Current, 0.0001f);
            Assert.IsTrue(foe.IsExternallyControlled, "The thought bolt should lease the foe for a pull.");

            yield return new WaitForSeconds(1.3f);

            Assert.IsFalse(foe.IsExternallyControlled, "The lease must expire instead of owning the foe forever.");
            float distance = Vector2.Distance(foe.transform.position, rig.Player.GameObject.transform.position);
            Assert.That(distance, Is.EqualTo(2.2f).Within(0.25f));
        }

        [UnityTest]
        public IEnumerator BossTakesThoughtBoltDamageButIgnoresTether()
        {
            TelekinesisRig rig = CreateRig();
            Enemy boss = CreateEnemy("Boss", new Vector2(3f, 0f), rig, EnemyRank.Boss);

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUsePrimary();
            yield return new WaitForSeconds(0.5f);

            Assert.AreEqual(98f, boss.Health.Current, 0.0001f);
            Assert.IsFalse(boss.IsExternallyControlled, "Bosses resist every external control lease.");
        }

        [UnityTest]
        public IEnumerator MultiShotFiresThreeBoltsAtFullDamage()
        {
            PowerBehaviorDefinition multi = _fixtures.CreateBehavior(
                PowerBehaviorKind.MultiShot,
                ("projectileCount", 3),
                ("spreadDegrees", 45f),
                ("volleyDamageMultiplier", 1f));
            UpgradeDefinition upgrade = CreateUpgrade("multi-shot", PowerBehaviorKind.MultiShot, multi);
            TelekinesisRig rig = CreateRig(upgrade);

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUsePrimary();
            yield return null;

            Assert.AreEqual(3, ActiveShotCount(rig.Player));
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(2f, ShotDamage(rig.Player, i), 0.0001f);
            }

            float firstAngle = ShotAngle(rig.Player, 0);
            float lastAngle = ShotAngle(rig.Player, 2);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(firstAngle, lastAngle)), Is.EqualTo(45f).Within(1f));
        }

        [UnityTest]
        public IEnumerator VolleyStaysInWorldSpaceWhenPlayerMoves()
        {
            PowerBehaviorDefinition multi = _fixtures.CreateBehavior(
                PowerBehaviorKind.MultiShot,
                ("projectileCount", 3),
                ("spreadDegrees", 45f),
                ("volleyDamageMultiplier", 1f));
            TelekinesisRig rig = CreateRig(CreateUpgrade("multi-shot", PowerBehaviorKind.MultiShot, multi));

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUsePrimary();
            yield return null;

            Transform root = FindPoolRoot(rig.Player);
            Assert.That(root, Is.Not.Null);
            Assert.IsNull(root.parent, "In-flight bolts must not inherit the player's transform.");

            Vector3[] before = { ShotPosition(rig.Player, 0), ShotPosition(rig.Player, 1), ShotPosition(rig.Player, 2) };
            float[] beforeAngles = { ShotAngle(rig.Player, 0), ShotAngle(rig.Player, 1), ShotAngle(rig.Player, 2) };

            rig.Player.Movement.TeleportTo(new Vector2(0f, 4f));
            Physics2D.SyncTransforms();

            for (int i = 0; i < before.Length; i++)
            {
                Assert.That(Vector3.Distance(before[i], ShotPosition(rig.Player, i)), Is.LessThan(0.001f),
                    "Moving the player must not drag a launched bolt.");
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(beforeAngles[i], ShotAngle(rig.Player, i))), Is.LessThan(1f));
            }
        }

        [UnityTest]
        public IEnumerator HyperShotReplacesMultiShotWithEightLowerDamageBolts()
        {
            PowerBehaviorDefinition multi = _fixtures.CreateBehavior(
                PowerBehaviorKind.MultiShot, ("projectileCount", 3), ("spreadDegrees", 45f));
            PowerBehaviorDefinition hyper = _fixtures.CreateBehavior(
                PowerBehaviorKind.HyperShot,
                ("projectileCount", 8),
                ("spreadDegrees", 360f),
                ("volleyDamageMultiplier", 0.6f));
            UpgradeDefinition multiUpgrade = CreateUpgrade("multi-shot", PowerBehaviorKind.MultiShot, multi);
            UpgradeDefinition hyperUpgrade = CreateUpgrade("hyper-shot", PowerBehaviorKind.HyperShot, hyper);
            TelekinesisRig rig = CreateRig(multiUpgrade, hyperUpgrade);

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUsePrimary();
            yield return null;

            Assert.AreEqual(8, ActiveShotCount(rig.Player));
            for (int i = 0; i < 8; i++)
            {
                Assert.AreEqual(1.2f, ShotDamage(rig.Player, i), 0.0001f);
            }

            Assert.That(
                Mathf.Abs(Mathf.DeltaAngle(ShotAngle(rig.Player, 0), ShotAngle(rig.Player, 1))),
                Is.EqualTo(45f).Within(1f));
        }

        [UnityTest]
        public IEnumerator HyperShotWithHomingChainKeepsRingBeforeFirstHit()
        {
            PowerBehaviorDefinition multi = _fixtures.CreateBehavior(
                PowerBehaviorKind.MultiShot, ("projectileCount", 3), ("spreadDegrees", 45f));
            PowerBehaviorDefinition hyper = _fixtures.CreateBehavior(
                PowerBehaviorKind.HyperShot,
                ("projectileCount", 8),
                ("spreadDegrees", 360f),
                ("volleyDamageMultiplier", 0.6f));
            PowerBehaviorDefinition chain = _fixtures.CreateBehavior(
                PowerBehaviorKind.HomingChain,
                ("maxHops", 2),
                ("searchRadius", 5f),
                ("falloffPerHit", 0.1f));
            TelekinesisRig rig = CreateRig(
                CreateUpgrade("multi-shot", PowerBehaviorKind.MultiShot, multi),
                CreateUpgrade("hyper-shot", PowerBehaviorKind.HyperShot, hyper),
                CreateUpgrade("homing-chain", PowerBehaviorKind.HomingChain, chain));

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUsePrimary();
            yield return null;

            float[] launchAngles = new float[8];
            for (int i = 0; i < launchAngles.Length; i++)
            {
                launchAngles[i] = ShotAngle(rig.Player, i);
            }

            yield return new WaitForSeconds(0.2f);

            Assert.AreEqual(8, ActiveShotCount(rig.Player), "No target has been hit yet, so the whole ring survives.");
            for (int i = 0; i < launchAngles.Length; i++)
            {
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(launchAngles[i], ShotAngle(rig.Player, i))), Is.LessThan(1f),
                    "Homing Chain must not steer a bolt before its first hit.");
            }

            Assert.That(
                Mathf.Abs(Mathf.DeltaAngle(ShotAngle(rig.Player, 0), ShotAngle(rig.Player, 1))),
                Is.EqualTo(45f).Within(1f));
        }

        [UnityTest]
        public IEnumerator MindPierceChargesDamageRangeAndFallsOffPerEnemy()
        {
            PowerBehaviorDefinition pierce = _fixtures.CreateBehavior(
                PowerBehaviorKind.MindPierce,
                ("chargeDuration", 0.2f),
                ("minMultiplier", 0.5f),
                ("maxMultiplier", 1.5f),
                ("falloffPerHit", 0.1f),
                ("minDamageMultiplier", 0.5f),
                ("pierceCount", 3));
            UpgradeDefinition upgrade = CreateUpgrade("mind-pierce", PowerBehaviorKind.MindPierce, pierce);
            TelekinesisRig rig = CreateRig(4f, upgrade);
            Enemy first = CreateEnemy("First", new Vector2(1.6f, 0f), rig);
            Enemy second = CreateEnemy("Second", new Vector2(2.6f, 0f), rig);
            Enemy third = CreateEnemy("Third", new Vector2(3.6f, 0f), rig);

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUsePrimary();
            Assert.AreEqual(0, ActiveShotCount(rig.Player), "A held primary starts a charge, not an attack.");

            yield return new WaitForSeconds(0.25f);

            LineRenderer preview = PlayModeFixtures.GetField<LineRenderer>(rig.Player.Superpower, "chargePreview");
            Assert.IsNotNull(preview);
            Assert.IsTrue(preview.enabled);
            float previewRange = Vector2.Distance(preview.GetPosition(0), preview.GetPosition(1));
            Assert.That(previewRange, Is.EqualTo(12f).Within(0.3f), "Full charge should show 150% of the 8-unit range.");

            rig.Player.Superpower.ReleasePrimary();
            Assert.AreEqual(1, ActiveShotCount(rig.Player));
            Assert.AreEqual(6f, ShotDamage(rig.Player, 0), 0.0001f);

            yield return new WaitForSeconds(0.5f);

            Assert.AreEqual(94f, first.Health.Current, 0.0001f);
            Assert.AreEqual(94.6f, second.Health.Current, 0.0001f, "Second hit loses 10%.");
            Assert.AreEqual(95.14f, third.Health.Current, 0.0001f, "Falloff compounds per extra enemy.");
        }

        [UnityTest]
        public IEnumerator ThoughtBoltAimAssistHitsAnOffAxisFoe()
        {
            TelekinesisRig rig = CreateRig();
            Enemy foe = CreateEnemy("Foe", new Vector2(4f, 1.2f), rig);

            yield return FaceRight(rig.Player);
            Physics2D.SyncTransforms();

            rig.Player.Superpower.TryUsePrimary();
            yield return new WaitForSeconds(0.8f);

            Assert.Less(
                foe.Health.Current,
                100f,
                "A foe inside the assist cone should be hit without manually aiming at it.");
        }

        [UnityTest]
        public IEnumerator MindPierceAssistsThenLocksAimWhenChargeStarts()
        {
            PowerBehaviorDefinition pierce = _fixtures.CreateBehavior(
                PowerBehaviorKind.MindPierce,
                ("chargeDuration", 0.2f),
                ("minMultiplier", 0.5f),
                ("maxMultiplier", 1.5f),
                ("pierceCount", 3));
            TelekinesisRig rig = CreateRig(4f, CreateUpgrade("mind-pierce", PowerBehaviorKind.MindPierce, pierce));
            CreateEnemy("Foe", new Vector2(4f, 1.2f), rig);

            yield return FaceRight(rig.Player);
            Physics2D.SyncTransforms();

            rig.Player.Superpower.TryUsePrimary();
            LineRenderer preview = PlayModeFixtures.GetField<LineRenderer>(rig.Player.Superpower, "chargePreview");
            Assert.IsNotNull(preview);
            Vector2 lockedDirection = ((Vector2)preview.GetPosition(1) - (Vector2)preview.GetPosition(0)).normalized;
            Assert.That(Vector2.Angle(Vector2.right, lockedDirection), Is.GreaterThan(5f),
                "The charged preview should already include launch assist.");

            rig.Player.Input.Move = Vector2.up;
            yield return null;
            rig.Player.Input.Move = Vector2.zero;

            Vector2 afterTurn = ((Vector2)preview.GetPosition(1) - (Vector2)preview.GetPosition(0)).normalized;
            Assert.That(Vector2.Distance(lockedDirection, afterTurn), Is.LessThan(0.01f),
                "Turning while charging must not rotate the locked preview.");

            rig.Player.Superpower.ReleasePrimary();
            Assert.AreEqual(1, ActiveShotCount(rig.Player));
            Vector2 shotDirection = ShotVelocity(rig.Player, 0).normalized;
            Assert.That(Vector2.Distance(lockedDirection, shotDirection), Is.LessThan(0.02f),
                "The released bolt must keep the aim committed when the charge began.");
        }

        [UnityTest]
        public IEnumerator HomingChainHitsNextFoeWithLossThenExpires()
        {
            PowerBehaviorDefinition chain = _fixtures.CreateBehavior(
                PowerBehaviorKind.HomingChain,
                ("maxHops", 2),
                ("searchRadius", 5f),
                ("falloffPerHit", 0.1f),
                ("minDamageMultiplier", 0.5f));
            UpgradeDefinition upgrade = CreateUpgrade("homing-chain", PowerBehaviorKind.HomingChain, chain);
            TelekinesisRig rig = CreateRig(upgrade);
            Enemy first = CreateEnemy("First", new Vector2(2.5f, 0f), rig);
            Enemy second = CreateEnemy("Second", new Vector2(4.5f, 1f), rig);

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUsePrimary();
            yield return new WaitForSeconds(0.8f);

            Assert.AreEqual(98f, first.Health.Current, 0.0001f);
            Assert.AreEqual(98.2f, second.Health.Current, 0.0001f, "The hop loses 10% damage.");
            Assert.AreEqual(0, ActiveShotCount(rig.Player), "No next foe in range should expire the bolt.");
        }

        [UnityTest]
        public IEnumerator TelekinesisBoltExpiresOnWallButRicochetBoltReflects()
        {
            _fixtures.CreateWall("Wall", new Vector2(2f, 0f), new Vector2(0.5f, 3f));

            (Projectile telekinesisBolt, System.Func<int> telekinesisReleases) = LaunchAtWall(noWallReflection: true);
            (Projectile ricochetBolt, System.Func<int> ricochetReleases) = LaunchAtWall(noWallReflection: false);

            yield return new WaitForSeconds(0.35f);

            Assert.AreEqual(1, telekinesisReleases(), "Telekinesis bolts must die on geometry.");
            Assert.IsFalse(telekinesisBolt.gameObject.activeSelf);
            Assert.AreEqual(0, ricochetReleases(), "Bow-style bolts keep their geometry reflection.");
            Assert.IsTrue(ricochetBolt.gameObject.activeSelf);
            Assert.That(ricochetBolt.GetComponent<Rigidbody2D>().linearVelocity.x, Is.LessThan(0f));
        }

        [UnityTest]
        public IEnumerator ParallaxWaveExtendsPsiSlashAndFansFoesButNotBosses()
        {
            PowerBehaviorDefinition parallax = _fixtures.CreateBehavior(
                PowerBehaviorKind.ParallaxWave,
                ("duration", 0.5f),
                ("rangeBonus", 0.5f),
                ("radius", 2.1f));
            UpgradeDefinition upgrade = CreateUpgrade("parallax-wave", PowerBehaviorKind.ParallaxWave, parallax);
            TelekinesisRig rig = CreateRig(upgrade);
            Enemy foe = CreateEnemy("Foe", new Vector2(3f, 0f), rig);
            Enemy boss = CreateEnemy("Boss", new Vector2(1.8f, 0.3f), rig, EnemyRank.Boss);

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUseSpecial();
            yield return null;

            Assert.AreEqual(97f, foe.Health.Current, 0.0001f, "Range bonus should reach beyond the base 2.4 cone.");
            Assert.IsTrue(foe.IsExternallyControlled);
            Vector2 fanTarget = PlayModeFixtures.GetField<Vector2>(foe, "_controlTarget");
            Assert.That(fanTarget.magnitude, Is.EqualTo(2.1f).Within(0.05f));

            Assert.AreEqual(97f, boss.Health.Current, 0.0001f);
            Assert.IsFalse(boss.IsExternallyControlled, "Bosses resist Parallax's displacement.");
        }

        [UnityTest]
        public IEnumerator PsiSlashReaches2_4UnitsButNotBeyond()
        {
            TelekinesisRig rig = CreateRig();
            Enemy inRange = CreateEnemy("InRange", new Vector2(2.2f, 0f), rig);
            Enemy outOfRange = CreateEnemy("OutOfRange", new Vector2(2.8f, 0f), rig);

            yield return FaceRight(rig.Player);

            rig.Player.Superpower.TryUseSpecial();
            yield return null;

            Assert.AreEqual(97f, inRange.Health.Current, 0.0001f);
            Assert.AreEqual(100f, outOfRange.Health.Current, 0.0001f);
        }

        [UnityTest]
        public IEnumerator StealthBreaksOnAttackGrantsAmbushAndLaterReturnsThroughIdleInvisibility()
        {
            PowerBehaviorDefinition vanishing = _fixtures.CreateBehavior(
                PowerBehaviorKind.Vanishing, ("duration", 0.4f));
            PowerBehaviorDefinition idle = _fixtures.CreateBehavior(
                PowerBehaviorKind.IdleInvisibility, ("duration", 0.5f));
            PowerBehaviorDefinition ambush = _fixtures.CreateBehavior(
                PowerBehaviorKind.AmbushPulse,
                ("maxMultiplier", 1.3f),
                ("staggerDuration", 0.2f));
            UpgradeDefinition[] upgrades =
            {
                CreateUpgrade("vanishing", PowerBehaviorKind.Vanishing, vanishing),
                CreateUpgrade("idle-invisibility", PowerBehaviorKind.IdleInvisibility, idle),
                CreateUpgrade("ambush-pulse", PowerBehaviorKind.AmbushPulse, ambush),
            };
            TelekinesisRig rig = CreateRig(upgrades);
            Enemy foe = CreateEnemy("Foe", new Vector2(2f, 0f), rig);

            yield return FaceRight(rig.Player);

            rig.Player.Input.PressDash();
            Assert.IsTrue(rig.Player.Stealth.IsStealth);
            Assert.IsTrue(rig.Registry.TargetHidden);

            rig.Player.Health.TakeDamage(new DamageInfo(
                1f, Vector2.zero, Vector2.right, rig.Player.GameObject, default(HitEffects), false));
            Assert.IsTrue(rig.Player.Stealth.IsStealth, "Taking damage must not break stealth.");

            rig.Player.Superpower.TryUsePrimary();
            yield return null;

            Assert.IsFalse(rig.Player.Stealth.IsStealth);
            Assert.IsFalse(rig.Registry.TargetHidden);
            Assert.AreEqual(2.6f, ShotDamage(rig.Player, 0), 0.0001f, "Ambush Pulse adds 30% once.");

            yield return new WaitForSeconds(0.3f);

            Assert.AreEqual(97.4f, foe.Health.Current, 0.0001f);
            Assert.That(
                PlayModeFixtures.GetField<float>(foe, "_stunRemaining"),
                Is.GreaterThan(0f),
                "Ambush Pulse should stagger the struck foe.");

            yield return new WaitForSeconds(0.4f);

            Assert.IsTrue(rig.Player.Stealth.IsStealth, "Idling should restore stealth after the attack.");
        }

        [Test]
        public void StealthForgetsNormalEnemiesButBossesKeepTheirLock()
        {
            EnemyRegistry registry = _fixtures.CreateEnemyRegistry();
            GameObject target = _fixtures.NewObject("Target");
            _fixtures.Activate(target);
            Enemy foe = _fixtures.CreateEnemy("Foe", Vector2.zero, registry, target.transform);
            Enemy boss = _fixtures.CreateEnemy("Boss", Vector2.right, registry, target.transform, EnemyRank.Boss);
            PlayModeFixtures.SetField(foe, "_aggroed", true);
            PlayModeFixtures.SetField(boss, "_aggroed", true);

            registry.SetTargetHidden(true);

            Assert.IsFalse(PlayModeFixtures.GetField<bool>(foe, "_aggroed"));
            Assert.IsTrue(PlayModeFixtures.GetField<bool>(boss, "_aggroed"));
        }

        [Test]
        public void PlayerStatsAggregatesTypedBehaviorProfilesOnlyForTheEquippedPower()
        {
            SuperpowerDefinition telekinesis = _fixtures.CreateSuperpower(null, null, "telekinesis");
            SuperpowerDefinition bow = _fixtures.CreateSuperpower(null, null, "bow");
            PowerBehaviorDefinition chain = _fixtures.CreateBehavior(
                PowerBehaviorKind.HomingChain, ("maxHops", 3), ("searchRadius", 4f));
            UpgradeDefinition upgrade = CreateUpgrade("homing-chain", PowerBehaviorKind.HomingChain, chain, telekinesis);

            RunUpgradeState run = _fixtures.CreateRunUpgrades(upgrade);
            TestPlayer matching = _fixtures.CreatePlayer(
                true, equippedDefinition: telekinesis, runUpgrades: run, enemyMask: 1 << EnemyLayer);

            Assert.IsTrue(matching.Stats.CurrentModifiers.HasBehavior(PowerBehaviorFlags.HomingChain));
            Assert.AreSame(chain, matching.Stats.CurrentModifiers.GetBehavior(PowerBehaviorKind.HomingChain));

            RunUpgradeState otherRun = _fixtures.CreateRunUpgrades(upgrade);
            TestPlayer other = _fixtures.CreatePlayer(
                true, equippedDefinition: bow, runUpgrades: otherRun, enemyMask: 1 << EnemyLayer);

            Assert.IsFalse(other.Stats.CurrentModifiers.HasBehavior(PowerBehaviorFlags.HomingChain));
            Assert.IsNull(other.Stats.CurrentModifiers.GetBehavior(PowerBehaviorKind.HomingChain));
        }

        [Test]
        public void TieredLevelUpCardsStayRepeatableWhileUniqueRulesStillApply()
        {
            UpgradeDefinition focus = _fixtures.CreateAsset<UpgradeDefinition>(
                ("id", "telekinesis-focus-low"),
                ("source", UpgradeSource.LevelUp),
                ("maxStacks", 0));
            RunUpgradeState state = _fixtures.CreateRunUpgrades(focus, focus);

            Assert.AreEqual(2, state.Count(focus));
            Assert.IsTrue(state.CanOffer(focus), "Tiered cards are repeatable without a schema change.");

            UpgradeDefinition multi = _fixtures.CreateAsset<UpgradeDefinition>(
                ("id", "multi-shot"), ("maxStacks", 1));
            UpgradeDefinition hyper = _fixtures.CreateAsset<UpgradeDefinition>(
                ("id", "hyper-shot"),
                ("maxStacks", 1),
                ("requires", new[] { multi }),
                ("exclusiveGroup", "telekinesis-trajectory"));
            UpgradeDefinition pierce = _fixtures.CreateAsset<UpgradeDefinition>(
                ("id", "mind-pierce"),
                ("maxStacks", 1),
                ("exclusiveGroup", "telekinesis-trajectory"));

            Assert.IsFalse(state.CanOffer(hyper), "HyperShot must wait for MultiShot.");
            Assert.IsTrue(state.MarkTaken(multi));
            Assert.IsTrue(state.CanOffer(hyper));
            Assert.IsTrue(state.MarkTaken(hyper));
            Assert.IsFalse(state.CanOffer(pierce), "Trajectory upgrades remain mutually exclusive.");
        }

        private UpgradeDefinition CreateUpgrade(
            string id,
            PowerBehaviorKind behaviorKind,
            PowerBehaviorDefinition profile,
            SuperpowerDefinition superpower = null)
        {
            SuperpowerUpgradeBehavior behavior = behaviorKind == PowerBehaviorKind.MultiShot
                ? SuperpowerUpgradeBehavior.MultiShot
                : behaviorKind == PowerBehaviorKind.HyperShot
                    ? SuperpowerUpgradeBehavior.HyperShot
                    : behaviorKind == PowerBehaviorKind.MindPierce
                        ? SuperpowerUpgradeBehavior.MindPierce
                        : behaviorKind == PowerBehaviorKind.HomingChain
                            ? SuperpowerUpgradeBehavior.HomingChain
                            : behaviorKind == PowerBehaviorKind.ParallaxWave
                                ? SuperpowerUpgradeBehavior.ParallaxWave
                                : behaviorKind == PowerBehaviorKind.Vanishing
                                    ? SuperpowerUpgradeBehavior.Vanishing
                                    : behaviorKind == PowerBehaviorKind.IdleInvisibility
                                        ? SuperpowerUpgradeBehavior.IdleInvisibility
                                        : SuperpowerUpgradeBehavior.AmbushPulse;

            return _fixtures.CreateBehaviorUpgrade(id, superpower, behavior, profile);
        }

        private TelekinesisRig CreateRig(params UpgradeDefinition[] taken)
        {
            return CreateRig(2f, taken);
        }

        private TelekinesisRig CreateRig(float primaryDamage, params UpgradeDefinition[] taken)
        {
            Sprite boltSprite = _fixtures.CreateSprite("ThoughtBolt");
            Sprite vfxSprite = _fixtures.CreateSprite("PsiVfx");

            SuperpowerActionDefinition primary = _fixtures.CreateSuperpowerAction(
                SuperpowerAttackShape.Projectile,
                cooldown: 0.4f,
                damage: primaryDamage,
                range: 8f,
                projectileSprite: boltSprite,
                projectilesPerShot: 1,
                projectileSpeed: 8f,
                projectileLifetime: 1.2f,
                hitVfxSprite: vfxSprite);
            SuperpowerActionDefinition special = _fixtures.CreateSuperpowerAction(
                SuperpowerAttackShape.MeleeArc,
                cooldown: 1.5f,
                damage: 3f,
                range: 2.4f,
                arcDegrees: 120f,
                hitVfxSprite: vfxSprite);
            SuperpowerDefinition superpower = _fixtures.CreateSuperpower(primary, special, "telekinesis");

            PowerBehaviorDefinition tether = _fixtures.CreateBehavior(
                PowerBehaviorKind.KineticTether,
                ("standoffDistance", 2.2f),
                ("tetherDuration", 1.2f));
            EnemyRegistry registry = _fixtures.CreateEnemyRegistry();
            RunUpgradeState run = _fixtures.CreateRunUpgrades(taken);
            TestPlayer player = _fixtures.CreatePlayer(
                true,
                enemyMask: 1 << EnemyLayer,
                equippedDefinition: superpower,
                enemyRegistry: registry,
                runUpgrades: run,
                tetherProfile: tether);

            return new TelekinesisRig(player, registry, superpower, tether);
        }

        private Enemy CreateEnemy(string name, Vector2 position, TelekinesisRig rig, EnemyRank rank = EnemyRank.Foe)
        {
            return _fixtures.CreateEnemy(
                name,
                position,
                rig.Registry,
                rig.Player.GameObject.transform,
                rank);
        }

        private (Projectile Bolt, System.Func<int> ReleaseCount) LaunchAtWall(bool noWallReflection)
        {
            Projectile prefab = _fixtures.CreateProjectilePrefab();
            GameObject poolObject = _fixtures.NewObject(noWallReflection ? "Telekinesis Pool" : "Bow Pool");
            _fixtures.Activate(poolObject);

            int releases = 0;
            PrefabPool<Projectile> pool = null;
            pool = new PrefabPool<Projectile>(prefab, poolObject.transform, 1, 4, projectile =>
                projectile.SetReleaseCallback(shot =>
                {
                    releases++;
                    pool.Release(shot);
                }));

            Projectile bolt = pool.Get();
            bolt.Launch(
                Vector2.zero,
                Vector2.right,
                8f,
                3f,
                1f,
                null,
                2,
                0f,
                default,
                default(HitEffects),
                false,
                new ProjectileOptions { NoWallReflection = noWallReflection });
            return (bolt, () => releases);
        }

        /// <summary>The projectile pool is a world-space scene root, not a child of the player.</summary>
        private static Transform FindPoolRoot(TestPlayer player)
        {
            GameObject[] roots = player.Superpower.gameObject.scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == "Projectiles")
                {
                    return roots[i].transform;
                }
            }

            return null;
        }

        private static int ActiveShotCount(TestPlayer player)
        {
            Transform root = FindPoolRoot(player);
            Assert.That(root, Is.Not.Null);

            int count = 0;
            for (int i = 0; i < root.childCount; i++)
            {
                if (root.GetChild(i).gameObject.activeSelf)
                {
                    count++;
                }
            }

            return count;
        }

        private static float ShotDamage(TestPlayer player, int index)
        {
            Transform root = FindPoolRoot(player);
            Assert.That(root, Is.Not.Null);
            Assert.That(root.childCount, Is.GreaterThan(index));
            return PlayModeFixtures.GetField<float>(
                root.GetChild(index).GetComponent<Projectile>(), "_damage");
        }

        private static Vector2 ShotVelocity(TestPlayer player, int index)
        {
            Transform root = FindPoolRoot(player);
            Assert.That(root, Is.Not.Null);
            Assert.That(root.childCount, Is.GreaterThan(index));
            return root.GetChild(index).GetComponent<Rigidbody2D>().linearVelocity;
        }

        private static Vector3 ShotPosition(TestPlayer player, int index)
        {
            Transform root = FindPoolRoot(player);
            Assert.That(root, Is.Not.Null);
            Assert.That(root.childCount, Is.GreaterThan(index));
            return root.GetChild(index).position;
        }

        private static float ShotAngle(TestPlayer player, int index)
        {
            Vector2 velocity = ShotVelocity(player, index);
            return Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
        }

        private IEnumerator FaceRight(TestPlayer player)
        {
            player.Input.Move = Vector2.right;
            yield return null;

            player.Input.Move = Vector2.zero;
            player.Movement.TeleportTo(Vector2.zero);
            Assert.AreEqual(Vector2.right, player.Movement.Facing);
            Physics2D.SyncTransforms();
        }

        private sealed class TelekinesisRig
        {
            public TelekinesisRig(
                TestPlayer player,
                EnemyRegistry registry,
                SuperpowerDefinition superpower,
                PowerBehaviorDefinition tether)
            {
                Player = player;
                Registry = registry;
                Superpower = superpower;
                Tether = tether;
            }

            public TestPlayer Player { get; }
            public EnemyRegistry Registry { get; }
            public SuperpowerDefinition Superpower { get; }
            public PowerBehaviorDefinition Tether { get; }
        }
    }
}
