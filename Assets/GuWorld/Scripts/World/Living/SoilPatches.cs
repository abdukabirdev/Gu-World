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
    /// healed the terrain is closed again. Where a piece was broken out of bare rock the square's own triangles are cut
    /// along the flat faces of the break (<see cref="FaceCut"/>), so its edges are sharp however coarse the net is.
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
            /// <summary>The square's two beds (most of it is of the first), how much of the second each node is, how much deeper the layers lie there.</summary>
            public int One, Two;
            public float[] Second, Swell;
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
        /// <summary>Trodden, how far opened, one of the patch's edge (the shader lifts that a hair above the land's own, so that no light comes through the seam), how cracked.</summary>
        readonly List<Vector4> more = new List<Vector4>();
        readonly List<Vector3> beds = new List<Vector3>();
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

        /// <summary>The tiles something is cut out of now.</summary>
        public List<Terrain> Holed => new List<Terrain>(holed);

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
            Slits(hero);

            foreach (var pair in soil.Squares)
            {
                var square = pair.Value;
                var middle = Middle(square.X, square.Z);

                if ((middle - new Vector2(hero.x, hero.z)).sqrMagnitude < Near * Near && !Hollows.Keeps(middle, Soil.Side))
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

        /// <summary>As many blades' cuts in rock are drawn at once (GU_SLITS in the shader).</summary>
        const int MostSlits = 16;
        static readonly int SlitsId = Shader.PropertyToID("_GuSlits"), SlitAtId = Shader.PropertyToID("_GuSlitAt"), SlitAlongId = Shader.PropertyToID("_GuSlitAlong"), SlitOutId = Shader.PropertyToID("_GuSlitOut");
        readonly Vector4[] slitAt = new Vector4[MostSlits], slitAlong = new Vector4[MostSlits], slitOut = new Vector4[MostSlits];
        readonly List<Chip> slits = new List<Chip>();

        /// <summary>Tells the shader the cuts nearest to the hero: where each runs, how long and how wide it is.</summary>
        void Slits(Vector3 hero)
        {
            slits.Clear();
            var eye = new V3(hero.x, hero.y, hero.z);

            foreach (var chip in field.Rules.Rocks.All)
            {
                if (chip.Slit && (chip.At - eye).Length < 90)
                {
                    slits.Add(chip);
                }
            }

            if (slits.Count > MostSlits)
            {
                slits.Sort((a, b) => (a.At - eye).Length.CompareTo((b.At - eye).Length));
            }

            var many = Mathf.Min(slits.Count, MostSlits);

            for (var i = 0; i < many; i++)
            {
                var c = slits[i];
                slitAt[i] = new Vector4(c.At.X, c.At.Y, c.At.Z, Mathf.Clamp(c.Depth * 0.11f, 0.006f, 0.018f));
                slitAlong[i] = new Vector4(c.Along.X, c.Along.Y, c.Along.Z, 1 / c.Long);
                slitOut[i] = new Vector4(c.Out.X, c.Out.Y, c.Out.Z, Mathf.Clamp(c.Depth * 11, 0.6f, 1.3f));
            }

            Shader.SetGlobalFloat(SlitsId, many);

            if (many > 0)
            {
                Shader.SetGlobalVectorArray(SlitAtId, slitAt);
                Shader.SetGlobalVectorArray(SlitAlongId, slitAlong);
                Shader.SetGlobalVectorArray(SlitOutId, slitOut);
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
            patch.Second = null;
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
                patch.Second = null;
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
                // Two pictures of weights, as the bare mountain's shader takes them.
                material.EnableKeyword("GU_MOUNTAIN");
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

            if (patch.Second == null)
            {
                Bedding(patch, soil, x0, z0);
            }

            var chips = field.Rules.Rocks.Over(x0, z0, Soil.Side);
            states.Clear();
            more.Clear();
            beds.Clear();

            for (var j = 0; j < Side; j++)
            {
                for (var i = 0; i < Side; i++)
                {
                    var at = (j + 1) * wide + i + 1;
                    var dug = heights[at];
                    var v = j * Side + i;
                    vertices[v] = new Vector3(i * Soil.Step, patch.Land[at] + dug, j * Soil.Step);
                    float left = heights[at - 1], right = heights[at + 1], near = heights[at - wide], far = heights[at + wide];
                    var ox = (right - left) / (2 * Soil.Step);
                    var oz = (far - near) / (2 * Soil.Step);
                    normals[v] = new Vector3(-patch.Lie[v].x - ox, 1, -patch.Lie[v].y - oz).normalized;
                    var state = soil.StateAt(x0 + i * Soil.Step, z0 + j * Soil.Step, out var trodden);
                    // A heap is of what lay under the turf, to its very edge; a pit begins with the turf's own cut.
                    var heap = Mathf.Max(dug, Mathf.Max(Mathf.Max(left, right), Mathf.Max(near, far)) * 0.6f);
                    var down = dug < -0.015f ? -dug : heap > 0.015f ? Soil.Heaped(heap) : 0;
                    var most = Mathf.Max(Mathf.Abs(dug), Mathf.Max(Mathf.Max(Mathf.Abs(left), Mathf.Abs(right)), Mathf.Max(Mathf.Abs(near), Mathf.Abs(far))));
                    states.Add(new Vector4(down / patch.Swell[v], state.Burnt, state.Wet, state.Frozen));
                    // A pit is opened to its edge; what was thrown out thins away over the grass.
                    var open = dug < -0.015f || heap <= 0.015f ? (most - 0.015f) / 0.05f : (heap - 0.008f) / 0.10f;
                    more.Add(new Vector4(trodden, Mathf.Clamp01(open), i == 0 || j == 0 || i == Side - 1 || j == Side - 1 ? 1 : 0, Crack(chips, x0, z0, vertices[v])));
                    beds.Add(new Vector3(patch.One, patch.Two, patch.Second[v]));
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
                        var from = Edge(e, k);
                        states.Add(states[from]);
                        var m = more[from];
                        more.Add(new Vector4(m.x, m.y, 0, m.w));
                        beds.Add(beds[from]);
                    }
                }
            }

            if (face == null)
            {
                MakeFaces();
            }

            var mesh = patch.Mesh;
            var solid = patch.Solid;
            mesh.Clear(false);
            solid.Clear(false);

            if (!Broken(chips, x0, z0))
            {
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.SetUVs(1, states);
                mesh.SetUVs(2, more);
                mesh.SetUVs(3, beds);
                mesh.triangles = folded;
                solid.SetVertices(vertices, 0, Side * Side);
                solid.triangles = face;
            }
            else
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(places);
                mesh.SetNormals(ways);
                mesh.SetUVs(1, states);
                mesh.SetUVs(2, more);
                mesh.SetUVs(3, beds);
                mesh.SetTriangles(shown, 0);
                solid.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                solid.SetVertices(places);
                solid.SetTriangles(firm, 0);
            }

            mesh.RecalculateBounds();
            patch.Collider.sharedMesh = null;
            patch.Collider.sharedMesh = solid;
        }

        /// <summary>What lies under the square's nodes: most of it is of one bed, and where another comes in the edge between them wanders (the shader draws it).</summary>
        static void Bedding(Patch patch, Soil soil, float x0, float z0)
        {
            patch.Second = new float[Side * Side];
            patch.Swell = new float[Side * Side];
            var numbers = new int[Side * Side];
            var counts = new int[Beds.All.Length];

            for (var v = 0; v < numbers.Length; v++)
            {
                float x = x0 + v % Side * Soil.Step, z = z0 + v / Side * Soil.Step;
                numbers[v] = soil.BedAt(x, z);
                counts[numbers[v]]++;
                patch.Swell[v] = Beds.Swell(x, z);
            }

            patch.One = patch.Two = 0;

            for (var i = 0; i < counts.Length; i++)
            {
                patch.One = counts[i] > counts[patch.One] ? i : patch.One;
            }

            patch.Two = patch.One;

            for (var i = 0; i < counts.Length; i++)
            {
                if (i != patch.One && counts[i] > (patch.Two == patch.One ? 0 : counts[patch.Two]))
                {
                    patch.Two = i;
                }
            }

            for (var v = 0; v < numbers.Length; v++)
            {
                patch.Second[v] = numbers[v] == patch.One ? 0 : 1;
            }
        }

        // ------------------------------------------------------------------ Breaks in rock

        readonly List<Vector3> places = new List<Vector3>(), ways = new List<Vector3>();
        readonly List<int> shown = new List<int>(), firm = new List<int>();
        readonly bool[] cut = new bool[(Side - 1) * (Side - 1)];

        static float Crack(List<Chip> chips, float x0, float z0, Vector3 at)
        {
            var crack = 0f;

            for (var i = 0; i < chips.Count; i++)
            {
                crack = Mathf.Max(crack, chips[i].Crack(new V3(x0 + at.x, at.y, z0 + at.z)));
            }

            return crack;
        }

        /// <summary>The square with pieces broken out of it: the cells a break comes near to are cut along its faces, the others stay as they are. False: no break here.</summary>
        bool Broken(List<Chip> chips, float x0, float z0)
        {
            const int cells = Side - 1;
            var any = false;
            var origin = new V3(x0, 0, z0);
            System.Array.Clear(cut, 0, cut.Length);
            V3 Node(int v) => new V3(vertices[v].x, vertices[v].y, vertices[v].z);

            foreach (var chip in chips)
            {
                if (!chip.Broken)
                {
                    continue;
                }

                var reach = chip.Reach;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((chip.At.X - reach - x0) / Soil.Step)), i1 = Mathf.Min(cells - 1, Mathf.FloorToInt((chip.At.X + reach - x0) / Soil.Step));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((chip.At.Z - reach - z0) / Soil.Step)), j1 = Mathf.Min(cells - 1, Mathf.FloorToInt((chip.At.Z + reach - z0) / Soil.Step));

                for (var j = j0; j <= j1; j++)
                {
                    for (var i = i0; i <= i1; i++)
                    {
                        var v = j * Side + i;

                        if (!cut[j * cells + i] && chip.Touches(origin, Node(v), Node(v + 1), Node(v + Side), Node(v + Side + 1)))
                        {
                            cut[j * cells + i] = any = true;
                        }
                    }
                }
            }

            if (!any)
            {
                return false;
            }

            FaceCorner Corner(int v) => new FaceCorner
            {
                At = new V3(vertices[v].x, vertices[v].y, vertices[v].z), Lies = new V3(normals[v].x, normals[v].y, normals[v].z), Deep = states[v].x, Burnt = states[v].y, Wet = states[v].z, Frozen = states[v].w,
                Trodden = more[v].x, Crack = more[v].w, Open = more[v].y, Second = beds[v].z,
            };
            var pieces = new List<FacePiece>();
            shown.Clear();
            firm.Clear();

            for (var t = 0; t < face.Length; t += 3)
            {
                var c = t / 6;

                if (cut[c])
                {
                    pieces.Add(new FacePiece { Ring = new List<FaceCorner> { Corner(face[t]), Corner(face[t + 1]), Corner(face[t + 2]) } });
                }
                else
                {
                    for (var k = 0; k < 3; k++)
                    {
                        shown.Add(face[t + k]);
                        firm.Add(face[t + k]);
                    }
                }
            }

            // The edge's curtains, but where a break runs over the edge: there they would stand in the hollow.
            for (var t = face.Length; t < folded.Length; t += 3)
            {
                var strip = (t - face.Length) / 24;
                int e = strip / (Side - 1), k = strip % (Side - 1);
                var c = e == 0 ? k : e == 1 ? (cells - 1) * cells + k : e == 2 ? k * cells : k * cells + cells - 1;

                if (!cut[c])
                {
                    shown.Add(folded[t]);
                    shown.Add(folded[t + 1]);
                    shown.Add(folded[t + 2]);
                }
            }

            foreach (var chip in chips)
            {
                if (chip.Broken)
                {
                    FaceCut.Break(pieces, chip, origin);
                }
            }

            FaceCut.Mend(pieces);
            places.Clear();
            ways.Clear();
            places.AddRange(vertices);
            ways.AddRange(normals);

            foreach (var piece in pieces)
            {
                var ring = piece.Ring;
                var first = places.Count;
                var rock = piece.Of == Matter.RockLight ? Beds.RockLight : Beds.RockDark;

                void Put(in FaceCorner c)
                {
                    places.Add(new Vector3(c.At.X, c.At.Y, c.At.Z));
                    ways.Add(new Vector3(c.Lies.X, c.Lies.Y, c.Lies.Z));
                    states.Add(new Vector4(c.Deep, c.Burnt, c.Wet, c.Frozen));
                    more.Add(piece.Fresh ? new Vector4(0, 1, 0, c.Crack * 0.45f) : new Vector4(c.Trodden, c.Open, 0, c.Crack));
                    beds.Add(piece.Fresh ? new Vector3(rock, rock, 0) : new Vector3(beds[0].x, beds[0].y, c.Second));
                }

                void Side_(int a, int b, int c)
                {
                    shown.Add(a);
                    shown.Add(b);
                    shown.Add(c);
                    firm.Add(a);
                    firm.Add(b);
                    firm.Add(c);
                }

                foreach (var corner in ring)
                {
                    Put(corner);
                }

                if (ring.Count == 3)
                {
                    Side_(first, first + 1, first + 2);
                    continue;
                }

                // A fan from the middle: then every side, with the corners set into it, belongs to a triangle of its own.
                var middle = ring[0];

                for (var k = 1; k < ring.Count; k++)
                {
                    middle = FaceCorner.Between(middle, ring[k], 1f / (k + 1));
                }

                Put(middle);

                for (var k = 0; k < ring.Count; k++)
                {
                    Side_(first + ring.Count, first + k, first + (k + 1) % ring.Count);
                }
            }

            return true;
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
