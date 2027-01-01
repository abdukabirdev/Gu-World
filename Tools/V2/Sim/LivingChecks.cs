using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;

/// <summary>
/// The living world: forces, soil, trees, stones, fire and water, each by its passport, and the chains
/// between them. `living` on the command line runs these alone.
/// </summary>
static partial class Program
{
    static readonly V3 Down = new V3(0, -1, 0);

    /// <summary>A meadow with a grove, a few stones and a brook along z = 40.</summary>
    sealed class Meadow : ILivingPlace
    {
        public readonly List<TreeNear> Grove = new List<TreeNear>();
        public readonly List<StoneNear> Rocks = new List<StoneNear>();
        public Func<float, float, float> Shape = (x, z) => 100;
        public Func<float, float, Fuel> Grass = (x, z) => new Fuel { Matter = Matter.Grass, Much = 0.8f, Y = 100 };
        public float Land(float x, float z) => Shape(x, z);
        public Fuel Growth(float x, float z) => Grass(x, z);
        public float? Stream(float x, float z, float reach) => Math.Abs(z - 40) < 1 + reach ? 99.9f : (float?)null;

        public void TreesNear(V3 at, float radius, List<TreeNear> into) => into.AddRange(Grove.Where(t => Flat(t.Foot, at) < radius + t.Radius));
        public void StonesNear(V3 at, float radius, List<StoneNear> into) => into.AddRange(Rocks.Where(s => (s.At - at).Length < radius + s.Size));

        static float Flat(V3 a, V3 b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

        public TreeNear Plant(string kind, float x, float z, float height, float radius, bool dead = false)
        {
            var tree = new TreeNear { Key = LivingWorld.KeyOf(x, z), Kind = kind, Foot = new V3(x, Shape(x, z), z), Height = height, Radius = radius, Dead = dead };
            Grove.Add(tree);

            return tree;
        }
    }

    static Impact Moon(V3 at, V3 dir, float power = 2) => new Impact(ImpactKind.Cut, power, at, dir, 0.6f);

    /// <summary>All of it, or one part by its name (`part=soil`): the parts do not depend on each other, so they may run side by side.</summary>
    static void LivingRules(string part = null)
    {
        void Part(string name, params Action[] checks)
        {
            if (part == null || part == name)
            {
                Array.ForEach(checks, check => check());
            }
        }

        Part("soil", Forces, SoilRules);
        Part("wood", TimberRules, FallRules, CutRules);
        Part("chain", StoneRules, FireRules, ChainRules);
        Part("authored", () => AuthoredChecks.Run(Check, notes));
        Part("beasts", () => BeastChecks.Run(Check, notes));
    }

    static void Forces()
    {
        foreach (GuPath path in Enum.GetValues(typeof(GuPath)))
        {
            foreach (SkillShape shape in Enum.GetValues(typeof(SkillShape)))
            {
                var force = Impact.Of(new SkillDef { Shape = shape, Range = 10, Radius = 3 }, path, 22, new V3(1, 2, 3), new V3(0, 0, 5));
                Check(force.Power > 1.9f && force.Power < 2.1f && force.Radius > 0.3f && Math.Abs(force.Dir.Length - 1) < 1e-3f, $"living: {path} as {shape} makes a force");
            }
        }

        Check(Impact.KindOf(GuPath.Moon, StatusKind.None, SkillShape.Projectile) == ImpactKind.Cut, "living: the moon blade cuts");
        Check(Impact.KindOf(GuPath.Moon, StatusKind.Burn, SkillShape.Projectile) == ImpactKind.Fire, "living: whatever burns creatures burns the world");

        foreach (Matter matter in Enum.GetValues(typeof(Matter)))
        {
            var pass = Matters.Of(matter);
            Check(pass.Matter == matter && !string.IsNullOrEmpty(pass.Name) && pass.Takes.Length == Enum.GetValues(typeof(ImpactKind)).Length, $"living: the passport of {matter} is whole");
        }
    }

