using System;
using System.Collections.Generic;
using GuWorld.Core.Gen.Flora;

namespace GuWorld.Core.Gen
{
    /// <summary>
    /// What grows and what lies on the bare mountain (<see cref="Massif"/>): the rules of qingmao_nature.py, by which the
    /// mountain was planted in Blender, with the same patches of the same woods in the same places. Bamboo groves below,
    /// maples, broad woods, firs above them, pines at the tree line and on the rock; willows at the water; stones under
    /// the cliffs, on the scree and along the streams; giants here and there.
    ///
    /// Not as in Blender (the game's own choice): broad woods, thinner, cover the low land round the mountain's foot too,
    /// and the bamboo stands half as thick.
    /// </summary>
    public static class MountainWoods
    {
        public const int Bamboo = 0, Maple = 1, Broad = 2, Fir = 3, Pine = 4, Willow = 5, Plum = 6, Kinds = 7;

        /// <summary>A kind of wood: the heights it lives at (from, thick from, thick to, to), the steepest slope, the size of its patches and their share of the land, its strength.</summary>
        readonly struct Kind
        {
            public readonly string Species;
            public readonly float H0, H1, H2, H3, Slope, Spot, Low, High, Strength;

            public Kind(string species, float h0, float h1, float h2, float h3, float slope, float spot, float low, float high, float strength)
            {
                Species = species;
                H0 = h0;
                H1 = h1;
                H2 = h2;
                H3 = h3;
                Slope = slope;
                Spot = spot;
                Low = low;
                High = high;
                Strength = strength;
            }
        }

        // Low and High: between which values of the patches' noise the wood's share of the land lies (unity_map.py measured them over the whole mountain).
        static readonly Kind[] woods =
        {
            new Kind("spear_bamboo", 480, 580, 1000, 1080, 34, 95, 0.61533f, 0.71827f, 1),
            new Kind("young_maple", 400, 560, 1010, 1100, 36, 60, 0.56269f, 0.63562f, 1),
            new Kind("young_oak", 24, 60, 960, 1060, 36, 80, 0.53871f, 0.60599f, 1),
            new Kind("young_fir", 780, 900, 1260, 1420, 40, 90, 0.56269f, 0.63562f, 1.1f),
            new Kind("young_pine", 640, 900, 1500, 1700, 46, 70, 0.55469f, 0.62524f, 1),
            new Kind("young_willow", 0, 10, 1050, 1150, 34, 30, 0.37462f, 0.44515f, 2.2f),
            new Kind("wild_plum", 450, 560, 1000, 1080, 32, 40, 0.53072f, 0.59694f, 1.5f),
        };

        const float WoodLow = 0.43682f, WoodHigh = 0.49993f;

        /// <summary>The trees stand in clumps, their crowns run into one another; between the clumps there is light and grass.</summary>
        const float ClumpAt = 0.475f;

        /// <summary>Where a clump stands (over <see cref="ClumpAt"/>) and where a glade is, some eighteen metres from the one to the other.</summary>
        public static float Clump(float x, float z) => Patch(x, z, 18, 60, 2);

        /// <summary>The young, the sprouts and the bushes keep to the clumps' rims: in the dark under the old ones and out in the glades there are few.</summary>
        static float Rim(Vec2 p) => Math.Abs(Clump(p.X, p.Z) - ClumpAt) < 0.10f ? 1.8f : 0.35f;

        // ------------------------------------------------------------------ The patches (the very numbers of Blender's)

        static double Chance(int i, int j, int k)
        {
            var v = Math.Sin(i * 127.1 + j * 311.7 + (k + 7) * 74.7) * 43758.5453;

            return v - Math.Floor(v);
        }

        // The net of each finer share of the patches is turned away from the one before: laid all one way they had straight edges, north to south and
        // west to east, and from the air the woods were a camouflage of squares.
        static readonly double[] turnedX = { Math.Cos(0.47), Math.Cos(1.62), Math.Cos(2.71) }, turnedZ = { Math.Sin(0.47), Math.Sin(1.62), Math.Sin(2.71) };

        /// <summary>Soft patches about `size` metres across, 0–1 (noise_at of qingmao_nature.py, its nets turned).</summary>
        public static float Patch(float x, float z, float size, int seed, int shares = 3)
        {
            double sum = 0, all = 0, amp = 1;

            for (var o = 0; o < shares; o++)
            {
                var s = size / (1 << o);
                var k = seed * 10 + o;
                double v = (z * turnedX[o] - x * turnedZ[o]) / s, u = (x * turnedX[o] + z * turnedZ[o]) / s;
                var i = (int)Math.Floor(v);
                var j = (int)Math.Floor(u);
                var b = v - i;
                var a = u - j;
                b = b * b * (3 - 2 * b);
                a = a * a * (3 - 2 * a);
                sum += amp * ((Chance(i, j, k) * (1 - a) + Chance(i, j + 1, k) * a) * (1 - b) + (Chance(i + 1, j, k) * (1 - a) + Chance(i + 1, j + 1, k) * a) * b);
                all += amp;
                amp *= 0.5;
            }

            return (float)(sum / all);
        }

        static float Band(float x, in Kind k) => Noise.Clamp01((x - k.H0) / (k.H1 - k.H0)) * Noise.Clamp01((k.H3 - x) / (k.H3 - k.H2));

        // ------------------------------------------------------------------ A place on the mountain

