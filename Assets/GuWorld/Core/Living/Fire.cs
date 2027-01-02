using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>What a metre of ground has to burn.</summary>
    public struct Fuel
    {
        /// <summary>What burns there, how much of it (0 none, 1 thick), and its state.</summary>
        public Matter Matter;
        public float Much;
        public Matters.State State;
        /// <summary>The ground's height, so that fire runs uphill faster.</summary>
        public float Y;
    }

    /// <summary>
    /// Fire over the ground in cells of a metre: a burning cell heats its neighbours, more down the wind and up
    /// the slope; they catch by their passports; what is soaked hardly catches, and rain puts it out. No two metres
    /// are alike: one catches at once, another only from a strong flame, a few never, so the edge runs in tongues and
    /// leaves green islands. Green grass wears a fire out: it dies some twenty metres from where it was lit, farther
    /// down the wind. Only cells alight cost anything, and there are never more of them than a weak machine can show.
    /// </summary>
    public sealed class Fire
    {
        public const int MostCells = 260;
        /// <summary>Weaker than this a fire lights nothing more.</summary>
        const float Weakest = 0.35f;

        /// <summary>Fallen leaves and needles do not flare like grass: they burn low and long, and hand their fire on slowly.</summary>
        static (float heats, float lasts, float wears) Creeps(Matter matter) => matter == Matter.Leaves || matter == Matter.Litter ? (1.15f, 2.6f, 0.07f) : (1, 1, matter == Matter.Grass || matter == Matter.Flowers ? 0.058f : 0.03f);

        public sealed class Cell
        {
            public int X, Z;
            /// <summary>Heat taken so far (before it catches), and seconds left to burn (after).</summary>
            public float Heat, Left, Whole;
            /// <summary>Seconds since it was last warmed.</summary>
            public float Idle;
            /// <summary>How much of the fire's strength has come as far as this (1 where it was lit).</summary>
            public float Strong;
            public bool Lit;
            public Matter Matter;
            public float Much, Y;
            /// <summary>How strong the flame is now, 0–1.</summary>
            public float Flame => Lit ? Math.Min(1, Math.Min((Whole - Left) * 1.2f, Left * 0.8f)) * Much : 0;
        }

        readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
        readonly Func<float, float, Fuel> fuel;
        readonly List<Cell> work = new List<Cell>();

        /// <summary>A cell that burnt out in the last step: the ground there is burnt, the grass is gone.</summary>
        public event Action<Cell> BurntOut;
        /// <summary>A cell that caught in the last step.</summary>
        public event Action<Cell> Caught;

        public int Burning { get; private set; }
        /// <summary>How fast it runs over the ground and how long a metre of it burns, by the warmth and the dryness: 1 on a dry day of spring (<see cref="Climate.Runs"/>, <see cref="Climate.Lasts"/>).</summary>
        public float Runs = 1, Lasts = 1;
        public IEnumerable<Cell> Cells => cells.Values;

        /// <param name="fuel">What there is to burn at a point of the world.</param>
        public Fire(Func<float, float, Fuel> fuel) => this.fuel = fuel;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public bool Lit(float x, float z) => cells.TryGetValue(Key((int)Math.Floor(x), (int)Math.Floor(z)), out var cell) && cell.Lit;

        /// <summary>A number of a metre's own, 0–1, the same every time.</summary>
        static float Own(int x, int z, uint of) => (((uint)x * 73856093u ^ (uint)z * 19349663u ^ of * 83492791u) * 2654435761u >> 8) / 16777216f;

        /// <summary>How hard a metre is to light: wandering over two or three metres, and its own besides. 1 on the average; some never catch from a neighbour.</summary>
        static float Green(int x, int z)
        {
            int cx = (int)Math.Floor(x / 3f), cz = (int)Math.Floor(z / 3f);
            float tx = x / 3f - cx, tz = z / 3f - cz;
            var wide = (Own(cx, cz, 1) * (1 - tx) + Own(cx + 1, cz, 1) * tx) * (1 - tz) + (Own(cx, cz + 1, 1) * (1 - tx) + Own(cx + 1, cz + 1, 1) * tx) * tz;

            return Own(x, z, 2) < 0.05f ? 40 : 0.35f + wide * 0.9f + Own(x, z, 3) * 0.4f;
        }

        /// <param name="strong">How much strength the fire that heats it has (<see cref="Cell.Strong"/>).</param>
        /// <param name="thrown">The heat comes from a force, not from a neighbour: every metre takes it alike.</param>
        Cell Heat(int x, int z, float heat, float strong, bool thrown = false)
        {
            var key = Key(x, z);

            if (!cells.TryGetValue(key, out var cell))
            {
                var there = fuel(x + 0.5f, z + 0.5f);

                if (there.Much < 0.08f || !Matters.Of(there.Matter).Burns || there.State.Burnt > 0.6f)
                {
                    return null;
                }

                cells[key] = cell = new Cell { X = x, Z = z, Matter = there.Matter, Much = Math.Min(1, there.Much), Y = there.Y, Heat = 0 };
                // Soaked and frozen fuel drinks the heat.
                cell.Heat = -Matters.Of(there.Matter).Catches * (there.State.Wet * (1 - Matters.Of(there.Matter).Soaks) * 6 + there.State.Frozen * 4);
            }

            if (cell.Lit)
            {
                return cell;
            }

            cell.Heat += heat;
            cell.Idle = 0;

            if (cell.Heat >= Matters.Of(cell.Matter).Catches * (thrown ? 1 : Green(x, z)) && Burning < MostCells)
            {
                cell.Lit = true;
                cell.Strong = strong;
                cell.Whole = cell.Left = Matters.Of(cell.Matter).BurnsFor * Creeps(cell.Matter).lasts * (0.6f + 0.6f * cell.Much);
                Burning++;
                Caught?.Invoke(cell);
            }

            return cell;
        }

        /// <summary>Heat thrown over a circle: a fire skill, lightning, a burning log. How many metres of it burn now.</summary>
        public int Kindle(V3 at, float radius, float heat)
        {
            var lit = 0;

            for (var z = (int)Math.Floor(at.Z - radius); z <= at.Z + radius; z++)
            {
                for (var x = (int)Math.Floor(at.X - radius); x <= at.X + radius; x++)
                {
                    var dx = x + 0.5f - at.X;
                    var dz = z + 0.5f - at.Z;
                    var d = (float)Math.Sqrt(dx * dx + dz * dz);

                    if (d <= radius + 0.5f)
                    {
                        var cell = Heat(x, z, heat * (1 - 0.6f * d / (radius + 0.5f)), 1, true);
                        lit += cell != null && cell.Lit ? 1 : 0;
                    }
                }
            }

            return lit;
        }

        /// <summary>Water or cold over a circle puts it out; so does a wind too strong for a small flame.</summary>
        public int Quench(V3 at, float radius)
        {
            var out_ = 0;

            foreach (var cell in new List<Cell>(cells.Values))
            {
                var dx = cell.X + 0.5f - at.X;
                var dz = cell.Z + 0.5f - at.Z;

                if (dx * dx + dz * dz > radius * radius)
                {
                    continue;
                }

                if (cell.Lit)
                {
                    Burning--;
                    out_++;
                    BurntOut?.Invoke(cell);
                    cell.Left = 0;
                }

                cells.Remove(Key(cell.X, cell.Z));
            }

            return out_;
        }

        struct Breath
        {
            public float X, Z, Radius, East, North, Left;
        }

        readonly List<Breath> breaths = new List<Breath>();

        /// <summary>A gust over a circle: the fire there leans with it, burns up anew, throws sparks a few metres ahead and runs after them as long as it blows.</summary>
        public void Fan(V3 at, V3 dir, float radius, float speed, float seconds)
        {
            if (Burning == 0)
            {
                return;
            }

            var level = (float)Math.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
            float east = level > 0.05f ? dir.X / level : 0, north = level > 0.05f ? dir.Z / level : 0;
            var ahead = Math.Max(2, (int)(speed * 0.45f));

            foreach (var cell in new List<Cell>(cells.Values))
            {
                float dx = cell.X + 0.5f - at.X, dz = cell.Z + 0.5f - at.Z;

                if (!cell.Lit || dx * dx + dz * dz > radius * radius)
                {
                    continue;
                }

                cell.Strong = Math.Min(1, cell.Strong + 0.5f);

                for (var s = 1; s <= ahead; s++)
                {
                    if (Own(cell.X * 7 + s, cell.Z * 3 - s, (uint)(cell.Left * 10)) < 0.34f)
                    {
                        Heat((int)Math.Floor(cell.X + 0.5f + east * s), (int)Math.Floor(cell.Z + 0.5f + north * s), 1.6f, 0.95f);
                    }
                }
            }

            if (breaths.Count < 24)
            {
                breaths.Add(new Breath { X = at.X, Z = at.Z, Radius = radius * 1.3f, East = east * speed, North = north * speed, Left = seconds });
            }
        }

        /// <summary>The gusts that go over a place now, metres a second along x and z: the flames there lean with them.</summary>
        public (float east, float north) Blows(float x, float z)
        {
            float east = 0, north = 0;

            foreach (var breath in breaths)
            {
                if ((x - breath.X) * (x - breath.X) + (z - breath.Z) * (z - breath.Z) < breath.Radius * breath.Radius)
                {
                    east += breath.East;
                    north += breath.North;
                }
            }

            return (east, north);
        }

        float late;
        const float Beat = 0.05f;

        /// <summary>Time goes on. It burns by steps of its own, so it runs as fast on a quick machine as on a slow one. The wind is metres a second along x and z; rain 0–1.</summary>
        public void Step(float dt, float windX, float windZ, float rain)
        {
            if (cells.Count == 0)
            {
                late = 0;

                return;
            }

            for (late = Math.Min(late + dt, 0.5f); late >= Beat && cells.Count > 0; late -= Beat)
            {
                Burn(Beat, windX, windZ, rain);
            }
        }

        void Burn(float dt, float windX, float windZ, float rain)
        {
            work.Clear();
            work.AddRange(cells.Values);

            for (var i = breaths.Count - 1; i >= 0; i--)
            {
                var breath = breaths[i];
                breath.Left -= dt;
                breaths[i] = breath;

                if (breath.Left <= 0)
                {
                    breaths.RemoveAt(i);
                }
            }

            var (steadyX, steadyZ) = (windX, windZ);

            foreach (var cell in work)
            {
                if (!cell.Lit)
                {
                    // Warmth not fed goes.
                    cell.Heat -= dt * (0.06f + rain);
                    cell.Idle += dt;

                    if (cell.Heat < -8 || cell.Idle > 2)
                    {
                        cells.Remove(Key(cell.X, cell.Z));
                    }

                    continue;
                }

                cell.Left -= dt * (1 + rain * 5) / Lasts;

                if (cell.Left <= 0)
                {
                    cells.Remove(Key(cell.X, cell.Z));
                    Burning--;
                    BurntOut?.Invoke(cell);

                    continue;
                }

                var flame = cell.Flame * (1 - 0.85f * Math.Min(1, rain * 1.3f));
                var (heats, _, tires) = Creeps(cell.Matter);

                if (flame < 0.15f || cell.Strong < Weakest)
                {
                    continue;
                }

                (windX, windZ) = (steadyX, steadyZ);

                foreach (var breath in breaths)
                {
                    float off = cell.X + 0.5f - breath.X, by = cell.Z + 0.5f - breath.Z;

                    if (off * off + by * by < breath.Radius * breath.Radius)
                    {
                        windX += breath.East;
                        windZ += breath.North;
                    }
                }

                for (var dz = -1; dz <= 1; dz++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0)
                        {
                            continue;
                        }

                        var far = dx != 0 && dz != 0 ? 0.6f : 1;
                        var with = (dx * windX + dz * windZ) * far;
                        var key = Key(cell.X + dx, cell.Z + dz);
                        var up = cells.TryGetValue(key, out var other) ? other.Y - cell.Y : 0;
                        var push = Math.Max(0.12f, 1 + 0.32f * with + Math.Max(-0.5f, Math.Min(1, up)));
                        // The wind and the slope keep it strong; dry stuff feeds it, green grass wears it out.
                        var wears = tires / Math.Max(0.6f, Math.Min(2.5f, push));
                        Heat(cell.X + dx, cell.Z + dz, dt * 0.24f * Runs * heats * far * flame * push * (0.55f + 0.45f * cell.Strong), cell.Strong * (1 - wears / far * 0.9f));
                    }
                }
            }
        }

        public void Clear()
        {
            cells.Clear();
            breaths.Clear();
            Burning = 0;
        }
    }
}
