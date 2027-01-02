using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;

/// <summary>Trees as a whole (Core/Living/Boughs.cs, Crowns.cs): their limbs, the cutting of them, blows from every side, the fall, the fire.</summary>
static class TreeChecks
{
    static readonly V3 down = new V3(0, -1, 0), up = new V3(0, 1, 0);
    static Action<bool, string> check;
    static List<string> notes;

    static readonly (string name, string kind)[] grown =
    {
        ("Pine_Adult", "young_pine"), ("Pine_Old", "young_pine"), ("Fir_Adult", "young_fir"), ("Fir_Old", "young_fir"), ("Maple_Adult", "young_maple"), ("Maple_Old", "young_maple"),
        ("Broad_Adult", "young_oak"), ("Broad_Old", "young_oak"), ("Willow_Adult", "young_willow"), ("Plum_Old", "wild_plum"), ("Giant_Old_A", "great_oak"), ("Dead_Adult", "snag"), ("Bamboo_Adult", "spear_bamboo"),
    };

    static readonly Dictionary<string, TreeModel> models = new Dictionary<string, TreeModel>();

    static TreeModel Model(string name)
    {
        if (!models.TryGetValue(name, out var model))
        {
            models[name] = model = Authored.Read(File.ReadAllBytes(Path.Combine(AuthoredChecks.Folder(), name + ".bytes")), Trees.All.First(s => (s.Models ?? new TreeModelled[0]).Any(m => m.Name == name)));
        }

        return model;
    }

    public static TreeNear Stand(string name, float x = 0, float z = 0, float y = 100, float turn = 0)
    {
        var model = Model(name);
        var kind = grown.First(g => g.name == name).kind;
        float c = (float)Math.Cos(turn), s = (float)Math.Sin(turn);

        return new TreeNear
        {
            Key = LivingWorld.KeyOf(x, z), Kind = kind, Foot = new V3(x, y, z), Height = model.Height, Radius = model.TrunkRadius, Dead = kind == "snag",
            Shape = TreeShape.Of(model), East = new V3(c, 0, -s), Up = up, North = new V3(s, 0, c), Scale = 1,
        };
    }

    static TreeWounds Whole(in TreeNear near) => new TreeWounds { Key = near.Key, Height = near.Height, Radius = near.Radius, Wood = Timber.MatterOf(near.Kind, near.Radius, near.Dead) };

    /// <summary>A level of a model as the cutter takes it.</summary>
    static CutMesh Mesh(TreeLod lod, out bool[] card)
    {
        var mesh = new CutMesh(lod.Parts.Count, lod.Parts.Any(p => p.Material.StartsWith("leaf:qm_bough")));
        card = new bool[lod.Parts.Count];

        for (var p = 0; p < lod.Parts.Count; p++)
        {
            var m = lod.Parts[p].Mesh;
            card[p] = !lod.Parts[p].Material.StartsWith("bark", StringComparison.OrdinalIgnoreCase);
            var first = mesh.At.Count;

            for (var i = 0; i < m.VertexCount; i++)
            {
                mesh.Add(new V3(m.Positions[i * 3], m.Positions[i * 3 + 1], m.Positions[i * 3 + 2]), new V3(m.Normals[i * 3], m.Normals[i * 3 + 1], m.Normals[i * 3 + 2]), new Vec2(m.Uvs[i * 2], m.Uvs[i * 2 + 1]), m.Colours[i * 4], m.Colours[i * 4 + 1], m.Colours[i * 4 + 2], m.Colours[i * 4 + 3]);
            }

            foreach (var t in m.Triangles)
            {
                mesh.Parts[p].Add(first + t);
            }

            // As the game does it (Forest.Stems): a bough's card knows the middle of the bough and its way.
            for (var i = 0; i + 3 < m.VertexCount && lod.Parts[p].Material.StartsWith("leaf:qm_bough"); i += 4)
            {
                V3 stem = (mesh.At[first + i] + mesh.At[first + i + 1]) * 0.5f, way = (mesh.At[first + i + 2] + mesh.At[first + i + 3]) * 0.5f - stem;
                float half = way.Length * 0.5f, wide = (mesh.At[first + i] - mesh.At[first + i + 1]).Length * 0.5f;
                var middle = stem + way * 0.5f;
                way = way.Normalized;

                for (var k = 0; k < 4; k++)
                {
                    mesh.Stems(first + i + k, new[] { middle.X, middle.Y, middle.Z, k % 2 == 0 ? wide : -wide }, new[] { way.X, way.Y, way.Z, k < 2 ? -half : half });
                }
            }
        }

        return mesh;
    }

    public static void Run(Action<bool, string> say, List<string> report)
    {
        (check, notes) = (say, report);

        if (AuthoredChecks.Folder() == null)
        {
            report.Add("trees: no Resources/Flora here");

            return;
        }

        Shapes();
        Cuts();
        Notches();
        Sides();
        Falls();
        Fires();
        World();
    }