    static void SoilRules()
    {
        var soil = new Soil(-10000);
        var at = new V3(1234.5f, 0, -777.7f);
        var first = soil.Strike(new Impact(ImpactKind.Blast, 6, at, Down, 3));
        Check(first.Depth > 0.3f && first.Depth < 1.4f && first.Radius > 0.7f && first.Radius <= 3.01f, $"soil: a blast of 6 digs a crater ({first.Radius:0.0} m wide, {first.Depth:0.00} deep, {first.Volume:0.0} m³)");
        Check(Math.Abs(soil.Height(at.X, at.Z) + first.Depth) < 0.12f, "soil: the crater is as deep as it says");
        var rim = Enumerable.Range(0, 24).Max(k => soil.Height(at.X + first.Radius * 1.06f * (float)Math.Cos(k * 0.262), at.Z + first.Radius * 1.06f * (float)Math.Sin(k * 0.262)));
        Check(rim > 0.02f && rim < first.Depth * 0.5f, $"soil: earth lies round its edge ({rim:0.00} m)");
        Check(soil.Height(at.X + 12, at.Z) == 0, "soil: far from it nothing moved");
        var depths = new List<float> { first.Depth };
        var layers = new List<SoilLayer> { first.Reached };

        for (var i = 0; i < 60; i++)
        {
            var hole = soil.Strike(new Impact(ImpactKind.Blast, 40, at, Down, 12), i);
            depths.Add(hole.Depth);
            layers.Add(hole.Reached);
        }

        Check(depths[30] < depths[1] * 0.6f, $"soil: rock gives less than earth ({depths[1]:0.00} m at first, {depths[30]:0.00} at the thirtieth)");
        Check(layers.Contains(SoilLayer.Clay) || layers.Contains(SoilLayer.Bedrock), "soil: digging goes through the layers");
        Check(layers.Last() == SoilLayer.Bedrock && -soil.Height(at.X, at.Z) <= Soil.DeepestCrater + 1e-3f, $"soil: never deeper than {Soil.DeepestCrater} m ({-soil.Height(at.X, at.Z):0.0})");

        // The hollows run on across the squares without a step.
        var worst = 0f;

        for (var x = at.X - 14; x < at.X + 14; x += 0.05f)
        {
            worst = Math.Max(worst, Math.Abs(soil.Height(x + 0.05f, at.Z) - soil.Height(x, at.Z)));
        }

        Check(worst < 0.2f, $"soil: no steps between its squares ({worst:0.00} m in 5 cm at most)");

        // A blade's trench, a dent, a print, and the states.
        var other = new Soil(-10000);
        var trench = other.Strike(Moon(new V3(0, 0, 0), new V3(1, -0.4f, 0), 3));
        Check(trench.Depth > 0.05f && trench.Depth < 0.9f && other.Height(0, 0) < -0.03f, $"soil: a moon blade scores it ({trench.Depth:0.00} m)");
        var dent = other.Strike(new Impact(ImpactKind.Blow, 3, new V3(30, 0, 0), Down, 1));
        Check(dent.Any && dent.Depth < 0.5f, $"soil: a heavy blow dents it ({dent.Depth:0.00} m)");
        other.Strike(new Impact(ImpactKind.Cold, 5, new V3(60, 0, 0), Down, 3));
        var hard = other.Strike(new Impact(ImpactKind.Blast, 6, new V3(60, 0, 0), Down, 3)).Depth;
        other.Strike(new Impact(ImpactKind.Water, 1, new V3(90, 0, 0), Down, 3));
        var soft = other.Strike(new Impact(ImpactKind.Blast, 6, new V3(90, 0, 0), Down, 3)).Depth;
        Check(hard < first.Depth && soft > first.Depth, $"soil: frozen ground gives less, mud more ({hard:0.00} < {first.Depth:0.00} < {soft:0.00})");
        other.Strike(new Impact(ImpactKind.Fire, 4, new V3(120, 0, 0), Down, 2));
        Check(other.StateAt(120, 0, out _).Burnt > 0.5f && other.StateAt(126, 0, out _).Burnt == 0, "soil: fire leaves a burnt patch");
        var before = other.StateAt(60, 0, out _).Frozen;
        other.Live(1, 0, 0);
        Check(other.StateAt(60, 0, out _).Frozen < before, "soil: it thaws");

        // The save.
        var saved = other.Save();
        var read = new Soil(-10000);
        read.Load(saved);
        var same = true;

        for (var x = -5f; x < 130; x += 0.31f)
        {
            same &= Math.Abs(read.Height(x, 0.4f) - other.Height(x, 0.4f)) < 0.02f && Math.Abs(read.StateAt(x, 0.4f, out _).Burnt - other.StateAt(x, 0.4f, out _).Burnt) < 0.08f;
        }

        Check(same, "soil: the save brings the ground back as it was");
        read.Load("rubbish");
        Check(read.Squares.Count == 0, "soil: a spoilt save leaves it whole");

        for (var d = 0; d < 60; d++)
        {
            other.Live(24, 0, 0);
        }

        Check(other.Squares.Count == 0, $"soil: in two months it has healed ({other.Squares.Count} squares left)");

        var many = new Soil(-10000);
        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 100; i++)
        {
            many.Strike(new Impact(ImpactKind.Blast, 6, new V3(i * 17 % 400, 0, i * 31 % 400), Down, 3), i);
        }

        var ms = watch.ElapsedMilliseconds;
        var text = many.Save();
        Check(ms < 400 && text.Length < 420000, $"soil: a hundred craters in {ms} ms, {text.Length / 1024} KB in the save");
        notes.Add($"living: a hundred craters take {ms} ms and {text.Length / 1024} KB in the save");
    }

