using System;
using System.Collections.Generic;

namespace GuWorld.Core.Living
{
    /// <summary>
    /// Molten rock on the land. It creeps down as long as it is hot and there is enough of it, the stiffer the colder; it sets
    /// from its thin edges inward, and what has set is ground for what comes after it. Water, cold and rain hasten that.
    /// </summary>
    public sealed class Lava
    {
        /// <summary>A cell's side in metres; so many of them at most.</summary>
        public const float Step = 0.4f;
        public const int Most = 1500;
        /// <summary>So cold it creeps no more; so cold that one may step on it.</summary>
        public const float Stiff = 0.30f, Cold = 0.05f;

        public sealed class Cell
        {
            public int X, Z;
            /// <summary>The land it lies on; what of it has set; what is molten yet; how hot that is (1: as it came up).</summary>
            public float Ground, Set, Deep, Hot;
            /// <summary>How it creeps, metres a second along x and z.</summary>
            public float East, North;
            /// <summary>It lies in water: so deep.</summary>
            public float Under;
            internal float More, Heat;

            public float Top => Ground + Set + Deep;
            public float Whole => Set + Deep;
            public float MiddleX => (X + 0.5f) * Step;
            public float MiddleZ => (Z + 0.5f) * Step;
            public bool Runs => Deep > 0.01f && Hot > Stiff;
        }

        readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
        readonly List<Cell> work = new List<Cell>();
        readonly Func<float, float, float> ground;
        readonly Func<float, float, float> under;
        const float Beat = 0.1f;
        float late;

        public IReadOnlyCollection<Cell> Cells => cells.Values;
        /// <summary>It goes up with every change one could see.</summary>
        public int Version { get; private set; }
        /// <summary>How many of its cells creep yet, how many glow.</summary>
        public int Running { get; private set; }
        public int Glowing { get; private set; }

        /// <param name="ground">The height of the land at a place.</param>
        /// <param name="under">How deep the water is there.</param>
        public Lava(Func<float, float, float> ground, Func<float, float, float> under)
        {
            this.ground = ground;
            this.under = under;
        }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        static int Number(float v) => (int)Math.Floor(v / Step);

        public Cell Of(float x, float z) => cells.TryGetValue(Key(Number(x), Number(z)), out var cell) ? cell : null;
        public Cell At(int x, int z) => cells.TryGetValue(Key(x, z), out var cell) ? cell : null;

        /// <summary>Cubic metres of it, molten and set.</summary>
        public float Volume
        {
            get
            {
                var sum = 0f;

                foreach (var cell in cells.Values)
                {
                    sum += cell.Whole;
                }

                return sum * Step * Step;
            }
        }

        Cell Make(int x, int z)
        {
            if (cells.TryGetValue(Key(x, z), out var cell))
            {
                return cell;
            }

            if (cells.Count >= Most)
            {
                return null;
            }

            cell = new Cell { X = x, Z = z };
            cell.Ground = ground(cell.MiddleX, cell.MiddleZ);
            cell.Under = Math.Max(0, under(cell.MiddleX, cell.MiddleZ));
            cells[Key(x, z)] = cell;

            return cell;
        }

        static void Joins(Cell cell, float deep, float hot)
        {
            if (cell.Deep > 0 && cell.Hot <= Stiff && hot > Stiff)
            {
                // What has set there is ground for it.
                cell.Set += cell.Deep;
                cell.Deep = 0;
            }

            var whole = cell.Deep + deep;
            cell.Hot = whole > 0 ? (cell.Hot * cell.Deep + hot * deep) / whole : 0;
            cell.Deep = whole;
        }

        /// <summary>So many cubic metres of it come up at a place.</summary>
        public void Pour(float x, float z, float cubic, float hot = 1)
        {
            int cx = Number(x), cz = Number(z);
            var each = cubic / (Step * Step) / 16;

            for (var dz = -1; dz <= 1; dz++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    if (Make(cx + dx, cz + dz) is Cell cell)
                    {
                        Joins(cell, each * (dx == 0 ? 2 : 1) * (dz == 0 ? 2 : 1), hot);
                    }
                }
            }

            Version++;
        }

        /// <summary>Heat is taken from it over a circle: water, cold. How much of it there was (cells that went dark).</summary>
        public int Cool(float x, float z, float radius, float by)
        {
            var dark = 0;

            foreach (var cell in cells.Values)
            {
                float dx = cell.MiddleX - x, dz = cell.MiddleZ - z;
                var far = (float)Math.Sqrt(dx * dx + dz * dz);

                if (far < radius && cell.Hot > Cold)
                {
                    cell.Hot = Math.Max(0, cell.Hot - by * (1 - 0.6f * far / radius));
                    dark += cell.Hot <= Stiff ? 1 : 0;
                }
            }

            Version += dark > 0 ? 1 : 0;

            return dark;
        }

