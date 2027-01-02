using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Mannequin
{
    /// <summary>
    /// The white man's body: smooth swellings round the bones melted into one another, and a net drawn over what came out. The head and the hands
    /// are pieces of their own, finer than the rest, set into it as into a jointed doll. Every corner knows which bones carry it and how far it is
    /// from the seams of the joints.
    /// </summary>
    public sealed class Flesh
    {
        public readonly List<V3> At = new List<V3>(), Out = new List<V3>();
        public readonly List<int> Faces = new List<int>();
        /// <summary>Four to a corner.</summary>
        public readonly List<int> Bones = new List<int>();
        public readonly List<float> Weights = new List<float>();
        /// <summary>To a corner: metres to the seam of elbow or knee, of shoulder or hip, of waist or ankle; and how open it lies to the sky.</summary>
        public readonly List<(float mid, float root, float ring, float open)> Seams = new List<(float, float, float, float)>();

        // ------------------------------------------------------------------ What it is made of

        static float Min(float a, float b, float k)
        {
            var h = Math.Max(k - Math.Abs(a - b), 0) / k;

            return Math.Min(a, b) - h * h * k / 4;
        }

        static float Max(float a, float b, float k) => -Min(-a, -b, k);

        static float Egg(V3 p, float x, float y, float z, float rx, float ry, float rz)
        {
            float a = (p.X - x) / rx, b = (p.Y - y) / ry, c = (p.Z - z) / rz;
            var k0 = (float)Math.Sqrt(a * a + b * b + c * c);
            a /= rx;
            b /= ry;
            c /= rz;
            var k1 = (float)Math.Sqrt(a * a + b * b + c * c);

            return k1 < 1e-6f ? -Math.Min(rx, Math.Min(ry, rz)) : k0 * (k0 - 1) / k1;
        }

        static float Rod(V3 p, V3 a, V3 b, float ra, float rb)
        {
            V3 pa = p - a, ba = b - a;
            var h = Math.Max(0, Math.Min(1, V3.Dot(pa, ba) / V3.Dot(ba, ba)));

            return (pa - ba * h).Length - (ra + (rb - ra) * h);
        }

        static readonly V3 along = Frame.Along(1), palm = Frame.Palm(1), shoulder = Frame.Rest[(int)Bone.ArmR], elbow = Frame.Rest[(int)Bone.ForearmR], wrist = Frame.Rest[(int)Bone.HandR];

        static float Torso(V3 p)
        {
            var d = Egg(p, 0, 0.972f, -0.004f, 0.146f, 0.100f, 0.094f);
            d = Min(d, Egg(p, 0.070f, 0.910f, -0.044f, 0.078f, 0.084f, 0.066f), 0.035f);
            d = Min(d, Egg(p, 0, 1.090f, 0.004f, 0.121f, 0.125f, 0.084f), 0.060f);
            d = Min(d, Egg(p, 0, 1.275f, -0.012f, 0.149f, 0.168f, 0.102f), 0.060f);
            d = Min(d, Egg(p, 0.068f, 1.342f, 0.054f, 0.080f, 0.056f, 0.040f), 0.035f);
            d = Min(d, Egg(p, 0.078f, 1.365f, -0.078f, 0.070f, 0.092f, 0.032f), 0.050f);
            d = Min(d, Rod(p, new V3(0.02f, 1.470f, -0.030f), new V3(0.150f, 1.438f, -0.016f), 0.046f, 0.047f), 0.050f);
            // The groove down the back and the chest's middle.
            d = Max(d, 0.012f - new V3(p.X, (p.Y - 1.24f) * 0.05f, p.Z + 0.128f).Length, 0.030f);
            d = Max(d, 0.006f - new V3(p.X, (p.Y - 1.33f) * 0.10f, p.Z - 0.106f).Length, 0.020f);

            return d;
        }

        static float ArmOf(V3 p)
        {
            var fore = elbow + along * 0.245f;
            var d = Rod(p, shoulder + new V3(0.002f, 0.002f, 0), shoulder + along * 0.11f, 0.058f, 0.045f);
            d = Min(d, Rod(p, shoulder, elbow, 0.046f, 0.037f), 0.030f);
            d = Min(d, Rod(p, shoulder + along * 0.10f + new V3(0, 0, 0.014f), shoulder + along * 0.215f + new V3(0, 0, 0.012f), 0.038f, 0.034f), 0.030f);
            d = Min(d, Rod(p, shoulder + along * 0.08f - new V3(0, 0, 0.016f), shoulder + along * 0.20f - new V3(0, 0, 0.012f), 0.038f, 0.034f), 0.030f);
            d = Min(d, Rod(p, elbow, fore, 0.037f, 0.0262f), 0.020f);
            d = Min(d, Rod(p, elbow + along * 0.035f, elbow + along * 0.110f, 0.0415f, 0.0365f), 0.040f);

            return d;
        }

        static float LegOf(V3 p)
        {
            var d = Rod(p, new V3(0.099f, 0.885f, 0), new V3(0.100f, 0.520f, 0.004f), 0.081f, 0.050f);
            d = Min(d, Rod(p, new V3(0.103f, 0.790f, 0.024f), new V3(0.100f, 0.610f, 0.018f), 0.063f, 0.047f), 0.040f);
            d = Min(d, Egg(p, 0.124f, 0.890f, -0.012f, 0.056f, 0.110f, 0.076f), 0.050f);
            d = Min(d, Egg(p, 0.100f, 0.508f, 0.016f, 0.045f, 0.056f, 0.043f), 0.030f);
            d = Min(d, Rod(p, new V3(0.100f, 0.480f, 0.002f), new V3(0.104f, 0.105f, -0.012f), 0.044f, 0.031f), 0.030f);
            d = Min(d, Rod(p, new V3(0.104f, 0.405f, -0.022f), new V3(0.104f, 0.300f, -0.022f), 0.048f, 0.040f), 0.045f);
            d = Min(d, Rod(p, new V3(0.104f, 0.092f, -0.014f), new V3(0.104f, 0.060f, -0.016f), 0.034f, 0.034f), 0.020f);
            d = Min(d, Egg(p, 0.104f, 0.034f, -0.044f, 0.033f, 0.036f, 0.036f), 0.030f);
            d = Min(d, Rod(p, new V3(0.104f, 0.062f, 0.002f), new V3(0.109f, 0.030f, 0.100f), 0.036f, 0.027f), 0.035f);
            d = Min(d, Egg(p, 0.110f, 0.024f, 0.108f, 0.046f, 0.026f, 0.046f), 0.030f);
            d = Min(d, Egg(p, 0.110f, 0.018f, 0.152f, 0.040f, 0.019f, 0.044f), 0.025f);

            return Max(d, -p.Y, 0.012f);
        }

        /// <summary>All but the head and the hands; both sides are alike.</summary>
        static float Trunk(V3 p)
        {
            p.X = Math.Abs(p.X);
            var d = Torso(p);
            d = Min(d, LegOf(p), 0.045f);
            d = Min(d, ArmOf(p), 0.045f);
            // The collar the neck stands in.
            var socket = Rod(p, new V3(0, 1.470f, -0.024f), new V3(0, 1.56f, -0.012f), 0.0595f, 0.066f);

            return Max(d, -socket, 0.010f);
        }

        static float HeadOf(V3 p)
        {
            p.X = Math.Abs(p.X);
            var d = Egg(p, 0, 1.702f, -0.012f, 0.0755f, 0.082f, 0.094f);
            d = Min(d, Egg(p, 0, 1.655f, 0.020f, 0.0610f, 0.080f, 0.070f), 0.040f);
            d = Min(d, Egg(p, 0, 1.604f, 0.048f, 0.034f, 0.026f, 0.034f), 0.050f);
            d = Min(d, Egg(p, 0.040f, 1.655f, 0.056f, 0.022f, 0.016f, 0.024f), 0.030f);
            d = Min(d, Egg(p, 0.020f, 1.697f, 0.072f, 0.030f, 0.011f, 0.016f), 0.025f);
            d = Max(d, -Egg(p, 0.030f, 1.676f, 0.101f, 0.021f, 0.012f, 0.018f), 0.018f);
            d = Min(d, Rod(p, new V3(0, 1.690f, 0.083f), new V3(0, 1.655f, 0.101f), 0.0065f, 0.0100f), 0.018f);
            d = Min(d, Egg(p, 0, 1.628f, 0.083f, 0.020f, 0.0055f, 0.0085f), 0.010f);
            d = Min(d, Egg(p, 0.0745f, 1.668f, -0.006f, 0.0075f, 0.027f, 0.016f), 0.010f);
            d = Min(d, Rod(p, new V3(0, 1.440f, -0.026f), new V3(0, 1.590f, -0.010f), 0.0535f, 0.0505f), 0.030f);
            // The two cords of the neck.
            d = Min(d, Rod(p, new V3(0.022f, 1.478f, 0.018f), new V3(0.052f, 1.605f, -0.012f), 0.014f, 0.014f), 0.030f);

            return d;
        }

        /// <summary>The right hand: p by the wrist, across to the thumb, along the fingers, to where the palm looks.</summary>
        static float HandOf(V3 p)
        {
            float t = p.X, f = p.Y, n = p.Z;
            var bx = Math.Abs(t + 0.001f) - 0.026f - 0.05f * Math.Max(0, Math.Min(0.09f, f)) * 1.6f;
            var by = Math.Abs(f - 0.050f) - 0.034f;
            var bz = Math.Abs(n) - 0.0035f;
            var d = new V3(Math.Max(bx, 0), Math.Max(by, 0), Math.Max(bz, 0)).Length + Math.Min(0, Math.Max(bx, Math.Max(by, bz))) - 0.0105f;
            d = Min(d, Rod(p, new V3(0, -0.030f, 0), new V3(0, 0.014f, 0), 0.0240f, 0.0215f), 0.026f);

            for (var i = 0; i < 4; i++)
            {
                float across = 0.0295f - 0.0198f * i, from = i == 0 ? 0.090f : i == 1 ? 0.094f : i == 2 ? 0.091f : 0.084f, long_ = i == 0 ? 0.068f : i == 1 ? 0.077f : i == 2 ? 0.071f : 0.055f;
                var finger = Rod(p, new V3(across, from - 0.012f, 0), new V3(across * 1.08f, from + long_, 0.003f), 0.0098f, 0.0074f);
                d = Min(d, finger, 0.006f);
            }

            d = Min(d, Thumb(p), 0.014f);

            return d;
        }

        static float Thumb(V3 p) => Min(Rod(p, new V3(0.018f, 0.018f, 0.006f), new V3(0.046f, 0.056f, 0.012f), 0.0145f, 0.0112f), Rod(p, new V3(0.046f, 0.056f, 0.012f), new V3(0.058f, 0.090f, 0.013f), 0.0108f, 0.0082f), 0.008f);

        static V3 ByHand(V3 p)
        {
            var from = p - wrist;

            return new V3(from.Z, V3.Dot(from, along), V3.Dot(from, palm));
        }

        // ------------------------------------------------------------------ Which bones carry it

        static float Step(float a, float b, float x)
        {
            var t = Math.Max(0, Math.Min(1, (x - a) / (b - a)));

            return t * t * (3 - 2 * t);
        }

        void Carried((Bone bone, float much)[] by, bool left)
        {
            Array.Sort(by, (a, b) => b.much.CompareTo(a.much));
            float sum = 0;

            for (var i = 0; i < 4; i++)
            {
                sum += i < by.Length ? by[i].much : 0;
            }

            for (var i = 0; i < 4; i++)
            {
                var bone = i < by.Length ? by[i].bone : Bone.Hips;

                if (left)
                {
                    bone = bone >= Bone.ThighR ? bone - 4 : bone >= Bone.ShoulderR && bone <= Bone.ThumbR ? bone - 8 : bone;
                }

                Bones.Add((int)bone);
                Weights.Add(i < by.Length ? by[i].much / sum : 0);
            }
        }

        void CarryTrunk(V3 at, V3 to)
        {
            var left = at.X < 0;
            var p = new V3(Math.Abs(at.X), at.Y, at.Z);
            float torso = Torso(p), arm = ArmOf(p), leg = LegOf(p);
            // The arm's own: nearer to it than to the trunk.
            var armed = Step(-0.040f, 0.050f, torso - arm) * Step(-0.055f, 0.045f, V3.Dot(p - shoulder, along) + 0.012f);
            var crease = 0.925f - p.Y + (p.X - 0.096f) * 0.45f + Math.Max(0, p.Z) * 0.10f - Math.Max(0, -p.Z) * 0.35f;
            var legged = Step(-0.060f, 0.060f, crease) * (leg < torso + 0.08f ? 1 : 0) * (1 - armed);
            var rest = 1 - armed - legged;
            float waist = Step(-0.055f, 0.055f, p.Y - 1.065f), chest = Step(-0.070f, 0.070f, p.Y - 1.215f);
            var collar = Step(0.035f, 0.150f, p.X) * Step(1.300f, 1.420f, p.Y) * 0.75f * chest;
            var down = V3.Dot(p - elbow, along);
            var fore = Step(-0.034f, 0.034f, down);
            var twist = Math.Max(0, Math.Min(1, (down - 0.02f) / 0.21f));
            float shin = Step(-0.045f, 0.045f, 0.505f - p.Y), foot = Step(-0.030f, 0.030f, 0.088f - p.Y + Math.Max(0, p.Z - 0.02f) * 0.8f), toes = Step(-0.018f, 0.018f, p.Z - (Frame.Rest[(int)Bone.ToesR].Z));
            Carried(new[]
            {
                (Bone.Hips, rest * (1 - waist)), (Bone.Waist, rest * (waist - chest * waist)), (Bone.Chest, rest * waist * (chest - collar)), (Bone.ShoulderR, rest * waist * collar),
                (Bone.ArmR, armed * (1 - fore)), (Bone.ForearmR, armed * fore * (1 - twist)), (Bone.WristR, armed * fore * twist),
                (Bone.ThighR, legged * (1 - shin)), (Bone.ShinR, legged * shin * (1 - foot)), (Bone.FootR, legged * shin * foot * (1 - toes)), (Bone.ToesR, legged * shin * foot * toes),
            }, left);

            const float no = 0.1f;
            float Near(float d) => Math.Max(-no, Math.Min(no, d));
            var inArm = armed > 0.5f;
            var inLeg = legged > 0.5f;
            var mid = inArm ? Near(down) : inLeg ? Near(0.512f - p.Y) : -no;
            // Round the shoulder's ball; the arm itself has no more of it.
            var root = p.Y > 1.15f ? inArm && V3.Dot(p - shoulder, along) > 0.030f ? no : Near(0.086f - (p - shoulder).Length) : inArm ? no : Near(crease);
            var ring = inArm ? no : inLeg || p.Y < 0.99f ? Near(0.098f - p.Y - Math.Abs(p.Z) * 0.12f) : Near(p.Y - 1.082f - p.Z * 0.16f);
            Seams.Add((mid, root, ring, Open(Trunk, at, to, 0.045f)));
        }

        static float Open(Func<V3, float> body, V3 at, V3 to, float far) => Math.Max(0, Math.Min(1, (body(at + to * far) / far + body(at + to * far * 0.4f) / (far * 0.4f)) / 2));

        // ------------------------------------------------------------------ The net

        delegate void Carry(V3 at, V3 to);

        void Net(Func<V3, float> body, V3 low, V3 high, float cell, Carry carry)
        {
            int nx = (int)Math.Ceiling((high.X - low.X) / cell) + 1, ny = (int)Math.Ceiling((high.Y - low.Y) / cell) + 1, nz = (int)Math.Ceiling((high.Z - low.Z) / cell) + 1;
            var values = new float[nx * ny * nz];
            const int block = 4;

            Parallel.For(0, (ny + block - 1) / block, by =>
            {
                for (var bz = 0; bz < nz; bz += block)
                {
                    for (var bx = 0; bx < nx; bx += block)
                    {
                        // Whole blocks far from the skin are not looked at closer.
                        var middle = body(low + new V3(bx + block * 0.5f, by * block + block * 0.5f, bz + block * 0.5f) * cell);
                        var skip = Math.Abs(middle) > block * cell * 1.9f;

                        for (var y = by * block; y < Math.Min(ny, by * block + block); y++)
                        {
                            for (var z = bz; z < Math.Min(nz, bz + block); z++)
                            {
                                for (var x = bx; x < Math.Min(nx, bx + block); x++)
                                {
                                    values[(y * nz + z) * nx + x] = skip ? middle : body(low + new V3(x, y, z) * cell);
                                }
                            }
                        }
                    }
                }
            });

            float V(int x, int y, int z) => values[(y * nz + z) * nx + x];
            var made = new int[nx * ny * nz];
            var first = At.Count;

            for (var y = 0; y < ny - 1; y++)
            {
                for (var z = 0; z < nz - 1; z++)
                {
                    for (var x = 0; x < nx - 1; x++)
                    {
                        var n = 0;
                        var sum = new V3();

                        void Edge(int ax, int ay, int az, int bx, int by, int bz)
                        {
                            float a = V(x + ax, y + ay, z + az), b = V(x + bx, y + by, z + bz);

                            if (a < 0 != b < 0)
                            {
                                var t = a / (a - b);
                                sum += new V3(ax + (bx - ax) * t, ay + (by - ay) * t, az + (bz - az) * t);
                                n++;
                            }
                        }

                        for (var i = 0; i < 2; i++)
                        {
                            for (var k = 0; k < 2; k++)
                            {
                                Edge(0, i, k, 1, i, k);
                                Edge(i, 0, k, i, 1, k);
                                Edge(i, k, 0, i, k, 1);
                            }
                        }

                        if (n == 0)
                        {
                            continue;
                        }

                        var at = low + (new V3(x, y, z) + sum * (1f / n)) * cell;
                        var e = cell * 0.35f;
                        V3 Slope(V3 p) => new V3(body(p + new V3(e, 0, 0)) - body(p - new V3(e, 0, 0)), body(p + new V3(0, e, 0)) - body(p - new V3(0, e, 0)), body(p + new V3(0, 0, e)) - body(p - new V3(0, 0, e)));
                        var to = Slope(at).Normalized;
                        // Once onto the skin itself.
                        at -= to * Math.Max(-cell, Math.Min(cell, body(at)));
                        made[(y * nz + z) * nx + x] = At.Count + 1;
                        At.Add(at);
                        Out.Add(Slope(at).Normalized);
                    }
                }
            }

            int M(int x, int y, int z) => made[(y * nz + z) * nx + x] - 1;

            void Quad(int a, int b, int c, int d, bool turned)
            {
                if (a < 0 || b < 0 || c < 0 || d < 0)
                {
                    return;
                }

                if (turned)
                {
                    (b, d) = (d, b);
                }

                // Cut along the shorter way across.
                if ((At[a] - At[c]).Length <= (At[b] - At[d]).Length)
                {
                    Faces.AddRange(new[] { a, b, c, a, c, d });
                }
                else
                {
                    Faces.AddRange(new[] { a, b, d, b, c, d });
                }
            }

            for (var y = 1; y < ny - 1; y++)
            {
                for (var z = 1; z < nz - 1; z++)
                {
                    for (var x = 1; x < nx - 1; x++)
                    {
                        var here = V(x, y, z) < 0;

                        if (here != V(x + 1, y, z) < 0)
                        {
                            Quad(M(x, y - 1, z - 1), M(x, y, z - 1), M(x, y, z), M(x, y - 1, z), !here);
                        }

                        if (here != V(x, y + 1, z) < 0)
                        {
                            Quad(M(x - 1, y, z - 1), M(x - 1, y, z), M(x, y, z), M(x, y, z - 1), !here);
                        }

                        if (here != V(x, y, z + 1) < 0)
                        {
                            Quad(M(x - 1, y - 1, z), M(x, y - 1, z), M(x, y, z), M(x - 1, y, z), !here);
                        }
                    }
                }
            }

            for (var i = first; i < At.Count; i++)
            {
                carry(At[i], Out[i]);
            }
        }

        /// <summary>`fine`: 1 as it is drawn; less for a look from afar.</summary>
        public static Flesh Make(float fine = 1)
        {
            var made = new Flesh();
            const float no = 0.1f;
            made.Net(Trunk, new V3(-0.60f, -0.03f, -0.21f), new V3(0.60f, 1.56f, 0.24f), 0.0132f / fine, made.CarryTrunk);
            made.Net(HeadOf, new V3(-0.10f, 1.37f, -0.13f), new V3(0.10f, 1.80f, 0.13f), 0.0068f / fine, (at, to) =>
            {
                float neck = Step(-0.030f, 0.030f, at.Y - 1.478f), head = Step(-0.034f, 0.034f, at.Y - 1.580f + at.Z * 0.35f);
                made.Carried(new[] { (Bone.Chest, 1 - neck), (Bone.Neck, neck * (1 - head)), (Bone.Head, neck * head) }, false);
                made.Seams.Add((-no, -no, no, Open(HeadOf, at, to, 0.025f)));
            });

            // A hand is made once, in its own space, and set to both wrists.
            var hand = new Flesh();
            hand.Net(HandOf, new V3(-0.055f, -0.065f, -0.036f), new V3(0.085f, 0.195f, 0.040f), 0.0050f / fine, (at, to) => hand.Seams.Add((-no, -no, no, Open(HandOf, at, to, 0.012f))));

            for (var side = -1; side <= 1; side += 2)
            {
                var first = made.At.Count;

                for (var i = 0; i < hand.At.Count; i++)
                {
                    V3 p = hand.At[i], n = hand.Out[i];
                    V3 at = wrist + new V3(0, 0, p.X) + along * p.Y + palm * p.Z, to = new V3(0, 0, n.X) + along * n.Y + palm * n.Z;
                    made.At.Add(new V3(at.X * side, at.Y, at.Z));
                    made.Out.Add(new V3(to.X * side, to.Y, to.Z));
                    made.Seams.Add(hand.Seams[i]);
                    var thumb = Step(-0.004f, 0.006f, HandBut(p) - Thumb(p)) * Step(0.018f, 0.040f, p.Y);
                    float fingers = Step(-0.011f, 0.011f, p.Y - 0.092f) * (1 - thumb), tips = Step(-0.008f, 0.008f, p.Y - 0.132f);
                    made.Carried(new[] { (Bone.HandR, 1 - thumb - fingers), (Bone.FingersR, fingers * (1 - tips)), (Bone.TipsR, fingers * tips), (Bone.ThumbR, thumb) }, side < 0);
                }

                for (var i = 0; i < hand.Faces.Count; i += 3)
                {
                    // The hand's own space (thumb, fingers, palm) has other hands than the world's: one of the two is turned about.
                    var turned = side > 0;
                    made.Faces.Add(first + hand.Faces[i]);
                    made.Faces.Add(first + hand.Faces[i + (turned ? 2 : 1)]);
                    made.Faces.Add(first + hand.Faces[i + (turned ? 1 : 2)]);
                }
            }

            return made;
        }

        static float HandBut(V3 p)
        {
            var d = Rod(p, new V3(0.016f, 0.030f, 0), new V3(0.026f, 0.085f, 0), 0.014f, 0.014f);
            d = Math.Min(d, Rod(p, new V3(0, 0.02f, 0), new V3(0, 0.085f, 0), 0.024f, 0.028f));

            return Math.Min(d, Rod(p, new V3(0.0295f, 0.078f, 0), new V3(0.032f, 0.158f, 0.003f), 0.0098f, 0.0074f));
        }
    }
}
