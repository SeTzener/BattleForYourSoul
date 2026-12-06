using UnityEngine;
using BattleForYourSoul.Combat;
using BattleForYourSoul.Infrastructure;

namespace BattleForYourSoul.Enemies
{
    /// <summary>
    /// Shared pool and launch point for enemy bolts. Shooter enemies call <see cref="Fire"/> instead of
    /// owning a pool each, and the same pool receives a bolt back after Invisible Shield deflects it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyProjectileController : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] private Projectile projectilePrefab;
        [SerializeField] private LayerMask playerMask;
        [SerializeField] private LayerMask enemyMask;

        [Header("Pool")]
        [SerializeField, Min(0)] private int prewarmCount = 8;
        [SerializeField, Min(1)] private int maxPoolSize = 32;

        private PrefabPool<Projectile> _pool;

        public LayerMask EnemyMask => enemyMask;

        private void Awake()
        {
            if (projectilePrefab == null)
            {
                Debug.LogError("[EnemyProjectileController] No projectile prefab assigned.", this);
                return;
            }

            _pool = new PrefabPool<Projectile>(
                projectilePrefab,
                transform,
                prewarmCount,
                maxPoolSize);
        }

        /// <summary>Launches one hostile bolt. Returns false when the controller is not configured.</summary>
        public bool Fire(Vector2 origin, Vector2 direction, float speed, float damage, float lifetime, GameObject source)
        {
            if (_pool == null || source == null || direction.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            Projectile projectile = _pool.Get();
            projectile.SetReleaseCallback(ReleaseProjectile);
            projectile.LaunchHostile(origin, direction, speed, damage, lifetime, source, playerMask);
            return true;
        }

        private void ReleaseProjectile(Projectile projectile)
        {
            _pool?.Release(projectile);
        }
    }
}
