using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;

/// <summary>The small life: who lives where and when, and its models' files.</summary>
static class BeastChecks
{
    public static void Run(Action<bool, string> check, List<string> report)
    {
        // The hours and the sky.
        check(Beasts.Awake(Beast.Cricket, 23, Sky.Clear) == 1 && Beasts.Awake(Beast.Cricket, 3, Sky.Clear) == 1 && Beasts.Awake(Beast.Cricket, 12, Sky.Clear) == 0, "beasts: the red crickets glow all night and never by day");
        check(Beasts.Awake(Beast.Cricket, 23, Sky.Storm) < 0.2f && Beasts.Awake(Beast.Cricket, 23, Sky.Snow) == 0, "beasts: rain sends the crickets under the leaves, snow keeps them away");
        check(Beasts.Awake(Beast.Butterfly, 12, Sky.Clear) == 1 && Beasts.Awake(Beast.Butterfly, 12, Sky.Rain) == 0 && Beasts.Awake(Beast.Butterfly, 23, Sky.Clear) == 0, "beasts: butterflies fly on fair days");
        var steady = true;

        foreach (Beast kind in Enum.GetValues(typeof(Beast)))
        {
            foreach (Sky sky in Enum.GetValues(typeof(Sky)))
            {
                for (var hour = 0f; hour < 24; hour += 0.05f)
                {
                    var now = Beasts.Awake(kind, hour, sky);
                    steady &= now >= 0 && now <= 1 && Math.Abs(now - Beasts.Awake(kind, (hour + 0.05f) % 24, sky)) < 0.06f;
                }
            }
        }

        check(steady, "beasts: no kind comes or goes at a stroke");

        // Where they live: walk a part of the map.
        var world = WorldPlan.Get();
        var homes = new List<BeastHome>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var cells = 0;

        for (var cz = -200; cz < 200; cz += 9)
        {
            for (var cx = -200; cx < 200; cx += 9)
            {
                Beasts.Cell(world, cx, cz, homes);
                cells++;
            }
        }

        var each = clock.Elapsed.TotalMilliseconds / cells;
        check(homes.Count > 500, $"beasts: {homes.Count} homes in {cells} cells, {each:0.00} ms a cell");
        check(each < 3, $"beasts: a cell is settled quickly ({each:0.00} ms)");
        var astray = 0;

        foreach (var home in homes)
        {
            var p = new Vec2(home.At.X, home.At.Z);
            var ground = world.Land.Height(p);
            var biome = world.Surface.BiomeAt(p, ground, world.Land.Slope(p.X, p.Z, 2.5f), world.Land.Moisture(p));
            astray += Beasts.Many(home.Kind, biome) <= 0 || home.At.Y < ground + 0.3f || home.Model >= Beasts.Models(home.Kind) ? 1 : 0;
        }

        check(astray == 0, $"beasts: everyone lives in a wood of its own and over the ground ({astray} astray)");
        var again = new List<BeastHome>();
        Beasts.Cell(world, 7, -31, again);
        var once = new List<BeastHome>();
        Beasts.Cell(world, 7, -31, once);
        check(again.Count == once.Count && again.Zip(once, (a, b) => a.At.X == b.At.X && a.Size == b.Size).All(same => same), "beasts: a glade keeps its own");
        report.Add($"beasts: a cell takes {each:0.00} ms");
        report.Add("beasts: " + string.Join(", ", homes.GroupBy(h => h.Kind).Select(g => $"{g.Key} {g.Count()}")));

        // The fish keep to their pools.
        var fish = new List<BeastHome>();

        for (var i = 0; i < world.Waters.Pools.Count; i++)
        {
            fish.Clear();
            var pool = world.Waters.Pools[i];
            Beasts.Pool(i, pool, fish);
            check(fish.Count > 1 && fish.All(f => f.At.Y < pool.Level && Vec2.Distance(new Vec2(f.At.X, f.At.Z), pool.At) < pool.Radius * (pool.Radius > 30 ? 0.96f : 0.7f)), $"beasts: pool {i} ({pool.Radius:0} m) has its {fish.Count} fish under the water");
        }

        // The flock.
        for (var day = 1; day < 30; day++)
        {
            var hours = Beasts.Flocks(day);
            var birds = Beasts.Flock(day);
            check(hours.All(h => h > 7 && h < 18.5f) && birds.Count >= 14 && birds.Count <= 24, "beasts: the flock flies by day");
            var close = birds.SelectMany((a, i) => birds.Skip(i + 1).Select(b => (a.At - b.At).Length)).Min();
            check(close > 0.5f, $"beasts: no two birds share a place ({close:0.0} m)");
        }

        // Their models, when they are there.
        var folder = AuthoredChecks.Folder() ?? "";
        var found = 0;

        foreach (Beast kind in Enum.GetValues(typeof(Beast)))
        {
            for (var i = 1; i <= Beasts.Models(kind); i++)
            {
                var path = Path.Combine(folder, $"Life_{kind}_{i}.bytes");

                if (!File.Exists(path))
                {
                    continue;
                }

                found++;
                var model = Authored.Read(File.ReadAllBytes(path), null);
                var mesh = model.Lods[0].Parts[0].Mesh;
                // Close by it may be as fine as it likes; what is drawn in swarms and far off is light.
                var swarm = kind != Beast.Bird && kind != Beast.Heron && kind != Beast.Kite;
                check(model.Lods[0].Triangles <= 4200 && model.Lods[1].Triangles <= (swarm ? 330 : 1200), $"beasts: {kind} {i} is light ({model.Lods[0].Triangles} triangles near, {model.Lods[1].Triangles} far)");
                var wings = Enumerable.Range(0, mesh.VertexCount).Any(v => mesh.Uvs[v * 2] > 0.5f);
                check(wings == (kind == Beast.Cricket || kind == Beast.Butterfly || kind == Beast.Bee || kind == Beast.Bird || kind == Beast.Dragonfly || kind == Beast.Kite), $"beasts: {kind} {i} {(wings ? "has" : "has no")} wings");
            }
        }

        report.Add(found == 0 ? "beasts: no models here yet" : $"beasts: {found} models read");
        check(found == 0 || found == Enum.GetValues(typeof(Beast)).Cast<Beast>().Sum(Beasts.Models), $"beasts: every model is there ({found})");
    }
}
