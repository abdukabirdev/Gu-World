using System;
using System.Collections.Generic;

namespace GuWorld.Core.Gen
{
    /// <summary>Something that gives light in a cave: the spring, a patch of orchids, a crystal.</summary>
    public struct Lamp
    {
        /// <summary>From the cave's sill, as everything in it.</summary>
        public V3 At;
        public float Reach, Strength;
        public Tint Hue;
    }

    /// <summary>Still water on a cave's floor; a spring's gives light and rises in its middle.</summary>
    public struct Basin
    {
        public V3 At;
        public float Wide, Long;
        public bool Spring;
    }

    /// <summary>A thing that stands on a cave's floor or hangs from its roof.</summary>
    public struct Growth
    {
        public enum What { Orchid, Crystal, Icicle, Mushroom }

        public What Kind;
        public V3 At, Up;
        public float Size, Turn;
    }

    /// <summary>
    /// A hollow under the mountain: a mouth in an outcrop of rock, a way down, halls. It is told as shapes (bores strung from point to
    /// point, halls with a level floor, columns left standing) and the rock's own roughness; <see cref="Air"/> says how far a place is from
    /// its walls, <see cref="Carve"/> makes the walls' net of that, <see cref="Shine"/> how much light comes to every place in it. All of it
    /// is counted from the sill of the mouth, in metres: east, up, north.
    /// </summary>
    public sealed class Cave
    {
        /// <summary>The net's step, metres; the cells of a block to a side.</summary>
        public const float Cell = 0.42f;
        const int Block = 14;

        struct Bore
        {
            public V3 A, B;
            public float WideA, WideB, UpA, UpB, DownA, DownB;
        }

        struct Hall
        {
            public V3 At;
            public float Wide, Long, Up, Down, Sin, Cos;
        }

        /// <summary>Rock left standing between floor and roof; of a tooth only the lower or the upper end.</summary>
        struct Column
        {
            public float X, Z, Thick, Floor, Roof;
            /// <summary>0: whole; 1: a tooth from the floor; 2: from the roof.</summary>
            public int Tooth;
        }

        /// <summary>A block of the outcrop at the mouth: what lies within all its planes.</summary>
        struct Stone
        {
            public V3 At, Half;
            public V3[] Faces;
            public float[] Off;
        }

        public readonly string Name, Title;
        public readonly V3 Sill;
        /// <summary>The way in, degrees from north.</summary>
        public readonly float Turn;
        public readonly Tint Glow;
        readonly int seed;
        readonly float ahead0, ahead1;
        readonly Func<float, float, float> ground;
        readonly List<Bore> bores = new List<Bore>();
        readonly List<Hall> halls = new List<Hall>();
        readonly List<Column> columns = new List<Column>();
        readonly List<Stone> stones = new List<Stone>();
        /// <summary>The steps hewn into the way down: middle of the top, half the width, which way they go.</summary>
        readonly List<(V3 at, float half, V3 way)> steps = new List<(V3, float, V3)>();
        public readonly List<Lamp> Lamps = new List<Lamp>();
        public readonly List<Basin> Basins = new List<Basin>();
        public readonly List<Growth> Growths = new List<Growth>();
        /// <summary>The box it lies in.</summary>
        public V3 Low = new V3(1e9f, 1e9f, 1e9f), High = new V3(-1e9f, -1e9f, -1e9f);
        /// <summary>How far from the sill the outcrop reaches, metres.</summary>
        public float Outcrop;

        public Cave(string name, string title, float x, float z, float turn, Tint glow, int seed, Func<float, float, float> ground)
        {
            Name = name;
            Title = title;
            Turn = turn;
            Glow = glow;
            this.seed = seed;
            this.ground = ground;
            Sill = new V3(x, ground(x, z), z);
            ahead0 = (float)Math.Sin(turn * Math.PI / 180);
            ahead1 = (float)Math.Cos(turn * Math.PI / 180);
        }

        // ------------------------------------------------------------------ Telling it

        /// <summary>A place told by the way in: metres ahead, to the right, up.</summary>
        public V3 Place(float ahead, float right, float up) => new V3(ahead0 * ahead + ahead1 * right, up, ahead1 * ahead - ahead0 * right);

        void Holds(V3 at, float wide, float up, float down)
        {
            Low = new V3(Math.Min(Low.X, at.X - wide), Math.Min(Low.Y, at.Y - down), Math.Min(Low.Z, at.Z - wide));
            High = new V3(Math.Max(High.X, at.X + wide), Math.Max(High.Y, at.Y + up), Math.Max(High.Z, at.Z + wide));
        }

        /// <summary>A way from place to place. Each: metres ahead, right, the floor's height; half the width; the height over the floor.</summary>
        public Cave Way(bool stairs, params (float ahead, float right, float floor, float wide, float high)[] beads)
        {
            for (var i = 0; i < beads.Length; i++)
            {
                var b = beads[i];
                float down = b.high * 0.45f, up = b.high * 0.55f;
                var at = Place(b.ahead, b.right, b.floor + down);
                Holds(at, b.wide + 1.5f, up + 1.5f, down + 1);

                if (i == 0)
                {
                    continue;
                }

                var c = beads[i - 1];
                var from = Place(c.ahead, c.right, c.floor + c.high * 0.45f);
                bores.Add(new Bore { A = from, B = at, WideA = c.wide, WideB = b.wide, UpA = c.high * 0.55f, UpB = up, DownA = c.high * 0.45f, DownB = down });

                if (stairs && c.floor - b.floor > 1)
                {
                    Hew(Place(c.ahead, c.right, c.floor), Place(b.ahead, b.right, b.floor), Math.Min(c.wide, b.wide) * 0.82f);
                }
            }

            return this;
        }

        void Hew(V3 from, V3 to, float half)
        {
            var way = new V3(to.X - from.X, 0, to.Z - from.Z);
            var far = way.Length;
            way = way.Normalized;
            var many = (int)Math.Ceiling(far / 0.46f);

            for (var i = 0; i < many; i++)
            {
                var t = (i + 0.5f) / many;
                // The step is as high as the floor at its upper edge.
                var top = Noise.Lerp(from.Y, to.Y, i / (float)many) + 0.03f;
                var at = from + way * (far * t);
                steps.Add((new V3(at.X, top, at.Z), half * (0.94f + 0.12f * Noise.Hash01(i, 7, seed)), way));
            }
        }

        /// <summary>A hall with a level floor.</summary>
        public Cave Room(float ahead, float right, float floor, float wide, float length, float high, float turned = 0)
        {
            var down = Math.Min(4.5f, high * 0.34f);
            var angle = (Turn + turned) * Math.PI / 180;
            var at = Place(ahead, right, floor + down);
            halls.Add(new Hall { At = at, Wide = wide, Long = length, Up = high - down, Down = down, Sin = (float)Math.Sin(angle), Cos = (float)Math.Cos(angle) });
            Holds(at, Math.Max(wide, length) + 2, high - down + 2, down + 2);

            return this;
        }