        /// <summary>It is broken up and thrown about over a circle: how many cells of it are gone.</summary>
        public int Break(float x, float z, float radius)
        {
            work.Clear();
            work.AddRange(cells.Values);
            var gone = 0;

            foreach (var cell in work)
            {
                float dx = cell.MiddleX - x, dz = cell.MiddleZ - z;

                if (dx * dx + dz * dz < radius * radius)
                {
                    cells.Remove(Key(cell.X, cell.Z));
                    gone++;
                }
            }

            Version += gone > 0 ? 1 : 0;

            return gone;
        }

        public void Clear()
        {
            cells.Clear();
            Running = Glowing = 0;
            Version++;
        }

        public void Live(float dt, float rain)
        {
            if (cells.Count == 0 || Glowing == 0 && Running == 0 && late == 0 && !Any())
            {
                return;
            }

            for (late = Math.Min(late + dt, 0.4f); late >= Beat; late -= Beat)
            {
                Creep();
                Cools(rain);
            }
        }

        bool Any()
        {
            foreach (var cell in cells.Values)
            {
                if (cell.Hot > Cold)
                {
                    return true;
                }
            }

            return false;
        }

        static readonly (int x, int z, float far)[] round = { (1, 0, 1), (-1, 0, 1), (0, 1, 1), (0, -1, 1), (1, 1, 1.414f), (-1, 1, 1.414f), (1, -1, 1.414f), (-1, -1, 1.414f) };

        void Creep()
        {
            work.Clear();
            work.AddRange(cells.Values);
            var moved = false;

            foreach (var cell in work)
            {
                cell.East *= 0.7f;
                cell.North *= 0.7f;

                if (!cell.Runs)
                {
                    continue;
                }

                // The colder it is, the steeper it stands before it gives.
                var stands = 0.05f + 0.30f * (1 - cell.Hot);
                var gives = 0f;
                Span<float> to = stackalloc float[8];

                for (var i = 0; i < round.Length; i++)
                {
                    var (dx, dz, far) = round[i];
                    var next = At(cell.X + dx, cell.Z + dz);
                    var top = next != null ? next.Top : ground(cell.MiddleX + dx * Step, cell.MiddleZ + dz * Step);
                    var falls = (cell.Top - top) / far - stands;
                    to[i] = falls > 0 ? falls / far : 0;
                    gives += to[i];
                }

                if (gives <= 0)
                {
                    continue;
                }

                var most = cell.Deep * Math.Min(0.45f, gives * 0.55f) * cell.Hot * cell.Hot;

                for (var i = 0; i < round.Length; i++)
                {
                    if (to[i] <= 0)
                    {
                        continue;
                    }

                    var (dx, dz, far) = round[i];
                    var part = most * to[i] / gives;

                    if (part < 0.0005f || Make(cell.X + dx, cell.Z + dz) is not Cell next)
                    {
                        continue;
                    }

                    next.More += part;
                    next.Heat += part * cell.Hot;
                    cell.More -= part;
                    cell.Heat -= part * cell.Hot;
                    var fast = part / Math.Max(0.05f, cell.Deep) * Step / Beat / far;
                    cell.East += dx * fast * 0.3f;
                    cell.North += dz * fast * 0.3f;
                    moved = true;
                }
            }

            if (!moved)
            {
                return;
            }

            foreach (var cell in cells.Values)
            {
                if (cell.More > 0)
                {
                    Joins(cell, cell.More, cell.Heat / cell.More);
                }
                else if (cell.More < 0)
                {
                    cell.Deep = Math.Max(0, cell.Deep + cell.More);
                }

                cell.More = cell.Heat = 0;
            }

            Version++;
        }

        void Cools(float rain)
        {
            Running = Glowing = 0;

            foreach (var cell in cells.Values)
            {
                if (cell.Hot <= 0)
                {
                    continue;
                }

                // A thin skin of it is dark in no time, a deep pool glows for minutes.
                var loses = (0.006f + 0.0065f / (0.08f + cell.Deep)) * (cell.Hot > Stiff ? 1 : 0.6f) + 0.03f * rain + Math.Min(0.5f, cell.Under * 1.4f);
                cell.Hot = Math.Max(0, cell.Hot - loses * Beat);
                Running += cell.Runs ? 1 : 0;
                Glowing += cell.Hot > Cold ? 1 : 0;
            }

            Version++;
        }
    }
}
