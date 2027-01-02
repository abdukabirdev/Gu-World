using System;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Mannequin
{
    /// <summary>A turn in space (a quaternion), with the same hands as Unity's: y up, z forward, x right; angles in degrees.</summary>
    public struct Turn
    {
        public float X, Y, Z, W;

        public Turn(float x, float y, float z, float w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public static readonly Turn None = new Turn(0, 0, 0, 1);
        const float Half = (float)Math.PI / 360;

        public static Turn operator *(Turn a, Turn b) => new Turn(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y + a.Y * b.W + a.Z * b.X - a.X * b.Z,
            a.W * b.Z + a.Z * b.W + a.X * b.Y - a.Y * b.X,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

        public static V3 operator *(Turn q, V3 v)
        {
            var u = new V3(q.X, q.Y, q.Z);
            var t = V3.Cross(u, v) * 2;

            return v + t * q.W + V3.Cross(u, t);
        }

        public Turn Back => new Turn(-X, -Y, -Z, W);

        public Turn Normalized
        {
            get
            {
                var k = 1 / (float)Math.Max(1e-9, Math.Sqrt(X * X + Y * Y + Z * Z + W * W));

                return new Turn(X * k, Y * k, Z * k, W * k);
            }
        }

        public static Turn About(V3 axis, float degrees)
        {
            var s = (float)Math.Sin(degrees * Half);

            return new Turn(axis.X * s, axis.Y * s, axis.Z * s, (float)Math.Cos(degrees * Half));
        }

        /// <summary>Nodding forward, turning to the right, leaning to the left: in Unity's order.</summary>
        public static Turn Euler(float pitch, float yaw, float roll) => About(new V3(0, 1, 0), yaw) * About(new V3(1, 0, 0), pitch) * About(new V3(0, 0, 1), roll);

        /// <summary>The turn that brings +z to `forward` and +y as near to `up` as can be.</summary>
        public static Turn Look(V3 forward, V3 up)
        {
            var z = forward.Normalized;
            var x = V3.Cross(up, z);
            x = x.Length > 1e-5f ? x.Normalized : V3.Cross(Math.Abs(z.Y) < 0.9f ? new V3(0, 1, 0) : new V3(1, 0, 0), z).Normalized;
            var y = V3.Cross(z, x);
            float m00 = x.X, m10 = x.Y, m20 = x.Z, m01 = y.X, m11 = y.Y, m21 = y.Z, m02 = z.X, m12 = z.Y, m22 = z.Z;
            var trace = m00 + m11 + m22;

            if (trace > 0)
            {
                var s = (float)Math.Sqrt(trace + 1) * 2;

                return new Turn((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, s / 4);
            }

            if (m00 > m11 && m00 > m22)
            {
                var s = (float)Math.Sqrt(1 + m00 - m11 - m22) * 2;

                return new Turn(s / 4, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
            }

            if (m11 > m22)
            {
                var s = (float)Math.Sqrt(1 + m11 - m00 - m22) * 2;

                return new Turn((m01 + m10) / s, s / 4, (m12 + m21) / s, (m02 - m20) / s);
            }

            var w = (float)Math.Sqrt(1 + m22 - m00 - m11) * 2;

            return new Turn((m02 + m20) / w, (m12 + m21) / w, w / 4, (m10 - m01) / w);
        }

        public static Turn Mix(Turn a, Turn b, float t)
        {
            var dot = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;
            var sign = dot < 0 ? -1f : 1f;
            dot = Math.Min(1, Math.Abs(dot));
            float p = 1 - t, q = t;

            if (dot < 0.9995f)
            {
                var angle = (float)Math.Acos(dot);
                var sin = (float)Math.Sin(angle);
                p = (float)Math.Sin(p * angle) / sin;
                q = (float)Math.Sin(q * angle) / sin;
            }

            q *= sign;

            return new Turn(a.X * p + b.X * q, a.Y * p + b.Y * q, a.Z * p + b.Z * q, a.W * p + b.W * q).Normalized;
        }

        /// <summary>That part of the turn that is about an axis of its own.</summary>
        public Turn Twist(V3 axis)
        {
            var along = X * axis.X + Y * axis.Y + Z * axis.Z;
            var made = new Turn(axis.X * along, axis.Y * along, axis.Z * along, W);

            return made.X * made.X + made.Y * made.Y + made.Z * made.Z + made.W * made.W < 1e-8f ? None : made.Normalized;
        }
    }
}