        /// <summary>A basin in the floor, with its water a hand under the brim.</summary>
        public Cave Pool(float ahead, float right, float floor, float wide, float length, float deep, bool spring)
        {
            var angle = Turn * Math.PI / 180;
            halls.Add(new Hall { At = Place(ahead, right, floor), Wide = wide, Long = length, Up = 0.6f, Down = deep, Sin = (float)Math.Sin(angle), Cos = (float)Math.Cos(angle) });
            Basins.Add(new Basin { At = Place(ahead, right, floor - 0.22f), Wide = wide * 1.12f, Long = length * 1.12f, Spring = spring });

            if (spring)
            {
                Lamps.Add(new Lamp { At = Place(ahead, right, floor + 0.9f), Reach = 15 + Math.Max(wide, length) * 1.6f, Strength = 2.1f, Hue = Glow });
            }

            return this;
        }

        /// <summary>Columns and teeth of stone, scattered over a hall with room to walk between them.</summary>
        public Cave Pillars(int hall, int whole, int teeth, float thin, float thick)
        {
            var room = halls[hall];
            var random = new Rng(seed * 31 + hall);

            for (var i = 0; i < (whole + teeth) * 14 && whole + teeth > 0; i++)
            {
                float a = random.Range(0, 6.2832f), r = (float)Math.Sqrt(random.Range(0.06f, 0.86f));
                float across = (float)Math.Sin(a) * r * room.Wide, along = (float)Math.Cos(a) * r * room.Long;
                float x = room.At.X + along * room.Sin + across * room.Cos, z = room.At.Z + along * room.Cos - across * room.Sin;
                var wide = random.Range(thin, thick) * (whole > 0 ? 1 : 0.62f);
                var free = true;

                foreach (var other in columns)
                {
                    free &= Vec2.Distance(new Vec2(other.X, other.Z), new Vec2(x, z)) > 2.6f + other.Thick + wide;
                }

                foreach (var basin in Basins)
                {
                    free &= Vec2.Distance(new Vec2(basin.At.X, basin.At.Z), new Vec2(x, z)) > Math.Max(basin.Wide, basin.Long) + wide + 1;
                }

                foreach (var bore in bores)
                {
                    free &= Math.Min(Off(bore.A, x, z), Off(bore.B, x, z)) > wide + 3;
                }

                if (!free)
                {
                    continue;
                }

                var roof = room.At.Y + room.Up * (float)Math.Sqrt(Math.Max(0, 1 - r * r));
                columns.Add(new Column { X = x, Z = z, Thick = wide, Floor = room.At.Y - room.Down, Roof = roof, Tooth = whole > 0 ? 0 : 1 + (teeth & 1) });

                if (whole > 0)
                {
                    whole--;
                }
                else
                {
                    teeth--;
                }
            }

            return this;
        }

        static float Off(V3 at, float x, float z) => (float)Math.Sqrt((at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z));

        /// <summary>A block of the outcrop, its faces broken at random.</summary>
        public Cave Rock(float ahead, float right, float up, float wide, float high, float deep)
        {
            var random = new Rng(seed * 101 + stones.Count);
            var faces = new V3[15];
            var off = new float[15];

            for (var i = 0; i < faces.Length; i++)
            {
                // Spread over the ball evenly, then shaken.
                float y = 1 - 2 * (i + 0.5f) / faces.Length, round = (float)Math.Sqrt(1 - y * y), a = i * 2.39996f;
                faces[i] = new V3((float)Math.Cos(a) * round + random.Range(-0.28f, 0.28f), y + random.Range(-0.28f, 0.28f), (float)Math.Sin(a) * round + random.Range(-0.28f, 0.28f)).Normalized;
                off[i] = random.Range(0.70f, 1);
            }

            var half = new V3(Math.Abs(ahead0) * deep + Math.Abs(ahead1) * wide, high, Math.Abs(ahead1) * deep + Math.Abs(ahead0) * wide);
            var at = Place(ahead, right, up);
            stones.Add(new Stone { At = at, Half = half, Faces = faces, Off = off });
            Holds(at, Math.Max(wide, deep) + 0.5f, high + 0.5f, high + 0.5f);
            Outcrop = Math.Max(Outcrop, Off(at, 0, 0) + Math.Max(wide, deep));

            return this;
        }

        public Cave Light(float ahead, float right, float up, float reach, float strength, Tint hue)
        {
            Lamps.Add(new Lamp { At = Place(ahead, right, up), Reach = reach, Strength = strength, Hue = hue });

            return this;
        }

        // ------------------------------------------------------------------ How far to the rock

        /// <summary>The shapes that reach a part of the cave: the others need not be asked.</summary>
        sealed class Part
        {
            public readonly List<Bore> Bores = new List<Bore>();
            public readonly List<Hall> Halls = new List<Hall>();
            public readonly List<Column> Columns = new List<Column>();
            public readonly List<Stone> Stones = new List<Stone>();
        }

        Part all;

        Part All => all ?? (all = Of(new V3(0, 0, 0), 1e9f));

        Part Of(V3 middle, float reach)
        {
            var part = new Part();

            foreach (var bore in bores)
            {
                if (To(bore, middle, out _, out _) < reach)
                {
                    part.Bores.Add(bore);
                }
            }

            foreach (var hall in halls)
            {
                if (To(hall, middle, out _, out _) < reach)
                {
                    part.Halls.Add(hall);
                }
            }

            foreach (var column in columns)
            {
                if (Off(new V3(column.X, 0, column.Z), middle.X, middle.Z) < reach + column.Thick * 3)
                {
                    part.Columns.Add(column);
                }
            }

            foreach (var stone in stones)
            {
                if ((stone.At - middle).Length < reach + Math.Max(stone.Half.X, Math.Max(stone.Half.Y, stone.Half.Z)) * 1.3f)
                {
                    part.Stones.Add(stone);
                }
            }

            return part;
        }

        /// <summary>The hollow's round roof and walls over a level floor: 1 on its skin.</summary>
        static float Skin(float across, float over, out bool floor)
        {
            if (over >= 0)
            {
                floor = false;

                return (float)Math.Sqrt(across * across + over * over);
            }

            float a = across * across, b = over * over;
            a *= a;
            b *= b;
            floor = b > a;

            return (float)Math.Sqrt(Math.Sqrt(a + b));
        }

        static float To(in Bore bore, V3 p, out bool floor, out float size)
        {
            float dx = bore.B.X - bore.A.X, dz = bore.B.Z - bore.A.Z;
            var t = Noise.Clamp01(((p.X - bore.A.X) * dx + (p.Z - bore.A.Z) * dz) / Math.Max(1e-3f, dx * dx + dz * dz));
            float x = p.X - bore.A.X - dx * t, z = p.Z - bore.A.Z - dz * t, over = p.Y - Noise.Lerp(bore.A.Y, bore.B.Y, t);
            float wide = Noise.Lerp(bore.WideA, bore.WideB, t), high = over >= 0 ? Noise.Lerp(bore.UpA, bore.UpB, t) : Noise.Lerp(bore.DownA, bore.DownB, t);
            size = Math.Min(wide, high);

            return (Skin((float)Math.Sqrt(x * x + z * z) / wide, over / high, out floor) - 1) * size;
        }

        static float To(in Hall hall, V3 p, out bool floor, out float size)
        {
            float dx = p.X - hall.At.X, dz = p.Z - hall.At.Z, over = p.Y - hall.At.Y;
            float along = (dx * hall.Sin + dz * hall.Cos) / hall.Long, across = (dx * hall.Cos - dz * hall.Sin) / hall.Wide;
            var high = over >= 0 ? hall.Up : hall.Down;
            size = Math.Min(Math.Min(hall.Wide, hall.Long), high);

            return (Skin((float)Math.Sqrt(along * along + across * across), over / high, out floor) - 1) * size;
        }

