using System;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Minimal 3D vector used by pure game logic. Kept free of UnityEngine so the
    /// logic can be compiled and unit-tested outside of Unity. The Unity layer
    /// converts to and from <c>Vector3</c>.
    /// </summary>
    [Serializable]
    public readonly struct Float3 : IEquatable<Float3>
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public Float3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Float3 Zero => new Float3(0f, 0f, 0f);
        public static Float3 Up => new Float3(0f, 1f, 0f);
        public static Float3 Forward => new Float3(0f, 0f, 1f);
        public static Float3 Right => new Float3(1f, 0f, 0f);

        public float SqrMagnitude => X * X + Y * Y + Z * Z;
        public float Magnitude => (float)Math.Sqrt(SqrMagnitude);

        public bool IsFinite => IsFiniteFloat(X) && IsFiniteFloat(Y) && IsFiniteFloat(Z);

        public Float3 Normalized
        {
            get
            {
                float m = Magnitude;
                return m > 1e-6f ? this / m : Zero;
            }
        }

        public static Float3 operator +(Float3 a, Float3 b) => new Float3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Float3 operator -(Float3 a, Float3 b) => new Float3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Float3 operator -(Float3 a) => new Float3(-a.X, -a.Y, -a.Z);
        public static Float3 operator *(Float3 a, float s) => new Float3(a.X * s, a.Y * s, a.Z * s);
        public static Float3 operator *(float s, Float3 a) => a * s;
        public static Float3 operator /(Float3 a, float s) => new Float3(a.X / s, a.Y / s, a.Z / s);

        public static float Dot(Float3 a, Float3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static float Distance(Float3 a, Float3 b) => (a - b).Magnitude;

        /// <summary>Returns the vector shortened to <paramref name="maxLength"/> if it is longer.</summary>
        public static Float3 ClampMagnitude(Float3 v, float maxLength)
        {
            float sqr = v.SqrMagnitude;
            if (sqr <= maxLength * maxLength)
            {
                return v;
            }

            return v.Normalized * maxLength;
        }

        /// <summary>Moves <paramref name="current"/> towards <paramref name="target"/> by at most <paramref name="maxDelta"/>.</summary>
        public static Float3 MoveTowards(Float3 current, Float3 target, float maxDelta)
        {
            Float3 delta = target - current;
            float dist = delta.Magnitude;
            if (dist <= maxDelta || dist < 1e-6f)
            {
                return target;
            }

            return current + delta / dist * maxDelta;
        }

        public bool Equals(Float3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is Float3 other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = X.GetHashCode();
                h = (h * 397) ^ Y.GetHashCode();
                h = (h * 397) ^ Z.GetHashCode();
                return h;
            }
        }

        public override string ToString() => $"({X:0.###}, {Y:0.###}, {Z:0.###})";

        private static bool IsFiniteFloat(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    }
}
