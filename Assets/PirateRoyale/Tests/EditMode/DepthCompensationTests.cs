using NUnit.Framework;
using PirateRoyale.View;
using UnityEngine;

namespace PirateRoyale.Tests
{
    public class DepthCompensationTests
    {
        // CameraRig tilt (2.5D) pose: near the player side, looking at centre.
        private static readonly Vector3 TiltCam = new Vector3(0f, 13f, -11.5f);
        // CameraRig top pose.
        private static readonly Vector3 TopCam = new Vector3(0f, 18.5f, -0.6f);

        // King ground positions in Unity units for html z = ±420 (kingZ).
        private static readonly Vector3 PlayerKing = new Vector3(0f, 0f, -4.2f);
        private static readonly Vector3 EnemyKing = new Vector3(0f, 0f, 4.2f);

        [Test] public void TiltCamera_EnemyKingCompensatedLargerThanPlayerKing()
        {
            float player = UnitView.DepthCompensation(TiltCam, PlayerKing);
            float enemy = UnitView.DepthCompensation(TiltCam, EnemyKing);

            Assert.That(enemy, Is.GreaterThan(1f), "far (enemy) units scale up");
            Assert.That(player, Is.LessThan(1f), "near (player) units scale down");
            Assert.That(enemy / player, Is.InRange(1.25f, 1.5f),
                "offsets the ~1.4x perspective size difference between the kings");
        }

        [Test] public void TiltCamera_ApparentSizesEqualAtMirroredPositions()
        {
            // Apparent size is proportional to scale / distance-to-camera.
            // With compensation applied, mirrored ground points must read equal.
            foreach (var p in new[]
            {
                PlayerKing,
                new Vector3(2.1f, 0f, -2.4f),
                new Vector3(-3.4f, 0f, 0.8f),
                Vector3.zero,
            })
            {
                var mirror = new Vector3(-p.x, 0f, -p.z);
                float a = UnitView.DepthCompensation(TiltCam, p) /
                          Vector3.Distance(TiltCam, p);
                float b = UnitView.DepthCompensation(TiltCam, mirror) /
                          Vector3.Distance(TiltCam, mirror);
                Assert.That(a, Is.EqualTo(b).Within(1e-5f),
                    $"apparent size equal at {p} and its mirror {mirror}");
            }
        }

        [Test] public void TopCamera_CompensationNearNeutral()
        {
            float player = UnitView.DepthCompensation(TopCam, PlayerKing);
            float enemy = UnitView.DepthCompensation(TopCam, EnemyKing);

            Assert.That(player, Is.InRange(0.95f, 1.05f));
            Assert.That(enemy, Is.InRange(0.95f, 1.05f));
        }

        [Test] public void CompensationIsClampedAndCentreIsNeutral()
        {
            Assert.That(UnitView.DepthCompensation(TiltCam, Vector3.zero),
                Is.EqualTo(1f).Within(1e-5f), "arena centre needs no compensation");

            float far = UnitView.DepthCompensation(TiltCam, new Vector3(0f, 0f, 60f));
            Assert.That(far, Is.LessThanOrEqualTo(1.5f), "clamped above");
            float near = UnitView.DepthCompensation(TiltCam, new Vector3(0f, 0f, -11f));
            Assert.That(near, Is.GreaterThanOrEqualTo(0.7f), "clamped below");
        }
    }
}
