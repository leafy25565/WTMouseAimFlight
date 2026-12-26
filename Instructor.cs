using System;

namespace WTMouseAimFlight
{
    /// <summary>Everything the flight controller needs to know, in the plane's own axes.
    /// "R" = toward the right wing, "U" = toward the canopy, "F" = toward the nose. Angles in radians.</summary>
    public struct FlightInput
    {
        public float AimR, AimU, AimF;              // unit vector toward the aim circle
        public float UpR, UpU, UpF;                 // unit vector away from the planet
        public float VelR, VelU, VelF;              // surface velocity, m/s
        public float PitchRate, YawRate, RollRate;  // nose up / nose right / roll right, rad/s
        public float PitchAuth, YawAuth, RollAuth;  // angular acceleration at full stick, rad/s^2
        public bool Grounded;
        public bool PitchHeld, YawHeld, RollHeld;   // the player is flying this axis on the keyboard
        public float Dt;
    }

    public struct FlightOutput { public float Pitch, Yaw, Roll, Steer; }

    /// <summary>
    /// The "instructor": flies the plane toward the aim circle.
    /// Outer loop: aim error -> bank angle and wanted turn rates (with AoA and G limits).
    /// Inner loop: PI control on turn rate, scaled by how much control authority the plane really has.
    /// Deliberately free of Unity/KSP types so it can be tested outside the game.
    /// </summary>
    public class Instructor
    {
        // Player-tunable
        public float Response = 1f;     // 0.4 (gentle) .. 1.5 (snappy)
        public float MaxAoA = 20f;      // degrees
        public float MaxG = 12f;

        const float G0 = 9.81f, Deg = 0.0174532925f;
        readonly AxisLoop pitch = new AxisLoop(3.0f, 3.0f), yaw = new AxisLoop(2.0f, 1.0f), roll = new AxisLoop(4.0f, 0.6f);
        float lastRollErr;

        /// <summary>Forget everything learned (call when switching to another craft).</summary>
        public void Reset() { pitch.Reset(); yaw.Reset(); roll.Reset(); lastRollErr = 0f; }

        /// <summary>How far each loop has turned itself down to stop oscillating (1 = not at all).</summary>
        public float PitchTune { get { return pitch.Tune; } }
        public float RollTune { get { return roll.Tune; } }

        public FlightOutput Update(FlightInput s)
        {
            float speed = Sqrt(s.VelR * s.VelR + s.VelU * s.VelU + s.VelF * s.VelF);

            // --- Aim error as an angle split into "right" and "up" parts. Also works for targets behind us.
            float side = Sqrt(s.AimR * s.AimR + s.AimU * s.AimU);
            float theta = (float)Math.Atan2(side, s.AimF);
            float errR = 0f, errU = 0f;
            if (side > 1e-5f) { errR = theta * s.AimR / side; errU = theta * s.AimU / side; }
            else if (s.AimF < 0f) errU = theta;

            if (s.Grounded) return Ground(s, errR, errU, speed);

            // --- Where should the lift point? Gravity support + a pull toward the target.
            float response = Clamp(Response, 0.3f, 2.5f);
            // A plane too sluggish for its inner loops also gets a calmer aiming loop.
            float calm = Clamp(Math.Min(pitch.Tune, roll.Tune), 0.35f, 1f);
            float kAim = 1.6f * response * calm;
            float pull = Clamp(0.6f * kAim * speed / G0, 4f, 8f);
            float upLen = Sqrt(s.UpR * s.UpR + s.UpU * s.UpU);
            float eR = errR, eU = errU;
            if (upLen > 1e-3f)
            {
                // Small targets below the nose: push. Big ones: roll over and pull.
                float uR = s.UpR / upLen, uU = s.UpU / upLen;
                float vertical = errR * uR + errU * uU;
                if (vertical < 0f)
                {
                    float cut = (1f - SmoothStep(25f * Deg, 55f * Deg, theta)) * Clamp(upLen * 2f, 0f, 1f);
                    eR -= vertical * cut * uR;
                    eU -= vertical * cut * uU;
                }
            }
            float liftR = s.UpR + pull * eR, liftU = s.UpU + pull * eU;
            float liftLen = Sqrt(liftR * liftR + liftU * liftU);
            float rollErr = liftLen > 1e-4f ? (float)Math.Atan2(liftR, liftU) : 0f;
            // Near 180 deg either way round is fine: stick with the direction already chosen.
            if (Math.Abs(rollErr) > 150f * Deg && Math.Abs(lastRollErr) > 90f * Deg && rollErr * lastRollErr < 0f)
                rollErr += lastRollErr > 0f ? 2f * (float)Math.PI : -2f * (float)Math.PI;
            lastRollErr = rollErr;
            rollErr *= Clamp(liftLen * 2f, 0f, 1f);

            // --- Wanted turn rates
            float rollCmd = Clamp(2.5f * response * calm * rollErr, -3.5f, 3.5f);

            float aoa = 0f, slip = 0f, pitchCmd = kAim * errU;
            if (pitchCmd < 0f && Math.Abs(rollErr) > 1.2f) pitchCmd = 0f;  // mid-roll: don't push
            float airborne = Clamp((speed - 15f) / 25f, 0f, 1f);
            if (airborne > 0f && s.VelF > 1f)
            {
                aoa = (float)Math.Atan2(-s.VelU, s.VelF);
                slip = (float)Math.Atan2(s.VelR, s.VelF);
                float gRate = MaxG * G0 / Math.Max(speed, 20f);
                float hi = Math.Min(gRate, 4f * (MaxAoA * Deg - aoa));
                float lo = Math.Max(-0.5f * gRate, 4f * (-0.6f * MaxAoA * Deg - aoa));
                pitchCmd = Lerp(pitchCmd, Clamp(pitchCmd, lo, Math.Max(lo, hi)), airborne);
            }
            pitchCmd = Clamp(pitchCmd, -1.5f, 1.5f);

            // Rudder: fine aiming close to the target, otherwise just keep the turn coordinated.
            float fine = 1f - SmoothStep(8f * Deg, 25f * Deg, theta);
            float yawCmd = kAim * errR * (0.25f + 0.75f * fine) + 1.0f * slip * airborne * (1f - 0.7f * fine);
            yawCmd = Clamp(yawCmd, -0.6f, 0.6f);

            FlightOutput o;
            o.Pitch = pitch.Update(pitchCmd - s.PitchRate, s.PitchAuth, s.PitchHeld, s.Dt);
            o.Yaw = yaw.Update(yawCmd - s.YawRate, s.YawAuth, s.YawHeld, s.Dt);
            o.Roll = roll.Update(rollCmd - s.RollRate, s.RollAuth, s.RollHeld, s.Dt);
            o.Steer = 0f;
            return o;
        }

