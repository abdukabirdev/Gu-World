using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>
    /// The water that has come where none lay: one sheet of it, on the net the soil has too (24 cm), so that the hollows,
    /// the ditches between them and the river share it. It runs downhill, fills what it comes to, spills over the lowest of
    /// a rim and is held by a bank; the ground drinks it. A river is water whose height never changes: it gives and takes
    /// whatever runs through the gap that was dug in its bank.
    ///
    /// How much runs from node to node is reckoned by its own weight and the ground's hold on it (the shallow water
    /// equations without the part that carries its swing, after Bates and others, 2010): through = what stands over the
    /// higher of two grounds; the push grows by the slope of its face; the drag by its thinness.
    /// </summary>
    public sealed class Flow
    {
        public const int Nodes = Soil.Nodes, Cells = Nodes * Nodes;
        public const float Side = Soil.Side, Step = Soil.Step;
        /// <summary>A moment of the water's own time, seconds: shorter than a wave needs from node to node.</summary>
        public const float Tick = 0.04f;
        /// <summary>Thinner than this it clings to the ground and does not run.</summary>
        public const float Film = 0.002f;
        /// <summary>The most squares it is kept in.</summary>
        public const int Most = 240;
        const float Pull = 9.81f, Rough = 0.055f, Tallest = 0.6f;
        /// <summary>So far from a river's water the ground is full of it up to the river's height, metres: a pit there keeps what has come into it.</summary>
        internal const float Full = 6;

        public sealed class Sheet
        {
            public int X, Z;
            /// <summary>Height of the ground as it is now, and how deep the water stands on it, metres.</summary>
            public readonly float[] Ground = new float[Cells], Deep = new float[Cells];
            /// <summary>The height of a river's or a pool's water where its bed is; NaN elsewhere.</summary>
            public readonly float[] River = new float[Cells];
            /// <summary>How much runs to the next node along x and along z, square metres a second.</summary>
            public readonly float[] East = new float[Cells], North = new float[Cells];
            internal readonly float[] Share = new float[Cells];
            /// <summary>What lies under it, and how much of that it carries: 0 clear, 1 as brown as it gets.</summary>
            public readonly Matter[] Of = new Matter[Cells];
            public readonly float[] Mud = new float[Cells];
            /// <summary>Metres a second the ground drinks; how fast a river near by seeps in (share of the gap a second), and its height.</summary>
            internal readonly float[] Drinks = new float[Cells], Seeps = new float[Cells], Near = new float[Cells];
            /// <summary>How much earth the river near by carries: what stands in a pit at its level is its own water, and never clears.</summary>
            internal readonly float[] Silt = new float[Cells];
            /// <summary>Whether the ground was dug here: the river runs only into what was opened to it, and rain gathers there.</summary>
            public readonly bool[] Open = new bool[Cells];
            internal Sheet Right, Left, Ahead, Behind;
            /// <summary>It is reckoned now; a sheet that came to rest sleeps till something wakes it.</summary>
            public bool Runs;
            internal float Still;
            /// <summary>Grows with every change that is seen; the second only when the ground under it is another.</summary>
            public int Version = 1, Laid = 1;
            /// <summary>Whether any water but the river's stands in it.</summary>
            public bool Any;
            /// <summary>Whether a river's bed lies in it; whether its bank was opened here (or a pit lies lower than its water); whether any of its ground was opened at all.</summary>
            public bool Shore, Banks, Dug;
            /// <summary>Between which of its nodes there is any water: nothing else is reckoned.</summary>
            internal int A0, A1 = Nodes - 1, B0, B1 = Nodes - 1;
            internal bool Seeping;
            /// <summary>The most that runs from node to node in it, square metres a second.</summary>
            public float Fast;
        }

        /// <summary>Water that comes out at a place for a while: a jet, a burst bank.</summary>
        public sealed class Spring
        {
            public V3 At, Way;
            /// <summary>How wide, how much, in how many seconds, how fast it comes out, and how long till it does.</summary>
            public float Radius, Litres, Left, Speed, Wait;
        }

        static readonly float[] drag = Drag();
        readonly Dictionary<long, Sheet> sheets = new Dictionary<long, Sheet>();
        readonly List<Sheet> runs = new List<Sheet>();
        readonly List<(int x, int z)> wanted = new List<(int x, int z)>();
        readonly float origin;
        readonly Func<float, float, float> land, ground;
        readonly Func<float, float, Matter> of;
        readonly Func<float, float, float, float?> stream;
        float left;
        int beat;
        /// <summary>Litres that the ground and the sun have taken so far.</summary>
        public double Lost;

        public readonly List<Spring> Springs = new List<Spring>();
        public IReadOnlyDictionary<long, Sheet> Sheets => sheets;
        public int Running => runs.Count;

        /// <param name="land">The land's height as it was before anyone dug.</param>
        /// <param name="ground">The ground's height as it is now.</param>
        /// <param name="stream">The height of a river's water within reach of a place, or null.</param>
        /// <param name="of">What lies on top at a place now: it drinks the water, and muddies it.</param>
        /// <summary>How muddy a river is of itself at a place, 0–1 (none: every river is clear).</summary>
        public Func<float, float, float> Carries;

        public Flow(float origin, Func<float, float, float> land, Func<float, float, float> ground, Func<float, float, float, float?> stream, Func<float, float, Matter> of)
        {
            (this.origin, this.land, this.ground, this.stream, this.of) = (origin, land, ground, stream, of);
        }

        /// <summary>Metres of water that the ground drinks in an hour (Claude/together/design/soil.md, 2).</summary>
        public static float Drinks(Matter matter)
        {
            switch (matter)
            {
                case Matter.Turf: return 0.08f;
                // What lies on top is thin: under it is the soil.
                case Matter.Litter: return 0.12f;
                case Matter.Soil: return 0.06f;
                case Matter.Clay: return 0.004f;
                case Matter.Sand: return 0.40f;
                case Matter.Pebble: return 0.60f;
                case Matter.Scree: return 0.80f;
                case Matter.Silt: return 0.01f;
                case Matter.Rubble: return 0.05f;
                default: return 0;
            }
        }

        /// <summary>How readily running water takes it along (0–1), and in how many seconds it sinks again.</summary>
        public static (float stirs, float settles) Murk(Matter matter)
        {
            switch (matter)
            {
                case Matter.Turf: return (0.25f, 90);
                case Matter.Litter: return (0.5f, 120);
                case Matter.Soil: return (1, 180);
                case Matter.Clay: return (0.8f, 360);
                case Matter.Silt: return (1, 240);
                case Matter.Peat: return (1, 100000);
                case Matter.Sand: return (0.35f, 20);
                default: return (0.05f, 20);
            }
        }

        /// <summary>What the drag is divided by grows with the 7/3 power of the depth: looked up, not reckoned.</summary>
        static float[] Drag()
        {
            var table = new float[2049];

            for (var i = 0; i < table.Length; i++)
            {
                table[i] = (float)(Pull * Tick * Rough * Rough / Math.Pow(Math.Max(0.6f, i) * Tallest / 2048, 7 / 3.0));
            }

            return table;
        }

        public float CornerOf(int square) => origin + square * Side;
        public int SquareOf(float v) => (int)Math.Floor((v - origin) / Side);
        public Sheet Of(int x, int z) => sheets.TryGetValue(Soil.Key(x, z), out var sheet) ? sheet : null;

        public void Clear()
        {
            sheets.Clear();
            runs.Clear();
            Springs.Clear();
        }

        static int Split(int node, out int at)
        {
            var square = node >= 0 ? node / Nodes : (node + 1) / Nodes - 1;
            at = node - square * Nodes;

            return square;
        }

        Sheet NodeOf(int i, int j, out int k)
        {
            var x = Split(i, out var a);
            var z = Split(j, out var b);
            k = b * Nodes + a;

            return Of(x, z);
        }

        // ------------------------------------------------------------------ What is asked of it

        /// <summary>How deep water that ran here stands at a place, metres (a river's own is not told of here).</summary>
        public float DeepAt(float x, float z)
        {
            if (sheets.Count == 0)
            {
                return 0;
            }

            var sheet = NodeOf((int)Math.Round((x - origin) / Step), (int)Math.Round((z - origin) / Step), out var k);

            return sheet != null && float.IsNaN(sheet.River[k]) ? sheet.Deep[k] : 0;
        }

        /// <summary>The height of its face at a place, or null where the ground is dry.</summary>
        public float? FaceAt(float x, float z, float least = 0.01f)
        {
            if (sheets.Count == 0)
            {
                return null;
            }

            var sheet = NodeOf((int)Math.Round((x - origin) / Step), (int)Math.Round((z - origin) / Step), out var k);

            return sheet != null && sheet.Deep[k] >= least ? sheet.Ground[k] + sheet.Deep[k] : (float?)null;
        }

        /// <summary>The height of its face at a place or a hand's breadth beside it: ice grows a little way into the bank.</summary>
        public float? FaceNear(float x, float z, float least = 0.01f)
        {
            if (sheets.Count == 0)
            {
                return null;
            }

            int i = (int)Math.Round((x - origin) / Step), j = (int)Math.Round((z - origin) / Step);
            var sheet = NodeOf(i, j, out var k);

            if (sheet != null && sheet.Deep[k] >= least)
            {
                return float.IsNaN(sheet.River[k]) ? sheet.Ground[k] + sheet.Deep[k] : sheet.River[k];
            }

            for (var n = 0; n < 4; n++)
            {
                var beside = NodeOf(i + (n == 0 ? 1 : n == 1 ? -1 : 0), j + (n == 2 ? 1 : n == 3 ? -1 : 0), out var m);

                if (beside != null && beside.Deep[m] >= least && (sheet == null || sheet.Ground[k] < beside.Ground[m] + beside.Deep[m] + 0.15f))
                {
                    return beside.Ground[m] + beside.Deep[m];
                }
            }

            return null;
        }

        /// <summary>Whether any water that ran here lies within reach of a place.</summary>
        public bool Near(float x, float z, float radius)
        {
            if (sheets.Count == 0)
            {
                return false;
            }

            for (var sz = SquareOf(z - radius); sz <= SquareOf(z + radius); sz++)
            {
                for (var sx = SquareOf(x - radius); sx <= SquareOf(x + radius); sx++)
                {
                    if (Of(sx, sz)?.Any == true)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Which way and how fast it runs at a place, metres a second.</summary>
        public (float x, float z) SpeedAt(float x, float z)
        {
            var sheet = NodeOf((int)Math.Round((x - origin) / Step), (int)Math.Round((z - origin) / Step), out var k);

            return sheet == null ? (0, 0) : Speed(sheet, k);
        }

        public static (float x, float z) Speed(Sheet sheet, int k)
        {
            var deep = Math.Max(0.012f, sheet.Deep[k]);
            int a = k % Nodes, b = k / Nodes;
            var west = a > 0 ? sheet.East[k - 1] : sheet.Left != null ? sheet.Left.East[k + Nodes - 1] : 0;
            var south = b > 0 ? sheet.North[k - Nodes] : sheet.Behind != null ? sheet.Behind.North[k + Cells - Nodes] : 0;
            float vx = (sheet.East[k] + west) * 0.5f / deep, vz = (sheet.North[k] + south) * 0.5f / deep;
            var fast = (float)Math.Sqrt(vx * vx + vz * vz);

            return fast > 4 ? (vx * 4 / fast, vz * 4 / fast) : (vx, vz);
        }

        /// <summary>How it runs at the next node down the way it goes.</summary>
        public static (float x, float z) SpeedOf(Flow flow, Sheet sheet, int k, float vx, float vz)
        {
            int i = k % Nodes, j = k / Nodes;

            if (Math.Abs(vx) > Math.Abs(vz))
            {
                i += Math.Sign(vx);
            }
            else
            {
                j += Math.Sign(vz);
            }

            if (i >= 0 && i < Nodes && j >= 0 && j < Nodes)
            {
                return Speed(sheet, j * Nodes + i);
            }

            var next = flow.NodeOf(sheet.X * Nodes + i, sheet.Z * Nodes + j, out var m);

            return next != null ? Speed(next, m) : (vx, vz);
        }

        /// <summary>Litres of water that ran here and stands within reach of a place.</summary>
        public float Litres(float x, float z, float radius)
        {
            var sum = 0f;
            Over(x, z, radius, false, (sheet, k, far) => sum += far <= 1 && float.IsNaN(sheet.River[k]) ? sheet.Deep[k] : 0);

            return sum * Step * Step * 1000;
        }

        /// <summary>All of it, litres.</summary>
        public double Whole()
        {
            var sum = 0.0;

            foreach (var sheet in sheets.Values)
            {
                for (var k = 0; k < Cells; k++)
                {
                    sum += float.IsNaN(sheet.River[k]) ? sheet.Deep[k] : 0;
                }
            }

            return sum * Step * Step * 1000;
        }

        // ------------------------------------------------------------------ What is done to it

        /// <summary>Water is poured out: thickest in the middle, and going the way it was sent.</summary>
        public void Pour(V3 at, float radius, float litres, V3 way, float speed)
        {
            radius = Math.Max(radius, Step * 1.2f);
            var whole = 0f;
            Over(at.X, at.Z, radius, true, (sheet, k, far) => whole += far < 1 && float.IsNaN(sheet.River[k]) ? 1 - far * far : 0);

            if (whole <= 0)
            {
                return;
            }

            var each = litres / 1000 / (Step * Step) / whole;
            var level = (float)Math.Sqrt(way.X * way.X + way.Z * way.Z);
            float gx = level > 0.01f ? way.X / level * speed : 0, gz = level > 0.01f ? way.Z / level * speed : 0;
            Over(at.X, at.Z, radius, true, (sheet, k, far) =>
            {
                if (far >= 1 || !float.IsNaN(sheet.River[k]))
                {
                    return;
                }

                var more = each * (1 - far * far);
                sheet.Deep[k] += more;
                sheet.East[k] += more * gx;
                sheet.North[k] += more * gz;
                sheet.Any = true;
                Wake(sheet);
            });
        }

        /// <summary>A share of the water round a place is thrown out or boiled off. Returns how many litres.</summary>
        public float Take(V3 at, float radius, float share)
        {
            var gone = 0f;
            Over(at.X, at.Z, radius, false, (sheet, k, far) =>
            {
                if (far < 1 && float.IsNaN(sheet.River[k]) && sheet.Deep[k] > 0)
                {
                    var off = sheet.Deep[k] * Math.Min(1, share * (1.2f - far));
                    sheet.Deep[k] -= off;
                    gone += off;
                    Wake(sheet);
                }
            });

            return gone * Step * Step * 1000;
        }

        /// <summary>The ground at a place is another now: dug, heaped, broken. What water lay there stays, and finds its new level.</summary>
        public void Again(float x, float z, float radius)
        {
            // Where a river is near, its water is let in by what was dug.
            var wet = stream(x, z, radius + 1.5f) != null;

            if (!wet && sheets.Count == 0)
            {
                return;
            }

            Over(x, z, radius + Step * 2, wet, (sheet, k, far) => { }, sheet =>
            {
                float cx = CornerOf(sheet.X), cz = CornerOf(sheet.Z);
                int a0 = Math.Max(0, (int)((x - radius - cx) / Step) - 2), a1 = Math.Min(Nodes - 1, (int)((x + radius - cx) / Step) + 2);
                int b0 = Math.Max(0, (int)((z - radius - cz) / Step) - 2), b1 = Math.Min(Nodes - 1, (int)((z + radius - cz) / Step) + 2);
                Read(sheet, a0, a1, b0, b1);
                Wake(sheet);
            });
        }

        /// <summary>A square comes under the reckoning: rain is to gather in what was dug there.</summary>
        public void Opens(int x, int z) => Wake(Make(x, z));

        /// <summary>Goes over the nodes within reach of a place; `make`: squares it has not been in yet are laid out.</summary>
        void Over(float x, float z, float radius, bool make, Action<Sheet, int, float> each, Action<Sheet> every = null)
        {
            for (var sz = SquareOf(z - radius); sz <= SquareOf(z + radius); sz++)
            {
                for (var sx = SquareOf(x - radius); sx <= SquareOf(x + radius); sx++)
                {
                    var sheet = Of(sx, sz) ?? (make ? Make(sx, sz) : null);

                    if (sheet == null)
                    {
                        continue;
                    }

                    if (every != null)
                    {
                        every(sheet);

                        continue;
                    }

                    float cx = CornerOf(sx), cz = CornerOf(sz);
                    int a0 = Math.Max(0, (int)((x - radius - cx) / Step)), a1 = Math.Min(Nodes - 1, (int)((x + radius - cx) / Step) + 1);
                    int b0 = Math.Max(0, (int)((z - radius - cz) / Step)), b1 = Math.Min(Nodes - 1, (int)((z + radius - cz) / Step) + 1);

                    for (var b = b0; b <= b1; b++)
                    {
                        for (var a = a0; a <= a1; a++)
                        {
                            float dx = cx + a * Step - x, dz = cz + b * Step - z;
                            each(sheet, b * Nodes + a, (float)Math.Sqrt(dx * dx + dz * dz) / radius);
                        }
                    }
                }
            }
        }

        public Sheet Make(int x, int z)
        {
            var there = Of(x, z);

            if (there != null)
            {
                return there;
            }

            if (sheets.Count >= Most)
            {
                Forget();
            }

            var made = new Sheet { X = x, Z = z, Right = Of(x + 1, z), Left = Of(x - 1, z), Ahead = Of(x, z + 1), Behind = Of(x, z - 1) };
            Read(made, 0, Nodes - 1, 0, Nodes - 1);

            if (made.Right != null) { made.Right.Left = made; }
            if (made.Left != null) { made.Left.Right = made; }
            if (made.Ahead != null) { made.Ahead.Behind = made; }
            if (made.Behind != null) { made.Behind.Ahead = made; }

            sheets[Soil.Key(x, z)] = made;

            return made;
        }

        /// <summary>The ground, the river and the thirst of a part of a square, as they are now.</summary>
        void Read(Sheet sheet, int a0, int a1, int b0, int b1, bool fresh = true)
        {
            float cx = CornerOf(sheet.X), cz = CornerOf(sheet.Z);
            // Whether any river is near at all is asked once for the whole square.
            var near = stream(cx + Side * 0.5f, cz + Side * 0.5f, Side * 0.71f + Full) != null;

            for (var b = b0; b <= b1; b++)
            {
                for (var a = a0; a <= a1; a++)
                {
                    var k = b * Nodes + a;
                    float x = cx + a * Step, z = cz + b * Step;
                    float was = land(x, z), now = ground(x, z);
                    sheet.Ground[k] = now;
                    sheet.Open[k] = now < was - 0.02f;
                    sheet.Dug |= sheet.Open[k];
                    sheet.Of[k] = of(x, z);
                    sheet.Drinks[k] = Drinks(sheet.Of[k]) / 60;

                    if (sheet.Open[k] && fresh)
                    {
                        // Fresh dug, it is muddy for a while.
                        sheet.Mud[k] = Math.Max(sheet.Mud[k], Murk(sheet.Of[k]).stirs);
                    }

                    sheet.River[k] = float.NaN;
                    sheet.Near[k] = float.NaN;
                    sheet.Silt[k] = 0;
                    sheet.Seeps[k] = 0;

                    if (!near)
                    {
                        continue;
                    }

                    var level = stream(x, z, 0.1f);
                    sheet.Banks |= sheet.Open[k];

                    if (level != null && was < level.Value)
                    {
                        sheet.River[k] = level.Value;
                        sheet.Mud[k] = sheet.Silt[k] = Carries?.Invoke(x, z) ?? 0;
                        sheet.Deep[k] = Math.Max(0, level.Value - now);
                        sheet.Shore = true;
                    }
                    else if (sheet.Open[k] && stream(x, z, 1.5f) is float side && side > now)
                    {
                        // Through a hand's breadth or two of sand a river comes in a minute or so, through soil in five, through clay in no time one would wait.
                        sheet.Near[k] = side;
                        sheet.Silt[k] = Carries?.Invoke(x, z) ?? 0;
                        sheet.Seeps[k] = Math.Min(0.02f, 0.0006f + sheet.Drinks[k] * 3);
                        sheet.Seeping = true;
                    }
                    else if (sheet.Open[k] && stream(x, z, Full) is float level2 && level2 > now)
                    {
                        sheet.Near[k] = level2;
                        sheet.Silt[k] = Carries?.Invoke(x, z) ?? 0;
                    }
                }
            }

            sheet.Version++;
            sheet.Laid++;
        }

        /// <summary>The rivers stand at another height than when these squares were read (the seasons): they are read over, and the water finds its level anew.</summary>
        public void Relevel()
        {
            foreach (var sheet in sheets.Values)
            {
                if (sheet.Shore || sheet.Banks || sheet.Seeping)
                {
                    Read(sheet, 0, Nodes - 1, 0, Nodes - 1, false);
                    Wake(sheet);
                }
            }
        }

        void Wake(Sheet sheet)
        {
            sheet.Still = 0;
            sheet.Version++;
            (sheet.A0, sheet.A1, sheet.B0, sheet.B1) = (0, Nodes - 1, 0, Nodes - 1);

            if (!sheet.Runs)
            {
                sheet.Runs = true;
                runs.Add(sheet);
            }
        }

        void Rest(Sheet sheet)
        {
            sheet.Runs = false;
            sheet.Fast = 0;
            Array.Clear(sheet.East, 0, Cells);
            Array.Clear(sheet.North, 0, Cells);
            sheet.Version++;
        }

        /// <summary>Squares where nothing is left of it are let go; if none is, the one that has lain still the longest.</summary>
        void Forget()
        {
            var gone = new List<long>();
            Sheet oldest = null;

            foreach (var pair in sheets)
            {
                if (pair.Value.Runs)
                {
                    continue;
                }

                if (!pair.Value.Any)
                {
                    gone.Add(pair.Key);
                }
                else if (oldest == null || pair.Value.Still > oldest.Still)
                {
                    oldest = pair.Value;
                }
            }

            if (gone.Count == 0 && oldest != null)
            {
                gone.Add(Soil.Key(oldest.X, oldest.Z));
            }

            foreach (var key in gone)
            {
                Drop(sheets[key]);
            }
        }

        void Drop(Sheet sheet)
        {
            if (sheet.Right != null) { sheet.Right.Left = null; }
            if (sheet.Left != null) { sheet.Left.Right = null; }
            if (sheet.Ahead != null) { sheet.Ahead.Behind = null; }
            if (sheet.Behind != null) { sheet.Behind.Ahead = null; }

            runs.Remove(sheet);
            sheets.Remove(Soil.Key(sheet.X, sheet.Z));
        }

        // ------------------------------------------------------------------ Time goes by

        /// <summary>Seconds go by. `rain` 0–1 fills what was dug; only what lies within `reach` of the eye is reckoned.</summary>
        public void Live(float seconds, float rain, float warm, float eyeX, float eyeZ, float reach = 120)
        {
            if (sheets.Count == 0 && Springs.Count == 0)
            {
                return;
            }

            // A long frame does not make a long reckoning: the water waits for the picture.
            left = Math.Min(left + seconds, Tick * 4);

            while (left >= Tick)
            {
                left -= Tick;

                for (var i = Springs.Count - 1; i >= 0; i--)
                {
                    var one = Springs[i];

                    if (one.Wait > 0)
                    {
                        one.Wait -= Tick;
                        continue;
                    }

                    var part = Math.Min(1, Tick / Math.Max(Tick, one.Left));
                    Pour(one.At, one.Radius, one.Litres * part, one.Way, one.Speed);
                    one.Litres -= one.Litres * part;
                    one.Left -= Tick;

                    if (one.Left <= 0)
                    {
                        Springs.RemoveAt(i);
                    }
                }

                Run(rain, warm, eyeX, eyeZ, reach);
            }
        }

        /// <summary>How much runs between two nodes after one more moment.</summary>
        static float Push(float q, float groundA, float deepA, float groundB, float deepB)
        {
            float faceA = groundA + deepA, faceB = groundB + deepB;
            var through = (faceA > faceB ? faceA : faceB) - (groundA > groundB ? groundA : groundB);

            if (through <= Film)
            {
                return 0;
            }

            if (through > Tallest)
            {
                through = Tallest;
            }

            var slope = (faceB - faceA) / Step;
            // Over an edge it falls: no faster than it would down a steep slope.
            slope = slope > 1.5f ? 1.5f : slope < -1.5f ? -1.5f : slope;

            if (q * slope > 0)
            {
                // It runs uphill by its swing alone: that dies down soon, or a pool would rock for a minute.
                q *= 0.86f;
            }

            var slow = 0.03f * through;

            if (q < slow && q > -slow)
            {
                // What only creeps round and round in a pool comes to rest.
                q *= 0.97f;
            }

            q -= Pull * Tick * through * slope;

            return q / (1 + drag[(int)(through * (2048 / Tallest))] * (q < 0 ? -q : q));
        }

        void Run(float rain, float warm, float eyeX, float eyeZ, float reach)
        {
            var count = runs.Count;

            for (var n = 0; n < count; n++)
            {
                Pushes(runs[n], eyeX, eyeZ, reach);
            }

            for (var n = 0; n < count; n++)
            {
                Shares(runs[n]);
            }

            for (var n = 0; n < count; n++)
            {
                Scale(runs[n]);
            }

            for (var n = 0; n < count; n++)
            {
                Moves(runs[n], rain, warm);
            }

            if (++beat % 5 == 0)
            {
                for (var n = 0; n < count; n++)
                {
                    Stirs(runs[n]);
                }
            }

            for (var n = runs.Count - 1; n >= 0; n--)
            {
                if (runs[n].Still > 1.5f)
                {
                    Rest(runs[n]);
                    runs.RemoveAt(n);
                }
            }

            foreach (var (x, z) in wanted)
            {
                Wake(Make(x, z));
            }

            wanted.Clear();
        }

        void Pushes(Sheet s, float eyeX, float eyeZ, float reach)
        {
            float[] ground = s.Ground, deep = s.Deep, east = s.East, north = s.North, river = s.River;
            var open = s.Open;
            float cx = CornerOf(s.X) + Side * 0.5f - eyeX, cz = CornerOf(s.Z) + Side * 0.5f - eyeZ;
            var spreads = cx * cx + cz * cz < reach * reach;
            int a0 = Math.Max(0, s.A0 - 1), a1 = Math.Min(Nodes - 1, s.A1 + 1), b0 = Math.Max(0, s.B0 - 1), b1 = Math.Min(Nodes - 1, s.B1 + 1);
            var shore = s.Shore;

            for (var b = b0; b <= b1; b++)
            {
                for (var a = a0; a <= a1; a++)
                {
                    var k = b * Nodes + a;

                    if (a < Nodes - 1)
                    {
                        var m = k + 1;
                        // A river stays in its banks where nobody opened them.
                        var held = shore && (float.IsNaN(river[k]) != float.IsNaN(river[m])) && !(float.IsNaN(river[k]) ? open[k] : open[m]);
                        east[k] = held || deep[k] <= 0 && deep[m] <= 0 ? 0 : Push(east[k], ground[k], deep[k], ground[m], deep[m]);
                    }

                    if (b < Nodes - 1)
                    {
                        var m = k + Nodes;
                        var held = shore && (float.IsNaN(river[k]) != float.IsNaN(river[m])) && !(float.IsNaN(river[k]) ? open[k] : open[m]);
                        north[k] = held || deep[k] <= 0 && deep[m] <= 0 ? 0 : Push(north[k], ground[k], deep[k], ground[m], deep[m]);
                    }
                }
            }

            for (var i = 0; i < Nodes; i++)
            {
                // Over its far edges, whichever of the two has the water.
                int e = i * Nodes + Nodes - 1, n = Cells - Nodes + i;
                east[e] = Across(s, e, s.Right, i * Nodes, east[e], s.X + 1, s.Z, spreads);
                north[n] = Across(s, n, s.Ahead, i, north[n], s.X, s.Z + 1, spreads);

                // What would run back over the near edges into squares that sleep or are not there yet.
                if (s.Left == null || !s.Left.Runs)
                {
                    Want(s, i * Nodes, s.Left, i * Nodes + Nodes - 1, s.X - 1, s.Z, spreads);
                }

                if (s.Behind == null || !s.Behind.Runs)
                {
                    Want(s, i, s.Behind, Cells - Nodes + i, s.X, s.Z - 1, spreads);
                }
            }
        }

        /// <summary>Over the edge of a square: into one that sleeps or is not there nothing runs yet, but it is woken.</summary>
        float Across(Sheet s, int k, Sheet other, int m, float q, int x, int z, bool spreads)
        {
            if (other == null || !other.Runs)
            {
                Want(s, k, other, m, x, z, spreads);

                return 0;
            }

            var river = float.IsNaN(s.River[k]);

            if (river != float.IsNaN(other.River[m]) && !(river ? s.Open[k] : other.Open[m]) || s.Deep[k] <= 0 && other.Deep[m] <= 0)
            {
                return 0;
            }

            return Push(q, s.Ground[k], s.Deep[k], other.Ground[m], other.Deep[m]);
        }

        void Want(Sheet s, int k, Sheet other, int m, int x, int z, bool spreads)
        {
            // A river beyond the edge that stands higher than what is here comes in, if the way was opened.
            if (other != null && s.Open[k] && !float.IsNaN(other.River[m]) && float.IsNaN(s.River[k]) && other.River[m] > s.Ground[k] + s.Deep[k] + 0.004f)
            {
                if (!wanted.Contains((x, z)))
                {
                    wanted.Add((x, z));
                }

                return;
            }

            // A river's own face wakes nobody: it is level from square to square.
            if (!spreads || s.Deep[k] <= Film * 2 || !float.IsNaN(s.River[k]))
            {
                return;
            }

            if (other != null && (!float.IsNaN(other.River[m]) || Math.Abs(other.Ground[m] + other.Deep[m] - s.Ground[k] - s.Deep[k]) < 0.002f || other.Ground[m] >= s.Ground[k] + s.Deep[k] && other.Deep[m] <= Film))
            {
                return;
            }

            if (!wanted.Contains((x, z)))
            {
                wanted.Add((x, z));
            }
        }

        /// <summary>No node gives more than it has: what share of what wants to run off it can.</summary>
        static void Shares(Sheet s)
        {
            float[] deep = s.Deep, east = s.East, north = s.North, share = s.Share, river = s.River;
            var leftEast = s.Left != null && s.Left.Runs ? s.Left.East : null;
            var behindNorth = s.Behind != null && s.Behind.Runs ? s.Behind.North : null;

            for (var b = s.B0; b <= s.B1; b++)
            {
                for (var a = s.A0; a <= s.A1; a++)
                {
                    var k = b * Nodes + a;
                    var west = a > 0 ? east[k - 1] : leftEast != null ? leftEast[k + Nodes - 1] : 0;
                    var south = b > 0 ? north[k - Nodes] : behindNorth != null ? behindNorth[k + Cells - Nodes] : 0;
                    var off = (east[k] > 0 ? east[k] : 0) + (north[k] > 0 ? north[k] : 0) + (west < 0 ? -west : 0) + (south < 0 ? -south : 0);
                    off *= Tick / Step;
                    share[k] = off <= deep[k] || !float.IsNaN(river[k]) ? 1 : deep[k] / off;
                }
            }
        }

        static void Scale(Sheet s)
        {
            float[] east = s.East, north = s.North, share = s.Share;
            float[] right = s.Right?.Share, ahead = s.Ahead?.Share;
            int a0 = Math.Max(0, s.A0 - 1), a1 = Math.Min(Nodes - 2, s.A1 + 1), b0 = Math.Max(0, s.B0 - 1), b1 = Math.Min(Nodes - 2, s.B1 + 1);

            for (var b = b0; b <= Math.Min(Nodes - 1, s.B1 + 1); b++)
            {
                for (var a = a0; a <= a1; a++)
                {
                    var k = b * Nodes + a;
                    var e = east[k];
                    east[k] = e > 0 ? e * share[k] : e < 0 ? e * share[k + 1] : 0;
                }
            }

            for (var b = b0; b <= b1; b++)
            {
                for (var a = a0; a <= Math.Min(Nodes - 1, s.A1 + 1); a++)
                {
                    var k = b * Nodes + a;
                    var n = north[k];
                    north[k] = n > 0 ? n * share[k] : n < 0 ? n * share[k + Nodes] : 0;
                }
            }

            for (var i = 0; i < Nodes; i++)
            {
                int k = i * Nodes + Nodes - 1, m = Cells - Nodes + i;
                float e = east[k], n = north[m];
                east[k] = e > 0 ? e * share[k] : e < 0 && right != null ? e * right[i * Nodes] : 0;
                north[m] = n > 0 ? n * share[m] : n < 0 && ahead != null ? n * ahead[i] : 0;
            }
        }

        void Moves(Sheet s, float rain, float warm)
        {
            float[] deep = s.Deep, east = s.East, north = s.North, river = s.River, ground = s.Ground, drinks = s.Drinks, seeps = s.Seeps, nears = s.Near;
            var leftEast = s.Left != null && s.Left.Runs ? s.Left.East : null;
            var behindNorth = s.Behind != null && s.Behind.Runs ? s.Behind.North : null;
            int a0 = Math.Max(0, s.A0 - 1), a1 = Math.Min(Nodes - 1, s.A1 + 1), b0 = Math.Max(0, s.B0 - 1), b1 = Math.Min(Nodes - 1, s.B1 + 1);

            if (rain > 0 || s.Shore || s.Seeping)
            {
                (a0, a1, b0, b1) = (0, Nodes - 1, 0, Nodes - 1);
            }
            else
            {
                // What comes in over an edge comes where nothing was wet yet.
                for (var i = 0; i < Nodes; i++)
                {
                    int e = i * Nodes + Nodes - 1, n = Cells - Nodes + i;

                    if (leftEast != null && leftEast[e] > 0)
                    {
                        (a0, b0, b1) = (0, Math.Min(b0, i), Math.Max(b1, i));
                    }

                    if (east[e] < 0)
                    {
                        (a1, b0, b1) = (Nodes - 1, Math.Min(b0, i), Math.Max(b1, i));
                    }

                    if (behindNorth != null && behindNorth[n] > 0)
                    {
                        (b0, a0, a1) = (0, Math.Min(a0, i), Math.Max(a1, i));
                    }

                    if (north[n] < 0)
                    {
                        (b1, a0, a1) = (Nodes - 1, Math.Min(a0, i), Math.Max(a1, i));
                    }
                }
            }

            var most = 0f;
            var lost = 0f;
            int la = Nodes, ha = -1, lb = Nodes, hb = -1;
            // An hour is a minute here: 0.30 m of rain an hour gathers in a hollow, and the sun dries two centimetres.
            float falls = rain * 0.30f / 60 * Tick, dries = (0.002f + 0.0006f * Math.Max(0, warm)) / 60 * Tick;
            var shore = s.Shore;
            var any = false;

            for (var b = b0; b <= b1; b++)
            {
                for (var a = a0; a <= a1; a++)
                {
                    var k = b * Nodes + a;
                    float e = east[k], n = north[k];
                    var q = Math.Max(e < 0 ? -e : e, n < 0 ? -n : n);
                    most = q > most ? q : most;

                    if (shore && !float.IsNaN(river[k]))
                    {
                        var full = river[k] - ground[k];
                        deep[k] = full > 0 ? full : 0;
                    }
                    else
                    {
                        var west = a > 0 ? east[k - 1] : leftEast != null ? leftEast[k + Nodes - 1] : 0;
                        var south = b > 0 ? north[k - Nodes] : behindNorth != null ? behindNorth[k + Cells - Nodes] : 0;
                        var d = deep[k] + (west - e + south - n) * (Tick / Step);

                        if (s.Open[k])
                        {
                            d += falls;

                            if (seeps[k] > 0)
                            {
                                d += Math.Max(0, nears[k] - ground[k] - d) * seeps[k] * Tick;
                            }
                        }

                        if (d > 0)
                        {
                            // A film is drunk quickly, a pool slowly. By a river the ground is full of its water already: below the river's level it drinks nothing.
                            var off = (ground[k] + d < nears[k] ? 0 : drinks[k] + (d < Film ? 0.0006f : 0)) * Tick + dries;
                            off = off < d ? off : d;
                            lost += off;
                            d -= off;
                        }

                        // (What comes through clay in a step is less than a film's last trace.)
                        d = d < (seeps[k] > 0 ? 0.000001f : 0.00002f) ? 0 : d;
                        deep[k] = d;
                        any |= d > 0;
                    }

                    if (deep[k] > 0)
                    {
                        la = a < la ? a : la;
                        ha = a > ha ? a : ha;
                        lb = b < lb ? b : lb;
                        hb = b > hb ? b : hb;
                    }
                }
            }

            Lost += lost * Step * Step * 1000;
            (s.A0, s.A1, s.B0, s.B1) = ha >= 0 ? (la, ha, lb, hb) : (Nodes / 2, Nodes / 2, Nodes / 2, Nodes / 2);
            s.Any = any;
            s.Fast = most;
            s.Version++;
            // A bare trickle counts as stillness: a hundredth of a litre a second through a node.
            s.Still = most < 0.00006f && rain <= 0 ? s.Still + Tick : 0;
        }

        /// <summary>What the water carries goes with it, sinks where it lies still, and is taken up where it runs fast; five times a second.</summary>
        void Stirs(Sheet s)
        {
            const float moment = Tick * 5;

            for (var b = Math.Max(0, s.B0 - 1); b <= Math.Min(Nodes - 1, s.B1 + 1); b++)
            {
                for (var a = Math.Max(0, s.A0 - 1); a <= Math.Min(Nodes - 1, s.A1 + 1); a++)
                {
                    var k = b * Nodes + a;

                    // A river keeps what it carries.
                    if (s.Deep[k] <= 0 || s.Shore && !float.IsNaN(s.River[k]))
                    {
                        continue;
                    }

                    var (vx, vz) = Speed(s, k);
                    var fast = (float)Math.Sqrt(vx * vx + vz * vz);
                    var mud = s.Mud[k];

                    if (fast > 0.1f)
                    {
                        // From where it was a moment ago.
                        int i = a - (int)Math.Round(vx * moment / Step), j = b - (int)Math.Round(vz * moment / Step);
                        i = i == a && Math.Abs(vx) > Math.Abs(vz) ? a - Math.Sign(vx) : i;
                        j = j == b && Math.Abs(vz) >= Math.Abs(vx) ? b - Math.Sign(vz) : j;
                        var from = NodeOf(s.X * Nodes + i, s.Z * Nodes + j, out var m);

                        if (from != null && from.Deep[m] > Film)
                        {
                            mud += (from.Mud[m] - mud) * Math.Min(0.9f, fast * moment / Step);
                        }
                    }

                    var (stirs, settles) = Murk(s.Of[k]);
                    mud += ((fast > 0.3f ? (fast - 0.3f) * 0.5f * stirs * (1 - mud) : 0) - mud / settles) * moment;
                    mud = Yellow(s, k) ? Math.Max(mud, 0.85f * s.Silt[k]) : mud;
                    s.Mud[k] = mud < 0 ? 0 : mud > 1 ? 1 : mud;
                }
            }
        }

        /// <summary>Whether the water of a node is the great river's own, yellow with loess: in its bed, or in a pit beside it that it has filled to its own height.</summary>
        public static bool Yellow(Sheet s, int k) => s.Silt[k] > 0 && (!float.IsNaN(s.River[k]) || s.Deep[k] > 0 && Math.Abs(s.Ground[k] + s.Deep[k] - s.Near[k]) < 0.1f);

        int looked;

        /// <summary>The hollows close over the days: one square that lies still is looked at, and read again where its ground has moved.</summary>
        public void Looks()
        {
            if (sheets.Count == 0)
            {
                return;
            }

            looked = (looked + 1) % sheets.Count;
            var n = 0;

            foreach (var s in sheets.Values)
            {
                if (n++ != looked)
                {
                    continue;
                }

                float cx = CornerOf(s.X), cz = CornerOf(s.Z);

                for (var k = 5; !s.Runs && k < Cells; k += 37)
                {
                    if (Math.Abs(ground(cx + k % Nodes * Step, cz + k / Nodes * Step) - s.Ground[k]) > 0.015f)
                    {
                        Read(s, 0, Nodes - 1, 0, Nodes - 1, false);
                        Wake(s);

                        return;
                    }
                }

                return;
            }
        }

        /// <summary>Hours go by over the water that lies still: it dries and soaks away, and the river seeps in. Coarse, and seldom.</summary>
        public void Ages(float hours, float rain, float warm)
        {
            var seconds = hours * 60;

            foreach (var s in new List<Sheet>(sheets.Values))
            {
                if (s.Runs)
                {
                    continue;
                }

                s.Still += seconds;
                var any = false;
                var woken = false;

                for (var k = 0; k < Cells; k++)
                {
                    if (!float.IsNaN(s.River[k]))
                    {
                        continue;
                    }

                    var d = s.Deep[k];
                    var was = d;

                    if (s.Open[k])
                    {
                        d += rain * 0.30f * hours;

                        if (s.Seeps[k] > 0)
                        {
                            d += Math.Max(0, s.Near[k] - s.Ground[k] - d) * Math.Min(1, s.Seeps[k] * seconds);
                        }
                    }

                    if (d > 0)
                    {
                        var full = s.Ground[k] + d < s.Near[k];
                        d = Math.Max(0, d - (full ? 0 : s.Drinks[k] * seconds) - (0.002f + 0.0006f * Math.Max(0, warm)) * hours - (!full && d < Film ? 0.0006f * seconds : 0));
                    }

                    s.Deep[k] = d;
                    s.Mud[k] = d > 0 ? Math.Max(Yellow(s, k) ? 0.85f * s.Silt[k] : 0, s.Mud[k] * Math.Max(0, 1 - seconds / Murk(s.Of[k]).settles)) : s.Mud[k];
                    any |= d > 0;
                    woken |= d > was + 0.0005f || d != was && d > 0;
                }

                s.Any = any;

                if (woken)
                {
                    Wake(s);
                }
            }
        }

        // ------------------------------------------------------------------ The save

        /// <summary>The water that stands, as text: a square to a line, its nodes that are wet in centimetres, with how many dry ones lie before each run.</summary>
        public string Save(int atMost = 80)
        {
            var text = new StringBuilder();
            var written = 0;

            foreach (var s in sheets.Values)
            {
                if (!s.Any || written >= atMost)
                {
                    continue;
                }

                var line = new StringBuilder();
                var dry = 0;

                for (var k = 0; k < Cells; k++)
                {
                    var deep = float.IsNaN(s.River[k]) ? (int)Math.Round(s.Deep[k] * 200) : 0;

                    if (deep <= 0)
                    {
                        dry++;
                        continue;
                    }

                    if (dry > 0)
                    {
                        line.Append('-').Append(dry).Append(' ');
                        dry = 0;
                    }

                    line.Append(deep).Append(' ');
                }

                if (line.Length > 0)
                {
                    text.Append(s.X.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(s.Z.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(line).Append('\n');
                    written++;
                }
            }

            return text.ToString();
        }

        public void Load(string saved)
        {
            Clear();

            foreach (var line in (saved ?? "").Split('\n'))
            {
                var words = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (words.Length < 3 || !int.TryParse(words[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) || !int.TryParse(words[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var z))
                {
                    continue;
                }

                var sheet = Make(x, z);
                var k = 0;

                for (var i = 2; i < words.Length && k < Cells; i++)
                {
                    if (!int.TryParse(words[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                    {
                        continue;
                    }

                    if (n < 0)
                    {
                        k -= n;
                        continue;
                    }

                    if (float.IsNaN(sheet.River[k]))
                    {
                        sheet.Deep[k] = n / 200f;
                        sheet.Any = true;
                    }

                    k++;
                }

                Wake(sheet);
            }
        }
    }
}