        /// <summary>What a place is like for whatever would stand there.</summary>
        public struct Place
        {
            public float Height, Steep;
            /// <summary>How much of a wood it is, 0–1, and how near a wood's edge.</summary>
            public float Wood, Edge;
            /// <summary>How much of a wood's floor lies there, 0–1: under the crowns all of it, in the glades between the clumps grass grows.</summary>
            public float Floor;
            /// <summary>How thick the wood stands there (thin on the low land).</summary>
            public float Thick;
            /// <summary>How much of a bamboo grove, 0–1.</summary>
            public float Grove;
            /// <summary>Metres to the water's edge; a large number away from it.</summary>
            public float Water;
            /// <summary>How many times broader than a brook's the strand is there: one by a brook, three to eight along a river of half a kilometre.</summary>
            public float Shore;
            public float Rock, Scree, Green, Wet, Marsh;
            /// <summary>How far the slope looks north, 0–1.</summary>
            public float North;
            /// <summary>Whether anything may stand here at all: not in the water, a village, a cave's mouth, the marsh.</summary>
            public float Keep;
            /// <summary>The kinds' shares.</summary>
            public float Maple, Broad, Fir, Pine, Willow, Plum;

            /// <summary>The kind there is most of.</summary>
            public int Most
            {
                get
                {
                    if (Grove > 0.35f)
                    {
                        return Bamboo;
                    }

                    var best = MountainWoods.Broad;
                    var most = Broad;

                    if (Maple > most) { most = Maple; best = MountainWoods.Maple; }
                    if (Fir > most) { most = Fir; best = MountainWoods.Fir; }
                    if (Pine > most) { most = Pine; best = MountainWoods.Pine; }
                    if (Plum > most) { most = Plum; best = MountainWoods.Plum; }
                    if (Willow > most) { best = MountainWoods.Willow; }

                    return best;
                }
            }
        }

        static float Share(in Kind kind, int number, float x, float z, in Place at)
        {
            var high = Band(at.Height, kind) * Noise.Smooth(kind.Slope + 3, kind.Slope - 5, at.Steep);

            return high <= 0 ? 0 : high * (0.10f + 0.90f * Noise.Smooth(kind.Low, kind.High, Patch(x, z, kind.Spot, 20 + number))) * kind.Strength;
        }

        /// <summary>What a point of the mountain is like. `height`: the ground's there (the smooth mountain's will do).</summary>
        public static Place Look(Waters waters, float x, float z, float height)
        {
            var at = new Place { Height = height, Water = 1000, Shore = 1, Keep = 1 };
            Massif.Rise(x, z, out var east, out var north);
            var rise = (float)Math.Sqrt(east * east + north * north);
            at.Steep = (float)(Math.Atan(rise) * 180 / Math.PI);
            at.North = Noise.Clamp(-north / Math.Max(rise, 0.05f), -1, 1) * 0.5f + 0.5f;
            Massif.Lies(x, z, out at.Rock, out at.Scree, out at.Green, out at.Wet);

            if (waters != null && waters.Nearest(new Vec2(x, z), out var toWater, out _, out var width, out _))
            {
                at.Water = toWater - width * 0.5f;

                if (width > 20 && at.Water < 120)
                {
                    at.Shore = 1 + 5 * Noise.Smooth(20, 200, width) * (0.35f + 1.1f * Patch(x, z, 70, 61, 2));
                }
            }

            var village = Massif.ToVillage(x, z);
            at.Marsh = Massif.Marsh(x, z, height);
            var pool = Vec2.Distance(new Vec2(x, z), Massif.PoolAt + new Vec2(8, 8));

            if (village < 6 || at.Marsh > 0.4f || pool < 70 || Math.Max(Math.Abs(x), Math.Abs(z)) > Massif.Half - 30)
            {
                at.Keep = 0;
            }
            else
            {
                at.Keep = Noise.Smooth(0.6f, 2.8f, at.Water / at.Shore);

                foreach (var cave in Massif.Caves)
                {
                    if (Vec2.Distance(cave, new Vec2(x, z)) < 22)
                    {
                        at.Keep = 0;
                    }
                }

                if (at.Keep > 0 && Dens.Taken(x, z))
                {
                    at.Keep = 0;
                }
            }

            at.Thick = 0.45f + 0.55f * Noise.Smooth(110, 330, height);

            if (at.Keep <= 0 || at.Steep > 47 || height > 1500)
            {
                return at;
            }

            // Here the woods run together for a kilometre, there the meadows do: everywhere alike, a land as wide as this had no places in it.
            // (At 0.34 nineteen squares of 1.5 km in twenty were still half a wood and half a meadow; at 0.60 one in five is the one or the other.)
            var wide = (Patch(x, z, 1500, 3, 2) - 0.5f) * 0.60f;
            at.Wood = Noise.Smooth(WoodLow, WoodHigh, Patch(x, z, 95, 1) + wide) * Noise.Smooth(46, 38, at.Steep) * Noise.Smooth(1450, 1150, height) * Noise.Smooth(12, 42, village) * at.Keep;
            at.Edge = 4 * at.Wood * (1 - at.Wood);

            if (at.Wood <= 0.01f)
            {
                return at;
            }

            at.Grove = Share(woods[Bamboo], Bamboo, x, z, at) * (float)Math.Sqrt(Noise.Smooth(1100, 60, village)) * Noise.Smooth(0.45f, 0.1f, at.Rock);
            at.Maple = Share(woods[Maple], Maple, x, z, at);
            at.Broad = Share(woods[Broad], Broad, x, z, at);
            at.Fir = Share(woods[Fir], Fir, x, z, at) * (0.35f + 0.9f * at.North);
            at.Pine = Share(woods[Pine], Pine, x, z, at) * (0.45f + 1.1f * Noise.Smooth(30, 42, at.Steep));
            var bank = at.Water / (0.5f + 0.5f * at.Shore);
            at.Willow = bank < 15 ? Share(woods[Willow], Willow, x, z, at) * Noise.Smooth(15, 5, bank) : 0;
            at.Plum = Share(woods[Plum], Plum, x, z, at) * (0.25f + Noise.Smooth(260, 60, village));
            at.Floor = at.Grove > 0.35f ? at.Wood : at.Wood * (0.25f + 0.75f * Noise.Smooth(ClumpAt - 0.10f, ClumpAt + 0.02f, Clump(x, z)));

            return at;
        }

