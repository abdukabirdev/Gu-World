using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>
    /// The ground that remembers: hollows, craters, cuts, burnt, wet, frozen and trodden places, laid over
    /// the land's own height. The land itself is a grid of a metre or more, too coarse for a crater, so what
    /// changes is kept apart, in squares of 7.8 m with a node every 24 cm, and only where something changed:
    /// a square nobody touched costs nothing. The engine cuts the land away under such a square and lays a
    /// finer piece in its place. What one digs through depends on the place (<see cref="Beds"/>); bare rock is not dug but
    /// broken (<see cref="Rocks"/>).
    /// </summary>
    public sealed class Soil
    {
        /// <summary>A square's side (1/64 of a tile of 500 m, so its edge falls on the land's own grid at every quality), nodes along it, and the step between them.</summary>
        public const float Side = 7.8125f;
        public const int Nodes = 32;
        public const float Step = Side / Nodes;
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
        /// <summary>How high the land lies at a place before anything was done to it: a blade enters a bank otherwise than a meadow. Null: all is level.</summary>
        public Func<float, float, float> Land;

        /// <param name="origin">The land's low corner (−half its size) on both axes.</param>
        /// <param name="bed">The number of the bed a place has (<see cref="Beds.All"/>); none: the same ground everywhere.</param>
        public Soil(float origin, Func<float, float, int> bed = null)
        {
            this.origin = origin;
            this.bed = bed;
        }

        readonly Func<float, float, int> bed;
        /// <summary>Beds are told for patches of two metres; the edge between two of them wanders.</summary>
        const float Patch = Side / 4;
        readonly Dictionary<long, byte> beds = new Dictionary<long, byte>();

        /// <summary>Which bed lies at a place.</summary>
        public int BedAt(float x, float z)
        {
            if (bed == null)
            {
                return Beds.Old;
            }

            var i = (int)Math.Floor((x + 1.8f * (Ragged(x * 0.55f, z * 0.55f) - 0.5f) + 0.5f * (Ragged(x * 2.1f, z * 2.1f) - 0.5f) - origin) / Patch);
            var j = (int)Math.Floor((z + 1.8f * (Ragged(x * 0.55f + 71, z * 0.55f) - 0.5f) + 0.5f * (Ragged(x * 2.1f, z * 2.1f + 37) - 0.5f) - origin) / Patch);
            var key = Key(i, j);

            if (!beds.TryGetValue(key, out var number))
            {
                if (beds.Count > 30000)
                {
                    beds.Clear();
                }

                beds[key] = number = (byte)bed(origin + (i + 0.5f) * Patch, origin + (j + 0.5f) * Patch);
            }

            return number;
        }

        /// <summary>What lies at the ground's present face, or so many metres under it.</summary>
        public Matter MatterAt(float x, float z, float deeper = 0)
        {
            var h = Height(x, z);
            var down = h < 0 ? -h : h > 0.03f ? Heaped(h) : 0;

            return Beds.All[BedAt(x, z)].At((down + deeper) / Beds.Swell(x, z));
        }

        /// <summary>A heap of thrown earth is of what lay under the turf.</summary>
        public static float Heaped(float up) => 0.16f + up * 1.2f;

        /// <summary>What the lumps are that lie loose at a place whose ground was raised (or dug) by so much.</summary>
        public Matter Loose(float x, float z, float rise) => rise < -0.03f ? MatterAt(x, z) : Beds.All[BedAt(x, z)].At(Heaped(Math.Max(0.02f, rise)) / Beds.Swell(x, z));

        public static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        public int SquareOf(float v) => (int)Math.Floor((v - origin) / Side);
        public float CornerOf(int square) => origin + square * Side;

        public Square At(int x, int z) => squares.TryGetValue(Key(x, z), out var square) ? square : null;

        /// <summary>Whether bare rock is broken in the square with this low corner: it is kept open though nothing was dug there.</summary>
        public Func<float, float, bool> Broken;

        /// <summary>The ground round a place has changed by something besides digging (rock was broken there).</summary>
        public void Mark(float x, float z, float radius)
        {
            for (var sz = SquareOf(z - radius); sz <= SquareOf(z + radius); sz++)
            {
                for (var sx = SquareOf(x - radius); sx <= SquareOf(x + radius); sx++)
                {
                    Touch(sx, sz, true);
                }
            }
        }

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
            /// <summary>What lay on top before, and what it came to.</summary>
            public Matter Top, Reached;
            public bool Any => Radius > 0;
        }

        /// <summary>What a cubic metre of it costs a force of this kind: its hardness over the share of the force that works on it; frozen it costs more, sodden less.</summary>
        static float Costs(Bed bed, Matter matter, ImpactKind kind, in Matters.State state)
        {
            var pass = Matters.Of(matter);
            var share = pass.Share(kind);

            if (share <= 0)
            {
                return float.PositiveInfinity;
            }

            var hard = pass.Hard / share;

            if (Beds.EarthOf(matter).Rock)
            {
                return hard;
            }

            if (matter == Matter.Soil || matter == Matter.Litter)
            {
                hard *= bed.Bound;
            }

            var wet = state.Wet * (1 - state.Frozen);
            // Wet sand holds together better than dry; wet clay hardly at all, and fire bakes it into brick.
            hard *= 1 - (matter == Matter.Clay ? 0.5f : matter == Matter.Sand ? -0.2f : 0.45f) * wet;

            return hard * (1 + 2.2f * state.Frozen) * (matter == Matter.Clay && state.Burnt > 0.5f ? 1.6f : 1);
        }

        /// <summary>
        /// The depth and width a force digs from a point of this depth already: it is spent layer by layer, each by its own
        /// hardness and the share it takes, so a blow that throws up a metre of soil only scratches the rock under it.
        /// </summary>
        /// <param name="slim">Depth over radius: 0.5 a crater, 0.12 a dent.</param>
        /// <param name="swell">How much deeper than they should the layers lie here (<see cref="Beds.Swell"/>).</param>
        public static (float radius, float depth) Dig(Bed bed, float swell, ImpactKind kind, float strength, float already, float slim, in Matters.State state, float atMost)
        {
            var depth = 0f;
            var spent = 0f;
            const float step = 0.02f;

            while (depth < Math.Min(DeepestCrater, atMost * slim))
            {
                // A bowl's volume is π/2·r²·d; the next slice of it with r = d / slim.
                var next = depth + step;
                var slice = (float)(Math.PI / 2 / (slim * slim)) * (next * next * next - depth * depth * depth);
                spent += slice * Costs(bed, bed.At((already + depth) / swell), kind, state);

                if (!(spent <= strength))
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
            var bed = Beds.All[BedAt(force.At.X, force.At.Z)];
            var swell = Beds.Swell(force.At.X, force.At.Z);
            var hole = new Hole { At = force.At, Top = MatterAt(force.At.X, force.At.Z) };
            var state = StateAt(force.At.X, force.At.Z, out _);
            var already = Math.Max(0, -Height(force.At.X, force.At.Z));
            var reach = Math.Min(WidestCrater, Math.Max(0.3f, force.Radius));
            (float, float) Digs(float slim, float most) => Dig(bed, swell, force.Kind, force.Power, already, slim, state, most);

            switch (force.Kind)
            {
                case ImpactKind.Blast:
                {
                    (hole.Radius, hole.Depth) = Digs(0.46f, reach);
                    Bowl(ref hole, 0.24f, seed);
                    Spread(force.At, hole.Radius * 1.25f, Trodden, 1);
                    break;
                }

                case ImpactKind.Blow:
                {
                    (hole.Radius, hole.Depth) = Digs(0.22f, Math.Min(reach, 2.2f));
                    Bowl(ref hole, 0.18f, seed);
                    Spread(force.At, hole.Radius * 1.3f, Trodden, 1);
                    break;
                }

                case ImpactKind.Lightning:
                {
                    (hole.Radius, hole.Depth) = Digs(0.55f, Math.Min(reach, 2.4f));
                    Bowl(ref hole, 0.12f, seed);
                    Spread(force.At, Math.Max(hole.Radius * 2.2f, 0.8f), Burnt, 1);
                    Star(force.At, Math.Min(3.2f, 1 + force.Power * 0.16f), seed);
                    break;
                }

                case ImpactKind.Cut:
                {
                    Trench(ref hole, force, bed, swell, already, state);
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
                    Spread(force.At, reach * 0.85f, Wet, Math.Min(1, 0.5f + force.Power * 0.1f), 0.6f, 1.6f);
                    // Water wets; only a hard jet washes a hand's depth of the turf away, where it struck and no wider.
                    if (force.Power * Matters.Of(hole.Top).Share(ImpactKind.Water) > 1)
                    {
                        (hole.Radius, hole.Depth) = Digs(0.11f, Math.Min(reach * (0.16f + 0.014f * Math.Min(20, force.Power)), 2));
                        Bowl(ref hole, 0.02f, seed);
                    }

                    break;

                case ImpactKind.Cold:
                    Spread(force.At, reach * 1.1f, Frozen, Math.Min(1, 0.45f + force.Power * 0.12f), 0.85f, 1.3f);
                    break;

                case ImpactKind.Wind:
                    break;
            }

            hole.Reached = MatterAt(force.At.X, force.At.Z);

            return hole;
        }

        /// <summary>A pit of a given size: what roots leave when they are torn out.</summary>
        public Hole Pit(V3 at, float radius, float depth, int seed = 0)
        {
            var hole = new Hole { At = at, Top = MatterAt(at.X, at.Z), Radius = radius, Depth = depth };
            Bowl(ref hole, 0.14f, seed);
            Spread(at, radius * 1.15f, Trodden, 1);
            hole.Reached = MatterAt(at.X, at.Z);

            return hole;
        }

        /// <summary>Which of a square's states a spreading touches.</summary>
        delegate byte[] Which(Square square);

        static readonly Which Burnt = s => s.Burnt, Wet = s => s.Wet, Frozen = s => s.Frozen, Trodden = s => s.Trodden;

        /// <summary>Lightning runs out from where it struck along the top of the ground: five to eight crooked rays of soot, each dying away.</summary>
        void Star(V3 at, float reach, int seed)
        {
            var random = new Random(seed * 7919 + 13);
            float R(float from, float to) => from + (float)random.NextDouble() * (to - from);
            var rays = random.Next(5, 9);

            for (var k = 0; k < rays; k++)
            {
                var way = (k + R(-0.3f, 0.3f)) * (float)Math.PI * 2 / rays;
                var far = reach * R(0.55f, 1);
                float x = at.X, z = at.Z;

                for (var gone = 0.2f; gone < far; gone += 0.2f)
                {
                    way += R(-0.35f, 0.35f);
                    x += (float)Math.Cos(way) * 0.2f;
                    z += (float)Math.Sin(way) * 0.2f;
                    var left = 1 - gone / far;
                    Spread(new V3(x, at.Y, z), 0.24f + 0.16f * left, Burnt, 0.45f + 0.55f * left);
                }
            }
        }

        /// <summary>A state laid in a round patch with a torn edge.</summary>
        /// <param name="torn">How uneven the edge is, of the radius.</param>
        /// <param name="steep">How soon it is full from the edge inward.</param>
        void Spread(V3 at, float radius, Which which, float amount, float torn = 0.28f, float steep = 3)
        {
            if (radius <= 0 || amount == 0)
            {
                return;
            }

            // The farthest tongue ends where the squares it looks through do.
            var least = radius * (1 - torn * 0.5f) / Math.Max(1, 0.86f + torn * 0.5f);
            var more = radius * torn / Math.Max(1, 0.86f + torn * 0.5f);

            Each(at.X, at.Z, radius * 1.15f, false, (square, k, x, z) =>
            {
                // Torn more, it runs out in wide tongues, not in a fringe.
                var ragged = torn > 0.5f ? Ragged(x * 0.45f + 17, z * 0.45f) * 0.7f + Ragged(x, z) * 0.3f : Ragged(x, z);
                var d = Length(x - at.X, z - at.Z) / (least + more * ragged);

                if (d >= 1)
                {
                    return;
                }

                var add = amount * Math.Min(1, (1 - d) * steep) * 255;
                var states = which(square);
                states[k] = (byte)Math.Max(0, Math.Min(255, amount > 0 ? Math.Max(states[k], add) : states[k] + add));
            });
        }

        /// <summary>Fire has gone over it: black where it burnt, singed some way round, dry and thawed.</summary>
        public void Scorch(V3 at, float radius, float amount)
        {
            Each(at.X, at.Z, radius * 1.15f, false, (square, k, x, z) =>
            {
                var d = Length(x - at.X, z - at.Z) / (radius * (0.86f + 0.28f * Ragged(x, z)));

                if (d >= 1)
                {
                    return;
                }

                // Full as far as a third of the way, then less and less.
                var t = Math.Min(1, (1 - d) * 1.5f);
                square.Burnt[k] = (byte)Math.Max(square.Burnt[k], Math.Min(255, amount * t * t * (3 - 2 * t) * 255));

                if (d < 0.65f)
                {
                    square.Wet[k] = (byte)(square.Wet[k] * (1 - amount));
                    square.Frozen[k] = (byte)(square.Frozen[k] * (1 - amount));
                }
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
            // Clay and frozen earth stand in walls, sand runs down into a funnel.
            var body = Beds.EarthOf(MatterAt(at.X, at.Z, depth * 0.5f));
            var steep = body.Stands >= 65 ? 1.7f : body.Loose ? 0.85f : 1;
            rim *= body.Rock ? 0.3f : 1;

            Each(at.X, at.Z, radius * 1.75f, true, (square, k, x, z) =>
            {
                var turn = Math.Atan2(z - at.Z, x - at.X);
                var uneven = 1 + 0.10f * (float)Math.Sin(turn * 3 + seed) + 0.06f * (float)Math.Sin(turn * 7 + seed * 2.3f);
                var r = Length(x - at.X, z - at.Z) / (radius * uneven);
                var change = 0f;

                if (r < 1)
                {
                    change = -depth * (float)Math.Pow(1 - Math.Pow(r, 2 * steep), 1.15) * (0.94f + 0.12f * Ragged(x * 2.7f, z * 2.7f));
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

        /// <summary>The steepest each earth stands, a step of the net: rise over its run.</summary>
        static readonly float[] stands = Array.ConvertAll(Beds.Earths, e => Math.Min(3.4f, (float)Math.Tan(e.Stands * Math.PI / 180)) * Step);

        /// <summary>The walls come down until they stand by themselves, sand flat, clay almost upright: what is over the slope goes to the lower side.</summary>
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
            var most = new float[w * h];
            var of = new Bed[w * h];
            var swell = new float[w * h];

            for (var j = 0; j < h; j++)
            {
                for (var i = 0; i < w; i++)
                {
                    var k = j * w + i;
                    all[k] = Node(i0 + i, j0 + j);
                    of[k] = Beds.All[BedAt(origin + (i0 + i) * Step, origin + (j0 + j) * Step)];
                    swell[k] = Beds.Swell(origin + (i0 + i) * Step, origin + (j0 + j) * Step);
                }
            }

            for (var pass = 0; pass < 90; pass++)
            {
                var moved = 0f;

                if (pass % 6 == 0)
                {
                    for (var k = 0; k < all.Length; k++)
                    {
                        // A heap of thrown earth lies flatter than what it was dug from stood.
                        most[k] = all[k] > 0.03f ? 0.8f * Step : stands[Beds.NumberOf(of[k].At(-all[k] / swell[k]))];
                    }
                }

                for (var j = 0; j < h; j++)
                {
                    for (var i = 0; i < w; i++)
                    {
                        if (i + 1 < w)
                        {
                            moved = Math.Max(moved, Settle(all, most, j * w + i, j * w + i + 1));
                        }

                        if (j + 1 < h)
                        {
                            moved = Math.Max(moved, Settle(all, most, j * w + i, (j + 1) * w + i));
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

        static float Settle(float[] all, float[] most, int a, int b)
        {
            // A wall stands as the weaker of its two earths does.
            var over = Math.Abs(all[a] - all[b]) - Math.Min(most[a], most[b]);

            if (over <= 0)
            {
                return 0;
            }

            var part = all[a] > all[b] ? over * 0.5f : -over * 0.5f;
            all[a] -= part;
            all[b] += part;

            return over;
        }

        /// <summary>The way a blade goes over the ground: a level edge scores it across its flight, an upright one along it.</summary>
        public static V3 Scores(Impact force)
        {
            var way = new V3(force.Dir.X, 0, force.Dir.Z);
            var side = new V3(force.Edge.X, 0, force.Edge.Z);

            return Math.Abs(force.Edge.Y) > 0.5f || side.Length < 0.3f ? (way.Length > 0.05f ? way.Normalized : new V3(1, 0, 0)) : side.Normalized;
        }

        /// <summary>Where water stands or runs the ground under it is wet, and a hand's breadth round it. Returns whether anything changed.</summary>
        public bool Soaks(Flow.Sheet sheet)
        {
            var square = At(sheet.X, sheet.Z);
            var some = 0;

            for (var b = 0; b < Nodes; b++)
            {
                for (var a = 0; a < Nodes; a++)
                {
                    var k = b * Nodes + a;
                    var wets = Wets(sheet, k) ? 255 : a > 0 && Wets(sheet, k - 1) || a < Nodes - 1 && Wets(sheet, k + 1) || b > 0 && Wets(sheet, k - Nodes) || b < Nodes - 1 && Wets(sheet, k + Nodes) ? 190 : 0;

                    // A river's own bed, turned up: wet as far as its water climbs in it. (Else the wet ended in a straight line, where the old bank had been.)
                    if (wets < 255 && square != null && Math.Abs(square.Height[k]) > 0.02f && !float.IsNaN(sheet.River[k]))
                    {
                        var over = sheet.Ground[k] - sheet.River[k];
                        wets = over < 0.02f ? 255 : over < 0.20f ? 190 : wets;
                    }

                    if (wets == 0 || square != null && square.Wet[k] >= wets - 12)
                    {
                        continue;
                    }

                    square = square ?? Touch(sheet.X, sheet.Z, false);
                    square.Wet[k] = (byte)wets;
                    some++;
                }
            }

            if (some > 0)
            {
                Touch(sheet.X, sheet.Z, false);
            }

            return some > 0;
        }

        static bool Wets(Flow.Sheet sheet, int k) => sheet.Deep[k] > 0.0015f && float.IsNaN(sheet.River[k]);

        /// <summary>What was thrown up out of the water comes down round the place: all is wet there, whatever it is, its edge in tongues.</summary>
        public void Splashed(V3 at, float radius) => Spread(at, radius, Wet, 1, 0.5f, 2);

        /// <summary>
        /// A blade that comes lying goes in under the turf: what is thin over it is thrown off, and where it has come too deep a low wall stands; in a steep bank it
        /// leaves a ledge as far in as the earth over it gives way. The plane of the blade and the ground's own surface make it, whatever they are. Returns false
        /// where it only parted the ground in a line: that is a trench.
        /// </summary>
        bool Shave(ref Hole hole, Impact force, float depth)
        {
            V3 plane = force.Plane, edge = force.Edge, way = force.Dir;
            float Top(float x, float z) => (Land != null ? Land(x, z) : 0) + Height(x, z);
            float x0 = force.At.X, z0 = force.At.Z, here = Top(x0, z0);
            var half = Math.Max(0.5f, Math.Min(3.5f, force.Radius));
            var into = Math.Min(2.8f, depth * 2.3f);
            var level = Length(way.X, way.Z);
            // How steeply the ground climbs before it: the earth over the slit falls out of a bank, a meadow's holds.
            var climbs = level > 0.05f ? Math.Max(0, Top(x0 + way.X / level * 0.6f, z0 + way.Z / level * 0.6f) - here) / 0.6f : 0;
            var thin = Math.Min(depth, 0.17f + 0.45f * Math.Min(1, climbs));
            var nodes = new List<(Square square, int k, float change)>();
            float volume = 0, deepest = 0;
            Each(x0, z0, half + into + Step, true, (square, k, x, z) =>
            {
                float dx = x - x0, dz = z - z0;
                var face = here - (plane.X * dx + plane.Z * dz) / plane.Y;
                var p = new V3(dx, face - here, dz);
                float u = V3.Dot(p, edge), v = V3.Dot(p, way);
                u += 0.10f * (Ragged(x * 1.7f, z * 1.7f) - 0.5f);
                var far = 1 - u * u / (half * half);

                if (far <= 0 || v < -Step)
                {
                    return;
                }

                far = into * (float)Math.Sqrt(far) * (0.9f + 0.2f * Ragged(x * 2.3f + 9, z * 2.3f));
                var over = Top(x, z) - face;

                if (v <= far && over > 0.012f && over < thin)
                {
                    var change = over * (0.90f + 0.10f * Ragged(x * 3.1f, z * 3.1f));
                    nodes.Add((square, k, -change));
                    volume += change * Step * Step;
                    deepest = Math.Max(deepest, change);
                }
                else if (v > far && v < far + 0.7f && over < thin * 2)
                {
                    // What it threw up lies before it.
                    nodes.Add((square, k, thin * 0.22f * (1 - (v - far) / 0.7f) * Ragged(x * 2.9f, z * 2.9f)));
                }
            });

            if (deepest < 0.05f || volume < 0.03f)
            {
                return false;
            }

            foreach (var (square, k, change) in nodes)
            {
                square.Height[k] = Math.Max(-DeepestCrater, Math.Min(1.2f, square.Height[k] + change));
            }

            hole.Radius = Math.Max(half, into * 0.6f);
            hole.Depth = deepest;
            hole.Volume = volume;

            return true;
        }

        /// <summary>A blade's mark: a narrow trench along its way, deepest where it first bit, its walls steep.</summary>
        void Trench(ref Hole hole, Impact force, Bed bed, float swell, float already, in Matters.State state)
        {
            var way = Scores(force);
            var length = Math.Max(0.8f, Math.Min(9, force.Radius * 2.2f));
            // Work is spent on length × width × depth, with a width a quarter of the depth and never under a node; layer by layer, as in a pit.
            var depth = 0f;

            for (var spent = 0f; depth < 1.6f; depth += 0.01f)
            {
                spent += length * 3.6f * (2 * depth + 0.01f) * 0.01f * Costs(bed, bed.At((already + depth) / swell), ImpactKind.Cut, state);

                if (!(spent <= force.Power))
                {
                    break;
                }
            }

            if (depth < 0.03f)
            {
                return;
            }

            if (force.Plane.Y > 0.42f && Shave(ref hole, force, depth))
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
                // Sand closes in three days, turf in six, rock hardly ever.
                var days = Math.Max(1, Matters.Of(Beds.All[BedAt(CornerOf(s.X) + Side * 0.5f, CornerOf(s.Z) + Side * 0.5f)].Of[0]).Regrows);
                var heal = hours / 24f / days;
                // Soot and footprints go by themselves, soon in the rain, off rock as off grass.
                var clean = hours / 24f / Math.Min(12, days) * (1 + 2 * rain);
                var changed = false;

                for (var k = 0; k < Nodes * Nodes; k++)
                {
                    var wet = s.Wet[k];
                    // Hollows hold water longer.
                    var w = Clamp(wet + (dry < 0 && s.Height[k] < -0.3f ? dry / 3 : dry), wet > 0 || s.Burnt[k] > 0 || s.Height[k] < -0.05f);
                    var f = Clamp(s.Frozen[k] + thaw, s.Frozen[k] > 0);
                    var b = (byte)Math.Max(0, s.Burnt[k] - (int)Math.Ceiling(clean * 255 * 0.6f));
                    var t = (byte)Math.Max(0, s.Trodden[k] - (int)Math.Ceiling(clean * 255));
                    changed |= w != wet || f != s.Frozen[k] || b != s.Burnt[k];
                    s.Wet[k] = w;
                    s.Frozen[k] = f;
                    s.Burnt[k] = b;
                    s.Trodden[k] = t;
                    var h = s.Height[k];

                    if (h != 0)
                    {
                        var rate = heal * (h < -0.7f ? 0.25f : 0.5f);
                        var next = Math.Abs(h) < 0.015f ? 0 : h * (1 - Math.Min(0.9f, rate));
                        changed |= Math.Abs(next - h) > 0.01f;
                        s.Height[k] = next;
                    }

                    any |= s.Height[k] != 0 || b > 8 || t > 8 || w > 8 && s.Dug || f > 8;
                }

                if (!any && (Broken == null || !Broken(CornerOf(s.X), CornerOf(s.Z))))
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
