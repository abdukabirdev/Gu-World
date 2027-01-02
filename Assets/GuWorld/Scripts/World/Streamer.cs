using System.Collections.Generic;
using System.Threading;
using GuWorld.Core;
using GuWorld.Core.Gen;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// Qing Mao's ground near the hero, a square tile at a time: each tile's heights and ground
    /// layers are worked out on worker threads from the world's plan and handed to a Unity terrain
    /// on the main thread; tiles far behind are taken down and their terrains kept for reuse. A
    /// coarse mesh of the whole map lies under them for the horizon.
    ///
    /// The tile under the hero is always loaded before the hero may walk on it (Ready).
    /// </summary>
    public class Streamer : MonoBehaviour
    {
        public const float TileSize = 500;
        public static Streamer Instance { get; private set; }

        class Tile
        {
            public int X, Z;
            /// <summary>The height its terrain lies at (the mountain is taller than one terrain's own heights are fine).</summary>
            public float Floor;
            public Terrain Terrain;
            public float[,] Heights;
            public float[,,] Alphas;
            public volatile bool Computed;
            public bool Applied;
            public bool Wanted;
            /// <summary>When it was last before the eyes (<see cref="Gaze"/>).</summary>
            public float Seen;
        }

        WorldPlan plan;
        readonly Dictionary<long, Tile> tiles = new Dictionary<long, Tile>();
        readonly Queue<Terrain> spare = new Queue<Terrain>();
        TerrainLayer[] layers;
        Material material;
        int heightRes, alphaRes, radius;
        float wait;
        GameObject far;
        readonly object work = new object();
        readonly Queue<Tile> toCompute = new Queue<Tile>();
        readonly List<Thread> workers = new List<Thread>();
        volatile bool stopping;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        static int Count => (int)(Half * 2 / TileSize);
        static float Half => Massif.On ? Massif.Half : Regions.Half;
        /// <summary>How much height one terrain holds, metres; its layers' number.</summary>
        static float Tall => Massif.On ? 800 : Land.MaxHeight;
        static int Kinds => Massif.On ? 8 : Surface.Layers;
        /// <summary>The mountain's layers as its shader takes them: grass, floor, rock, scree; moss, soil, mud.</summary>
        static readonly int[] mountain = { Surface.Grass, Surface.ForestFloor, Surface.Rock, Surface.Gravel, Surface.Moss, Surface.Dirt, Surface.Mud, Surface.Earth };
        Shader face;

        public static Streamer Make(Transform parent, WorldPlan plan)
        {
            var root = new GameObject("Ground");
            root.transform.SetParent(parent, false);
            var streamer = root.AddComponent<Streamer>();
            streamer.Setup(plan);
            Instance = streamer;

            return streamer;
        }

        void Setup(WorldPlan world)
        {
            plan = world;
            // Finer ground and farther tiles for the better qualities.
            heightRes = Quality.Level >= 2 ? 513 : Quality.Level == 1 ? 257 : 129;
            alphaRes = Quality.Level >= 2 ? 512 : 256;
            radius = Quality.Level >= 2 ? 2 : 1;
            layers = new TerrainLayer[Kinds];

            if (Massif.On)
            {
                // Relief every metre: the brooks are two and three wide. The layers' own pictures are the shader's (MountainScene).
                heightRes = Quality.Level >= 1 ? 513 : 257;
                face = Resources.Load<Shader>("Shaders/MountainGround");

                for (var i = 0; i < layers.Length; i++)
                {
                    layers[i] = new TerrainLayer { name = "Mountain " + i, diffuseTexture = Texture2D.grayTexture, tileSize = new Vector2(5, 5) };
                }
            }

            for (var i = 0; i < layers.Length && !Massif.On; i++)
            {
                layers[i] = Resources.Load<TerrainLayer>("Terrain/" + Surface.LayerNames[i]);

                if (layers[i] == null)
                {
                    layers[i] = new TerrainLayer { diffuseTexture = Texture2D.grayTexture, tileSize = new Vector2(6, 6) };
                }
            }

            material = Resources.Load<Material>("Terrain/Terrain");
            var threads = Mathf.Clamp(SystemInfo.processorCount - 2, 1, 4);

            for (var i = 0; i < threads; i++)
            {
                var thread = new Thread(Work) { IsBackground = true, Name = "GU World ground " + i, Priority = System.Threading.ThreadPriority.BelowNormal };
                workers.Add(thread);
                thread.Start();
            }

            if (!Massif.On)
            {
                MakeFar();
            }
        }

        void OnDestroy()
        {
            stopping = true;

            lock (work)
            {
                Monitor.PulseAll(work);
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        // ------------------------------------------------------------------ The far land

        void MakeFar()
        {
            var cells = Quality.Level >= 2 ? 200 : 128;
            var data = Shapes.FarLand(plan, cells, 4);
            var mesh = Meshes.From(data, "Far land");
            // Its own shader: cut away round the hero where the terrain is up (FarHole).
            var shader = Resources.Load<Shader>("Shaders/FarLand");
            var lit = shader != null ? new Material(shader) { name = "Far land" } : Actors.Models.VertexLit(Color.white, 0);
            far = Actors.Models.Part("Far land", transform, mesh, lit, Vector3.zero, Vector3.one);
            far.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ Asking

        Tile TileAt(float x, float z)
        {
            var tx = Mathf.FloorToInt((x + Half) / TileSize);
            var tz = Mathf.FloorToInt((z + Half) / TileSize);

            return tiles.TryGetValue(Key(tx, tz), out var tile) ? tile : null;
        }

        /// <summary>The ground's height as the terrain has it where a tile is up, the plan's elsewhere; with what the living world dug there.</summary>
        public float Height(Vector3 at) => Base(at) + LivingField.Dug(at.x, at.z);

        /// <summary>The land's own height, without holes and dents.</summary>
        public float Base(Vector3 at)
        {
            var tile = TileAt(at.x, at.z);

            return tile != null && tile.Applied ? tile.Terrain.SampleHeight(at) + tile.Terrain.transform.position.y : plan.Land.Height(at.x, at.z);
        }

        /// <summary>The terrain under a point, if its tile is up.</summary>
        public Terrain TerrainAt(float x, float z)
        {
            var tile = TileAt(x, z);

            return tile != null && tile.Applied ? tile.Terrain : null;
        }

        /// <summary>A terrain was given to another tile, or taken down: whatever was cut in it is no longer its own.</summary>
        public static event System.Action<Terrain> Changed;

        /// <summary>Whoever keeps something in a tile is to begin with it anew, though it lies where it lay.</summary>
        public static void Tell(Terrain terrain) => Changed?.Invoke(terrain);

        /// <summary>True if the ground under a point is solid (its tile is up).</summary>
        public bool Ready(Vector3 at)
        {
            var tile = TileAt(at.x, at.z);

            return tile != null && tile.Applied;
        }

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            var focus = Game.Focus;
            wait -= Time.unscaledDeltaTime;

            if (wait <= 0 || turned != Gaze.Turn)
            {
                turned = Gaze.Turn;
                wait = 0.25f;
                Want(focus);
            }

            // At most one tile handed to Unity a frame (the hand-over is the costly part on the main thread).
            foreach (var tile in tiles.Values)
            {
                if (tile.Computed && !tile.Applied && tile.Wanted)
                {
                    Apply(tile);
                    break;
                }
            }

            if (Massif.On)
            {
                Cut(focus);
            }
            else
            {
                Shader.SetGlobalVector(FarHoleId, new Vector4(focus.x, focus.z, FarHole(focus), 0));
            }
        }

        int turned = -1;

        // ------------------------------------------------------------------ Where the far land is cut away

        /// <summary>Dots of the sheet to a tile's side.</summary>
        const int Dots = 8;
        static readonly int UpId = Shader.PropertyToID("_GuTilesUp"), UpAtId = Shader.PropertyToID("_GuTilesAt");
        Texture2D sheet;
        byte[] dots;
        bool[] up;
        long sheetOf;

        /// <summary>
        /// Tells the far mountain which tiles are up, on a small sheet round the walker: it is cut away over them, all but a
        /// strip along those whose neighbour is not there yet, so that the cut never opens onto the sky.
        /// </summary>
        void Cut(Vector3 focus)
        {
            var wide = radius * 2 + 3;
            int x0 = Mathf.FloorToInt((focus.x + Half) / TileSize) - radius - 1, z0 = Mathf.FloorToInt((focus.z + Half) / TileSize) - radius - 1;
            up = up ?? new bool[wide * wide];
            var now = Key(x0, z0) * 31 + 7;

            for (var i = 0; i < up.Length; i++)
            {
                up[i] = tiles.TryGetValue(Key(x0 + i % wide, z0 + i / wide), out var tile) && tile.Applied;
                now = now * 1000003 + (up[i] ? i + 2 : 1);
            }

            if (now == sheetOf && sheet != null)
            {
                return;
            }

            sheetOf = now;
            var size = wide * Dots;

            if (sheet == null)
            {
                sheet = new Texture2D(size, size, TextureFormat.R8, false, true) { name = "Tiles that are up", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
                dots = new byte[size * size];
            }

            bool Up(int i, int j) => i >= 0 && j >= 0 && i < wide && j < wide && up[j * wide + i];

            for (var b = 0; b < size; b++)
            {
                for (var a = 0; a < size; a++)
                {
                    int i = a / Dots, j = b / Dots;
                    int di = a % Dots == 0 ? -1 : a % Dots == Dots - 1 ? 1 : 0, dj = b % Dots == 0 ? -1 : b % Dots == Dots - 1 ? 1 : 0;
                    dots[b * size + a] = (byte)(Up(i, j) && Up(i + di, j) && Up(i, j + dj) && Up(i + di, j + dj) ? 255 : 0);
                }
            }

            sheet.SetPixelData(dots, 0);
            sheet.Apply(false, false);
            Shader.SetGlobalTexture(UpId, sheet);
            Shader.SetGlobalVector(UpAtId, new Vector4(-Half + x0 * TileSize, -Half + z0 * TileSize, 1 / (wide * TileSize), 1));
        }

        /// <summary>How many tiles stand now.</summary>
        public int Standing
        {
            get
            {
                var n = 0;

                foreach (var tile in tiles.Values)
                {
                    n += tile.Applied ? 1 : 0;
                }

                return n;
            }
        }

        static readonly int FarHoleId = Shader.PropertyToID("_GuFarHole");

        /// <summary>
        /// How far round the hero the far land is cut away: to the nearest ground whose tile is not up (a tile still
        /// coming, or beyond the ring), less a margin — so the cut never opens onto the sky.
        /// </summary>
        float FarHole(Vector3 focus)
        {
            var cx = Mathf.FloorToInt((focus.x + Half) / TileSize);
            var cz = Mathf.FloorToInt((focus.z + Half) / TileSize);
            var nearest = float.MaxValue;

            for (var dz = -radius - 1; dz <= radius + 1; dz++)
            {
                for (var dx = -radius - 1; dx <= radius + 1; dx++)
                {
                    var x = cx + dx;
                    var z = cz + dz;

                    if (x >= 0 && z >= 0 && x < Count && z < Count && tiles.TryGetValue(Key(x, z), out var tile) && tile.Applied)
                    {
                        continue;
                    }

                    var x0 = -Half + x * TileSize;
                    var z0 = -Half + z * TileSize;
                    var ox = Mathf.Max(x0 - focus.x, 0, focus.x - (x0 + TileSize));
                    var oz = Mathf.Max(z0 - focus.z, 0, focus.z - (z0 + TileSize));
                    nearest = Mathf.Min(nearest, Mathf.Sqrt(ox * ox + oz * oz));
                }
            }

            return Mathf.Max(0, nearest - 30);
        }

        /// <summary>Marks the tiles round a point as wanted, queues those not yet made, takes down those far away.</summary>
        void Want(Vector3 focus)
        {
            var cx = Mathf.FloorToInt((focus.x + Half) / TileSize);
            var cz = Mathf.FloorToInt((focus.z + Half) / TileSize);

            foreach (var tile in tiles.Values)
            {
                tile.Wanted = false;
            }

            // Nearest first; of what is not before the eyes only that which was a moment ago.
            var order = new List<(int x, int z, float d, bool seen)>();
            var now = Time.unscaledTime;

            for (var dz = -radius; dz <= radius; dz++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    var x = cx + dx;
                    var z = cz + dz;

                    if (x < 0 || z < 0 || x >= Count || z >= Count)
                    {
                        continue;
                    }

                    var seen = Gaze.Sees(-Half + x * TileSize, -Half + z * TileSize, TileSize, 90);

                    if (!seen && (!tiles.TryGetValue(Key(x, z), out var known) || now - known.Seen > Gaze.Keep))
                    {
                        continue;
                    }

                    var centre = new Vector2(-Half + (x + 0.5f) * TileSize, -Half + (z + 0.5f) * TileSize);
                    order.Add((x, z, (centre - new Vector2(focus.x, focus.z)).sqrMagnitude, seen));
                }
            }

            order.Sort((a, b) => a.d.CompareTo(b.d));

            foreach (var (x, z, _, seen) in order)
            {
                if (!tiles.TryGetValue(Key(x, z), out var tile))
                {
                    tile = new Tile { X = x, Z = z };
                    tiles[Key(x, z)] = tile;

                    lock (work)
                    {
                        toCompute.Enqueue(tile);
                        Monitor.Pulse(work);
                    }
                }

                tile.Wanted = true;
                tile.Seen = seen ? now : tile.Seen;
            }

            // Tiles no longer wanted: down, their terrains kept for the next.
            var gone = new List<long>();

            foreach (var pair in tiles)
            {
                var tile = pair.Value;

                if (!tile.Wanted && (tile.Computed || tile.Applied))
                {
                    if (tile.Terrain != null)
                    {
                        tile.Terrain.gameObject.SetActive(false);
                        Changed?.Invoke(tile.Terrain);

                        // Two are kept for the next to come: each holds several megabytes.
                        if (spare.Count < 2 || !Gaze.Only)
                        {
                            spare.Enqueue(tile.Terrain);
                        }
                        else
                        {
                            Drop(tile.Terrain);
                        }
                    }

                    gone.Add(pair.Key);
                }
            }

            foreach (var key in gone)
            {
                tiles.Remove(key);
            }

            if (gone.Count > 0)
            {
                Neighbours();
            }
        }

        static void Drop(Terrain terrain)
        {
            var data = terrain.terrainData;
            var material = terrain.materialTemplate;
            Destroy(terrain.gameObject);
            Destroy(data);

            if (Massif.On && material != null)
            {
                Destroy(material);
            }
        }

        /// <summary>Asks for the tiles round a point without waiting for them; <see cref="Missing"/> tells how many are still to come.</summary>
        public void Call(Vector3 focus) => Want(focus);

        /// <summary>How many of the tiles wanted now are not up yet.</summary>
        public int Missing
        {
            get
            {
                var n = tiles.Count == 0 ? 1 : 0;

                foreach (var tile in tiles.Values)
                {
                    n += tile.Wanted && !tile.Applied ? 1 : 0;
                }

                return n;
            }
        }

        /// <summary>Makes every wanted tile at once (behind the loading screen): the ground under the hero must be there before they stand on it.</summary>
        public void LoadNow(Vector3 focus)
        {
            Want(focus);
            var pending = new List<Tile>();

            foreach (var tile in tiles.Values)
            {
                if (tile.Wanted && !tile.Applied)
                {
                    pending.Add(tile);
                }
            }

            foreach (var tile in pending)
            {
                if (!tile.Computed)
                {
                    lock (work)
                    {
                        // Not left for the workers: made here, now.
                        var rest = new Queue<Tile>();

                        while (toCompute.Count > 0)
                        {
                            var queued = toCompute.Dequeue();

                            if (queued != tile)
                            {
                                rest.Enqueue(queued);
                            }
                        }

                        while (rest.Count > 0)
                        {
                            toCompute.Enqueue(rest.Dequeue());
                        }
                    }

                    if (!tile.Computed)
                    {
                        Compute(tile);
                    }
                }

                Apply(tile);
            }
        }

        // ------------------------------------------------------------------ Worker threads

        void Work()
        {
            while (!stopping)
            {
                Tile tile = null;

                lock (work)
                {
                    while (toCompute.Count == 0 && !stopping)
                    {
                        Monitor.Wait(work);
                    }

                    if (stopping)
                    {
                        return;
                    }

                    tile = toCompute.Dequeue();
                }

                if (!tile.Computed)
                {
                    try
                    {
                        Compute(tile);
                    }
                    catch (System.Exception error)
                    {
                        Debug.LogError($"GU World: ground tile {tile.X},{tile.Z} failed: {error}");
                    }
                }
            }
        }

        /// <summary>A tile's heights and layers from the plan (any thread).</summary>
        void Compute(Tile tile)
        {
            lock (tile)
            {
                if (tile.Computed)
                {
                    return;
                }

                var x0 = -Half + tile.X * TileSize;
                var z0 = -Half + tile.Z * TileSize;
                var heights = new float[heightRes, heightRes];
                var land = plan.Land;
                var step = TileSize / (heightRes - 1);

                for (var j = 0; j < heightRes; j++)
                {
                    for (var i = 0; i < heightRes; i++)
                    {
                        heights[j, i] = land.Height(x0 + i * step, z0 + j * step);
                    }
                }

                var tall = Tall;
                var floor = 0f;

                if (Massif.On)
                {
                    floor = float.MaxValue;

                    foreach (var h in heights)
                    {
                        floor = Mathf.Min(floor, h);
                    }

                    // By whole steps of a terrain's own heights, so that two tiles agree along their edge.
                    var grain = tall / 32766;
                    floor = Mathf.Floor((floor - 12) / grain) * grain;
                }

                for (var j = 0; j < heightRes; j++)
                {
                    for (var i = 0; i < heightRes; i++)
                    {
                        heights[j, i] = (heights[j, i] - floor) / tall;
                    }
                }

                var kinds = Kinds;
                var alphas = new float[alphaRes, alphaRes, kinds];
                var weights = new float[Surface.Layers];
                var cell = TileSize / alphaRes;

                for (var j = 0; j < alphaRes; j++)
                {
                    var z = z0 + (j + 0.5f) * cell;
                    var hj = Mathf.Clamp(Mathf.RoundToInt((j + 0.5f) / alphaRes * (heightRes - 1)), 1, heightRes - 2);

                    for (var i = 0; i < alphaRes; i++)
                    {
                        var x = x0 + (i + 0.5f) * cell;
                        var hi = Mathf.Clamp(Mathf.RoundToInt((i + 0.5f) / alphaRes * (heightRes - 1)), 1, heightRes - 2);
                        var sx = (heights[hj, hi + 1] - heights[hj, hi - 1]) * tall / (2 * step);
                        var sz = (heights[hj + 1, hi] - heights[hj - 1, hi]) * tall / (2 * step);
                        plan.Surface.Paint(new Vec2(x, z), heights[hj, hi] * tall + floor, Mathf.Sqrt(sx * sx + sz * sz), weights);

                        for (var k = 0; k < kinds; k++)
                        {
                            alphas[j, i, k] = weights[Massif.On ? mountain[k] : k];
                        }
                    }
                }

                tile.Floor = floor;
                tile.Heights = heights;
                tile.Alphas = alphas;
                tile.Computed = true;
            }
        }

        // ------------------------------------------------------------------ The main thread

        void Apply(Tile tile)
        {
            if (tile.Applied)
            {
                return;
            }

            var terrain = spare.Count > 0 ? spare.Dequeue() : null;
            TerrainData data;

            if (terrain == null)
            {
                data = new TerrainData { name = "Ground tile" };
                data.heightmapResolution = heightRes;
                data.alphamapResolution = alphaRes;
                data.baseMapResolution = Massif.On ? 16 : 256;
                data.size = new Vector3(TileSize, Tall, TileSize);
                data.terrainLayers = layers;
                var made = Terrain.CreateTerrainGameObject(data);
                made.transform.SetParent(transform, false);
                terrain = made.GetComponent<Terrain>();

                if (material != null)
                {
                    terrain.materialTemplate = material;
                }

                // Instanced drawing leaves the terrain invisible in the player (Unity 6, URP 17.6, D3D11): off.
                terrain.drawInstanced = false;
                terrain.heightmapPixelError = Quality.Level >= 2 ? 4 : Quality.Level == 1 ? 7 : 12;
                terrain.basemapDistance = Quality.Level >= 2 ? 260 : 140;

                if (Massif.On && face != null)
                {
                    // One shader for all its layers, near and far; each terrain has its own weights.
                    terrain.materialTemplate = new Material(face) { name = "Mountain ground" };
                    terrain.basemapDistance = 20000;
                    terrain.heightmapPixelError = Quality.Level >= 2 ? 3 : Quality.Level == 1 ? 6 : 10;
                }

                terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            data = terrain.terrainData;
            data.SetHeights(0, 0, tile.Heights);
            data.SetAlphamaps(0, 0, tile.Alphas);

            if (Massif.On && face != null)
            {
                var weights = data.alphamapTextures;
                terrain.materialTemplate.SetTexture("_Weights0", weights[0]);
                terrain.materialTemplate.SetTexture("_Weights1", weights[1]);
            }

            terrain.gameObject.name = $"Ground {tile.X},{tile.Z}";
            terrain.transform.position = new Vector3(-Half + tile.X * TileSize, tile.Floor, -Half + tile.Z * TileSize);
            terrain.gameObject.SetActive(true);
            terrain.Flush();
            tile.Terrain = terrain;
            tile.Applied = true;
            // The data is in the terrain now; the arrays may go.
            tile.Heights = null;
            tile.Alphas = null;
            Neighbours();
        }

        /// <summary>Tells each terrain its neighbours, so their seams match in level of detail.</summary>
        void Neighbours()
        {
            foreach (var tile in tiles.Values)
            {
                if (!tile.Applied)
                {
                    continue;
                }

                Terrain Near(int dx, int dz) => tiles.TryGetValue(Key(tile.X + dx, tile.Z + dz), out var other) && other.Applied ? other.Terrain : null;
                tile.Terrain.SetNeighbors(Near(-1, 0), Near(0, 1), Near(1, 0), Near(0, -1));
            }
        }
    }

    /// <summary>The engine's meshes from the generator's plain arrays.</summary>
    public static class Meshes
    {
        public static Mesh From(MeshData data, string name)
        {
            var count = data.VertexCount;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var uvs = new Vector2[count];
            var colours = new Color[count];

            for (var i = 0; i < count; i++)
            {
                vertices[i] = new Vector3(data.Positions[i * 3], data.Positions[i * 3 + 1], data.Positions[i * 3 + 2]);
                normals[i] = new Vector3(data.Normals[i * 3], data.Normals[i * 3 + 1], data.Normals[i * 3 + 2]);
                uvs[i] = new Vector2(data.Uvs[i * 2], data.Uvs[i * 2 + 1]);
                colours[i] = new Color(data.Colours[i * 4], data.Colours[i * 4 + 1], data.Colours[i * 4 + 2], data.Colours[i * 4 + 3]);
            }

            var mesh = new Mesh { name = name };

            if (count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors = colours;
            mesh.triangles = data.Triangles.ToArray();
            mesh.RecalculateBounds();

            return mesh;
        }
    }
}
