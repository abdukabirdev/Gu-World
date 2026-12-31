using System.Collections.Generic;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// The ground where it was dug. A terrain's own grid is one to four metres, far too coarse for a crater or
    /// the furrow of a moon blade: so a square of the land that was touched is cut out of the terrain (its
    /// holes) and a fine one is laid in its place — 32 × 32 cells of 24 cm, the same height at the edges, the same
    /// layers and light (Shaders/Soil), its own solid to walk on. Squares line up with the terrain's cells at every
    /// quality (7.8125 m: eight, four or two of them). Only squares near the hero are kept; when the soil has
    /// healed the terrain is closed again.
    /// </summary>
    public sealed class SoilPatches
    {
        const float Near = 170;
        const int Most = 140;
        const int Side = Soil.Nodes + 1;
        /// <summary>The patch's edge runs on under its neighbour (metres outward, and down), then folds down: so neither the seam nor a coarser neighbour far off leaves a crack.</summary>
        const float Under = 0.03f, Fold = 0.7f;
        const int Count = Side * Side + Side * 8;

        sealed class Patch
        {
            public int X, Z, Version;
            public Terrain On;
            public GameObject Object;
            public Mesh Mesh, Solid;
            public MeshCollider Collider;
            public float[] Land;
            /// <summary>How the land itself lies at each node (its slope along x and z), as the terrain lights it.</summary>
            public Vector2[] Lie;
        }

        readonly LivingField field;
        readonly Transform root;
        readonly Dictionary<long, Patch> patches = new Dictionary<long, Patch>();
        readonly Stack<Patch> spare = new Stack<Patch>();
        readonly Dictionary<Terrain, Material> materials = new Dictionary<Terrain, Material>();
        readonly HashSet<Terrain> holed = new HashSet<Terrain>();
        readonly List<long> order = new List<long>();
        float look;

        // Shared by every patch.
        readonly Vector3[] vertices = new Vector3[Count];
        readonly Vector3[] normals = new Vector3[Count];
        readonly List<Vector4> states = new List<Vector4>();
        /// <summary>Trodden, how steep the opened ground is, one of the patch's edge (the shader lifts that a hair above the land's own, so that no light comes through the seam).</summary>
        readonly List<Vector3> more = new List<Vector3>();
        readonly float[] heights = new float[(Side + 2) * (Side + 2)];
        static int[] face, folded;

        public SoilPatches(LivingField field, Transform parent)
        {
            this.field = field;
            root = new GameObject("Opened ground").transform;
            root.SetParent(parent, false);
            Streamer.Changed += Lost;
        }

        public void Close() => Streamer.Changed -= Lost;

        /// <summary>A terrain goes to another part of the land: its holes are filled and its patches put away.</summary>
        void Lost(Terrain terrain)
        {
            foreach (var pair in new List<KeyValuePair<long, Patch>>(patches))
            {
                if (pair.Value.On == terrain)
                {
                    Put(pair.Key, false);
                }
            }

            if (holed.Remove(terrain) && terrain != null)
            {
                var size = terrain.terrainData.holesResolution;
                var whole = new bool[size, size];

                for (var j = 0; j < size; j++)
                {
                    for (var i = 0; i < size; i++)
                    {
                        whole[j, i] = true;
                    }
                }

                terrain.terrainData.SetHoles(0, 0, whole);
            }

            if (terrain != null && materials.TryGetValue(terrain, out var material))
            {
                Object.Destroy(material);
                materials.Remove(terrain);
            }
        }

        public void Update(Vector3 hero)
        {
            var soil = field.Rules.Soil;
            look -= Time.unscaledDeltaTime;

            if (soil.Changed.Count == 0 && look > 0)
            {
                return;
            }

            look = 0.5f;
            soil.Changed.Clear();
            order.Clear();

            foreach (var pair in soil.Squares)
            {
                var square = pair.Value;
                var middle = Middle(square.X, square.Z);

                if ((middle - new Vector2(hero.x, hero.z)).sqrMagnitude < Near * Near)
                {
                    order.Add(pair.Key);
                }
            }

            order.Sort((a, b) => Far(a, hero).CompareTo(Far(b, hero)));

            // Put away what is far, or healed.
            foreach (var key in new List<long>(patches.Keys))
            {
                var at = order.IndexOf(key);

                if (at < 0 || at >= Most)
                {
                    Put(key, true);
                }
            }

            // A few squares a frame: the hero's own first.
            var made = 0;

            for (var i = 0; i < order.Count && i < Most; i++)
            {
                var square = soil.Squares[order[i]];

                if (patches.TryGetValue(order[i], out var patch) && patch.Version == square.Version)
                {
                    continue;
                }

                if (made++ >= 6)
                {
                    // The rest on the next frames.
                    look = 0;
                    break;
                }

                Lay(order[i], square, patch);
            }
        }

        Vector2 Middle(int x, int z) => new Vector2(field.Rules.Soil.CornerOf(x) + Soil.Side * 0.5f, field.Rules.Soil.CornerOf(z) + Soil.Side * 0.5f);

        float Far(long key, Vector3 hero) => (Middle((int)(key >> 32), (int)(uint)key) - new Vector2(hero.x, hero.z)).sqrMagnitude;

        void Put(long key, bool close)
        {
            if (!patches.TryGetValue(key, out var patch))
            {
                return;
            }

            patches.Remove(key);

            if (close && patch.On != null)
            {
                Open(patch.On, patch.X, patch.Z, true);
            }

            patch.Object.SetActive(false);
            patch.Land = null;
            spare.Push(patch);
        }

        /// <summary>Cuts the square's place out of the terrain, or fills it again.</summary>
        void Open(Terrain terrain, int x, int z, bool whole)
        {
            var data = terrain.terrainData;
            var size = Mathf.RoundToInt(data.holesResolution * Soil.Side / data.size.x);
            var corner = terrain.transform.position;
            var hx = Mathf.RoundToInt((field.Rules.Soil.CornerOf(x) - corner.x) / Soil.Side) * size;
            var hz = Mathf.RoundToInt((field.Rules.Soil.CornerOf(z) - corner.z) / Soil.Side) * size;

            if (hx < 0 || hz < 0 || hx + size > data.holesResolution || hz + size > data.holesResolution)
            {
                return;
            }

            var cells = new bool[size, size];

            for (var j = 0; j < size; j++)
            {
                for (var i = 0; i < size; i++)
                {
                    cells[j, i] = whole;
                }
            }

            data.SetHoles(hx, hz, cells);
            holed.Add(terrain);
        }

        void Lay(long key, Soil.Square square, Patch patch)
        {
            var middle = Middle(square.X, square.Z);
            var terrain = Streamer.Instance != null ? Streamer.Instance.TerrainAt(middle.x, middle.y) : null;

            if (terrain == null)
            {
                return;
            }

            if (patch == null)
            {
                patch = spare.Count > 0 ? spare.Pop() : Fresh();
                patch.X = square.X;
                patch.Z = square.Z;
                patch.On = terrain;
                patch.Land = null;
                patches[key] = patch;
                patch.Object.name = $"Opened ground {square.X},{square.Z}";
                patch.Object.transform.position = new Vector3(field.Rules.Soil.CornerOf(square.X), 0, field.Rules.Soil.CornerOf(square.Z));
                patch.Object.GetComponent<MeshRenderer>().sharedMaterial = MaterialOf(terrain);
                patch.Object.SetActive(true);
                Open(terrain, square.X, square.Z, false);
            }

            Shape(patch, square);
            patch.Version = square.Version;
        }

        Patch Fresh()
        {
            var made = new GameObject("Opened ground");
            made.transform.SetParent(root, false);
            var mesh = new Mesh { name = "Opened ground" };
            mesh.MarkDynamic();
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            made.AddComponent<MeshRenderer>();
            var patch = new Patch { Object = made, Mesh = mesh, Solid = new Mesh { name = "Opened ground solid" }, Collider = made.AddComponent<MeshCollider>() };

            return patch;
        }

        /// <summary>A terrain's own layers and weights, for the unbroken face of its patches.</summary>
        Material MaterialOf(Terrain terrain)
        {
            if (materials.TryGetValue(terrain, out var material) && material != null)
            {
                return material;
            }

            var shader = Resources.Load<Shader>("Shaders/Soil");

            if (shader == null)
            {
                Debug.LogWarning("GU World: no soil shader; the opened ground is drawn plain");

                return Actors.Models.Lit(new Color(0.16f, 0.17f, 0.21f));
            }

            material = new Material(shader) { name = "Opened ground " + terrain.name };
            var data = terrain.terrainData;
            var weights = data.alphamapTextures;

            for (var i = 0; i < 3; i++)
            {
                material.SetTexture("_Control" + i, i < weights.Length ? weights[i] : Texture2D.blackTexture);
            }

            var sizes = new Vector4[3];
            var layers = data.terrainLayers;

            for (var i = 0; i < 12; i++)
            {
                var layer = i < layers.Length ? layers[i] : null;
                sizes[i / 4][i % 4] = layer != null ? Mathf.Max(0.5f, layer.tileSize.x) : 5;

                if (layer != null && i < 10)
                {
                    material.SetTexture("_Splat" + i, layer.diffuseTexture);
                }
            }

            for (var i = 0; i < 3; i++)
            {
                material.SetVector("_Sizes" + i, sizes[i]);
            }

            if (Massif.On)
            {
                // Two pictures of weights, as the bare mountain's shader takes them; under the turf its own soil, dirt and rock.
                material.EnableKeyword("GU_MOUNTAIN");
                material.SetTexture("_Splat4", Resources.Load<Texture2D>("Mountain/ground_rock"));
                material.SetTexture("_Splat7", Resources.Load<Texture2D>("Mountain/ground_soil"));
                material.SetTexture("_Splat9", Resources.Load<Texture2D>("Mountain/ground_soil"));
                material.SetVector("_Sizes1", new Vector4(6, 5, 5, 4.7f));
                material.SetVector("_Sizes2", new Vector4(5, 5.3f, 5, 5));
            }

            material.SetVector("_Tile", new Vector4(terrain.transform.position.x, terrain.transform.position.z, data.size.x, 0));
            materials[terrain] = material;

            return material;
        }

        void Shape(Patch patch, Soil.Square square)
        {
            var soil = field.Rules.Soil;
            var x0 = soil.CornerOf(square.X);
            var z0 = soil.CornerOf(square.Z);
            const int wide = Side + 2;

            // The land's own heights are asked once: the terrain under a patch does not change.
            if (patch.Land == null)
            {
                patch.Land = new float[wide * wide];

                for (var j = 0; j < wide; j++)
                {
                    for (var i = 0; i < wide; i++)
                    {
                        patch.Land[j * wide + i] = field.Land(x0 + (i - 1) * Soil.Step, z0 + (j - 1) * Soil.Step);
                    }
                }

                patch.Lie = new Vector2[Side * Side];
                var data = patch.On.terrainData;
                var corner = patch.On.transform.position;

                for (var j = 0; j < Side; j++)
                {
                    for (var i = 0; i < Side; i++)
                    {
                        var n = data.GetInterpolatedNormal((x0 + i * Soil.Step - corner.x) / data.size.x, (z0 + j * Soil.Step - corner.z) / data.size.z);
                        patch.Lie[j * Side + i] = new Vector2(-n.x, -n.z) / Mathf.Max(0.05f, n.y);
                    }
                }
            }

            for (var j = 0; j < wide; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    heights[j * wide + i] = soil.Height(x0 + (i - 1) * Soil.Step, z0 + (j - 1) * Soil.Step);
                }
            }

            states.Clear();
            more.Clear();

            for (var j = 0; j < Side; j++)
            {
                for (var i = 0; i < Side; i++)
                {
                    var at = (j + 1) * wide + i + 1;
                    var dug = heights[at];
                    var v = j * Side + i;
                    vertices[v] = new Vector3(i * Soil.Step, patch.Land[at] + dug, j * Soil.Step);
                    var ox = (heights[at + 1] - heights[at - 1]) / (2 * Soil.Step);
                    var oz = (heights[at + wide] - heights[at - wide]) / (2 * Soil.Step);
                    normals[v] = new Vector3(-patch.Lie[v].x - ox, 1, -patch.Lie[v].y - oz).normalized;
                    var state = soil.StateAt(x0 + i * Soil.Step, z0 + j * Soil.Step, out var trodden);
                    states.Add(new Vector4(-dug, state.Burnt, state.Wet, state.Frozen));
                    more.Add(new Vector3(trodden, Mathf.Sqrt(ox * ox + oz * oz), i == 0 || j == 0 || i == Side - 1 || j == Side - 1 ? 1 : 0));
                }
            }

            // The four edges again: half a step outward just under the neighbour's face, and folded down from there.
            var next = Side * Side;

            for (var e = 0; e < 4; e++)
            {
                var beside = e == 0 ? -wide : e == 1 ? wide : e == 2 ? -1 : 1;
                var out_ = (e == 0 ? Vector3.back : e == 1 ? Vector3.forward : e == 2 ? Vector3.left : Vector3.right) * Soil.Step * 0.5f;

                for (var k = 0; k < Side; k++)
                {
                    var from = Edge(e, k);
                    var at = (from / Side + 1) * wide + from % Side + 1 + beside;
                    var here = vertices[from] + out_;
                    here.y = (vertices[from].y + patch.Land[at] + heights[at]) * 0.5f - Under;
                    vertices[next] = here;
                    vertices[next + Side * 4] = here + Vector3.down * Fold;
                    normals[next] = normals[next + Side * 4] = normals[from];
                    next++;
                }
            }

            for (var ring = 0; ring < 2; ring++)
            {
                for (var e = 0; e < 4; e++)
                {
                    for (var k = 0; k < Side; k++)
                    {
                        states.Add(states[Edge(e, k)]);
                        var m = more[Edge(e, k)];
                        more.Add(new Vector3(m.x, m.y, 0));
                    }
                }
            }

            if (face == null)
            {
                MakeFaces();
            }

            var mesh = patch.Mesh;
            mesh.Clear(false);
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.SetUVs(1, states);
            mesh.SetUVs(2, more);
            mesh.triangles = folded;
            mesh.RecalculateBounds();

            var solid = patch.Solid;
            solid.Clear(false);
            solid.SetVertices(vertices, 0, Side * Side);
            solid.triangles = face;
            patch.Collider.sharedMesh = null;
            patch.Collider.sharedMesh = solid;
        }

        static int Edge(int e, int k) => e == 0 ? k : e == 1 ? (Side - 1) * Side + k : e == 2 ? k * Side : k * Side + Side - 1;

        static void MakeFaces()
        {
            var list = new List<int>();

            for (var j = 0; j < Side - 1; j++)
            {
                for (var i = 0; i < Side - 1; i++)
                {
                    var v = j * Side + i;

                    // The diagonals alternate, so a pit has no grain.
                    if (((i + j) & 1) == 0)
                    {
                        list.AddRange(new[] { v, v + Side, v + Side + 1, v, v + Side + 1, v + 1 });
                    }
                    else
                    {
                        list.AddRange(new[] { v, v + Side, v + 1, v + 1, v + Side, v + Side + 1 });
                    }
                }
            }

            face = list.ToArray();

            for (var e = 0; e < 4; e++)
            {
                for (var k = 0; k < Side - 1; k++)
                {
                    var c = Side * Side + e * Side + k;

                    foreach (var (a, b, low) in new[] { (Edge(e, k), Edge(e, k + 1), c), (c, c + 1, c + Side * 4) })
                    {
                        // Seen from both sides: the fold is a curtain.
                        list.AddRange(new[] { a, b, low + 1, a, low + 1, low, a, low + 1, b, a, low, low + 1 });
                    }
                }
            }

            folded = list.ToArray();
        }
    }
}
