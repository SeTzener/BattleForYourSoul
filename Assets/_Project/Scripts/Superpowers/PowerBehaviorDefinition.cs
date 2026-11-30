using UnityEngine;

namespace BattleForYourSoul.Superpowers
{
    /// <summary>A unique, non-stat effect granted by a superpower upgrade.</summary>
    public enum PowerBehaviorKind
    {
        Vanishing,
        IdleInvisibility,
        AmbushPulse,
        MultiShot,
        HyperShot,
        MindPierce,
        HomingChain,
        ParallaxWave,
        InvisibleShield,
        KineticTether,
    }

    /// <summary>Flags for the behaviours currently active on the player.</summary>
    [System.Flags]
    public enum PowerBehaviorFlags
    {
        None = 0,
        Vanishing = 1 << 0,
        IdleInvisibility = 1 << 1,
        AmbushPulse = 1 << 2,
        MultiShot = 1 << 3,
        HyperShot = 1 << 4,
        MindPierce = 1 << 5,
        HomingChain = 1 << 6,
        ParallaxWave = 1 << 7,
        InvisibleShield = 1 << 8,
        KineticTether = 1 << 9,
    }

    /// <summary>
    /// Typed parameters for one unique power behaviour. Assets are immutable authoring data; runtime
    /// state lives on scene components. Defaults are chosen so a freshly created asset is inert until
    /// a designer fills in the fields that matter for its kind.
    /// </summary>
    [CreateAssetMenu(menuName = "BattleForYourSoul/Power Behavior", fileName = "PowerBehavior")]
    public sealed class PowerBehaviorDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string id = "power-behavior";
        [SerializeField] private PowerBehaviorKind kind;

        [Header("Timing")]
        [Tooltip("Stealth, pull or displacement duration in seconds, depending on the behavior.")]
        [SerializeField, Min(0f)] private float duration = 1f;

        [Tooltip("Seconds a held primary must be charged for a Mind Pierce shot.")]
        [SerializeField, Min(0.05f)] private float chargeDuration = 0.8f;

        [Header("Multipliers")]
        [SerializeField, Min(0f)] private float minMultiplier = 0.5f;
        [SerializeField, Min(0f)] private float maxMultiplier = 1.5f;

        [Header("Volley")]
        [SerializeField, Min(1)] private int projectileCount = 3;
        [SerializeField, Range(0f, 360f)] private float spreadDegrees = 24f;
        [SerializeField, Min(0)] private int maxHops = 3;

        [Header("Projectile falloff")]
        [SerializeField, Range(0f, 1f)] private float falloffPerHit = 0.1f;
        [SerializeField, Range(0f, 1f)] private float minDamageMultiplier = 0.5f;
        [SerializeField, Min(0f)] private float searchRadius = 4f;

        [Header("Invisible Shield")]
        [Tooltip("Chance for a hostile bolt entering the radius to be deflected.")]
        [SerializeField, Range(0f, 1f)] private float deflectChance = 0.25f;

        [Tooltip("First bolt guaranteed to be deflected after this many consecutive misses.")]
        [SerializeField, Min(1)] private int pityThreshold = 4;

        [Tooltip("XP granted when a hostile bolt is deflected.")]
        [SerializeField, Min(0f)] private float blockedXp = 1f;

        [Header("Kinetic tether")]
        [Tooltip("Distance from the player where a pulled enemy stops.")]
        [SerializeField, Min(0.1f)] private float standoffDistance = 1.2f;

        [Tooltip("Stagger applied by Ambush Pulse, in seconds.")]
        [SerializeField, Min(0f)] private float staggerDuration = 0.2f;

        [Tooltip("Damage multiplier for every bolt in a MultiShot / HyperShot volley.")]
        [SerializeField, Min(0f)] private float volleyDamageMultiplier = 1f;

        [Tooltip("Total enemies a Mind Pierce bolt can hit, including the first.")]
        [SerializeField, Min(1)] private int pierceCount = 1;

        [Tooltip("Seconds a Kinetic Tether holds a struck enemy.")]
        [SerializeField, Min(0f)] private float tetherDuration = 0.25f;

        [Header("Area")]
        [SerializeField, Min(0f)] private float rangeBonus;
        [SerializeField, Min(0f)] private float radius = 1f;

        public string Id => id;
        public PowerBehaviorKind Kind => kind;
        public float Duration => duration;
        public float ChargeDuration => chargeDuration;
        public float MinMultiplier => minMultiplier;
        public float MaxMultiplier => maxMultiplier;
        public int ProjectileCount => Mathf.Max(1, projectileCount);
        public float SpreadDegrees => spreadDegrees;
        public int MaxHops => Mathf.Max(0, maxHops);
        public float FalloffPerHit => falloffPerHit;
        public float MinDamageMultiplier => minDamageMultiplier;
        public float SearchRadius => searchRadius;
        public float DeflectChance => Mathf.Clamp01(deflectChance);
        public int PityThreshold => Mathf.Max(1, pityThreshold);
        public float BlockedXp => Mathf.Max(0f, blockedXp);
        public float StandoffDistance => standoffDistance;
        public float StaggerDuration => staggerDuration;
        public float VolleyDamageMultiplier => volleyDamageMultiplier;
        public int PierceCount => Mathf.Max(1, pierceCount);
        public float TetherDuration => tetherDuration;
        public float RangeBonus => rangeBonus;
        public float Radius => radius;

        public static PowerBehaviorFlags FlagFor(PowerBehaviorKind kind)
        {
            switch (kind)
            {
                case PowerBehaviorKind.Vanishing: return PowerBehaviorFlags.Vanishing;
                case PowerBehaviorKind.IdleInvisibility: return PowerBehaviorFlags.IdleInvisibility;
                case PowerBehaviorKind.AmbushPulse: return PowerBehaviorFlags.AmbushPulse;
                case PowerBehaviorKind.MultiShot: return PowerBehaviorFlags.MultiShot;
                case PowerBehaviorKind.HyperShot: return PowerBehaviorFlags.HyperShot;
                case PowerBehaviorKind.MindPierce: return PowerBehaviorFlags.MindPierce;
                case PowerBehaviorKind.HomingChain: return PowerBehaviorFlags.HomingChain;
                case PowerBehaviorKind.ParallaxWave: return PowerBehaviorFlags.ParallaxWave;
                case PowerBehaviorKind.InvisibleShield: return PowerBehaviorFlags.InvisibleShield;
                case PowerBehaviorKind.KineticTether: return PowerBehaviorFlags.KineticTether;
                default: return PowerBehaviorFlags.None;
            }
        }
    }
}
