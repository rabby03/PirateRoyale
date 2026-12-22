using System;

namespace PirateRoyale.View
{
    /// <summary>Tuning archetype for <see cref="ShipFloatBody"/>.</summary>
    public enum ShipFloatClass { King, Ship, SmallShip, Skiff }

    /// <summary>
    /// Plain tuning data for one hull. All lengths are Unity metres (the
    /// View scale: HTML units / 100). Frequencies are the undamped natural
    /// frequencies of the heave/pitch/roll springs in Hz; damping values are
    /// damping ratios (0 = free oscillation, ~0.7 = well damped).
    /// </summary>
    public struct ShipFloatParams
    {
        public float Mass;
        /// <summary>Design draft (m): how deep the hull sits in the water.
        /// Net equilibrium penetration of the sample points is
        /// <c>Draft - FreeboardOffset</c>, so the origin rides at
        /// <c>surface - Draft + FreeboardOffset</c>.</summary>
        public float Draft;
        /// <summary>Body origin height above the mean surface at rest (m).</summary>
        public float FreeboardOffset;
        public float HeaveHz;
        public float HeaveDamping;
        public float PitchHz;
        public float PitchDamping;
        public float RollHz;
        public float RollDamping;
        public float MaxPitchDeg;
        public float MaxRollDeg;
        /// <summary>Extra pitch/heave response when surfing down a wave face.</summary>
        public float SurfStrength;
        /// <summary>Bow-up trim (deg) at planing speed.</summary>
        public float PlaningTrimDeg;
        /// <summary>Planing speed (m/s) at which full trim/lift is reached.</summary>
        public float PlaningSpeed;
        /// <summary>Pitch (rad) squat per (m/s^2) of forward acceleration.</summary>
        public float SquatPerAccel;
        /// <summary>Roll (rad) heel per (rad/s * m/s) of turn rate * speed.</summary>
        public float HeelPerTurn;

        public static ShipFloatParams ForClass(ShipFloatClass cls)
        {
            switch (cls)
            {
                case ShipFloatClass.King:
                    return new ShipFloatParams
                    {
                        Mass = 1200f, Draft = 0.10f, FreeboardOffset = 0.05f,
                        HeaveHz = 0.32f, HeaveDamping = 0.42f,
                        PitchHz = 0.38f, PitchDamping = 0.30f,
                        RollHz = 0.45f, RollDamping = 0.34f,
                        MaxPitchDeg = 13f, MaxRollDeg = 15f,
                        SurfStrength = 0.55f, PlaningTrimDeg = 2.2f, PlaningSpeed = 1.6f,
                        SquatPerAccel = 0.010f, HeelPerTurn = 0.05f
                    };
                case ShipFloatClass.Ship:
                    return new ShipFloatParams
                    {
                        Mass = 600f, Draft = 0.08f, FreeboardOffset = 0.05f,
                        HeaveHz = 0.45f, HeaveDamping = 0.40f,
                        PitchHz = 0.52f, PitchDamping = 0.28f,
                        RollHz = 0.60f, RollDamping = 0.32f,
                        MaxPitchDeg = 16f, MaxRollDeg = 18f,
                        SurfStrength = 0.75f, PlaningTrimDeg = 3.2f, PlaningSpeed = 1.4f,
                        SquatPerAccel = 0.016f, HeelPerTurn = 0.08f
                    };
                case ShipFloatClass.SmallShip:
                    return new ShipFloatParams
                    {
                        Mass = 250f, Draft = 0.06f, FreeboardOffset = 0.04f,
                        HeaveHz = 0.62f, HeaveDamping = 0.38f,
                        PitchHz = 0.70f, PitchDamping = 0.26f,
                        RollHz = 0.80f, RollDamping = 0.30f,
                        MaxPitchDeg = 20f, MaxRollDeg = 22f,
                        SurfStrength = 0.9f, PlaningTrimDeg = 4.0f, PlaningSpeed = 1.2f,
                        SquatPerAccel = 0.022f, HeelPerTurn = 0.11f
                    };
                default:
                    return new ShipFloatParams
                    {
                        Mass = 60f, Draft = 0.03f, FreeboardOffset = 0.02f,
                        HeaveHz = 0.85f, HeaveDamping = 0.45f,
                        PitchHz = 0.9f, PitchDamping = 0.35f,
                        RollHz = 1.0f, RollDamping = 0.4f,
                        MaxPitchDeg = 24f, MaxRollDeg = 26f,
                        SurfStrength = 0.4f, PlaningTrimDeg = 1.5f, PlaningSpeed = 1.0f,
                        SquatPerAccel = 0.01f, HeelPerTurn = 0.05f
                    };
            }
        }
    }

