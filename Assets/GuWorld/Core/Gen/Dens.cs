using System;
using System.Collections.Generic;
using System.Text;

namespace GuWorld.Core.Gen
{
    /// <summary>A thing set by hand: it stands exactly here, turned exactly so (its own space's foot, a quaternion, its scale).</summary>
    public sealed class Fixture
    {
        public string Name;
        public float X, Y, Z;
        public float Qx, Qy, Qz, Qw = 1;
        public float Size = 1;
        /// <summary>A tree's model in its kind's list.</summary>
        public int Model;
    }

    /// <summary>
    /// A wolf den as it was built in Blender (qingmao_life.py): the hollow rock itself, the ground trodden bare before it, the
    /// stones, trees, ferns and vines about it, the bones and the prints on its yard, the claw marks on its tree, the eyes inside.
    /// A place near it is told by how far it is ahead of the den's middle, out of its mouth (d), and how far to its right (l).
    /// </summary>
    public sealed class Den
    {
        /// <summary>The cave's middle; the ground's height there; the way its mouth looks, degrees from north.</summary>
        public Vec2 At;
        public float Ground, Turn;
        /// <summary>The rock near by, and the same plainer, for far off and for walking on (metres from the cave's middle, colours as the stones have them).</summary>
        public MeshData Cave, Far;
        /// <summary>The claw marks on the trunk of its tree (the same space, colours as the eye sees them).</summary>
        public MeshData Claws;
        /// <summary>What stands about it, by the models' names; what lies on its yard.</summary>
        public readonly List<Fixture> Things = new List<Fixture>(), Bones = new List<Fixture>();
        public V3[] Eyes;
        /// <summary>Where its mouth is, metres ahead of its middle.</summary>
        public const float Mouth = 11.6f;
        /// <summary>Half as wide as the hollow is at its widest, metres.</summary>
        const float Half = 2.7f;

        float sin, cos, d0, l0, step, low, each;
        int nd, nl;
        ushort[] heights;
        byte[] yard, rock, dark;

        /// <summary>A place of the world told from the den.</summary>
        public void Into(float x, float z, out float d, out float l)
        {
            float dx = x - At.X, dz = z - At.Z;
            d = sin * dx + cos * dz;
            l = cos * dx - sin * dz;
        }

        /// <summary>A place told from the den, in the world.</summary>
        public Vec2 Out(float d, float l) => new Vec2(At.X + sin * d + cos * l, At.Z + cos * d - sin * l);

        /// <summary>How much the den's own ground holds there: all of it about the cave, none at its sheet's edge.</summary>
        public float Share(float d, float l) =>
            Noise.Smooth(0, 6, Math.Min(Math.Min(d - d0, d0 + (nd - 1) * step - d), Math.Min(l - l0, l0 + (nl - 1) * step - l)));

        /// <summary>The ground before and under the den, metres.</summary>
        public float Height(float d, float l)
        {
            var u = Noise.Clamp((d - d0) / step, 0, nd - 1.001f);
            var v = Noise.Clamp((l - l0) / step, 0, nl - 1.001f);
            int i = (int)u, j = (int)v, k = i * nl + j;
            float a = u - i, b = v - j;

            return low + each * ((heights[k] * (1 - b) + heights[k + 1] * b) * (1 - a) + (heights[k + nl] * (1 - b) + heights[k + nl + 1] * b) * a);
        }

        static float Of(byte[] mask, float u, float v, int nd, int nl)
        {
            if (u < 0 || v < 0 || u >= nd - 1 || v >= nl - 1)
            {
                return 0;
            }

            int i = (int)u, j = (int)v, k = i * nl + j;
            float a = u - i, b = v - j;

            return ((mask[k] * (1 - b) + mask[k + 1] * b) * (1 - a) + (mask[k + nl] * (1 - b) + mask[k + nl + 1] * b) * a) / 255;
        }

