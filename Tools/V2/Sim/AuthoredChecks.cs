using System;
using System.Collections.Generic;
using System.IO;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;

/// <summary>The models made by hand (Resources/Flora): every file the woods ask for is there, reads, keeps its budgets, and what is said to be climbed can be.</summary>
static class AuthoredChecks
{
    public static string Folder()
    {
        for (var at = new DirectoryInfo(Directory.GetCurrentDirectory()); at != null; at = at.Parent)
        {
            var folder = Path.Combine(at.FullName, "Assets", "GuWorld", "Resources", "Flora");

            if (Directory.Exists(folder))
            {
                return folder;
            }
        }

        return null;
    }

    public static void Run(Action<bool, string> check, List<string> report)
    {
        var folder = Folder();

        if (folder == null)
        {
            report.Add("authored: no Resources/Flora here, the generator grows the small trees");

            return;
        }

        Tried(check);
        var trees = 0;
        var climbed = 0;
        long bytes = 0;
        var most = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        foreach (var species in Trees.All)
        {
            foreach (var like in species.Models ?? new TreeModelled[0])
            {
                var path = Path.Combine(folder, like.Name + ".bytes");
                check(File.Exists(path), $"authored: {like.Name} is there");

                if (!File.Exists(path))
                {
                    continue;
                }

                var file = File.ReadAllBytes(path);
                bytes += file.Length;
                var model = Authored.Read(file, species);
                trees++;
                check(model.Name == like.Name && Math.Abs(model.Height - like.Height) < 0.11f, $"authored: {like.Name} is {model.Height:0.0} m, the table says {like.Height:0.0}");
                var budget = species.Id == "great_oak" ? 50000 : 16000;
                var near = model.Lods[0].Triangles;
                most = Math.Max(most, near);
                check(near > 0 && near <= budget, $"authored: {like.Name} has {near} triangles (at most {budget})");
                check((model.Lods[1].Triangles < near * 0.62f || near < 2500) && model.Lods[2].Triangles <= model.Lods[1].Triangles && model.Lods[3].Triangles <= 64, $"authored: {like.Name} thins with distance: {near}, {model.Lods[1].Triangles}, {model.Lods[2].Triangles}, {model.Lods[3].Triangles}");
                check(model.Collision != null && model.Collision.TriangleCount <= 2000, $"authored: {like.Name}'s solid has {model.Collision?.TriangleCount} triangles");

                foreach (var level in model.Lods)
                {
                    foreach (var part in level.Parts)
                    {
                        Sound(check, like.Name, part);

                        // A bough's card is turned to the eye by its corners' order: two at the stem, two at the tip, side by side.
                        if (part.Material.StartsWith("leaf:qm_bough"))
                        {
                            var uv = part.Mesh.Uvs;
                            var wrong = part.Mesh.VertexCount % 4;

                            for (var i = 0; i + 7 < uv.Count; i += 8)
                            {
                                wrong += Math.Abs(uv[i] - uv[i + 4]) < 0.01f && Math.Abs(uv[i + 2] - uv[i + 6]) < 0.01f && uv[i + 5] > uv[i + 1] + 0.1f && uv[i + 7] > uv[i + 3] + 0.1f && Math.Abs(uv[i] - uv[i + 2]) > 0.1f ? 0 : 1;
                            }

                            check(wrong == 0 && part.Mesh.Triangles.Count == part.Mesh.VertexCount / 4 * 6, $"authored: {like.Name}'s boughs are laid stem first ({wrong} are not)");
                        }
                    }
                }

                // The way up: each foothold within a jump of the last (1.3 m up, 2.6 m far, with a hand's reach over).
                if (model.Steps.Length > 0)
                {
                    climbed++;
                    var worst = 0f;

                    for (var i = 1; i < model.Steps.Length; i++)
                    {
                        var a = model.Steps[i - 1];
                        var b = model.Steps[i];
                        var far = (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
                        worst = Math.Max(worst, Math.Max((b.Y - a.Y) / 2.25f, far / 2.7f));
                    }

                    check(worst <= 1, $"authored: {like.Name}'s way up needs no longer jump than the hero's ({worst:0.00} of it)");
                    check(model.Climb.Count > 1, $"authored: {like.Name} has limbs to stand on");
                }
            }
        }

        var things = 0;

        foreach (var set in new[] { Authored.Stones, Authored.Bushes })
        {
            foreach (var like in set)
            {
                var path = Path.Combine(folder, like.Name + ".bytes");
                check(File.Exists(path), $"authored: {like.Name} is there");

                if (!File.Exists(path))
                {
                    continue;
                }

                var file = File.ReadAllBytes(path);
                bytes += file.Length;
                var model = Authored.Read(file, Trees.WildPlum);
                things++;
                check(model.Lods[0].Triangles <= (set == Authored.Bushes ? 2100 : 8000), $"authored: {like.Name} has {model.Lods[0].Triangles} triangles");
                check(set == Authored.Bushes || model.Collision != null, $"authored: {like.Name} is solid");

                foreach (var part in model.Lods[0].Parts)
                {
                    Sound(check, like.Name, part);
                }
            }
        }

        // The ground's growth: every look of the grass is there, one part, light, thinner with distance.
        var plants = 0;
        var heaviest = 0;

        for (var kind = 0; kind < Grass.Kinds; kind++)
        {
            foreach (var name in Grass.Models[kind])
            {
                var path = Path.Combine(folder, name + ".bytes");
                check(File.Exists(path), $"authored: {name} is there");

                if (!File.Exists(path))
                {
                    continue;
                }

                var file = File.ReadAllBytes(path);
                bytes += file.Length;
                var model = Authored.Read(file, Trees.WildPlum);
                plants++;
                var near = model.Lods[0].Triangles;
                heaviest = Math.Max(heaviest, near);
                var budget = kind == Grass.Tufts || kind == Grass.Tall ? 240 : 1900;
                check(model.Lods[0].Parts.Count == 1 && near > 0 && near <= budget && model.Lods[1].Triangles < near && model.Lods[2].Triangles <= model.Lods[1].Triangles && model.Lods[2].Triangles <= (kind == Grass.Mushroom ? 500 : 100), $"authored: {name}: {model.Lods[0].Parts.Count} parts, {near}, {model.Lods[1].Triangles}, {model.Lods[2].Triangles} triangles");

                for (var level = 0; level < 3; level++)
                {
                    Sound(check, name, model.Lods[level].Parts[0]);
                    var (longer, torn) = Drawn(model.Lods[level].Parts[0].Mesh);
                    check(torn < 0.10f, $"authored: {name} level {level}: a storm tears a leaf: {torn:0.00} m longer, {longer:0.0} times its length");
                }
            }
        }

        check(climbed >= 12, $"authored: {climbed} trees can be climbed");

        // The woods choose among them by height: over many trees every upright model is worn by some.
        var library = new TreeLibrary(1);

        foreach (var species in Trees.All)
        {
            if (species.Models == null)
            {
                continue;
            }

            var worn = new HashSet<int>();

            for (var i = 0; i < 3000; i++)
            {
                var share = (i * 0.618f) % 1;
                var tree = new Instance { Kind = Strewn.Tree, Species = Biomes.KindIndex(species.Id), Seed = i * 7919, Height = species.MinHeight + (species.MaxHeight - species.MinHeight) * share * share, Lean = (i % 7) * 4 };
                var one = library.Choose(tree);
                worn.Add(one);
                var (_, scale) = library.Place(tree, species.Models[one].Height);

                if (scale < 0.7f || scale > 1.35f)
                {
                    check(false, $"authored: {species.Models[one].Name} is stretched to {scale:0.00}");

                    break;
                }
            }

            check(worn.Count == species.Models.Length, $"authored: {species.Id} wears {worn.Count} of its {species.Models.Length} models");
        }

        report.Add($"authored: {trees} trees ({climbed} climbed), {things} stones and bushes, {plants} small plants (at most {heaviest} triangles), {bytes / 1048576f:0.0} MB, the heaviest {most} triangles, read in {watch.ElapsedMilliseconds} ms");
    }

    /// <summary>How much longer a storm makes a side of a leaf (Grass.shader's `Bowed`, the strongest gust): the worst of those drawn out by more than half, in times and in metres. A long leaf bent over gains a fifth or so.</summary>
    static (float times, float metres) Drawn(MeshData mesh)
    {
        const float lean = 0.95f;
        float times = 1, metres = 0;

        V3 Bowed(int v)
        {
            var y = Math.Max(0, mesh.Positions[v * 3 + 1]);
            var over = lean * mesh.Colours[v * 4 + 3];
            var upright = 1 / (float)Math.Sqrt(1 + over * over);

            return new V3(mesh.Positions[v * 3] + over * y * upright, mesh.Positions[v * 3 + 1] - y * (1 - upright), mesh.Positions[v * 3 + 2]);
        }

        for (var i = 0; i < mesh.Triangles.Count; i++)
        {
            int a = mesh.Triangles[i], b = mesh.Triangles[i % 3 == 2 ? i - 2 : i + 1];
            var still = new V3(mesh.Positions[a * 3] - mesh.Positions[b * 3], mesh.Positions[a * 3 + 1] - mesh.Positions[b * 3 + 1], mesh.Positions[a * 3 + 2] - mesh.Positions[b * 3 + 2]);
            V3 p = Bowed(a), q = Bowed(b);
            var was = (float)Math.Sqrt(still.X * still.X + still.Y * still.Y + still.Z * still.Z);
            var now = (float)Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y) + (p.Z - q.Z) * (p.Z - q.Z));

            if (now > was * 1.5f && now - was > metres)
            {
                metres = now - was;
                times = now / Math.Max(0.001f, was);
            }
        }