        /// <summary>Metres from a place to the rock: less than nothing within the hollow, more than nothing in the stone.</summary>
        public float Air(V3 p) => Air(p, All, true);

        float Air(V3 p, Part part, bool rough)
        {
            var best = 60f;
            var level = false;
            var size = 1f;

            foreach (var bore in part.Bores)
            {
                var far = To(bore, p, out var floor, out var wide);

                if (far < best)
                {
                    level = floor;
                    size = wide;
                }

                best = Noise.SmoothMin(best, far, 0.8f);
            }

            foreach (var hall in part.Halls)
            {
                var far = To(hall, p, out var floor, out var wide);

                if (far < best)
                {
                    level = floor;
                    size = wide;
                }

                best = Noise.SmoothMin(best, far, 0.5f);
            }

            foreach (var column in part.Columns)
            {
                float x = p.X - column.X, z = p.Z - column.Z, off = (float)Math.Sqrt(x * x + z * z);

                if (off > column.Thick * 3 + 3)
                {
                    continue;
                }

                // It spreads at its foot and under the roof; its waist sways.
                float up = Math.Max(0, p.Y - column.Floor), down = Math.Max(0, column.Roof - p.Y), tall = Math.Max(1, column.Roof - column.Floor);
                float wide;

                if (column.Tooth == 0)
                {
                    wide = column.Thick * (0.72f + 0.9f * (float)Math.Exp(-up / 1.1f) + 1.2f * (float)Math.Exp(-down / 1.5f) + 0.16f * (float)Math.Sin(p.Y * 1.3f + column.X));
                }
                else
                {
                    var along = (column.Tooth == 1 ? up : down) / (tall * 0.46f);
                    wide = along >= 1 ? off - 2 : column.Thick * 1.5f * (1 - along) * (1 - along * 0.35f);
                }

                var stone = wide - off;

                if (stone > best)
                {
                    level = false;
                    size = Math.Min(size, column.Thick * 1.4f);
                }

                best = Noise.SmoothMax(best, stone, 0.35f);
            }

            if (!rough || best > 1.5f || best < -1.5f)
            {
                return best;
            }

            var much = Math.Min(0.72f, size * 0.24f);

            if (level)
            {
                return best + 0.10f * Grain.Fbm(p.X * 0.6f, p.Y * 0.6f, p.Z * 0.6f, 2, seed);
            }

            // Broad swellings, and the sharp edges the water left between them.
            var broad = Grain.Fbm(p.X * 0.27f, p.Y * 0.34f, p.Z * 0.27f, 2, seed);
            var sharp = 1 - 2 * Math.Abs(Grain.At(p.X * 0.85f, p.Y * 1.15f, p.Z * 0.85f, seed + 5));

            return best + much * (1.15f * broad + 0.42f * (sharp - 0.45f));
        }

        /// <summary>Metres to the outcrop's own stones, less than nothing within them.</summary>
        float Stones(V3 p, Part part)
        {
            var best = 60f;

            foreach (var stone in part.Stones)
            {
                V3 d = p - stone.At, q = new V3(d.X / stone.Half.X, d.Y / stone.Half.Y, d.Z / stone.Half.Z);
                var far = -9f;

                for (var i = 0; i < stone.Faces.Length; i++)
                {
                    far = Math.Max(far, V3.Dot(stone.Faces[i], q) - stone.Off[i]);
                }

                best = Noise.SmoothMin(best, far * Math.Min(stone.Half.X, Math.Min(stone.Half.Y, stone.Half.Z)), 0.12f);
            }

            return best > 1.2f || best < -1.2f ? best : best + 0.30f * Grain.Fbm(p.X * 0.7f, p.Y * 1.1f, p.Z * 0.7f, 3, seed + 9);
        }

        /// <summary>How deep in the rock a place lies (in the open less than nothing): the land's, the outcrop's, with the hollow taken out.</summary>
        float Solid(V3 p, Part part, float land, float flat)
        {
            // So far under it as one looks at it, not straight down: on a wall the terrain's own squares stray farther from the true face.
            var rock = Math.Max((land - p.Y) * flat - Sunk - 0.22f * (1 - flat), -Stones(p, part));

            return rock < -1.5f ? rock : Math.Min(rock, Air(p, part, true));
        }

        /// <summary>Whether a place is free: neither the land nor the outcrop nor a wall.</summary>
        public bool Free(V3 p, float land) => Solid(p, All, land, 1) <= 0;

        /// <summary>Whether nothing can grow at a place of the land: the mouth is there, or a stone of the outcrop.</summary>
        public bool Bare(float x, float z)
        {
            (x, z) = (x - Sill.X, z - Sill.Z);

            if (x * x + z * z > Outcrop * Outcrop)
            {
                return false;
            }

            var p = new V3(x, ground(Sill.X + x, Sill.Z + z) - Sill.Y + 0.05f, z);

            return Air(p, All, false) < 0.3f || Stones(p, All) < 0.12f;
        }

        /// <summary>The land by the mouth is drawn so far under the terrain's own face: seen only where that is cut away.</summary>
        const float Sunk = 0.20f;

        /// <summary>Whether a place is in the hollow (within a hand of its walls too) and not out of doors.</summary>
        public bool Within(V3 p, float hand = 0.5f) => p.X > Low.X && p.X < High.X && p.Y > Low.Y - 1 && p.Y < High.Y && p.Z > Low.Z && p.Z < High.Z && Air(p) < hand;

        // ------------------------------------------------------------------ The walls' net

        public sealed class Net
        {
            public readonly List<float> Places = new List<float>(), Normals = new List<float>();
            /// <summary>How wet, how much of the open is round it (0 in a crack), how level and trodden.</summary>
            public readonly List<byte> Kinds = new List<byte>();
            public readonly List<int> Faces = new List<int>();
            public int Count => Places.Count / 3;
        }

        /// <summary>The height of the land over the middle of the map's squares near the mouth.</summary>
        sealed class Lay
        {
            public readonly Dictionary<long, (float land, float flat)> Known = new Dictionary<long, (float, float)>();
        }

        (float land, float flat) Land(Lay lay, float x, float z)
        {
            if (x * x + z * z > (Outcrop + 5) * (Outcrop + 5))
            {
                return (1e3f, 1);
            }

            var key = ((long)Math.Round(x / Cell) << 32) ^ (uint)(int)Math.Round(z / Cell);

            if (!lay.Known.TryGetValue(key, out var found))
            {
                float at = ground(Sill.X + x, Sill.Z + z) - Sill.Y, e = ground(Sill.X + x + 0.5f, Sill.Z + z) - Sill.Y - at, n = ground(Sill.X + x, Sill.Z + z + 0.5f) - Sill.Y - at;
                lay.Known[key] = found = (at, 1 / (float)Math.Sqrt(1 + 4 * (e * e + n * n)));
            }

            return found;
        }