        FlightOutput Ground(FlightInput s, float errR, float errU, float speed)
        {
            pitch.ClearIntegral(); yaw.ClearIntegral(); roll.ClearIntegral(); lastRollErr = 0f;
            FlightOutput o;
            // Only ever rotate up on the runway; never push the nose wheel into the ground.
            o.Pitch = Clamp(3f * errU - 0.8f * s.PitchRate, 0f, 1f);
            float turn = Clamp(errR, -0.6f, 0.6f);
            o.Yaw = Clamp(2.5f * turn - 1.0f * s.YawRate, -1f, 1f);
            o.Roll = Clamp(1.5f * s.UpR - 0.5f * s.RollRate, -1f, 1f);    // keep the wings level
            o.Steer = Clamp((2f * turn - 0.6f * s.YawRate) / (1f + speed / 25f), -1f, 1f);
            return o;
        }

        internal static float Clamp(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }
        static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        static float Sqrt(float v) { return (float)Math.Sqrt(v); }
        static float SmoothStep(float a, float b, float x) { float t = Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3f - 2f * t); }
    }

    /// <summary>
    /// PI loop on turn rate for one axis. Watches for back-and-forth oscillation (slow control surfaces,
    /// wrong authority estimate) and turns its own gain down until it stops.
    /// </summary>
    class AxisLoop
    {
        readonly float kp, ki;
        float integral, sinceSwing, lastSwing;
        int swings;
        public float Tune = 1f;

        public AxisLoop(float kp, float ki) { this.kp = kp; this.ki = ki; }
        public void Reset() { ClearIntegral(); Tune = 1f; }
        public void ClearIntegral() { integral = sinceSwing = lastSwing = 0f; swings = 0; }

        public float Update(float rateErr, float authority, bool held, float dt)
        {
            if (held)   // player has this axis: let go of it, and don't learn from it
            {
                integral *= Math.Max(0f, 1f - 2f * dt);
                swings = 0;
                return 0f;
            }
            Watch(rateErr, dt);

            float auth = Instructor.Clamp(authority, 1.5f, 25f);   // stay sane if the estimate is off
            float gain = kp * Tune / auth;
            float p = gain * rateErr;
            float u = p + integral;
            bool windingUp = Math.Abs(u) >= 1f && u * rateErr > 0f;
            if (!windingUp) integral = Instructor.Clamp(integral + gain * ki * rateErr * dt, -1f, 1f);
            return Instructor.Clamp(p + integral, -1f, 1f);
        }

        void Watch(float e, float dt)
        {
            const float threshold = 0.06f;  // rad/s, ignores normal wobble
            sinceSwing += dt;
            if (sinceSwing > 1.6f) swings = 0;
            if (Math.Abs(e) > threshold && e * lastSwing <= 0f)
            {
                lastSwing = Math.Sign(e);
                if (sinceSwing < 1.6f && ++swings >= 4) { Tune = Math.Max(0.35f, Tune * 0.85f); swings = 2; }
                sinceSwing = 0f;
            }
            Tune = Math.Min(1f, Tune + 0.004f * dt);
        }
    }
}
