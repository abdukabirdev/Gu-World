using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>The small life of the mountain, and what drifts in its air.</summary>
    public enum Beast { Cricket, Butterfly, Bee, Fish, Leaf, Petal, Pollen, Bird }

    /// <summary>One small creature's home: what it is, where it keeps to (metres), its size (1 as modelled) and which of its kind's models it wears.</summary>
    public readonly struct BeastHome
    {
        public readonly Beast Kind;
        public readonly V3 At;
        public readonly float Size;
        public readonly int Model;

        public BeastHome(Beast kind, V3 at, float size, int model)
        {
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
    /// mountain's own (the novel). How many of each there are, the bees, the fish and the drifting leaves are the
    /// game's decision.
    /// </summary>
    public static class Beasts
    {
        public const float CellSize = 32;

        /// <summary>How many models each kind has (Resources/Flora/Life_kind_n).</summary>
        public static int Models(Beast kind)
        {
            switch (kind)
            {
                case Beast.Butterfly: return 5;
                case Beast.Fish: return 3;
                case Beast.Leaf: return 4;
                case Beast.Petal: return 2;
                case Beast.Bird: return 2;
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

            if (Math.Abs(middle.X) > Regions.Half - 80 || Math.Abs(middle.Z) > Regions.Half - 80)
            {
                return;
            }

            for (var kind = Beast.Cricket; kind <= Beast.Pollen; kind++)
            {
                if (kind == Beast.Fish)
                {
                    continue;
                }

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
                default: return 1;
            }
        }

        /// <summary>The fish of a pool, under its surface and off its banks.</summary>
        public static void Pool(int number, Waters.Pool pool, List<BeastHome> into)
        {
            var rng = new Rng(number, 77, 4410);
            var many = Math.Min(14, 2 + (int)(pool.Radius * 0.5f));

            for (var i = 0; i < many; i++)
            {
                var turn = rng.Range(0f, 6.283f);
                var off = pool.Radius * 0.62f * (float)Math.Sqrt(rng.Value());
                into.Add(new BeastHome(Beast.Fish, new V3(pool.At.X + off * (float)Math.Cos(turn), pool.Level - rng.Range(0.18f, 0.55f), pool.At.Z + off * (float)Math.Sin(turn)), rng.Range(0.7f, 1.5f), (int)(rng.Value() * 3) % 3));
            }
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
                birds.Add(new BeastHome(Beast.Bird, new V3(side * row * 1.9f + rng.Range(-0.7f, 0.7f), rng.Range(-1.6f, 1.6f), -row * 1.7f + rng.Range(-0.8f, 0.8f)), rng.Range(0.9f, 1.2f), i % 2));
            }

            return birds;
        }
    }
}
