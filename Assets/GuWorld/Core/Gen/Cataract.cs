using System;

namespace GuWorld.Core.Gen
{
    /// <summary>
    /// The water of the great fall between the river's last bed and the pool. The river's strip ends six metres before the edge, and the strands
    /// of the model begin within the rock: bare stone lay between them, and the water was gone. Here it goes on over the rock to the edge,
    /// wherever that runs, bends over it, and comes down clear of the wall in one curtain; the strands hang on that curtain.
    /// Column by column across, row by row down: the first rows lie on the rock, the last stand in the pool.
    /// </summary>
    public sealed class Cataract
    {
        public const int Across = 27, Bed = 14, Rows = Bed + 1 + 64;
        /// <summary>Metres a second with which it leaves the edge.</summary>
        const float Leaves = 2.6f;

        /// <summary>The middle of the lip, and the way out from it.</summary>
        public readonly Vec2 Lip, Way;
        /// <summary>How high it stands over the edge, and the pool under it; half its width.</summary>
        public readonly float Level, Low, Half;
        /// <summary>Of each corner: metres out from the lip's line, its height, metres gone by since the river's end.</summary>
        public readonly float[] Out = new float[Across * Rows], High = new float[Across * Rows], Gone = new float[Across * Rows];
        readonly Func<float, float, float> ground;

        /// <summary>Of each column: 1 deep water goes over the edge there, 0 the rock stands out of it.</summary>
        public readonly float[] Wet = new float[Across];

        /// <param name="ground">How high the ground stands.</param>
        /// <param name="end">Where the river's strip ends, how high its face is there, how wide its bed.</param>
        public Cataract(Func<float, float, float> ground, Vec2 lip, Vec2 foot, Vec2 end, float level, float width, float pool)
        {
            this.ground = ground;
            Lip = lip;
            Way = (foot - lip).Normalized;
            Level = level;
            Low = pool;
            // As wide as the river's strip that comes to it (Shapes.River).
            Half = width * 0.5f + Shapes.Beyond(width);
            var start = Vec2.Dot(end - lip, Way) - 0.04f;
            var edge = new float[Across];

            for (var c = 0; c < Across; c++)
            {
                edge[c] = start + 2;

                for (var s = start + 2; s < 18; s += 0.25f)
                {
                    // (Its bed is more than a metre deep in the middle: that is not the edge yet.)
                    if (At(ground, c, s) < level - 2.2f)
                    {
                        break;
                    }

                    edge[c] = s;
                }
            }

            // The edge as the water takes it: no column by itself.
            for (var pass = 0; pass < 3; pass++)
            {
                var was = (float[])edge.Clone();

                for (var c = 0; c < Across; c++)
                {
                    edge[c] = (was[Math.Max(0, c - 1)] + was[c] * 2 + was[Math.Min(Across - 1, c + 1)]) / 4;
                }
            }

            for (var c = 0; c < Across; c++)
            {
                var bed = float.MinValue;

                for (var s = edge[c] - 2.5f; s <= edge[c]; s += 0.25f)
                {
                    bed = Math.Max(bed, At(ground, c, s));
                }

                // Toward the banks it grows thin whatever lies under it.
                var side = Math.Abs(c / (float)(Across - 1) * 2 - 1);
                Wet[c] = Noise.Clamp01((level + 0.1f - bed) / 0.35f) * Noise.Clamp01((1 - side) / 0.16f);

                for (var r = 0; r <= Bed; r++)
                {
                    var t = r / (float)Bed;
                    Out[r * Across + c] = Noise.Lerp(start, edge[c], t);
                    // It draws down toward the edge, as water does where nothing holds it.
                    High[r * Across + c] = level - 0.28f * t * t * t;
                }

                var top = High[Bed * Across + c];
                var push = 0f;

                for (var r = Bed + 1; r < Rows; r++)
                {
                    var drop = (top - pool + 0.2f) * (float)Math.Pow((r - Bed) / (float)(Rows - 1 - Bed), 1.7);
                    var y = top - drop;
                    var out_ = edge[c] + Leaves * (float)Math.Sqrt(2 * drop / 9.8f);
                    var clear = 1.1f * Noise.Clamp01(drop / 10);

                    while (push < 30 && y > pool + 0.5f && (At(ground, c, out_ + push) > y || At(ground, c, out_ + push + clear) > y))
                    {
                        push += 0.25f;
                    }

                    Out[r * Across + c] = out_ + push;
                    High[r * Across + c] = y;
                }
            }

            // Carried out in one line down, not in steps, and with its neighbours across.
            for (var pass = 0; pass < 8; pass++)
            {
                for (var r = Bed + 2; r < Rows - 1; r++)
                {
                    for (var c = 0; c < Across; c++)
                    {
                        var i = r * Across + c;
                        var beside = (Out[r * Across + Math.Max(0, c - 1)] + Out[r * Across + Math.Min(Across - 1, c + 1)]) / 2;
                        Out[i] = Math.Max(Out[i], (Out[i - Across] + Out[i + Across] + beside * 2) / 4);
                    }
                }
            }

            for (var r = 1; r < Rows; r++)
            {
                for (var c = 0; c < Across; c++)
                {
                    int i = r * Across + c, up = i - Across;
                    float along = Out[i] - Out[up], down = High[up] - High[i];
                    Gone[i] = Gone[up] + (float)Math.Sqrt(along * along + down * down);
                }
            }
        }