        // ------------------------------------------------------------------ Planting

        /// <summary>A model by its height and lean in its kind's list, and how often it is chosen.</summary>
        readonly struct Sort
        {
            public readonly float Height, Lean, Often;

            public Sort(float height, float lean, float often)
            {
                Height = height;
                Lean = lean;
                Often = often;
            }
        }

        // By kind: old, leaning and broken ones among the grown, young, sprouts (the models' own heights, metres).
        static readonly float[] old = { 0, 12.5f, 16.3f, 27.4f, 18.6f, 11.7f, 8.3f };
        static readonly float[] adult = { 0, 8.8f, 11.7f, 16.8f, 15.4f, 9.3f, 6.1f };
        static readonly float[] broken = { 0, 6.1f, 8.2f, 8.8f, 9.5f, 7.5f, 4.6f };
        static readonly float[] brokenLean = { 0, 18, 0, 0, 0, 0, 14 };
        static readonly float[] leaning = { 0, 7.7f, 10.7f, 12.2f, 8.2f, 8.3f, 5.7f };
        static readonly float[] leans = { 0, 33, 32, 25, 44, 39, 42 };
        static readonly float[] young = { 0, 5, 5.6f, 5.4f, 5.7f, 4.7f, 3.8f };
        static readonly float[] sprout = { 0, 1.8f, 2.1f, 1.2f, 1.6f, 1.9f, 1.6f };
        static readonly Sort[] culms = { new Sort(19.8f, 0, 2), new Sort(14.2f, 0, 4), new Sort(13.5f, 21, 1.2f), new Sort(14.6f, 0, 2), new Sort(12.5f, 0, 0.25f), new Sort(5.7f, 0, 1), new Sort(1.4f, 19, 0.8f) };
        static readonly Sort[] dead = { new Sort(3.2f, 0, 1), new Sort(6.4f, 0, 1.2f), new Sort(11, 0, 1.6f), new Sort(12.4f, 0, 0.8f) };
        static readonly Sort[] giants = { new Sort(25.2f, 0, 1), new Sort(19.9f, 0, 1), new Sort(27.2f, 0, 1), new Sort(19.3f, 27, 1) };

        static readonly int[] kindNumbers = Array.ConvertAll(woods, w => Biomes.KindIndex(w.Species));
        static readonly int deadNumber = Biomes.KindIndex("snag"), giantNumber = Biomes.KindIndex("great_oak");

        /// <summary>Bamboo clumps a hectare in a grove (560 in Blender: more than a laptop draws).</summary>
        const float BambooPerHa = 270;

        sealed class Bed
        {
            public Waters Waters;
            public float X0, Z0;
            public readonly List<Instance> Made = new List<Instance>();
            public readonly List<(Vec2 at, float room)> Stands = new List<(Vec2, float)>();

            public bool Free(Vec2 p, float room)
            {
                foreach (var (at, other) in Stands)
                {
                    var need = room + other;

                    if (Vec2.DistanceSquared(at, p) < need * need)
                    {
                        return false;
                    }
                }

                return true;
            }

            /// <summary>
            /// The knots of a grid over the whole map that fall into this cell, each a little off its place: `perHa` of them a
            /// hectare. The same knot is always the same, whichever cell asks.
            /// </summary>
            public IEnumerable<(Vec2 at, Rng rng)> Knots(float perHa, int salt)
            {
                var step = 100 / (float)Math.Sqrt(perHa);
                var i0 = (int)Math.Floor(X0 / step) - 1;
                var i1 = (int)Math.Ceiling((X0 + Scatter.CellSize) / step);
                var j0 = (int)Math.Floor(Z0 / step) - 1;
                var j1 = (int)Math.Ceiling((Z0 + Scatter.CellSize) / step);

                for (var j = j0; j <= j1; j++)
                {
                    for (var i = i0; i <= i1; i++)
                    {
                        var rng = new Rng(i, j, 6100 + salt);
                        var p = new Vec2((i + 0.05f + 0.9f * rng.Value()) * step, (j + 0.05f + 0.9f * rng.Value()) * step);

                        if (p.X >= X0 && p.Z >= Z0 && p.X < X0 + Scatter.CellSize && p.Z < Z0 + Scatter.CellSize)
                        {
                            yield return (p, rng);
                        }
                    }
                }
            }
        }

        static Place Look(Bed bed, Vec2 p) => Look(bed.Waters, p.X, p.Z, Massif.Smooth(p.X, p.Z));

        static float Downhill(Vec2 p)
        {
            Massif.Rise(p.X, p.Z, out var east, out var north);

            return (float)(Math.Atan2(-north, -east) * 180 / Math.PI);
        }

        static void Tree(Bed bed, Vec2 p, ref Rng rng, int species, float height, float lean, float room)
        {
            bed.Stands.Add((p, room));
            bed.Made.Add(new Instance
            {
                Kind = Strewn.Tree, At = p, Yaw = rng.Range(0f, 360f), Scale = 1, Seed = (int)(rng.Next() & 0xFFFFFF), Species = species, Height = height * rng.Range(0.84f, 1.18f), Lean = lean,
                LeanTo = lean > 0 ? Downhill(p) + rng.Range(-25f, 25f) : 0, Crowding = 0.4f, Age = 0.5f,
            });
        }

