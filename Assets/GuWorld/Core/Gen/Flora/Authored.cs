using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace GuWorld.Core.Gen.Flora
{
    /// <summary>One model of a kind of tree made by hand: its name, how tall it stands, and how far and which way it leans.</summary>
    public readonly struct TreeModelled
    {
        public readonly string Name;
        /// <summary>Metres.</summary>
        public readonly float Height;
        /// <summary>Degrees off upright, and the heading it leans toward in its own space (0 +X, 90 +Z).</summary>
        public readonly float Lean, To;

        public TreeModelled(string name, float height, float lean = 0, float to = 0)
        {
            Name = name;
            Height = height;
            Lean = lean;
            To = to;
        }
    }

    /// <summary>A stone or a bush made by hand: its name, how wide it is and how high, metres.</summary>
    public readonly struct ThingModelled
    {
        public readonly string Name;
        public readonly float Width, Height;

        public ThingModelled(string name, float width, float height)
        {
            Name = name;
            Width = width;
            Height = height;
        }
    }

    /// <summary>
    /// The models made by hand — trees, stones, bushes — as the game reads them: packed files (Resources/Flora),
    /// each with its levels of detail, its solid shape, its thick limbs and the way up it, foot by foot. They become
    /// the same <see cref="TreeModel"/> the generator grows, so the woods draw, climb, fell and burn them alike.
    ///
    /// The file (packed with Deflate): "GWF1"; name, kind; height, width, trunk's radius, lowest point, the crown's
    /// centre; the levels, each a list of parts (material; positions and texture coordinates as shares of their
    /// bounds in 16 bits, normals in 8, colours in 8; triangles); the solid; the limbs; the footholds. Little-endian,
    /// metres, Y up.
    /// </summary>
    public static class Authored
    {
        /// <summary>The stones, from a shard to a crag one climbs.</summary>
        public static readonly ThingModelled[] Stones =
        {
            new ThingModelled("Mossy_Small", 0.54f, 0.45f), new ThingModelled("Angular_Wedge", 0.59f, 0.64f), new ThingModelled("Slab_Small", 0.73f, 0.38f), new ThingModelled("Angular_Shard", 0.88f, 2.04f),
            new ThingModelled("Angular_Block", 1.1f, 1.16f), new ThingModelled("Mossy_Round", 1.39f, 1.05f), new ThingModelled("Split_Egg", 1.44f, 1.25f), new ThingModelled("Mossy_Trio", 1.84f, 1.09f),
            new ThingModelled("Slab_Wide", 2, 0.51f), new ThingModelled("Angular_Big", 2.03f, 1.72f), new ThingModelled("Slab_Stack", 2.13f, 1.38f), new ThingModelled("Mossy_Flat", 2.35f, 0.99f),
            new ThingModelled("Split_Half", 2.16f, 1.63f), new ThingModelled("Pillar_Needle", 2.45f, 3.65f), new ThingModelled("Slab_Tilted", 2.66f, 1.66f), new ThingModelled("Split_Three", 3.52f, 1.97f),
            new ThingModelled("Pillar_Lean", 4.2f, 5.34f), new ThingModelled("Slab_Table", 4.32f, 1.7f), new ThingModelled("Mossy_Hill", 4.39f, 2.16f), new ThingModelled("Pillar_Bundle", 4.73f, 6.43f),
            new ThingModelled("Split_Gate", 5.4f, 4.06f), new ThingModelled("Cliff_Low", 5.93f, 3.89f), new ThingModelled("Pillar_Tall", 7.48f, 9.81f), new ThingModelled("Cliff_Overhang", 6.86f, 6.15f),
            new ThingModelled("Arch_Small", 6.96f, 4.72f), new ThingModelled("Cliff_Tower", 7.3f, 10.2f), new ThingModelled("Cliff_Steps", 7.62f, 6.5f), new ThingModelled("Cliff_Wall", 8.38f, 7.32f),
            new ThingModelled("Giant_Crag", 9.04f, 9.56f), new ThingModelled("Giant_Dome", 9.05f, 5.64f), new ThingModelled("Giant_Whale", 9.43f, 5.18f), new ThingModelled("Arch_Great", 10.36f, 7.1f),
            // From here on: only where they are asked for by name (the mountain's streams).
            new ThingModelled("River_Small", 0.36f, 0.2f), new ThingModelled("River_Flat", 0.9f, 0.3f), new ThingModelled("River_Egg", 1.2f, 0.9f), new ThingModelled("River_Pair", 2.4f, 1),
            new ThingModelled("River_Big", 2.2f, 1.4f), new ThingModelled("Gravel_Patch", 1.4f, 0.1f), new ThingModelled("Pebble_Patch", 1.4f, 0.1f), new ThingModelled("Pebble_Sparse", 1.6f, 0.1f),
            new ThingModelled("Angular_Chunk", 0.3f, 0.25f),
        };

        /// <summary>How many of the stones and of the bushes are chosen by their size.</summary>
        public const int OwnStones = 32, OwnBushes = 7;

        public static readonly ThingModelled[] Bushes =
        {
            new ThingModelled("Shrub_Low", 1.54f, 0.5f), new ThingModelled("Azalea", 1.91f, 1.2f), new ThingModelled("Shrub_Round", 1.93f, 1.16f), new ThingModelled("Red_Berry", 2.05f, 1.21f),
            new ThingModelled("Dwarf_Bamboo", 2.1f, 1.17f), new ThingModelled("Wild_Rose", 2.47f, 1.1f), new ThingModelled("Shrub_Tall", 2.77f, 1.97f),
            new ThingModelled("Reed_Black", 1.6f, 1.9f),
            // The marsh's and the dens' own.
            new ThingModelled("Moss_Mound", 0.79f, 0.08f), new ThingModelled("Sedge_Hummock", 0.84f, 0.21f),
            new ThingModelled("Vine_Curtain", 1.58f, 2.2f), new ThingModelled("Vine_Short", 1.34f, 1.2f), new ThingModelled("Vine_Strand", 0.8f, 3.1f), new ThingModelled("Ivy_Patch", 1.89f, 0.05f),
            new ThingModelled("Roots_Path", 1.78f, 0.33f), new ThingModelled("Roots_Tangle", 2, 0.29f),
            new ThingModelled("Fern_Big", 1.47f, 0.42f), new ThingModelled("Fern_Wide", 1.22f, 0.28f), new ThingModelled("Fern_Small", 0.63f, 0.19f),
            new ThingModelled("Grass_Low", 0.46f, 0.14f), new ThingModelled("Grass_Low_B", 0.46f, 0.14f), new ThingModelled("Grass_Mid", 0.77f, 0.69f), new ThingModelled("Grass_Mid_B", 0.77f, 0.69f),
            new ThingModelled("Grass_Silver", 1.08f, 1.2f),
            // Their nought is the black water's face, not the ground (Forest.Lie).
            new ThingModelled("Marsh_Hummock_1", 1.23f, 0.58f), new ThingModelled("Marsh_Hummock_2", 1.51f, 0.76f), new ThingModelled("Marsh_Hummock_3", 1.98f, 0.94f), new ThingModelled("Marsh_Hummock_4", 2.02f, 1.06f),
            new ThingModelled("Marsh_Snag_1", 4.81f, 0.75f), new ThingModelled("Marsh_Snag_2", 2.97f, 1.33f),
        };

        /// <summary>The model for a thing this wide: the nearest in size, stirred by the thing's own number; and the scale that brings it there.</summary>
        public static int Choose(ThingModelled[] models, float width, int seed, out float scale)
        {
            var best = 0;
            var least = float.MaxValue;
            var own = models == Stones ? OwnStones : models == Bushes ? OwnBushes : models.Length;

            for (var i = 0; i < own; i++)
            {
                var stir = (uint)(seed * 31 + i * 7919) * 2654435761u >> 16;
                var off = Math.Abs((float)Math.Log(models[i].Width / Math.Max(0.1f, width))) + 0.45f * (stir & 255) / 255;

                if (off < least)
                {
                    least = off;
                    best = i;
                }
            }

            scale = Math.Max(0.7f, Math.Min(1.45f, width / models[best].Width));

            return best;
        }

        // The files read by the main thread, waiting for the grower's.
        static readonly Dictionary<string, byte[]> held = new Dictionary<string, byte[]>();

        /// <summary>Keeps a model's file until it is read (from any thread).</summary>
        public static void Hold(string name, byte[] file)
        {
            lock (held)
            {
                held[name] = file;
            }
        }

        public static bool Has(string name)
        {
            lock (held)
            {
                return held.ContainsKey(name);
            }
        }

        /// <summary>The model by its name, read afresh; its file is let go.</summary>
        public static TreeModel Take(string name, TreeSpecies species)
        {
            byte[] file;

            lock (held)
            {
                if (!held.TryGetValue(name, out file))
                {
                    throw new FileNotFoundException("no model " + name);
                }

                held.Remove(name);
            }

            return Read(file, species);
        }

        /// <summary>Reads a packed model. The footholds up it are <see cref="TreeModel.Steps"/>.</summary>
        public static TreeModel Read(byte[] file, TreeSpecies species)
        {
            byte[] data;

            using (var from = new DeflateStream(new MemoryStream(file), CompressionMode.Decompress))
            using (var to = new MemoryStream())
            {
                from.CopyTo(to);
                data = to.ToArray();
            }

            var at = 0;

            if (data.Length < 8 || data[0] != 'G' || data[1] != 'W' || data[2] != 'F' || data[3] != '1')
            {
                throw new InvalidDataException("not a packed model");
            }

            at = 4;
            var model = new TreeModel { Species = species, Name = Text(data, ref at) };
            var kind = Text(data, ref at);
            model.Height = Real(data, ref at);
            model.CrownRadius = Real(data, ref at) * 0.5f;
            model.TrunkRadius = Real(data, ref at);
            model.FootRadius = model.TrunkRadius * 1.4f;
            Real(data, ref at);
            model.CrownCentre = new V3(Real(data, ref at), Real(data, ref at), Real(data, ref at));
            model.Top = new V3(0, model.Height, 0);
            var levels = data[at++];
            model.Lods = new TreeLod[Math.Max(4, (int)levels)];

            for (var i = 0; i < levels; i++)
            {
                model.Lods[i] = Level(data, ref at, Living.Climate.LeafyOf(model.Name));
            }

            // A small thing may have fewer levels than the woods ask for: the last serves for the rest.
            for (var i = (int)levels; i < model.Lods.Length; i++)
            {
                model.Lods[i] = levels > 0 ? model.Lods[levels - 1] : new TreeLod();
            }

            if (kind == "reed" || kind == "grass" && model.Height > 1)
            {
                Sway(model);
            }
            else if (model.Name == "Twigs")
            {
                Pale(model, 1.5f);
            }
            else if (kind == "shrub" && Array.Exists(Bushes, one => one.Name == model.Name))
            {
                Clean(model);
            }

            model.Collision = Solid(data, ref at);
            var limbs = data[at++];

            for (var i = 0; i < limbs; i++)
            {
                var limb = new TreeLimb { Depth = data[at++] };
                var points = data[at++];
                limb.Points = new V3[points];
                limb.Radii = new float[points];

                for (var k = 0; k < points; k++)
                {
                    limb.Points[k] = new V3(Real(data, ref at), Real(data, ref at), Real(data, ref at));
                    limb.Radii[k] = Real(data, ref at);
                }

                model.Climb.Add(limb);
            }

            model.Limbs = limbs;

            // The firs' files tell a dozen thick ones of two hundred, or none.
            if ((limbs == 0 || model.Name.StartsWith("Fir")) && model.TrunkRadius > 0.06f && model.Height > 4 && levels > 1 && !model.Name.StartsWith("Bamboo"))
            {
                model.Boughs = Living.TreeCut.Find(model.Lods[0], model.Height, model.TrunkRadius);
            }

            var steps = data[at++];
            model.Steps = new V3[steps];

            for (var i = 0; i < steps; i++)
            {
                model.Steps[i] = new V3(Real(data, ref at), Real(data, ref at), Real(data, ref at));
            }

            if (model.TrunkRadius > 0.05f && model.Height > 1)
            {
                // The trunk itself is climbed too, up to where it thins.
                var trunk = new TreeLimb { Points = new[] { new V3(0, 0, 0), new V3(0, model.Height * 0.55f, 0) }, Radii = new[] { model.TrunkRadius, model.TrunkRadius * 0.55f } };
                model.Climb.Insert(0, trunk);
            }

            if (species?.Models != null && model.TrunkRadius > 0.02f && Array.Exists(species.Models, one => one.Name == model.Name))
            {
                // While its meshes are here, and not on the thread that draws.
                Living.TreeShape.Of(model);
            }

            return model;
        }

        static TreeLod Level(byte[] data, ref int at, int leafy)
        {
            var level = new TreeLod();
            var parts = data[at++];

            for (var p = 0; p < parts; p++)
            {
                var part = new TreePart { Material = Text(data, ref at) };
                var count = Whole(data, ref at);
                var corners = Whole(data, ref at);
                var mesh = part.Mesh;
                Shares(data, ref at, count, 3, mesh.Positions);

                for (var i = 0; i < count * 3; i++)
                {
                    mesh.Normals.Add((sbyte)data[at++] / 127f);
                }

                Shares(data, ref at, count, 2, mesh.Uvs);

                for (var i = 0; i < count * 4; i++)
                {
                    mesh.Colours.Add(data[at++] / 255f);
                }

                Corners(data, ref at, count, corners, mesh.Triangles);

                if (part.Material == "leaf:qm_far")
                {
                    Trim(mesh);

                    // All far crowns are on one picture; how each of them goes through the year is told by its corners (TreeLeaf.shader, FarTold).
                    for (var i = 3; i < mesh.Colours.Count; i += 4)
                    {
                        mesh.Colours[i] = (leafy + 1) / 16f;
                    }
                }

                level.Parts.Add(part);
            }

            return level;
        }

        /// <summary>
        /// What stands on a stalk sways with the stalk. In the file every hair of a reed's plume has a weight of its own,
        /// nought at its root and one at its tip; a storm drew the plumes out into threads a man long. So the weight goes by height.
        /// </summary>
        static void Sway(TreeModel model)
        {
            foreach (var level in model.Lods)
            {
                foreach (var part in level.Parts)
                {
                    for (var i = 0; i < part.Mesh.VertexCount; i++)
                    {
                        part.Mesh.Colours[i * 4 + 3] = (float)Math.Pow(Noise.Clamp01(part.Mesh.Positions[i * 3 + 1] / model.Height), 1.2);
                    }
                }
            }
        }

        /// <summary>The whole bushes' stems tell their shade by the red, which the bark's shader takes for moss: it goes to the green, where it reads the shade.</summary>
        static void Clean(TreeModel model)
        {
            var done = new HashSet<TreeLod>();

            foreach (var level in model.Lods)
            {
                if (!done.Add(level))
                {
                    continue;
                }

                foreach (var part in level.Parts)
                {
                    if (!part.Material.StartsWith("bark:"))
                    {
                        continue;
                    }

                    for (var i = 0; i < part.Mesh.Colours.Count; i += 4)
                    {
                        part.Mesh.Colours[i + 1] = Noise.Clamp01(part.Mesh.Colours[i] * 1.5f);
                        part.Mesh.Colours[i] = 0;
                    }
                }
            }
        }

        /// <summary>Lightens a model whose colour and sheet are both dark: twigs lay on the ground as black strokes.</summary>
        static void Pale(TreeModel model, float by)
        {
            // The levels that lack are the last one again: each mesh once.
            var done = new HashSet<TreeLod>();

            foreach (var level in model.Lods)
            {
                if (!done.Add(level))
                {
                    continue;
                }

                foreach (var part in level.Parts)
                {
                    for (var i = 0; i < part.Mesh.Colours.Count; i++)
                    {
                        part.Mesh.Colours[i] = i % 4 == 3 ? part.Mesh.Colours[i] : Noise.Clamp01(part.Mesh.Colours[i] * by);
                    }
                }
            }
        }

        /// <summary>A far tree's picture begins a few dots under the top of its place on the sheet; over them stands the foot of the tree above, which hung over its crown as a dash.</summary>
        static void Trim(MeshData mesh)
        {
            const float off = 3.2f / 1024;
            float low = float.MaxValue, high = float.MinValue, foot = float.MaxValue, top = float.MinValue;

            for (var i = 0; i < mesh.VertexCount; i++)
            {
                low = Math.Min(low, mesh.Uvs[i * 2 + 1]);
                high = Math.Max(high, mesh.Uvs[i * 2 + 1]);
                foot = Math.Min(foot, mesh.Positions[i * 3 + 1]);
                top = Math.Max(top, mesh.Positions[i * 3 + 1]);
            }

            for (var i = 0; i < mesh.VertexCount && high - low > off * 4; i++)
            {
                if (mesh.Uvs[i * 2 + 1] > high - off)
                {
                    mesh.Uvs[i * 2 + 1] = high - off;
                    mesh.Positions[i * 3 + 1] -= off / (high - low) * (top - foot);
                }
            }
        }

        static MeshData Solid(byte[] data, ref int at)
        {
            var count = Whole(data, ref at);
            var corners = Whole(data, ref at);

            if (count == 0)
            {
                return null;
            }

            var mesh = new MeshData();
            Shares(data, ref at, count, 3, mesh.Positions);

            for (var i = 0; i < count; i++)
            {
                mesh.Normals.Add(0);
                mesh.Normals.Add(1);
                mesh.Normals.Add(0);
                mesh.Uvs.Add(0);
                mesh.Uvs.Add(0);
                mesh.Colours.Add(1);
                mesh.Colours.Add(1);
                mesh.Colours.Add(1);
                mesh.Colours.Add(1);
            }

            Corners(data, ref at, count, corners, mesh.Triangles);

            return mesh;
        }

        static void Shares(byte[] data, ref int at, int count, int wide, List<float> into)
        {
            var low = new float[wide];
            var step = new float[wide];

            for (var i = 0; i < wide; i++)
            {
                low[i] = Real(data, ref at);
            }

            for (var i = 0; i < wide; i++)
            {
                step[i] = Real(data, ref at);
            }

            for (var i = 0; i < count; i++)
            {
                for (var k = 0; k < wide; k++)
                {
                    into.Add(low[k] + step[k] * (data[at] | data[at + 1] << 8));
                    at += 2;
                }
            }
        }

        static void Corners(byte[] data, ref int at, int count, int corners, List<int> into)
        {
            for (var i = 0; i < corners; i++)
            {
                if (count < 65536)
                {
                    into.Add(data[at] | data[at + 1] << 8);
                    at += 2;
                }
                else
                {
                    into.Add(Whole(data, ref at));
                }
            }
        }

        static float Real(byte[] data, ref int at)
        {
            var value = BitConverter.ToSingle(data, at);
            at += 4;

            return value;
        }

        static int Whole(byte[] data, ref int at)
        {
            var value = BitConverter.ToInt32(data, at);
            at += 4;

            return value;
        }

        static string Text(byte[] data, ref int at)
        {
            var length = data[at++];
            var text = Encoding.UTF8.GetString(data, at, length);
            at += length;

            return text;
        }
    }
}
