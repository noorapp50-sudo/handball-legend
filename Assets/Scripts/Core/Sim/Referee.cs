using System;

namespace Handball.Core
{
    /// <summary>
    /// One of the two referees. They follow play on court, one behind the attack and one trailing on the
    /// opposite side, which is how a pair positions itself in modern handball. They never collide with play.
    /// </summary>
    public sealed class Referee
    {
        public int Id;
        public Vec3 Position;
        public Vec3 Target;
        public float Facing;

        public void Move(float dt, float speed)
        {
            Vec3 delta = Target - Position;
            float dist = delta.LengthXZ;
            if (dist < 0.05f) return;
            Vec3 step = delta.Flat * Math.Min(dist, speed * dt);
            Position = new Vec3(Position.X + step.X, 0f, Position.Z + step.Z);
            Facing = (float)Math.Atan2(step.Z, step.X);
        }
    }

    /// <summary>Places the two referees relative to the ball and the two goals.</summary>
    public static class RefereePositioning
    {
        public static void Update(MatchEngine engine, float dt)
        {
            if (engine.Referees == null) return;
            Vec3 ball = engine.Ball.Position;

            for (int i = 0; i < engine.Referees.Length; i++)
            {
                Referee r = engine.Referees[i];
                int dir = i == 0 ? 1 : -1;

                // trail the attack: one referee behind the ball, the other on the far side of the court
                Vec3 target = new Vec3(
                    ball.X - dir * 3.5f,
                    0f,
                    ball.Z * 0.4f + (i == 0 ? -3.2f : 3.2f));

                target = CourtGeometry.ClampToCourt(target, 0, 0.4f);
                r.Target = target;
                r.Move(dt, i == 0 ? 7.2f : 6.4f);
            }
        }
    }
}
