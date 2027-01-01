using System;
using System.Collections.Generic;

namespace GuWorld.Core.Gen
{
    /// <summary>One tuft of the ground's small growth: where, how turned, how big, and of which kind.</summary>
    public struct Tuft
    {
        public float X, Y, Z;
        public float Yaw;
        public float Scale;
        public int Kind;
        /// <summary>Which of the kind's models (<see cref="Grass.Models"/>).</summary>
        public int Look;
        /// <summary>It lies on the ground and follows its slope (fallen leaves).</summary>
        public bool Lies;
        /// <summary>How far over the ground, metres (one leaf lies on another).</summary>
        public float Lift;
    }

    /// <summary>
    /// The grass and the small things of the ground, planted by cells near the hero: tufts where the
    /// ground is grass (by the surface's own paint, so it matches the ground's texture), tall grass in the
    /// meadows' damp hollows, flowers in patches, on the forest floor ferns, fallen leaves of its own trees
    /// and mushrooms, reeds at the water — none on roads, streets, in water, on rock or under houses.
    /// Deterministic per cell. The models are made by hand (<see cref="Models"/>); the meshes made here
    /// (two-sided blades whose colour darkens to the root) stand in where a model is missing.
    /// </summary>
    public static class Grass
    {
        public const int Tufts = 0, Tall = 1, FlowersWhite = 2, FlowersRed = 3, FlowersYellow = 4, Fern = 5, Reed = 6, FlowersBlue = 7, Litter = 8, Mushroom = 9;
        public const int Kinds = 10;

        /// <summary>The models of each kind (Resources/Flora). Of the grass the first three are low, the others stand to the knee; the fallen leaves are in the order of <see cref="LeavesOf"/>.</summary>
        public static readonly string[][] Models =
        {
            new[] { "Grass_Low", "Grass_Low_B", "Sedge_Hummock", "Grass_Mid", "Grass_Mid_B" },
            new[] { "Grass_Tall", "Grass_Silver" },
            new[] { "Flower_WhiteHeart", "Flower_WhiteHeart_B" },
            new[] { "Flower_Red", "Flower_Pink" },
            new[] { "Flower_Gold" },
            new[] { "Fern_Small", "Fern_Wide", "Fern_Big" },
            new[] { "Reed_Short", "Reed_Tall", "Cattail" },
            new[] { "Flower_Blue", "Flower_Violet" },
            new[] { "Leaves_Maple", "Leaves_Brown", "Leaves_Willow", "Needles", "Twigs" },
            new[] { "Mushroom_Brown", "Mushroom_Red", "Mushroom_Pale" },
        };

        /// <summary>What lies under the trees of a wood.</summary>
        static int LeavesOf(Biome biome)
        {
            switch (biome)
            {
                case Biome.Maple: return 0;
                case Biome.Bamboo:
                case Biome.Riverbank: return 2;
                case Biome.PineForest:
                case Biome.Fir: return 3;
                case Biome.Deadwood: return 4;
                default: return 1;
            }
        }

        static readonly Noise patches = new Noise(8831);

