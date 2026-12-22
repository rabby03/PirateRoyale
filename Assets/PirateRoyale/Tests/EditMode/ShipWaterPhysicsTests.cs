using NUnit.Framework;
using PirateRoyale.View;
using UnityEngine;

namespace PirateRoyale.Tests
{
    public class ShipWaterPhysicsTests
    {
        private static readonly float[] Along = { 0.6f, -0.6f, 0.36f, 0.36f, -0.36f, -0.36f };
        private static readonly float[] Across = { 0f, 0f, -0.42f, 0.42f, -0.42f, 0.42f };

        private static float[] Flat(float h)
        {
            var a = new float[6];
            for (int i = 0; i < 6; i++) a[i] = h;
            return a;
        }

        private static ShipFloatBody SettledBody(ShipFloatParams p)
        {
            var body = new ShipFloatBody();
            var flat = Flat(0f);
            for (int i = 0; i < 240; i++)
                body.Step(1f / 60f, Along, Across, flat, null, 0f, 0f, 0f, 0f, p);
            return body;
        }

        [Test] public void SettlesAtFreeboardOnFlatWater()
        {
            var p = ShipFloatParams.ForClass(ShipFloatClass.Ship);
            var body = SettledBody(p);
            Assert.That(body.HeaveY, Is.EqualTo(p.FreeboardOffset - p.Draft).Within(0.02f),
                "origin settles so points sit `draft` under the surface");
            Assert.That(Mathf.Abs(body.PitchDeg), Is.LessThan(0.5f));
            Assert.That(Mathf.Abs(body.RollDeg), Is.LessThan(0.5f));
            Assert.That(Mathf.Abs(body.HeaveVel), Is.LessThan(0.05f));
        }

        [Test] public void StepInputOvershootsThenSettles()
        {
            var p = ShipFloatParams.ForClass(ShipFloatClass.Ship);
            var body = new ShipFloatBody();
            var flat = Flat(0f);
            body.Step(1f / 60f, Along, Across, flat, null, 0f, 0f, 0f, 0f, p);
            float startY = body.HeaveY;
            var raised = Flat(0.15f);
            float maxY = float.NegativeInfinity;
            for (int i = 0; i < 600; i++)
            {
                body.Step(1f / 60f, Along, Across, raised, null, 0f, 0f, 0f, 0f, p);
                maxY = Mathf.Max(maxY, body.HeaveY);
            }
            float target = 0.15f + p.FreeboardOffset - p.Draft;
            Assert.That(body.HeaveY, Is.EqualTo(target).Within(0.02f));
            Assert.That(maxY, Is.GreaterThan(target), "underdamped hull overshoots like a real hull");
            Assert.That(startY, Is.LessThanOrEqualTo(0.051f));
        }

        [Test] public void WaveSlopePitchesAndRollsHull()
        {
            var p = ShipFloatParams.ForClass(ShipFloatClass.Ship);
            var body = SettledBody(p);
            // Bow on a crest, stern in a trough; starboard raised.
            var h = new float[6];
            for (int i = 0; i < 6; i++) h[i] = (Along[i] > 0 ? 0.08f : -0.08f) + 0.1f;
            h[3] += 0.06f; h[5] += 0.06f; // starboard quarters higher
            float slope = (h[0] - h[1]) / 1.2f;
            for (int i = 0; i < 300; i++)
                body.Step(1f / 60f, Along, Across, h, null, slope, 0f, 0f, 0f, p);
            Assert.That(body.PitchDeg, Is.GreaterThan(3f), "bow lifted by the crest");
            Assert.That(body.PitchDeg, Is.LessThan(p.MaxPitchDeg));
            Assert.That(body.RollDeg, Is.LessThan(-1.5f), "starboard lifted by higher water there");
            Assert.That(body.HeaveY, Is.GreaterThan(0.05f));
        }

        [Test] public void SurfingDownFaceDivesAndClimbingFaceLifts()
        {
            var p = ShipFloatParams.ForClass(ShipFloatClass.Ship);

            ShipFloatBody Run(float slope, float speed)
            {
                var b = SettledBody(p);
                var h = new float[6];
                for (int i = 0; i < 6; i++) h[i] = Along[i] * slope;
                for (int i = 0; i < 120; i++)
                    b.Step(1f / 60f, Along, Across, h, null, slope, speed, 0f, 0f, p);
                return b;
            }

            // slopeAlong < 0: water falls away toward the bow (descending face).
            var downhill = Run(-0.12f, 1.4f);
            var uphill = Run(0.12f, 1.4f);

            Assert.That(downhill.SurfFactor, Is.GreaterThan(0.2f), "classified as surfing");
            Assert.That(uphill.SurfFactor, Is.LessThan(-0.2f), "classified as climbing");
            Assert.That(downhill.PitchDeg, Is.LessThan(uphill.PitchDeg - 2f),
                "surfing pitches the bow down the face vs climbing");
        }

