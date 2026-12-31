using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>The layers one digs through, from the top.</summary>
    public enum SoilLayer { Turf, Soil, Clay, Bedrock }

    /// <summary>
    /// The ground that remembers: hollows, craters, cuts, burnt, wet, frozen and trodden places, laid over
    /// the land's own height. The land itself is a grid of a metre or more, too coarse for a crater, so what
    /// changes is kept apart, in squares of 7.8 m with a node every 24 cm, and only where something changed:
    /// a square nobody touched costs nothing. The engine cuts the land away under such a square and lays a
    /// finer piece in its place.
    /// </summary>
    public sealed class Soil
    {
        /// <summary>A square's side (1/64 of a tile of 500 m, so its edge falls on the land's own grid at every quality), nodes along it, and the step between them.</summary>
        public const float Side = 7.8125f;
        public const int Nodes = 32;
        public const float Step = Side / Nodes;
        /// <summary>Where the next layer begins, metres down.</summary>
        public const float TurfTo = 0.12f, SoilTo = 0.70f, ClayTo = 2.1f;
        /// <summary>No single force digs wider or deeper than this (a weak machine has to redraw it).</summary>
        public const float WidestCrater = 14, DeepestCrater = 6;

        public sealed class Square
        {
            public int X, Z;
            /// <summary>Metres above (a crater's rim) or below the land.</summary>
            public readonly float[] Height = new float[Nodes * Nodes];
            public readonly byte[] Burnt = new byte[Nodes * Nodes];
            public readonly byte[] Wet = new byte[Nodes * Nodes];
            public readonly byte[] Frozen = new byte[Nodes * Nodes];
            public readonly byte[] Trodden = new byte[Nodes * Nodes];
            /// <summary>The day it was last changed: it heals from then on.</summary>
            public int Day;
            /// <summary>Goes up at every change (the engine redraws what it has older).</summary>
            public int Version = 1;
            public bool Dug;
        }

        readonly Dictionary<long, Square> squares = new Dictionary<long, Square>();
        readonly float origin;
        /// <summary>Squares changed since the engine last asked.</summary>
        public readonly HashSet<long> Changed = new HashSet<long>();
        public IReadOnlyDictionary<long, Square> Squares => squares;
        public int Day = 1;

        /// <param name="origin">The land's low corner (−half its size) on both axes.</param>
        public Soil(float origin) => this.origin = origin;

        public static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        public int SquareOf(float v) => (int)Math.Floor((v - origin) / Side);
        public float CornerOf(int square) => origin + square * Side;

        public Square At(int x, int z) => squares.TryGetValue(Key(x, z), out var square) ? square : null;

        Square Touch(int x, int z, bool dug)
        {
            var key = Key(x, z);

            if (!squares.TryGetValue(key, out var square))
            {
                squares[key] = square = new Square { X = x, Z = z };
            }

            square.Day = Day;
            square.Dug |= dug;

            if (Changed.Add(key))
            {
                square.Version++;
            }

            return square;
        }

        /// <summary>The node by its number over the whole land.</summary>
        float Node(int nx, int nz)
        {
            var square = At(nx >> 5, nz >> 5);

            return square == null ? 0 : square.Height[(nz & 31) * Nodes + (nx & 31)];
        }

        /// <summary>How far the ground stands above (+) or below (−) the land at a point.</summary>
        public float Height(float x, float z)
        {
            if (squares.Count == 0)
            {
                return 0;
            }

            var u = (x - origin) / Step;
            var v = (z - origin) / Step;
            var i = (int)Math.Floor(u);
            var j = (int)Math.Floor(v);
            u -= i;
            v -= j;

            return (Node(i, j) * (1 - u) + Node(i + 1, j) * u) * (1 - v) + (Node(i, j + 1) * (1 - u) + Node(i + 1, j + 1) * u) * v;
        }

        public SoilLayer LayerAt(float x, float z)
        {
            var down = -Height(x, z);

            return down < TurfTo ? SoilLayer.Turf : down < SoilTo ? SoilLayer.Soil : down < ClayTo ? SoilLayer.Clay : SoilLayer.Bedrock;
        }

        public static Matter Of(SoilLayer layer) => layer == SoilLayer.Turf ? Matter.Turf : layer == SoilLayer.Soil ? Matter.Soil : layer == SoilLayer.Clay ? Matter.Clay : Matter.Bedrock;

        /// <summary>Burnt, wet and frozen at a point, 0–1.</summary>
        public Matters.State StateAt(float x, float z, out float trodden)
        {
            var state = new Matters.State();
            trodden = 0;
            var nx = (int)Math.Round((x - origin) / Step);
            var nz = (int)Math.Round((z - origin) / Step);
            var square = At(nx >> 5, nz >> 5);

            if (square == null)
            {
                return state;
            }

            var k = (nz & 31) * Nodes + (nx & 31);
            state.Burnt = square.Burnt[k] / 255f;
            state.Wet = square.Wet[k] / 255f;
            state.Frozen = square.Frozen[k] / 255f;
            trodden = square.Trodden[k] / 255f;

            return state;
        }

        // ------------------------------------------------------------------ What forces do to it

        /// <summary>What a force did to the ground: where, how wide and deep, how much earth flew, and what it reached.</summary>
        public struct Hole
        {
            public V3 At;
            public float Radius, Depth, Volume;
            public SoilLayer Reached;
            public bool Any => Radius > 0;
        }

        /// <summary>
        /// The depth and width a strength digs from a point of this depth already: it is spent layer by layer,
        /// so a blow that throws up a metre of soil only scratches the rock under it.
        /// </summary>
        /// <param name="slim">Depth over radius: 0.5 a crater, 0.12 a dent.</param>
        public static (float radius, float depth) Dig(float strength, float already, float slim, float hardness, float atMost)
        {
            var depth = 0f;
            var spent = 0f;
            const float step = 0.02f;

            while (depth < Math.Min(DeepestCrater, atMost * slim))
            {
                var down = already + depth;
                var matter = Of(down < TurfTo ? SoilLayer.Turf : down < SoilTo ? SoilLayer.Soil : down < ClayTo ? SoilLayer.Clay : SoilLayer.Bedrock);
                // A bowl's volume is π/2·r²·d; the next slice of it with r = d / slim.
                var next = depth + step;
                var slice = (float)(Math.PI / 2 / (slim * slim)) * (next * next * next - depth * depth * depth);
                spent += slice * Matters.Of(matter).Hard * hardness;

                if (spent > strength)
                {
                    break;
                }

                depth = next;
            }

            return (depth / slim, depth);
        }

        /// <summary>
        /// A force upon the ground. Blasts throw a crater with a rim, blows a dent, blades a narrow trench along
        /// their way, weight a print; fire burns the turf off, water makes mud, cold binds it hard, lightning
        /// digs a small burnt hole with cracks running from it.
        /// </summary>
        public Hole Strike(Impact force, int seed = 0)
        {
            var hole = new Hole { At = force.At };
            var layer = LayerAt(force.At.X, force.At.Z);
            var state = StateAt(force.At.X, force.At.Z, out _);
            var works = Matters.Works(Of(layer), force.Kind, new Matters.State()) * force.Power;
            // Frozen ground gives less, sodden more.
            var hardness = (1 + 2.2f * state.Frozen) * (1 - 0.45f * state.Wet * (1 - state.Frozen));
            var already = Math.Max(0, -Height(force.At.X, force.At.Z));
            var reach = Math.Min(WidestCrater, Math.Max(0.3f, force.Radius));

            switch (force.Kind)
            {
                case ImpactKind.Blast:
                {
                    (hole.Radius, hole.Depth) = Dig(works, already, 0.46f, hardness, reach);
                    Bowl(ref hole, 0.24f, seed);
                    Spread(force.At, hole.Radius * 1.25f, Trodden, 1);
                    break;
                }

                case ImpactKind.Blow:
                {
                    (hole.Radius, hole.Depth) = Dig(works, already, 0.22f, hardness, Math.Min(reach, 2.2f));
                    Bowl(ref hole, 0.18f, seed);
                    Spread(force.At, hole.Radius * 1.3f, Trodden, 1);
                    break;
                }

                case ImpactKind.Lightning:
                {
                    (hole.Radius, hole.Depth) = Dig(works, already, 0.55f, hardness, Math.Min(reach, 2.4f));
                    Bowl(ref hole, 0.12f, seed);
                    Spread(force.At, Math.Max(hole.Radius * 2.2f, 0.8f), Burnt, 1);
                    break;
                }

                case ImpactKind.Cut:
                {
                    Trench(ref hole, force, works, already, hardness);
                    break;
                }

                case ImpactKind.Weight:
                {
                    // Power is the weight in hundreds of kilograms, the radius its foot.
                    var soft = 1 + 2.5f * state.Wet - 0.9f * state.Frozen;
                    hole.Radius = Math.Max(Step, force.Radius);
                    hole.Depth = Math.Min(0.35f, 0.012f * force.Power * soft / Math.Max(0.05f, hole.Radius * hole.Radius * 8));
                    Spread(force.At, hole.Radius * 1.2f, Trodden, Math.Min(1, 0.25f + force.Power * 0.1f));

                    if (hole.Depth > 0.02f && already < 0.4f)
                    {
                        Bowl(ref hole, 0.10f, seed);
                    }

                    break;
                }

                case ImpactKind.Fire:
                    Spread(force.At, reach, Burnt, Math.Min(1, 0.4f + force.Power * 0.15f) * (1 - 0.9f * state.Wet));
                    Spread(force.At, reach, Wet, -1);
                    Spread(force.At, reach, Frozen, -1);
                    break;

                case ImpactKind.Water:
                    Spread(force.At, reach * 1.2f, Wet, Math.Min(1, 0.5f + force.Power * 0.1f));
                    // A hard jet washes the turf away.
                    if (works > 1)
                    {
                        (hole.Radius, hole.Depth) = Dig(works, already, 0.15f, hardness, Math.Min(reach, 3));
                        Bowl(ref hole, 0.05f, seed);
                    }

                    break;

                case ImpactKind.Cold:
                    Spread(force.At, reach, Frozen, Math.Min(1, 0.45f + force.Power * 0.12f));
                    break;

                case ImpactKind.Wind:
                    break;
            }

            hole.Reached = LayerAt(force.At.X, force.At.Z);

            return hole;
        }

        /// <summary>Which of a square's states a spreading touches.</summary>
        delegate byte[] Which(Square square);

        static readonly Which Burnt = s => s.Burnt, Wet = s => s.Wet, Frozen = s => s.Frozen, Trodden = s => s.Trodden;

        /// <summary>A state laid in a round patch with a torn edge.</summary>
        void Spread(V3 at, float radius, Which which, float amount)
        {
            if (radius <= 0 || amount == 0)
            {
                return;
            }

            Each(at.X, at.Z, radius * 1.15f, false, (square, k, x, z) =>
            {
                var d = Length(x - at.X, z - at.Z) / (radius * (0.86f + 0.28f * Ragged(x, z)));

                if (d >= 1)
                {
                    return;
                }

                var add = amount * Math.Min(1, (1 - d) * 3) * 255;
                var states = which(square);
                states[k] = (byte)Math.Max(0, Math.Min(255, amount > 0 ? Math.Max(states[k], add) : states[k] + add));
            });
        }

        /// <summary>A bowl with a thrown-up rim, its edge uneven.</summary>
        void Bowl(ref Hole hole, float rim, int seed)
        {
            if (hole.Depth < 0.01f)
            {
                hole.Radius = 0;

                return;
            }

            var at = hole.At;
            var radius = hole.Radius;
            var depth = hole.Depth;
            var volume = 0f;

            Each(at.X, at.Z, radius * 1.75f, true, (square, k, x, z) =>
            {
                var turn = Math.Atan2(z - at.Z, x - at.X);
                var uneven = 1 + 0.10f * (float)Math.Sin(turn * 3 + seed) + 0.06f * (float)Math.Sin(turn * 7 + seed * 2.3f);
                var r = Length(x - at.X, z - at.Z) / (radius * uneven);
                var change = 0f;

                if (r < 1)
                {
                    change = -depth * (float)Math.Pow(1 - r * r, 1.15) * (0.94f + 0.12f * Ragged(x * 2.7f, z * 2.7f));
                }

                // What flew out lies round the edge, thinner outward, in clods.
                if (r > 0.72f && r < 1.7f)
                {
                    var up = r < 1 ? (r - 0.72f) / 0.28f : (1.7f - r) / 0.7f;
                    change += depth * rim * up * up * (0.55f + 0.9f * Ragged(x * 1.9f, z * 1.9f));
                }

                square.Height[k] = Math.Max(-DeepestCrater, Math.Min(1.2f, square.Height[k] + change));

                if (change < 0)
                {
                    volume -= change * Step * Step;
                }
            });

            hole.Volume = volume;

            if (depth > 0.15f)
            {
                Slump(at.X, at.Z, Math.Max(radius * 1.75f, 1 - 1.6f * Height(at.X, at.Z)));
            }
        }

        /// <summary>Loose earth does not stand steeper than this (rise over run), rock may.</summary>
        const float SteepestEarth = 1.25f, SteepestRock = 2.6f;

        /// <summary>The walls come down until they stand by themselves: what is over the slope goes to the lower side.</summary>
        void Slump(float x, float z, float radius)
        {
            var i0 = (int)Math.Ceiling((x - radius - origin) / Step);
            var j0 = (int)Math.Ceiling((z - radius - origin) / Step);
            var w = (int)Math.Floor((x + radius - origin) / Step) - i0 + 1;
            var h = (int)Math.Floor((z + radius - origin) / Step) - j0 + 1;

            if (w < 2 || h < 2)
            {
                return;
            }

            var all = new float[w * h];

            for (var j = 0; j < h; j++)
            {
                for (var i = 0; i < w; i++)
                {
                    all[j * w + i] = Node(i0 + i, j0 + j);
                }
            }

            for (var pass = 0; pass < 90; pass++)
            {
                var moved = 0f;

                for (var j = 0; j < h; j++)
                {
                    for (var i = 0; i < w; i++)
                    {
                        if (i + 1 < w)
                        {
                            moved = Math.Max(moved, Settle(all, j * w + i, j * w + i + 1));
                        }

                        if (j + 1 < h)
                        {
                            moved = Math.Max(moved, Settle(all, j * w + i, (j + 1) * w + i));
                        }
                    }
                }

                if (moved < 0.02f)
                {
                    break;
                }
            }

            Each(x, z, radius, true, (square, k, px, pz) =>
            {
                var i = (int)Math.Round((px - origin) / Step) - i0;
                var j = (int)Math.Round((pz - origin) / Step) - j0;

                if (i >= 0 && j >= 0 && i < w && j < h)
                {
                    square.Height[k] = all[j * w + i];
                }
            });
        }

        static float Settle(float[] all, int a, int b)
        {
            var most = (Math.Min(all[a], all[b]) < -ClayTo ? SteepestRock : SteepestEarth) * Step;
            var over = Math.Abs(all[a] - all[b]) - most;

            if (over <= 0)
            {
                return 0;
            }

            var part = all[a] > all[b] ? over * 0.5f : -over * 0.5f;
            all[a] -= part;
            all[b] += part;

            return over;
        }

        /// <summary>A blade's mark: a narrow trench along its way, deepest where it first bit, its walls steep.</summary>
        void Trench(ref Hole hole, Impact force, float works, float already, float hardness)
        {
            var way = new V3(force.Dir.X, 0, force.Dir.Z);
            var side = new V3(force.Edge.X, 0, force.Edge.Z);
            // A level edge scores the ground across its flight, an upright one along it.
            way = Math.Abs(force.Edge.Y) > 0.5f || side.Length < 0.3f ? (way.Length > 0.05f ? way.Normalized : new V3(1, 0, 0)) : side.Normalized;
            var length = Math.Max(0.8f, Math.Min(9, force.Radius * 2.2f));
            // Work is spent on length × width × depth, with a width a quarter of the depth and never under a node.
            var depth = (float)Math.Sqrt(works / (Matters.Of(Of(LayerAt(force.At.X, force.At.Z))).Hard * hardness * length * 3.6f));
            depth = Math.Min(depth, 1.6f);

            if (depth < 0.03f)
            {
                return;
            }

            var width = Math.Max(Step * 0.9f, depth * 0.35f);
            var at = force.At;
            var volume = 0f;
            Each(at.X, at.Z, length * 0.55f + width * 3, true, (square, k, x, z) =>
            {
                var along = (x - at.X) * way.X + (z - at.Z) * way.Z;
                var off = Math.Abs(-(x - at.X) * way.Z + (z - at.Z) * way.X + 0.05f * (float)Math.Sin(along * 5));
                var end = 1 - Math.Abs(along) / (length * 0.5f);

                if (end <= 0 || off > width * 3)
                {
                    return;
                }

                var deep = depth * (float)Math.Pow(Math.Min(1, end * 2.2f), 0.7);
                var change = off < width ? -deep * (1 - off / width * 0.75f) : 0.14f * deep * (1 - (off - width) / (width * 2));
                square.Height[k] = Math.Max(-DeepestCrater, Math.Min(1.2f, square.Height[k] + change));

                if (change < 0)
                {
                    volume -= change * Step * Step;
                }
            });

            hole.Radius = length * 0.5f;
            hole.Depth = depth;
            hole.Volume = volume;
        }

        void Each(float x, float z, float radius, bool dug, Action<Square, int, float, float> what)
        {
            var i0 = (int)Math.Ceiling((x - radius - origin) / Step);
            var i1 = (int)Math.Floor((x + radius - origin) / Step);
            var j0 = (int)Math.Ceiling((z - radius - origin) / Step);
            var j1 = (int)Math.Floor((z + radius - origin) / Step);

            for (var sz = j0 >> 5; sz <= j1 >> 5; sz++)
            {
                for (var sx = i0 >> 5; sx <= i1 >> 5; sx++)
                {
                    var square = Touch(sx, sz, dug);
                    var a0 = Math.Max(i0, sx * Nodes);
                    var a1 = Math.Min(i1, sx * Nodes + Nodes - 1);
                    var b1 = Math.Min(j1, sz * Nodes + Nodes - 1);

                    for (var b = Math.Max(j0, sz * Nodes); b <= b1; b++)
                    {
                        for (var a = a0; a <= a1; a++)
                        {
                            what(square, (b & 31) * Nodes + (a & 31), origin + a * Step, origin + b * Step);
                        }
                    }
                }
            }
        }

        static float Length(float x, float z) => (float)Math.Sqrt(x * x + z * z);

        /// <summary>A small unevenness of the world, 0–1, the same at the same place.</summary>
        static float Ragged(float x, float z)
        {
            var i = (int)Math.Floor(x * 2);
            var j = (int)Math.Floor(z * 2);
            var u = x * 2 - i;
            var v = z * 2 - j;

            return (Chance(i, j) * (1 - u) + Chance(i + 1, j) * u) * (1 - v) + (Chance(i, j + 1) * (1 - u) + Chance(i + 1, j + 1) * u) * v;
        }

        static float Chance(int i, int j)
        {
            var h = (uint)(i * 374761393 + j * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;

            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        // ------------------------------------------------------------------ Time and weather

        /// <summary>
        /// Time over the changed ground: rain wets it, sun dries it, warmth thaws it, days heal it (turf in six
        /// days, a crater in two or three weeks: its floor rises and its rim sinks). Squares with nothing left are forgotten.
        /// </summary>
        /// <param name="hours">Hours of the game passed.</param>
        public void Live(float hours, float rain, float frost)
        {
            var gone = new List<long>();

            foreach (var pair in squares)
            {
                var s = pair.Value;
                var any = false;
                var dry = (int)Math.Round((rain > 0.05f ? rain * 90 : -14) * hours);
                var thaw = (int)Math.Round((frost > 0.05f ? frost * 60 : -40) * hours);
                var heal = hours / 24f / Matters.Of(Matter.Turf).Regrows;
                var changed = false;

                for (var k = 0; k < Nodes * Nodes; k++)
                {
                    var wet = s.Wet[k];
                    // Hollows hold water longer.
                    var w = Clamp(wet + (dry < 0 && s.Height[k] < -0.3f ? dry / 3 : dry), wet > 0 || s.Burnt[k] > 0 || s.Height[k] < -0.05f);
                    var f = Clamp(s.Frozen[k] + thaw, s.Frozen[k] > 0);
                    var b = (byte)Math.Max(0, s.Burnt[k] - (int)Math.Ceiling(heal * 255 * 0.6f));
                    var t = (byte)Math.Max(0, s.Trodden[k] - (int)Math.Ceiling(heal * 255));
                    changed |= w != wet || f != s.Frozen[k] || b != s.Burnt[k];
                    s.Wet[k] = w;
                    s.Frozen[k] = f;
                    s.Burnt[k] = b;
                    s.Trodden[k] = t;
                    var h = s.Height[k];

                    if (h != 0)
                    {
                        var rate = heal * (h < -SoilTo ? 0.25f : 0.5f);
                        var next = Math.Abs(h) < 0.015f ? 0 : h * (1 - Math.Min(0.9f, rate));
                        changed |= Math.Abs(next - h) > 0.01f;
                        s.Height[k] = next;
                    }

                    any |= s.Height[k] != 0 || b > 8 || t > 8 || w > 8 && s.Dug || f > 8;
                }

                if (!any)
                {
                    gone.Add(pair.Key);
                }
                else if (changed && Changed.Add(pair.Key))
                {
                    s.Version++;
                }
            }

            foreach (var key in gone)
            {
                squares.Remove(key);
                Changed.Add(key);
            }
        }

        static byte Clamp(int v, bool may) => (byte)(may ? Math.Max(0, Math.Min(255, v)) : 0);

        // ------------------------------------------------------------------ The save

        /// <summary>
        /// The changed ground as text for the save: per square its place, day and the four states, runs of equal
        /// values packed. A crater of three metres takes about 1.5 KB. Beyond the limit the oldest squares are dropped.
        /// </summary>
        public string Save(int atMost = 400)
        {
            var list = new List<Square>(squares.Values);
            list.Sort((a, b) => b.Day != a.Day ? b.Day.CompareTo(a.Day) : a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));

            if (list.Count > atMost)
            {
                list.RemoveRange(atMost, list.Count - atMost);
            }

            var bytes = new List<byte> { 1 };
            Put(bytes, list.Count);

            foreach (var s in list)
            {
                Put(bytes, s.X);
                Put(bytes, s.Z);
                Put(bytes, s.Day);
                bytes.Add((byte)(s.Dug ? 1 : 0));
                var heights = new byte[Nodes * Nodes];

                for (var k = 0; k < heights.Length; k++)
                {
                    // Down to −6 m and up to 1.2 m in a byte, finer near the surface.
                    var h = s.Height[k];
                    heights[k] = (byte)(h == 0 ? 0 : h > 0 ? 1 + Math.Min(49, (int)Math.Round(h / 1.2f * 49)) : 51 + Math.Min(204, (int)Math.Round(Math.Sqrt(-h / DeepestCrater) * 204)));
                }

                Pack(bytes, heights);
                Pack(bytes, s.Burnt);
                Pack(bytes, s.Wet);
                Pack(bytes, s.Frozen);
                Pack(bytes, s.Trodden);
            }

            return Convert.ToBase64String(bytes.ToArray());
        }

        public void Load(string saved)
        {
            squares.Clear();
            Changed.Clear();

            if (string.IsNullOrEmpty(saved))
            {
                return;
            }

            try
            {
                var bytes = Convert.FromBase64String(saved);
                var at = 1;

                if (bytes.Length < 5 || bytes[0] != 1)
                {
                    return;
                }

                var count = Get(bytes, ref at);

                for (var n = 0; n < count; n++)
                {
                    var s = new Square { X = Get(bytes, ref at), Z = Get(bytes, ref at), Day = Get(bytes, ref at), Dug = bytes[at++] == 1 };
                    var heights = new byte[Nodes * Nodes];
                    Unpack(bytes, ref at, heights);

                    for (var k = 0; k < heights.Length; k++)
                    {
                        var h = heights[k];
                        s.Height[k] = h == 0 ? 0 : h <= 50 ? (h - 1) / 49f * 1.2f : -(float)Math.Pow((h - 51) / 204f, 2) * DeepestCrater;
                    }

                    Unpack(bytes, ref at, s.Burnt);
                    Unpack(bytes, ref at, s.Wet);
                    Unpack(bytes, ref at, s.Frozen);
                    Unpack(bytes, ref at, s.Trodden);
                    var key = Key(s.X, s.Z);
                    squares[key] = s;
                    Changed.Add(key);
                }
            }
            catch (Exception)
            {
                // A spoilt record is forgotten: the ground is whole again, the save lives on.
                squares.Clear();
                Changed.Clear();
            }
        }

        static void Put(List<byte> to, int v)
        {
            to.Add((byte)v);
            to.Add((byte)(v >> 8));
            to.Add((byte)(v >> 16));
            to.Add((byte)(v >> 24));
        }

        static int Get(byte[] from, ref int at)
        {
            var v = from[at] | from[at + 1] << 8 | from[at + 2] << 16 | from[at + 3] << 24;
            at += 4;

            return v;
        }

        static void Pack(List<byte> to, byte[] values)
        {
            for (var k = 0; k < values.Length;)
            {
                var run = 1;

                while (k + run < values.Length && run < 255 && values[k + run] == values[k])
                {
                    run++;
                }

                to.Add((byte)run);
                to.Add(values[k]);
                k += run;
            }
        }

        static void Unpack(byte[] from, ref int at, byte[] into)
        {
            for (var k = 0; k < into.Length;)
            {
                int run = from[at++];
                var value = from[at++];

                for (var r = 0; r < run && k < into.Length; r++)
                {
                    into[k++] = value;
                }

                if (run == 0)
                {
                    throw new FormatException();
                }
            }
        }
    }
}
