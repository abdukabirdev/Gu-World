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
    /// the slope; they catch by their passports; what is soaked hardly catches, and rain puts it out. Only cells
    /// alight cost anything, and there are never more of them than a weak machine can show.
    /// </summary>
    public sealed class Fire
    {
        public const int MostCells = 260;

        public sealed class Cell
        {
            public int X, Z;
            /// <summary>Heat taken so far (before it catches), and seconds left to burn (after).</summary>
            public float Heat, Left, Whole;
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
        public IEnumerable<Cell> Cells => cells.Values;

        /// <param name="fuel">What there is to burn at a point of the world.</param>
        public Fire(Func<float, float, Fuel> fuel) => this.fuel = fuel;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public bool Lit(float x, float z) => cells.TryGetValue(Key((int)Math.Floor(x), (int)Math.Floor(z)), out var cell) && cell.Lit;

        Cell Heat(int x, int z, float heat)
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

            if (cell.Heat >= Matters.Of(cell.Matter).Catches && Burning < MostCells)
            {
                cell.Lit = true;
                cell.Whole = cell.Left = Matters.Of(cell.Matter).BurnsFor * (0.6f + 0.6f * cell.Much);
                Burning++;
                Caught?.Invoke(cell);
            }

            return cell;
        }

        /// <summary>Heat thrown over a circle: a fire skill, lightning, a burning log.</summary>
        public void Kindle(V3 at, float radius, float heat)
        {
            for (var z = (int)Math.Floor(at.Z - radius); z <= at.Z + radius; z++)
            {
                for (var x = (int)Math.Floor(at.X - radius); x <= at.X + radius; x++)
                {
                    var dx = x + 0.5f - at.X;
                    var dz = z + 0.5f - at.Z;
                    var d = (float)Math.Sqrt(dx * dx + dz * dz);

                    if (d <= radius + 0.5f)
                    {
                        Heat(x, z, heat * (1 - 0.6f * d / (radius + 0.5f)));
                    }
                }
            }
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
                }

                cells.Remove(Key(cell.X, cell.Z));
            }

            return out_;
        }

        /// <summary>A step of time. The wind is metres a second along x and z; rain 0–1.</summary>
        public void Step(float dt, float windX, float windZ, float rain)
        {
            if (cells.Count == 0)
            {
                return;
            }

            work.Clear();
            work.AddRange(cells.Values);

            foreach (var cell in work)
            {
                if (!cell.Lit)
                {
                    // Warmth not fed goes.
                    cell.Heat -= dt * (0.06f + rain);

                    if (cell.Heat < -8 || cell.Heat < 0.02f && cell.Heat > -0.02f)
                    {
                        cells.Remove(Key(cell.X, cell.Z));
                    }

                    continue;
                }

                cell.Left -= dt * (1 + rain * 5);

                if (cell.Left <= 0)
                {
                    cells.Remove(Key(cell.X, cell.Z));
                    Burning--;
                    BurntOut?.Invoke(cell);

                    continue;
                }

                var flame = cell.Flame * (1 - 0.85f * Math.Min(1, rain * 1.3f));

                if (flame < 0.15f)
                {
                    continue;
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
                        Heat(cell.X + dx, cell.Z + dz, dt * 0.24f * far * flame * push);
                    }
                }
            }
        }

        public void Clear()
        {
            cells.Clear();
            Burning = 0;
        }
    }
}