        static int KindAt(in Place at, ref Rng rng, bool noWillow)
        {
            float P(float w) => w <= 0 ? 0 : w * (float)Math.Sqrt(w);
            var maple = P(at.Maple);
            var broad = P(at.Broad);
            var fir = P(at.Fir);
            var pine = P(at.Pine);
            var willow = noWillow ? 0 : P(at.Willow);
            var plum = P(at.Plum);
            var all = maple + broad + fir + pine + willow + plum;

            if (all <= 1e-5f)
            {
                return -1;
            }

            var roll = rng.Value() * all;

            if ((roll -= maple) < 0) return Maple;
            if ((roll -= broad) < 0) return Broad;
            if ((roll -= fir) < 0) return Fir;
            if ((roll -= pine) < 0) return Pine;
            if ((roll -= willow) < 0) return Willow;

            return Plum;
        }

        static Sort Pick(Sort[] sorts, ref Rng rng)
        {
            var all = 0f;

            foreach (var sort in sorts)
            {
                all += sort.Often;
            }

            var roll = rng.Value() * all;

            foreach (var sort in sorts)
            {
                if ((roll -= sort.Often) < 0)
                {
                    return sort;
                }
            }

            return sorts[0];
        }

        /// <summary>Everything that stands and lies in a cell of 64 metres (any thread; always the same).</summary>
        public static List<Instance> Cell(WorldPlan world, int cx, int cz)
        {
            var bed = new Bed { Waters = world.Waters, X0 = cx * Scatter.CellSize, Z0 = cz * Scatter.CellSize };

            if (Math.Max(Math.Abs(bed.X0 + 32), Math.Abs(bed.Z0 + 32)) > Massif.Half - 32)
            {
                return bed.Made;
            }

            // What was set by hand first: the rest gives way to it.
            Fixed(bed, OfDens());
            Fixed(bed, OfPool(world));

            // From the greatest to the least: the small give way.
            foreach (var (p, r) in bed.Knots(0.11f, 1))
            {
                var rng = r;
                var at = Look(bed, p);
                var good = Noise.Clamp01((at.Height - 420) / 140) * Noise.Clamp01((1150 - at.Height) / 110) * Noise.Smooth(31, 22, at.Steep) * at.Keep;

                if (good > 0.35f && at.Rock < 0.1f && at.Water > 9)
                {
                    var sort = Pick(giants, ref rng);
                    Tree(bed, p, ref rng, giantNumber, sort.Height, sort.Lean, 8);
                }
            }

            Crags(bed);
            Woods(bed);
            Stones(bed);
            Shores(bed, world);
            Bushes(bed);
            Marsh(bed);

            return bed.Made;
        }

        // ------------------------------------------------------------------ The dens

        static Instance[] set;

        /// <summary>The stones, the trees, the vines and the ferns of the dens, as they were set in Blender.</summary>
        static Instance[] OfDens()
        {
            if (set != null)
            {
                return set;
            }

            var all = new List<Instance>();

            foreach (var den in Dens.All)
            {
                foreach (var thing in den.Things)
                {
                    var one = new Instance { At = new Vec2(thing.X, thing.Z), Yaw = (float)(Math.Atan2(2 * (thing.Qw * thing.Qy + thing.Qx * thing.Qz), 1 - 2 * (thing.Qy * thing.Qy + thing.Qx * thing.Qx)) * 180 / Math.PI), Scale = thing.Size, Seed = all.Count * 7919 & 0xFFFFFF, Set = thing };
                    var stone = Array.FindIndex(Authored.Stones, m => m.Name == thing.Name);
                    var bush = stone < 0 ? Array.FindIndex(Authored.Bushes, m => m.Name == thing.Name) : -1;

                    if (stone >= 0)
                    {
                        one.Kind = Strewn.Boulder;
                        one.Species = Forced(stone);
                        one.Scale = Authored.Stones[stone].Width * thing.Size;
                    }
                    else if (bush >= 0)
                    {
                        one.Kind = Strewn.Shrub;
                        one.Species = Forced(bush);
                        one.Scale = Authored.Bushes[bush].Width * thing.Size / 1.7f;
                    }
                    else
                    {
                        one.Kind = Strewn.Tree;
                        one.Species = thing.Name.StartsWith("Dead_") ? deadNumber : kindNumbers[Pine];
                        var models = Trees.All[one.Species].Models;
                        thing.Model = Array.FindIndex(models, m => m.Name == thing.Name);

                        if (thing.Model < 0)
                        {
                            throw new InvalidOperationException("no model for a den's " + thing.Name);
                        }

                        one.Height = models[thing.Model].Height * thing.Size;
                        one.Crowding = 0.4f;
                        one.Age = 0.5f;
                    }

                    all.Add(one);
                }
            }

            return set = all.ToArray();
        }

        static void Fixed(Bed bed, Instance[] things)
        {
            foreach (var one in things)
            {
                if (one.At.X >= bed.X0 && one.At.Z >= bed.Z0 && one.At.X < bed.X0 + Scatter.CellSize && one.At.Z < bed.Z0 + Scatter.CellSize)
                {
                    bed.Made.Add(one);

                    if (one.Kind != Strewn.Shrub)
                    {
                        bed.Stands.Add((one.At, one.Kind == Strewn.Tree ? 2.6f : one.Scale * 0.45f));
                    }
                }
            }
        }

