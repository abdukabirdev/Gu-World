using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>The small life of the mountain, and what drifts in its air.</summary>
    public enum Beast { Cricket, Butterfly, Bee, Fish, Leaf, Petal, Pollen, Bird, Dragonfly, Heron, Kite }

    /// <summary>One small creature's home: what it is, where it keeps to (metres), its size (1 as modelled) and which of its kind's models it wears.</summary>
    public readonly struct BeastHome
    {
        public readonly Beast Kind;
        public readonly V3 At;
        public readonly float Size;
        public readonly int Model;
        /// <summary>Which way it looks, degrees from north (what stands still).</summary>
        public readonly float Turn;

        public BeastHome(Beast kind, V3 at, float size, int model, float turn = 0)
        {
            Turn = turn;
            Kind = kind;
            At = at;
            Size = size;
            Model = model;
        }
    }

    /// <summary>
    /// Who lives where, and when. Everything comes from the place's own numbers, the hour and the sky, so nothing is
    /// kept in a save: the same glade has the same butterflies every fine morning.
    ///
    /// The crickets that glow red in the bamboo at night and the bright flocks with peacocks' tails are the
    /// mountain's own (the novel). How many of each there are, the bees, the dragonflies, the carps, the herons of the
    /// marsh, the kites and the drifting leaves are the game's decision.
    /// </summary>
    public static class Beasts
    {
        public const float CellSize = 32;

        /// <summary>How many models each kind has (Resources/Flora/Life_kind_n).</summary>
        public static int Models(Beast kind)
        {
            switch (kind)
            {
                case Beast.Butterfly: return 6;
                case Beast.Fish: return 4;
                case Beast.Leaf: return 4;
                case Beast.Petal: return 2;
                case Beast.Bird: return 3;
                case Beast.Dragonfly: return 3;
                case Beast.Heron: return 2;
                default: return 1;
            }
        }

        /// <summary>How many of a kind live in a cell of such a wood.</summary>
        public static float Many(Beast kind, Biome biome)
        {
            switch (kind)
            {
                case Beast.Cricket: return biome == Biome.Bamboo ? 16 : biome == Biome.Marsh ? 4 : biome == Biome.Riverbank ? 2.5f : 0;
                case Beast.Butterfly: return biome == Biome.Meadow ? 4 : biome == Biome.Riverbank ? 2 : biome == Biome.Broadleaf || biome == Biome.Maple ? 1.2f : 0;
                case Beast.Bee: return biome == Biome.Meadow ? 3 : 0;
                case Beast.Leaf: return biome == Biome.Maple ? 20 : biome == Biome.Bamboo ? 9 : biome == Biome.Broadleaf ? 7 : 0;
                case Beast.Petal: return biome == Biome.Broadleaf ? 5 : biome == Biome.Meadow ? 3 : 0;
                case Beast.Pollen: return biome == Biome.Meadow ? 26 : biome == Biome.Broadleaf || biome == Biome.PineForest ? 12 : 0;
                case Beast.Dragonfly: return biome == Biome.Marsh ? 3.5f : biome == Biome.Riverbank ? 2 : 0;
                default: return 0;
            }
        }

        /// <summary>The share of a kind that is up and about at this hour under this sky.</summary>
        public static float Awake(Beast kind, float hour, Sky sky)
        {
            var wet = sky == Sky.Rain || sky == Sky.Storm;
            var cold = sky == Sky.Snow;

            switch (kind)
            {
                case Beast.Cricket:
                    // From dusk till before dawn; rain sends them under the leaves.
                    return Between(hour, 19.3f, 20.6f, 28.2f, 29.4f) * (cold ? 0 : wet ? 0.12f : sky == Sky.Fog ? 0.7f : 1);
                case Beast.Butterfly:
                    return Between(hour, 7.5f, 9.5f, 17, 18.6f) * (wet || cold ? 0 : sky == Sky.Fog ? 0.15f : sky == Sky.Cloudy ? 0.6f : 1);
                case Beast.Bee:
                    return Between(hour, 7, 9, 17.5f, 19) * (wet || cold ? 0 : sky == Sky.Fog ? 0.2f : sky == Sky.Cloudy ? 0.7f : 1);
                case Beast.Pollen:
                    return Between(hour, 6.5f, 9, 17.5f, 19.5f) * (sky == Sky.Clear ? 1 : sky == Sky.Cloudy ? 0.4f : 0);
                case Beast.Leaf:
                case Beast.Petal:
                    return cold ? 0.2f : sky == Sky.Storm ? 1 : sky == Sky.Rain ? 0.8f : sky == Sky.Fog ? 0.35f : 0.6f;
                case Beast.Fish:
                    return cold ? 0.3f : 1;
                case Beast.Dragonfly:
                    return Between(hour, 8, 9.8f, 17, 18.6f) * (wet || cold ? 0 : sky == Sky.Fog ? 0.1f : sky == Sky.Cloudy ? 0.7f : 1);
                case Beast.Heron:
                    // They fish from the first light to the last, in the rain too; a storm sends most of them off, the snow all.
                    return Between(hour, 4.4f, 5.6f, 19.8f, 21) * (cold ? 0 : sky == Sky.Storm ? 0.4f : 1);
                case Beast.Kite:
                    return Between(hour, 7.5f, 9.3f, 17, 18.6f) * (sky == Sky.Clear || sky == Sky.Cloudy ? 1 : 0);
                default:
                    return 0;
            }
        }

        // Rises from a to b, holds, falls from c to d (hours; past 24 is the next morning).
        static float Between(float hour, float a, float b, float c, float d)
        {
            if (hour < a && hour + 24 < d + 0.01f)
            {
                hour += 24;
            }

            return hour <= a || hour >= d ? 0 : hour < b ? (hour - a) / (b - a) : hour > c ? (d - hour) / (d - c) : 1;
        }

        /// <summary>All the homes in the cell (cx, cz), whoever is awake.</summary>
        public static void Cell(WorldPlan world, int cx, int cz, List<BeastHome> into)
        {
            var rng = new Rng(cx, cz, 4409);
            var middle = new Vec2((cx + 0.5f) * CellSize, (cz + 0.5f) * CellSize);

            if (Math.Abs(middle.X) > Regions.Edge - 80 || Math.Abs(middle.Z) > Regions.Edge - 80)
            {
                return;
            }

            // The dragonflies last: what was settled before them keeps its place.
            foreach (var kind in swarms)
            {
                // A cell may hold two kinds of wood: every home asks for its own place.
                for (var i = 0; i < 26; i++)
                {
                    var p = new Vec2((cx + rng.Value()) * CellSize, (cz + rng.Value()) * CellSize);
                    var chance = rng.Value();
                    var up = rng.Value();
                    var size = rng.Range(0.8f, 1.25f);
                    var model = (int)(rng.Value() * Models(kind)) % Models(kind);

                    if (chance * 26 > MostOf(kind))
                    {
                        continue;
                    }

                    var height = world.Land.Height(p);
                    var biome = world.Surface.BiomeAt(p, height, world.Land.Slope(p.X, p.Z, 2.5f), world.Land.Moisture(p));

                    if (chance * 26 > Many(kind, biome))
                    {
                        continue;
                    }

                    if (world.Waters.Wet(p, out var level))
                    {
                        height = Math.Max(height, level);
                    }

                    into.Add(new BeastHome(kind, new V3(p.X, height + Up(kind, up), p.Z), size, model));
                }
            }

            if (Massif.On)
            {
                Brooks(world, cx, cz, into);
            }
        }

        static readonly Beast[] swarms = { Beast.Cricket, Beast.Butterfly, Beast.Bee, Beast.Leaf, Beast.Petal, Beast.Pollen, Beast.Dragonfly };

        /// <summary>The small fish of the mountain's streams, where the water is deep enough and does not rush.</summary>
        static void Brooks(WorldPlan world, int cx, int cz, List<BeastHome> into)
        {
            float x0 = cx * CellSize, z0 = cz * CellSize;
            var number = 0;

            foreach (var river in world.Waters.Rivers)
            {
                number++;

                // Nothing is seen in the yellow water of the river at the foot.
                if (river.Def.Id == Massif.Great || !river.Near(x0, z0, CellSize, 0))
                {
                    continue;
                }

                for (var i = 1; i < river.Points.Count; i++)
                {
                    var p = river.Points[i];

                    if (p.X < x0 || p.Z < z0 || p.X >= x0 + CellSize || p.Z >= z0 + CellSize || river.Widths[i] < 2.6f)
                    {
                        continue;
                    }

                    var along = p - river.Points[i - 1];
                    var length = along.Length;
                    var rng = new Rng(i, number, 4413);

                    if (length < 0.1f || (river.Levels[i - 1] - river.Levels[i]) / length > 0.07f || rng.Value() > 0.05f * length)
                    {
                        continue;
                    }

                    // Three or four together.
                    for (var k = 3 + rng.Range(0, 2); k > 0; k--)
                    {
                        var at = p + along * rng.Range(-0.5f, 0.5f) + along.Normalized.Right * (river.Widths[i] * rng.Range(-0.2f, 0.2f));
                        into.Add(new BeastHome(Beast.Fish, new V3(at.X, river.Levels[i] - 0.12f - MountainGround.Deep(river.Widths[i]) * 0.45f, at.Z), rng.Range(0.22f, 0.4f), rng.Range(0, 4)));
                    }
                }
            }
        }

        static float MostOf(Beast kind)
        {
            var most = 0f;

            foreach (Biome biome in Enum.GetValues(typeof(Biome)))
            {
                most = Math.Max(most, Many(kind, biome));
            }

            return most;
        }

        // How high over the ground a home is: leaves and pollen fall from above it.
        static float Up(Beast kind, float share)
        {
            switch (kind)
            {
                case Beast.Cricket: return 0.5f + 2.6f * share * share;
                case Beast.Butterfly: return 0.7f + 1.1f * share;
                case Beast.Bee: return 0.5f + 0.6f * share;
                case Beast.Leaf: return 9.2f;
                case Beast.Petal: return 7.2f;
                case Beast.Pollen: return 1.5f + 3 * share;
                case Beast.Dragonfly: return 0.45f + 1.2f * share;
                default: return 1;
            }
        }

        /// <summary>The fish of a pool, under its surface and off its banks.</summary>
        public static void Pool(int number, Waters.Pool pool, List<BeastHome> into)
        {
            var rng = new Rng(number, 77, 4410);

            if (pool.Radius > 30)
            {
                // The pool under the great fall: its carps keep together, away from where the water strikes.
                var shoal = pool.At;

                for (var i = 0; i < 46; i++)
                {
                    if (Massif.On && i < 24)
                    {
                        // The first three shoals feed on the shelf by the bank one comes to, in clear sight of it.
                        for (var tries = 0; tries < 30; tries++)
                        {
                            var bearing = (new[] { 58f, 24f, 92f }[i / 8] + rng.Range(-4.5f, 4.5f)) * Math.PI / 180;
                            var place = pool.At + new Vec2((float)Math.Sin(bearing), (float)Math.Cos(bearing)) * rng.Range(51f, 56.5f);
                            var deep = pool.Level - Massif.Relief(place.X, place.Z);

                            if (deep > 0.45f)
                            {
                                into.Add(new BeastHome(Beast.Fish, new V3(place.X, pool.Level - Math.Min(deep * 0.45f, rng.Range(0.16f, 0.42f)), place.Z), rng.Range(0.9f, 1.6f), rng.Range(0, 4)));
                                break;
                            }
                        }

                        continue;
                    }

                    for (var tries = 0; i % 8 == 0 && tries < 20; tries++)
                    {
                        var way = rng.Range(0f, 6.283f);
                        shoal = pool.At + new Vec2((float)Math.Cos(way), (float)Math.Sin(way)) * (pool.Radius * 0.74f * (float)Math.Sqrt(rng.Range(0.2f, 1)));

                        if (!Massif.On || Vec2.Distance(shoal, Massif.Foot) > 24)
                        {
                            break;
                        }
                    }

                    var turn = rng.Range(0f, 6.283f);
                    var at = shoal + new Vec2((float)Math.Cos(turn), (float)Math.Sin(turn)) * (5.5f * (float)Math.Sqrt(rng.Value()));
                    into.Add(new BeastHome(Beast.Fish, new V3(at.X, pool.Level - rng.Range(0.16f, 0.5f), at.Z), rng.Range(0.9f, 1.7f), rng.Range(0, 4)));
                }

                return;
            }

            var many = Math.Min(14, 2 + (int)(pool.Radius * 0.5f));

            for (var i = 0; i < many; i++)
            {
                var turn = rng.Range(0f, 6.283f);
                var off = pool.Radius * 0.62f * (float)Math.Sqrt(rng.Value());
                into.Add(new BeastHome(Beast.Fish, new V3(pool.At.X + off * (float)Math.Cos(turn), pool.Level - rng.Range(0.18f, 0.55f), pool.At.Z + off * (float)Math.Sin(turn)), rng.Range(0.7f, 1.5f), (int)(rng.Value() * 3) % 3));
            }
        }

        // ------------------------------------------------------------------ The herons and the kites

        /// <summary>The herons of the black marsh: three families that stand in its shallows, one of them where one comes to the marsh.</summary>
        public static List<BeastHome> Herons(WorldPlan world)
        {
            var into = new List<BeastHome>();
            var rng = new Rng(3, 14, 4414);
            var families = new List<Vec2>();

            // Water to the knee: neither on the peat nor where it is deep.
            bool Shallow(Vec2 p) => Massif.Marsh(p.X, p.Z, world.Land.Height(p)) > 0.3f && Massif.MarshLevel - world.Land.Height(p) is var deep && deep > 0.05f && deep < 0.42f;

            for (var tries = 0; tries < 4000 && families.Count < 3; tries++)
            {
                Vec2 middle;

                if (families.Count == 0)
                {
                    // Before one who comes from the south-west, twenty or thirty steps off.
                    var way = rng.Range(48f, 76f) * Math.PI / 180;
                    middle = new Vec2(5398, 5790) + new Vec2((float)Math.Sin(way), (float)Math.Cos(way)) * rng.Range(17f, 30f);
                }
                else
                {
                    middle = Massif.MarshAt + new Vec2(rng.Range(-0.9f, 0.9f) * Massif.MarshHalfX, rng.Range(-0.9f, 0.9f) * Massif.MarshHalfZ);

                    if (families.Exists(f => Vec2.Distance(f, middle) < 130))
                    {
                        continue;
                    }
                }

                var stand = new List<Vec2>();

                for (var k = 0; k < 60 && stand.Count < 4; k++)
                {
                    var p = middle + new Vec2(rng.Range(-7f, 7f), rng.Range(-7f, 7f));

                    if (Shallow(p) && !stand.Exists(q => Vec2.Distance(q, p) < 2.4f))
                    {
                        stand.Add(p);
                    }
                }

                if (stand.Count < 3)
                {
                    continue;
                }

                families.Add(middle);
                var turn = rng.Range(0f, 360f);

                foreach (var p in stand)
                {
                    into.Add(new BeastHome(Beast.Heron, new V3(p.X, world.Land.Height(p), p.Z), rng.Range(1f, 1.16f), rng.Range(0, 2), turn + rng.Range(-70f, 70f)));
                }
            }

            return into;
        }

        /// <summary>The kites: each circles high over a place of its own.</summary>
        public static List<BeastHome> Kites(WorldPlan world)
        {
            var into = new List<BeastHome>();

            foreach (var (x, z, high) in new[] { (248f, 1144f, 95f), (-3040f, 1080f, 70f), (-9168f, 3620f, 80f), (5608f, 5900f, 110f), (-2340f, 8020f, 160f) })
            {
                into.Add(new BeastHome(Beast.Kite, new V3(x, world.Land.Height(x, z) + high, z), 1.15f + 0.003f * into.Count, 0));
            }

            return into;
        }

        // ------------------------------------------------------------------ The flock

        /// <summary>The hours of a day at which a flock of the bright birds passes over (none in the rain).</summary>
        public static float[] Flocks(int day)
        {
            var rng = new Rng(day, 9, 4411);

            return new[] { rng.Range(7.2f, 11.5f), rng.Range(14f, 18.4f) };
        }

        public static bool FlockWeather(Sky sky) => sky == Sky.Clear || sky == Sky.Cloudy;

        /// <summary>The birds' places in their flock: a ragged wedge, the first in front (x to the side, y up, z ahead; metres).</summary>
        public static List<BeastHome> Flock(int seed)
        {
            var rng = new Rng(seed, 5, 4412);
            var birds = new List<BeastHome>();
            var many = 14 + (int)(rng.Value() * 10);

            for (var i = 0; i < many; i++)
            {
                var row = (i + 1) / 2;
                var side = i % 2 == 0 ? 1 : -1;
                birds.Add(new BeastHome(Beast.Bird, new V3(side * row * 1.9f + rng.Range(-0.7f, 0.7f), rng.Range(-1.6f, 1.6f), -row * 1.7f + rng.Range(-0.8f, 0.8f)), rng.Range(0.9f, 1.2f), i % 3));
            }

            return birds;
        }
    }
}
