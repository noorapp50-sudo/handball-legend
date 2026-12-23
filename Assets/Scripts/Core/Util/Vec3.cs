using System;

namespace Handball.Core
{
    /// <summary>Minimal engine-agnostic 3D vector. X = court length, Y = up, Z = court width.</summary>
    public struct Vec3 : IEquatable<Vec3>
    {
        public float X, Y, Z;

        public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }

        public static readonly Vec3 Zero = new Vec3(0f, 0f, 0f);
        public static readonly Vec3 Up = new Vec3(0f, 1f, 0f);

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator -(Vec3 a) => new Vec3(-a.X, -a.Y, -a.Z);
        public static Vec3 operator *(Vec3 a, float s) => new Vec3(a.X * s, a.Y * s, a.Z * s);
        public static Vec3 operator *(float s, Vec3 a) => a * s;
        public static Vec3 operator /(Vec3 a, float s) => new Vec3(a.X / s, a.Y / s, a.Z / s);

        public float Length => (float)Math.Sqrt(X * X + Y * Y + Z * Z);
        public float SqrLength => X * X + Y * Y + Z * Z;

        /// <summary>Horizontal (court-plane) length, ignoring height.</summary>
        public float LengthXZ => (float)Math.Sqrt(X * X + Z * Z);

        public Vec3 Normalized
        {
            get
            {
                float l = Length;
                return l > 1e-6f ? new Vec3(X / l, Y / l, Z / l) : Zero;
            }
        }

        public Vec3 Flat
        {
            get { var v = new Vec3(X, 0f, Z); return v.Normalized; }
        }

        public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);

        public static float Distance(Vec3 a, Vec3 b) => (a - b).Length;
        public static float DistanceXZ(Vec3 a, Vec3 b) => (a - b).LengthXZ;

        public static Vec3 Lerp(Vec3 a, Vec3 b, float t)
        {
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return new Vec3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
        }

        public static Vec3 MoveTowards(Vec3 from, Vec3 to, float maxDelta)
        {
            Vec3 d = to - from;
            float len = d.Length;
            if (len <= maxDelta || len < 1e-6f) return to;
            return from + d * (maxDelta / len);
        }

        public static Vec3 ClampMagnitude(Vec3 v, float max)
        {
            float sq = v.SqrLength;
            if (sq <= max * max || sq < 1e-9f) return v;
            return v * (max / (float)Math.Sqrt(sq));
        }

        public Vec3 WithY(float y) => new Vec3(X, y, Z);

        public override string ToString() => string.Format("({0:F2}, {1:F2}, {2:F2})", X, Y, Z);

        public bool Equals(Vec3 other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object obj) => obj is Vec3 v && Equals(v);
        public override int GetHashCode() => X.GetHashCode() ^ (Y.GetHashCode() << 2) ^ (Z.GetHashCode() >> 2);
    }
}
