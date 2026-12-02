using System.Collections.Generic;
using UnityEngine;
using BattleForYourSoul.Enemies;

namespace BattleForYourSoul.Superpowers
{
    /// <summary>
    /// Telekinesis' movement verb. A thought bolt hooks an enemy and drags it to a standoff ring
    /// around the player; Parallax fans hit enemies out to the edge of its cone instead.
    ///
    /// Movement is delegated to <see cref="Enemy"/>'s external-control lease, which uses
    /// Rigidbody2D.MovePosition like AttackMovement. This component only recomputes the destination
    /// and lifetime, so it never writes an enemy transform directly.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KineticTether : MonoBehaviour
    {
        private struct ActiveTether
        {
            public Enemy Enemy;
            public Vector2 Target;
            public Vector2 RingDirection;
            public float Standoff;
            public float Remaining;
            public bool FollowsPlayer;
        }

        private readonly List<ActiveTether> _active = new List<ActiveTether>(16);

        /// <summary>Hook an enemy and drag it to a ring point around the player.</summary>
        public bool Pull(Enemy enemy, Vector2 hitPoint, float standoff, float duration)
        {
            if (enemy == null || duration <= 0f)
            {
                return false;
            }

            Vector2 origin = transform.position;
            Vector2 ringDirection = hitPoint - origin;
            if (ringDirection.sqrMagnitude < 0.0001f)
            {
                ringDirection = Vector2.right;
            }

            ringDirection.Normalize();
            Vector2 target = origin + ringDirection * Mathf.Max(0.1f, standoff);
            if (!enemy.BeginExternalControl(this, target, duration))
            {
                return false;
            }

            _active.Add(new ActiveTether
            {
                Enemy = enemy,
                Target = target,
                RingDirection = ringDirection,
                Standoff = Mathf.Max(0.1f, standoff),
                Remaining = duration,
                FollowsPlayer = true,
            });
            return true;
        }

        /// <summary>Fan an enemy out to a point on a cone's outer radius.</summary>
        public bool PushToRadius(Enemy enemy, Vector2 origin, float radius, float duration)
        {
            if (enemy == null || duration <= 0f)
            {
                return false;
            }

            Vector2 offset = (Vector2)enemy.transform.position - origin;
            if (offset.sqrMagnitude < 0.0001f)
            {
                offset = Vector2.right;
            }

            offset.Normalize();
            Vector2 target = origin + offset * Mathf.Max(0.1f, radius);
            if (!enemy.BeginExternalControl(this, target, duration))
            {
                return false;
            }

            _active.Add(new ActiveTether
            {
                Enemy = enemy,
                Target = target,
                RingDirection = offset,
                Remaining = duration,
                FollowsPlayer = false,
            });
            return true;
        }

        private void Update()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                ActiveTether tether = _active[i];
                if (tether.Enemy == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                tether.Remaining -= Time.deltaTime;
                if (tether.Remaining <= 0f)
                {
                    tether.Enemy.EndExternalControl(this);
                    _active.RemoveAt(i);
                    continue;
                }

                if (tether.FollowsPlayer)
                {
                    tether.Target = (Vector2)transform.position + tether.RingDirection * tether.Standoff;
                    tether.Enemy.SetExternalControlTarget(this, tether.Target);
                }

                _active[i] = tether;
            }
        }

        /// <summary>Releases every lease, e.g. on a stage teleport or a new run.</summary>
        public void Clear()
        {
            for (int i = 0; i < _active.Count; i++)
            {
                _active[i].Enemy?.EndExternalControl(this);
            }

            _active.Clear();
        }

        private void OnDisable()
        {
            Clear();
        }
    }
}