    static void TimberRules()
    {
        int Blows(string kind, float radius, Impact force, float height = 1.2f)
        {
            var tree = new TreeWounds { Height = radius * 60, Radius = radius, Wood = Timber.MatterOf(kind, radius, false) };

            for (var n = 1; n <= 500; n++)
            {
                if (Timber.Strike(tree, force, height, radius * 0.95f).Falls)
                {
                    return n;
                }
            }

            return 999;
        }

        var level = Moon(new V3(0, 0, 0), new V3(1, 0, 0));
        int sapling = Blows("Pine", 0.06f, level), pine = Blows("Pine", 0.28f, level), maple = Blows("Maple", 0.35f, level), giant = Blows("Giant", 1.5f, level);
        Check(sapling == 1 && pine >= 2 && pine <= 4 && maple > pine && giant > 60, $"timber: moon blades of the first rank to fell a sapling {sapling}, a pine {pine}, a maple {maple}, a giant {giant}");
        Check(Blows("Giant", 1.5f, Moon(new V3(0, 0, 0), new V3(1, 0, 0), 400)) == 1, "timber: a master fells a giant at a stroke");
        Check(Blows("Pine", 0.28f, new Impact(ImpactKind.Blow, 1, new V3(0, 0, 0), new V3(1, 0, 0), 0.5f)) > 15, "timber: fists do not fell pines");

        // The way it goes: with the blow, and down an oblique cut.
        var one = new TreeWounds { Height = 12, Radius = 0.1f, Wood = Matter.Pine };
        var went = Timber.Strike(one, Moon(new V3(0, 0, 0), new V3(0, 0, 1), 5), 1.2f, 0.1f);
        Check(went.Falls && went.Fell.Z > 0.95f && Math.Abs(went.Fell.Length - 1) < 1e-3f, "timber: it goes the way it was struck");
        var slant = Moon(new V3(0, 0, 0), new V3(0, 0, 1), 5);
        slant.Edge = new V3(0.7f, 0.7f, 0);
        var two = new TreeWounds { Height = 12, Radius = 0.1f, Wood = Matter.Pine };
        var slid = Timber.Strike(two, slant, 1.2f, 0.1f);
        Check(slid.Falls && Math.Abs(slid.Fell.X) > 0.4f && two.Plane.Y > 0.5f && two.Plane.Y < 0.9f, $"timber: an oblique cut lets it slide aside ({slid.Fell.X:0.0}, {slid.Fell.Z:0.0})");
        Check(two.Stump == 1.2f && !two.Torn, "timber: the stump is as high as the cut");

        // What a storm has broken off high up can be cut lower; above the break there is nothing to strike.
        var broken = new TreeWounds { Height = 29, Radius = 0.3f, Wood = Matter.Pine };
        Timber.Strike(broken, Moon(new V3(0, 0, 0), new V3(1, 0, 0), 400), 23, 0.1f);
        var over = Timber.Strike(broken, Moon(new V3(0, 0, 0), new V3(1, 0, 0), 400), 25, 0.1f);
        var lower = Timber.Strike(broken, Moon(new V3(0, 0, 0), new V3(0, 0, 1), 400), 1.6f, 0.29f);
        Check(!over.Falls && over.Left == 400 && lower.Falls && broken.Down && broken.Stump == 1.6f && lower.Fell.Z > 0.95f, $"timber: a broken tree is felled again below the break (stump {broken.Stump:0.0} m)");

        // Cuts at different heights do not add up; at one height they do.
        var tall = new TreeWounds { Height = 24, Radius = 0.42f, Wood = Matter.Pine };
        Timber.Strike(tall, level, 0.5f, 0.42f);
        Timber.Strike(tall, level, 1.6f, 0.41f);
        Timber.Strike(tall, level, 0.55f, 0.42f);
        Check(tall.Notches.Count == 2 && tall.Notches[0].Share > tall.Notches[1].Share * 1.5f, "timber: each notch counts by itself");

        // Frozen wood breaks sooner, a limb holds a hero or not by its thickness.
        var cold = new TreeWounds { Height = 17, Radius = 0.28f, Wood = Matter.Pine };
        cold.State.Frozen = 1;
        Check(Timber.Strike(cold, level, 1.2f, 0.27f).Notched > Timber.Strike(new TreeWounds { Height = 17, Radius = 0.28f, Wood = Matter.Pine }, level, 1.2f, 0.27f).Notched, "timber: frozen wood gives sooner");
        Check(Timber.Bears(Matter.Pine, 0.05f, 75, 1.5f, default) && !Timber.Bears(Matter.Pine, 0.022f, 75, 1.5f, default) && !Timber.Bears(Matter.DeadWood, 0.045f, 110, 3, default), "timber: a limb of 5 cm bears the hero, one of 2 cm or a dry one does not");
    }

    static void FallRules()
    {
        float Run(float length, float rest, float dt, out float top)
        {
            var fall = new TreeFall(length, length * 0.25f, rest);
            var t = 0f;
            top = 0;

            while (!fall.Done && t < 60)
            {
                fall.Step(dt);
                t += dt;
                top = Math.Max(top, fall.Struck);
            }

            return fall.Done && Math.Abs(fall.Angle - rest) < 0.03f ? t : 999;
        }

        var quarter = (float)Math.PI / 2;
        float a = Run(12, quarter, 1 / 60f, out var v), b = Run(12, quarter, 1 / 20f, out var w), big = Run(28, quarter, 1 / 60f, out _), small = Run(3, quarter, 1 / 60f, out _);
        Check(a > 2 && a < 7 && big > a && small < a && big < 12, $"fall: 3 m lie in {small:0.0} s, 12 m in {a:0.0}, 28 m in {big:0.0}");
        Check(Math.Abs(a - b) < 0.35f && Math.Abs(v - w) < v * 0.1f, "fall: the same at any frame rate");
        Check(v > 5 && v < 20, $"fall: its top strikes at {v:0.0} m/s");
        float Rest(Func<float, float> g) => TreeFall.RestOver(g, 0.8f, 12, 0.2f, 3) * 57.3f;
        float flat = Rest(s => 0), up = Rest(s => s * 0.4f), down = Rest(s => -s * 0.4f), wall = Rest(s => s > 4 ? 5 : 0), cliff = Rest(s => -30);
        Check(flat > 80 && flat < 96 && up < flat - 10 && down > flat + 10 && wall < 60 && cliff > 115, $"fall: on the flat it lies at {flat:0}°, uphill {up:0}°, downhill {down:0}°, leaning on a wall {wall:0}°");
    }