        /// <summary>The tufts of one square cell (`size` metres from its corner), at `density` tufts a square metre where the ground is all grass.</summary>
        public static void Plant(WorldPlan world, float x0, float z0, float size, float density, List<Tuft> into)
        {
            var land = world.Land;
            var weights = new float[Surface.Layers];
            var step = 1 / (float)Math.Sqrt(Math.Max(0.01f, density));
            var columns = Math.Max(1, (int)(size / step));
            var rng = new Rng(Noise.Hash((int)Math.Floor(x0 / size), (int)Math.Floor(z0 / size), 4409));

            if (Massif.On)
            {
                Carpet(world, x0, z0, size, density, into);
            }

            for (var j = 0; j < columns; j++)
            {
                for (var i = 0; i < columns; i++)
                {
                    var x = x0 + (i + rng.Value()) * step;
                    var z = z0 + (j + rng.Value()) * step;
                    var p = new Vec2(x, z);
                    var height = land.Height(x, z);
                    var slope = land.Slope(x, z);

                    if (slope > 0.9f || Massif.On && Dens.Under(x, z))
                    {
                        continue;
                    }

                    var wet = world.Waters.Wet(p, out var level);
                    // On the bare mountain reeds stand only where the water is quiet, not along the falling brooks.
                    var quiet = !Massif.On || Massif.Steep(x, z) < 6;
                    var nearWater = quiet && world.Waters.Nearest(p, out var toWater, out _, out var width, out _) && toWater < width * 0.5f + 3;

                    // Reeds stand in the shallows and at the water's edge; nothing else grows in water.
                    if (wet)
                    {
                        // In the black marsh there are its own, black ones (MountainWoods).
                        if (quiet && level - height < 0.6f && rng.Chance(!Massif.On ? 0.5f : Massif.Marsh(x, z, height) > 0.3f ? 0 : 0.12f))
                        {
                            into.Add(new Tuft { X = x, Y = height, Z = z, Yaw = rng.Range(0f, 360f), Scale = rng.Range(0.8f, 1.3f), Kind = Reed, Look = rng.Range(0, 3) });
                        }

                        continue;
                    }

                    if (world.Roads.Nearest(p, out var toRoad, out _, out var half, out _) && toRoad < half + 0.6f)
                    {
                        continue;
                    }

                    // The surface's paint already keeps grass off streets, yards, rock and the forest floor.
                    var biome = world.Surface.Paint(p, height, slope, weights);

                    var grass = weights[Surface.Grass];
                    var forest = weights[Surface.ForestFloor] + weights[Surface.Moss];

                    // On a den's bare yard a few leaves that the wind brought, and nothing else.
                    if (Massif.On && Dens.Yard(x, z) > 0.3f)
                    {
                        if (rng.Chance(0.045f))
                        {
                            into.Add(new Tuft { X = x, Y = height, Z = z, Yaw = rng.Range(0f, 360f), Scale = rng.Range(0.35f, 0.75f), Kind = Litter, Look = rng.Chance(0.6f) ? 0 : 1, Lies = true });
                        }

                        continue;
                    }

                    if (nearWater && rng.Chance(0.25f))
                    {
                        into.Add(new Tuft { X = x, Y = height, Z = z, Yaw = rng.Range(0f, 360f), Scale = rng.Range(0.7f, 1.1f), Kind = Reed, Look = rng.Range(0, 3) });
                        continue;
                    }

                    if (forest > 0.5f)
                    {
                        Floor(x, height, z, slope, forest, biome, ref rng, into);

                        continue;
                    }

                    // On the bare mountain the paint is a blend everywhere: grass thins with it, it does not vanish.
                    if (!rng.Chance(Massif.On ? grass * (0.65f + 0.35f * grass) + 0.35f * forest : grass * grass))
                    {
                        continue;
                    }

                    // Patches: flowers where the patch noise is high, tall grass where it is low (and damp).
                    var patch = patches.Perlin(x * 0.06f, z * 0.06f);
                    var kind = Tufts;

                    if (patch > 0.38f && rng.Chance(0.35f))
                    {
                        // Each patch in its own colour.
                        var colour = (int)(Math.Abs(patches.Perlin(x * 0.013f + 7, z * 0.013f)) * 9) % 4;
                        kind = colour == 3 ? FlowersBlue : FlowersWhite + colour;
                    }
                    else if (patch < -0.25f && land.Moisture(p) > 0.45f)
                    {
                        kind = Tall;
                    }

                    // Low grass and high in patches of their own; now and then a tuft of the other sort.
                    var look = kind == Tufts ? (patches.Perlin(x * 0.045f - 40, z * 0.045f + 11) + rng.Range(-0.2f, 0.2f) > 0.05f ? 3 + rng.Range(0, 2) : rng.Range(0, 3))
                        : kind == Tall ? (patches.Perlin(x * 0.03f + 60, z * 0.03f) > 0.1f ? 1 : 0) : rng.Range(0, Models[kind].Length);
                    into.Add(new Tuft { X = x, Y = height, Z = z, Yaw = rng.Range(0f, 360f), Scale = rng.Range(0.75f, 1.25f), Kind = kind, Look = look });
                }
            }
        }

