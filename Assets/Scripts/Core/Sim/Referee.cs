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

            // the pair works the diagonal: the court referee follows the attack a few metres behind the ball,
            // the goal-line referee takes the defending goal line on the far side, which is the positioning a
            // modern two-referee system uses so one of them always sees the goal area
            int attackDir = engine.State.Possession == Side.Home ? 1 : -1;

            for (int i = 0; i < engine.Referees.Length; i++)
            {
                Referee r = engine.Referees[i];

                Vec3 target;
                if (i == 0)
                {
                    // court referee: behind the ball, on the ball side, never inside the 6 m area
                    float z = ball.Z * 0.55f - Math.Sign(ball.Z == 0f ? 1f : ball.Z) * 2.6f;
                    target = new Vec3(ball.X - attackDir * 4.2f, 0f, z);
                }
                else
                {
                    // goal-line referee: on the goal line of the team that is defending, off to the far side
                    float side = ball.Z >= 0f ? -1f : 1f;
                    target = new Vec3(attackDir * (CourtGeometry.HalfL - 1.6f), 0f, side * 6.2f);
                }

                target = CourtGeometry.ClampToCourt(target, attackDir, 0.5f);
                r.Target = target;
                r.Move(dt, i == 0 ? 7.2f : 6.6f);
            }
        }
    }
}