        static void Woods(Bed bed)
        {
            foreach (var (p, r) in bed.Knots(18, 2))
            {
                if (Clump(p.X, p.Z) < ClumpAt)
                {
                    continue;
                }

                var rng = r;
                var at = Look(bed, p);

                if (at.Grove > 0.35f || rng.Value() > at.Wood * (float)Math.Sqrt(Math.Max(0, at.Wood)) * at.Thick || !bed.Free(p, 3.6f))
                {
                    continue;
                }

                var kind = KindAt(at, ref rng, false);

                if (kind > 0)
                {
                    var lean = rng.Chance(0.25f) && leans[kind] > 0;
                    Tree(bed, p, ref rng, kindNumbers[kind], lean ? leaning[kind] * 1.15f : old[kind], lean ? leans[kind] : 0, 3.6f);
                }
            }

            foreach (var (p, r) in bed.Knots(156, 3))
            {
                // Half of the knots lie between the clumps: the land is asked only about the others.
                if (Clump(p.X, p.Z) < ClumpAt)
                {
                    continue;
                }

                var rng = r;
                var at = Look(bed, p);

                if (at.Grove > 0.35f || rng.Value() > at.Wood * at.Thick || !bed.Free(p, 2.1f))
                {
                    continue;
                }

                var kind = KindAt(at, ref rng, false);

                if (kind > 0)
                {
                    var roll = rng.Value() * 8.7f;
                    // The pines of the cliffs lean out over them.
                    var cliff = kind == Pine && (at.Rock > 0.3f || at.Steep > 36);
                    var leans1 = roll > 7.7f ? false : roll > 6.7f || cliff && roll > 2.5f;
                    var height = roll > 8 ? broken[kind] : leans1 ? leaning[kind] : adult[kind];
                    Tree(bed, p, ref rng, kindNumbers[kind], height, roll > 8 ? brokenLean[kind] : leans1 ? leans[kind] : 0, 2.1f);
                }
            }

            foreach (var (p, r) in bed.Knots(BambooPerHa, 4))
            {
                var rng = r;

                // Most of the mountain has no grove: ask the land only where a knot would stand.
                if (rng.Value() > 0.92f)
                {
                    continue;
                }

                var at = Look(bed, p);

                if (at.Grove <= 0.35f || at.Wood < 0.3f || !bed.Free(p, 0.9f))
                {
                    continue;
                }

                var sort = Pick(culms, ref rng);
                Tree(bed, p, ref rng, kindNumbers[Bamboo], sort.Height, sort.Lean, 0.95f);
            }

            foreach (var (p, r) in bed.Knots(70, 5))
            {
                var rng = r;
                var at = Look(bed, p);

                if (at.Grove > 0.35f || rng.Value() > (0.55f * at.Wood * Rim(p) + 0.8f * at.Edge) * at.Thick || !bed.Free(p, 1.15f))
                {
                    continue;
                }

                var kind = KindAt(at, ref rng, false);

                if (kind > 0)
                {
                    Tree(bed, p, ref rng, kindNumbers[kind], young[kind], 0, 1.15f);
                }
            }

            foreach (var (p, r) in bed.Knots(46, 6))
            {
                var rng = r;
                var at = Look(bed, p);

                if (rng.Value() > (0.4f * at.Wood * Rim(p) + 0.9f * at.Edge) * at.Thick || !bed.Free(p, 0.55f))
                {
                    continue;
                }

                var kind = KindAt(at, ref rng, true);

                if (kind > 0)
                {
                    Tree(bed, p, ref rng, kindNumbers[kind], sprout[kind], 0, 0.55f);
                }
            }

            foreach (var (p, r) in bed.Knots(5, 7))
            {
                var rng = r;
                var at = Look(bed, p);

                if (rng.Value() > at.Wood * at.Thick || !bed.Free(p, 1.4f))
                {
                    continue;
                }

                var sort = Pick(dead, ref rng);
                Tree(bed, p, ref rng, deadNumber, sort.Height, sort.Lean, 1.4f);
            }
        }

        // ------------------------------------------------------------------ Stones

        static int[] Of(params string[] names) => Array.ConvertAll(names, name => Array.FindIndex(Authored.Stones, m => m.Name == name));

        static readonly int[] cliffs = Of("Cliff_Low", "Giant_Dome", "Cliff_Steps", "Pillar_Bundle", "Giant_Crag", "Cliff_Overhang", "Giant_Whale", "Arch_Small", "Cliff_Tower", "Pillar_Lean", "Cliff_Wall", "Pillar_Tall", "Arch_Great");
        static readonly int[] big = Of("Angular_Big", "Split_Half", "Split_Three", "Slab_Table", "Slab_Tilted", "Mossy_Hill", "Split_Gate", "Pillar_Needle", "Slab_Stack");
        static readonly int[] middle = Of("Angular_Block", "Angular_Shard", "Slab_Wide", "Split_Egg", "Angular_Wedge", "Angular_Big");
        static readonly int[] small = Of("Angular_Wedge", "Slab_Small", "Angular_Block");
        static readonly int[] mossy = Of("Mossy_Round", "Mossy_Trio", "Mossy_Small", "Mossy_Flat");
        static readonly int[] hills = Of("Mossy_Hill");
        static readonly int[] rolled = Of("River_Small", "River_Flat", "River_Egg", "River_Pair", "River_Big");
        static readonly int[] strewn = Of("Gravel_Patch", "Pebble_Patch", "Pebble_Sparse");

        static void Stone(Bed bed, Vec2 p, ref Rng rng, int model, float size, bool stands = true)
        {
            var width = Authored.Stones[model].Width * size;

            // Where it is steeper than loose stones lie, none lies: it stood there on its rim, with its dark underside to be seen.
            if (width < 7 && Steeper(p, Math.Max(0.5f, width * 0.5f)))
            {
                return;
            }

            if (stands)
            {
                bed.Stands.Add((p, width * 0.45f));
            }

            bed.Made.Add(new Instance { Kind = Strewn.Boulder, At = p, Yaw = rng.Range(0f, 360f), Scale = width, Seed = (int)(rng.Next() & 0xFFFFFF), Species = Forced(model) });
        }

