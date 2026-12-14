using System;

namespace Wasteland.Sim
{
    /// <summary>
    /// Fixed-point number (48.16): a long holding the value times 65536.
    /// The simulation uses this instead of float so every machine computes exactly the same result,
    /// which lockstep multiplayer and replays depend on. Never put a float into game rules.
    /// Comfortable range: about +/- 2 billion, with a precision of 1/65536.
    /// </summary>
    [Serializable]
    public readonly struct Fix : IEquatable<Fix>, IComparable<Fix>
    {
        public const int Shift = 16;
        public const long OneRaw = 1L << Shift;

        public readonly long Raw;

        Fix(long raw) { Raw = raw; }

        public static Fix FromRaw(long raw) => new Fix(raw);
        public static Fix FromInt(int value) => new Fix((long)value << Shift);

        /// <summary>numerator / denominator, e.g. Fix.Ratio(3, 2) = 1.5. Use this for tuning numbers.</summary>
        public static Fix Ratio(int numerator, int denominator) => new Fix(((long)numerator << Shift) / denominator);

        /// <summary>
        /// Only for data authored by hand or for the camera/UI. Converting the same float literal gives
        /// the same result everywhere, but never convert values that came out of float math.
        /// </summary>
        public static Fix FromFloatUnsafe(float value) => new Fix((long)Math.Round(value * OneRaw));

        public float ToFloat() => Raw / (float)OneRaw;
        public int FloorToInt() => (int)(Raw >> Shift);
        public int RoundToInt() => (int)((Raw + (OneRaw >> 1)) >> Shift);

        public static readonly Fix Zero = new Fix(0);
        public static readonly Fix One = new Fix(OneRaw);
        public static readonly Fix Half = new Fix(OneRaw >> 1);
        public static readonly Fix MaxValue = new Fix(long.MaxValue);
        public static readonly Fix Epsilon = new Fix(1);

        public static Fix operator +(Fix a, Fix b) => new Fix(a.Raw + b.Raw);
        public static Fix operator -(Fix a, Fix b) => new Fix(a.Raw - b.Raw);
        public static Fix operator -(Fix a) => new Fix(-a.Raw);
        public static Fix operator *(Fix a, Fix b) => new Fix((a.Raw * b.Raw) >> Shift);
        public static Fix operator *(Fix a, int b) => new Fix(a.Raw * b);
        public static Fix operator /(Fix a, Fix b) => new Fix((a.Raw << Shift) / b.Raw);
        public static Fix operator /(Fix a, int b) => new Fix(a.Raw / b);

        public static bool operator ==(Fix a, Fix b) => a.Raw == b.Raw;
        public static bool operator !=(Fix a, Fix b) => a.Raw != b.Raw;
        public static bool operator <(Fix a, Fix b) => a.Raw < b.Raw;
        public static bool operator >(Fix a, Fix b) => a.Raw > b.Raw;
        public static bool operator <=(Fix a, Fix b) => a.Raw <= b.Raw;
        public static bool operator >=(Fix a, Fix b) => a.Raw >= b.Raw;

        public static Fix Abs(Fix a) => a.Raw < 0 ? new Fix(-a.Raw) : a;
        public static Fix Min(Fix a, Fix b) => a.Raw < b.Raw ? a : b;
        public static Fix Max(Fix a, Fix b) => a.Raw > b.Raw ? a : b;
        public static Fix Clamp(Fix v, Fix lo, Fix hi) => v.Raw < lo.Raw ? lo : (v.Raw > hi.Raw ? hi : v);

        /// <summary>Square root by integer arithmetic only (no floating point).</summary>
        public static Fix Sqrt(Fix a)
        {
            if (a.Raw <= 0) return Zero;
            // sqrt(raw / 2^16) * 2^16 = sqrt(raw * 2^16)
            return new Fix((long)ISqrt((ulong)a.Raw << Shift));
        }

        static ulong ISqrt(ulong n)
        {
            ulong result = 0;
            ulong bit = 1UL << 62;
            while (bit > n) bit >>= 2;
            while (bit != 0)
            {
                if (n >= result + bit)
                {
                    n -= result + bit;
                    result = (result >> 1) + bit;
                }
                else result >>= 1;
                bit >>= 2;
            }
            return result;
        }

        public bool Equals(Fix other) => Raw == other.Raw;
        public override bool Equals(object obj) => obj is Fix f && f.Raw == Raw;
        public override int GetHashCode() => Raw.GetHashCode();
        public int CompareTo(Fix other) => Raw.CompareTo(other.Raw);
        public override string ToString() => ToFloat().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }
}