    /// <summary>Whether every edge of these parts is met by its opposite (a closed skin), the points welded.</summary>
    static int Holes(CutMesh mesh, params int[] parts)
    {
        var ids = new Dictionary<(int, int, int), int>();
        var edges = new Dictionary<(int, int), int>();

        int Id(int v)
        {
            var p = mesh.At[v];
            var key = ((int)Math.Round(p.X * 1000), (int)Math.Round(p.Y * 1000), (int)Math.Round(p.Z * 1000));

            if (!ids.TryGetValue(key, out var id))
            {
                ids[key] = id = ids.Count;
            }

            return id;
        }

        foreach (var part in parts)
        {
            var t = mesh.Parts[part];

            for (var i = 0; i < t.Count; i += 3)
            {
                for (var k = 0; k < 3; k++)
                {
                    int x = Id(t[i + k]), y = Id(t[i + (k + 1) % 3]);

                    if (x == y)
                    {
                        continue;
                    }

                    edges.TryGetValue((x, y), out var n);
                    edges[(x, y)] = n + 1;
                }
            }
        }

        return edges.Count(e => !edges.ContainsKey((e.Key.Item2, e.Key.Item1)));
    }

    /// <summary>An upright log, closed at both ends, with cards of leaves in a second part.</summary>
    static CutMesh Log(float height, Func<float, float, float> radius, int sides, int rings)
    {
        var mesh = new CutMesh(2);

        for (var j = 0; j <= rings; j++)
        {
            for (var i = 0; i < sides; i++)
            {
                var a = i * 2 * (float)Math.PI / sides;
                var y = height * j / rings;
                var r = radius(a, y);
                mesh.Add(new V3(r * (float)Math.Cos(a), y, r * (float)Math.Sin(a)), new V3((float)Math.Cos(a), 0, (float)Math.Sin(a)), new Vec2(i / (float)sides, y), 0, 1, 0, 0);
            }
        }

        for (var j = 0; j < rings; j++)
        {
            for (var i = 0; i < sides; i++)
            {
                int p = j * sides + i, q = j * sides + (i + 1) % sides;
                mesh.Parts[0].AddRange(new[] { p, p + sides, q, q, p + sides, q + sides });
            }
        }

        int low = mesh.Add(new V3(0, 0, 0), Down, new Vec2(0, 0), 0, 1, 0, 0), high = mesh.Add(new V3(0, height, 0), V3.Up, new Vec2(0, 0), 0, 1, 0, 0);

        for (var i = 0; i < sides; i++)
        {
            mesh.Parts[0].AddRange(new[] { low, i, (i + 1) % sides });
            mesh.Parts[0].AddRange(new[] { high, rings * sides + (i + 1) % sides, rings * sides + i });
        }

        for (var k = 0; k < 10; k++)
        {
            var y = 0.3f + k * 0.35f;
            int c = mesh.Add(new V3(0.5f, y, 0), V3.Up, new Vec2(0, 0), 0, 1, 0, 0), d = mesh.Add(new V3(0.9f, y, 0), V3.Up, new Vec2(1, 0), 0, 1, 0, 0), e = mesh.Add(new V3(0.9f, y + 0.4f, 0), V3.Up, new Vec2(1, 1), 0, 1, 0, 0), f = mesh.Add(new V3(0.5f, y + 0.4f, 0), V3.Up, new Vec2(0, 1), 0, 1, 0, 0);
            mesh.Parts[1].AddRange(new[] { c, d, e, c, e, f });
        }

        return mesh;
    }