    /// <summary>
    /// Rigid-hull buoyancy in 3 DOF (heave, pitch, roll), integrated with
    /// sub-stepped semi-implicit Euler at up to 240 Hz.
    ///
    /// Each sample point is a spring-damper pushing against the animated
    /// surface: force = k * (penetration - draft) + c * (waterVelY - pointVelY).
    /// Summing the forces gives heave acceleration; summing force * along/across
    /// offsets gives pitch/roll torques. This is what makes a wave crest lift
    /// the bow before the stern, makes the hull overshoot and settle with real
    /// inertia, and lets the ship be carried by the vertical water velocity
    /// instead of lagging a kinematic lerp.
    ///
    /// On top of the point forces, hydrodynamic terms add the "surfing" feel:
    ///  - slope surf: running down a wave face adds pitch-down torque and a
    ///    heave drop proportional to slope * speed (gravity along the face);
    ///  - planing: bow-up trim and freeboard lift grow with speed^2-ish;
    ///  - squat: forward acceleration pitches the stern down, braking dives it;
    ///  - heel: turning at speed rolls the hull outward.
    ///
    /// Conventions: pitch &gt; 0 = bow up, roll &gt; 0 = starboard side down.
    /// Sample local axes: along &gt; 0 toward the bow, across &gt; 0 to starboard.
    /// This type deliberately has no UnityEngine dependency so EditMode tests
    /// can run it headless.
    /// </summary>
    public sealed class ShipFloatBody
    {
        public float HeaveY;
        public float HeaveVel;
        public float PitchDeg;
        public float PitchVelDeg;
        public float RollDeg;
        public float RollVelDeg;
        /// <summary>-1 climbing a face, +1 surfing down it (speed-weighted).</summary>
        public float SurfFactor;
        /// <summary>Mean penetration of the sample points (m); &gt; draft = pressed down.</summary>
        public float MeanPenetration;
        public bool Initialized { get; private set; }

        // Reused scratch buffers (caller-owned arrays are read, never stored).
        private const float MaxDt = 0.05f;
        private const float SubstepDt = 1f / 240f;

        /// <summary>External blow (collision, wave slap, splash-down): adds
        /// velocity directly. Positive pitchVel = bow kicked up, positive
        /// rollVel = starboard kicked down.</summary>
        public void ApplyImpulse(float heaveVel, float pitchVelDeg, float rollVelDeg)
        {
            if (!Initialized) return;
            HeaveVel = Clamp(HeaveVel + heaveVel, -2.5f, 2.5f);
            PitchVelDeg = Clamp(PitchVelDeg + pitchVelDeg, -90f, 90f);
            RollVelDeg = Clamp(RollVelDeg + rollVelDeg, -90f, 90f);
        }

        public void Reset()
        {
            Initialized = false;
            HeaveVel = 0f; PitchDeg = 0f; PitchVelDeg = 0f;
            RollDeg = 0f; RollVelDeg = 0f;
            SurfFactor = 0f; MeanPenetration = 0f;
        }

        /// <summary>
        /// Advances the body one frame.
        /// <paramref name="along"/>/<paramref name="across"/>: sample-point local
        /// offsets (m), bow/starboard positive.
        /// <paramref name="heights"/>: water surface height at each sample point.
        /// <paramref name="waterVelY"/>: vertical water velocity at each point
        /// (may be null = still water).
        /// <paramref name="slopeAlong"/>: (hBow-hStern)/length at the hull centre;
        /// positive = water rises toward the bow (climbing a face).
        /// <paramref name="fwdSpeed"/>: signed forward speed (m/s).
        /// <paramref name="fwdAccel"/>: forward acceleration (m/s^2).
        /// <paramref name="yawRate"/>: yaw rate (rad/s), + turning to starboard... 
        /// actually + = turning toward starboard (clockwise from above in Unity Y-up? caller supplies DeltaAngle/dt).
        /// </summary>
        public void Step(float dt,
            float[] along, float[] across, float[] heights, float[] waterVelY,
            float slopeAlong, float fwdSpeed, float fwdAccel, float yawRate,
            ShipFloatParams p)
        {
            int count = along != null ? along.Length : 0;
            Step(dt, along, across, heights, waterVelY, count,
                slopeAlong, fwdSpeed, fwdAccel, yawRate, p);
        }