        /// <summary>How far the ground is trodden bare, 0–1.</summary>
        public float Yard(float d, float l) => Of(yard, (d - d0) / step, (l - l0) / step, nd, nl);

        /// <summary>The sheet's corner (ahead, aside), its sides (metres) and how many dots it has each way.</summary>
        public (float d, float l, float deep, float wide, int rows, int columns) Sheeted => (d0 - step / 2, l0 - step / 2, nd * step, nl * step, nd, nl);

        /// <summary>For the ground's shader, two bytes a dot, rows going ahead of the den: how bare it is trodden, how little of the sky the rock over it leaves.</summary>
        public byte[] Picture()
        {
            var made = new byte[nd * nl * 2];

            for (var k = 0; k < yard.Length; k++)
            {
                made[k * 2] = yard[k];
                made[k * 2 + 1] = dark[k];
            }

            return made;
        }

        /// <summary>How dark the ground is under the rock, 0–1.</summary>
        public float Dark(float d, float l) => Of(dark, (d - d0) / step, (l - l0) / step, nd, nl);

        /// <summary>Whether the den's rock lies over the place, 0–1.</summary>
        public float Rock(float d, float l) => Of(rock, (d - d0) / step, (l - l0) / step, nd, nl);

        internal static Den Read(byte[] bytes, ref int at)
        {
            var den = new Den { At = new Vec2(Real(bytes, ref at), 0), Ground = Real(bytes, ref at) };
            den.At.Z = Real(bytes, ref at);
            den.Turn = Real(bytes, ref at);
            den.sin = (float)Math.Sin(den.Turn * Math.PI / 180);
            den.cos = (float)Math.Cos(den.Turn * Math.PI / 180);
            den.d0 = Real(bytes, ref at);
            den.l0 = Real(bytes, ref at);
            den.step = Real(bytes, ref at);
            den.nd = Whole(bytes, ref at);
            den.nl = Whole(bytes, ref at);
            den.low = Real(bytes, ref at);
            den.each = Real(bytes, ref at);
            den.heights = new ushort[den.nd * den.nl];
            Buffer.BlockCopy(bytes, at, den.heights, 0, den.heights.Length * 2);
            at += den.heights.Length * 2;
            den.yard = new byte[den.heights.Length];
            Buffer.BlockCopy(bytes, at, den.yard, 0, den.yard.Length);
            at += den.yard.Length;
            den.Cave = Sheet(bytes, ref at);
            den.Far = Sheet(bytes, ref at);

            foreach (var list in new[] { den.Things, den.Bones })
            {
                for (var n = Whole(bytes, ref at); n > 0; n--)
                {
                    var letters = bytes[at++];
                    var one = new Fixture { Name = Encoding.UTF8.GetString(bytes, at, letters) };
                    at += letters;
                    one.X = Real(bytes, ref at);
                    one.Y = Real(bytes, ref at);
                    one.Z = Real(bytes, ref at);
                    one.Qx = Real(bytes, ref at);
                    one.Qy = Real(bytes, ref at);
                    one.Qz = Real(bytes, ref at);
                    one.Qw = Real(bytes, ref at);
                    one.Size = Real(bytes, ref at);
                    list.Add(one);
                }
            }

            den.Claws = Sheet(bytes, ref at);
            den.Eyes = new V3[Whole(bytes, ref at)];

            for (var i = 0; i < den.Eyes.Length; i++)
            {
                den.Eyes[i] = new V3(Real(bytes, ref at), Real(bytes, ref at), Real(bytes, ref at));
            }

            den.Cover();

            return den;
        }

