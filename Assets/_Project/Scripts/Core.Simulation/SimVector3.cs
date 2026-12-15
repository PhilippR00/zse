using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Deterministic pure-C# 3D position/direction value type for engine-free simulation math.
    /// </summary>
    public readonly struct SimVector3 : IEquatable<SimVector3>
    {
        public static readonly SimVector3 Zero = new SimVector3(0f, 0f, 0f);

        public float X { get; }
        public float Y { get; }
        public float Z { get; }

        public SimVector3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static float DistanceSquaredXZ(SimVector3 a, SimVector3 b)
        {
            float dx = a.X - b.X;
            float dz = a.Z - b.Z;
            return (dx * dx) + (dz * dz);
        }

        public static float DistanceXZ(SimVector3 a, SimVector3 b)
        {
            return (float)Math.Sqrt(DistanceSquaredXZ(a, b));
        }

        public static float Distance(SimVector3 a, SimVector3 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            float dz = a.Z - b.Z;
            return (float)Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        }

        public static SimVector3 operator +(SimVector3 a, SimVector3 b) => new SimVector3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static SimVector3 operator -(SimVector3 a, SimVector3 b) => new SimVector3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static SimVector3 operator *(SimVector3 v, float scalar) => new SimVector3(v.X * scalar, v.Y * scalar, v.Z * scalar);

        public SimVector3 NormalizedXZ()
        {
            float lenSq = (X * X) + (Z * Z);
            if (lenSq < 1e-8f)
            {
                return Zero;
            }

            float inv = 1f / (float)Math.Sqrt(lenSq);
            return new SimVector3(X * inv, 0f, Z * inv);
        }

        public static float DotXZ(SimVector3 a, SimVector3 b)
        {
            return (a.X * b.X) + (a.Z * b.Z);
        }

        public bool Equals(SimVector3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is SimVector3 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
    }
}