        /// <summary>As <see cref="Step(float,float[],float[],float[],float[],float,float,float,float,ShipFloatParams)"/>
        /// but only the first <paramref name="count"/> samples are used, so
        /// callers can reuse fixed scratch buffers without allocating.</summary>
        public void Step(float dt,
            float[] along, float[] across, float[] heights, float[] waterVelY,
            int count,
            float slopeAlong, float fwdSpeed, float fwdAccel, float yawRate,
            ShipFloatParams p)
        {
            if (along == null || heights == null || across == null ||
                count <= 0 || count > along.Length ||
                count > heights.Length || count > across.Length)
                return;
            if (dt <= 0f) dt = 0.0001f;
            if (dt > MaxDt) dt = MaxDt;
            int n = count;

            float meanH = 0f;
            for (int i = 0; i < n; i++) meanH += heights[i];
            meanH /= n;

            if (!Initialized)
            {
                HeaveY = meanH + p.FreeboardOffset;
                HeaveVel = 0f;
                PitchDeg = Clamp(MathfDeg(MathfAtan(slopeAlong)), -p.MaxPitchDeg, p.MaxPitchDeg);
                RollDeg = 0f;
                Initialized = true;
            }

            // Speed factor 0..1+ for surf/planing terms.
            float speed01 = p.PlaningSpeed > 0f
                ? Clamp(Math.Abs(fwdSpeed) / p.PlaningSpeed, 0f, 1.5f)
                : 0f;
            // Surfing: moving and the face falls away toward the bow.
            SurfFactor = Clamp(-slopeAlong * 6f * speed01 * (fwdSpeed >= 0f ? 1f : -0.5f), -1f, 1f)
                         * p.SurfStrength;
            float planing = Clamp(Math.Abs(fwdSpeed) / Math.Max(0.01f, p.PlaningSpeed), 0f, 1f);
            planing *= planing; // lift grows with speed squared-ish

            int sub = Math.Max(1, (int)Math.Ceiling(dt / SubstepDt));
            float h = dt / sub;

            // Per-point spring/damper derived from the heave tuning so every
            // DOF shares one consistent stiffness scale.
            float wHeave = 2f * (float)Math.PI * Math.Max(0.05f, p.HeaveHz);
            float kPoint = p.Mass * wHeave * wHeave / n;
            float cPoint = 2f * p.HeaveDamping * p.Mass * wHeave / n;

            // Rotational inertias that reproduce the tuned pitch/roll
            // frequencies for this exact sample layout:
            //   wPitch^2 = sum(k*along^2)/Ipitch  =>  Ipitch = sum(k*along^2)/w^2
            float sumKAlong2 = 0f, sumKAcross2 = 0f;
            float sumAlong2 = 0f, sumAcross2 = 0f;
            for (int i = 0; i < n; i++)
            {
                sumKAlong2 += kPoint * along[i] * along[i];
                sumKAcross2 += kPoint * across[i] * across[i];
                sumAlong2 += along[i] * along[i];
                sumAcross2 += across[i] * across[i];
            }
            float iPitch = sumKAlong2 / Square(2f * (float)Math.PI * Math.Max(0.05f, p.PitchHz));
            float iRoll = sumKAcross2 / Square(2f * (float)Math.PI * Math.Max(0.05f, p.RollHz));
            if (iPitch < 1e-6f) iPitch = 1e-6f;
            if (iRoll < 1e-6f) iRoll = 1e-6f;
            // Per-point damping (from heave tuning) already stabilises the
            // rotational springs; the Pitch/RollDamping ratios are folded into
            // the rotational inertia choice above, so rotation tracks its own
            // frequency instead of inheriting the heave damping exactly.
            _ = sumAlong2; _ = sumAcross2;

            for (int s = 0; s < sub; s++)
            {
                float pitchRad = MathfDeg2Rad(PitchDeg);
                float rollRad = MathfDeg2Rad(RollDeg);
                float sinP = (float)Math.Sin(pitchRad), cosP = (float)Math.Cos(pitchRad);
                float sinR = (float)Math.Sin(rollRad), cosR = (float)Math.Cos(rollRad);
                float pitchVelRad = MathfDeg2Rad(PitchVelDeg);
                float rollVelRad = MathfDeg2Rad(RollVelDeg);

                float forceSum = 0f, torquePitch = 0f, torqueRoll = 0f, penSum = 0f;
                for (int i = 0; i < n; i++)
                {
                    // Point height on the rigid hull (small-angle exact enough):
                    // bow up raises +along points; starboard-down lowers +across.
                    float pointY = HeaveY + along[i] * sinP * cosR - across[i] * sinR * cosP;
                    float pen = heights[i] - pointY;
                    penSum += pen;
                    float pointVelY = HeaveVel + along[i] * pitchVelRad - across[i] * rollVelRad;
                    float wVel = waterVelY != null ? waterVelY[i] : 0f;
                    float eqPen = p.Draft - p.FreeboardOffset;
                    float f = kPoint * (pen - eqPen) + cPoint * (wVel - pointVelY);
                    forceSum += f;
                    torquePitch += f * along[i];
                    torqueRoll -= f * across[i]; // starboard force lifts starboard -> roll decreases
                }
                MeanPenetration = penSum / n;

                float accelHeave = forceSum / p.Mass;
                float accelPitch = torquePitch / iPitch; // rad/s^2, + = bow up
                float accelRoll = torqueRoll / iRoll;   // rad/s^2, + = starboard down
                // Dedicated rotational damping (c = 2*zeta*w*I) on top of the
                // per-point water damping, so Pitch/RollDamping tune independently.
                accelPitch -= pitchVelRad * 2f * p.PitchDamping * 2f * (float)Math.PI * Math.Max(0.05f, p.PitchHz) * 0.5f;
                accelRoll -= rollVelRad * 2f * p.RollDamping * 2f * (float)Math.PI * Math.Max(0.05f, p.RollHz) * 0.5f;

                // --- hydrodynamic / surfing terms ---
                // Gravity along the wave face: descending face (slopeAlong<0 while
                // moving forward) pitches the bow down and drops the hull into
                // the trough; climbing does the reverse.
                float surfPitchAccel = slopeAlong * 9.81f * 0.22f * p.SurfStrength
                                       * Clamp(Math.Abs(fwdSpeed) * 0.7f, 0f, 2f)
                                       * (fwdSpeed >= 0f ? 1f : -1f);
                accelPitch += surfPitchAccel;
                // Planing trim + lift.
                accelPitch += (MathfDeg2Rad(p.PlaningTrimDeg * planing) - pitchRad) * 1.2f * planing;
                accelHeave += 0.25f * planing * p.Draft * 2f; // small freeboard rise, bounded by springs
                // Acceleration squat / braking dive.
                accelPitch += fwdAccel * p.SquatPerAccel * 8f;
                // Heel out of a turn: yawRate>0 (turning to starboard) heels to port.
                accelRoll += -yawRate * Math.Abs(fwdSpeed) * p.HeelPerTurn * 6f;

                HeaveVel += accelHeave * h;
                HeaveVel = Clamp(HeaveVel, -2.5f, 2.5f);
                HeaveY += HeaveVel * h;

                PitchVelDeg += accelPitch * h * (180f / (float)Math.PI);
                // Extra global angular damping keeps the surf terms from pumping.
                PitchVelDeg -= PitchVelDeg * Math.Min(1f, 0.6f * h);
                PitchDeg += PitchVelDeg * h;

                RollVelDeg += accelRoll * h * (180f / (float)Math.PI);
                RollVelDeg -= RollVelDeg * Math.Min(1f, 0.6f * h);
                RollDeg += RollVelDeg * h;

                // Soft clamps: hitting the limit bleeds velocity instead of jitter.
                if (PitchDeg > p.MaxPitchDeg) { PitchDeg = p.MaxPitchDeg; PitchVelDeg = Math.Min(0f, PitchVelDeg); }
                else if (PitchDeg < -p.MaxPitchDeg) { PitchDeg = -p.MaxPitchDeg; PitchVelDeg = Math.Max(0f, PitchVelDeg); }
                if (RollDeg > p.MaxRollDeg) { RollDeg = p.MaxRollDeg; RollVelDeg = Math.Min(0f, RollVelDeg); }
                else if (RollDeg < -p.MaxRollDeg) { RollDeg = -p.MaxRollDeg; RollVelDeg = Math.Max(0f, RollVelDeg); }

            }

            if (!IsFinite(HeaveY) || !IsFinite(PitchDeg) || !IsFinite(RollDeg))
            {
                Reset();
                HeaveY = meanH + p.FreeboardOffset;
                Initialized = true;
            }
        }

        private static float Square(float v) => v * v;
        private static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
        private static float MathfAtan(float v) => (float)Math.Atan(v);
        private static float MathfDeg(float r) => r * (180f / (float)Math.PI);
        private static float MathfDeg2Rad(float d) => d * ((float)Math.PI / 180f);
        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
