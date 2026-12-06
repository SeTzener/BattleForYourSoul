using UnityEngine;

namespace BattleForYourSoul.Enemies
{
    /// <summary>
    /// Authoring-time definition of an enemy type. Immutable data only: per-instance state (health,
    /// velocity) lives on the spawned <see cref="Enemy"/>, so many instances share one definition.
    /// </summary>
    [CreateAssetMenu(menuName = "BattleForYourSoul/Enemy", fileName = "Enemy")]
    public sealed class EnemyDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string displayName = "Grunt";
        [SerializeField] private Sprite sprite;

        [Header("Rank")]
        [SerializeField] private EnemyRank rank = EnemyRank.Foe;

        [Header("Stats")]
        [SerializeField, Min(1f)] private float maxHealth = 3f;
        [SerializeField, Min(0f)] private float moveSpeed = 2.2f;

        [Tooltip("Distance from the target at which a stationed enemy starts chasing.")]
        [SerializeField, Min(0f)] private float aggroRadius = 3f;

        [Header("Contact Damage")]
        [SerializeField, Min(0f)] private float contactDamage = 6f;
        [SerializeField, Min(0.05f)] private float contactDamageInterval = 0.85f;

        [Header("Ranged attack")]
        [Tooltip("Only shooter-authored enemies fire bolts; normal enemies stay melee.")]
        [SerializeField] private bool canShoot;
        [SerializeField, Min(0.05f)] private float shootInterval = 1.4f;
        [SerializeField, Min(0.1f)] private float shootRange = 5f;
        [SerializeField, Min(0f)] private float shotDamage = 4f;
        [SerializeField, Min(0.1f)] private float shotSpeed = 7f;
        [SerializeField, Min(0.1f)] private float shotLifetime = 2f;

        [Header("Reward")]
        [Tooltip("Base XP at monster level 1. Scaled up by the monster level (see MonsterScaling).")]
        [SerializeField, Min(0f)] private float xpReward = 1f;

        [Header("Body")]
        [SerializeField, Min(0.05f)] private float colliderRadius = 0.28f;

        public string DisplayName => displayName;
        public EnemyRank Rank => rank;
        public Sprite Sprite => sprite;
        public float MaxHealth => maxHealth;
        public float MoveSpeed => moveSpeed;
        public float AggroRadius => aggroRadius;
        public float ContactDamage => contactDamage;
        public float ContactDamageInterval => contactDamageInterval;
        public bool CanShoot => canShoot;
        public float ShootInterval => Mathf.Max(0.05f, shootInterval);
        public float ShootRange => Mathf.Max(0.1f, shootRange);
        public float ShotDamage => Mathf.Max(0f, shotDamage);
        public float ShotSpeed => Mathf.Max(0.1f, shotSpeed);
        public float ShotLifetime => Mathf.Max(0.1f, shotLifetime);
        public float XpReward => xpReward;
        public float ColliderRadius => colliderRadius;
    }
}
