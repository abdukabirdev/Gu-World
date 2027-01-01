using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>
    /// Ice on streams, pools and puddles: how thick it is at every node of the net the soil has too (24 cm), so blows of
    /// cold near one another make one field of it. A blow freezes it thick in the middle and thin toward the edge; where it
    /// is thin it melts first and breaks first, and where it borders on open water it melts faster still.
    /// </summary>
    public sealed class Ice
    {
        public const int Nodes = Soil.Nodes;
        public const float Side = Soil.Side, Step = Soil.Step;
        /// <summary>Thinner than this there is none; thicker it does not grow by any blow.</summary>
        public const float Thinnest = 0.004f, Thickest = 0.60f;

        public sealed class Sheet
        {
            public int X, Z;
            /// <summary>Metres of ice, and the height of the water's face it lies on.</summary>
            public readonly float[] Thick = new float[Nodes * Nodes], Level = new float[Nodes * Nodes];
            /// <summary>How white with rime it is on top, how cracked it is through (0–1).</summary>
            public readonly float[] Rime = new float[Nodes * Nodes], Crack = new float[Nodes * Nodes];
            public int Version = 1;
            public bool Any;
        }

        static readonly Noise grain = new Noise(9173);
        readonly Dictionary<long, Sheet> sheets = new Dictionary<long, Sheet>();
        readonly float origin;

        public IReadOnlyDictionary<long, Sheet> Sheets => sheets;
        public Ice(float origin) => this.origin = origin;
        public float CornerOf(int square) => origin + square * Side;
        public Sheet Of(int x, int z) => sheets.TryGetValue(Soil.Key(x, z), out var sheet) ? sheet : null;
        public void Clear() => sheets.Clear();

        /// <summary>Kilograms that ice so thick bears: 80 on four centimetres, four times that on eight.</summary>
        public static float Bears(float thick, float crack = 0) => 50000 * thick * thick * (1 - 0.7f * crack);

        static int Split(int node, out int at)
        {
            var square = node >= 0 ? node / Nodes : (node + 1) / Nodes - 1;
            at = node - square * Nodes;

            return square;
        }

        /// <summary>A node by its number along the whole map; null where no sheet is.</summary>
        Sheet NodeOf(int i, int j, out int k)
        {
            var x = Split(i, out var a);
            var z = Split(j, out var b);
            k = b * Nodes + a;

            return Of(x, z);
        }

        float Thick(int i, int j) => NodeOf(i, j, out var k)?.Thick[k] ?? 0;

        /// <summary>How thick the ice is at a point, metres; 0 where there is none.</summary>
        public float At(float x, float z)
        {
            if (sheets.Count == 0)
            {
                return 0;
            }

            float u = (x - origin) / Step, v = (z - origin) / Step;
            int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
            u -= i;
            v -= j;

            return (Thick(i, j) * (1 - u) + Thick(i + 1, j) * u) * (1 - v) + (Thick(i, j + 1) * (1 - u) + Thick(i + 1, j + 1) * u) * v;
        }

        public float CrackAt(float x, float z) => NodeOf((int)Math.Round((x - origin) / Step), (int)Math.Round((z - origin) / Step), out var k)?.Crack[k] ?? 0;

        public bool Holds(float x, float z, float kilograms) => kilograms < Bears(At(x, z), CrackAt(x, z));

        /// <summary>Goes over the nodes within reach of a point; `make`: sheets that are not there yet are made.</summary>
        void Over(float x, float z, float radius, bool make, Action<Sheet, int, float, float, float> each)
        {
            int i0 = (int)Math.Floor((x - radius - origin) / Step) - 1, i1 = (int)Math.Ceiling((x + radius - origin) / Step) + 1;
            int j0 = (int)Math.Floor((z - radius - origin) / Step) - 1, j1 = (int)Math.Ceiling((z + radius - origin) / Step) + 1;

            for (var sz = Split(j0, out _); sz <= Split(j1, out _); sz++)
            {
                for (var sx = Split(i0, out _); sx <= Split(i1, out _); sx++)
                {
                    var sheet = Of(sx, sz);

                    if (sheet == null)
                    {
                        if (!make)
                        {
                            continue;
                        }

                        sheets[Soil.Key(sx, sz)] = sheet = new Sheet { X = sx, Z = sz };
                    }

                    int a0 = Math.Max(0, i0 - sx * Nodes), a1 = Math.Min(Nodes - 1, i1 - sx * Nodes), b0 = Math.Max(0, j0 - sz * Nodes), b1 = Math.Min(Nodes - 1, j1 - sz * Nodes);

                    for (var b = b0; b <= b1; b++)
                    {
                        for (var a = a0; a <= a1; a++)
                        {
                            float px = origin + (sx * Nodes + a) * Step, pz = origin + (sz * Nodes + b) * Step;
                            each(sheet, b * Nodes + a, px, pz, (float)Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)) / Math.Max(0.01f, radius));
                        }
                    }

                    sheet.Version++;
                }
            }
        }

        /// <summary>
        /// Cold on water: `middle` metres of ice in the midst of the circle, thinning to nothing at its edge, added to what is
        /// there. `water` tells the height of the water's face at a place (null: no water there). Returns how thick it is now in the middle.
        /// </summary>
        public float Freeze(V3 at, float radius, float middle, float rime, Func<float, float, float?> water)
        {
            Over(at.X, at.Z, radius, true, (sheet, k, x, z, far) =>
            {
                if (sheet.Level[k] == 0)
                {
                    sheet.Level[k] = at.Y;
                }

                // The edge runs in and out.
                far *= 1 + 0.20f * grain.Fbm(x * 0.55f, z * 0.55f, 3);

                if (far >= 1)
                {
                    return;
                }

                var level = water(x, z);

                if (level == null)
                {
                    return;
                }

                sheet.Level[k] = level.Value;
                var lump = 0.86f + 0.5f * grain.Fbm(x * 1.3f + 40, z * 1.3f, 2);
                sheet.Thick[k] = Math.Min(Thickest, sheet.Thick[k] + middle * (1 - far * far) * lump);
                sheet.Rime[k] = Math.Min(1, sheet.Rime[k] + rime * (1 - 0.5f * far));
                sheet.Crack[k] *= 0.6f;
                sheet.Any = true;
            });
            // The squares of its circle that have no water are not kept.
            Sweep();

            return At(at.X, at.Z);
        }

        /// <summary>Warmth or a blow over a place takes so many metres off it, most in the middle; what it leaves is cracked.</summary>
        public bool Thin(V3 at, float radius, float by, float crack = 0)
        {
            if (sheets.Count == 0)
            {
                return false;
            }

            var some = false;
            Over(at.X, at.Z, radius * 1.6f, false, (sheet, k, x, z, far) =>
            {
                if (sheet.Thick[k] <= 0 || far >= 1)
                {
                    return;
                }

                some = true;
                // Whole within its own circle, and less and less beyond.
                var share = far < 0.625f ? 1 : (1 - far) / 0.375f;
                var left = sheet.Thick[k] - by * share * (0.8f + 0.6f * grain.Fbm(x * 2.1f, z * 2.1f, 2));
                sheet.Thick[k] = left < Thinnest * 2 ? 0 : left;
                sheet.Crack[k] = Math.Min(1, sheet.Crack[k] + crack * share);
                sheet.Rime[k] *= 1 - 0.7f * share * (crack > 0 ? 0 : 1);
            });

            if (some)
            {
                Sweep();
            }

            return some;
        }

        /// <summary>Hours go by. `frost` 0 above freezing, 1 hard frost.</summary>
        public void Live(float hours, float frost)
        {
            if (sheets.Count == 0)
            {
                return;
            }

            var grows = frost > 0.05f;

            foreach (var sheet in sheets.Values)
            {
                if (!sheet.Any)
                {
                    continue;
                }

                for (var k = 0; k < sheet.Thick.Length; k++)
                {
                    var thick = sheet.Thick[k];

                    if (thick <= 0)
                    {
                        continue;
                    }

                    if (grows)
                    {
                        sheet.Thick[k] = Math.Min(Thickest, thick + 0.035f * frost * hours);
                        sheet.Rime[k] = Math.Min(0.8f, sheet.Rime[k] + 0.15f * frost * hours);
                        sheet.Crack[k] = Math.Max(0, sheet.Crack[k] - 0.3f * hours);

                        continue;
                    }

                    int a = k % Nodes, b = k / Nodes, i = sheet.X * Nodes + a, j = sheet.Z * Nodes + b;
                    var open = (Thick(i - 1, j) <= 0 ? 1 : 0) + (Thick(i + 1, j) <= 0 ? 1 : 0) + (Thick(i, j - 1) <= 0 ? 1 : 0) + (Thick(i, j + 1) <= 0 ? 1 : 0);
                    var left = thick - 0.045f * hours * (1 + 0.6f * open);
                    sheet.Thick[k] = left < Thinnest ? 0 : left;
                    sheet.Rime[k] = Math.Max(0, sheet.Rime[k] - 0.5f * hours);
                }

                sheet.Version++;
            }

            Sweep();
        }

        /// <summary>Sheets with no ice left are let go (one whose neighbour's ice ends at it is kept: that ice is drawn up to its first nodes).</summary>
        void Sweep()
        {
            List<long> gone = null;

            foreach (var sheet in sheets.Values)
            {
                sheet.Any = Array.Exists(sheet.Thick, t => t > 0);
            }

            foreach (var pair in sheets)
            {
                var s = pair.Value;

                if (!s.Any && Of(s.X + 1, s.Z)?.Any != true && Of(s.X, s.Z + 1)?.Any != true && Of(s.X + 1, s.Z + 1)?.Any != true)
                {
                    (gone ?? (gone = new List<long>())).Add(pair.Key);
                }
            }

            if (gone != null)
            {
                foreach (var key in gone)
                {
                    sheets.Remove(key);
                }
            }
        }
    }
}