        /// <summary>That of the mountain: from the river that comes to its edge.</summary>
        public static Cataract Of(WorldPlan plan)
        {
            Waters.River river = null;
            var near = 60f;

            foreach (var one in plan.Waters.Rivers)
            {
                var far = Vec2.Distance(one.Points[one.Points.Count - 1], Massif.Lip);

                if (far < near)
                {
                    near = far;
                    river = one;
                }
            }

            if (river == null)
            {
                return null;
            }

            var last = river.Points.Count - 1;

            return new Cataract((x, z) => plan.Land.Height(x, z), Massif.Lip, Massif.Foot, river.Points[last], river.Levels[last], river.Widths[last], Massif.PoolLevel);
        }

        /// <summary>Metres to the right of its middle of a column.</summary>
        public float Side(int column) => (column / (float)(Across - 1) * 2 - 1) * Half;

        /// <summary>Whether a place lies out over the edge, where no river runs any more.</summary>
        public bool Over(float x, float z)
        {
            float dx = x - Lip.X, dz = z - Lip.Z;

            if (dx * dx + dz * dz > 45 * 45)
            {
                return false;
            }

            float out_ = dx * Way.X + dz * Way.Z, side = dx * Way.Right.X + dz * Way.Right.Z;

            return Math.Abs(side) < Half + 8 && out_ > Hangs(Math.Max(-Half, Math.Min(Half, side)), Level) - 0.15f;
        }

        public Vec2 Place(int column, float outward) => Lip + Way * outward + Way.Right * Side(column);

        float At(Func<float, float, float> ground, int column, float outward)
        {
            var p = Place(column, outward);

            return ground(p.X, p.Z);
        }

        /// <summary>Metres out from the lip's line at which the curtain hangs at a height; where its edge is, over that.</summary>
        public float Hangs(float side, float y)
        {
            var c = Math.Max(0, Math.Min(Across - 1.001f, (side / Half + 1) * 0.5f * (Across - 1)));
            var column = (int)c;

            return Noise.Lerp(Hangs(column, y), Hangs(column + 1, y), c - column);
        }

        float Hangs(int column, float y)
        {
            int low = Bed, high = Rows - 1;

            if (y >= High[Bed * Across + column])
            {
                return Out[Bed * Across + column];
            }

            while (high - low > 1)
            {
                var middle = (low + high) / 2;

                if (High[middle * Across + column] > y)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            int a = low * Across + column, b = high * Across + column;

            return Noise.Lerp(Out[a], Out[b], Noise.Clamp01((High[a] - y) / Math.Max(0.01f, High[a] - High[b])));
        }

        /// <summary>The model's strands hung on the curtain: each keeps its own shape across, a little before it. What of them lay over the edge is not seen.</summary>
        /// <param name="wide">How many numbers each corner's colour has; the last is how near it is to its strand's edge (1: gone).</param>
        public void Hang(float[] corners, float[] colours, int wide)
        {
            const int across = 5, rows = 56, strand = across * rows;

            if (corners.Length % (strand * 3) != 0)
            {
                return;
            }

            for (var from = 0; from < corners.Length / 3; from += strand)
            {
                var own = 0.15f + 0.9f * ((from / strand * 7) % 11) / 11f;

                for (var row = 0; row < rows; row++)
                {
                    var middle = 0f;

                    for (var k = 0; k < across; k++)
                    {
                        middle += Outward(corners, from + row * across + k) / across;
                    }

                    for (var k = 0; k < across; k++)
                    {
                        var i = from + row * across + k;
                        var p = new Vec2(corners[i * 3], corners[i * 3 + 1]) - Lip;
                        var y = corners[i * 3 + 2];
                        var side = Math.Max(-Half, Math.Min(Half, Vec2.Dot(p, Way.Right)));
                        var falls = Noise.Clamp01((Level - y) / 25);
                        var at = Lip + Way * (Hangs(side, y) + own * falls + (Outward(corners, i) - middle) * falls) + Way.Right * side;

                        // Down by the pool the wall has ledges of its own: the strand leaps over them, it does not go in.
                        for (var n = 0; n < 24 && ground(at.X, at.Z) > y + 0.04f; n++)
                        {
                            at += Way * 0.5f;
                        }

                        corners[i * 3] = at.X;
                        corners[i * 3 + 1] = at.Z;

                        if (wide > 3 && y > Level - 0.9f)
                        {
                            colours[i * wide + 3] = 1;
                        }
                    }
                }
            }
        }

        float Outward(float[] corners, int i) => (corners[i * 3] - Lip.X) * Way.X + (corners[i * 3 + 1] - Lip.Z) * Way.Z;
    }
}