        static bool Steeper(Vec2 p, float r)
        {
            float east = Massif.Relief(p.X + r, p.Z) - Massif.Relief(p.X - r, p.Z), north = Massif.Relief(p.X, p.Z + r) - Massif.Relief(p.X, p.Z - r);

            return east * east + north * north > 0.9f * 0.9f * 4 * r * r;
        }

        /// <summary>A stone or a bush that must be one model and no other carries it so in its species.</summary>
        public static int Forced(int model) => -2 - model;

        /// <summary>How near the foot of a cliff: bare rock above on the slope.</summary>
        static float FootOf(Vec2 p, in Place at)
        {
            if (at.Rock > 0.45f || at.Steep < 2)
            {
                return 0;
            }

            Massif.Rise(p.X, p.Z, out var east, out var north);
            var rise = Math.Max(1e-4f, (float)Math.Sqrt(east * east + north * north));
            Massif.Lies(p.X + east / rise * 14, p.Z + north / rise * 14, out var near, out _, out _, out _);
            Massif.Lies(p.X + east / rise * 30, p.Z + north / rise * 30, out var far, out _, out _, out _);

            return Noise.Smooth(0.12f, 0.6f, Math.Max(near, far * 0.8f)) * Noise.Smooth(39, 30, at.Steep);
        }

        /// <summary>The stones as big as houses: under the cliffs, no two within a hundred metres.</summary>
        static void Crags(Bed bed)
        {
            foreach (var (p, r) in bed.Knots(4.2f, 11))
            {
                var rng = r;
                var at = Look(bed, p);
                var good = Noise.Clamp01(FootOf(p, at) * 1.2f + 0.06f * Noise.Smooth(0.2f, 0.6f, at.Scree)) * Noise.Smooth(33, 24, at.Steep) * at.Keep;

                if (rng.Value() < good * 0.7f && at.Water > 6 && bed.Free(p, 5))
                {
                    Stone(bed, p, ref rng, rng.Pick(cliffs), rng.Range(0.88f, 1.1f));
                }
            }
        }

        static void Stones(Bed bed)
        {
            foreach (var (p, r) in bed.Knots(2.6f, 12))
            {
                var rng = r;
                var at = Look(bed, p);
                var good = Loose(p, at);

                if (rng.Value() < good * at.Keep)
                {
                    Put(big, rng.Range(0.75f, 1.2f));
                }
                else if (rng.Value() < 0.4f * Damp(at) * at.Wood)
                {
                    Put(hills, rng.Range(0.8f, 1.15f));
                }

                void Put(int[] of, float size)
                {
                    var model = rng.Pick(of);

                    if (bed.Free(p, Authored.Stones[model].Width * size * 0.45f))
                    {
                        Stone(bed, p, ref rng, model, size);
                    }
                }
            }

            foreach (var (p, r) in bed.Knots(24, 13))
            {
                var rng = r;
                var at = Look(bed, p);

                if (at.Keep <= 0)
                {
                    continue;
                }

                var roll = rng.Value();
                var good = Noise.Clamp01(Loose(p, at) + 0.10f) * 0.62f;
                var moss = Damp(at) * 0.65f;
                var of = roll < good ? middle : roll < good + moss ? mossy : null;

                if (of == null)
                {
                    continue;
                }

                var model = rng.Pick(of);
                var size = rng.Range(0.7f, 1.3f);

                if (bed.Free(p, Authored.Stones[model].Width * size * 0.45f))
                {
                    Stone(bed, p, ref rng, model, size);
                }
            }

            foreach (var (p, r) in bed.Knots(46, 14))
            {
                var rng = r;
                var at = Look(bed, p);

                if (rng.Value() < Noise.Clamp01(Loose(p, at) * 1.2f + 0.14f + 0.3f * at.Scree) * at.Keep && bed.Free(p, 0.35f))
                {
                    Stone(bed, p, ref rng, rng.Pick(small), rng.Range(0.6f, 1.15f), false);
                }
            }
        }

        static readonly int[] wetBig = Of("Angular_Big", "Angular_Block", "Mossy_Hill", "Slab_Tilted"), wetDeep = Of("Angular_Big", "Angular_Block", "Angular_Shard", "Angular_Wedge", "River_Big", "Slab_Tilted"), splash = Of("Angular_Big", "Angular_Block");
        static Instance[] pool;

