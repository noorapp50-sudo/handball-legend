using System;

namespace Handball.Core
{
    /// <summary>
    /// Locomotion: turns a desired direction and speed into velocity and position, with acceleration
    /// limits and the court / goal-area constraints of the rules.
    /// </summary>
    public static class PlayerMotor
    {
        public static void Step(Player p, float dt, int keepOutOfGoalAreaSide)
        {
            if (!p.IsActive) return;

            float maxSpeed = p.MaxSpeed(p.State);
            Vec3 desiredVel = p.DesiredDirection.LengthXZ > 1e-4f
                ? p.DesiredDirection.Flat * (maxSpeed * Clamp01(p.DesiredSpeed))
                : Vec3.Zero;

            Vec3 current = new Vec3(p.Velocity.X, 0f, p.Velocity.Z);
            Vec3 delta = desiredVel - current;
            bool speedingUp = desiredVel.SqrLength > current.SqrLength;
            float maxDelta = (speedingUp ? p.MaxAcceleration : HandballSpec.Tuning.Deceleration) * dt;
            if (delta.Length > maxDelta) delta = delta.Normalized * maxDelta;
            p.Velocity = new Vec3(current.X + delta.X, 0f, current.Z + delta.Z);

            Vec3 next = p.Position + p.Velocity * dt;

            // court boundaries: keep the player inside the field of play
            next.X = Clamp(next.X, -CourtGeometry.HalfL + 0.3f, CourtGeometry.HalfL - 0.3f);
            next.Z = Clamp(next.Z, -CourtGeometry.HalfW + 0.15f, CourtGeometry.HalfW - 0.15f);

            if (keepOutOfGoalAreaSide != 0 && CourtGeometry.IsInsideGoalArea(next, keepOutOfGoalAreaSide))
            {
                next = CourtGeometry.ClampToCourt(next, keepOutOfGoalAreaSide, 0.3f);
                p.Velocity = new Vec3(p.Velocity.X, 0f, p.Velocity.Z) * 0.2f;
            }

            float travelled = (next - p.Position).LengthXZ;
            p.DistanceCovered += travelled;
            p.Position = new Vec3(next.X, 0f, next.Z);

            // facing follows movement unless the brain or the ball sets it explicitly
            if (p.Velocity.LengthXZ > 0.4f && p.State != PlayerState.Blocking && p.State != PlayerState.Carry)
            {
                float target = (float)Math.Atan2(p.Velocity.Z, p.Velocity.X);
                p.Facing = LerpAngle(p.Facing, target, Math.Min(1f, HandballSpec.Tuning.TurnRate * dt));
            }

            // stamina
            float speed = p.Velocity.LengthXZ;
            if (speed > 3f)
                p.Stamina = Math.Max(0f, p.Stamina - speed * dt * HandballSpec.Tuning.StaminaDrainPerMetre);
            else
                p.Stamina = Math.Min(1f, p.Stamina + dt * HandballSpec.Tuning.StaminaRecoveryPerSecond);
        }

        public static void FaceTowards(Player p, Vec3 point, float dt)
        {
            Vec3 d = point - p.Position;
            if (d.LengthXZ < 0.05f) return;
            float target = (float)Math.Atan2(d.Z, d.X);
            p.Facing = LerpAngle(p.Facing, target, Math.Min(1f, 12f * dt));
        }

        public static float LerpAngle(float a, float b, float t)
        {
            float diff = b - a;
            while (diff > Math.PI) diff -= 2f * (float)Math.PI;
            while (diff < -Math.PI) diff += 2f * (float)Math.PI;
            return a + diff * t;
        }

        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