    static void CutRules()
    {
        var cards = new[] { false, true };

        foreach (var (name, plane) in new[] { ("level", new V3(0, 1, 0)), ("oblique", new V3(0.6f, 0.8f, 0.1f)), ("steep", new V3(0.85f, 0.5f, 0.2f)) })
        {
            // A trunk with buttresses, so that the wound is no plain circle.
            var log = Log(4, (a, y) => 0.3f * (1 + 0.25f * (float)Math.Sin(a * 5) * Math.Max(0, 1 - y / 2)) * (1 - y * 0.12f), 14, 8);
            var whole = log.Volume(0);
            var (below, above, radius) = MeshCut.Cut(log, new V3(0, 1.3f, 0), plane, cards);
            float lower = below.Volume(0, 2), upper = above.Volume(0, 2);
            Check(Math.Abs(lower + upper - whole) < whole * 0.004f, $"cut: {name}: the two pieces are the whole ({lower:0.000} + {upper:0.000} = {whole:0.000} m³)");
            Check(Holes(below, 0, 2) == 0 && Holes(above, 0, 2) == 0, $"cut: {name}: both are closed (open edges {Holes(below, 0, 2)}, {Holes(above, 0, 2)})");
            Check(radius > 0.2f && radius < 0.6f, $"cut: {name}: the wound is {radius * 200:0} cm across");
            Check(below.Parts[1].Count + above.Parts[1].Count == 60 && below.Parts[1].Count % 6 == 0, $"cut: {name}: no leaf is torn");
            Check(below.Parts[2].All(v => below.Uv[v].X > -0.6f && below.Uv[v].X < 1.6f) && below.Parts[2].Count > 20, $"cut: {name}: its rings are laid on the wound");
        }

        // The game's own trees, cut at three heights and slants.
        var worst = 0.0;
        var most = 0;
        var cuts = 0;
        var bad = new List<string>();

        foreach (var species in GuWorld.Core.Gen.Flora.Trees.All)
        {
            var tree = TreeGen.Grow(species, 7, new TreeParams { Height = (species.MinHeight + species.MaxHeight) / 2 });
            var lod = tree.Lods[0];
            var mesh = new CutMesh(lod.Parts.Count);
            var leaf = new bool[lod.Parts.Count];

            for (var p = 0; p < lod.Parts.Count; p++)
            {
                var m = lod.Parts[p].Mesh;
                leaf[p] = !lod.Parts[p].Material.StartsWith("bark", StringComparison.OrdinalIgnoreCase);
                var first = mesh.At.Count;

                for (var i = 0; i < m.VertexCount; i++)
                {
                    mesh.Add(new V3(m.Positions[i * 3], m.Positions[i * 3 + 1], m.Positions[i * 3 + 2]), new V3(m.Normals[i * 3], m.Normals[i * 3 + 1], m.Normals[i * 3 + 2]), new Vec2(m.Uvs[i * 2], m.Uvs[i * 2 + 1]), m.Colours[i * 4], m.Colours[i * 4 + 1], m.Colours[i * 4 + 2], m.Colours[i * 4 + 3]);
                }

                foreach (var t in m.Triangles)
                {
                    mesh.Parts[p].Add(first + t);
                }
            }

            most = Math.Max(most, mesh.Triangles);

            foreach (var h in new[] { 0.6f, 1.3f, tree.Height * 0.3f })
            {
                var watch = Stopwatch.StartNew();
                var (below, above, radius) = MeshCut.Cut(mesh, new V3(0, h, 0), h == 1.3f ? new V3(0.5f, 0.8f, 0) : V3.Up, leaf);
                worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
                cuts++;
                var cap = below.Parts[lod.Parts.Count].Count / 3;

                if (radius < tree.TrunkRadius * 0.25f || cap < 3 || Math.Abs(above.Parts[lod.Parts.Count].Count / 3 - cap) > 0 || below.Triangles < 10 || above.Triangles < 100)
                {
                    bad.Add($"{species.Id} at {h:0.0} m: wound {radius:0.00} m of {tree.TrunkRadius:0.00}, faces {cap}");
                }
            }
        }

        Check(bad.Count == 0, $"cut: the game's own trees, {cuts} cuts, close with a wound of the trunk's width{(bad.Count > 0 ? ": " + string.Join("; ", bad.Take(6)) : "")}");
        notes.Add($"living: cutting a tree of up to {most} triangles takes {worst:0} ms at worst");
    }

