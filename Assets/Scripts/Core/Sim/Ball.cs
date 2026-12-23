using System;

namespace Handball.Core
{
    public sealed class Ball
    {
        public Vec3 Position = new Vec3(0f, 1f, 0f);
        public Vec3 Velocity;
        public BallState State = BallState.Held;
        public Player Holder;
        public Player LastTouch;
        public Side LastTouchSide = Side.Home;
        public float FlightTime;
        public bool ScoredThisFlight;

        /// <summary>The outcome decided at release, so the flight and the event always agree.</summary>
        public ShotOutcome Outcome = ShotOutcome.None;
        public bool OutcomeLocked;

        public float Radius => HandballSpec.BallRadius;

        public void AttachTo(Player p)
        {
            Holder = p;
            State = BallState.Held;
            Velocity = Vec3.Zero;
            FlightTime = 0f;
            ScoredThisFlight = false;
            if (p != null)
            {
                LastTouch = p;
                LastTouchSide = p.Side;
            }
        }

        public void Release(Vec3 velocity)
        {
            OutcomeLocked = false;
            Outcome = ShotOutcome.None;
            Velocity = velocity;
            State = BallState.InFlight;
            Holder = null;
            FlightTime = 0f;
            ScoredThisFlight = false;
        }

        public void MakeLoose(Vec3 velocity)
        {
            Release(velocity);
            State = BallState.Loose;
        }

        /// <summary>Where a held ball sits relative to the player's hands.</summary>
        public Vec3 HeldPosition(Player p)
        {
            Vec3 fwd = new Vec3((float)Math.Cos(p.Facing), 0f, (float)Math.Sin(p.Facing));
            float h = p.IsGoalkeeper ? 1.45f : 1.35f;
            return p.Position + fwd * 0.35f + new Vec3(0f, h, 0f);
        }

        public Vec3 DribblePosition(Player p, float time)
        {
            float bounce = Math.Abs((float)Math.Sin(time * 5.2f));
            Vec3 fwd = new Vec3((float)Math.Cos(p.Facing), 0f, (float)Math.Sin(p.Facing));
            return p.Position + fwd * 0.55f + new Vec3(0f, 0.15f + bounce * 0.75f, 0f);
        }
    }
}