        /// <summary>The wet stones of the pool under the great fall, after extras() of qingmao_nature.py: rolled ones and great ones round its edge, more on its bed, the greatest where the water strikes.</summary>
        static Instance[] OfPool(WorldPlan world)
        {
            if (pool != null)
            {
                return pool;
            }

            var all = new List<Instance>();
            var rng = new Rng(77, 3, 7417);
            const float level = Massif.PoolLevel;
            float Ground(Vec2 p) => world.Land.Height(p.X, p.Z);

            void Set(int model, Vec2 p, float y, float size)
            {
                var yaw = rng.Range(0f, 360f);
                var half = yaw * Math.PI / 360;
                all.Add(new Instance
                {
                    Kind = Strewn.Boulder, At = p, Yaw = yaw, Scale = Authored.Stones[model].Width * size, Seed = all.Count * 104729 & 0xFFFFFF, Species = Forced(model),
                    Set = new Fixture { Name = Authored.Stones[model].Name, X = p.X, Y = y, Z = p.Z, Qy = (float)Math.Sin(half), Qw = (float)Math.Cos(half), Size = size },
                });
            }

            void Ring(int[] of, int count, float r0, float r1, float s0, float s1, float dip)
            {
                for (var i = 0; i < count; i++)
                {
                    var way = rng.Range(0f, 6.2832f);
                    var p = Massif.PoolAt + new Vec2((float)Math.Cos(way), (float)Math.Sin(way)) * rng.Range(r0, r1);
                    var model = rng.Pick(of);
                    var size = rng.Range(s0, s1);
                    var ground = Ground(p);
                    float tall = size * Authored.Stones[model].Height, half = size * Authored.Stones[model].Width * 0.45f;
                    var low = Math.Min(Math.Min(Ground(p + new Vec2(half, 0)), Ground(p - new Vec2(half, 0))), Math.Min(Ground(p + new Vec2(0, half)), Ground(p - new Vec2(0, half))));
                    // It lies on what is under its lower side, a part of it in the ground.
                    var y = Math.Min(ground, low + 0.35f * half) - dip * tall;

                    // On a sheer wall no stone lies; deep down in the pool nobody sees one.
                    if (Vec2.Distance(p, Massif.Foot) < 7 || ground > level + 9 || ground - low > half * 1.3f || y + tall < level - 3.4f)
                    {
                        continue;
                    }

                    Set(model, p, y, size);
                }
            }

            Ring(rolled, 420, 48, 68, 0.6f, 1.6f, 0.28f);
            Ring(wetBig, 46, 50, 70, 0.7f, 1.5f, 0.28f);
            Ring(wetDeep, 54, 10, 50, 0.9f, 1.7f, 0.2f);

            for (var i = 0; i < 40; i++)
            {
                // Heaped, not set round like a fence: now close together, now a gap, the greater ones nearer.
                var way = (i + rng.Range(-1.3f, 1.3f)) * 6.2832f / 40;
                var off = rng.Value();
                var p = Massif.Foot + new Vec2((float)Math.Cos(way), (float)Math.Sin(way)) * (7.5f + 12 * off * off);

                // Those heaped where the water strikes reach out of it; what bears them is lost in the foam.
                if (Ground(p) < level + 2)
                {
                    Set(rng.Pick(splash), p, Math.Max(Ground(p) - 0.3f, level - rng.Range(0.35f, 1.0f)), rng.Range(0.7f, 1.2f) * (1.45f - 0.6f * off));
                }
            }

            return pool = all.ToArray();
        }

        static float Loose(Vec2 p, in Place at) => Noise.Clamp01(FootOf(p, at) + 0.35f * Noise.Smooth(0.35f, 0.8f, at.Scree) + 0.05f * at.Wood) * Noise.Smooth(40, 32, at.Steep);

        static float Damp(in Place at) => Noise.Clamp01(Noise.Smooth(14, 1, at.Water) * 0.7f + 0.6f * at.Wood * at.North + 0.3f * at.Wet) * at.Keep;