    static void StoneRules()
    {
        var random = new Random(4);

        foreach (var size in new[] { 0.6f, 1.6f, 4f })
        {
            // A lumpy stone.
            var bumps = Enumerable.Range(0, 5).Select(_ => (float)random.NextDouble()).ToArray();
            var stone = Log(size * 0.8f, (a, y) => size * 0.5f * (float)Math.Sqrt(Math.Max(0.02, 1 - Math.Pow(y / (size * 0.4f) - 1, 2) * 0.9)) * (1 + 0.15f * (float)Math.Sin(a * 2 + bumps[0] * 6) + 0.1f * (float)Math.Sin(a * 3 + bumps[1] * 6)), 16, 8);
            stone.Parts[1].Clear();
            var whole = stone.Volume(0);
            var want = Stones.Pieces(size, 1);
            var watch = Stopwatch.StartNew();
            var pieces = MeshCut.Break(stone, new V3(size * 0.4f, size * 0.5f, 0), new V3(-1, 0, 0), want, 11);
            var ms = watch.Elapsed.TotalMilliseconds;
            var sum = pieces.Sum(p => p.Volume(0, 1));
            Check(pieces.Count >= Math.Min(want, 4) && pieces.Count <= 15, $"stones: one of {size} m falls into {pieces.Count} pieces (asked {want})");
            Check(Math.Abs(sum - whole) < whole * 0.01f, $"stones: the pieces of one of {size} m are the whole ({sum / whole * 100:0.0} %)");
            Check(pieces.All(p => Holes(p, 0, 1) == 0), $"stones: the pieces of one of {size} m are closed ({string.Join(",", pieces.Select(p => Holes(p, 0, 1)))})");
            Check(ms < 120, $"stones: broken in {ms:0} ms");
        }

        StoneAnswer Hit(float size, ImpactKind kind, float power, out StoneWounds wounds)
        {
            wounds = new StoneWounds { Size = size };

            return Stones.Strike(wounds, new Impact(kind, power, new V3(0, 0, 0), new V3(1, 0, 0), 1));
        }

        var pebble = Hit(0.06f, ImpactKind.Blow, 1, out _);
        var boulder = Hit(0.9f, ImpactKind.Blow, 12, out _);
        var crag = Hit(6, ImpactKind.Blow, 3, out var crags);
        Check(pebble.Moves && pebble.Leaves.Length > 10, $"stones: a pebble flies ({pebble.Leaves.Length:0} m/s)");
        Check(boulder.Moves && boulder.Leaves.Length < 3, $"stones: a boulder of 90 cm rolls ({boulder.Leaves.Length:0.0} m/s)");
        Check(!crag.Moves && !crag.Splits && crags.Cracked < 0.1f, "stones: a crag stands");
        Check(Hit(1.2f, ImpactKind.Blast, 30, out _).Splits && Hit(6, ImpactKind.Blast, 700, out _).Splits, "stones: a strong blast splits a boulder, a master's a crag");
        var icy = new StoneWounds { Size = 1.2f };
        icy.State.Frozen = 1;
        Stones.Strike(icy, new Impact(ImpactKind.Fire, 6, new V3(0, 0, 0), new V3(1, 0, 0), 1));
        Check(icy.Cracked > 0.3f, "stones: fire on frozen stone cracks it");
    }

    static void FireRules()
    {
        Fire Field(Func<float, float, Fuel> fuel, float wind, float rain, float seconds, out int most, out int burnt, out float head)
        {
            var fire = new Fire(fuel);
            var gone = new List<Fire.Cell>();
            fire.BurntOut += gone.Add;
            fire.Kindle(new V3(0, 100, 0), 1.2f, 6);
            most = 0;

            for (var t = 0f; t < seconds; t += 0.05f)
            {
                fire.Step(0.05f, wind, 0, rain);
                most = Math.Max(most, fire.Burning);
            }

            burnt = gone.Count;
            head = gone.Count > 0 ? gone.Max(c => c.X + 0.5f) : 0;

            return fire;
        }

        Fuel Dry(float x, float z) => new Fuel { Matter = Matter.Grass, Much = 0.8f, Y = 100 };
        Field(Dry, 0, 0, 25, out _, out var calm, out var near);
        Field(Dry, 5, 0, 25, out var windMost, out var windy, out var east);
        Field(Dry, 0, 0.9f, 25, out _, out var rained, out _);
        Field((x, z) => new Fuel { Matter = Matter.Grass, Much = 0.8f, Y = 100, State = new Matters.State { Wet = 1 } }, 0, 0, 25, out _, out var soaked, out _);
        Check(calm > 20 && windy > 20 && near > 3 && near < 12 && east > near * 1.6f, $"fire: it runs over dry grass, and faster down the wind (in 25 s {near:0.0} m in calm, {east:0.0} m in wind)");
        Check(rained < calm / 3 && soaked < calm / 3, $"fire: rain puts it out ({rained}), soaked grass hardly burns ({soaked})");
        Check(windMost <= Fire.MostCells, $"fire: never more than {Fire.MostCells} cells alight ({windMost})");
        Field((x, z) => Math.Abs(x) > 4 ? default : Dry(x, z), 3, 0, 60, out _, out var held, out _);
        Check(held > 10 && held <= 9 * 130, $"fire: bare ground stops it ({held} m²)");
        var f = Field(Dry, 0, 0, 6, out _, out _, out _);
        Check(f.Burning > 0 && f.Quench(new V3(0, 100, 0), 40) > 0 && f.Burning == 0, "fire: water puts it out");
    }

