using System;

namespace Handball.Core
{
    /// <summary>
    /// Goalkeeper behaviour. Positions on the arc, reads the shot after the expert delay
    /// (193 +/- 67 ms before release per the anticipation literature), commits to a side, and
    /// lets the engine resolve the save geometrically.
    /// </summary>
    public sealed class GoalkeeperAI
    {
        private readonly MatchEngine _m;
        private readonly Player _gk;
        private readonly Rng _rng;

        public float ReadTimer;
        public bool Committed;
        public float CommitZ;
        public float CommitY;
        public float CommitTimer;

        public GoalkeeperAI(MatchEngine engine, Player gk, Rng rng)
        {
            _m = engine;
            _gk = gk;
            _rng = rng;
        }

        private int DefendDir => _gk.Side == Side.Home ? -1 : 1;

        public void Tick(float dt)
        {
            if (_gk == null || !_gk.IsActive) return;
            Ball ball = _m.Ball;

            if (Committed)
            {
                CommitTimer += dt;
                if (CommitTimer > 0.9f || ball.Holder != null)
                {
                    Committed = false;
                    CommitTimer = 0f;
                }
            }

            bool incomingShot = ball.State == BallState.InFlight
                                && ball.LastTouchSide != _gk.Side
                                && IsHeadingAtGoal(ball);

            if (incomingShot)
            {
                ReadTimer += dt;
                if (!Committed && ReadTimer >= HandballSpec.Tuning.GkReadDelay + _rng.Range(-0.03f, 0.05f))
                {
                    PredictCrossing(ball, out float cz, out float cy);
                    Committed = true;
                    CommitTimer = 0f;
                    CommitZ = cz + _rng.Gaussian() * (0.32f * (1.15f - _gk.ReactionAttr));
                    CommitY = cy;
                }
            }
            else
            {
                ReadTimer = 0f;
                Committed = false;
                CommitTimer = 0f;
            }

            Vec3 target = Committed ? new Vec3(_gk.Position.X, 0f, CommitZ) : BasePosition();
            MoveTo(target, dt);
        }

        /// <summary>Stand on the arc, between the ball and the middle of the goal.</summary>
        public Vec3 BasePosition()
        {
            Vec3 goal = CourtGeometry.GoalCenter(DefendDir);
            Vec3 ball = _m.Ball.Position;
            Vec3 toBall = new Vec3(ball.X - goal.X, 0f, ball.Z - goal.Z);
            if (toBall.LengthXZ < 0.1f) toBall = new Vec3(-DefendDir, 0f, 0f);
            Vec3 dir = toBall.Flat;

            // depth off the line: further out for long shots, closer for close-range play
            float dist = toBall.LengthXZ;
            float depth = PlayerMotor.Clamp(0.55f + dist * 0.045f, 0.55f, 1.35f);

            // a shooter close in with the ball: step out and take the angle away instead of sitting on the line
            Player holder = _m.Ball.Holder;
            if (holder != null && holder.Side != _gk.Side)
            {
                float shotDist = CourtGeometry.DistanceToGoalLine(holder.Position, DefendDir);
                if (shotDist < 9f)
                {
                    float urgency = PlayerMotor.Clamp01((9f - shotDist) / 5f);
                    depth += 0.75f * urgency * (0.7f + 0.3f * _gk.ReactionAttr);
                }
            }
            depth = PlayerMotor.Clamp(depth, 0.55f, 2.1f);
            Vec3 pos = goal + dir * depth;
            pos = new Vec3(pos.X, 0f, PlayerMotor.Clamp(pos.Z, -2.2f, 2.2f));
            return pos;
        }

        private void MoveTo(Vec3 target, float dt)
        {
            Vec3 delta = new Vec3(target.X - _gk.Position.X, 0f, target.Z - _gk.Position.Z);
            float dist = delta.LengthXZ;
            float speed = HandballSpec.Tuning.GoalkeeperSpeed * (0.9f + 0.15f * _gk.ReactionAttr);
            if (dist > 0.05f)
            {
                _gk.DesiredDirection = delta.Normalized;
                _gk.DesiredSpeed = PlayerMotor.Clamp01(dist / Math.Max(0.35f, speed * dt));
                _gk.State = dist > 0.6f ? PlayerState.Run : PlayerState.Shuffle;
            }
            else
            {
                _gk.DesiredDirection = Vec3.Zero;
                _gk.DesiredSpeed = 0f;
                _gk.State = PlayerState.Idle;
            }
        }

        /// <summary>Where the ball will cross the goal plane, in the court's Z/Y.</summary>
        public void PredictCrossing(Ball ball, out float z, out float y)
        {
            float planeX = DefendDir * CourtGeometry.HalfL;
            float dx = planeX - ball.Position.X;
            float vx = ball.Velocity.X;
            float t = Math.Abs(vx) > 0.5f ? dx / vx : 0.4f;
            if (t < 0f) t = 0f;
            Vec3 p = BallPhysics.Predict(ball.Position, ball.Velocity, t);
            z = p.Z;
            y = p.Y;
        }

        private bool IsHeadingAtGoal(Ball ball)
        {
            float planeX = DefendDir * CourtGeometry.HalfL;
            bool towardPlane = DefendDir > 0 ? ball.Velocity.X > 2f : ball.Velocity.X < -2f;
            bool onNearSide = DefendDir > 0 ? ball.Position.X < planeX : ball.Position.X > planeX;
            return towardPlane && onNearSide;
        }
    }
}