        static readonly Flora.TreeLibrary sizes = new Flora.TreeLibrary(1);
        static readonly int maple = Flora.Biomes.KindIndex("young_maple"), oak = Flora.Biomes.KindIndex("young_oak"), plum = Flora.Biomes.KindIndex("wild_plum"), giant = Flora.Biomes.KindIndex("great_oak");

        /// <summary>
        /// The leaves that lie in a carpet under the crowns on the bare mountain: thick and red under the maples that the autumn has
        /// turned (<see cref="Flora.Autumn"/>), thin and brown under the green ones, the broad trees and the plums; thicker toward
        /// the trunk. (The rule is qingmao_life.py's for the autumn; that it holds all the year is the game's own choice: there are no seasons.)
        /// </summary>
        static void Carpet(WorldPlan world, float x0, float z0, float size, float density, List<Tuft> into)
        {
            const float most = 10;
            var share = Noise.Clamp(density / 3.5f, 0.35f, 1.5f);
            int cx0 = (int)Math.Floor((x0 - most) / Scatter.CellSize), cx1 = (int)Math.Floor((x0 + size + most) / Scatter.CellSize);
            int cz0 = (int)Math.Floor((z0 - most) / Scatter.CellSize), cz1 = (int)Math.Floor((z0 + size + most) / Scatter.CellSize);

            for (var cz = cz0; cz <= cz1; cz++)
            {
                for (var cx = cx0; cx <= cx1; cx++)
                {
                    foreach (var tree in world.Scatter.Held(cx, cz))
                    {
                        if (tree.Kind != Strewn.Tree || tree.Height < 3 || (tree.Species != maple && tree.Species != oak && tree.Species != plum && tree.Species != giant))
                        {
                            continue;
                        }

                        var autumn = tree.Species == maple ? Flora.Autumn.Of(sizes.Place(tree, tree.Height > 0 ? Flora.Trees.All[maple].Models[sizes.Choose(tree)].Height : 1).scale) : 0;
                        var red = autumn > 0.3f;
                        // How far its crown reaches, by its height.
                        var crown = Math.Min(8, tree.Height * (tree.Height < 6 ? 0.46f : red ? 0.62f : 0.55f));
                        var wide = crown * 1.25f;

                        if (tree.At.X < x0 - wide || tree.At.Z < z0 - wide || tree.At.X > x0 + size + wide || tree.At.Z > z0 + size + wide)
                        {
                            continue;
                        }

                        var rng = new Rng(tree.Seed, (int)Math.Floor(tree.At.X), 4517);
                        var many = (int)(Math.Min(95, 5 + crown * crown * 2.5f) * (red ? 1 : 0.4f) * share);

                        for (var i = 0; i < many; i++)
                        {
                            var way = rng.Range(0f, 6.2832f);
                            var off = wide * (float)Math.Pow(rng.Value(), 0.62);
                            var tuft = new Tuft
                            {
                                X = tree.At.X + (float)Math.Cos(way) * off, Z = tree.At.Z + (float)Math.Sin(way) * off, Yaw = rng.Range(0f, 360f), Scale = rng.Range(0.62f, 1.02f), Kind = Litter,
                                Look = red || rng.Chance(0.12f) ? 0 : 1, Lies = true, Lift = rng.Range(0.01f, 0.06f),
                            };

                            // Each patch belongs to the cell it lies in, whichever cell its tree stands in.
                            if (tuft.X < x0 || tuft.Z < z0 || tuft.X >= x0 + size || tuft.Z >= z0 + size || Massif.Steep(tuft.X, tuft.Z) > 42 || Dens.Taken(tuft.X, tuft.Z)
                                || world.Waters.Nearest(new Vec2(tuft.X, tuft.Z), out var toWater, out _, out var river, out _) && toWater < river * 0.5f + 0.7f)
                            {
                                continue;
                            }

                            tuft.Y = world.Land.Height(tuft.X, tuft.Z);
                            into.Add(tuft);
                        }
                    }
                }
            }
        }