        /// <summary>The net of the walls, in pieces of 24 m so that what is not before the eyes need not be drawn (surface nets).</summary>
        public Dictionary<(int x, int y, int z), Net> Carve()
        {
            var nets = new Dictionary<(int, int, int), Net>();
            const float side = Block * Cell;
            int x0 = (int)Math.Floor(Low.X / side), x1 = (int)Math.Ceiling(High.X / side), y0 = (int)Math.Floor(Low.Y / side), y1 = (int)Math.Ceiling(High.Y / side), z0 = (int)Math.Floor(Low.Z / side), z1 = (int)Math.Ceiling(High.Z / side);
            var lay = new Lay();
            const int wide = Block + 2;
            var field = new float[wide * wide * wide];
            var corner = new int[(Block + 1) * (Block + 1) * (Block + 1)];
            var half = side * 0.866f;

            for (var bx = x0; bx < x1; bx++)
            {
                for (var bz = z0; bz < z1; bz++)
                {
                    for (var by = y0; by < y1; by++)
                    {
                        var middle = new V3((bx + 0.5f) * side, (by + 0.5f) * side, (bz + 0.5f) * side);
                        var part = Of(middle, half + 3);

                        if (part.Bores.Count + part.Halls.Count + part.Stones.Count == 0)
                        {
                            continue;
                        }

                        // Wholly in the hollow or wholly in the rock.
                        if (part.Columns.Count + part.Stones.Count == 0 && Math.Abs(Air(middle, part, false)) > half + 1.6f && middle.X * middle.X + middle.Z * middle.Z > 900)
                        {
                            continue;
                        }

                        bool some = false, none = false;

                        for (var k = 0; k < wide; k++)
                        {
                            for (var i = 0; i < wide; i++)
                            {
                                float x = bx * side + (i - 1) * Cell, z = bz * side + (k - 1) * Cell;
                                var (land, flat) = Land(lay, x, z);

                                for (var j = 0; j < wide; j++)
                                {
                                    var v = Solid(new V3(x, by * side + (j - 1) * Cell, z), part, land, flat);
                                    field[(k * wide + j) * wide + i] = v;
                                    some |= v > 0;
                                    none |= v <= 0;
                                }
                            }
                        }

                        if (!some || !none)
                        {
                            continue;
                        }

                        var key = (bx >> 2, by >> 2, bz >> 2);

                        if (!nets.TryGetValue(key, out var net))
                        {
                            nets[key] = net = new Net();
                        }

                        Weave(net, field, corner, part, lay, new V3(bx * side, by * side, bz * side));
                    }
                }
            }

            foreach (var step in steps)
            {
                var key = ((int)Math.Floor(step.at.X / side) >> 2, (int)Math.Floor(step.at.Y / side) >> 2, (int)Math.Floor(step.at.Z / side) >> 2);

                if (!nets.TryGetValue(key, out var net))
                {
                    nets[key] = net = new Net();
                }

                Step(net, step.at, step.half, step.way);
            }

            return nets;
        }

        void Weave(Net net, float[] field, int[] corner, Part part, Lay lay, V3 from)
        {
            const int wide = Block + 2, cells = Block + 1;
            var eight = new float[8];

            for (var k = 0; k < cells; k++)
            {
                for (var j = 0; j < cells; j++)
                {
                    for (var i = 0; i < cells; i++)
                    {
                        var at = (k * wide + j) * wide + i;
                        var inside = 0;

                        for (var c = 0; c < 8; c++)
                        {
                            eight[c] = field[at + (c & 1) + ((c >> 1) & 1) * wide + (c >> 2) * wide * wide];
                            inside += eight[c] > 0 ? 1 : 0;
                        }

                        var index = (k * cells + j) * cells + i;
                        corner[index] = -1;

                        if (inside == 0 || inside == 8)
                        {
                            continue;
                        }

                        float sx = 0, sy = 0, sz = 0;
                        var many = 0;

                        for (var a = 0; a < 8; a++)
                        {
                            for (var bit = 1; bit < 8; bit <<= 1)
                            {
                                if ((a & bit) != 0 || eight[a] > 0 == eight[a | bit] > 0)
                                {
                                    continue;
                                }

                                var t = eight[a] / (eight[a] - eight[a | bit]);
                                sx += (a & 1) + (bit == 1 ? t : 0);
                                sy += ((a >> 1) & 1) + (bit == 2 ? t : 0);
                                sz += (a >> 2) + (bit == 4 ? t : 0);
                                many++;
                            }
                        }

                        float x = sx / many, y = sy / many, z = sz / many;
                        // The slope of the field within the cell: the same from whichever block it is asked.
                        float Edge(int a, int b, float u, float v, int p, int q) => Noise.Lerp(Noise.Lerp(eight[b] - eight[a], eight[b | p] - eight[a | p], u), Noise.Lerp(eight[b | q] - eight[a | q], eight[b | p | q] - eight[a | p | q], u), v);
                        var n = new V3(-Edge(0, 1, y, z, 2, 4), -Edge(0, 2, x, z, 1, 4), -Edge(0, 4, x, y, 1, 2)).Normalized;
                        var place = from + new V3((i - 1 + x) * Cell, (j - 1 + y) * Cell, (k - 1 + z) * Cell);
                        corner[index] = net.Count;
                        net.Places.Add(place.X);
                        net.Places.Add(place.Y);
                        net.Places.Add(place.Z);
                        net.Normals.Add(n.X);
                        net.Normals.Add(n.Y);
                        net.Normals.Add(n.Z);
                        Kind(net, place, n, part);
                    }
                }
            }

            for (var k = 1; k < cells; k++)
            {
                for (var j = 1; j < cells; j++)
                {
                    for (var i = 1; i < cells; i++)
                    {
                        var at = (k * wide + j) * wide + i;
                        var here = field[at] > 0;
                        int c = (k * cells + j) * cells + i, dx = 1, dy = cells, dz = cells * cells;

                        if (here != field[at + 1] > 0)
                        {
                            Face(net, corner[c - dy - dz], corner[c - dz], corner[c], corner[c - dy], here, lay);
                        }

                        if (here != field[at + wide] > 0)
                        {
                            Face(net, corner[c - dx - dz], corner[c - dx], corner[c], corner[c - dz], here, lay);
                        }

                        if (here != field[at + wide * wide] > 0)
                        {
                            Face(net, corner[c - dx - dy], corner[c - dy], corner[c], corner[c - dx], here, lay);
                        }
                    }
                }
            }
        }

        void Face(Net net, int a, int b, int c, int d, bool turned, Lay lay)
        {
            if (a < 0 || b < 0 || c < 0 || d < 0)
            {
                return;
            }

            // The land's own sheet under the terrain is kept only close to the outcrop, farther off nobody sees it; and over the land there is
            // nothing but the outcrop: beyond its circle all is reckoned as rock, and the edge of that would stand there like a wall.
            float x = net.Places[a * 3], y = net.Places[a * 3 + 1], z = net.Places[a * 3 + 2];

            if (x * x + z * z < (Outcrop + 8) * (Outcrop + 8))
            {
                var p = new V3(x, y, z);

                if (Stones(p, All) > 1.3f && Air(p, All, false) > 2.2f)
                {
                    // On a wall it lies so far under the face as one looks at it: reckoned straight down, its edge stayed there and pierced the rock in black teeth.
                    float at = ground(Sill.X + x, Sill.Z + z) - Sill.Y, e = ground(Sill.X + x + 0.5f, Sill.Z + z) - Sill.Y - at, n = ground(Sill.X + x, Sill.Z + z + 0.5f) - Sill.Y - at;
                    var flat = 1 / (float)Math.Sqrt(1 + 4 * (e * e + n * n));

                    if ((at - y) * flat < Sunk + 0.22f * (1 - flat) + 0.35f)
                    {
                        return;
                    }
                }
            }

            if (turned)
            {
                net.Faces.AddRange(new[] { a, b, c, a, c, d });
            }
            else
            {
                net.Faces.AddRange(new[] { a, c, b, a, d, c });
            }
        }