        /// <summary>Rolled stones and gravel in the streams' beds and on their banks.</summary>
        static void Shores(Bed bed, WorldPlan world)
        {
            var number = 0;

            foreach (var river in world.Waters.Rivers)
            {
                number++;
                // A river's stones lie up to a score of metres from its middle, those of a broad one as far off as its banks are: the points they belong to count too.
                var broad = Math.Max(river.Def.WidthFrom, river.Def.WidthTo) > 100;
                var reach = broad ? river.Widest * 0.5f + 22 : 26;

                if (!river.Near(bed.X0, bed.Z0, Scatter.CellSize, reach))
                {
                    continue;
                }

                for (var i = 1; i < river.Points.Count; i++)
                {
                    var point = river.Points[i];

                    if (point.X < bed.X0 - reach || point.Z < bed.Z0 - reach || point.X >= bed.X0 + Scatter.CellSize + reach || point.Z >= bed.Z0 + Scatter.CellSize + reach)
                    {
                        continue;
                    }

                    var rng = new Rng(i, number, 7411);
                    var half = river.Widths[i] * 0.5f;
                    var along = (point - river.Points[i - 1]).Normalized;
                    var brook = river.Widths[i] < 7;
                    // A middling stream has stones all over its bed as well, not two rows along its banks.
                    var stream = brook || river.Widths[i] < 24;
                    // White water runs over more and greater stones.
                    var rush = Noise.Clamp01((river.Levels[i - 1] - river.Levels[i]) / 1.2f);
                    // They lie in heaps with bare stretches between, a score of metres from one to the next.
                    var heap = Noise.Lerp(Noise.Hash01(i / 5, number, 7411), Noise.Hash01(i / 5 + 1, number, 7411), Noise.Smooth(0, 1, i % 5 / 5f));
                    var many = (int)Math.Round((brook ? 4 + 4 * rush : 5) * (0.3f + 1.7f * Noise.Smooth(0.30f, 0.75f, heap)));

                    for (var k = 0; k < many; k++)
                    {
                        var side = rng.Chance(0.5f) ? 1 : -1;
                        var off = stream ? side * half * rng.Range(0.05f, 1.05f) + side * rng.Range(0f, 1.6f) * rng.Value() : broad ? side * (half + rng.Range(-4f, 18f)) : side * (half * rng.Range(0.9f, 1) + rng.Range(0f, 3.5f));
                        var p = point + along * rng.Range(-2f, 2f) + along.Right * off;
                        var roll = rng.Value();
                        var inBed = Math.Abs(off) < half;
                        int model;

                        if (roll < 0.16f && !inBed)
                        {
                            model = rng.Pick(strewn);
                        }
                        else
                        {
                            roll = rng.Value() - 0.16f * rush;
                            model = rolled[roll > 0.55f ? 0 : roll > 0.3f ? 1 : roll > 0.12f ? 2 : roll > 0.05f ? 3 : 4];
                        }

                        var size = rng.Range(0.7f, 1.3f);

                        if (p.X >= bed.X0 && p.Z >= bed.Z0 && p.X < bed.X0 + Scatter.CellSize && p.Z < bed.Z0 + Scatter.CellSize)
                        {
                            Stone(bed, p, ref rng, model, size, false);
                        }
                        else
                        {
                            // The numbers it would have taken: the next stone must not depend on which cell asks.
                            rng.Next();
                            rng.Next();
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Bushes

        static readonly int reed = Array.FindIndex(Authored.Bushes, m => m.Name == "Reed_Black");

        static void Bushes(Bed bed)
        {
            foreach (var (p, r) in bed.Knots(95, 21))
            {
                var rng = r;
                var at = Look(bed, p);
                var good = (0.22f * at.Wood * Rim(p) + 0.75f * at.Edge + 0.35f * Noise.Smooth(14, 1, at.Water)) * at.Keep * Noise.Smooth(43, 35, at.Steep) * Noise.Smooth(0.5f, 0.15f, at.Rock);

                if (rng.Value() < good && bed.Free(p, 0.7f))
                {
                    // The low bushes stand open, the tall ones under the trees' edge.
                    var model = rng.Range(0, Authored.OwnBushes);
                    Bush(bed, p, ref rng, model, rng.Range(0.75f, 1.2f));
                }
            }

            if (Math.Abs(bed.X0 + 32 - Massif.MarshAt.X) > 660 || Math.Abs(bed.Z0 + 32 - Massif.MarshAt.Z) > 430 || reed < 0)
            {
                return;
            }

            foreach (var (p, r) in bed.Knots(420, 22))
            {
                var rng = r;
                var height = Massif.Relief(p.X, p.Z);
                var marsh = Massif.Marsh(p.X, p.Z, height);
                var deep = Massif.MarshLevel - height;

                // Black reeds at the black water's edge, in stands.
                if (marsh > 0.05f && deep < 0.55f && deep > -0.5f && Patch(p.X, p.Z, 26, 77) + 0.25f * rng.Value() > 0.6f)
                {
                    Bush(bed, p, ref rng, reed, rng.Range(0.75f, 1.25f));
                }
            }
        }

        static readonly int sedge = Array.FindIndex(Authored.Bushes, m => m.Name == "Sedge_Hummock"), mound = Array.FindIndex(Authored.Bushes, m => m.Name == "Moss_Mound");
        static readonly int hummock = Array.FindIndex(Authored.Bushes, m => m.Name == "Marsh_Hummock_1"), sunken = Array.FindIndex(Authored.Bushes, m => m.Name == "Marsh_Snag_1");

        /// <summary>The black marsh: hummocks of sedge and mounds of moss on its peat, and the trees that died in it, standing in the water.</summary>
        static void Marsh(Bed bed)
        {
            if (Math.Abs(bed.X0 + 32 - Massif.MarshAt.X) > 660 || Math.Abs(bed.Z0 + 32 - Massif.MarshAt.Z) > 430)
            {
                return;
            }

            foreach (var (p, r) in bed.Knots(2.6f, 25))
            {
                var rng = r;
                var height = Massif.Relief(p.X, p.Z);

                if (Massif.Marsh(p.X, p.Z, height) > 0.05f && height > Massif.MarshLevel - 0.9f && rng.Chance(0.8f) && bed.Free(p, 1))
                {
                    var sort = Pick(dead, ref rng);
                    Tree(bed, p, ref rng, deadNumber, sort.Height, sort.Lean, 1);
                }
            }

            // Out in the shallow water hummocks of peat stand close, in fields, with channels between them; and trunks that fell long ago lie in it.
            foreach (var (p, r) in bed.Knots(1400, 26))
            {
                var rng = r;
                var deep = Massif.MarshLevel - Massif.Relief(p.X, p.Z);

                if (deep > 0.03f && deep < 0.8f && Massif.InMarsh(p.X, p.Z) && Patch(p.X, p.Z, 17, 79) + 0.12f * rng.Value() > 0.53f && bed.Free(p, 0.4f))
                {
                    Bush(bed, p, ref rng, hummock + rng.Range(0, 4), rng.Range(0.7f, 1.05f));
                }
            }

            foreach (var (p, r) in bed.Knots(40, 27))
            {
                var rng = r;
                var deep = Massif.MarshLevel - Massif.Relief(p.X, p.Z);

                if (deep > 0.12f && deep < 1.6f && Massif.InMarsh(p.X, p.Z) && bed.Free(p, 1.5f))
                {
                    Bush(bed, p, ref rng, sunken + rng.Range(0, 2), rng.Range(0.8f, 1.25f));
                }
            }

            foreach (var (p, r) in bed.Knots(330, 23))
            {
                var rng = r;
                var height = Massif.Relief(p.X, p.Z);
                var over = height - Massif.MarshLevel;

                // At the water's edge and just over it, in tussocks.
                if (over > -0.2f && over < 1.5f && Massif.Marsh(p.X, p.Z, height) > 0.05f && Patch(p.X, p.Z, 19, 78) + 0.3f * rng.Value() > 0.60f + 0.10f * Math.Max(0, over))
                {
                    Bush(bed, p, ref rng, sedge, rng.Range(0.9f, 2.1f));
                }
            }

            foreach (var (p, r) in bed.Knots(70, 24))
            {
                var rng = r;
                var height = Massif.Relief(p.X, p.Z);
                var over = height - Massif.MarshLevel;

                if (over > -0.02f && over < 1.5f && Massif.Marsh(p.X, p.Z, height) > 0.05f && rng.Chance(0.3f))
                {
                    Bush(bed, p, ref rng, mound, rng.Range(1f, 2.6f));
                }
            }
        }

        static void Bush(Bed bed, Vec2 p, ref Rng rng, int model, float size)
        {
            // A bush's scale is a share of its width (see Forest.Modelled).
            bed.Made.Add(new Instance { Kind = Strewn.Shrub, At = p, Yaw = rng.Range(0f, 360f), Scale = Authored.Bushes[model].Width * size / 1.7f, Seed = (int)(rng.Next() & 0xFFFFFF), Species = Forced(model) });
        }
    }
}