        /// <summary>One place of the forest floor: ferns in thickets, the leaves its trees have dropped, thin grass where light comes in, a mushroom here and there.</summary>
        static void Floor(float x, float height, float z, float slope, float forest, Biome biome, ref Rng rng, List<Tuft> into)
        {
            var thicket = patches.Perlin(x * 0.045f + 50, z * 0.045f - 20);
            var needles = biome == Biome.PineForest || biome == Biome.Fir;
            var tuft = new Tuft { X = x, Y = height, Z = z, Yaw = rng.Range(0f, 360f) };
            var pick = rng.Value() / forest;
            var ferns = Math.Max(0.015f, 0.10f + 0.42f * thicket);
            var leaves = slope < 0.6f ? (Massif.On ? 0.19f : 0.11f) : 0;
            var grass = (needles ? 0.09f : 0.2f) * Math.Max(0.2f, 1 - 1.6f * thicket) * (Massif.On ? 1.9f : 1);

            if (pick < ferns)
            {
                tuft.Kind = Fern;
                tuft.Look = thicket > 0.18f ? 1 + rng.Range(0, 2) : rng.Range(0, 2);
                tuft.Scale = rng.Range(0.75f, 1.25f);
            }
            else if (pick < ferns + leaves)
            {
                tuft.Kind = Litter;
                tuft.Look = rng.Chance(0.12f) ? 4 : LeavesOf(biome);
                tuft.Scale = rng.Range(0.8f, 1.3f) * (Massif.On ? 0.52f : 1);
                tuft.Lies = true;
            }
            else if (pick < ferns + leaves + grass)
            {
                tuft.Kind = Tufts;
                tuft.Look = rng.Range(0, 3);
                tuft.Scale = rng.Range(0.7f, 1.15f);
            }
            else if (pick < ferns + leaves + grass + 0.006f)
            {
                tuft.Kind = Mushroom;
                tuft.Look = rng.Range(0, 3);
                tuft.Scale = rng.Range(0.8f, 1.5f);
            }
            else
            {
                return;
            }

            into.Add(tuft);
        }

        // ------------------------------------------------------------------ Meshes

