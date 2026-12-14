using System;

namespace Wasteland.Sim
{
    /// <summary>A 2D position or direction on the ground plane, in fixed point. X = east, Y = north.</summary>
    [Serializable]
    public readonly struct FixVec2 : IEquatable<FixVec2>
    {
        public readonly Fix X;
        public readonly Fix Y;

        public FixVec2(Fix x, Fix y) { X = x; Y = y; }

        public static FixVec2 FromInts(int x, int y) => new FixVec2(Fix.FromInt(x), Fix.FromInt(y));
        public static readonly FixVec2 Zero = new FixVec2(Fix.Zero, Fix.Zero);

        public static FixVec2 operator +(FixVec2 a, FixVec2 b) => new FixVec2(a.X + b.X, a.Y + b.Y);
        public static FixVec2 operator -(FixVec2 a, FixVec2 b) => new FixVec2(a.X - b.X, a.Y - b.Y);
        public static FixVec2 operator *(FixVec2 a, Fix s) => new FixVec2(a.X * s, a.Y * s);
        public static FixVec2 operator /(FixVec2 a, Fix s) => new FixVec2(a.X / s, a.Y / s);
        public static bool operator ==(FixVec2 a, FixVec2 b) => a.X == b.X && a.Y == b.Y;
        public static bool operator !=(FixVec2 a, FixVec2 b) => !(a == b);

        public Fix SqrMagnitude => X * X + Y * Y;
        public Fix Magnitude => Fix.Sqrt(SqrMagnitude);

        public static Fix SqrDistance(FixVec2 a, FixVec2 b) => (a - b).SqrMagnitude;
        public static Fix Distance(FixVec2 a, FixVec2 b) => (a - b).Magnitude;

        public bool Equals(FixVec2 other) => this == other;
        public override bool Equals(object obj) => obj is FixVec2 v && v == this;
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();
        public override string ToString() => "(" + X + ", " + Y + ")";
    }
}