        /// <summary>What a place of the wall is: wet by the water, hidden in a crack, a floor that is walked on.</summary>
        void Kind(Net net, V3 at, V3 n, Part part)
        {
            var wet = 0f;

            foreach (var basin in Basins)
            {
                var far = Off(basin.At, at.X, at.Z) / Math.Max(basin.Wide, basin.Long);
                wet = Math.Max(wet, Noise.Smooth(1.5f, 0.9f, far) * Noise.Smooth(1.2f, 0.1f, at.Y - basin.At.Y));
            }

            // Under the roof it drips here and there.
            wet = Math.Max(wet, 0.75f * Noise.Smooth(0.12f, 0.42f, Grain.At(at.X * 0.16f, at.Y * 0.07f, at.Z * 0.16f, seed + 21)) * (at.Y < 0 ? 1 : 0));
            float near = -Air(at + n * 0.9f, part, false), far2 = -Air(at + n * 2.2f, part, false);
            var open = at.Y > 1 ? 1 : Noise.Clamp01(0.30f + 0.32f * near / 0.9f + 0.42f * far2 / 2.2f);
            net.Kinds.Add((byte)(255 * Noise.Clamp01(wet)));
            net.Kinds.Add((byte)(255 * open));
            net.Kinds.Add((byte)(255 * Noise.Smooth(0.72f, 0.95f, n.Y)));
            // Out of doors: a step away from its face there is no hollow. (And no farther in than the outcrop reaches: a thin ledge deep within has rock a step
            // away as well, and shone there like a smear of daylight.)
            net.Kinds.Add((byte)(255 * (at.Y < -2.5f || Off(at, 0, 0) > Outcrop ? 0 : Noise.Smooth(-0.25f, 0.75f, Air(at + n * 0.7f, part, false)))));
        }

        void Step(Net net, V3 top, float half, V3 way)
        {
            var side = new V3(way.Z, 0, -way.X);
            const float deep = 0.27f, low = 0.75f;

            void Flat(V3 a, V3 b, V3 c, V3 d, V3 n)
            {
                var first = net.Count;

                foreach (var p in new[] { a, b, c, d })
                {
                    net.Places.Add(p.X);
                    net.Places.Add(p.Y);
                    net.Places.Add(p.Z);
                    net.Normals.Add(n.X);
                    net.Normals.Add(n.Y);
                    net.Normals.Add(n.Z);
                    net.Kinds.Add(40);
                    net.Kinds.Add((byte)(p.Y < top.Y - 0.1f ? 70 : 205));
                    net.Kinds.Add((byte)(n.Y > 0.5f ? 200 : 0));
                    net.Kinds.Add(0);
                }

                net.Faces.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }

            V3 P(float ahead, float right, float up) => top + way * ahead + side * right + V3.Up * up;
            Flat(P(-deep, -half, 0), P(deep, -half, 0), P(deep, half, 0), P(-deep, half, 0), V3.Up);
            Flat(P(deep, -half, 0), P(deep, -half, -low), P(deep, half, -low), P(deep, half, 0), way);
            Flat(P(-deep, half, 0), P(deep, half, 0), P(deep, half, -low), P(-deep, half, -low), side);
            Flat(P(deep, -half, 0), P(-deep, -half, 0), P(-deep, -half, -low), P(deep, -half, -low), side * -1);
        }

        // ------------------------------------------------------------------ The holes in the land