    static void ChainRules()
    {
        var place = new Meadow();
        var world = new LivingWorld(place, 10000);

        // A moon blade through three stems of bamboo and into the fourth.
        for (var i = 0; i < 6; i++)
        {
            place.Plant("Bamboo", 2 + i * 0.7f, 0, 9, 0.035f);
        }

        world.Strike(new Impact(ImpactKind.Cut, 0.16f, new V3(2, 101.2f, 0), new V3(1, 0, 0), 4), false);
        var felled = world.Trees.Values.Count(t => t.Down);
        Check(felled >= 2 && felled < 6, $"chain: a blade spends itself stem by stem ({felled} of 6 bamboos)");
        Check(world.Happenings.Count(h => h.Kind == Happening.What.TreeFell) == felled, "chain: every fall is told to the engine");
        Check(world.Soil.Squares.Count == 0, "chain: a blade at chest height leaves the ground alone");

        // The tree strikes the ground.
        world.Happenings.Clear();
        world.Landed(new V3(200, 100, 200), new V3(1, 0, 0), 14, 0.35f, 14, Matter.Pine);
        Check(world.Soil.Height(212, 200) < -0.02f && world.Soil.Height(212, 200) > -1, $"chain: a fallen pine dents the ground ({world.Soil.Height(212, 200):0.00} m)");
        Check(!world.Grows(212.5f, 200.5f) || !world.Grows(211.5f, 200.5f), "chain: and the grass under it is gone");

        // Lightning into a pine: the tree is alight, the grass catches, rain puts it out.
        place.Plant("Pine", 300, 300, 14, 0.3f);
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Lightning, 8, new V3(300.2f, 100.5f, 300), Down, 2));
        Check(world.Happenings.Any(h => h.Kind == Happening.What.TreeLit) && world.Fire.Burning > 0, "chain: lightning lights a pine and the grass at its foot");

        for (var t = 0f; t < 8; t += 0.05f)
        {
            world.Live(0.05f, 0, 2, 0, 0, 0);
        }

        var ran = world.Fire.Burning;
        Check(ran > 8 && !world.Grows(300.5f, 300.5f), $"chain: the fire runs through the grass ({ran} m² alight)");

        for (var t = 0f; t < 30; t += 0.05f)
        {
            world.Live(0.05f, 0.002f, 2, 0, 1, 0);
        }

        Check(world.Fire.Burning == 0, $"chain: rain puts it out ({world.Fire.Burning} left)");
        Check(world.Soil.StateAt(300.5f, 301.5f, out _).Burnt > 0.2f, "chain: the ground is black there");

        // A crater by the brook fills, cold freezes it, the ice bears a man and not a bear, fire opens it.
        world.Strike(new Impact(ImpactKind.Blast, 12, new V3(50, 100, 37.5f), Down, 4));
        var pool = world.PuddleAt(50, 37.5f);
        Check(pool != null && pool.Level == 0, "chain: a crater can hold water");

        for (var h = 0; h < 40; h++)
        {
            world.Live(0.1f, 0.05f, 0, 0, 0, 0);
        }

        Check(pool != null && pool.Level > 0.3f, $"chain: the brook runs into it ({pool?.Level:0.00} m of {pool?.Depth:0.00})");
        world.Strike(new Impact(ImpactKind.Cold, 4, new V3(50, pool.At.Y + pool.Level, 37.5f), Down, 3));
        var skin = world.Ice.At(50, 37.5f);
        Check(skin > 0.05f && world.Ice.Holds(50, 37.5f, 80) && !world.Ice.Holds(50, 37.5f, 900), $"chain: cold skins it with ice ({skin * 100:0} cm): it bears a man, not a bear");
        world.Strike(new Impact(ImpactKind.Fire, 4, new V3(50, pool.At.Y + pool.Level, 37.5f), Down, 3));
        Check(world.Ice.At(50, 37.5f) == 0 && world.Happenings.Any(h => h.Kind == Happening.What.Steam), "chain: fire melts it in steam");
        world.Strike(new Impact(ImpactKind.Blast, 12, new V3(150, 100, 150), Down, 4));
        var dry = world.PuddleAt(150, 150);

        for (var h = 0; h < 40; h++)
        {
            world.Live(0.1f, 0.05f, 0, 0, 1, 0);
        }

        Check(dry != null && dry.Level > 0.2f && dry.Level < dry.Depth, $"chain: far from the brook the rain fills one ({dry?.Level:0.00} m)");

        // A boulder in the way of a blast.
        place.Rocks.Add(new StoneNear { Key = LivingWorld.KeyOf(400, 400), At = new V3(400, 100.5f, 400), Size = 1.2f });
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Blast, 30, new V3(399, 100, 400), Down, 5));
        var split = world.Happenings.FirstOrDefault(h => h.Kind == Happening.What.StoneSplit);
        Check(split.Key == LivingWorld.KeyOf(400, 400) && split.Count >= 5 && split.Dir.X > 0.5f, $"chain: a blast splits the boulder beside it into {split.Count}, away from itself");

        // Fire in the grass climbs the dry trees and leaves the green giant; rain puts them out; what burnt through falls.
        place.Grove.Clear();
        place.Plant("deadwood", 700, 700, 9, 0.2f, true);
        place.Plant("camphor", 703, 700, 40, 1.3f);
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Fire, 6, new V3(698, 100, 700), new V3(1, 0, 0), 3));

        for (var i = 0; i < 600; i++)
        {
            world.Live(0.1f, 0, 1.5f, 0, 0, 0);
        }

        var dead = world.Trees.TryGetValue(LivingWorld.KeyOf(700, 700), out var burnt) ? burnt : null;
        var giant = world.Trees.TryGetValue(LivingWorld.KeyOf(703, 700), out var green) ? green : null;
        Check(dead != null && dead.State.Burnt > 0.75f && dead.Leaves <= 0.01f && dead.Down && dead.Fell.X > 0.9f, $"chain: fire in the grass takes the dry tree, it burns through and falls with the wind (burnt {dead?.State.Burnt:0.00}, down {dead?.Down})");
        Check(giant == null || giant.State.Burnt == 0, "chain: a green giant stands through a grass fire");
        place.Plant("pine", 760, 700, 22, 0.35f);
        world.Strike(new Impact(ImpactKind.Lightning, 7, new V3(760, 101, 700), Down, 2));
        var lit = world.Alight.Count;
        world.Live(4, 0, 0, 0, 0, 0);
        var early = world.Trees[LivingWorld.KeyOf(760, 700)].State.Burnt;
        world.Strike(new Impact(ImpactKind.Water, 6, new V3(760, 101, 700), Down, 4));
        Check(lit == 1 && early > 0.03f && early < 0.3f && world.Alight.Count == 0, $"chain: lightning sets a pine alight, water puts it out ({early:0.00} burnt)");

        // Cold on the brook makes ice that bears a man; fire breaks it; the bed is never dug.
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Cold, 5, new V3(800, 100, 40), Down, 3));
        var floe = world.Ice.At(800, 40);
        var edge = world.Ice.At(802.6f, 40);
        Check(world.Ice.Holds(800, 40, 80) && !world.Ice.Holds(800, 40, 1500) && edge < floe * 0.6f, $"chain: cold lays ice on the brook ({floe * 100:0} cm in the middle, {edge * 100:0} near the edge): it bears a man, not a cart");
        world.Strike(new Impact(ImpactKind.Cold, 5, new V3(804, 100, 40), Down, 3));
        Check(world.Ice.At(802, 40) > edge && world.Ice.At(804, 40) > 0.05f, "chain: two blows of cold side by side make one field of ice");
        world.Strike(new Impact(ImpactKind.Fire, 9, new V3(800, 100, 40), Down, 3));
        Check(world.Ice.At(800, 40) == 0 && world.Happenings.Any(h => h.Kind == Happening.What.Steam), "chain: fire melts it");
        // From the bank the cold reaches the water by it, and lays no ice where there is none.
        world.Strike(new Impact(ImpactKind.Cold, 12, new V3(700, 100, 43), Down, 4));
        Check(world.Ice.At(700, 40.5f) > 0.03f && world.Ice.At(700, 43.5f) == 0, $"chain: cold on the bank skins the brook beside it ({world.Ice.At(700, 40.5f) * 100:0} cm), not the ground");
        var sheets = world.Ice.Sheets.Count;
        world.Strike(new Impact(ImpactKind.Cold, 12, new V3(700, 100, 300), Down, 4));
        Check(world.Ice.At(700, 300) == 0 && world.Ice.Sheets.Count == sheets, "chain: far from any water cold makes no ice");
        world.Strike(new Impact(ImpactKind.Blast, 20, new V3(800, 100, 40), Down, 4));
        Check(world.Soil.Height(800, 40) == 0 && world.Happenings.Any(h => h.Kind == Happening.What.Splash), "chain: a blast on the brook throws water, not its bed");

        // A blade that goes through a sapling has strength left for the next.
        place.Plant("bamboo", 900, 900, 12, 0.05f);
        var on = world.Strike(new Impact(ImpactKind.Cut, 3, new V3(900, 101.2f, 900), new V3(1, 0, 0), 0.8f), false);
        Check(on > 0.5f && on < 3 && world.Trees[LivingWorld.KeyOf(900, 900)].Down, $"chain: the blade flies on through a bamboo stem with {on:0.0} of 3 left");

        // The save, and a spoilt one.
        world.Day = 9;
        var saved = world.Save();
        var read = new LivingWorld(place, 10000) { Day = 9 };
        read.Load(saved);
        Check(read.Trees.Count == world.Trees.Count && read.Trees.Values.Count(t => t.Down) == world.Trees.Values.Count(t => t.Down) && read.Stones.Count == world.Stones.Count && read.Puddles.Count == world.Puddles.Count
            && read.Grows(300.5f, 300.5f) == world.Grows(300.5f, 300.5f) && Math.Abs(read.Soil.Height(50, 37.5f) - world.Soil.Height(50, 37.5f)) < 0.02f, "chain: the save brings all of it back");
        var (kx, kz) = LivingWorld.PlaceOf(LivingWorld.KeyOf(-9876.5f, 1234.4f));
        Check(Math.Abs(kx + 9876.5f) < 0.01f && Math.Abs(kz - 1234.4f) < 0.01f, $"chain: a tree's name tells where it stands ({kx:0.0}, {kz:0.0})");
        read.Day = 60;
        Check(read.Forget((x, z) => true) == 0 && read.Trees.Count > 0 && read.Forget((x, z) => false) > 0 && read.Trees.Count == 0, "chain: old wounds of the woods close where nobody looks");
        read.Load(saved.Substring(0, saved.Length / 2));
        read.Load(saved.Replace(";", ","));
        read.Load(null);
        Check(read.Trees.Count == 0 && read.Soil.Squares.Count == 0, "chain: a spoilt save leaves the world whole");
        notes.Add($"living: the test meadow's save is {saved.Length / 1024} KB");

        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 200; i++)
        {
            world.Strike(new Impact((ImpactKind)(i % 9), 5, new V3(600 + i * 3, 100, 600), new V3(1, -1, 0), 3));
        }

        Check(watch.ElapsedMilliseconds < 600, $"chain: two hundred strikes in {watch.ElapsedMilliseconds} ms");
        notes.Add($"living: two hundred strikes take {watch.ElapsedMilliseconds} ms");
    }
}
