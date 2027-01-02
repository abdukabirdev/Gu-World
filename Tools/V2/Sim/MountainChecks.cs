using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;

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
        float edge = Massif.Half, within = edge - 100;
        // The places as their maker measured them (places.json of the map's own folder): the file is read right, and the right way round.
        // (The villages' own ground is drawn out into shelves since, by Benches: these are places the shelves do not reach.)
        var measured = new (string name, float x, float z, float high)[] { ("the summit", -3040, 1080, 2306), ("the fall's lip", Massif.Lip.X, Massif.Lip.Z, 535.5f), ("the marsh", Massif.MarshAt.X, Massif.MarshAt.Z, 166.3f) };
        check(measured.All(m => Math.Abs(Massif.Smooth(m.x, m.z) - m.high) < 0.6f), $"the map of {edge * 2 / 1000:0} x {edge * 2 / 1000:0} km, a height every {Massif.Cell:0.#} m: " + string.Join(", ", measured.Select(m => $"{m.name} {Massif.Smooth(m.x, m.z):0.0} m")));

        // ---- the clans' places: four and a half times as large as the glades of 300, 220 and 180 m were, and level enough to build on
        var glades = new[] { 300f, 220f, 180f };

        foreach (var (clan, n) in Benches.Clans.Select((c, n) => (c, n)))
        {
            double steep = 0, open = 0, asked = 0, gentle = 0;

            for (var x = -clan.Along; x <= clan.Along; x += 14)
            {
                for (var z = -clan.Along; z <= clan.Along; z += 14)
                {
                    float px = clan.At.X + x, pz = clan.At.Z + z;

                    if (clan.Share(px, pz) < 0.8f)
                    {
                        var s = Massif.Steep(px, pz);
                        (steep, asked, gentle, open) = (steep + s, asked + 1, gentle + (s < 12 ? 1 : 0), open + (Massif.ToVillage(px, pz) < 0 ? 1 : 0));
                    }
                }
            }

            var times = clan.Area / (Math.PI * glades[n] * glades[n]);
            check(times > 4 && times < 5 && steep / asked < 6 && gentle / asked > 0.93 && open / asked > 0.85, $"the place of {clan.Name}: {clan.Area / 1e6:0.00} km2, {times:0.0} times what it was; within four fifths of its rim {steep / asked:0.0} degrees in the mean, {100 * gentle / asked:0} % flatter than twelve, {100 * open / asked:0} % open");
        }
        var rng = new Rng(5);
        double sum = 0, square = 0;
        float most = 0, mostX = 0, mostZ = 0;
        const int many = 200000;

        for (var i = 0; i < many; i++)
        {
            var x = rng.Range(-within, within);
            var z = rng.Range(-within, within);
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
            keep += land.Height(rng.Range(-within, within), rng.Range(-within, within));
        }

        var one = clock.Elapsed.TotalMilliseconds / 100;
        check(one < 12, $"a height costs {one:0.0} µs" + (keep > 0 ? "" : "!"));

        // ---- the tiles: how much height one of them must hold
        var worst = 0f;
        var tiles = (int)Math.Round(edge * 2 / 500);

        for (var tz = 0; tz < tiles; tz++)
        {
            for (var tx = 0; tx < tiles; tx++)
            {
                float low = float.MaxValue, high = float.MinValue;

                for (var j = 0; j <= 50; j++)
                {
                    for (var i = 0; i <= 50; i++)
                    {
                        var h = Massif.Smooth(-edge + tx * 500 + i * 10, -edge + tz * 500 + j * 10);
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

                // A brook's course ends out in the river it runs into: there, and where its bank goes down into that one's, it has none of its own.
                if (plan.Waters.Nearest(p, out var into, out _, out var broad, out var whose) && plan.Waters.Rivers[whose] != river && into < broad * 0.5f
                    || i + 40 > river.Points.Count && river.Points.Skip(i).Take(5 + (int)(river.Widths[i] / 4)).Any(q => plan.Waters.Nearest(q, out var far, out _, out var wide, out var of) && plan.Waters.Rivers[of] != river && far < wide * 0.5f))
                {
                    continue;
                }

                var bed = land.Height(p);

                if (bed > river.Levels[i] - 0.05f)
                {
                    dry++;
                    wrong = wrong == "" ? $" (first at {p.X:0}, {p.Z:0}: bed {bed:0.00}, water {river.Levels[i]:0.00})" : wrong;
                }

                // Water that would end in the air: the land under the edge of the river's face lies lower than it.
                var way = (river.Points[Math.Min(i + 1, river.Points.Count - 1)] - river.Points[Math.Max(i - 1, 0)]).Normalized.Right;

                foreach (var side in new[] { -1, 1 })
                {
                    if (i < river.Points.Count - 4 && land.Height(p + way * (side * (river.Widths[i] * 0.5f + Shapes.Beyond(river.Widths[i])))) < river.Levels[i] - 0.02f)
                    {
                        over++;
                    }
                }
            }

            check(up < 0.001f && dry <= river.Points.Count * 0.01f && over <= river.Points.Count * 0.04f,
                $"{river.Def.Name}: {river.Length:0} m, {river.Levels[0]:0} → {river.Levels[river.Levels.Count - 1]:0} m; uphill {up:0.000}, dry {dry}, over the banks {over} of {river.Points.Count * 2}{wrong}");
        }

        // ---- the great river: half a kilometre of nothing but water
        var dragon = plan.Waters.Rivers.Find(r => r.Def.Id == Massif.Great);

        if (dragon != null)
        {
            int drowned = 0, seen = 0, lost = 0;
            var which = "";

            for (var i = 60; i < dragon.Points.Count; i += 97)
            {
                foreach (var off in new[] { -0.9f, -0.5f, 0, 0.5f, 0.9f })
                {
                    var right = (dragon.Points[i] - dragon.Points[i - 1]).Normalized.Right;
                    var p = dragon.Points[i] + right * (off * dragon.Widths[i] * 0.5f);

                    if (Math.Max(Math.Abs(p.X), Math.Abs(p.Z)) > Massif.Half - 70)
                    {
                        continue;
                    }

                    // From every part of it its own water is the nearest.
                    lost += plan.Waters.Nearest(p, out _, out var level, out _, out var of) && plan.Waters.Rivers[of] == dragon && Math.Abs(level - dragon.Levels[i]) < 1 ? 0 : 1;

                    foreach (var thing in MountainWoods.Cell(plan, (int)Math.Floor(p.X / Scatter.CellSize), (int)Math.Floor(p.Z / Scatter.CellSize)))
                    {
                        if (thing.Kind == Strewn.Boulder)
                        {
                            continue;
                        }

                        seen++;

                        if (plan.Waters.Nearest(thing.At, out var to, out _, out var wide, out _) && to < wide * 0.5f - 0.5f)
                        {
                            drowned++;
                            which = $"; the first: {thing.Kind} at {thing.At.X:0}, {thing.At.Z:0}";
                        }
                    }
                }
            }

            check(drowned == 0 && lost == 0, $"the great river ({dragon.Widths.Min():0}…{dragon.Widths.Max():0} m broad): {drowned} of {seen} things that grow stand in its water{which}; {lost} places of it do not know it");
        }

        check(plan.Waters.Steps.Count > 0, $"{plan.Waters.Steps.Count} small falls: " + string.Join(", ", plan.Waters.Steps.Select(f => $"{f.Top - f.Bottom:0} m at {f.Foot.X:0}, {f.Foot.Z:0}")));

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
        // Places of every sort: the slope woods, the maples, the foot, the firs, the great fall, the marsh, the yellow river, a grove by a brook, the top, the eagle's fall, the plain.
        var spots = new (string name, float x, float z)[] { ("broad", -502, 385), ("maple", -96, 2768), ("low", 7649, 1011), ("fir", -2200, 2100), ("fall", -2320, 8060), ("marsh", 5508, 5850), ("river", -11604, -10832), ("grove", -466, 413), ("top", -2900, 1250), ("west", 11887, -1306), ("bai", -2640, 8470), ("plain", -7844, 7132) };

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

                        // The trees that died in the black marsh stand in its water.
                        var drowned = Massif.Marsh(thing.At.X, thing.At.Z, land.Height(thing.At)) > 0.04f && Trees.All[Math.Max(0, thing.Species)].Id == "snag";

                        if (thing.Kind == Strewn.Tree && !drowned && (plan.Waters.Wet(thing.At, out _) || Massif.ToVillage(thing.At.X, thing.At.Z) < 0))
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
        var again = plan.Scatter.Cell(-8, 6);
        var twice = plan.Scatter.Cell(-8, 6);
        check(again.Count == twice.Count && again.Zip(twice).All(p => p.First.At.X == p.Second.At.X && p.First.Seed == p.Second.Seed), "the same cell is always the same");
        Console.WriteLine("  " + string.Join(", ", kinds.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value)));

        foreach (var name in Authored.Stones.Select(s => s.Name).Concat(Authored.Bushes.Select(s => s.Name)))
        {
            if (!File.Exists(Path.Combine(repo, "Assets/GuWorld/Resources/Flora", name + ".bytes")))
            {
                check(false, "the model " + name + " is not in Resources/Flora");
            }
        }

        // ---- the whole mountain, one cell of every fifty: how much there is of the great things
        {
            int seen = 0, high = 0, crags = 0, great = 0, trees = 0, stones = 0, bushes = 0;
            var giant = Biomes.KindIndex("great_oak");

            // As many cells whatever the map's size; the great things are so rare that a thousand cells would find two.
            int last = (int)(edge / 64) - 5, by = Math.Max(1, last * 2 / 70);

            for (var cz = -last; cz < last; cz += by)
            {
                for (var cx = -last; cx < last; cx += by)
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
        var curtain = Cataract.Of(plan);
        Massif.Fall(curtain, out var hung, out _, out var shares, out _);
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

        check(under > 1000 && inside == 0 && furthest < 34, $"the great fall hangs before its wall: {inside} of {under} corners in the rock (as made: {insideBefore}), carried out by {furthest:0.0} m at most, {atFoot:0.0} m at its foot");

        // ---- its water goes on from the river over the edge, and no rock stands before it
        int buried = 0, deep = curtain.Wet.Count(w => w > 0.5f);

        for (var i = Cataract.Across * (Cataract.Bed + 1); i < curtain.Out.Length; i++)
        {
            var at = curtain.Place(i % Cataract.Across, curtain.Out[i]);
            buried += curtain.High[i] > Massif.PoolLevel + 0.5f && land.Height(at.X, at.Z) > curtain.High[i] ? 1 : 0;
        }

        check(buried == 0 && deep >= 12, $"the river goes over its edge in one curtain: {deep} of {Cataract.Across} columns run deep, {buried} corners lie in the rock");

        Lives(plan, check);

        // ---- the ground's paint
        var weights = new float[Surface.Layers];
        var tuft = new List<Tuft>();
        clock.Restart();

        for (var i = 0; i < 40000; i++)
        {
            var p = new Vec2(rng.Range(-within, within), rng.Range(-within, within));
            plan.Surface.Paint(p, Massif.Smooth(p.X, p.Z), 0.2f, weights);

            if (Math.Abs(weights.Sum() - 1) > 0.001f)
            {
                check(false, $"the layers at {p.X:0}, {p.Z:0} add up to {weights.Sum()}");
                break;
            }
        }

        check(clock.Elapsed.TotalMilliseconds / 40 < 15, $"a point's paint costs {clock.Elapsed.TotalMilliseconds / 40:0.0} µs");
        clock.Restart();
        Grass.Plant(plan, -96, 2760, 24, 2.6f, tuft);
        check(tuft.Count > 60, $"a cell of grass: {tuft.Count} tufts in {clock.Elapsed.TotalMilliseconds:0} ms");

        if (paint)
        {
            Paint(plan, Path.Combine(folder, "land.png"), Path.Combine(folder, "land_year.png"), Path.Combine(folder, "rock.png"));
        }
    }

    // ------------------------------------------------------------------ The dens, the animals, the leaves

    /// <summary>How far a place is from the nearest face of a shape (both in the shape's own space).</summary>
    static float FromFaces(MeshData shape, V3 at)
    {
        static float Dot(V3 x, V3 y) => x.X * y.X + x.Y * y.Y + x.Z * y.Z;
        V3 Corner(int i) => new V3(shape.Positions[i * 3], shape.Positions[i * 3 + 1], shape.Positions[i * 3 + 2]);
        // The nearest place of an edge.
        static float Along(V3 p, V3 a, V3 b)
        {
            var way = b - a;

            return (p - (a + way * Math.Clamp(Dot(p - a, way) / Math.Max(1e-9f, Dot(way, way)), 0, 1))).Length;
        }

        var best = float.MaxValue;

        for (var i = 0; i < shape.Triangles.Count; i += 3)
        {
            V3 a = Corner(shape.Triangles[i]), b = Corner(shape.Triangles[i + 1]), c = Corner(shape.Triangles[i + 2]);
            best = Math.Min(best, Math.Min(Along(at, a, b), Math.Min(Along(at, b, c), Along(at, c, a))));
            // Or the face itself, where the place stands over it.
            V3 u = b - a, v = c - a, w = at - a;
            float uu = Dot(u, u), uv = Dot(u, v), vv = Dot(v, v), wu = Dot(w, u), wv = Dot(w, v), all = uu * vv - uv * uv;

            if (all > 1e-9f)
            {
                float s = (vv * wu - uv * wv) / all, t = (uu * wv - uv * wu) / all;

                if (s >= 0 && t >= 0 && s + t <= 1)
                {
                    best = Math.Min(best, (at - (a + u * s + v * t)).Length);
                }
            }
        }

        return best;
    }

    /// <summary>Looks at a rock from a place, as many looks as asked: how many of them meet it, and how many of these meet a face from behind (it is not drawn: one sees through it). What the ground hides does not count.</summary>
    static (int met, int behind) Looks(MeshData rock, V3 eye, int many, Func<V3, bool> buried)
    {
        var p = rock.Positions;
        var t = rock.Triangles;
        V3 At(int k) => new V3(p[t[k] * 3], p[t[k] * 3 + 1], p[t[k] * 3 + 2]);
        int met = 0, behind = 0;
        var rng = new Rng(5, 7, 11);

        for (var n = 0; n < many; n++)
        {
            var i0 = rng.Range(0, t.Count / 3) * 3;
            var way = (At(i0) + At(i0 + 1) + At(i0 + 2)) * (1 / 3f) - eye;
            var best = float.MaxValue;
            var front = true;

            for (var i = 0; i < t.Count; i += 3)
            {
                V3 a = At(i), u = At(i + 1) - a, v = At(i + 2) - a;
                var normal = V3.Cross(u, v);
                var det = V3.Dot(normal, way);

                if (Math.Abs(det) < 1e-9f)
                {
                    continue;
                }

                var far = V3.Dot(normal, a - eye) / det;

                if (far <= 1e-4f || far >= best)
                {
                    continue;
                }

                var hit = eye + way * far - a;
                float uu = V3.Dot(u, u), uv = V3.Dot(u, v), vv = V3.Dot(v, v), hu = V3.Dot(hit, u), hv = V3.Dot(hit, v), below = uv * uv - uu * vv;
                float s = (uv * hv - vv * hu) / below, r = (uv * hu - uu * hv) / below;

                if (s >= 0 && r >= 0 && s + r <= 1)
                {
                    best = far;
                    front = det < 0;
                }
            }

            if (best == float.MaxValue || Enumerable.Range(1, 40).Any(k => buried(eye + way * (best * k / 41))))
            {
                continue;
            }

            met++;
            behind += front ? 0 : 1;
        }

        return (met, behind);
    }

    /// <summary>What was set or settled on the mountain stands right: the wolf dens, the herons, the kites, the fish, the leaves under the maples; and where to go to see them.</summary>
    static void Lives(WorldPlan plan, Action<bool, string> check)
    {
        var land = plan.Land;
        static float Turn(float dx, float dz) => (float)((Math.Atan2(dx, dz) * 180 / Math.PI + 360) % 360);
        static string See(float x, float z, float ground, V3 at) => $"{x:0.0} {z:0.0} {Turn(at.X - x, at.Z - z):0} {Math.Atan2(at.Y - ground - 1.7, Math.Sqrt(Math.Pow(at.X - x, 2) + Math.Pow(at.Z - z, 2))) * 180 / Math.PI:0}";

        // ---- the dens
        check(Dens.All.Length == 3, $"{Dens.All.Length} wolf dens");

        foreach (var den in Dens.All)
        {
            // The way from the yard into the hollow is a way one walks: no step, no wall.
            float steepest = 0;

            for (var d = 2f; d < 20; d += 0.5f)
            {
                var a = den.Out(d, 0);
                var b = den.Out(d + 0.5f, 0);
                steepest = Math.Max(steepest, Math.Abs(land.Height(a.X, a.Z) - land.Height(b.X, b.Z)) / 0.5f);
            }

            int floating = 0, lost = 0, covered = 0;

            foreach (var thing in den.Things.Concat(den.Bones))
            {
                den.Into(thing.X, thing.Z, out var d, out var l);
                var off = thing.Y - den.Height(d, l);
                // Vines hang; the rest stands or lies.
                floating += !thing.Name.StartsWith("Vine_") && !thing.Name.StartsWith("Roots_") && !thing.Name.StartsWith("Ivy") && off > 0.6f && den.Rock(d, l) < 0.1f ? 1 : 0;
                covered += den.Bones.Contains(thing) && off < -0.6f ? 1 : 0;
                lost += thing.Name.StartsWith("Den_") || Authored.Stones.Any(m => m.Name == thing.Name) || Authored.Bushes.Any(m => m.Name == thing.Name) || Trees.All.Any(t => (t.Models ?? new TreeModelled[0]).Any(m => m.Name == thing.Name)) ? 0 : 1;
            }

            // Nothing of the wood stands on its yard.
            var on = 0;

            for (var cz = (int)Math.Floor((den.At.Z - 60) / 64); cz <= (int)Math.Floor((den.At.Z + 60) / 64); cz++)
            {
                for (var cx = (int)Math.Floor((den.At.X - 60) / 64); cx <= (int)Math.Floor((den.At.X + 60) / 64); cx++)
                {
                    on += plan.Scatter.Cell(cx, cz).Count(t => t.Set == null && Dens.Taken(t.At.X, t.At.Z));
                }
            }

            var eye = den.Out(21.2f, 1.3f);
            var hollow = den.Out(Den.Mouth, 0);
            // From the yard, from above, from the mouth: the rock is seen from its face, not from behind.
            V3 Own(float d, float l, float up) => new V3(den.Out(d, l).X - den.At.X, den.Height(d, l) - den.Ground + up, den.Out(d, l).Z - den.At.Z);

            bool Buried(V3 at)
            {
                den.Into(den.At.X + at.X, den.At.Z + at.Z, out var d, out var l);

                return at.Y + den.Ground < den.Height(d, l) - 0.05f;
            }

            foreach (var rock in new[] { den.Cave, den.Far })
            {
                var many = rock == den.Far ? 240 : 80;
                var (yardMet, yardBehind) = Looks(rock, Own(21.2f, 1.3f, 1.7f), many, Buried);
                var (highMet, highBehind) = Looks(rock, new V3(0, 70, 0), many, Buried);
                var (inMet, inBehind) = Looks(rock, Own(10.3f, 0, 1.2f), many, Buried);
                check(yardBehind <= many / 40 && highBehind <= many / 40 && inBehind <= many / 40, $"  its rock of {rock.TriangleCount} faces seen from behind: {yardBehind} of {yardMet} looks from the yard, {highBehind} of {highMet} from above, {inBehind} of {inMet} from its mouth");
            }

            // Vines hang on the rock, not in the air before it (they did, as far as two metres off).
            var hang = den.Things.Where(t => t.Name.StartsWith("Vine_") || t.Name.StartsWith("Ivy_")).Select(t => FromFaces(den.Cave, new V3(t.X - den.At.X, t.Y - den.Ground, t.Z - den.At.Z))).ToList();
            check(hang.Count > 0 && hang.Max() < 0.45f, $"  {hang.Count} vines and ivies on its rock, the farthest {hang.DefaultIfEmpty(0).Max():0.00} m from it");

            // The dark begins at the mouth and is whole within; the yard lies in the light.
            check(den.Dark(3, 0) > 0.8f && den.Dark(17, 0) < 0.05f, $"  dark under the rock: {string.Join(" ", new[] { -2f, 0, 3, 6, 9, 11, 13, 15, 17, 20 }.Select(d => $"{d:0}:{den.Dark(d, 0):0.00}"))}");
            check(steepest < 0.9f && lost == 0 && on == 0, $"the den at {den.At.X:0}, {den.At.Z:0}: {den.Things.Count} things, {den.Bones.Count} on its yard ({floating} in the air, {covered} buried, {lost} of no model, {on} strangers), the steepest step of its way in {steepest:0.00}; see {See(eye.X, eye.Z, land.Height(eye), new V3(hollow.X, land.Height(hollow) + 1.7f, hollow.Z))}");
        }

        // ---- the herons and the kites
        var herons = Beasts.Herons(plan);
        check(herons.Count >= 9 && herons.All(h => Massif.MarshLevel - h.At.Y is var deep && deep > 0.04f && deep < 0.43f), $"{herons.Count} herons stand in the shallows: " + string.Join("; ", herons.Where((h, i) => i == 0 || (h.At - herons[i - 1].At).Length > 60).Select(h => $"{h.At.X:0}, {h.At.Z:0}")));
        check(Beasts.Kites(plan).All(k => k.At.Y > land.Height(k.At.X, k.At.Z) + 60), "the kites fly high over their places");

        // ---- the fish
        for (var i = 0; i < plan.Waters.Pools.Count; i++)
        {
            var pool = plan.Waters.Pools[i];
            var fish = new List<BeastHome>();
            Beasts.Pool(i, pool, fish);
            var dry = fish.Count(f => land.Height(f.At.X, f.At.Z) > f.At.Y - 0.1f);
            check(dry <= fish.Count / 8, $"pool {i}: {dry} of {fish.Count} fish lie on its bed");

            if (pool.Radius > 30)
            {
                // The shoal nearest to a dry place one can stand on.
                var best = (far: 99f, text: "");

                for (var way = 0; way < 360; way += 4)
                {
                    for (var off = pool.Radius - 12; off < pool.Radius + 12; off += 1)
                    {
                        var p = pool.At + new Vec2((float)Math.Sin(way * Math.PI / 180), (float)Math.Cos(way * Math.PI / 180)) * off;
                        var ground = land.Height(p);

                        // Where one stands dry, or just wets one's feet.
                        if (ground < pool.Level - 0.1f || ground > pool.Level + 3 || Massif.Steep(p.X, p.Z) > 30)
                        {
                            continue;
                        }

                        foreach (var shoal in fish)
                        {
                            var far = Vec2.Distance(p, new Vec2(shoal.At.X, shoal.At.Z));

                            if (far < best.far)
                            {
                                best = (far, See(p.X, p.Z, ground, shoal.At));
                            }
                        }
                    }
                }

                check(best.far < 12, $"a shoal of carps {best.far:0} m from the bank; see {best.text}");
                // Its bed, as the shader that leaves the deep unpainted needs to know it; its stones.
                var bed = new[] { 0, 10, 20, 30, 40, 46, 52, 58 }.Select(off => (off, deep: Enumerable.Range(0, 24).Average(k => pool.Level - land.Height(pool.At + new Vec2((float)Math.Sin(k * Math.PI / 12), (float)Math.Cos(k * Math.PI / 12)) * off)))).ToArray();
                var stones = new List<Instance>();

                for (var cz = (int)Math.Floor((pool.At.Z - 80) / 64); cz <= (int)Math.Floor((pool.At.Z + 80) / 64); cz++)
                {
                    for (var cx = (int)Math.Floor((pool.At.X - 80) / 64); cx <= (int)Math.Floor((pool.At.X + 80) / 64); cx++)
                    {
                        stones.AddRange(plan.Scatter.Cell(cx, cz).Where(s => s.Kind == Strewn.Boulder && s.Set != null));
                    }
                }

                float Tall(Instance s) => Authored.Stones.First(m => m.Name == s.Set.Name).Height * s.Set.Size;
                var buried = stones.Count(s => s.Set.Y + Tall(s) < land.Height(s.At) + 0.08f);
                check(stones.Count > 250 && buried < stones.Count / 12, $"{stones.Count} stones set about the pool, {buried} of them buried, {stones.Count(s => s.Set.Y + Tall(s) > pool.Level)} reach out of the water; its bed: {string.Join(" ", bed.Select(b => $"{b.off}:{b.deep:0.0}"))}");
            }
        }

        var streams = new List<BeastHome>();
        // The cells the streams run through, some four hundred of them evenly.
        var runs = plan.Waters.Rivers.SelectMany(r => r.Points).Select(p => ((int)Math.Floor(p.X / Beasts.CellSize), (int)Math.Floor(p.Z / Beasts.CellSize))).Distinct().ToList();

        foreach (var (cx, cz) in runs.Where((_, i) => i % Math.Max(1, runs.Count / 400) == 0))
        {
            var homes = new List<BeastHome>();
            Beasts.Cell(plan, cx, cz, homes);
            streams.AddRange(homes.Where(h => h.Kind == Beast.Fish));
        }

        var aground = streams.Count(f => land.Height(f.At.X, f.At.Z) > f.At.Y);
        check(streams.Count > 40 && aground <= streams.Count / 10, $"{streams.Count} small fish in the streams, {aground} of them on the bed");

        foreach (var f in streams.Where((f, i) => i % Math.Max(1, streams.Count / 6) == 0))
        {
            plan.Waters.Nearest(new Vec2(f.At.X, f.At.Z), out _, out var level, out var width, out _);
            Console.WriteLine($"    a fish at {f.At.X:0.0}, {f.At.Z:0.0}, {level - f.At.Y:0.00} m deep, {f.At.Y - land.Height(f.At.X, f.At.Z):0.00} m over the bed, in a stream {width:0.0} m wide");
        }

        // ---- the leaves
        int maple = Biomes.KindIndex("young_maple"), oak = Biomes.KindIndex("young_oak");
        var woods = new List<(int maples, int oaks, float x, float z)>();

        for (var cz = -20; cz < 130; cz += 1)
        {
            for (var cx = -60; cx < 40; cx += 1)
            {
                float x = cx * 64 + 32, z = cz * 64 + 32;

                if (Massif.Steep(x, z) > 13)
                {
                    continue;
                }

                var cell = plan.Scatter.Cell(cx, cz);
                woods.Add((cell.Count(t => t.Kind == Strewn.Tree && t.Species == maple && t.Height > 5), cell.Count(t => t.Kind == Strewn.Tree && t.Species == oak), x, z));
            }
        }

        foreach (var w in woods.OrderByDescending(w => w.maples).Take(4))
        {
            var carpet = new List<Tuft>();
            Grass.Plant(plan, w.x - 12, w.z - 12, 24, 2.6f, carpet);
            Console.WriteLine($"    maples: {w.maples} (oaks {w.oaks}) about {w.x:0}, {w.z:0}; {carpet.Count(t => t.Kind == Grass.Litter)} patches of leaves of {carpet.Count} tufts in 24 m");
        }

        var most = woods.OrderByDescending(w => w.maples).First();
        var under = new List<Tuft>();
        Grass.Plant(plan, most.x - 12, most.z - 12, 24, 2.6f, under);
        check(most.maples > 4 && under.Count(t => t.Kind == Grass.Litter && t.Look == 0) > 40, $"under the maples lie their leaves: {under.Count(t => t.Kind == Grass.Litter && t.Look == 0)} red patches in 24 m");
    }

    // ------------------------------------------------------------------ The mountain from afar

    /// <summary>The mean colours of the ground's layers (sRGB), in Surface's order, as the terrain shows them.</summary>
    public static readonly int[] Layers = { 0x556233, 0x4A402E, 0x777570, 0x7A6B4F, 0x706D66, 0x6E6A60, 0x435528, 0x685843, 0x3A3327, 0x685843 };
    /// <summary>The crowns' (bamboo, maple, broad, fir, pine, willow, plum).</summary>
    static readonly int[] crowns = { 0x5F7A36, 0x5E7A38, 0x4F6C33, 0x3B5438, 0x48603A, 0x6E8042, 0x587038 };

    static double Linear(int c) => Math.Pow(c / 255.0, 2.2);

    /// <summary>The mountain in full summer, and beside it what of each dot goes with the year: its turf, its trees that shed their leaves, its maples (Mountain.hlsl, GuOfYear).</summary>
    /// <param name="kinds">What rock it is there (limestone, granite, slate, sandstone), as a colour to multiply by: 0.5 leaves it as it is.</param>
    static void Paint(WorldPlan plan, string file, string yearly, string kinds)
    {
        var (kind, kindSize) = File.Exists(kinds) ? Unpng(File.ReadAllBytes(kinds)) : (null, 0);

        // The colour of the rock at a place, between four dots of its picture.
        void Rock(float x, float z, out double r, out double g, out double b)
        {
            (r, g, b) = (1, 1, 1);

            if (kind == null)
            {
                return;
            }

            double u = Math.Max(0, Math.Min(kindSize - 1.001, (x / (Massif.Half * 2) + 0.5) * kindSize - 0.5)), v = Math.Max(0, Math.Min(kindSize - 1.001, (0.5 - z / (Massif.Half * 2)) * kindSize - 0.5));
            int i = (int)u, j = (int)v;
            double a = u - i, c = v - j;
            double At(int of) => ((kind[(j * kindSize + i) * 4 + of] * (1 - a) + kind[(j * kindSize + i + 1) * 4 + of] * a) * (1 - c)
                + (kind[((j + 1) * kindSize + i) * 4 + of] * (1 - a) + kind[((j + 1) * kindSize + i + 1) * 4 + of] * a) * c) / 127.5;
            (r, g, b) = (At(0), At(1), At(2));
        }

        // A dot for every eight metres or a little less.
        var size = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Ceiling(Massif.Half * 2 / 8));
        var pixels = new byte[size * size * 3];
        // At half the size: what grows there changes more slowly than its light.
        var shares = new float[size / 2 * (size / 2) * 3];
        var each = Massif.Half * 2 / size;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wood = 0L;
        // Two rows of the one make a row of the other.
        var rows = Enumerable.Range(0, size / 2).Select(_ => new object()).ToArray();

        Parallel.For(0, size, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 4) }, j =>
        {
            var weights = new float[Surface.Layers];
            var trees = 0;

            for (var i = 0; i < size; i++)
            {
                double r = 0, g = 0, b = 0;
                float turf = 0, broad = 0, maples = 0;

                // Four looks into each pixel, so its patches have soft edges.
                for (var s = 0; s < 4; s++)
                {
                    var x = -Massif.Half + (i + 0.25f + 0.5f * (s & 1)) * each;
                    var z = -Massif.Half + (j + 0.25f + 0.5f * (s >> 1)) * each;
                    var h = Massif.Smooth(x, z);
                    var at = MountainWoods.Look(plan.Waters, x, z, h);
                    MountainGround.Paint(plan.Waters, new Vec2(x, z), h, (float)Math.Tan(at.Steep * Math.PI / 180), weights);
                    double pr = 0, pg = 0, pb = 0;

                    Rock(x, z, out var kr, out var kg, out var kb);

                    for (var k = 0; k < weights.Length; k++)
                    {
                        var stone = k == Surface.Rock;
                        pr += Linear(Layers[k] >> 16) * weights[k] * (stone ? kr : 1);
                        pg += Linear(Layers[k] >> 8 & 255) * weights[k] * (stone ? kg : 1);
                        pb += Linear(Layers[k] & 255) * weights[k] * (stone ? kb : 1);
                    }

                    // The crowns over the ground, each pixel of them a little lighter or darker.
                    // (In clumps, as they stand: by 0.25 of the clumps' noise they hide six hundredths of the ground, from 0.65 on all of it.)
                    var cover = Noise.Smooth(0.08f, 0.75f, at.Wood) * (0.52 + 0.42 * at.Thick) * (at.Grove > 0.35f ? 1 : 1.05 * Noise.Smooth(0.25f, 0.58f, MountainWoods.Clump(x, z)));
                    var crown = cover > 0.01 ? (float)cover : 0;
                    var green = (weights[Surface.Grass] + 0.6f * weights[Surface.Moss]) * (1 - crown);

                    if (cover > 0.01)
                    {
                        var c = crowns[at.Most];
                        // A crown is as broad as a dot: one stands in the light, the next in its shadow. (By squares of four metres the four looks evened them out, and a wood was a smooth lawn.)
                        var light = 0.27 + 0.50 * Noise.Hash01(i, j, 77);
                        double cr = Linear(c >> 16), cg = Linear(c >> 8 & 255), cb = Linear(c & 255);
                        pr += (cr * light - pr) * cover;
                        pg += (cg * light - pg) * cover;
                        pb += (cb * light - pb) * cover;
                        trees++;
                    }

                    // Before the dens the trodden, blue-black earth (GuNear in Mountain.hlsl paints it so near by).
                    var yard = 0.94 * Dens.Yard(x, z);
                    pr += (0.0270 - pr) * yard;
                    pg += (0.0282 - pg) * yard;
                    pb += (0.0350 - pb) * yard;

                    // Water: the great river muddy, the brooks dark with white in them, the marsh black.
                    if (plan.Waters.Nearest(new Vec2(x, z), out var to, out _, out var width, out var river) && to < width * 0.5f + 1.5f)
                    {
                        var foot = plan.Waters.Rivers[river].Def.Id == Massif.Great;
                        (pr, pg, pb) = foot ? (0.205, 0.150, 0.068) : (0.16, 0.20, 0.20);
                        crown = green = 0;
                    }
                    else if (Vec2.Distance(new Vec2(x, z), Massif.PoolAt) < Massif.PoolRadius)
                    {
                        (pr, pg, pb) = (0.10, 0.16, 0.16);
                        crown = green = 0;
                    }
                    else if (at.Marsh > 0.05f && h < Massif.MarshLevel)
                    {
                        (pr, pg, pb) = (0.012, 0.014, 0.014);
                        crown = green = 0;
                    }

                    turf += green / 4 * (1 - (float)yard);
                    maples += at.Most == MountainWoods.Maple ? crown / 4 : 0;
                    broad += at.Most == MountainWoods.Broad || at.Most == MountainWoods.Willow || at.Most == MountainWoods.Plum ? crown / 4 : 0;
                    r += pr / 4;
                    g += pg / 4;
                    b += pb / 4;
                }

                // The picture's first row is its top: the north.
                var o = ((size - 1 - j) * size + i) * 3;
                pixels[o] = Byte(r);
                pixels[o + 1] = Byte(g);
                pixels[o + 2] = Byte(b);
                var y = ((size - 1 - j) / 2 * (size / 2) + i / 2) * 3;

                lock (rows[(size - 1 - j) / 2])
                {
                    shares[y] += turf / 4;
                    shares[y + 1] += broad / 4;
                    shares[y + 2] += maples / 4;
                }
            }

            System.Threading.Interlocked.Add(ref wood, trees);
        });

        Png(file, size, size, pixels);
        Png(yearly, size / 2, size / 2, shares.Select(s => (byte)Math.Max(0, Math.Min(255, s * 255 + 0.5f))).ToArray());
        double Mean(int of) => shares.Where((_, i) => i % 3 == of).Average(s => (double)s);
        Console.WriteLine($"  what goes with the year: {yearly}, {new FileInfo(yearly).Length / 1024} KB, turf {Mean(0):0%}, broad trees {Mean(1):0%}, maples {Mean(2):0%}");
        Console.WriteLine($"  the mountain from afar: {file}, {new FileInfo(file).Length / 1024} KB, woods on {wood / 4.0 / size / size:0%}, {clock.Elapsed.TotalSeconds:0} s");
    }

    /// <summary>The dots of a picture (eight bits, with or without alpha, not interlaced) as red, green, blue, alpha; its first row is the top.</summary>
    static (byte[] dots, int size) Unpng(byte[] file)
    {
        int At(int i) => file[i] << 24 | file[i + 1] << 16 | file[i + 2] << 8 | file[i + 3];
        int wide = At(16), tall = At(20), many = file[25] == 6 ? 4 : file[25] == 2 ? 3 : 0;

        if (many == 0 || file[24] != 8 || file[28] != 0 || wide != tall)
        {
            throw new InvalidDataException("not a picture of this kind");
        }

        using var packed = new MemoryStream();

        for (var i = 8; i < file.Length; i += At(i) + 12)
        {
            if (file[i + 4] == 'I' && file[i + 5] == 'D' && file[i + 6] == 'A' && file[i + 7] == 'T')
            {
                packed.Write(file, i + 8, At(i));
            }
        }

        packed.Position = 0;
        using var open = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionMode.Decompress);
        using var all = new MemoryStream();
        open.CopyTo(all);
        var raw = all.GetBuffer();
        var row = wide * many;
        var dots = new byte[wide * tall * 4];
        byte[] line = new byte[row], over = new byte[row];

        for (var y = 0; y < tall; y++)
        {
            var from = y * (row + 1);

            for (var x = 0; x < row; x++)
            {
                int left = x >= many ? line[x - many] : 0, up = over[x], corner = x >= many ? over[x - many] : 0;
                var guess = left + up - corner;
                int dl = Math.Abs(guess - left), du = Math.Abs(guess - up), dc = Math.Abs(guess - corner);
                line[x] = (byte)(raw[from + 1 + x] + raw[from] switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => dl <= du && dl <= dc ? left : du <= dc ? up : corner, _ => 0 });
            }

            for (var x = 0; x < wide; x++)
            {
                for (var c = 0; c < 4; c++)
                {
                    dots[(y * wide + x) * 4 + c] = c < many ? line[x * many + c] : (byte)255;
                }
            }

            (line, over) = (over, line);
        }

        return (dots, wide);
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