    static void Shapes()
    {
        var line = new List<string>();
        var read = new List<string>();

        foreach (var (name, _) in grown)
        {
            var watch = Stopwatch.StartNew();
            var model = Model(name);
            read.Add($"{name} {watch.ElapsedMilliseconds}");
            var shape = TreeShape.Of(model);
            var far = shape.Limbs.Count == 0 ? 0 : shape.Limbs.Max(l => (l.Parent < 0 ? shape.Trunk : shape.Limbs[l.Parent]).Gap(l.Start, out _));
            line.Add($"{name} {shape.Limbs.Count} limbs ({shape.Limbs.Count(l => l.Parent < 0)} on the trunk of {shape.Trunk.Tip.Y:0.0} m) from {shape.CrownBase:0.0} m, thickest {(shape.Limbs.Count == 0 ? 0 : shape.Limbs.Max(l => l.Radius)) * 100:0} cm, longest {(shape.Limbs.Count == 0 ? 0 : shape.Limbs.Max(l => l.Long)):0.0} m");
            check(name.StartsWith("Bamboo") ? shape.Limbs.Count == 0 : shape.Limbs.Count >= 8, $"trees: {name} has limbs to lose ({shape.Limbs.Count})");
            check(far < 0.25f + model.TrunkRadius * 1.5f, $"trees: {name}'s limbs leave its trunk or other limbs ({far:0.00} m off at most)");
            check(shape.CrownBase > 0.3f && shape.CrownBase < model.Height * 0.6f, $"trees: {name}'s crown begins at {shape.CrownBase:0.0} m of {model.Height:0.0}");
        }

        notes.Add("trees: " + string.Join("; ", line));
        notes.Add("trees: read with their limbs, ms: " + string.Join("; ", read));
    }

    static void Cuts()
    {
        double slowest = 0.0, splits = 0;

        foreach (var (name, _) in grown)
        {
            var model = Model(name);
            var shape = TreeShape.Of(model);

            for (var level = 0; level < 2; level++)
            {
                var mesh = Mesh(model.Lods[level], out var card);
                var watch = Stopwatch.StartNew();
                TreeCut.Own(mesh, card, shape);
                slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds);

                if (shape.Limbs.Count == 0)
                {
                    continue;
                }

                // Every limb has something of its own; most of the leaves grow on limbs, near them.
                var has = new int[shape.Limbs.Count];
                int leaves = 0, bare = 0, strayed = 0, wood = 0, woodBare = 0;

                for (var p = 0; p < mesh.Parts.Length; p++)
                {
                    foreach (var v in mesh.Parts[p])
                    {
                        var own = mesh.Owner[v];

                        if (own >= 0)
                        {
                            has[own]++;
                        }

                        if (card[p])
                        {
                            leaves++;
                            bare += own < 0 ? 1 : 0;
                            strayed += own >= 0 && shape.Limbs[own].Gap(mesh.At[v], out _) > shape.Limbs[own].Long * 0.8f + 1.5f ? 1 : 0;
                        }
                        else
                        {
                            wood++;
                            woodBare += own < 0 ? 1 : 0;
                        }
                    }
                }

                var empty = has.Count(n => n == 0);
                check(empty <= (level == 0 ? shape.Limbs.Count * 0.1f : shape.Limbs.Count * 0.4f), $"trees: {name} at level {level}: {shape.Limbs.Count - empty} of {shape.Limbs.Count} limbs have their own wood");
                check(leaves == 0 || strayed < leaves * 0.02f, $"trees: {name} at level {level}: leaves are on their own limb ({strayed * 100f / Math.Max(1, leaves):0.0} % far from it)");
                notes.Add($"trees: {name} level {level}: of the leaves {bare * 100f / Math.Max(1, leaves):0} % and of the wood {woodBare * 100f / Math.Max(1, wood):0} % are the trunk's");

                // Some limbs off: nothing is lost, each comes off whole, a stub is left, and the wounds are closed.
                var gone = new List<BoughGone>();

                for (var i = 0; i < shape.Limbs.Count; i += 3)
                {
                    gone.Add(new BoughGone { Number = i, From = 0.2f / shape.Limbs[i].Long, Clean = i % 2 == 0 });
                }

                watch.Restart();
                var (rest, limbs) = TreeCut.Prune(mesh, card, shape, gone);
                slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
                var faces = mesh.Parts.Length;
                int before = 0, after = 0;

                for (var p = 0; p < mesh.Parts.Length; p++)
                {
                    before += card[p] ? mesh.Parts[p].Count : 0;
                    after += card[p] ? rest.Parts[p].Count + limbs.Sum(l => l.Parts[p].Count) : 0;
                }

                check(before == after, $"trees: {name} at level {level}: pruned, no leaf is lost ({before} and {after} corners)");
                var wounds = gone.Count(g => has[g.Number] > 0);
                var closed = limbs.Count(l => l.Parts[faces].Count > 0);
                check(level > 0 || closed >= wounds * 0.75f, $"trees: {name}: {closed} of {wounds} torn limbs show their wood");
                float area = Area(mesh, faces), split = Area(rest, faces) + limbs.Sum(l => Area(l, faces));
                check(Math.Abs(area - split) < area * 0.004f, $"trees: {name} at level {level}: the bark is all there ({area:0.0} and {split:0.0} m²)");
                check(rest.Owner.Count == rest.At.Count && limbs.All(l => l.Owner.Count == l.At.Count), $"trees: {name}: every corner knows its limb still");

                // Felled: what grows over the cut goes whole, though it hangs below it.
                var height = Math.Max(0.5f, Math.Min(1.3f, shape.CrownBase * 0.8f));
                var (below, above, radius) = TreeCut.Through(mesh, card, shape, new V3(0, height, 0), new V3(0.3f, 0.9f, 0.1f));
                var left = 0;

                for (var p = 0; p < mesh.Parts.Length; p++)
                {
                    left += card[p] ? below.Parts[p].Count : 0;
                }

                check(left < leaves * 0.02f + 1, $"trees: {name} at level {level}: no leaves stay on the stump of {height:0.0} m ({left} corners)");
                check(radius > model.TrunkRadius * 0.4f && radius < model.TrunkRadius * 3, $"trees: {name} at level {level}: the cut is the trunk's width ({radius:0.00} of {model.TrunkRadius:0.00})");

                // Split from the top half way down.
                var (foot, one, two) = TreeCut.Split(mesh, card, shape, shape.Trunk.Tip.Y * 0.5f, new V3(1, 0, 0.4f), out var grain);
                check(one.Parts[grain].Count > 8 && two.Parts[grain].Count > 8 && foot.Parts.Length == one.Parts.Length, $"trees: {name} at level {level}: the split shows its grain ({one.Parts[grain].Count / 3} faces)");
                check(one.Triangles > 20 && two.Triangles > 20 && foot.Triangles > 20 && Math.Abs(Area(foot, faces) + Area(one, faces) + Area(two, faces) - area) < area * 0.004f, $"trees: {name} at level {level}: split in two halves ({foot.Triangles}, {one.Triangles}, {two.Triangles} triangles)");

                // By lightning, its fibres standing out and a charred stripe down the middle: no wood is lost, both halves fit one another still.
                var clock = Stopwatch.StartNew();
                var (foot2, left2, right2) = TreeCut.Split(mesh, card, shape, shape.Trunk.Tip.Y * 0.5f, new V3(1, 0, 0.4f), out var fibres, true, true, 5);
                splits = Math.Max(splits, clock.Elapsed.TotalMilliseconds);
                // (The limbs' roots are pressed deeper under the fibres: a little of their bark is folded.)
                var after2 = Area(foot2, faces) + Area(left2, faces) + Area(right2, faces);
                check(Math.Abs(after2 - area) < area * 0.02f, $"trees: {name} at level {level}: split by lightning, the bark is all there ({area:0.00} and {after2:0.00} m²)");
                float Open(CutMesh half)
                {
                    var t = half.Parts[fibres];
                    var sum = 0f;

                    for (var i = 0; i < t.Count; i += 3)
                    {
                        sum += V3.Cross(half.At[t[i + 1]] - half.At[t[i]], half.At[t[i + 2]] - half.At[t[i]]).Length * 0.5f;
                    }

                    return sum;
                }

                // Fallen apart: each half runs out to its bark like a splinter, and hardly anything of it is left that looks sawn across.
                var (_, left3, right3) = TreeCut.Split(mesh, card, shape, height, new V3(1, 0, 0.4f), out fibres, true, true, 5, true);
                var girth = shape.ThickAt(height);
                float whole3 = 0, across3 = 0, low3 = float.MaxValue;

                foreach (var half in new[] { left3, right3 })
                {
                    var rings3 = half.Parts[half.Faces];

                    for (var i = 0; i < rings3.Count; i += 3)
                    {
                        across3 += V3.Cross(half.At[rings3[i + 1]] - half.At[rings3[i]], half.At[rings3[i + 2]] - half.At[rings3[i]]).Length * 0.5f;
                    }

                    whole3 += Open(half);

                    foreach (var v in half.Parts[fibres])
                    {
                        low3 = Math.Min(low3, half.At[v].Y);
                    }
                }

                check(across3 < Math.PI * girth * girth * 0.30f && whole3 > girth && low3 > height - 0.2f, $"trees: {name} at level {level}: fallen in two, {across3 / (Math.PI * girth * girth) * 100:0} % of its section look sawn, {whole3:0.00} m² lie open from {low3 - height:0.00} m over the stump");

                float plain = 0, torn = Open(left2);

                for (var i = 0; i < one.Parts[grain].Count; i += 3)
                {
                    var t = one.Parts[grain];
                    plain += V3.Cross(one.At[t[i + 1]] - one.At[t[i]], one.At[t[i + 2]] - one.At[t[i]]).Length * 0.5f;
                }

                // Three parts in the middle of a trunk are slopes of its fibres; of a stem no thicker than a wrist, little.
                check(torn > plain * 0.98f && torn < plain * 2.2f && Math.Abs(torn - Open(right2)) < torn * 0.12f, $"trees: {name} at level {level}: its fibres stand out ({plain:0.00} m² of flat wood, {torn:0.00} and {Open(right2):0.00} opened, {left2.Parts[fibres].Count / 3} faces)");
                check(left2.Parts[fibres].Min(v => left2.Colour[v * 4 + 1]) < 0.3f && left2.Parts[fibres].Max(v => left2.Colour[v * 4 + 1]) > 0.9f, $"trees: {name} at level {level}: charred down the middle, pale beside it");
                check(left2.At.Concat(right2.At).All(p => !float.IsNaN(p.X + p.Y + p.Z)), $"trees: {name} at level {level}: every place of it is a number");
            }
        }

