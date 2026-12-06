using System.Collections.Generic;
using UnityEngine;

namespace BattleForYourSoul.Combat
{
    /// <summary>
    /// Launch-time aim assistance for player projectiles. It only rotates the shot at the moment it
    /// is fired: targets inside a narrow cone are led by their current velocity, and the correction is
    /// clamped so manual aim still matters. In-flight steering stays exclusive to Homing Chain.
    ///
    /// The maths is deliberately free of scene types so it can be covered by fast EditMode tests.
    /// </summary>
    public static class AimAssist
    {
        /// <summary>Only targets at or inside this distance are considered.</summary>
        public const float MaxDistance = 8f;

        /// <summary>Half-angle around the current aim that can acquire a target.</summary>
        public const float AcquisitionHalfAngle = 25f;

        /// <summary>Maximum rotation applied to the launch direction.</summary>
        public const float MaxCorrectionHalfAngle = 20f;

        /// <summary>Upper bound on predicted flight time, so a distant target cannot over-lead.</summary>
        public const float MaxLeadTime = 1f;

        private const float Epsilon = 0.0001f;
        private const float TieAngleDegrees = 0.01f;

        /// <summary>Immutable snapshot of one candidate target, taken at fire time.</summary>
        public readonly struct Target
        {
            public Target(Vector2 position, Vector2 velocity)
            {
                Position = position;
                Velocity = velocity;
            }

            public Vector2 Position { get; }

            public Vector2 Velocity { get; }
        }

        /// <summary>
        /// Returns the original aim when no target is inside the acquisition cone. Otherwise returns
        /// the aim rotated toward the best target's predicted intercept, clamped to
        /// <see cref="MaxCorrectionHalfAngle"/>.
        /// </summary>
        public static Vector2 ResolveDirection(
            Vector2 origin,
            Vector2 aimDirection,
            float projectileSpeed,
            IReadOnlyList<Target> targets)
        {
            Vector2 aim = NormalizeOrRight(aimDirection);
            if (targets == null || targets.Count == 0 || projectileSpeed <= 0f)
            {
                return aim;
            }

            bool found = false;
            Vector2 bestDirection = aim;
            float bestAngle = float.MaxValue;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < targets.Count; i++)
            {
                Target target = targets[i];
                float distance = Vector2.Distance(origin, target.Position);
                if (distance < Epsilon || distance > MaxDistance)
                {
                    continue;
                }

                Vector2 intercept = PredictIntercept(origin, target, projectileSpeed);
                Vector2 toIntercept = intercept - origin;
                if (toIntercept.sqrMagnitude < Epsilon)
                {
                    continue;
                }

                Vector2 targetDirection = toIntercept.normalized;
                float angle = Vector2.Angle(aim, targetDirection);
                if (angle > AcquisitionHalfAngle)
                {
                    continue;
                }

                // Prefer the target closest to the current aim; break exact ties by distance.
                bool closerToAim = angle < bestAngle - TieAngleDegrees;
                bool sameAim = Mathf.Abs(angle - bestAngle) <= TieAngleDegrees && distance < bestDistance;
                if (!found || closerToAim || sameAim)
                {
                    found = true;
                    bestAngle = angle;
                    bestDistance = distance;
                    bestDirection = targetDirection;
                }
            }

            if (!found)
            {
                return aim;
            }

            float correction = Mathf.Min(bestAngle, MaxCorrectionHalfAngle);
            if (correction <= Epsilon)
            {
                return bestDirection;
            }

            float sign = Cross(aim, bestDirection) >= 0f ? 1f : -1f;
            return Rotate(aim, correction * sign);
        }

        /// <summary>Solves for the first time the projectile can reach the target's future position.</summary>
        private static Vector2 PredictIntercept(Vector2 origin, in Target target, float projectileSpeed)
        {
            Vector2 relative = target.Position - origin;
            Vector2 velocity = target.Velocity;

            float a = Vector2.Dot(velocity, velocity) - projectileSpeed * projectileSpeed;
            float b = 2f * Vector2.Dot(relative, velocity);
            float c = Vector2.Dot(relative, relative);

            float time;
            if (Mathf.Abs(a) < Epsilon)
            {
                if (Mathf.Abs(b) < Epsilon)
                {
                    return target.Position;
                }

                time = -c / b;
            }
            else
            {
                float discriminant = b * b - 4f * a * c;
                if (discriminant < 0f)
                {
                    return target.Position;
                }

                float root = Mathf.Sqrt(discriminant);
                float first = (-b - root) / (2f * a);
                float second = (-b + root) / (2f * a);
                time = first > 0f && second > 0f ? Mathf.Min(first, second) : Mathf.Max(first, second);
            }

            if (time <= 0f)
            {
                return target.Position;
            }

            return target.Position + velocity * Mathf.Min(time, MaxLeadTime);
        }

        private static Vector2 NormalizeOrRight(Vector2 direction)
        {
            return direction.sqrMagnitude > Epsilon ? direction.normalized : Vector2.right;
        }

        private static float Cross(Vector2 from, Vector2 to)
        {
            return from.x * to.y - from.y * to.x;
        }

        private static Vector2 Rotate(Vector2 direction, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return new Vector2(
                direction.x * cos - direction.y * sin,
                direction.x * sin + direction.y * cos).normalized;
        }
    }
}