        return (times, metres);
    }

    static void Sound(Action<bool, string> check, string name, TreePart part)
    {
        var mesh = part.Mesh;
        var bad = mesh.Normals.Count != mesh.Positions.Count || mesh.Uvs.Count != mesh.VertexCount * 2 || mesh.Colours.Count != mesh.VertexCount * 4;

        foreach (var corner in mesh.Triangles)
        {
            bad |= corner < 0 || corner >= mesh.VertexCount;
        }

        foreach (var x in mesh.Positions)
        {
            bad |= float.IsNaN(x) || Math.Abs(x) > 60;
        }

        // The winding is the engine's. A face turned over goes along the edge it shares with its neighbour the same way
        // the neighbour does; a whole branch turned over looks against its own normals. (Normals alone do not tell: they
        // are smoothed over forks and folds. Leaves are drawn from both sides.)
        if (!bad && (part.Material.StartsWith("bark:") || part.Material.StartsWith("rock:")))
        {
            var (turned, inward, branches) = Turned(mesh, out var where);
            // (The marsh's snags: the blunt ends of two limbs touch the trunk corner to corner, and the edges there are counted twice. No face of theirs looks against its normals.)
            check(turned <= (name.StartsWith("Marsh_Snag") ? 15 : 0) && inward == 0, $"authored: {name} {part.Material}: {turned} faces and {inward} of {branches} branches are turned over{where}");
        }

        check(!bad, $"authored: {name} {part.Material} is sound");
    }

    /// <summary>Faces turned over against their neighbours, and whole branches turned over against their normals.</summary>
    static (int faces, int branches, int all) Turned(MeshData mesh) => Turned(mesh, out _);

    static (int faces, int branches, int all) Turned(MeshData mesh, out string where)
    {
        where = "";
        var places = new Dictionary<(float, float, float), int>();
        var same = new int[mesh.VertexCount];
        var up = new int[mesh.VertexCount];

        for (var v = 0; v < same.Length; v++)
        {
            var place = (mesh.Positions[v * 3], mesh.Positions[v * 3 + 1], mesh.Positions[v * 3 + 2]);

            if (!places.TryGetValue(place, out var first))
            {
                places[place] = first = v;
            }

            same[v] = up[v] = first;
        }

        int Root(int x)
        {
            while (up[x] != x)
            {
                x = up[x] = up[up[x]];
            }

            return x;
        }

        var edges = new HashSet<long>();
        var turned = 0;

        for (var i = 0; i + 2 < mesh.Triangles.Count; i += 3)
        {
            var a = same[mesh.Triangles[i]];
            var b = same[mesh.Triangles[i + 1]];
            var c = same[mesh.Triangles[i + 2]];

            if (a == b || b == c || a == c)
            {
                continue;
            }

            turned += edges.Add((long)a << 32 | (uint)b) ? 0 : 1;
            turned += edges.Add((long)b << 32 | (uint)c) ? 0 : 1;
            turned += edges.Add((long)c << 32 | (uint)a) ? 0 : 1;
            up[Root(a)] = Root(b);
            up[Root(b)] = Root(c);
        }

        var sides = new Dictionary<int, float>();

        for (var i = 0; i + 2 < mesh.Triangles.Count; i += 3)
        {
            V3 P(int k) => new V3(mesh.Positions[mesh.Triangles[i + k] * 3], mesh.Positions[mesh.Triangles[i + k] * 3 + 1], mesh.Positions[mesh.Triangles[i + k] * 3 + 2]);
            V3 N(int k) => new V3(mesh.Normals[mesh.Triangles[i + k] * 3], mesh.Normals[mesh.Triangles[i + k] * 3 + 1], mesh.Normals[mesh.Triangles[i + k] * 3 + 2]);
            var n = V3.Cross(P(1) - P(0), P(2) - P(0));
            var root = Root(same[mesh.Triangles[i]]);
            sides.TryGetValue(root, out var side);
            sides[root] = side + (V3.Dot(n, N(0) + N(1) + N(2)) >= 0 ? n.Length : -n.Length);
        }

        var inward = 0;

        foreach (var (root, side) in sides)
        {
            // A crumb smaller than a fingernail (the plain levels leave some) is nobody's branch.
            if (side >= -0.0006f)
            {
                continue;
            }

            inward++;
            var faces = 0;

            for (var i = 0; i + 2 < mesh.Triangles.Count; i += 3)
            {
                faces += Root(same[mesh.Triangles[i]]) == root ? 1 : 0;
            }

            where += $"; {faces} faces about {mesh.Positions[root * 3]:0.00}, {mesh.Positions[root * 3 + 1]:0.00}, {mesh.Positions[root * 3 + 2]:0.00} ({side * 5000:0.000} cm2)";
        }

        return (turned, inward, sides.Count);
    }

    /// <summary>The check itself is checked: two pyramids, sound; one face turned; one of them turned whole.</summary>
    static void Tried(Action<bool, string> check)
    {
        var mesh = new MeshData();

        for (var one = 0; one < 2; one++)
        {
            var corners = new[] { new V3(1, 0, 0), new V3(-1, 0, 1), new V3(-1, 0, -1), new V3(0, 2, 0) };
            var middle = new V3(-0.25f, 0.5f, 0);

            foreach (var p in corners)
            {
                var n = (p - middle).Normalized;
                mesh.Positions.AddRange(new[] { p.X + one * 5, p.Y, p.Z });
                mesh.Normals.AddRange(new[] { n.X, n.Y, n.Z });
            }

            foreach (var (a, b, c) in new[] { (0, 1, 2), (0, 3, 1), (1, 3, 2), (2, 3, 0) })
            {
                var n = V3.Cross(corners[b] - corners[a], corners[c] - corners[a]);
                var outward = V3.Dot(n, corners[a] + corners[b] + corners[c] - middle * 3) >= 0;
                mesh.Triangles.AddRange(new[] { one * 4 + a, one * 4 + (outward ? b : c), one * 4 + (outward ? c : b) });
            }
        }

        check(Turned(mesh) == (0, 0, 2), $"authored: sound pyramids pass {Turned(mesh)}");
        (mesh.Triangles[1], mesh.Triangles[2]) = (mesh.Triangles[2], mesh.Triangles[1]);
        check(Turned(mesh).faces > 0, "authored: one face turned over is seen");
        (mesh.Triangles[1], mesh.Triangles[2]) = (mesh.Triangles[2], mesh.Triangles[1]);

        for (var i = 12; i < 24; i += 3)
        {
            (mesh.Triangles[i + 1], mesh.Triangles[i + 2]) = (mesh.Triangles[i + 2], mesh.Triangles[i + 1]);
        }

        check(Turned(mesh) == (0, 1, 2), $"authored: a branch turned over whole is seen {Turned(mesh)}");
    }
}
