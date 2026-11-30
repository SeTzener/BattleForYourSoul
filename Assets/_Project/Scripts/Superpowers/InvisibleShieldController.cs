using UnityEngine;
using BattleForYourSoul.Combat;
using BattleForYourSoul.Player;
using BattleForYourSoul.Progression;

namespace BattleForYourSoul.Superpowers
{
    /// <summary>
    /// Runtime side of the Invisible Shield upgrade. It is a projectile-only radial defence: hostile
    /// bolts entering the authored radius get one deflect roll, with a pity timer that guarantees a
    /// deflect after a run of misses. Successful deflects turn the bolt friendly and bank bonus XP.
    ///
    /// All tuning lives on the typed <see cref="PowerBehaviorDefinition"/> profile; this component
    /// owns only per-run state (the miss counter) and scene wiring.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InvisibleShieldController : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] private PlayerStats stats;
        [SerializeField] private Experience experience;
        [SerializeField] private LayerMask projectileMask;
        [SerializeField] private LayerMask enemyMask;

        [Header("Pool")]
        [SerializeField, Min(1)] private int maxChecksPerTick = 32;

        private readonly Collider2D[] _hits = new Collider2D[32];

        private int _misses;
        private bool _wasOwned;

        /// <summary>True while the owned upgrade profile is active this frame.</summary>
        public bool IsActive { get; private set; }

        /// <summary>Consecutive bolts that failed their deflect roll.</summary>
        public int Misses => _misses;

        private void Awake()
        {
            if (stats == null)
            {
                stats = GetComponent<PlayerStats>();
            }

            if (experience == null)
            {
                experience = GetComponent<Experience>();
            }
        }

        private void OnEnable()
        {
            ResetPity();
        }

        /// <summary>Clears the pity counter. Called when a run or ownership state starts over.</summary>
        public void ResetPity()
        {
            _misses = 0;
        }

        private void FixedUpdate()
        {
            bool owned = stats != null &&
                         stats.CurrentModifiers.HasBehavior(PowerBehaviorFlags.InvisibleShield) &&
                         stats.CurrentModifiers.GetBehavior(PowerBehaviorKind.InvisibleShield) != null;

            if (owned != _wasOwned)
            {
                _misses = 0;
                _wasOwned = owned;
            }

            IsActive = owned;
            if (!owned)
            {
                return;
            }

            PowerBehaviorDefinition profile = stats.CurrentModifiers.GetBehavior(PowerBehaviorKind.InvisibleShield);
            if (profile == null || profile.Radius <= 0f)
            {
                return;
            }

            var filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = projectileMask,
                // Projectile colliders are triggers; without this the overlap query skips every bolt.
                useTriggers = true,
            };

            int capacity = Mathf.Clamp(maxChecksPerTick, 1, _hits.Length);
            int count = Physics2D.OverlapCircle(_bodyPosition, profile.Radius, filter, _hits);
            count = Mathf.Min(count, capacity);
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = _hits[i];
                if (hit == null || !hit.TryGetComponent(out Projectile projectile))
                {
                    continue;
                }

                if (!projectile.IsHostile || projectile.IsDeflected || projectile.ShieldEvaluated)
                {
                    continue;
                }

                TryDeflect(projectile, profile);
            }
        }

        private Vector2 _bodyPosition => transform.position;

        private void TryDeflect(Projectile projectile, PowerBehaviorDefinition profile)
        {
            // One roll per bolt, whether it succeeds or not. Without this, a slow bolt inside the
            // radius would burn through the pity timer in a handful of physics ticks.
            projectile.MarkShieldEvaluated();

            bool forced = _misses + 1 >= profile.PityThreshold;
            bool deflected = forced || Random.value < profile.DeflectChance;
            if (!deflected)
            {
                _misses++;
                return;
            }

            Vector2 outgoing = Vector2.zero;
            if (projectile.Source != null)
            {
                outgoing = (Vector2)projectile.Source.transform.position - _bodyPosition;
            }

            if (outgoing.sqrMagnitude < 0.0001f)
            {
                outgoing = -projectile.Velocity;
            }

            if (outgoing.sqrMagnitude < 0.0001f)
            {
                outgoing = Vector2.up;
            }

            if (!projectile.Deflect(outgoing, gameObject, enemyMask))
            {
                _misses++;
                return;
            }

            _misses = 0;
            experience?.AddXp(profile.BlockedXp);
        }
    }
}
