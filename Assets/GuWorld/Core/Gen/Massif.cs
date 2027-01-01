using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace GuWorld.Core.Gen
{
    /// <summary>
    /// Mount Qing Mao as it was made in Blender (qingmao_v015): 16 × 16 km of heights every 8 metres, what lies on the
    /// ground (rock, scree, green, wet), its ten rivers, its waterfall and the land round it to the horizon. The files are
    /// written by assets/scripts/unity_map.py of the mountain's own folder and lie in Resources/Mountain; the engine
    /// hands their bytes in (<see cref="Hold"/>), a worker thread reads them (<see cref="Read"/>).
    ///
    /// Blender's x, y, z are the game's x, z, y. Between the samples the mountain is a smooth surface
    /// (<see cref="Smooth"/>); what a person sees at his feet — ribs, ledges and cracks of the rock, bumps of the soil —
    /// is added by <see cref="Relief"/>, after the rules of qingmao_closeup.py. The mountain's own shape is not changed.
    /// </summary>
    public static class Massif
    {
        /// <summary>The world is this mountain and nothing else: no valley of the plan, no roads, no settlements, no people. Set before the world is made.</summary>
        public static bool On;

        public const float Half = 8000;
        public const float Cell = 8;
        const int N = 2001;
        /// <summary>Above it the rain falls as snow, metres (the old low mountain's line is at 420).</summary>
        public const float SnowLine = 1650;

        static ushort[] heights;
        static byte[] bare, soft;
        static float low, step;
        static readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
        static readonly Noise field = new Noise(15013);

        public static bool Ready => heights != null;

        /// <summary>A file of the mountain, as it lies in Resources/Mountain (main thread).</summary>
        public static void Hold(string name, byte[] file)
        {
            lock (files)
            {
                files[name] = file;
            }
        }

        public static readonly string[] Files = { "height", "mask", "rivers", "ring", "fall", "sea", "dens" };

        /// <summary>A file unpacked (raw Deflate); its four letters are checked.</summary>
        public static byte[] Open(string name, string mark)
        {
            byte[] packed;

            lock (files)
            {
                if (!files.TryGetValue(name, out packed))
                {
                    throw new FileNotFoundException("the mountain's file " + name + " was not handed in");
                }
            }

            using (var from = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress))
            using (var to = new MemoryStream(packed.Length * 3))
            {
                from.CopyTo(to);
                var bytes = to.ToArray();

                for (var i = 0; i < 4; i++)
                {
                    if (bytes[i] != mark[i])
                    {
                        throw new InvalidDataException(name + " is not a " + mark + " file");
                    }
                }

                return bytes;
            }
        }

        /// <summary>The heights and what lies on them (any thread, once).</summary>
        public static void Read()
        {
            if (Ready)
            {
                return;
            }

            var bytes = Open("height", "QMH1");
            var n = BitConverter.ToInt32(bytes, 4);

            if (n != N)
            {
                throw new InvalidDataException("the mountain is " + n + " samples a side, not " + N);
            }

            low = BitConverter.ToSingle(bytes, 16);
            step = BitConverter.ToSingle(bytes, 20);
            var made = Unfold(bytes, 24, n);
            var mask = Open("mask", "QMM1");
            var first = new byte[n * n];
            var second = new byte[n * n];
            Buffer.BlockCopy(mask, 8, first, 0, n * n);
            Buffer.BlockCopy(mask, 8 + n * n, second, 0, n * n);
            bare = first;
            soft = second;
            Dens.Read();
            heights = made;
        }

        /// <summary>Two planes of bytes back into heights: each is told by how it differs from the plane through its three neighbours.</summary>
        public static ushort[] Unfold(byte[] bytes, int at, int n)
        {
            var made = new ushort[n * n];

            for (var j = 0; j < n; j++)
            {
                var left = 0;
                var corner = 0;

                for (var i = 0; i < n; i++)
                {
                    var k = j * n + i;
                    var z = bytes[at + k] | (bytes[at + n * n + k] << 8);
                    var off = (z & 1) == 0 ? z >> 1 : -((z + 1) >> 1);
                    var up = j > 0 ? made[k - n] : 0;
                    var value = off + left + up - corner;
                    made[k] = (ushort)value;
                    left = value;
                    corner = up;
                }
            }

            return made;
        }

        // ------------------------------------------------------------------ The mountain as it was made

        static float Cubic(float a, float b, float c, float d, float t) =>
            b + 0.5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));

        /// <summary>The mountain's height between its samples.</summary>
        public static float Smooth(float x, float z)
        {
            var u = Math.Max(0, Math.Min(N - 1.001f, (x + Half) / Cell));
            var v = Math.Max(0, Math.Min(N - 1.001f, (z + Half) / Cell));
            var i = (int)u;
            var j = (int)v;
            var a = u - i;
            var i0 = Math.Max(0, i - 1);
            var i2 = Math.Min(N - 1, i + 1);
            var i3 = Math.Min(N - 1, i + 2);

            float Row(int row)
            {
                var k = Math.Max(0, Math.Min(N - 1, row)) * N;

                return Cubic(heights[k + i0], heights[k + i], heights[k + i2], heights[k + i3], a);
            }

            return low + step * Cubic(Row(j - 1), Row(j), Row(j + 1), Row(j + 2), v - j);
        }

        /// <summary>How the smooth mountain rises to the east and to the north (metres a metre).</summary>
        public static void Rise(float x, float z, out float east, out float north)
        {
            const float d = 6;
            east = (Smooth(x + d, z) - Smooth(x - d, z)) / (2 * d);
            north = (Smooth(x, z + d) - Smooth(x, z - d)) / (2 * d);
        }

        /// <summary>The smooth mountain's steepness, degrees.</summary>
        public static float Steep(float x, float z)
        {
            Rise(x, z, out var east, out var north);

            return (float)(Math.Atan(Math.Sqrt(east * east + north * north)) * 180 / Math.PI);
        }

        /// <summary>What lies on the ground, each 0–1.</summary>
        public static void Lies(float x, float z, out float rock, out float scree, out float green, out float wet)
        {
            var u = Math.Max(0, Math.Min(N - 1.001f, (x + Half) / Cell));
            var v = Math.Max(0, Math.Min(N - 1.001f, (z + Half) / Cell));
            var i = (int)u;
            var j = (int)v;
            var a = u - i;
            var b = v - j;
            var k = j * N + i;
            var w0 = (1 - a) * (1 - b) / 15;
            var w1 = a * (1 - b) / 15;
            var w2 = (1 - a) * b / 15;
            var w3 = a * b / 15;
            rock = (bare[k] >> 4) * w0 + (bare[k + 1] >> 4) * w1 + (bare[k + N] >> 4) * w2 + (bare[k + N + 1] >> 4) * w3;
            scree = (bare[k] & 15) * w0 + (bare[k + 1] & 15) * w1 + (bare[k + N] & 15) * w2 + (bare[k + N + 1] & 15) * w3;
            green = (soft[k] >> 4) * w0 + (soft[k + 1] >> 4) * w1 + (soft[k + N] >> 4) * w2 + (soft[k + N + 1] >> 4) * w3;
            wet = (soft[k] & 15) * w0 + (soft[k + 1] & 15) * w1 + (soft[k + N] & 15) * w2 + (soft[k + N + 1] & 15) * w3;
        }

        // ------------------------------------------------------------------ What the eye sees near by

        /// <summary>A patchy field, −1–1, of patches about `size` metres across.</summary>
        static float Field(float x, float z, float size, int seed, int octaves) => field.Fbm(x / size + seed * 7.31f, z / size - seed * 3.17f, octaves);

        /// <summary>How much of the ground is bare rock (0 soil, 1 rock): the steep, in tongues.</summary>
        public static float Bare(float x, float z, float steep) => Noise.Smooth(35, 49, steep + 9 * Field(x, z, 95, 11, 3) + 5 * Field(x, z, 23, 12, 2));

        /// <summary>The ground under a person's feet: the mountain with its ribs, ledges, cracks and bumps (no rivers cut in yet), and the dens' own ground about the dens.</summary>
        public static float Relief(float x, float z)
        {
            var den = Dens.Near(x, z, out var d, out var l);
            var share = den != null ? den.Share(d, l) : 0;

            return share <= 0 ? Rough(x, z) : share >= 1 ? den.Height(d, l) : Noise.Lerp(Rough(x, z), den.Height(d, l), share);
        }

        static float Rough(float x, float z)
        {
            var h = Smooth(x, z);
            var steep = Steep(x, z);
            var rock = Bare(x, z, steep);
            h += (1 - rock) * (0.55f * Field(x, z, 26, 13, 3) + 0.16f * Field(x, z, 6, 14, 2));

            if (rock <= 0.004f)
            {
                return h;
            }

            // On a sheer wall the same rib makes a greater step of height.
            var wall = rock * Math.Min(1 / (float)Math.Cos(Math.Min(steep, 70) * Math.PI / 180), 2.6f);
            h += wall * 3.6f * (0.45f - 2 * Math.Abs(Field(x, z, 38, 15, 3)));
            // The layers of the rock: aslant and wavy.
            var layers = h + 0.10f * x - 0.06f * z + 16 * Field(x, z, 90, 16, 3) + 2.6f * Field(x, z, 13, 17, 2);
            h += Ledge(layers, 13, 0.6f, x, z, 18) * wall + Ledge(layers, 4.6f, 0.55f, x, z, 28) * wall;
            // Cracks.
            h -= wall * (1 - Noise.Smooth(0, 0.13f, Math.Abs(Field(x, z, 9, 19, 2))));

            return h;
        }

        /// <summary>
        /// One set of the rock's layers as ledges. No two are alike: each is as thick as it happens to be, stands out by its own
        /// strength, and runs only so far along the wall before it dies out; over wide stretches of a wall there are none at all.
        /// (Every layer alike all round the mountain made a staircase of the peak, and under snow it was striped.)
        /// </summary>
        static float Ledge(float layers, float thick, float share, float x, float z, int seed)
        {
            var keep = Noise.Clamp01(0.15f + 2.2f * Field(x, z, 150, seed + 3, 2));

            if (keep <= 0)
            {
                return 0;
            }

            // Here the layers lie close, there far apart.
            var f = (layers + 0.75f * thick * field.Fbm(layers / (thick * 2.7f), seed * 9.13f, 2)) / thick;
            var number = (int)Math.Floor(f);
            f -= number;
            var own = Noise.Hash01(number, seed, 4111);
            var runs = Noise.Clamp01((Field(x + number * 53.7f, z - number * 31.9f, 46, seed, 2) - 0.02f + 0.16f * own) * 4);

            if (runs <= 0)
            {
                return 0;
            }

            // Nothing at both edges of the layer: one ledge ends where the next begins, whatever the strength of each.
            var edge = 0.42f + 0.38f * Noise.Hash01(number, seed, 4112);

            return keep * runs * thick * share * (0.55f + 0.45f * own) * (Noise.Clamp01((f - edge) / (1 - edge)) - f);
        }

        // ------------------------------------------------------------------ The rivers

        public sealed class Course
        {
            public string Name;
            public float[] X, Z, Width;
        }

        static readonly Dictionary<string, string> names = new Dictionary<string, string>
        {
            ["Foot"] = "Приток реки Жёлтого Дракона", ["Upper"] = "Верхняя река", ["Branch"] = "Приток Верхней реки", ["Bai"] = "Река Бай", ["Cave"] = "Ручей от тайной пещеры",
            ["Dry"] = "Сухой рукав", ["GuYue"] = "Ручей Гу Юэ", ["Swamp"] = "Ручей из болота", ["Xiong"] = "Ручей Сюн", ["West"] = "Западный ручей",
        };

        public static string NameOf(string river) => names.TryGetValue(river, out var name) ? name : river;

        public static List<Course> Courses()
        {
            var bytes = Open("rivers", "QMV1");
            var at = 8;
            var made = new List<Course>();

            for (var r = BitConverter.ToInt32(bytes, 4); r > 0; r--)
            {
                var letters = BitConverter.ToInt32(bytes, at);
                var count = BitConverter.ToInt32(bytes, at + 4);
                at += 8;
                var course = new Course { Name = System.Text.Encoding.UTF8.GetString(bytes, at, letters), X = new float[count], Z = new float[count], Width = new float[count] };
                at += letters;

                for (var i = 0; i < count; i++, at += 12)
                {
                    course.X[i] = BitConverter.ToSingle(bytes, at);
                    course.Z[i] = BitConverter.ToSingle(bytes, at + 4);
                    course.Width[i] = BitConverter.ToSingle(bytes, at + 8);
                }

                made.Add(course);
            }

            return made;
        }

        /// <summary>The great fall of the Upper river: its lip, where it strikes, its pool.</summary>
        public static readonly Vec2 Lip = new Vec2(1088, 4432), Foot = new Vec2(1091, 4444.7f), PoolAt = new Vec2(1102, 4492);
        public const float LipLevel = 536, PoolLevel = 396.1f, PoolRadius = 60, FallWidth = 15;

        /// <summary>The marsh: black water that stands wherever the land inside its rim is lower. The half axes are only for what is drawn by an oval.</summary>
        public static readonly Vec2 MarshAt = new Vec2(5000, 3900);
        public const float MarshLevel = 166.92f, MarshHalfX = 330, MarshHalfZ = 230, MarshReach = 345;

        /// <summary>How far the rim stands from the middle, every five degrees from the north by the clock. Beyond it the land falls away at once: by a wider oval the water hung in the air over the slope.</summary>
        static readonly float[] marshShore =
        {
            180, 174, 174, 176, 182, 196, 207, 214, 222, 226, 230, 238,
            260, 284, 292, 294, 301, 306, 306, 305, 302, 296, 276, 207,
            193, 189, 186, 186, 186, 184, 180, 170, 162, 152, 148, 148,
            154, 159, 168, 176, 155, 142, 158, 220, 227, 230, 230, 220,
            219, 247, 280, 294, 298, 310, 338, 338, 312, 269, 244, 228,
            176, 174, 218, 216, 202, 200, 196, 182, 183, 191, 198, 196,
        };

        /// <summary>How far the marsh reaches from its middle towards a place, metres.</summary>
        public static float MarshShore(float x, float z)
        {
            var turn = (float)(Math.Atan2(x - MarshAt.X, z - MarshAt.Z) * 180 / Math.PI);
            var at = (turn < 0 ? turn + 360 : turn) / 5;
            int i = (int)at % 72, j = (i + 1) % 72;

            return marshShore[i] + (marshShore[j] - marshShore[i]) * (at - (int)at);
        }

        /// <summary>Within the rim: wherever the land there is lower than the marsh's water, it is under it.</summary>
        public static bool InMarsh(float x, float z)
        {
            float dx = x - MarshAt.X, dz = z - MarshAt.Z;
            var far2 = dx * dx + dz * dz;

            if (far2 > MarshReach * MarshReach)
            {
                return false;
            }

            var shore = MarshShore(x, z);

            return far2 < shore * shore;
        }

        /// <summary>How much of a marsh the place is, 0–1, at a height.</summary>
        public static float Marsh(float x, float z, float height)
        {
            float dx = x - MarshAt.X, dz = z - MarshAt.Z;
            var far = (float)Math.Sqrt(dx * dx + dz * dz);

            return far > MarshReach * 1.3f ? 0 : Noise.Smooth(1.30f, 1.08f, far / MarshShore(x, z)) * Noise.Smooth(170.6f, 167.8f, height) * Noise.Smooth(164.6f, 165.8f, height);
        }

        /// <summary>Where nothing stands and nothing grows: the villages' and the caves' places, kept for later.</summary>
        public static readonly (Vec2 at, float radius)[] Villages = { (new Vec2(3000, 1800), 300), (new Vec2(800, 4950), 220), (new Vec2(5000, -4000), 180) };
        public static readonly Vec2[] Caves =
        {
            new Vec2(2960, 1830), new Vec2(640, 4900), new Vec2(4880, -3960), new Vec2(2832, 3312), new Vec2(2300, 900), new Vec2(-4900, 300), new Vec2(-5600, 3300), new Vec2(-5200, -2100),
        };

        /// <summary>How far it is to the nearest village's edge, metres (less than nothing inside).</summary>
        public static float ToVillage(float x, float z)
        {
            var nearest = float.MaxValue;

            foreach (var (at, radius) in Villages)
            {
                nearest = Math.Min(nearest, Vec2.Distance(at, new Vec2(x, z)) - radius);
            }

            return nearest;
        }

        // ------------------------------------------------------------------ The land round the mountain

        /// <summary>A square sheet of land round the mountain: heights and colours (sRGB bytes) every `Cell` metres.</summary>
        public sealed class Ring
        {
            public int N;
            public float Half, Cell;
            public float[] Heights;
            public byte[] R, G, B;
        }

        public static List<Ring> Rings()
        {
            var bytes = Open("ring", "QMR1");
            var at = 4;
            var made = new List<Ring>();

            for (var r = 0; r < 2; r++)
            {
                var n = BitConverter.ToInt32(bytes, at);
                var ring = new Ring { N = n, Half = -BitConverter.ToSingle(bytes, at + 4), Cell = BitConverter.ToSingle(bytes, at + 8), Heights = new float[n * n], R = new byte[n * n], G = new byte[n * n], B = new byte[n * n] };
                var from = BitConverter.ToSingle(bytes, at + 12);
                var each = BitConverter.ToSingle(bytes, at + 16);
                at += 20;
                var steps = Unfold(bytes, at, n);
                at += 2 * n * n;

                for (var i = 0; i < steps.Length; i++)
                {
                    ring.Heights[i] = from + each * steps[i];
                }

                Buffer.BlockCopy(bytes, at, ring.R, 0, n * n);
                Buffer.BlockCopy(bytes, at + n * n, ring.G, 0, n * n);
                Buffer.BlockCopy(bytes, at + 2 * n * n, ring.B, 0, n * n);
                at += 3 * n * n;
                made.Add(ring);
            }

            return made;
        }

        /// <summary>
        /// The great fall's strands as the game hangs them. Its wall bulges where the mountain in Blender was cut cleaner, so each strand
        /// is carried out, away from the lip, until the rock is behind it all the way down. The rest is as <see cref="Sheet"/> has it.
        /// </summary>
        /// <param name="ground">How high the ground stands there.</param>
        public static void Fall(Func<float, float, float> ground, out float[] corners, out float[] uv, out float[] colours, out int[] faces)
        {
            Sheet("fall", "QMF1", out corners, out uv, out colours, out faces);
            // Strand after strand, each so many rows from the top of so many corners across.
            const int wide = 5, rows = 56, strand = wide * rows;
            const float most = 26;
            float east = Foot.X - Lip.X, north = Foot.Z - Lip.Z;
            var length = (float)Math.Sqrt(east * east + north * north);
            east /= length;
            north /= length;

            if (corners.Length % (strand * 3) != 0)
            {
                return;
            }

            // Whether a row carried out so far has the rock behind it, and room to spare.
            bool Free(float[] at, int row, float outward)
            {
                for (var k = 0; k < wide; k++)
                {
                    var i = (row + k) * 3;
                    // The pool has no rock to keep clear of; at the very lip the water still lies on it.
                    var y = Math.Max(at[i + 2], PoolLevel + 0.5f);
                    var clear = 1.2f * Noise.Clamp01((LipLevel - y) / 10);

                    if (LipLevel - y > 1.5f && (ground(at[i] + east * outward, at[i + 1] + north * outward) > y || ground(at[i] + east * (outward + clear), at[i + 1] + north * (outward + clear)) > y))
                    {
                        return false;
                    }
                }

                return true;
            }

            for (var from = 0; from < corners.Length / 3; from += strand)
            {
                var push = new float[rows];

                // Out where it must, then in one line instead of in steps, and out again where the line touches a rib of the rock.
                for (var pass = 0; pass < 4; pass++)
                {
                    for (var row = 1; row < rows; row++)
                    {
                        push[row] = Math.Max(push[row], push[row - 1]);

                        while (push[row] < most && !Free(corners, from + row * wide, push[row]))
                        {
                            push[row] += 0.3f;
                        }
                    }

                    for (var smooth = 0; smooth < 6 && pass < 3; smooth++)
                    {
                        for (var row = 1; row < rows - 1; row++)
                        {
                            push[row] = Math.Max(push[row], (push[row - 1] + push[row] * 2 + push[row + 1]) / 4);
                        }
                    }
                }

                for (var i = 0; i < strand; i++)
                {
                    corners[(from + i) * 3] += east * push[i / wide];
                    corners[(from + i) * 3 + 1] += north * push[i / wide];
                }
            }
        }

        /// <summary>The waterfall's jets, and the great river beyond the map's edge: corners, texture places, colours (the fall's only) and four-cornered faces.</summary>
        public static void Sheet(string name, string mark, out float[] corners, out float[] uv, out float[] colours, out int[] faces)
        {
            var bytes = Open(name, mark);
            var count = BitConverter.ToInt32(bytes, 4);
            var many = BitConverter.ToInt32(bytes, 8);
            var fall = name == "fall";
            var wide = fall ? (bytes.Length - 12 - count * 20 - many * 16) / (count * 4) : 0;
            corners = new float[count * 3];
            uv = new float[fall ? count * 2 : 0];
            colours = new float[count * wide];
            faces = new int[many * 4];
            var at = 12;

            foreach (var part in new Array[] { corners, uv, colours, faces })
            {
                Buffer.BlockCopy(bytes, at, part, 0, part.Length * 4);
                at += part.Length * 4;
            }
        }
    }
}