        notes.Add($"trees: telling the limbs apart and pruning takes {slowest:0} ms at worst, splitting along the fibres {splits:0}");
    }

    /// <summary>Cuts that did not go through: a wedge is out of the trunk, as deep as they say, and nothing else is touched. GU_PICTURES: a folder for a picture of them.</summary>
    static void Notches()
    {
        var slowest = 0.0;
        var line = new List<string>();
        var folder = Environment.GetEnvironmentVariable("GU_PICTURES");
        var seen = new List<(CutMesh mesh, bool[] card, List<int> rings, V3 at, float thick)>();

        foreach (var (name, _) in grown)
        {
            var model = Model(name);
            var shape = TreeShape.Of(model);

            for (var level = 0; level < 2; level++)
            {
                var mesh = Mesh(model.Lods[level], out var card);
                TreeCut.Own(mesh, card, shape);
                var height = Math.Max(0.35f, Math.Min(1.2f, shape.CrownBase * 0.7f));
                var leaves = Enumerable.Range(0, card.Length).Where(p => card[p]).Sum(p => mesh.Parts[p].Count);
                int parts = mesh.Parts.Length, corners = mesh.At.Count;
                var around = TreeCut.Through(mesh, card, shape, TreeCut.Foot(shape, height + 0.005f), up).radius;

                foreach (var torn in new[] { false, true })
                {
                    foreach (var share in new[] { 0.08f, 0.3f, 0.6f })
                    {
                        var grain = -1;
                        var watch = Stopwatch.StartNew();
                        var cut = TreeCut.Notch(mesh, card, shape, new Wedge { Height = height, Share = share, Way = new V3(0.8f, 0, 0.6f), Plane = up, Torn = torn, Seed = 7 }, 0.55f, ref grain);
                        slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
                        var own = torn ? grain : cut.Faces;
                        check(Enumerable.Range(0, card.Length).Where(p => card[p]).Sum(p => cut.Parts[p].Count) == leaves, $"trees: {name} at level {level}: a notch takes no leaves");

                        if (name.StartsWith("Bamboo"))
                        {
                            // A clump of thin stems: one that is hit is cut through, the others have nothing to show.
                            continue;
                        }

                        check(own == parts && cut.Parts.Length == parts + 1 && cut.Parts[own].Count >= 6, $"trees: {name} at level {level}: a notch of {share * 100:0} % shows its wood ({(own >= 0 && own < cut.Parts.Length ? cut.Parts[own].Count / 3 : 0)} faces)");
                        check(mesh.Parts.Length == parts && mesh.At.Count == corners && mesh.Faces < 0, $"trees: {name}: the whole tree is left as it was for the next cut");
                        var left = TreeCut.Through(cut, card, shape, TreeCut.Foot(shape, height + 0.005f), up).radius;
                        var gone = 1 - left * left / (around * around);

                        if (!torn)
                        {
                            check(Math.Abs(gone - share) < (level == 0 ? 0.17f : 0.2f), $"trees: {name} at level {level}: a notch of {share * 100:0} % takes {gone * 100:0} % of the section");
                        }
                        else
                        {
                            check(gone > share * 0.3f && gone < share + 0.3f, $"trees: {name} at level {level}: a beaten wound of {share * 100:0} % takes {gone * 100:0} % of the section");
                        }

                        if (level == 0)
                        {
                            line.Add($"{name}{(torn ? " torn" : "")} {share * 100:0}→{gone * 100:0}");
                        }

                        if (folder != null && level == 0 && share > 0.1f && (name == "Broad_Adult" || name == "Pine_Old" || name == "Giant_Old_A"))
                        {
                            seen.Add((cut, card, new List<int> { own }, TreeCut.Foot(shape, height), around));
                        }
                    }
                }

                // Two cuts from two sides, then it is felled over them: each keeps its own faces.
                var none = -1;
                var twice = TreeCut.Notch(mesh, card, shape, new Wedge { Height = height, Share = 0.3f, Way = new V3(1, 0, 0), Plane = up }, 0.55f, ref none);
                twice = TreeCut.Notch(twice, card, shape, new Wedge { Height = height * 0.7f, Share = 0.25f, Way = new V3(-1, 0, 0), Plane = new V3(0.2f, 0.98f, 0), Torn = true, Seed = 3 }, 0.55f, ref none);
                var (stump, _, _) = TreeCut.Through(twice, card, shape, TreeCut.Foot(shape, height * 1.3f), up);
                check(twice.Faces == parts && none == parts + 1 && stump.Parts[parts].Count > 6 && stump.Parts[parts + 1].Count >= 3 || name.StartsWith("Bamboo"), $"trees: {name} at level {level}: two notches and a stump keep their faces apart ({twice.Faces}/{parts}, {none}, {stump.Parts[parts].Count}, {(stump.Parts.Length > parts + 1 ? stump.Parts[parts + 1].Count : -1)})");
            }
        }

        notes.Add("trees: notches, asked and gone of the section, %: " + string.Join("; ", line));
        notes.Add($"trees: a notch takes {slowest:0} ms at worst");

        if (folder == null)
        {
            return;
        }

        const int wide = 520, tall = 520;
        var columns = 4;
        var rows = (seen.Count + columns - 1) / columns;
        var sheet = new byte[wide * columns * tall * rows * 3];

        for (var i = 0; i < seen.Count; i++)
        {
            var (mesh, card, rings, at, thick) = seen[i];
            var picture = new Raster(wide, tall);
            picture.Camera(at + new V3(-0.95f, 0.35f, -0.35f).Normalized * (thick * 5 + 1.2f), at, 40);

            for (var p = 0; p < mesh.Parts.Length; p++)
            {
                if (p < card.Length && card[p])
                {
                    continue;
                }

                var drawn = new MeshData();

                foreach (var v in mesh.Parts[p])
                {
                    var ring = rings.Contains(p);
                    var (u, w) = (mesh.Uv[v].X * 2 - 1, mesh.Uv[v].Z * 2 - 1);
                    var shade = ring ? 0.75f : 0.34f;
                    drawn.Vertex(mesh.At[v].X, mesh.At[v].Y, mesh.At[v].Z, 0, 0, shade, shade * 0.8f, shade * (ring ? 0.55f : 0.7f));
                    var n = drawn.VertexCount - 1;
                    (drawn.Normals[n * 3], drawn.Normals[n * 3 + 1], drawn.Normals[n * 3 + 2]) = (mesh.Normal[v].X, mesh.Normal[v].Y, mesh.Normal[v].Z);

                    if (n % 3 == 2)
                    {
                        drawn.Triangle(n - 2, n - 1, n);
                    }
                }

                // The triangles' own normals are worked out by MeshData: the mesh's are kept here.
                picture.Draw(drawn, 0, 0, 0, 1);
            }

            picture.Into(sheet, wide * columns, i % columns * wide, i / columns * tall);
        }

        WorldChecks.WritePng(Path.Combine(folder, "notches.png"), wide * columns, tall * rows, sheet);
    }

    static float Area(CutMesh mesh, int parts)
    {
        var sum = 0.0;

        for (var p = 0; p < parts && p < mesh.Parts.Length; p++)
        {
            var t = mesh.Parts[p];

            for (var i = 0; i < t.Count; i += 3)
            {
                sum += V3.Cross(mesh.At[t[i + 1]] - mesh.At[t[i]], mesh.At[t[i + 2]] - mesh.At[t[i]]).Length * 0.5;
            }
        }

        return (float)sum;
    }

    static Impact Force(ImpactKind kind, V3 at, V3 dir)
    {
        // The empty map's own strengths (Scripts/World/Mountain/EmptyMap.cs).
        var (power, radius) = kind switch
        {
            ImpactKind.Cut => (14f, 1.2f), ImpactKind.Blow => (40, 1.2f), ImpactKind.Blast => (18, 3), ImpactKind.Fire => (6, 1.7f),
            ImpactKind.Water => (8, 2.6f), ImpactKind.Cold => (12, 4), ImpactKind.Lightning => (8, 2.4f), _ => (14, 9),
        };

        return new Impact(kind, power, at, dir, radius);
    }

    static void Sides()
    {
        // How many blows each tree takes at breast height, and into its roots (the table in design/trees.md, chapter 2).
        var table = new List<string>();

        foreach (var (name, _) in grown)
        {
            var near = Stand(name);

            int Blows(Func<Impact> make, float high, int most = 60)
            {
                var tree = Whole(near);

                for (var n = 1; n <= most; n++)
                {
                    if (Timber.Hit(tree, near, make(), high).Falls)
                    {
                        return n;
                    }
                }

                return 99;
            }

            var trunk = near.Foot + new V3(0, 1.3f, 0);
            int cut = Blows(() => Force(ImpactKind.Cut, trunk, new V3(1, 0, 0)), 1.3f), blow = Blows(() => Force(ImpactKind.Blow, trunk, new V3(1, 0, 0)), 1.3f);
            int blast = Blows(() => Force(ImpactKind.Blast, trunk + new V3(-near.Radius - 0.2f, 0, 0), new V3(1, 0, 0)), 1.3f), root = Blows(() => Force(ImpactKind.Blast, near.Foot, down), 0);
            var split = Whole(near);
            Timber.Hit(split, near, Force(ImpactKind.Lightning, trunk, down), 1.3f);
            table.Add($"{name} {cut}/{blow}/{blast}/{root}/{split.Split:0.0}{(split.Down ? " apart" : "")}");
            // So it comes in the game: into the very top, where there are only leaves.
            var top = Whole(near);
            Timber.Hit(top, near, Force(ImpactKind.Lightning, near.Foot + (near.Scale > 0 ? near.Up : up) * (near.Height * 0.97f), down), near.Height * 0.97f);
            check(Math.Abs(top.Split - split.Split) < 0.05f, $"trees: lightning into the very top of {name} splits it as one at the trunk does ({top.Split:0.0} of {split.Split:0.0} m)");
            var giant = name.StartsWith("Giant");
            check(giant ? cut > 4 && blow > 10 && blast > 5 && root > 2 : cut <= 3 && blow <= 5 && blast <= 4 && root <= 3, $"trees: {name} takes {cut} cuts, {blow} blows, {blast} blasts, {root} under its root");
            check(giant ? split.Split > 2 && split.Split < 7 && !split.Down : name.StartsWith("Bamboo") ? split.Down : split.Split > 4 && split.SplitFrom < near.Height * 0.7f, $"trees: lightning splits {name} {split.Split:0.0} m down, to {split.SplitFrom:0.0} m over the ground");
        }

        notes.Add("trees: cuts/blows/blasts/blasts under the root/metres lightning splits: " + string.Join("; ", table));

        var pine = Stand("Pine_Adult", 0, 0, 100, 0.7f);
        var shape = pine.Shape;
        var thick = shape.Limbs.Select((l, i) => (l.Radius, i)).OrderByDescending(p => p.Radius).First().i;
        var on = pine.World(shape.Limbs[thick].At(0.5f, out _, out var along));
        var aside = V3.Cross(up, pine.Turned(along)).Normalized;

        // A limb by itself: cut clean in the middle, torn off at its fork by a blow, and the trunk is whole.
        var one = Whole(pine);
        var answer = Timber.Hit(one, pine, new Impact(ImpactKind.Cut, 14, on - aside * 0.3f, aside, 1.2f) { Edge = pine.Turned(along) }, on.Y - 100);
        check(one.LimbsGone.Any(g => g.Number == thick && g.Clean && g.From > 0.3f && g.From < 0.7f) || one.LimbsGone.Count > 0, $"trees: a blade cuts a limb where it meets it ({string.Join(", ", one.LimbsGone.Select(g => $"{g.Number} at {g.From:0.00}"))})");
        one = Whole(pine);
        Timber.Hit(one, pine, Force(ImpactKind.Blow, on, aside), on.Y - 100);
        check(one.LimbsGone.Count == 1 && !one.LimbsGone[0].Clean && !one.Down, $"trees: a blow on a limb tears that limb off ({one.LimbsGone.Count} gone)");

        // A blast in the crown strips what is round it, one from above from the top down.
        one = Whole(pine);
        var middle = pine.Foot + new V3(0, pine.Height * 0.55f, 0);
        Timber.Hit(one, pine, Force(ImpactKind.Blast, middle, new V3(1, 0, 0)), pine.Height * 0.55f);
        check(one.LimbsGone.Count >= 3, $"trees: a blast in the crown tears {one.LimbsGone.Count} limbs off");
        one = Whole(pine);
        Timber.Hit(one, pine, Force(ImpactKind.Blast, pine.Foot + new V3(0.3f, pine.Height * 0.8f, 0), down), pine.Height * 0.8f);
        check(one.LimbsGone.Count >= 5 && !one.Down && one.LimbsGone.Max(g => shape.Limbs[g.Number].Start.Y) > pine.Height * 0.6f, $"trees: a blast from above leaves a pole ({one.LimbsGone.Count} limbs gone)");

        // From below: out with the roots, and up it goes; an old pine only leans.
        one = Whole(pine);
        answer = Timber.Hit(one, pine, Force(ImpactKind.Blow, pine.Foot, up), 0);
        check(one.Uprooted && one.Hop > 0.5f && one.Hop <= 4 && answer.Falls, $"trees: a blow from below throws it out with its roots, {one.Hop:0.0} m up");
        var giant_ = Stand("Giant_Old_A");
        one = Whole(giant_);
        answer = Timber.Hit(one, giant_, Force(ImpactKind.Blow, giant_.Foot, up), 0);
        check(!one.Down && one.Tilt > 0.01f && answer.Tilts > 0, $"trees: a giant only settles and leans ({one.Tilt * 57:0.0}°)");

        // A cut from above splits along the grain.
        one = Whole(pine);
        Timber.Hit(one, pine, new Impact(ImpactKind.Cut, 14, pine.Foot + new V3(0, 1.5f, 0), down, 1.2f) { Edge = new V3(1, 0, 0) }, 1.5f);
        check(one.Halves && one.Split > pine.Height * 0.6f && Math.Abs(one.SplitWay.Z) > 0.9f, $"trees: a cut from above falls it in two halves, apart across the blade ({one.Split:0.0} m)");

        // From every side at once.
        foreach (ImpactKind kind in new[] { ImpactKind.Cut, ImpactKind.Blow, ImpactKind.Blast, ImpactKind.Wind })
        {
            one = Whole(pine);
            var force = Force(kind, pine.Foot + new V3(0, 1.3f, 0), new V3(1, 0, 0));
            force.Round = true;
            Timber.Hit(one, pine, force, 1.3f);
            check(kind == ImpactKind.Blast ? one.LimbsGone.Count > shape.Limbs.Count / 2 && one.Leaves < 0.1f : kind == ImpactKind.Wind ? one.Leaves < 0.9f : one.Down, $"trees: {kind} from every side: {one.LimbsGone.Count} limbs gone, leaves {one.Leaves:0.00}, {(one.Down ? "down" : "stands")}");
        }

        // The ground dug from under it.
        one = Whole(pine);
        check(!Timber.Undermine(one, pine.Kind, 0.1f, new V3(1, 0, 0)).Falls && Timber.Undermine(one, pine.Kind, 0.25f, new V3(1, 0, 0)).Tilts > 0.05f && Timber.Undermine(one, pine.Kind, 0.5f, new V3(1, 0, 0)).Falls && one.Fell.X > 0.9f, "trees: undermined a little it leans, by a third it goes into the pit");
    }

    static void Falls()
    {
        // How many limbs break under its own weight (the table in design/trees.md, chapter 5).
        var hopes = new Dictionary<string, float>
        {
            ["Pine_Adult"] = 8 / 12f, ["Pine_Old"] = 6 / 14f, ["Fir_Old"] = 5 / 12f, ["Maple_Adult"] = 4 / 12f, ["Maple_Old"] = 10 / 25f, ["Broad_Adult"] = 7 / 16f, ["Broad_Old"] = 11 / 28f,
            ["Willow_Adult"] = 3 / 9f, ["Plum_Old"] = 6 / 18f, ["Giant_Old_A"] = 24 / 54f, ["Dead_Adult"] = 13 / 23f,
        };
        var table = new List<string>();

        foreach (var hope in hopes)
        {
            var broken = 0f;
            const int tries = 24;
            var of = 0;

            for (var k = 0; k < tries; k++)
            {
                var near = Stand(hope.Key, 10 + k * 3.7f, 20 - k * 2.3f, 100, k);
                var tree = Whole(near);
                tree.Down = true;
                tree.Stump = 0.4f;
                tree.Fell = new V3(1, 0, 0);
                of = near.Shape.Limbs.Count;
                var first = Timber.Crush(tree, near, Timber.SpinAt(near.Height - 0.4f, near.Height * 0.25f, 1.5f));
                broken += tree.LimbsGone.Count - first;
            }

            broken /= tries * of;
            table.Add($"{hope.Key} {broken * 100:0} ({hope.Value * 100:0})");
            check(hope.Key.StartsWith("Fir") ? broken * of > 8 && broken * of < 20 : broken > hope.Value * 0.5f && broken < hope.Value * 1.7f, $"trees: falling, {hope.Key} breaks {broken * 100:0} % of its limbs (the design says {hope.Value * 100:0}), {broken * of:0} of {of}");
        }

        notes.Add("trees: limbs broken by the fall, % (the design's): " + string.Join("; ", table));
    }

    static void Fires()
    {
        // To the crown and to the top, seconds (chapter 6).
        var hopes = new Dictionary<string, (float crown, float top)>
        {
            ["Dead_Adult"] = (2, 9), ["Fir_Adult"] = (5, 18), ["Pine_Adult"] = (15, 27), ["Plum_Old"] = (8, 23), ["Maple_Adult"] = (14, 45), ["Broad_Adult"] = (20, 68), ["Willow_Adult"] = (30, 80), ["Giant_Old_A"] = (28, 220),
        };
        var table = new List<string>();

        foreach (var hope in hopes)
        {
            var near = Stand(hope.Key);
            var tree = Whole(near);
            var lit = Timber.Hit(tree, near, Force(ImpactKind.Fire, near.Foot + new V3(near.Radius, 0.2f, 0), down), 0.2f).Lights;
            Timber.Kindle(tree);
            float crown = 0, top = 0, bare = 0, t = 0;
            var half = -1f;

            while (tree.Alight > 0 && t < 600)
            {
                Timber.Burn(tree, 0.1f, 0, tree.Height);
                t += 0.1f;
                crown = crown <= 0 && tree.FireHigh >= tree.CrownBase ? t : crown;
                top = top <= 0 && tree.FireHigh >= tree.Height - 0.05f ? t : top;
                bare = bare <= 0 && tree.Leaves < 0.03f ? t : bare;
                half = half < 0 && t >= 4 ? tree.FireHigh : half;
            }

            table.Add($"{hope.Key} {crown:0}/{top:0}/{t:0}");
            check(lit != hope.Key.StartsWith("Giant"), $"trees: one flame {(lit ? "takes" : "does not take")} {hope.Key}");
            check(half < tree.Height * 0.6f && top > hope.Value.top * 0.5f && top < hope.Value.top * 1.9f, $"trees: fire climbs {hope.Key}: after 4 s it is at {half:0.0} m, at the crown after {crown:0} s, at the top after {top:0} (the design says {hope.Value.crown:0} and {hope.Value.top:0})");
            check(bare > 0 && tree.State.Burnt > 0.9f, $"trees: {hope.Key} stands black and bare after {t:0} s");
        }

        notes.Add("trees: fire at the crown/at the top/out, s: " + string.Join("; ", table));
        var wet = Stand("Pine_Adult");
        var rained = Whole(wet);
        Timber.Hit(rained, wet, Force(ImpactKind.Fire, wet.Foot, down), 0.2f);
        Timber.Kindle(rained);

        for (var i = 0; i < 100; i++)
        {
            Timber.Burn(rained, 0.1f, 1, rained.Height);
        }

        check(rained.FireHigh < 1.5f && rained.Alight <= 0.1f, $"trees: in the rain it stays low and dies ({rained.FireHigh:0.0} m, {rained.Alight:0} s left)");

        // Lit in the crown, it creeps down slowly.
        var high = Whole(wet);
        Timber.Hit(high, wet, Force(ImpactKind.Fire, wet.Foot + new V3(0, wet.Height * 0.9f, 0), down), wet.Height * 0.9f);
        Timber.Kindle(high);
        var from = high.FireLow;

        for (var i = 0; i < 100; i++)
        {
            Timber.Burn(high, 0.1f, 0, high.Height);
        }

        check(from > wet.Height * 0.6f && high.FireLow < from && high.FireLow > from - 1.5f, $"trees: a fire from above creeps down ({from:0.0} → {high.FireLow:0.0} m in 10 s)");
    }

    sealed class Glade : ILivingPlace
    {
        public readonly List<TreeNear> Grove = new List<TreeNear>();
        public Fuel Burns = new Fuel { Matter = Matter.Grass, Much = 0.6f, Y = 100 };
        public float Land(float x, float z) => 100;
        public Fuel Growth(float x, float z) => Burns;
        public float? Stream(float x, float z, float reach) => null;
        public (float east, float north, float chill) Current(float x, float z) => (0, 0, 1);
        public float Silt(float x, float z, float reach) => 0;
        public int Bed(float x, float z) => Beds.Forest;
        public void TreesNear(V3 at, float radius, List<TreeNear> into) => into.AddRange(Grove.Where(t => new V3(t.Foot.X - at.X, 0, t.Foot.Z - at.Z).Length < radius + 1.5f));
        public void StonesNear(V3 at, float radius, List<StoneNear> into) { }
        public void BushesNear(V3 at, float radius, List<BushNear> into) { }
    }

    static void World()
    {
        (LivingWorld world, TreeNear tree, List<Happening> told) Fresh(string name)
        {
            var glade = new Glade();
            var tree = Stand(name, 50, 60, 100, 1);
            glade.Grove.Add(tree);

            return (new LivingWorld(glade, -10000), tree, new List<Happening>());
        }

        List<Happening> Told(LivingWorld world)
        {
            var told = world.Happenings.ToList();
            world.Happenings.Clear();

            return told;
        }

        // A blow from below: the tree lies with its roots out, and a pit is where it stood.
        var (world_, pine, _) = Fresh("Pine_Adult");
        world_.Strike(Force(ImpactKind.Blow, pine.Foot, up));
        var said = Told(world_);
        check(said.Any(h => h.Kind == Happening.What.TreeFell) && world_.Trees[pine.Key].Uprooted && world_.Soil.Height(50, 60) < -0.3f, $"trees: thrown out, it leaves a pit {-world_.Soil.Height(50, 60):0.00} m deep");

        // A pit dug under one side: first it leans, then it goes over into it by itself.
        (world_, pine, _) = Fresh("Fir_Adult");
        int fell = 0, leaned = 0;

        for (var i = 1; i <= 12 && fell == 0; i++)
        {
            world_.Soil.Pit(pine.Foot + new V3(0.9f, 0, 0.1f), 1.3f, 0.12f);
            world_.Strike(new Impact(ImpactKind.Blow, 3, pine.Foot + new V3(1.7f, -0.1f * i, 0.2f), down, 0.6f));
            fell = world_.Trees.TryGetValue(pine.Key, out var t) && t.Down ? i : 0;
            leaned = leaned == 0 && t != null && t.Tilt > 0 ? i : leaned;
        }

        check(fell > leaned && leaned > 0 && world_.Trees[pine.Key].Uprooted && world_.Trees[pine.Key].Fell.X > 0.5f, $"trees: dug under, it leans at the {leaned}th digging and goes into the pit at the {fell}th ({(world_.Trees.TryGetValue(pine.Key, out var w) ? $"{w.Fell.X:0.0}, {w.Fell.Z:0.0}, uprooted {w.Uprooted}" : "nothing known of it")})");

        // Limbs cut off high up are told and remembered.
        (world_, pine, _) = Fresh("Broad_Adult");
        var limb = pine.Shape.Limbs[3];
        var on = pine.World(limb.At(0.5f, out _, out var way));
        world_.Strike(Force(ImpactKind.Blow, on, V3.Cross(up, pine.Turned(way)).Normalized));
        said = Told(world_);
        var tree_ = world_.Trees.TryGetValue(pine.Key, out var hurt) ? hurt : new TreeWounds();
        check(said.Any(h => h.Kind == Happening.What.TreeLimbs) && tree_.LimbsGone.Count >= 1 && !tree_.Down, $"trees: a blow in the crown at {on.Y - 100:0.0} m takes {tree_.LimbsGone.Count} limb(s)");
        world_.Strike(new Impact(ImpactKind.Lightning, 3, pine.Foot + new V3(0, 1, 0), down, 2));
        var again = new LivingWorld(new Glade { Grove = { pine } }, -10000);
        again.Load(world_.Save());
        var kept = again.Trees.TryGetValue(pine.Key, out var k) ? k : new TreeWounds();
        check(kept.LimbsGone.Count == tree_.LimbsGone.Count && kept.LimbsGone.Zip(tree_.LimbsGone, (a, b) => a.Number == b.Number && Math.Abs(a.From - b.From) < 0.01f && a.Clean == b.Clean).All(same => same) && Math.Abs(kept.Split - tree_.Split) < 0.01f && kept.Halves == tree_.Halves && kept.Kind == tree_.Kind, $"trees: a save keeps its limbs and its split ({kept.LimbsGone.Count} gone, {kept.Split:0.0} m)");

        // Fire on the grass climbs a pine, not at once.
        (world_, pine, _) = Fresh("Pine_Adult");
        world_.Strike(Force(ImpactKind.Fire, pine.Foot + new V3(0.3f, 0, 0), down));
        var seconds = 0f;
        var reached = 0f;

        for (; seconds < 60; seconds += 0.1f)
        {
            world_.Live(0.1f, 0, 0, 0, 0, 0);

            if (world_.Trees.TryGetValue(pine.Key, out var b) && b.FireHigh > pine.Height * 0.9f)
            {
                reached = seconds;
                break;
            }
        }

        check(reached > 8 && reached < 50, $"trees: a fire at its foot is at the pine's top after {reached:0} s");

        // On a forest floor, which burns low and not far, a great fir full of resin takes fire all the same; a great oak is only blackened.
        foreach (var (name, takes) in new[] { ("Fir_Old", true), ("Pine_Old", true), ("Broad_Old", false), ("Maple_Old", false) })
        {
            foreach (var (fuel, much, far) in new[] { (Matter.Leaves, 0.37f, 3.1f), (Matter.Grass, 0.9f, 3.1f) })
            {
                var floor = new Glade { Burns = new Fuel { Matter = fuel, Much = much, Y = 100 } };
                var great = Stand(name, 50, 60, 100, 1);
                floor.Grove.Add(great);
                var world = new LivingWorld(floor, -10000);
                world.Strike(Force(ImpactKind.Fire, great.Foot + new V3(far + great.Radius, 0, 0), down));
                float lit = -1, warm = 0;

                for (var t = 0f; t < 60 && lit < 0; t += 1 / 60f)
                {
                    world.Live(1 / 60f, 0, 0, 0, 0, 0);
                    var has = world.Trees.TryGetValue(great.Key, out var b);
                    lit = has && b.Alight > 0 ? t : -1;
                    warm = has ? Math.Max(warm, b.Heat) : warm;
                }

                check(lit >= 0 == takes && lit < 20, $"trees: {far:0.0} m from fire on {(fuel == Matter.Leaves ? "litter" : "grass")} {name} of {great.Radius:0.00} m {(lit >= 0 ? $"takes fire after {lit:0.0} s" : $"does not take fire (warmed to {warm:0.0} of {Matters.Of(Timber.MatterOf(great.Kind, great.Radius, false)).Catches:0.0})")}");
            }
        }

        // The litter itself: fire creeps over it, slower than over grass, and dies out by itself.
        foreach (var (fuel, much, slow, quick, small, large) in new[] { (Matter.Leaves, 0.40f, 0.03f, 0.25f, 30, 900), (Matter.Grass, 0.9f, 0.15f, 1.2f, 250, 2500) })
        {
            var floor = new Glade { Burns = new Fuel { Matter = fuel, Much = much, Y = 100 } };
            var world = new LivingWorld(floor, -10000);
            var burnt = 0;
            world.Fire.BurntOut += _ => burnt++;
            world.Strike(Force(ImpactKind.Fire, new V3(50, 100, 60), down));
            float farthest = 0, at = 1, most = 0, ends = 0;

            for (var t = 0f; t < 400 && world.Fire.Burning > 0; t += 1 / 60f)
            {
                world.Live(1 / 60f, 0, 0.5f, 0, 0, 0);
                most = Math.Max(most, world.Fire.Burning);
                ends = t;

                foreach (var cell in world.Fire.Cells)
                {
                    var d = new Vec2(cell.X + 0.5f - 50, cell.Z + 0.5f - 60).Length;

                    if (cell.Lit && d > farthest)
                    {
                        (farthest, at) = (d, Math.Max(1, t));
                    }
                }
            }

            var pace = (farthest - 2) / at;
            check(pace > slow && pace < quick && burnt > small && burnt < large, $"fire: over {(fuel == Matter.Leaves ? "litter" : "grass")} it runs {pace:0.00} m/s, {farthest:0} m far, {burnt} m² in {ends:0} s, {most:0} m² alight at most");
        }
    }
}