        [Test] public void CollisionImpulseRocksHullAndRecovers()
        {
            var p = ShipFloatParams.ForClass(ShipFloatClass.Ship);
            var body = SettledBody(p);
            body.ApplyImpulse(0.4f, 25f, -30f);
            Assert.That(body.RollVelDeg, Is.LessThan(-10f));
            var flat = Flat(0f);
            for (int i = 0; i < 480; i++)
                body.Step(1f / 60f, Along, Across, flat, null, 0f, 0f, 0f, 0f, p);
            Assert.That(Mathf.Abs(body.RollDeg), Is.LessThan(1f), "recovers upright");
            Assert.That(Mathf.Abs(body.PitchDeg), Is.LessThan(1f));
            Assert.That(body.HeaveY, Is.EqualTo(p.FreeboardOffset - p.Draft).Within(0.03f));
        }

        [Test] public void WaterVelocityCarriesHull()
        {
            var p = ShipFloatParams.ForClass(ShipFloatClass.Ship);
            var body = SettledBody(p);
            var flat = Flat(0f);
            var rising = new float[6];
            for (int i = 0; i < 6; i++) rising[i] = 2f; // water rushing upward 2 m/s
            Assert.That(body.HeaveVel, Is.EqualTo(0f).Within(0.05f), "settled on still water");
            for (int i = 0; i < 30; i++)
                body.Step(1f / 60f, Along, Across, flat, rising, 0f, 0f, 0f, 0f, p);
            Assert.That(body.HeaveVel, Is.GreaterThan(0.1f), "upward water velocity drags hull up");
        }

        [Test] public void StabilityHugeDtAndGarbageInputsStayFinite()
        {
            var p = ShipFloatParams.ForClass(ShipFloatClass.King);
            var body = new ShipFloatBody();
            var h = Flat(2f);
            for (int i = 0; i < 600; i++)
            {
                body.Step(0.5f, Along, Across, h, null, 3f, 9f, 8f, 5f, p);
                Assert.That(float.IsNaN(body.HeaveY) || float.IsInfinity(body.HeaveY), Is.False);
                Assert.That(float.IsNaN(body.PitchDeg) || float.IsInfinity(body.PitchDeg), Is.False);
            }
            Assert.That(Mathf.Abs(body.PitchDeg), Is.LessThanOrEqualTo(p.MaxPitchDeg + 0.01f));
            Assert.That(Mathf.Abs(body.RollDeg), Is.LessThanOrEqualTo(p.MaxRollDeg + 0.01f));
            // Null/empty inputs are no-ops, not exceptions.
            body.Step(1f / 60f, null, null, null, null, 0f, 0f, 0f, 0f, p);
            body.Step(1f / 60f, new float[0], new float[0], new float[0], null, 0f, 0f, 0f, 0f, p);
        }

        [Test] public void KingRespondsSlowerThanSloop()
        {
            var fast = SettledBody(ShipFloatParams.ForClass(ShipFloatClass.SmallShip));
            var slow = SettledBody(ShipFloatParams.ForClass(ShipFloatClass.King));
            // Both start by stepping onto raised water from rest at flat level:
            var boards = new[]
            {
                ShipFloatParams.ForClass(ShipFloatClass.SmallShip),
                ShipFloatParams.ForClass(ShipFloatClass.King)
            };
            var bodies = new[] { fast, slow };
            var raised = Flat(0.2f);
            float[] frac = new float[2];
            for (int k = 0; k < 2; k++)
            {
                float startY = boards[k].FreeboardOffset - boards[k].Draft; // settled on flat 0
                float targetY = startY + 0.2f;
                for (int i = 0; i < 10; i++)
                    bodies[k].Step(1f / 60f, Along, Across, raised, null,
                        0f, 0f, 0f, 0f, boards[k]);
                frac[k] = (bodies[k].HeaveY - startY) / (targetY - startY);
            }
            Assert.That(frac[0], Is.GreaterThan(frac[1]),
                "light sloop heaves onto a crest faster than the king ship");
        }
    }
}
