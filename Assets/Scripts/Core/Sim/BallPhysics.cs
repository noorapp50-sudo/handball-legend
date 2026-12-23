using System;

namespace Handball.Core
{
    /// <summary>Ball flight, bounces and prediction. Gravity plus a simple quadratic drag term.</summary>
    public static class BallPhysics
    {
        public static void Step(Ball ball, float dt)
        {
            if (ball.State != BallState.InFlight && ball.State != BallState.Loose) return;

            Vec3 v = ball.Velocity;
            float speed = v.Length;
            Vec3 drag = speed > 0.01f ? v * (-HandballSpec.BallDrag * speed) : Vec3.Zero;
            v = v + (drag + new Vec3(0f, -HandballSpec.BallGravity, 0f)) * dt;

            Vec3 next = ball.Position + v * dt;

            if (next.Y < ball.Radius)
            {
                next.Y = ball.Radius;
                if (v.Y < 0f)
                {
                    v = new Vec3(v.X * 0.78f, -v.Y * 0.62f, v.Z * 0.78f);
                    if (Math.Abs(v.Y) < 0.6f) v = new Vec3(v.X, 0f, v.Z);
                }
            }

            ball.Position = next;
            ball.Velocity = v;
            ball.FlightTime += dt;
        }

        /// <summary>Position of the ball after <paramref name="t"/> seconds, assuming it does not bounce.</summary>
        public static Vec3 Predict(Vec3 pos, Vec3 vel, float t)
        {
            return pos + vel * t + new Vec3(0f, -0.5f * HandballSpec.BallGravity * t * t, 0f);
        }

        /// <summary>Launch velocity that makes the ball travel from <paramref name="from"/> to <paramref name="target"/> in t seconds.</summary>
        public static Vec3 SolveLaunch(Vec3 from, Vec3 target, float t)
        {
            if (t < 0.01f) t = 0.01f;
            Vec3 delta = target - from;
            float vx = delta.X / t;
            float vz = delta.Z / t;
            float vy = delta.Y / t + 0.5f * HandballSpec.BallGravity * t;
            return new Vec3(vx, vy, vz);
        }

        /// <summary>Flight time of a ball launched flat at the given speed over the given distance.</summary>
        public static float FlightTime(Vec3 from, Vec3 target, float speed)
        {
            float dist = (target - from).LengthXZ;
            if (speed < 0.1f) return 999f;
            return dist / speed;
        }
    }
}