        /// <summary>Whether the terrain's face between two heights over a place lies in the hollow: there it must be cut away.</summary>
        public bool Opens(float x, float z, float step)
        {
            x -= Sill.X;
            z -= Sill.Z;

            if (x * x + z * z > Outcrop * Outcrop)
            {
                return false;
            }

            // The square's face from corner to corner: on a wall one of them spans many metres.
            for (var i = 0; i <= 3; i++)
            {
                for (var k = 0; k <= 3; k++)
                {
                    float a = x + (i / 3f - 0.5f) * step, b = z + (k / 3f - 0.5f) * step;

                    if (Air(new V3(a, ground(Sill.X + a, Sill.Z + b) - Sill.Y, b), All, false) < 0.12f)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ Light

        /// <summary>How light it is in every part of the cave: the glow's colour, and how much of the day comes in.</summary>
        public sealed class Light3
        {
            public V3 From;
            public float Step;
            public int X, Y, Z;
            /// <summary>Four bytes to a place, the root of a quarter of the light; the day's share last.</summary>
            public byte[] Dots;
        }

        public Light3 Shine()
        {
            var step = (High.X - Low.X) * (High.Z - Low.Z) > 6000 ? 1.5f : 1;
            var light = new Light3 { From = Low - new V3(1, 1, 1), Step = step };
            (light.X, light.Y, light.Z) = ((int)((High.X - Low.X + 2) / step) + 1, (int)((High.Y - Low.Y + 2) / step) + 1, (int)((High.Z - Low.Z + 2) / step) + 1);
            int nx = light.X, ny = light.Y, nz = light.Z, many = nx * ny * nz;
            // 0: rock; 1: the hollow; 2: out of doors.
            var open = new byte[many];
            var lay = new Lay();
            V3 Where(int i, int j, int k) => light.From + new V3(i * step, j * step, k * step);

            for (var k = 0; k < nz; k++)
            {
                for (var i = 0; i < nx; i++)
                {
                    var column = Where(i, 0, k);
                    var land = Land(lay, column.X, column.Z).land;

                    for (var j = 0; j < ny; j++)
                    {
                        var p = new V3(column.X, light.From.Y + j * step, column.Z);
                        open[(k * ny + j) * nx + i] = (byte)(p.Y > land && Stones(p, All) > 0.1f ? 2 : Air(p, All, false) < step * 0.25f ? 1 : 0);
                    }
                }
            }

            var glow = new float[many * 3];

            foreach (var lamp in Lamps)
            {
                int reach = (int)(lamp.Reach / step) + 1, ci = (int)Math.Round((lamp.At.X - light.From.X) / step), cj = (int)Math.Round((lamp.At.Y - light.From.Y) / step), ck = (int)Math.Round((lamp.At.Z - light.From.Z) / step);

                for (var k = Math.Max(0, ck - reach); k <= Math.Min(nz - 1, ck + reach); k++)
                {
                    for (var j = Math.Max(0, cj - reach); j <= Math.Min(ny - 1, cj + reach); j++)
                    {
                        for (var i = Math.Max(0, ci - reach); i <= Math.Min(nx - 1, ci + reach); i++)
                        {
                            var n = (k * ny + j) * nx + i;

                            if (open[n] == 0)
                            {
                                continue;
                            }

                            var d = lamp.At - Where(i, j, k);
                            var far = d.Length;

                            if (far >= lamp.Reach)
                            {
                                continue;
                            }

                            // What stands between takes the light away, softly.
                            var clear = 1f;
                            var marks = (int)(far / (step * 0.8f));

                            for (var m = 1; m < marks && clear > 0.05f; m++)
                            {
                                var t = m / (float)marks;
                                int a = (int)Math.Round(i + (ci - i) * t), b = (int)Math.Round(j + (cj - j) * t), c = (int)Math.Round(k + (ck - k) * t);

                                if (a >= 0 && b >= 0 && c >= 0 && a < nx && b < ny && c < nz && open[(c * ny + b) * nx + a] == 0)
                                {
                                    clear *= 0.45f;
                                }
                            }

                            var share = far / lamp.Reach;
                            var much = lamp.Strength * clear * (1 - share * share) * (1 - share * share) / (1 + far * far * 0.05f);
                            glow[n * 3] += much * lamp.Hue.R;
                            glow[n * 3 + 1] += much * lamp.Hue.G;
                            glow[n * 3 + 2] += much * lamp.Hue.B;
                        }
                    }
                }
            }

            var day = Days(open, nx, ny, nz, step);
            Spread(open, glow, 3, nx, ny, nz, 4, 0.5f);
            Spread(open, day, 1, nx, ny, nz, 2, 0.35f);
            light.Dots = new byte[many * 4];

            for (var n = 0; n < many; n++)
            {
                for (var c = 0; c < 3; c++)
                {
                    light.Dots[n * 4 + c] = (byte)(255 * Math.Sqrt(Noise.Clamp01(glow[n * 3 + c] * 0.25f)));
                }

                light.Dots[n * 4 + 3] = (byte)(255 * Noise.Clamp01(day[n]));
            }

            return light;
        }

        /// <summary>The day comes in by the mouth and round the corners, weaker with every metre.</summary>
        static float[] Days(byte[] open, int nx, int ny, int nz, float step)
        {
            var day = new float[open.Length];
            var line = new Queue<int>();

            for (var n = 0; n < open.Length; n++)
            {
                if (open[n] == 2)
                {
                    day[n] = 1;
                    line.Enqueue(n);
                }
            }

            var keeps = (float)Math.Exp(-step / 5.2);

            while (line.Count > 0)
            {
                var n = line.Dequeue();
                int i = n % nx, j = n / nx % ny, k = n / (nx * ny);

                for (var s = 0; s < 6; s++)
                {
                    int a = i + (s == 0 ? 1 : s == 1 ? -1 : 0), b = j + (s == 2 ? 1 : s == 3 ? -1 : 0), c = k + (s == 4 ? 1 : s == 5 ? -1 : 0);

                    if (a < 0 || b < 0 || c < 0 || a >= nx || b >= ny || c >= nz)
                    {
                        continue;
                    }

                    var to = (c * ny + b) * nx + a;
                    var left = day[n] * keeps;

                    if (open[to] == 1 && left > day[to] + 1e-3f && left > 0.004f)
                    {
                        day[to] = left;
                        line.Enqueue(to);
                    }
                }
            }

            return day;
        }

        /// <summary>The walls give back some of what falls on them; and into the rock's own places it goes on a step, so that a wall is as light as the air before it.</summary>
        static void Spread(byte[] open, float[] of, int wide, int nx, int ny, int nz, int times, float share)
        {
            var next = new float[of.Length];
            int[] to = { 1, -1, nx, -nx, nx * ny, -nx * ny };

            for (var turn = 0; turn < times + 2; turn++)
            {
                var walls = turn >= times;
                Array.Copy(of, next, of.Length);

                for (var k = 1; k < nz - 1; k++)
                {
                    for (var j = 1; j < ny - 1; j++)
                    {
                        for (var i = 1; i < nx - 1; i++)
                        {
                            var n = (k * ny + j) * nx + i;

                            if (walls ? open[n] != 0 : open[n] != 1)
                            {
                                continue;
                            }

                            for (var c = 0; c < wide; c++)
                            {
                                float sum = 0, many = 0;

                                for (var s = 0; s < 6; s++)
                                {
                                    var m = n + to[s];
                                    var counts = open[m] != 0 || walls && turn > times && of[m * wide + c] > 0;
                                    sum += counts ? of[m * wide + c] : 0;
                                    many += counts ? 1 : 0;
                                }

                                if (many > 0)
                                {
                                    next[n * wide + c] = walls ? Math.Max(of[n * wide + c], sum / many) : Noise.Lerp(of[n * wide + c], sum / many, share);
                                }
                            }
                        }
                    }
                }

                Array.Copy(next, of, of.Length);
            }
        }

        // ------------------------------------------------------------------ What grows in it

        /// <summary>Goes from a place in the hollow up or down to the rock; false where there is none within reach.</summary>
        bool Reach(V3 from, float way, out V3 at, out V3 normal)
        {
            at = from;
            normal = V3.Up;

            if (Air(from) > -0.2f)
            {
                return false;
            }

            for (var i = 0; i < 160; i++)
            {
                at.Y += way * 0.2f;

                if (Air(at) >= 0)
                {
                    for (var b = 0.1f; b > 0.01f; b *= 0.5f)
                    {
                        at.Y -= way * (Air(at) >= 0 ? b : -b);
                    }

                    const float e = 0.25f;
                    var here = Air(at);
                    normal = new V3(here - Air(at + new V3(e, 0, 0)), here - Air(at + new V3(0, e, 0)), here - Air(at + new V3(0, 0, e))).Normalized;

                    return true;
                }
            }

            return false;
        }

        /// <summary>Growths over a hall: orchids thickest by the water, crystals in clusters along the walls, icicles of stone under the roof.</summary>
        public Cave Grow(int hall, int orchids, int crystals, int icicles, int mushrooms)
        {
            var room = halls[hall];
            var random = new Rng(seed * 57 + hall * 7 + 3);

            V3 Spot(float from, float to)
            {
                float a = random.Range(0, 6.2832f), r = (float)Math.Sqrt(random.Range(from * from, to * to));
                float across = (float)Math.Sin(a) * r * room.Wide, along = (float)Math.Cos(a) * r * room.Long;

                return new V3(room.At.X + along * room.Sin + across * room.Cos, room.At.Y, room.At.Z + along * room.Cos - across * room.Sin);
            }

            bool Wet(V3 at, float by)
            {
                foreach (var basin in Basins)
                {
                    if (Off(basin.At, at.X, at.Z) < Math.Max(basin.Wide, basin.Long) * by)
                    {
                        return true;
                    }
                }

                return false;
            }

            for (var i = 0; i < orchids * 3 && orchids > 0; i++)
            {
                var spot = Spot(0.05f, 0.95f);

                if (Wet(spot, 0.98f) || !Wet(spot, random.Range(1.1f, 2.6f)) || !Reach(spot, -1, out var at, out var up) || up.Y < 0.8f)
                {
                    continue;
                }

                Growths.Add(new Growth { Kind = Growth.What.Orchid, At = at, Up = up, Size = random.Range(0.8f, 1.35f), Turn = random.Range(0, 360) });
                orchids--;

                if (orchids % 14 == 0)
                {
                    Lamps.Add(new Lamp { At = at + V3.Up * 0.7f, Reach = 6.5f, Strength = 0.55f, Hue = Mix(Glow, new Tint(0.72f, 0.66f, 1), 0.45f) });
                }
            }

            for (var i = 0; i < crystals * 4 && crystals > 0; i++)
            {
                var spot = Spot(0.72f, 0.99f);

                if (Wet(spot, 1.1f) || !Reach(new V3(spot.X, room.At.Y - room.Down + 1.1f, spot.Z), -1, out var at, out var up) || up.Y < 0.55f)
                {
                    continue;
                }

                crystals--;
                Lamps.Add(new Lamp { At = at + V3.Up * 0.8f, Reach = random.Range(7, 10.5f), Strength = random.Range(0.8f, 1.25f), Hue = Glow });

                for (var n = random.Range(4, 9); n > 0; n--)
                {
                    float a = random.Range(0, 6.2832f), r = random.Range(0.05f, 0.75f);
                    var lean = new V3((float)Math.Cos(a) * r, 0, (float)Math.Sin(a) * r);
                    Growths.Add(new Growth { Kind = Growth.What.Crystal, At = at + lean - V3.Up * 0.12f, Up = (up + lean * 0.9f).Normalized, Size = random.Range(0.35f, 1.25f) * (1 - 0.5f * r), Turn = random.Range(0, 360) });
                }
            }

            for (var i = 0; i < icicles * 2 && icicles > 0; i++)
            {
                if (Reach(Spot(0, 0.93f), 1, out var at, out var down) && down.Y < -0.5f)
                {
                    Growths.Add(new Growth { Kind = Growth.What.Icicle, At = at + V3.Up * 0.15f, Up = new V3(0, -1, 0), Size = random.Range(0.35f, 1) * random.Range(0.6f, 2.1f), Turn = random.Range(0, 360) });
                    icicles--;
                }
            }

            for (var i = 0; i < mushrooms * 3 && mushrooms > 0; i++)
            {
                if (Reach(Spot(0.3f, 0.97f), -1, out var at, out var up) && up.Y > 0.7f && !Wet(at, 1.05f))
                {
                    mushrooms--;
                    Lamps.Add(new Lamp { At = at + V3.Up * 0.5f, Reach = 5.5f, Strength = 0.6f, Hue = Glow });

                    for (var n = random.Range(3, 8); n > 0; n--)
                    {
                        var beside = new V3(at.X + random.Range(-0.6f, 0.6f), at.Y + 0.8f, at.Z + random.Range(-0.6f, 0.6f));

                        if (Reach(beside, -1, out var foot, out var lies))
                        {
                            Growths.Add(new Growth { Kind = Growth.What.Mushroom, At = foot, Up = lies, Size = random.Range(0.6f, 1.6f), Turn = random.Range(0, 360) });
                        }
                    }
                }
            }

            return this;
        }

        /// <summary>A crystal or a few in the wall of a way, every so many metres, so that one sees where one goes.</summary>
        public Cave Glints(float every, float strength)
        {
            var random = new Rng(seed * 77 + 1);
            float gone = every * 0.4f, side = 1;

            foreach (var bore in bores.ToArray())
            {
                V3 way = bore.B - bore.A;
                var flat = new V3(way.X, 0, way.Z);
                var far = flat.Length;
                var across = new V3(flat.Z, 0, -flat.X).Normalized;

                for (; gone < far; gone += every * random.Range(0.8f, 1.2f))
                {
                    var t = gone / far;
                    var at = V3.Lerp(bore.A, bore.B, t) + across * (side * Noise.Lerp(bore.WideA, bore.WideB, t) * 0.72f);
                    side = -side;

                    if (at.X * at.X + at.Z * at.Z < 30 || !Reach(at, -1, out var foot, out var up))
                    {
                        continue;
                    }

                    Lamps.Add(new Lamp { At = foot + V3.Up * 0.6f - across * (side * -0.3f), Reach = 6.5f, Strength = strength, Hue = Glow });

                    for (var n = random.Range(2, 5); n > 0; n--)
                    {
                        var lean = across * (side * random.Range(0.1f, 0.5f)) + flat.Normalized * random.Range(-0.5f, 0.5f);
                        Growths.Add(new Growth { Kind = Growth.What.Crystal, At = foot + flat.Normalized * random.Range(-0.35f, 0.35f) - V3.Up * 0.08f, Up = (up + lean).Normalized, Size = random.Range(0.22f, 0.6f), Turn = random.Range(0, 360) });
                    }
                }

                gone -= far;
            }

            return this;
        }

        static Tint Mix(Tint a, Tint b, float t) => new Tint(Noise.Lerp(a.R, b.R, t), Noise.Lerp(a.G, b.G, t), Noise.Lerp(a.B, b.B, t));
    }

    /// <summary>Noise in space: even lumps of a metre, −1 to 1.</summary>
    public static class Grain
    {
        static float Corner(int x, int y, int z, int seed)
        {
            unchecked
            {
                var h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + seed * 974634777);
                h = (h ^ (h >> 13)) * 1274126177;

                return ((h ^ (h >> 16)) & 0xffff) / 32767.5f - 1;
            }
        }

        public static float At(float x, float y, float z, int seed)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y), k = (int)Math.Floor(z);
            float u = x - i, v = y - j, w = z - k;
            u = u * u * (3 - 2 * u);
            v = v * v * (3 - 2 * v);
            w = w * w * (3 - 2 * w);
            float Row(int b, int c) => Corner(i, b, c, seed) * (1 - u) + Corner(i + 1, b, c, seed) * u;

            return (Row(j, k) * (1 - v) + Row(j + 1, k) * v) * (1 - w) + (Row(j, k + 1) * (1 - v) + Row(j + 1, k + 1) * v) * w;
        }