        /// <summary>Where the rock stands over the ground, and a step round it: nothing else grows or lies there; and where it roofs the ground over, so that it is dark.</summary>
        void Cover()
        {
            rock = new byte[nd * nl];
            dark = new byte[nd * nl];
            var top = new float[nd * nl];
            var bare = new bool[nd * nl];
            var roof = new bool[nd * nl];
            var p = Far.Positions;
            var t = Far.Triangles;
            var u = new float[3];
            var v = new float[3];
            var y = new float[3];

            for (var i = 0; i < t.Count; i += 3)
            {
                for (var k = 0; k < 3; k++)
                {
                    var c = t[i + k] * 3;
                    Into(At.X + p[c], At.Z + p[c + 2], out var d, out var l);
                    u[k] = (d - d0) / step;
                    v[k] = (l - l0) / step;
                    y[k] = Ground + p[c + 1];
                }

                var area = (u[1] - u[0]) * (v[2] - v[0]) - (u[2] - u[0]) * (v[1] - v[0]);

                if (Math.Abs(area) < 1e-6f)
                {
                    continue;
                }

                int i0 = Math.Max(0, (int)Math.Ceiling(Math.Min(u[0], Math.Min(u[1], u[2])))), i1 = Math.Min(nd - 1, (int)Math.Floor(Math.Max(u[0], Math.Max(u[1], u[2]))));
                int j0 = Math.Max(0, (int)Math.Ceiling(Math.Min(v[0], Math.Min(v[1], v[2])))), j1 = Math.Min(nl - 1, (int)Math.Floor(Math.Max(v[0], Math.Max(v[1], v[2]))));

                for (var a = i0; a <= i1; a++)
                {
                    for (var b = j0; b <= j1; b++)
                    {
                        var s = ((a - u[0]) * (v[2] - v[0]) - (u[2] - u[0]) * (b - v[0])) / area;
                        var r = ((u[1] - u[0]) * (b - v[0]) - (a - u[0]) * (v[1] - v[0])) / area;

                        if (s < 0 || r < 0 || s + r > 1)
                        {
                            continue;
                        }

                        var over = y[0] + s * (y[1] - y[0]) + r * (y[2] - y[0]) - low - each * heights[a * nl + b];
                        bare[a * nl + b] |= over > 0.05f;
                        roof[a * nl + b] |= over > 0.7f;
                        top[a * nl + b] = Math.Max(top[a * nl + b], over);
                    }
                }
            }

            for (var a = 0; a < nd; a++)
            {
                // The light of the yard still reaches a few steps in.
                var deep = Noise.Smooth(Mouth + 1.1f, Mouth - 1.9f, d0 + a * step);

                for (var b = 0; b < nl && deep > 0; b++)
                {
                    var here = deep * Noise.Smooth(Half + 3.8f, Half + 1.3f, Math.Abs(l0 + b * step));

                    if (here <= 0)
                    {
                        continue;
                    }

                    int seen = 0, covered = 0;

                    for (var i = Math.Max(0, a - 2); i <= Math.Min(nd - 1, a + 2); i++)
                    {
                        for (var j = Math.Max(0, b - 2); j <= Math.Min(nl - 1, b + 2); j++)
                        {
                            seen++;
                            covered += roof[i * nl + j] ? 1 : 0;
                        }
                    }

                    dark[a * nl + b] = (byte)(255 * here * covered / seen);
                }
            }

            Dim(Cave, top);
            Dim(Far, top);
            const int round = 2;

            for (var a = 0; a < nd; a++)
            {
                for (var b = 0; b < nl; b++)
                {
                    if (!bare[a * nl + b])
                    {
                        continue;
                    }

                    for (var i = Math.Max(0, a - round); i <= Math.Min(nd - 1, a + round); i++)
                    {
                        for (var j = Math.Max(0, b - round); j <= Math.Min(nl - 1, b + round); j++)
                        {
                            rock[i * nl + j] = 255;
                        }
                    }
                }
            }
        }

