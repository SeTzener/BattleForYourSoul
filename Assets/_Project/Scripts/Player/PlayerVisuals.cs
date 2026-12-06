using UnityEngine;
using BattleForYourSoul.Combat;
using BattleForYourSoul.Superpowers;

namespace BattleForYourSoul.Player
{
    /// <summary>
    /// Presentation only. The sprite must live on a child so the visual hop (pose player) and the
    /// Hulk / Man of Steel growth never move or resize the physics body. Never write to the root
    /// transform from this component.
    ///
    /// TODO: retune the growth factor and tint when the final character sprites arrive.
    /// </summary>
    public sealed class PlayerVisuals : MonoBehaviour
    {
        private const float MaxGrowth = 0.25f;
        private const float MaxTint = 0.8f;

        private static readonly Color HulkTint = new Color32(96, 216, 104, 255);
        private static readonly Color SteelTint = new Color32(196, 208, 224, 255);

        [SerializeField] private PlayerDefinition definition;
        [SerializeField] private PlayerMovement movement;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private PlayerStats stats;
        [SerializeField] private Health health;
        [SerializeField] private StealthController stealth;

        private Color _baseColor = Color.white;
        private Vector3 _baseScale = Vector3.one;

        private void Reset()
        {
            movement = GetComponent<PlayerMovement>();
            spriteRenderer = FindVisualRenderer();
        }

        private SpriteRenderer FindVisualRenderer()
        {
            SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].transform != transform)
                {
                    return renderers[i];
                }
            }

            return null;
        }

        private void Awake()
        {
            if (movement == null)
            {
                movement = GetComponent<PlayerMovement>();
            }

            if (spriteRenderer == null || spriteRenderer.transform == transform)
            {
                spriteRenderer = FindVisualRenderer();
            }

            if (stats == null)
            {
                stats = GetComponent<PlayerStats>();
            }

            if (health == null)
            {
                health = GetComponent<Health>();
            }

            if (stealth == null)
            {
                stealth = GetComponent<StealthController>();
            }

            if (definition != null && definition.Sprite != null && spriteRenderer != null)
            {
                spriteRenderer.sprite = definition.Sprite;
            }

            if (spriteRenderer != null)
            {
                _baseColor = spriteRenderer.color;
                _baseScale = spriteRenderer.transform.localScale;
            }
        }

        private void LateUpdate()
        {
            if (spriteRenderer == null)
            {
                return;
            }

            if (movement != null)
            {
                Vector2 facing = movement.Facing;
                if (facing.sqrMagnitude > 0.0001f && Mathf.Abs(facing.x) > 0.01f)
                {
                    // Single-sprite placeholder: mirror horizontally when moving left. A directional
                    // sprite set will replace this without touching movement.
                    spriteRenderer.flipX = facing.x < 0f;
                }
            }

            bool hulk = stats != null && stats.CurrentModifiers.Hulk;
            bool steel = !hulk && stats != null && stats.CurrentModifiers.ManOfSteel;
            float missingHealth = health != null ? 1f - health.Normalized : 0f;

            Color color = _baseColor;
            if (hulk || steel)
            {
                float factor = Mathf.Clamp01(missingHealth);
                spriteRenderer.transform.localScale = _baseScale * (1f + MaxGrowth * factor);
                color = Color.Lerp(_baseColor, hulk ? HulkTint : SteelTint, factor * MaxTint);
            }
            else
            {
                spriteRenderer.transform.localScale = _baseScale;
            }

            // Stealth is presentation only. It must never change gameplay values, so it is applied
            // last and only to the visual alpha after the Hulk / Man of Steel tint.
            color.a *= stealth != null ? stealth.AlphaMultiplier : 1f;
            spriteRenderer.color = color;
        }
    }
}