        public static float Fbm(float x, float y, float z, int octaves, int seed)
        {
            float sum = 0, much = 0.62f;

            for (var i = 0; i < octaves; i++)
            {
                sum += At(x, y, z, seed + i * 17) * much;
                (x, y, z, much) = (x * 2.07f + 3.1f, y * 2.07f + 7.7f, z * 2.07f + 1.3f, much * 0.5f);
            }

            return sum;
        }
    }

    /// <summary>
    /// The mountain's first caves: under the place of each clan the spring it lives by, with steps going down to it; and one nobody knows of,
    /// behind a crevice in the sheer wall where a brook comes out of the rock: a narrow hall, a long way down, a forest of stone, and at the
    /// very end a spring of its own.
    /// </summary>
    public static class Caves
    {
        static List<Cave> all;
        static readonly object making = new object();

        public static List<Cave> All(Func<float, float, float> ground)
        {
            lock (making)
            {
                return all ?? (all = new List<Cave> { Moon(ground), Lake(ground), Bear(ground), Hidden(ground) });
            }
        }

        /// <summary>Takes out what was planted in the mouths.</summary>
        public static void Clear(Func<float, float, float> ground, float x0, float z0, float side, List<Tuft> tufts)
        {
            foreach (var cave in All(ground))
            {
                var far = cave.Outcrop + 1;

                if (cave.Sill.X > x0 - far && cave.Sill.X < x0 + side + far && cave.Sill.Z > z0 - far && cave.Sill.Z < z0 + side + far)
                {
                    tufts.RemoveAll(t => cave.Bare(t.X, t.Z));
                }
            }
        }

