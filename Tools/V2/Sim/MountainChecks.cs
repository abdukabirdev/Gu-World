using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;

/// <summary>
/// The bare mountain made in Blender (Core/Gen/Massif): that its heights are read as they were written, that its water
/// lies in its beds and never runs uphill, that nothing stands where it must not, and how long a piece of it takes.
/// `Sim.dll mountain`; with `land` it also paints the picture of the mountain from afar (Resources/Mountain/land.png)
/// by the very rules the ground near by is painted with.
/// </summary>
static class MountainChecks
{
    public static void Run(string repo, Action<bool, string> judge, bool paint)
    {
        void check(bool ok, string what)
        {
            if (ok)
            {
                Console.WriteLine("  ok    " + what);
            }

            judge(ok, what);
        }

        var folder = Path.Combine(repo, "Assets/GuWorld/Resources/Mountain");

        foreach (var name in Massif.Files)
        {
            Massif.Hold(name, File.ReadAllBytes(Path.Combine(folder, name + ".bytes")));
        }

        Massif.On = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var plan = WorldPlan.Get();
        Console.WriteLine("  " + plan.Report() + $"; {clock.Elapsed.TotalSeconds:0.0} s");
        var land = plan.Land;

        // ---- the heights
        check(Math.Abs(Massif.Smooth(112, 1536) - 2235f) < 0.1f, $"the peak is {Massif.Smooth(112, 1536):0.00} m at (112, 1536)");
        check(Math.Abs(Massif.Smooth(-8000, -8000) - 95.06f) < 0.1f && Math.Abs(Massif.Smooth(8000, 8000) - 138.79f) < 0.3f, $"the corners are {Massif.Smooth(-8000, -8000):0.00} and {Massif.Smooth(8000, 8000):0.00} m");
        var rng = new Rng(5);
        double sum = 0, square = 0;
        float most = 0, mostX = 0, mostZ = 0;
        const int many = 200000;

        for (var i = 0; i < many; i++)
        {
            var x = rng.Range(-7900f, 7900f);
            var z = rng.Range(-7900f, 7900f);
            var off = Massif.Relief(x, z) - Massif.Smooth(x, z);
            sum += off;
            square += off * off;

            if (Math.Abs(off) > Math.Abs(most))
            {
                (most, mostX, mostZ) = (off, x, z);
            }
        }

        check(Math.Abs(sum / many) < 0.4 && Math.Abs(most) < 18, $"the near relief keeps the mountain's shape: mean {sum / many:+0.00;-0.00} m, spread {Math.Sqrt(square / many):0.00} m, most {most:0.0} m at ({mostX:0}, {mostZ:0})");
        clock.Restart();
        var keep = 0f;

        for (var i = 0; i < 100000; i++)
        {
            keep += land.Height(rng.Range(-7900f, 7900f), rng.Range(-7900f, 7900f));
        }

        var one = clock.Elapsed.TotalMilliseconds / 100;
        check(one < 12, $"a height costs {one:0.0} µs" + (keep > 0 ? "" : "!"));

        // ---- the tiles: how much height one of them must hold
        var worst = 0f;

        for (var tz = 0; tz < 32; tz++)
        {
            for (var tx = 0; tx < 32; tx++)
            {
                float low = float.MaxValue, high = float.MinValue;

                for (var j = 0; j <= 50; j++)
                {
                    for (var i = 0; i <= 50; i++)
                    {
                        var h = Massif.Smooth(-8000 + tx * 500 + i * 10, -8000 + tz * 500 + j * 10);
                        low = Math.Min(low, h);
                        high = Math.Max(high, h);
                    }
                }

                worst = Math.Max(worst, high - low);
            }
        }

        check(worst < 760, $"the steepest tile of 500 m holds {worst:0} m of height");

        // ---- the water
        foreach (var river in plan.Waters.Rivers)
        {
            float up = 0, dry = 0, over = 0;
            var wrong = "";

            for (var i = 0; i < river.Points.Count; i++)
            {
                if (i > 0)
                {
                    up = Math.Max(up, river.Levels[i] - river.Levels[i - 1]);
                }

                var p = river.Points[i];
                var bed = land.Height(p);

                if (bed > river.Levels[i] - 0.05f)
                {
                    dry++;
                    wrong = wrong == "" ? $" (first at {p.X:0}, {p.Z:0}: bed {bed:0.00}, water {river.Levels[i]:0.00})" : wrong;
                }

                // Water that would stand over its banks: the land three metres and more past the edge lies under it.
                var way = (river.Points[Math.Min(i + 1, river.Points.Count - 1)] - river.Points[Math.Max(i - 1, 0)]).Normalized.Right;

                foreach (var side in new[] { -1, 1 })
                {
                    if (i < river.Points.Count - 4 && land.Height(p + way * (side * (river.Widths[i] * 0.5f + 1.2f))) < river.Levels[i] - 0.02f)
                    {
                        over++;
                    }
                }
            }

            check(up < 0.001f && dry <= river.Points.Count * 0.01f && over <= river.Points.Count * 0.04f,
                $"{river.Def.Name}: {river.Length:0} m, {river.Levels[0]:0} → {river.Levels[river.Levels.Count - 1]:0} m; uphill {up:0.000}, dry {dry}, over the banks {over} of {river.Points.Count * 2}{wrong}");
        }

        check(plan.Waters.Wet(Massif.PoolAt, out var pool) && land.Height(Massif.PoolAt) < pool - 1, $"the pool: water {pool:0.0}, bottom {land.Height(Massif.PoolAt):0.0}");
        var marsh = 0;

        for (var i = 0; i < 20000; i++)
        {
            var p = Massif.MarshAt + new Vec2(rng.Range(-550f, 550f), rng.Range(-340f, 340f));
            marsh += plan.Waters.Wet(p, out var level) && Math.Abs(level - Massif.MarshLevel) < 0.01f ? 1 : 0;
        }

        check(marsh > 1500, $"black water stands on {marsh / 200f:0.0}% of the marsh's square ({marsh / 20000f * 1100 * 680 / 10000:0.0} ha)");

        // ---- what grows and lies
        var kinds = new Dictionary<string, int>();
        var bad = new List<string>();
        var cells = 0;
        var took = System.Diagnostics.Stopwatch.StartNew();
        var spots = new (string name, float x, float z)[] { ("broad", 2797, 1020), ("maple", 2250, 1041), ("low", 6200, -5000), ("fir", 600, 3000), ("fall", 1120, 4540), ("marsh", 4900, 3850), ("river", 5560, 5790), ("grove", 2286, 1069), ("top", 300, 1500), ("west", -1500, -500), ("bai", 1130, 5600) };

        foreach (var (name, x, z) in spots)
        {
            int trees = 0, stones = 0, bushes = 0, area = 0;
            var biomes = new Dictionary<Biome, int>();

            for (var dz = -2; dz <= 2; dz++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    var cx = (int)Math.Floor(x / 64) + dx;
                    var cz = (int)Math.Floor(z / 64) + dz;
                    took.Start();
                    var list = plan.Scatter.Cell(cx, cz);
                    took.Stop();
                    cells++;
                    area++;

                    foreach (var thing in list)
                    {
                        var what = thing.Kind == Strewn.Tree ? Trees.All[thing.Species].Id : thing.Kind == Strewn.Boulder ? Authored.Stones[-2 - thing.Species].Name : Authored.Bushes[-2 - thing.Species].Name;
                        kinds[what] = kinds.TryGetValue(what, out var n) ? n + 1 : 1;
                        trees += thing.Kind == Strewn.Tree ? 1 : 0;
                        stones += thing.Kind == Strewn.Boulder ? 1 : 0;
                        bushes += thing.Kind == Strewn.Shrub ? 1 : 0;

                        if (thing.At.X < cx * 64 || thing.At.X >= cx * 64 + 64 || thing.At.Z < cz * 64 || thing.At.Z >= cz * 64 + 64)
                        {
                            bad.Add($"{what} outside its cell");
                        }

                        if (thing.Kind == Strewn.Tree && (plan.Waters.Wet(thing.At, out _) || Massif.ToVillage(thing.At.X, thing.At.Z) < 0))
                        {
                            bad.Add($"{what} in the water or a village at {thing.At.X:0}, {thing.At.Z:0}");
                        }
                    }

                    var middle = new Vec2(cx * 64 + 32, cz * 64 + 32);
                    var biome = plan.Surface.BiomeAt(middle, land.Height(middle), land.Slope(middle.X, middle.Z), 0);
                    biomes[biome] = biomes.TryGetValue(biome, out var b) ? b + 1 : 1;
                }
            }

            var ha = area * 0.4096f;
            Console.WriteLine($"  {name,-6} {Massif.Smooth(x, z),6:0} m: {trees / ha,5:0} trees, {stones / ha,5:0} stones, {bushes / ha,4:0} bushes a hectare; {string.Join(", ", biomes.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value))}");
        }

