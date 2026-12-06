using UnityEngine;
using BattleForYourSoul.Enemies;
using BattleForYourSoul.Player;

namespace BattleForYourSoul.Superpowers
{
    /// <summary>
    /// One stealth state shared by Vanishing and Invisibility. Vanishing starts a two-second timer
    /// when a dash begins; Invisibility starts an indefinite state after five seconds without an
    /// attack. Attacks end stealth. Taking damage deliberately does not.
    ///
    /// Stealth suppresses normal-enemy targeting through <see cref="EnemyRegistry"/>; it never grants
    /// damage immunity, so contact damage still matters.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StealthController : MonoBehaviour
    {
        public struct AttackBonus
        {
            public float DamageMultiplier;
            public float StaggerDuration;
        }

        [Header("Wiring")]
        [SerializeField] private PlayerStats stats;
        [SerializeField] private PlayerDash dash;
        [SerializeField] private EnemyRegistry enemyRegistry;

        private float _idleElapsed;
        private float _remaining;
        private bool _stealth;

        /// <summary>True while any source is keeping the player hidden.</summary>
        public bool IsStealth => _stealth;

        /// <summary>UI alpha multiplier. Gameplay never reads this.</summary>
        public float AlphaMultiplier => _stealth ? 0.5f : 1f;

        private void Awake()
        {
            if (stats == null)
            {
                stats = GetComponent<PlayerStats>();
            }

            if (dash == null)
            {
                dash = GetComponent<PlayerDash>();
            }
        }

        private void OnEnable()
        {
            if (dash != null)
            {
                dash.DashStarted += HandleDashStarted;
            }
        }

        private void OnDisable()
        {
            if (dash != null)
            {
                dash.DashStarted -= HandleDashStarted;
            }

            ExitStealth();
        }

        private void Update()
        {
            if (Time.timeScale <= 0f)
            {
                return;
            }

            SuperpowerModifiers modifiers = stats != null ? stats.CurrentModifiers : SuperpowerModifiers.Default;

            if (_stealth)
            {
                if (_remaining > 0f)
                {
                    _remaining = Mathf.Max(0f, _remaining - Time.deltaTime);
                    if (_remaining <= 0f)
                    {
                        ExitStealth();
                    }
                }

                return;
            }

            PowerBehaviorDefinition idle = modifiers.GetBehavior(PowerBehaviorKind.IdleInvisibility);
            if (idle == null)
            {
                _idleElapsed = 0f;
                return;
            }

            _idleElapsed += Time.deltaTime;
            if (_idleElapsed >= Mathf.Max(0.1f, idle.Duration))
            {
                EnterStealth(0f);
            }
        }

        private void HandleDashStarted()
        {
            if (stats == null)
            {
                return;
            }

            PowerBehaviorDefinition vanishing = stats.CurrentModifiers.GetBehavior(PowerBehaviorKind.Vanishing);
            if (vanishing != null)
            {
                EnterStealth(vanishing.Duration);
            }
        }

        /// <summary>
        /// Called when an attack actually fires. Ends stealth and returns Ambush Pulse's bonus for
        /// this attack only. Idle time always restarts, even when the player was not hidden.
        /// </summary>
        public AttackBonus NotifyAttack()
        {
            _idleElapsed = 0f;
            var bonus = default(AttackBonus);
            bonus.DamageMultiplier = 1f;

            bool wasHidden = _stealth;
            ExitStealth();

            if (!wasHidden || stats == null)
            {
                return bonus;
            }

            PowerBehaviorDefinition ambush = stats.CurrentModifiers.GetBehavior(PowerBehaviorKind.AmbushPulse);
            if (ambush == null)
            {
                return bonus;
            }

            bonus.DamageMultiplier = Mathf.Max(1f, ambush.MaxMultiplier);
            bonus.StaggerDuration = Mathf.Max(0f, ambush.StaggerDuration);
            return bonus;
        }

        private void EnterStealth(float duration)
        {
            _stealth = true;
            _remaining = Mathf.Max(0f, duration);
            _idleElapsed = 0f;
            if (enemyRegistry != null)
            {
                enemyRegistry.SetTargetHidden(true);
            }
        }

        private void ExitStealth()
        {
            if (!_stealth)
            {
                return;
            }

            _stealth = false;
            _remaining = 0f;
            _idleElapsed = 0f;
            if (enemyRegistry != null)
            {
                enemyRegistry.SetTargetHidden(false);
            }
        }
    }
}