        /// <summary>The walls and the roof of the hollow, seen from within, are as dark as its floor (the shade lies in the colour's green); the back of the rock stays in the light.</summary>
        void Dim(MeshData mesh, float[] top)
        {
            for (var i = 0; i < mesh.VertexCount; i++)
            {
                Into(At.X + mesh.Positions[i * 3], At.Z + mesh.Positions[i * 3 + 2], out var d, out var l);
                var k = (int)Math.Round((d - d0) / step) * nl + (int)Math.Round((l - l0) / step);

                if (k < 0 || k >= dark.Length || dark[k] == 0)
                {
                    continue;
                }

                // How far it lies under the rock's back.
                var under = top[k] - (Ground + mesh.Positions[i * 3 + 1] - Height(d, l));
                var dim = dark[k] / 255f * Noise.Smooth(0.15f, 0.6f, under) * Noise.Smooth(Half + 0.9f, Half, Math.Abs(l));
                // No moss grows where no light comes.
                mesh.Colours[i * 4] *= 1 - dim;
                mesh.Colours[i * 4 + 1] *= 1 - 0.96f * dim;
            }
        }

        static MeshData Sheet(byte[] bytes, ref int at)
        {
            var count = Whole(bytes, ref at);
            var many = Whole(bytes, ref at);
            var mesh = new MeshData();

            for (var i = 0; i < count * 3; i++)
            {
                mesh.Positions.Add(Real(bytes, ref at));
            }

            for (var i = 0; i < count * 3; i++)
            {
                mesh.Normals.Add((sbyte)bytes[at++] / 127f);
            }

            for (var i = 0; i < count * 4; i++)
            {
                mesh.Colours.Add(bytes[at++] / 255f);
            }

            for (var i = 0; i < count * 2; i++)
            {
                mesh.Uvs.Add(0);
            }

            for (var i = 0; i < many * 3; i++)
            {
                mesh.Triangles.Add(Whole(bytes, ref at));
            }

            return mesh;
        }

        static float Real(byte[] bytes, ref int at)
        {
            var value = BitConverter.ToSingle(bytes, at);
            at += 4;

            return value;
        }

        static int Whole(byte[] bytes, ref int at)
        {
            var value = BitConverter.ToInt32(bytes, at);
            at += 4;

            return value;
        }
    }

    /// <summary>The three dens of the mountain's west (<see cref="Massif.Caves"/> keeps their places), read from the mountain's file `dens`.</summary>
    public static class Dens
    {
        public static Den[] All { get; private set; } = new Den[0];

        /// <summary>Read together with the mountain (any thread, once).</summary>
        public static void Read()
        {
            var bytes = Massif.Open("dens", "QMD1");
            var at = 4;
            var made = new Den[BitConverter.ToInt32(bytes, at)];
            at += 4;

            for (var i = 0; i < made.Length; i++)
            {
                made[i] = Den.Read(bytes, ref at);
            }

            All = made;
        }

        /// <summary>The den whose sheet a place lies in, and where in it; null elsewhere.</summary>
        public static Den Near(float x, float z, out float d, out float l)
        {
            foreach (var den in All)
            {
                float dx = x - den.At.X, dz = z - den.At.Z;

                if (dx * dx + dz * dz > 68 * 68)
                {
                    continue;
                }

                den.Into(x, z, out d, out l);

                return den;
            }

            d = l = 0;

            return null;
        }

        /// <summary>How far the ground is trodden bare by the wolves, 0–1.</summary>
        public static float Yard(float x, float z)
        {
            var den = Near(x, z, out var d, out var l);

            return den?.Yard(d, l) ?? 0;
        }

        /// <summary>Whether the rock of a den covers the place.</summary>
        public static bool Under(float x, float z)
        {
            var den = Near(x, z, out var d, out var l);

            return den != null && den.Rock(d, l) > 0.5f;
        }

        /// <summary>Whether the den keeps the place for itself: its yard, its rock.</summary>
        public static bool Taken(float x, float z)
        {
            var den = Near(x, z, out var d, out var l);

            return den != null && (den.Yard(d, l) > 0.1f || den.Rock(d, l) > 0);
        }
    }
}
