using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using BattleForYourSoul.Combat;

namespace BattleForYourSoul.Tests.EditMode
{
    /// <summary>
    /// Pure launch-time aim assist: target acquisition, predictive lead and correction clamping.
    /// </summary>
    public sealed class AimAssistTests
    {
        [Test]
        public void KeepsAimWhenNoTargetIsAvailable()
        {
            Vector2 direction = AimAssist.ResolveDirection(
                Vector2.zero,
                Vector2.right,
                10f,
                new List<AimAssist.Target>());

            Assert.AreEqual(Vector2.right, direction);
        }

        [Test]
        public void IgnoresTargetsOutsideTheAcquisitionCone()
        {
            var targets = new List<AimAssist.Target>
            {
                new AimAssist.Target(new Vector2(4f, 2.4f), Vector2.zero),
            };

            Vector2 direction = AimAssist.ResolveDirection(Vector2.zero, Vector2.right, 10f, targets);

            Assert.AreEqual(Vector2.right, direction, "A 31-degree target must not pull the shot.");
        }

        [Test]
        public void IgnoresTargetsBeyondAssistRange()
        {
            var targets = new List<AimAssist.Target>
            {
                new AimAssist.Target(new Vector2(AimAssist.MaxDistance + 1f, 0f), Vector2.zero),
            };

            Vector2 direction = AimAssist.ResolveDirection(Vector2.zero, Vector2.right, 10f, targets);

            Assert.AreEqual(Vector2.right, direction);
        }

        [Test]
        public void PrefersTheTargetClosestToCurrentAim()
        {
            var targets = new List<AimAssist.Target>
            {
                // Slightly off-axis but farther away.
                new AimAssist.Target(new Vector2(7f, 1.2f), Vector2.zero),
                // Closer, but much farther from where the player is aiming.
                new AimAssist.Target(new Vector2(2f, 0.8f), Vector2.zero),
            };

            Vector2 direction = AimAssist.ResolveDirection(Vector2.zero, Vector2.right, 10f, targets);

            Assert.That(Vector2.Angle(Vector2.right, direction), Is.LessThan(11f));
        }

        [Test]
        public void LeadsAMovingTarget()
        {
            var targets = new List<AimAssist.Target>
            {
                new AimAssist.Target(new Vector2(4f, 0f), new Vector2(0f, 3f)),
            };

            Vector2 direction = AimAssist.ResolveDirection(Vector2.zero, Vector2.right, 10f, targets);

            float angle = Vector2.Angle(Vector2.right, direction);
            Assert.That(direction.y, Is.GreaterThan(0f), "The shot should lead into the target's travel.");
            Assert.That(angle, Is.InRange(15f, 20f));
        }

        [Test]
        public void ClampsCorrectionToTheConfiguredMaximum()
        {
            var targets = new List<AimAssist.Target>
            {
                new AimAssist.Target(new Vector2(4f, 1.78f), Vector2.zero),
            };

            Vector2 direction = AimAssist.ResolveDirection(Vector2.zero, Vector2.right, 10f, targets);

            Assert.That(
                Vector2.Angle(Vector2.right, direction),
                Is.EqualTo(AimAssist.MaxCorrectionHalfAngle).Within(0.5f));
        }

        [Test]
        public void FallsBackToDirectAimWhenTheTargetOutrunsTheProjectile()
        {
            var targets = new List<AimAssist.Target>
            {
                new AimAssist.Target(new Vector2(4f, 0f), new Vector2(20f, 0f)),
            };

            Vector2 direction = AimAssist.ResolveDirection(Vector2.zero, Vector2.right, 10f, targets);

            Assert.AreEqual(Vector2.right, direction);
        }

        [Test]
        public void TreatsAZeroAimAsWorldRight()
        {
            Vector2 direction = AimAssist.ResolveDirection(
                Vector2.zero,
                Vector2.zero,
                10f,
                new List<AimAssist.Target>());

            Assert.AreEqual(Vector2.right, direction);
        }
    }
}