        check(bad.Count == 0, bad.Count == 0 ? "nothing stands in the water, in a village or outside its cell" : bad.Count + " stand wrong: " + string.Join("; ", bad.Take(3)));
        check(took.Elapsed.TotalMilliseconds / cells < 25, $"a cell of the woods takes {took.Elapsed.TotalMilliseconds / cells:0.0} ms");
        var again = plan.Scatter.Cell(43, 15);
        var twice = plan.Scatter.Cell(43, 15);
        check(again.Count == twice.Count && again.Zip(twice).All(p => p.First.At.X == p.Second.At.X && p.First.Seed == p.Second.Seed), "the same cell is always the same");
        Console.WriteLine("  " + string.Join(", ", kinds.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value)));

        foreach (var name in Authored.Stones.Select(s => s.Name).Concat(Authored.Bushes.Select(s => s.Name)))
        {
            if (!File.Exists(Path.Combine(repo, "Assets/GuWorld/Resources/Flora", name + ".bytes")))
            {
                check(false, "the model " + name + " is not in Resources/Flora");
            }
        }

        // ---- the whole mountain, one cell of every hundred: how much there is of the great things
        {
            int seen = 0, high = 0, crags = 0, great = 0, trees = 0, stones = 0, bushes = 0;
            var giant = Biomes.KindIndex("great_oak");

            for (var cz = -120; cz < 120; cz += 7)
            {
                for (var cx = -120; cx < 120; cx += 7)
                {
                    seen++;
                    var up = Massif.Smooth((cx + 0.5f) * 64, (cz + 0.5f) * 64);
                    var own = up > 300 && up < 1700;
                    high += own ? 1 : 0;

                    foreach (var thing in MountainWoods.Cell(plan, cx, cz))
                    {
                        if (thing.Kind == Strewn.Tree)
                        {
                            trees++;
                            great += own && thing.Species == giant ? 1 : 0;
                        }
                        else if (thing.Kind == Strewn.Boulder)
                        {
                            stones++;
                            var name = Authored.Stones[-2 - thing.Species].Name;
                            crags += own && (name.StartsWith("Cliff_") || name.StartsWith("Giant_") || name.StartsWith("Pillar_") || name.StartsWith("Arch_")) ? 1 : 0;
                        }
                        else
                        {
                            bushes++;
                        }
                    }
                }
            }

            var km = seen * 0.064f * 0.064f;
            var slopes = high * 0.064f * 0.064f;
            Console.WriteLine($"  over the whole map (by {km:0.0} km2): {trees / km / 100:0} trees, {stones / km / 100:0} stones, {bushes / km / 100:0} bushes a hectare; on the mountain itself ({slopes:0.0} km2) {crags / slopes:0.0} crags and {great / slopes:0.0} giants a square kilometre");
            check(crags / slopes > 3 && crags / slopes < 20 && great / slopes > 1 && great / slopes < 10, "there are crags the size of a house and giant oaks, and not too many");
        }

        // ---- the far shapes of the trees
        var cards = Path.Combine(folder, "cards.bytes");
        var models = new List<TreeModel>();

        foreach (var species in Trees.All)
        {
            foreach (var own in species.Models ?? new TreeModelled[0])
            {
                var model = Authored.Read(File.ReadAllBytes(Path.Combine(repo, "Assets/GuWorld/Resources/Flora", own.Name + ".bytes")), species);
                model.Name = own.Name;
                models.Add(model);
            }
        }

        var packed = Cards.Pack(models);

        if (paint)
        {
            File.WriteAllBytes(cards, packed);
        }

        check(File.Exists(cards) && File.ReadAllBytes(cards).SequenceEqual(packed), $"cards.bytes holds the far shapes of all {models.Count} trees as they are now ({packed.Length / 1024} KB)");
        Cards.Read(packed);
        check(models.All(m => Cards.Of(m.Name)?.Count > 3), $"every tree has its far shape: {models.Average(m => Cards.Of(m.Name).Count):0} corners, {models.Average(m => Cards.Of(m.Name).Faces.Length / 3):0} triangles on the average");

        // ---- the great fall hangs before its wall, not in it
        Massif.Sheet("fall", "QMF1", out var asMade, out _, out _, out _);
        Massif.Fall((x, z) => land.Height(x, z), out var hung, out _, out var shares, out _);
        int inside = 0, insideBefore = 0, under = 0;
        float furthest = 0, atFoot = 0;
        var each = shares.Length / (hung.Length / 3);

        for (var i = 0; i < hung.Length / 3; i++)
        {
            var y = hung[i * 3 + 2];
            var moved = (float)Math.Sqrt(Math.Pow(hung[i * 3] - asMade[i * 3], 2) + Math.Pow(hung[i * 3 + 1] - asMade[i * 3 + 1], 2));
            furthest = Math.Max(furthest, moved);
            atFoot = shares[i * each] > 0.97f ? Math.Max(atFoot, moved) : atFoot;

            if (Massif.LipLevel - y > 3 && y > Massif.PoolLevel + 1)
            {
                under++;
                inside += land.Height(hung[i * 3], hung[i * 3 + 1]) > y + 0.05f ? 1 : 0;
                insideBefore += land.Height(asMade[i * 3], asMade[i * 3 + 1]) > y + 0.05f ? 1 : 0;
            }
        }

        check(under > 1000 && inside == 0 && furthest < 27, $"the great fall hangs before its wall: {inside} of {under} corners in the rock (as made: {insideBefore}), carried out by {furthest:0.0} m at most, {atFoot:0.0} m at its foot");

        // ---- the ground's paint
        var weights = new float[Surface.Layers];
        var tuft = new List<Tuft>();
        clock.Restart();

        for (var i = 0; i < 40000; i++)
        {
            var p = new Vec2(rng.Range(-7900f, 7900f), rng.Range(-7900f, 7900f));
            plan.Surface.Paint(p, Massif.Smooth(p.X, p.Z), 0.2f, weights);

            if (Math.Abs(weights.Sum() - 1) > 0.001f)
            {
                check(false, $"the layers at {p.X:0}, {p.Z:0} add up to {weights.Sum()}");
                break;
            }
        }

        check(clock.Elapsed.TotalMilliseconds / 40 < 15, $"a point's paint costs {clock.Elapsed.TotalMilliseconds / 40:0.0} µs");
        clock.Restart();
        Grass.Plant(plan, 2784, 1008, 24, 2.6f, tuft);
        check(tuft.Count > 60, $"a cell of grass: {tuft.Count} tufts in {clock.Elapsed.TotalMilliseconds:0} ms");

        if (paint)
        {
            Paint(plan, Path.Combine(folder, "land.png"));
        }
    }

    // ------------------------------------------------------------------ The mountain from afar

    /// <summary>The mean colours of the ground's layers (sRGB), in Surface's order, as the terrain shows them.</summary>
    public static readonly int[] Layers = { 0x556233, 0x4A402E, 0x777570, 0x7A6B4F, 0x706D66, 0x6E6A60, 0x435528, 0x685843, 0x3A3327, 0x685843 };
    /// <summary>The crowns' (bamboo, maple, broad, fir, pine, willow, plum).</summary>
    static readonly int[] crowns = { 0x5F7A36, 0x5E7A38, 0x4F6C33, 0x3B5438, 0x48603A, 0x6E8042, 0x587038 };

    static double Linear(int c) => Math.Pow(c / 255.0, 2.2);

    static void Paint(WorldPlan plan, string file)
    {
        const int size = 2048;
        var pixels = new byte[size * size * 3];
        var each = 16000f / size;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wood = 0L;

        Parallel.For(0, size, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 4) }, j =>
        {
            var weights = new float[Surface.Layers];
            var trees = 0;

            for (var i = 0; i < size; i++)
            {
                double r = 0, g = 0, b = 0;

                // Four looks into each pixel, so its patches have soft edges.
                for (var s = 0; s < 4; s++)
                {
                    var x = -8000 + (i + 0.25f + 0.5f * (s & 1)) * each;
                    var z = -8000 + (j + 0.25f + 0.5f * (s >> 1)) * each;
                    var h = Massif.Smooth(x, z);
                    var at = MountainWoods.Look(plan.Waters, x, z, h);
                    MountainGround.Paint(plan.Waters, new Vec2(x, z), h, (float)Math.Tan(at.Steep * Math.PI / 180), weights);
                    double pr = 0, pg = 0, pb = 0;

                    for (var k = 0; k < weights.Length; k++)
                    {
                        pr += Linear(Layers[k] >> 16) * weights[k];
                        pg += Linear(Layers[k] >> 8 & 255) * weights[k];
                        pb += Linear(Layers[k] & 255) * weights[k];
                    }

                    // The crowns over the ground, each pixel of them a little lighter or darker.
                    var cover = Noise.Smooth(0.08f, 0.75f, at.Wood) * (0.52 + 0.42 * at.Thick) * (at.Grove > 0.35f ? 1 : 0.92);

                    if (cover > 0.01)
                    {
                        var c = crowns[at.Most];
                        var light = 0.40 + 0.46 * Noise.Hash01((int)Math.Floor(x / 4), (int)Math.Floor(z / 4), 77);
                        pr += (Linear(c >> 16) * light - pr) * cover;
                        pg += (Linear(c >> 8 & 255) * light - pg) * cover;
                        pb += (Linear(c & 255) * light - pb) * cover;
                        trees++;
                    }

                    // Water: the great river muddy, the brooks dark with white in them, the marsh black.
                    if (plan.Waters.Nearest(new Vec2(x, z), out var to, out _, out var width, out var river) && to < width * 0.5f + 1.5f)
                    {
                        var foot = plan.Waters.Rivers[river].Def.Id == "Foot";
                        (pr, pg, pb) = foot ? (0.20, 0.165, 0.09) : (0.16, 0.20, 0.20);
                    }
                    else if (Vec2.Distance(new Vec2(x, z), Massif.PoolAt) < Massif.PoolRadius)
                    {
                        (pr, pg, pb) = (0.10, 0.16, 0.16);
                    }
                    else if (at.Marsh > 0.05f && h < Massif.MarshLevel)
                    {
                        (pr, pg, pb) = (0.012, 0.014, 0.014);
                    }

                    r += pr / 4;
                    g += pg / 4;
                    b += pb / 4;
                }

                // The picture's first row is its top: the north.
                var o = ((size - 1 - j) * size + i) * 3;
                pixels[o] = Byte(r);
                pixels[o + 1] = Byte(g);
                pixels[o + 2] = Byte(b);
            }

            System.Threading.Interlocked.Add(ref wood, trees);
        });

        Png(file, size, size, pixels);
        Console.WriteLine($"  the mountain from afar: {file}, {new FileInfo(file).Length / 1024} KB, woods on {wood / 4.0 / size / size:0%}, {clock.Elapsed.TotalSeconds:0} s");
    }

    static byte Byte(double linear) => (byte)Math.Max(0, Math.Min(255, Math.Pow(Math.Max(0, linear), 1 / 2.2) * 255 + 0.5));

    static void Png(string file, int width, int height, byte[] rgb)
    {
        using var to = File.Create(file);
        to.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var head = new byte[13];
        BigEndian(head, 0, width);
        BigEndian(head, 4, height);
        head[8] = 8;
        head[9] = 2;
        Chunk(to, "IHDR", head);
        var rows = new byte[(width * 3 + 1) * height];

        for (var y = 0; y < height; y++)
        {
            // Each byte as its difference from the one three before it (filter 1): smaller files.
            var o = y * (width * 3 + 1);
            rows[o] = 1;

            for (var x = 0; x < width * 3; x++)
            {
                rows[o + 1 + x] = (byte)(rgb[y * width * 3 + x] - (x >= 3 ? rgb[y * width * 3 + x - 3] : 0));
            }
        }

        using var packed = new MemoryStream();

        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true))
        {
            z.Write(rows);
        }

        Chunk(to, "IDAT", packed.ToArray());
        Chunk(to, "IEND", new byte[0]);
    }

    static void BigEndian(byte[] into, int at, int value)
    {
        into[at] = (byte)(value >> 24);
        into[at + 1] = (byte)(value >> 16);
        into[at + 2] = (byte)(value >> 8);
        into[at + 3] = (byte)value;
    }

    static readonly uint[] table = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;

        for (var k = 0; k < 8; k++)
        {
            c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }

        return c;
    }).ToArray();

    static void Chunk(Stream to, string name, byte[] data)
    {
        var length = new byte[4];
        BigEndian(length, 0, data.Length);
        to.Write(length);
        var body = System.Text.Encoding.ASCII.GetBytes(name).Concat(data).ToArray();
        to.Write(body);
        var crc = 0xFFFFFFFFu;

        foreach (var b in body)
        {
            crc = table[(crc ^ b) & 255] ^ (crc >> 8);
        }

        var end = new byte[4];
        BigEndian(end, 0, (int)~crc);
        to.Write(end);
    }
}