        /// <summary>The outcrop a spring's stairs go down under: two jambs, a lintel, a back, stones that fell off it.</summary>
        static Cave Gate(Cave cave, float wide, float high) => cave
            .Rock(1.6f, -(wide + 1.9f), 1.3f, 2.3f, 3.4f, 3.2f).Rock(1.9f, wide + 2, 1.1f, 2.4f, 3, 3.4f)
            .Rock(2.9f, 0.3f, high + 1.35f, wide + 3.1f, 1.75f, 3).Rock(6.4f, -0.6f, 1.9f, wide + 3.2f, 3.4f, 3.6f)
            .Rock(9.8f, 1, 0.6f, wide + 1.6f, 2.4f, 3).Rock(-0.9f, -(wide + 4.6f), 0.2f, 1.4f, 1.1f, 1.2f)
            .Rock(-1.8f, wide + 4.3f, 0.1f, 1, 0.8f, 1.3f).Rock(4.2f, -(wide + 5.2f), 0.5f, 1.8f, 1.9f, 2);

        /// <summary>Under the place of Gu Yue: a round hall, its spring ringed with moon orchids.</summary>
        static Cave Moon(Func<float, float, float> ground)
        {
            var glow = new Tint(0.50f, 0.72f, 1);
            var cave = Gate(new Cave("moon", "Источник клана Гу Юэ", 217, 1174, -90, glow, 11, ground), 1.9f, 3.5f)
                .Way(true, (-3.5f, 0, -0.1f, 2, 3.9f), (2.4f, 0, 0, 1.9f, 3.7f), (16.5f, -1.5f, -8.2f, 1.6f, 3.3f))
                .Way(true, (16.5f, -1.5f, -8.2f, 1.8f, 3.4f), (20, -5.5f, -8.7f, 2.2f, 3.8f), (24.5f, -17, -15.6f, 1.7f, 3.4f), (27.5f, -24.5f, -17, 2.4f, 4.2f))
                .Room(31, -38, -17, 17, 14.5f, 13, 20).Room(48, -46, -16.4f, 5.5f, 6.5f, 5.6f)
                .Way(false, (42, -43, -17, 1.6f, 3), (47, -45.5f, -16.5f, 1.8f, 3));
            cave.Pool(31.5f, -39, -17, 5.6f, 4.9f, 1.15f, true);

            return cave.Pillars(0, 6, 7, 0.6f, 1.15f).Grow(0, 260, 5, 46, 0).Grow(1, 0, 3, 8, 3).Glints(7, 0.55f);
        }

        /// <summary>Under the place of Bai: a long low hall half filled by a still lake, cold and white.</summary>
        static Cave Lake(Func<float, float, float> ground)
        {
            var glow = new Tint(0.66f, 0.95f, 1);
            var cave = Gate(new Cave("lake", "Источник клана Бай", -2786, 8420, -90, glow, 23, ground), 1.8f, 3.3f)
                .Way(true, (-3.5f, 0, -0.1f, 1.9f, 3.7f), (2.4f, 0, 0, 1.8f, 3.5f), (15, 2.5f, -7.6f, 1.6f, 3.2f), (27, 7.5f, -15.8f, 1.7f, 3.3f), (31, 11, -16.4f, 2.4f, 4))
                .Room(43, 25, -16.4f, 13, 21, 10.5f, 48).Room(25, 30, -15.9f, 6, 5, 5.4f)
                .Way(false, (34.5f, 23, -16.4f, 1.7f, 3.1f), (27, 29, -16, 1.8f, 3));
            cave.Pool(46.5f, 28, -16.4f, 7.6f, 9.4f, 1.5f, true);

            return cave.Pillars(0, 9, 9, 0.45f, 0.9f).Grow(0, 90, 9, 60, 0).Grow(1, 0, 3, 8, 0).Glints(7, 0.6f);
        }

        /// <summary>Under the place of Xiong: short, broad and heavy, the roof held by three great pillars; two small springs like embers.</summary>
        static Cave Bear(Func<float, float, float> ground)
        {
            var glow = new Tint(1, 0.66f, 0.30f);
            var cave = Gate(new Cave("bear", "Источник клана Сюн", 3482, -9256, -90, glow, 37, ground), 2.3f, 3.7f)
                .Way(true, (-3.5f, 0, -0.1f, 2.5f, 4.1f), (2.4f, 0, 0, 2.3f, 3.9f), (17, 1, -9.2f, 2, 3.5f), (21.5f, 2, -9.6f, 2.8f, 4.4f))
                .Room(35, 4, -9.6f, 15, 14, 8.2f).Room(44, -15, -9.3f, 6.5f, 7, 5.2f)
                .Way(false, (40, -7, -9.6f, 2, 3.2f), (43.5f, -12.5f, -9.4f, 2, 3.2f));
            cave.Pool(34, 9.5f, -9.6f, 3.2f, 2.7f, 1, true).Pool(41.5f, -0.5f, -9.6f, 2.2f, 2.5f, 0.9f, true);

            return cave.Pillars(0, 3, 6, 1.5f, 2.1f).Grow(0, 40, 6, 26, 2).Grow(1, 0, 3, 6, 4).Glints(7, 0.6f);
        }

        /// <summary>Nobody's: behind the crevice by the brook.</summary>
        static Cave Hidden(Func<float, float, float> ground)
        {
            var glow = new Tint(0.42f, 1, 0.74f);
            var cave = new Cave("hidden", "Скрытая пещера", 83, 2684, -90, glow, 53, ground)
                .Rock(3.4f, -3.6f, 3.2f, 2.8f, 5.6f, 4.6f).Rock(3.8f, 3.7f, 2.6f, 2.7f, 5, 4.8f).Rock(5.5f, 0.2f, 8.6f, 4.4f, 3.2f, 4.2f).Rock(6.5f, -6.4f, 1.6f, 2.6f, 3.6f, 3).Rock(6.8f, 6.6f, 1.2f, 2.6f, 2.9f, 3)
                .Rock(-0.4f, -5, 0.1f, 1.3f, 1, 1.1f).Rock(-1, 3.9f, 0, 0.8f, 0.7f, 0.9f)
                // The brook has dug a pit at the wall's foot: a slab lies over it for a threshold.
                .Rock(1, 0, -0.85f, 2.6f, 1.25f, 2.6f)
                .Way(false, (-2.5f, 0, 0, 1.2f, 5), (3, 0.2f, 0.1f, 0.95f, 5.2f), (10, -0.6f, 0.1f, 1, 4.6f), (16, 0, 0, 1.9f, 4))
                .Room(21, 0.5f, 0, 5.6f, 6.4f, 5.4f)
                .Way(true, (26, 2, 0, 1.6f, 3), (38, 10, -3.6f, 1.4f, 2.9f), (52, 7, -7, 1.7f, 3.4f), (66, 15, -10.5f, 1.5f, 3), (82, 9, -14, 2, 3.8f), (97, 17, -17.5f, 1.5f, 3), (110, 9, -21, 1.9f, 3.6f), (118, 5, -22, 3, 5))
                .Room(146, 0, -22, 24, 33, 19).Room(199, -33, -24.6f, 7.5f, 8, 7.4f)
                .Way(false, (174, -13, -22, 2.2f, 4.2f), (184, -22, -23.4f, 1.5f, 3), (194, -30, -24.6f, 2, 3.6f));
            cave.Pool(200, -34, -24.6f, 3.6f, 3.4f, 1.1f, true).Pool(140, 12.5f, -22, 6.5f, 8.5f, 1.3f, false);

            return cave.Pillars(1, 30, 26, 0.6f, 1.7f).Pillars(0, 1, 2, 0.4f, 0.6f).Grow(1, 30, 9, 120, 12).Grow(2, 70, 4, 14, 0).Grow(0, 0, 1, 10, 1).Glints(13, 0.5f);
        }
    }
}