        /// <summary>The mesh of a kind of tuft made in code, for when its models are missing (its origin at its root, ~0.3–1.6 m tall).</summary>
        public static MeshData Mesh(int kind)
        {
            var k = new Kit();
            var rng = new Rng(77 + kind);

            switch (kind)
            {
                case Tufts:
                    Blades(k, ref rng, 9, 0.28f, 0.45f, 0.22f, Tint.Hex(0x5E8A3A), Tint.Hex(0xA8C870));
                    break;
                case Tall:
                    Blades(k, ref rng, 12, 0.7f, 1.1f, 0.3f, Tint.Hex(0x4E7A36), Tint.Hex(0xC8C880));
                    break;
                case FlowersWhite:
                case FlowersRed:
                case FlowersYellow:
                case FlowersBlue:
                {
                    Blades(k, ref rng, 6, 0.22f, 0.35f, 0.2f, Tint.Hex(0x5E8A3A), Tint.Hex(0x9AC070));
                    var petal = kind == FlowersWhite ? Tint.Hex(0xF4F0F0) : kind == FlowersRed ? Tint.Hex(0xD84040) : kind == FlowersBlue ? Tint.Hex(0x6078D0) : Tint.Hex(0xF0C840);

                    for (var f = 0; f < 4; f++)
                    {
                        var x = rng.Range(-0.15f, 0.15f);
                        var z = rng.Range(-0.15f, 0.15f);
                        var h = rng.Range(0.35f, 0.5f);
                        Blade(k, new V3(x, 0, z), new V3(x + 0.02f, h, z), 0.012f, Tint.Hex(0x4E7A36), Tint.Hex(0x6E9A46));
                        k.Ball(new V3(x + 0.02f, h + 0.03f, z), 0.05f, 0.6f, 6, 3, petal);
                    }

                    break;
                }
                case Fern:
                    for (var f = 0; f < 7; f++)
                    {
                        var yaw = f * 360f / 7 + rng.Range(-15f, 15f);
                        // An arched frond: up from the root, over, and down to its tip.
                        var tip = new V3((float)Math.Sin(yaw * Math.PI / 180) * 0.7f, 0.12f, (float)Math.Cos(yaw * Math.PI / 180) * 0.7f);
                        var mid = new V3(tip.X * 0.45f, 0.42f, tip.Z * 0.45f);
                        var across = V3.Cross(tip, V3.Up).Normalized * 0.07f;
                        Leaf(k, new V3(0, 0.02f, 0), mid, tip, across, Tint.Hex(0x3E6A2E), Tint.Hex(0x7AA850));
                    }

                    break;
                case Litter:
                    for (var f = 0; f < 9; f++)
                    {
                        var at = new V3(rng.Range(-0.6f, 0.6f), 0.02f, rng.Range(-0.6f, 0.6f));
                        var turn = rng.Range(0f, 6.28f);
                        var to = new V3((float)Math.Sin(turn), 0, (float)Math.Cos(turn)) * 0.09f;
                        Leaf(k, at, at + to * 0.5f + new V3(0, 0.02f, 0), at + to, new V3(to.Z, 0, -to.X) * 0.4f, Tint.Hex(0x7A5A30), Tint.Hex(0xA87A3C));
                    }

                    break;
                case Mushroom:
                    k.Post(0, 0, 0, 0.012f, 0.01f, 0.06f, 5, Tint.Hex(0xD8CCB0));
                    k.Ball(new V3(0, 0.07f, 0), 0.04f, 0.6f, 6, 3, Tint.Hex(0x8A5A34));
                    break;
                default:
                    Blades(k, ref rng, 8, 1.0f, 1.6f, 0.18f, Tint.Hex(0x5A6E3A), Tint.Hex(0xB8A868));

                    for (var c = 0; c < 2; c++)
                    {
                        var x = rng.Range(-0.1f, 0.1f);
                        var z = rng.Range(-0.1f, 0.1f);
                        k.Post(x, 1.1f + c * 0.15f, z, 0.03f, 0.025f, 0.22f, 5, Tint.Hex(0x6A4A2A));
                    }

                    break;
            }

            return k.Mesh;
        }

        static void Blades(Kit k, ref Rng rng, int count, float low, float high, float spread, Tint root, Tint tip)
        {
            for (var b = 0; b < count; b++)
            {
                var foot = new V3(rng.Range(-spread, spread) * 0.4f, 0, rng.Range(-spread, spread) * 0.4f);
                var lean = new V3(rng.Range(-spread, spread), 0, rng.Range(-spread, spread));
                var top = foot + lean + new V3(0, rng.Range(low, high), 0);
                Blade(k, foot, top, rng.Range(0.025f, 0.045f), root, tip);
            }
        }

        /// <summary>A blade: a tapering two-sided strip from a root to a tip, bent a little in the middle.</summary>
        static void Blade(Kit k, V3 root, V3 tip, float width, Tint low, Tint high)
        {
            var along = tip - root;
            var side = V3.Cross(along, V3.Up);
            side = side.Length > 1e-4f ? side.Normalized * width : new V3(width, 0, 0);
            var mid = root + along * 0.55f + new V3(along.X * 0.15f, 0, along.Z * 0.15f);
            var a = root - side;
            var b = root + side;
            var c = mid + side * 0.6f;
            var d = mid - side * 0.6f;
            var midColour = Tint.Mix(low, high, 0.55f);
            k.Quad(a, d, c, b, midColour);
            k.Quad(b, c, d, a, midColour.Times(0.85f));
            k.Triangle(d, tip, c, high);
            k.Triangle(c, tip, d, high.Times(0.85f));
        }

        static void Leaf(Kit k, V3 root, V3 mid, V3 tip, V3 across, Tint low, Tint high)
        {
            k.Quad(root, mid - across, tip, mid + across, Tint.Mix(low, high, 0.5f));
            k.Quad(mid + across, tip, mid - across, root, Tint.Mix(low, high, 0.4f));
        }
    }
}
