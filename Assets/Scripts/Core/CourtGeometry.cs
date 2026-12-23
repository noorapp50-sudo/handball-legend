using System;

namespace Handball.Core
{
    /// <summary>
    /// Geometric queries on the IHF court. Goal line of the home team is at X = -20, the away team's at X = +20.
    /// "Side" below means the X sign of the goal being defended: -1 for home's goal, +1 for away's goal.
    /// </summary>
    public static class CourtGeometry
    {
        public const float HalfL = HandballSpec.HalfLength;   // 20
        public const float HalfW = HandballSpec.HalfWidth;    // 10
        public const float HalfGoal = HandballSpec.GoalWidth * 0.5f; // 1.5

        public static Vec3 GoalCenter(int side) => new Vec3(side * HalfL, 1f, 0f);

        public static Vec3 GoalLinePoint(int side, float z) => new Vec3(side * HalfL, 0f, z);

        /// <summary>True when the horizontal point lies inside the goal area (6 m D) of the given side.</summary>
        public static bool IsInsideGoalArea(Vec3 p, int side)
        {
            return DistanceOutsideGoalArea(p, side) < 0f;
        }

        /// <summary>
        /// Signed distance from the goal-area line: negative inside the area, positive outside.
        /// Straight section is 3 m wide at 6 m depth; beyond the posts it is a 6 m arc from the post centre.
        /// </summary>
        public static float DistanceOutsideGoalArea(Vec3 p, int side)
        {
            float dx = Math.Abs(p.X - side * HalfL);   // distance from the goal line
            float dz = Math.Abs(p.Z);
            if (dz <= HalfGoal)
                return dx - HandballSpec.GoalAreaDepth;

            float px = dx;
            float pz = dz - HalfGoal;
            float radial = (float)Math.Sqrt(px * px + pz * pz);
            return radial - HandballSpec.GoalAreaDepth;
        }

        /// <summary>Signed distance from the 9 m free-throw line (negative inside it).</summary>
        public static float DistanceOutsideFreeThrowLine(Vec3 p, int side)
        {
            float dx = Math.Abs(p.X - side * HalfL);
            float dz = Math.Abs(p.Z);
            if (dz <= HalfGoal)
                return dx - HandballSpec.FreeThrowLineDepth;
            float px = dx;
            float pz = dz - HalfGoal;
            return (float)Math.Sqrt(px * px + pz * pz) - HandballSpec.FreeThrowLineDepth;
        }

        /// <summary>Distance from the goal line along X (always positive).</summary>
        public static float DistanceToGoalLine(Vec3 p, int side) => Math.Abs(p.X - side * HalfL);

        public static bool IsInsideCourt(Vec3 p, float margin = 0f)
        {
            return Math.Abs(p.X) <= HalfL - margin && Math.Abs(p.Z) <= HalfW - margin;
        }

        /// <summary>
        /// Where a shot from <paramref name="from"/> towards the goal of <paramref name="side"/> should be aimed.
        /// <paramref name="aimZ"/> and <paramref name="aimY"/> are normalised target offsets in [-1,1] of the goal mouth.
        /// </summary>
        public static Vec3 GoalTargetPoint(int side, float aimZ, float aimY)
        {
            float z = aimZ * (HalfGoal - HandballSpec.BallRadius - 0.05f);
            float y = Math.Max(HandballSpec.BallRadius + 0.05f,
                Math.Min(HandballSpec.GoalHeight - HandballSpec.BallRadius - 0.05f,
                         0.5f + aimY * 0.5f * (HandballSpec.GoalHeight - 1f)));
            return new Vec3(side * HalfL, y, z);
        }

        /// <summary>True if the ball position is inside the goal mouth of the given side (already past the line).</summary>
        public static bool IsInGoalMouth(Vec3 ballPos, int side)
        {
            bool crossed = side > 0 ? ballPos.X >= HalfL : ballPos.X <= -HalfL;
            if (!crossed) return false;
            return Math.Abs(ballPos.Z) <= HalfGoal - HandballSpec.BallRadius * 0.5f
                   && ballPos.Y <= HandballSpec.GoalHeight - HandballSpec.BallRadius * 0.5f
                   && ballPos.Y >= -0.2f;
        }

        /// <summary>Point on the goal-area arc at a given angle around the goal (used for keeper positioning).</summary>
        public static Vec3 GoalAreaArcPoint(int side, float angleRadians, float offsetOutside = 0f)
        {
            float r = HandballSpec.GoalAreaDepth + offsetOutside;
            float x = side * HalfL - side * r * (float)Math.Cos(angleRadians);
            float z = r * (float)Math.Sin(angleRadians);
            if (Math.Abs(z) < HalfGoal && offsetOutside <= 0f)
            {
                // clamp onto the straight section so the keeper never stands behind the goal line
                z = Math.Sign(z == 0f ? 1f : z) * Math.Min(Math.Abs(z), HalfGoal - 0.1f);
                x = side * (HalfL - r);
            }
            return new Vec3(x, 0f, z);
        }

        /// <summary>Clamps a point to stay inside the court, optionally keeping it out of a goal area.</summary>
        public static Vec3 ClampToCourt(Vec3 p, int keepOutOfGoalAreaSide = 0, float margin = 0.2f)
        {
            float x = Math.Max(-HalfL + margin, Math.Min(HalfL - margin, p.X));
            float z = Math.Max(-HalfW + margin, Math.Min(HalfW - margin, p.Z));
            var q = new Vec3(x, 0f, z);
            if (keepOutOfGoalAreaSide != 0 && IsInsideGoalArea(q, keepOutOfGoalAreaSide))
            {
                // push radially out of the D
                float dx = Math.Abs(q.X - keepOutOfGoalAreaSide * HalfL);
                float dz = Math.Abs(q.Z);
                if (dz <= HalfGoal)
                {
                    q.X = keepOutOfGoalAreaSide * (HalfL - HandballSpec.GoalAreaDepth - 0.25f);
                }
                else
                {
                    float px = dx, pz = dz - HalfGoal;
                    float len = (float)Math.Sqrt(px * px + pz * pz);
                    if (len < 1e-4f) len = 1e-4f;
                    float target = HandballSpec.GoalAreaDepth + 0.25f;
                    float nx = px / len * target, nz = pz / len * target;
                    q.X = keepOutOfGoalAreaSide * HalfL - keepOutOfGoalAreaSide * nx;
                    q.Z = Math.Sign(p.Z == 0f ? 1f : p.Z) * (HalfGoal + nz);
                }
            }
            return q;
        }

        /// <summary>Point on the 6 m line directly in front of the goal at lateral offset z (clamped to the arc).</summary>
        public static Vec3 SixMetreLinePoint(int side, float z)
        {
            if (Math.Abs(z) <= HalfGoal)
                return new Vec3(side * (HalfL - HandballSpec.GoalAreaDepth), 0f, z);
            float dz = Math.Abs(z) - HalfGoal;
            float dxSq = HandballSpec.GoalAreaDepth * HandballSpec.GoalAreaDepth - dz * dz;
            float dx = dxSq > 0f ? (float)Math.Sqrt(dxSq) : 0f;
            return new Vec3(side * (HalfL - dx), 0f, z);
        }
    }
}
