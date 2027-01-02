using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>
    /// Ice on streams, pools and puddles: how thick it is at every node of the net the soil has too (24 cm), so blows of
    /// cold near one another make one field of it. A blow freezes it thick in the middle and thin toward the edge; where it
    /// is thin it melts first and breaks first, and where it borders on open water it melts faster still. What breaks off
    /// floats: floes go with the current. The numbers are of Claude/together/design/water-ice-snow.md, 1 and 2.
    /// </summary>
    public sealed class Ice
    {
        public const int Nodes = Soil.Nodes;
        public const float Side = Soil.Side, Step = Soil.Step;
        /// <summary>Thinner than this there is none; thicker it does not grow by any blow.</summary>
        public const float Thinnest = 0.004f, Thickest = 3;

        public sealed class Sheet
        {
            public int X, Z;
            /// <summary>Metres of ice, and the height of the water's face it lies on.</summary>
            public readonly float[] Thick = new float[Nodes * Nodes], Level = new float[Nodes * Nodes];
            /// <summary>How white with rime it is on top, how cracked it is through (0–1).</summary>
            public readonly float[] Rime = new float[Nodes * Nodes], Crack = new float[Nodes * Nodes];
            /// <summary>How much of it was struck out of its top, metres: there it lies so much lower.</summary>
            public readonly float[] Pit = new float[Nodes * Nodes];
            public int Version = 1;
            public bool Any;
        }

        /// <summary>What a force did to the ice: whether there is a hole now, how wide, how thick it was there, how many pieces came off.</summary>
        public struct Break
        {
            public bool Any, Through;
            public float Radius, Thick;
            /// <summary>It held, but so much was struck out of it, metres.</summary>
            public float Bite;
            public int Pieces;
        }

        /// <summary>How the ice takes a foot set on it.</summary>
        public enum Tread { None, Firm, Creaks, Breaks }

        /// <summary>A piece that broke off: it floats, goes with the current, turns, and melts from all its sides.</summary>
        public sealed class Floe
        {
            /// <summary>Its middle, at the water's face.</summary>
            public V3 At;
            /// <summary>Metres across and thick; how it is turned and how fast it turns, degrees; how fast it goes.</summary>
            public float Size, Thick, Turn, Spin, East, North;
            /// <summary>Which of the five models it is.</summary>
            public int Shape;
            /// <summary>How long it has been rocking, seconds.</summary>
            public float Age;
        }

        public const int MostFloes = 90;
        public readonly List<Floe> Floes = new List<Floe>();

        static readonly Noise grain = new Noise(9173);
        readonly Dictionary<long, Sheet> sheets = new Dictionary<long, Sheet>();
        readonly float origin;

        public IReadOnlyDictionary<long, Sheet> Sheets => sheets;
        public Ice(float origin) => this.origin = origin;
        public float CornerOf(int square) => origin + square * Side;
        public Sheet Of(int x, int z) => sheets.TryGetValue(Soil.Key(x, z), out var sheet) ? sheet : null;

        public void Clear()
        {
            sheets.Clear();
            Floes.Clear();
        }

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

                // The edge runs out in tongues and in again in bays, by a seventh of the whole.
                far *= 1.09f + 0.42f * grain.Fbm(x * 0.42f, z * 0.42f, 2) + 0.20f * grain.Fbm(x * 1.6f + 70, z * 1.6f, 2);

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
                // The thicker it is the less the next blow adds.
                var more = middle * (1 - far * far) * lump * (1 - sheet.Thick[k] / Thickest);
                sheet.Thick[k] = Math.Min(Thickest, sheet.Thick[k] + more);
                sheet.Pit[k] = Math.Max(0, sheet.Pit[k] - more);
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
                var left = sheet.Thick[k] - by * share * (0.95f + 0.3f * grain.Fbm(x * 2.1f, z * 2.1f, 2));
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

        // ------------------------------------------------------------------ Blows

        /// <summary>Metres of ice that so much power of a force goes through, by its kind.</summary>
        static float Pierces(ImpactKind kind)
        {
            switch (kind)
            {
                case ImpactKind.Cut: return 0.010f;
                // A fist is broad: it takes three times the work of a blade.
                case ImpactKind.Blow: return 0.0028f;
                case ImpactKind.Blast: return 0.020f;
                case ImpactKind.Lightning: return 0.025f;
                default: return 0;
            }
        }

        /// <summary>A force upon the ice: what it is too thin for goes through it, the rest leaves cracks, and the next blow finds them.</summary>
        /// <param name="along">The way a blade goes over the ground.</param>
        public Break Struck(Impact force, V3 at, V3 along, int seed = 0)
        {
            var made = new Break { Thick = At(at.X, at.Z) };

            if (force.Kind == ImpactKind.Blast)
            {
                // It need not go off over the very ice it breaks.
                Over(at.X, at.Z, force.Radius * 0.7f, false, (sheet, k, x, z, far) => made.Thick = far < 1 ? Math.Max(made.Thick, sheet.Thick[k]) : made.Thick);
            }

            if (made.Thick <= 0)
            {
                return made;
            }

            made.Any = true;
            var random = new Random(seed * 31 + 7);
            var bites = Pierces(force.Kind) * force.Power;
            made.Through = bites > 0 && made.Thick * (1 - 0.5f * CrackAt(at.X, at.Z)) < bites;

            switch (force.Kind)
            {
                case ImpactKind.Cut:
                {
                    var half = Math.Max(0.4f, Math.Min(4.5f, force.Radius * 1.1f));
                    Over(at.X, at.Z, half + 0.8f, false, (sheet, k, x, z, far) =>
                    {
                        float run = (x - at.X) * along.X + (z - at.Z) * along.Z, off = Math.Abs(-(x - at.X) * along.Z + (z - at.Z) * along.X + 0.05f * (float)Math.Sin(run * 5));

                        if (sheet.Thick[k] <= 0 || Math.Abs(run) > half + 0.5f || off > 0.7f)
                        {
                            return;
                        }

                        if (off < 0.15f && Math.Abs(run) < half)
                        {
                            if (made.Through)
                            {
                                sheet.Thick[k] = 0;
                            }
                            else
                            {
                                Bites(sheet, k, bites * (1 - 0.6f * run * run / (half * half)));
                            }
                        }

                        sheet.Crack[k] = Math.Min(1, sheet.Crack[k] + 0.25f * (1 - off / 0.7f) * Math.Min(1, (half + 0.5f - Math.Abs(run)) * 2));
                    });
                    made.Radius = made.Through ? half : 0;
                    made.Bite = made.Through ? 0 : Math.Min(bites, made.Thick);
                    break;
                }

                case ImpactKind.Blow:
                    Star(at, 2.4f, random.Next(7, 10), 0.35f, random);

                    if (made.Through)
                    {
                        Hole(ref made, at, Math.Max(0.35f, force.Radius * 0.9f), random);
                    }
                    else
                    {
                        Bowl(ref made, at, Math.Max(0.4f, force.Radius * 0.6f), bites);
                    }

                    break;

                case ImpactKind.Blast:
                    Over(at.X, at.Z, force.Radius * 2, false, (sheet, k, x, z, far) => sheet.Crack[k] = far < 1 && sheet.Thick[k] > 0 ? Math.Min(1, sheet.Crack[k] + 0.8f * (1 - far * far)) : sheet.Crack[k]);

                    if (made.Through)
                    {
                        Hole(ref made, at, Math.Max(0.5f, force.Radius * 0.5f), random);
                    }
                    else
                    {
                        Bowl(ref made, at, Math.Max(0.6f, force.Radius * 0.72f), bites);
                    }

                    break;

                case ImpactKind.Lightning:
                    Star(at, 3, random.Next(5, 8), 0.5f, random);

                    if (made.Through)
                    {
                        Hole(ref made, at, 0.35f, random);
                    }

                    break;

                case ImpactKind.Water:
                case ImpactKind.Wind:
                    // It washes, or blows, the rime off.
                    Over(at.X, at.Z, Math.Max(1, force.Radius), false, (sheet, k, x, z, far) => sheet.Rime[k] *= far < 1 ? 1 - 0.8f * (1 - far * far) : 1);
                    break;
            }

            Sweep();

            return made;
        }

        /// <summary>A foot, or what fell: it bears, it creaks from six tenths of what it can, or it goes through and whoever stands on it too.</summary>
        /// <param name="kilograms">The weight with what the step adds: ×1.2 at a walk, ×1.6 at a run, ×3 in landing.</param>
        public Tread Trod(V3 at, float kilograms, out Break made, int seed = 0)
        {
            var thick = At(at.X, at.Z);
            made = new Break { Thick = thick, Any = thick > 0 };

            if (thick <= 0)
            {
                return Tread.None;
            }

            var bears = Bears(thick, CrackAt(at.X, at.Z));
            var random = new Random(seed * 17 + 3);

            if (kilograms > bears)
            {
                made.Through = true;
                var hole = 0.4f + 2.5f * thick;
                Hole(ref made, at, hole, random);
                // The thin ice round it goes on breaking.
                Over(at.X, at.Z, hole * 1.5f + 0.5f, false, (sheet, k, x, z, far) => sheet.Crack[k] = far < 1 && sheet.Thick[k] > 0 && sheet.Thick[k] < 0.06f ? Math.Min(1, sheet.Crack[k] + 0.3f) : sheet.Crack[k]);
                Sweep();

                return Tread.Breaks;
            }

            if (kilograms > bears * 0.6f)
            {
                Star(at, 0.5f + (kilograms / bears - 0.6f) * 3, random.Next(2, 4), 0.15f, random);

                return Tread.Creaks;
            }

            return Tread.Firm;
        }

        /// <summary>Cracks run out from a place along so many crooked rays, and are thick in the middle.</summary>
        void Star(V3 at, float reach, int rays, float much, Random random)
        {
            var turn = (float)random.NextDouble() * 6.283f;
            var ways = new float[rays];
            var fars = new float[rays];

            for (var i = 0; i < rays; i++)
            {
                ways[i] = turn + (i + ((float)random.NextDouble() - 0.5f) * 0.6f) * 6.283f / rays;
                fars[i] = reach * (0.55f + 0.45f * (float)random.NextDouble());
            }

            Over(at.X, at.Z, reach, false, (sheet, k, x, z, far) =>
            {
                if (sheet.Thick[k] <= 0 || far >= 1)
                {
                    return;
                }

                float dx = x - at.X, dz = z - at.Z, d = (float)Math.Sqrt(dx * dx + dz * dz);
                var add = d < 0.45f ? much : 0;

                for (var i = 0; i < ways.Length; i++)
                {
                    var bend = ways[i] + 0.22f * (float)Math.Sin(d * 2.3f + i * 1.7f);
                    float ux = (float)Math.Cos(bend), uz = (float)Math.Sin(bend), run = dx * ux + dz * uz, off = Math.Abs(dx * uz - dz * ux);

                    if (run > 0 && d < fars[i] && off < 0.17f)
                    {
                        add = Math.Max(add, much * (1 - 0.6f * d / fars[i]));
                    }
                }

                sheet.Crack[k] = Math.Min(1, sheet.Crack[k] + add);
            });
        }

        /// <summary>So much is struck out of the ice's top at a node; the last finger of it holds.</summary>
        static void Bites(Sheet sheet, int k, float deep)
        {
            deep = Math.Min(sheet.Thick[k] - 0.02f, deep);

            if (deep > 0)
            {
                sheet.Thick[k] -= deep;
                sheet.Pit[k] += deep;
                sheet.Rime[k] = Math.Min(1, sheet.Rime[k] + 0.35f);
            }
        }

        /// <summary>It is too thick to break through: a bowl is struck out of it, splintered at its rim, and the next blow goes deeper there.</summary>
        void Bowl(ref Break made, V3 at, float radius, float deep)
        {
            Over(at.X, at.Z, radius + 0.3f, false, (sheet, k, x, z, far) =>
            {
                var d = (float)Math.Sqrt((x - at.X) * (x - at.X) + (z - at.Z) * (z - at.Z)) / (radius * (1 + 0.26f * grain.Fbm(x * 1.4f + 3, z * 1.4f, 2)));

                if (d < 1 && sheet.Thick[k] > 0)
                {
                    Bites(sheet, k, deep * (1 - d * d) * (1.1f + 0.5f * grain.Fbm(x * 3.1f, z * 3.1f + 9, 2)));
                }
            });
            made.Radius = radius;
            made.Bite = Math.Min(deep, made.Thick);
        }

        /// <summary>The ice is gone within a ragged circle, and the pieces of it float there.</summary>
        void Hole(ref Break made, V3 at, float radius, Random random)
        {
            var level = at.Y;
            var some = 0;
            Over(at.X, at.Z, radius + 0.4f, false, (sheet, k, x, z, far) =>
            {
                if (sheet.Thick[k] <= 0)
                {
                    return;
                }

                var d = (float)Math.Sqrt((x - at.X) * (x - at.X) + (z - at.Z) * (z - at.Z)) / (radius * (1 + 0.22f * grain.Fbm(x * 1.1f + 7, z * 1.1f, 2)));

                if (d < 1)
                {
                    level = sheet.Level[k];
                    sheet.Thick[k] = 0;
                    sheet.Crack[k] = 0;
                    some++;
                }
                else if (d < 1 + 0.4f / radius)
                {
                    sheet.Crack[k] = Math.Min(1, sheet.Crack[k] + 0.3f);
                }
            });
            made.Radius = radius;

            if (some < 3)
            {
                return;
            }

            made.Pieces = Math.Max(3, Math.Min(9, (int)Math.Round(3 + 3.2f * radius)));

            for (var i = 0; i < made.Pieces; i++)
            {
                if (Floes.Count >= MostFloes)
                {
                    Floes.RemoveAt(0);
                }

                var way = (i + (float)random.NextDouble() * 0.7f) * 6.283f / made.Pieces;
                var out_ = radius * (i == 0 ? 0.1f : 0.45f + 0.25f * (float)random.NextDouble());
                Floes.Add(new Floe
                {
                    At = new V3(at.X + (float)Math.Cos(way) * out_, level, at.Z + (float)Math.Sin(way) * out_),
                    Size = Math.Max(0.16f, 2 * radius * (float)Math.Sqrt(0.62f / made.Pieces) * (0.7f + 0.5f * (float)random.NextDouble())),
                    Thick = made.Thick, Turn = (float)random.NextDouble() * 360, Spin = ((float)random.NextDouble() - 0.5f) * 24,
                    East = (float)Math.Cos(way) * 0.25f, North = (float)Math.Sin(way) * 0.25f, Shape = random.Next(5),
                });
            }
        }

        // ------------------------------------------------------------------ Time

        /// <summary>How fast ice so thick grows by itself (+) or melts (−), metres an hour.</summary>
        /// <param name="warm">Degrees of the air.</param>
        /// <param name="open">How many of its four sides border on open water.</param>
        public static float Grows(float thick, float warm, int open, float rain, bool runs) =>
            warm < 0 ? 0.006f * -warm / (thick * 100 + 3) : -0.0016f * warm * (1 + 0.6f * open) * (1 + 0.5f * Math.Min(1, rain * 2)) - (runs ? 0.008f : 0);

        /// <summary>Hours go by. `warm`: the air's degrees at a height; `runs`: whether the water under a place is a current.</summary>
        public void Live(float hours, Func<float, float> warm, float rain, Func<float, float, bool> runs = null)
        {
            for (var i = Floes.Count - 1; i >= 0; i--)
            {
                var floe = Floes[i];
                floe.Thick += Math.Min(0, Grows(floe.Thick, warm(floe.At.Y), 4, rain, false)) * hours;

                if (floe.Thick < 0.006f)
                {
                    Floes.RemoveAt(i);
                }
            }

            if (sheets.Count == 0)
            {
                return;
            }

            foreach (var sheet in sheets.Values)
            {
                if (!sheet.Any)
                {
                    continue;
                }

                var first = Array.FindIndex(sheet.Thick, t => t > 0);
                var air = warm(sheet.Level[first]);
                var current = runs != null && runs(CornerOf(sheet.X) + first % Nodes * Step, CornerOf(sheet.Z) + first / Nodes * Step);

                for (var k = 0; k < sheet.Thick.Length; k++)
                {
                    var thick = sheet.Thick[k];

                    if (thick <= 0)
                    {
                        continue;
                    }

                    if (air < 0)
                    {
                        sheet.Thick[k] = Math.Min(Thickest, thick + Grows(thick, air, 0, 0, false) * hours);
                        sheet.Rime[k] = Math.Min(0.8f, sheet.Rime[k] + 0.03f * -air * hours);
                        sheet.Crack[k] = Math.Max(0, sheet.Crack[k] - 0.3f * hours);

                        continue;
                    }

                    int a = k % Nodes, b = k / Nodes, i = sheet.X * Nodes + a, j = sheet.Z * Nodes + b;
                    var open = (Thick(i - 1, j) <= 0 ? 1 : 0) + (Thick(i + 1, j) <= 0 ? 1 : 0) + (Thick(i, j - 1) <= 0 ? 1 : 0) + (Thick(i, j + 1) <= 0 ? 1 : 0);
                    var left = thick + Grows(thick, air, open, rain, current) * hours;
                    sheet.Thick[k] = left < Thinnest ? 0 : left;
                    sheet.Rime[k] = Math.Max(0, sheet.Rime[k] - 0.5f * hours);
                    // The last of it goes dark and full of holes.
                    sheet.Crack[k] = left < 0.04f && left >= Thinnest ? Math.Min(0.9f, sheet.Crack[k] + 0.2f * hours) : left < Thinnest ? 0 : sheet.Crack[k];
                }

                sheet.Version++;
            }

            Sweep();
        }

        /// <summary>The water under the ice has sunk away: the ice comes down after it, and lies on the ground where there is none.</summary>
        /// <param name="face">The height of the water's face, or of the ground where it is dry, if anything ran here at all.</param>
        public void Sinks(Func<long, int, float?> face)
        {
            foreach (var pair in sheets)
            {
                var sheet = pair.Value;
                var moved = false;

                for (var k = 0; sheet.Any && k < sheet.Thick.Length; k++)
                {
                    if (sheet.Thick[k] > 0 && face(pair.Key, k) is float to && Math.Abs(sheet.Level[k] - to) > 0.03f)
                    {
                        sheet.Level[k] = to;
                        moved = true;
                    }
                }

                sheet.Version += moved ? 1 : 0;
            }
        }

        /// <summary>A skin of ice on standing water, on the nodes of one square that have none yet.</summary>
        /// <param name="face">The height of the water's face at a node, or null where there is none or it runs.</param>
        public void Skins(int x, int z, float thick, Func<int, float?> face)
        {
            var sheet = Of(x, z);
            var some = false;

            for (var k = 0; k < Nodes * Nodes; k++)
            {
                if (sheet != null && sheet.Thick[k] > 0 || !(face(k) is float level))
                {
                    continue;
                }

                if (sheet == null)
                {
                    sheets[Soil.Key(x, z)] = sheet = new Sheet { X = x, Z = z };
                }

                (sheet.Thick[k], sheet.Level[k], sheet.Rime[k], sheet.Crack[k]) = (thick, level, 0.08f, 0);
                sheet.Any = some = true;
            }

            if (some)
            {
                // A node no water reached lies as high as its neighbours do: the face is drawn from node to node.
                var last = Array.Find(sheet.Level, l => l != 0);

                for (var k = 0; k < Nodes * Nodes; k++)
                {
                    sheet.Level[k] = sheet.Level[k] == 0 ? last : sheet.Level[k];
                    last = sheet.Level[k];
                }

                sheet.Version++;
            }
        }

        /// <summary>Seconds go by over what floats.</summary>
        /// <param name="water">The water's face at a place and how fast it runs along x and z; null: dry land.</param>
        public void Drift(float seconds, Func<float, float, (float face, float east, float north)?> water)
        {
            seconds = Math.Min(seconds, 0.1f);

            foreach (var floe in Floes)
            {
                floe.Age += seconds;

                var here = water(floe.At.X, floe.At.Z);

                if (here == null)
                {
                    (floe.East, floe.North) = (0, 0);
                    continue;
                }

                var now = here.Value;

                var pulls = Math.Min(1, seconds * 1.1f);
                floe.East += (now.east * 0.9f - floe.East) * pulls;
                floe.North += (now.north * 0.9f - floe.North) * pulls;
                var fast = (float)Math.Sqrt(floe.East * floe.East + floe.North * floe.North);
                float x = floe.At.X + floe.East * seconds, z = floe.At.Z + floe.North * seconds;
                // Its foremost edge meets the bank, or ice that is whole.
                float ahead = fast > 0.01f ? floe.Size * 0.4f / fast : 0, ex = x + floe.East * ahead, ez = z + floe.North * ahead;

                if (fast > 0.01f && (water(ex, ez) == null || At(ex, ez) > 0.01f))
                {
                    (floe.East, floe.North, floe.Spin) = (floe.East * 0.2f, floe.North * 0.2f, floe.Spin * 0.6f);
                    floe.At.Y = now.face;
                    continue;
                }

                floe.At = new V3(x, floe.At.Y + (now.face - floe.At.Y) * Math.Min(1, seconds * 6), z);
                floe.Turn += floe.Spin * seconds;
                floe.Spin += (Math.Sign(floe.Spin) * Math.Min(12, fast * 12) - floe.Spin) * Math.Min(1, seconds * 0.3f);
            }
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
