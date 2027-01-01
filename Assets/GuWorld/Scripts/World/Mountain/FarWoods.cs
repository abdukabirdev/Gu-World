using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The mountain's woods beyond the walker's own few hundred metres: every tree of a square of 128 m in one mesh of
    /// painted cards (<see cref="Cards"/>), put together on a worker thread, nearest squares first. A square is shown
    /// until <see cref="Forest"/> draws its trees one by one, and made again when a tree in it has been felled.
    /// </summary>
    public sealed class FarWoods : MonoBehaviour
    {
        /// <summary>Lower trees are lost to the eye at that distance.</summary>
        const float Least = 5.4f;
        const float Side = Forest.TileSide;

        [StructLayout(LayoutKind.Sequential)]
        struct Corner
        {
            public Vector3 At;
            public sbyte Nx, Ny, Nz, Nw;
            public Color32 Colour;
            public ushort U, V;
        }

        static readonly VertexAttributeDescriptor[] layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2),
        };

        sealed class Tile
        {
            public int X, Z;
            public Vector3 Origin;
            public Vector2 Centre;
            public float Distance;
            public Corner[] Corners;
            public int[] Faces;
            public Bounds Bounds;
            public volatile bool Made;
            public bool Asked;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            /// <summary>How many of its things were hidden when it was put together.</summary>
            public int Hidden;
            public long[] Leave;
            /// <summary>How many trees are in it; when it was last before the eyes (<see cref="Gaze"/>).</summary>
            public int Trees;
            public float Seen;
        }

        static FarWoods instance;
        WorldPlan plan;
        TreeLibrary library;
        Material material;
        float far;
        readonly Dictionary<long, Tile> tiles = new Dictionary<long, Tile>();
        readonly List<Tile> work = new List<Tile>();
        readonly Queue<Tile> made = new Queue<Tile>();
        readonly Stack<MeshRenderer> spare = new Stack<MeshRenderer>();
        readonly List<Thread> workers = new List<Thread>();
        volatile bool stopping;
        float wait;
        Vector2 last = new Vector2(float.MaxValue, 0);

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public static float Far => Quality.Level >= 2 ? 2100 : Quality.Level == 1 ? 1600 : 900;

        /// <summary>How many squares stand, and how many trees in them.</summary>
        public static (int squares, int trees) Standing
        {
            get
            {
                int squares = 0, trees = 0;

                if (instance != null)
                {
                    foreach (var tile in instance.tiles.Values)
                    {
                        squares += tile.Made ? 1 : 0;
                        trees += tile.Made ? tile.Trees : 0;
                    }
                }

                return (squares, trees);
            }
        }

        /// <summary>How many squares are still to be put together.</summary>
        public static int Waiting
        {
            get
            {
                if (instance == null)
                {
                    return 0;
                }

                lock (instance.work)
                {
                    return instance.work.Count + instance.made.Count;
                }
            }
        }

        public static FarWoods Make(Transform parent, WorldPlan plan)
        {
            var root = new GameObject("Far woods");
            root.transform.SetParent(parent, false);
            var woods = root.AddComponent<FarWoods>();
            instance = woods;
            woods.plan = plan;
            woods.library = new TreeLibrary(1);
            woods.far = Far;
            woods.material = new Material(Forest.MaterialFor(Trees.WildPlum, "leaf:qm_far")) { name = "The far woods" };
            woods.material.SetFloat("_Sway", 0);
            // The squares know their trees' kinds and numbers by heart: no square is put together anew when the season changes.
            woods.material.SetFloat("_Told", 1);
            woods.material.enableInstancing = false;
            // After the ground: much of it stands behind a ridge.
            woods.material.renderQueue = 2458;

            for (var i = 0; i < 2; i++)
            {
                var thread = new Thread(woods.Work) { IsBackground = true, Name = "GU World far woods " + i, Priority = System.Threading.ThreadPriority.BelowNormal };
                woods.workers.Add(thread);
                thread.Start();
            }

            return woods;
        }

        void OnDestroy()
        {
            stopping = true;

            lock (work)
            {
                Monitor.PulseAll(work);
            }

            foreach (var tile in tiles.Values)
            {
                if (tile.Mesh != null)
                {
                    Destroy(tile.Mesh);
                }
            }

            if (instance == this)
            {
                instance = null;
            }
        }

        // ------------------------------------------------------------------ The workers

        void Work()
        {
            while (!stopping)
            {
                Tile next = null;

                lock (work)
                {
                    while (work.Count == 0 && !stopping)
                    {
                        Monitor.Wait(work);
                    }

                    if (stopping)
                    {
                        return;
                    }

                    // The nearest of those that wait.
                    var best = 0;

                    for (var i = 1; i < work.Count; i++)
                    {
                        if (work[i].Distance < work[best].Distance)
                        {
                            best = i;
                        }
                    }

                    next = work[best];
                    work.RemoveAt(best);
                }

                try
                {
                    Put(next);
                }
                catch (System.Exception error)
                {
                    Debug.LogError($"GU World: the far wood {next.X},{next.Z} failed: {error}");
                    next.Corners = new Corner[0];
                    next.Faces = new int[0];
                }

                lock (work)
                {
                    made.Enqueue(next);
                }
            }
        }

        void Put(Tile tile)
        {
            var corners = new List<Corner>(3000);
            var faces = new List<int>(6000);
            var low = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var high = -low;
            tile.Trees = 0;

            for (var c = 0; c < Forest.TileCells * Forest.TileCells; c++)
            {
                foreach (var tree in plan.Scatter.Cell(tile.X * Forest.TileCells + c % Forest.TileCells, tile.Z * Forest.TileCells + c / Forest.TileCells))
                {
                    if (tree.Kind != Strewn.Tree || tree.Height < Least)
                    {
                        continue;
                    }

                    var name = Trees.All[tree.Species].Models[library.Choose(tree)].Name;
                    var card = Cards.Of(name);

                    if (card == null || card.Height < Least * 0.7f || (tile.Leave != null && System.Array.IndexOf(tile.Leave, LivingWorld.KeyOf(tree.At.X, tree.At.Z)) >= 0))
                    {
                        continue;
                    }

                    tile.Trees++;
                    var (yaw, scale) = library.Place(tree, card.Height);
                    var turn = yaw * Mathf.Deg2Rad;
                    float sin = Mathf.Sin(turn), cos = Mathf.Cos(turn);
                    var foot = new Vector3(tree.At.X - tile.Origin.x, plan.Land.Height(tree.At.X, tree.At.Z) - 0.1f - tile.Origin.y, tree.At.Z - tile.Origin.z);
                    var from = corners.Count;
                    var number = (byte)Mathf.RoundToInt(Climate.NumberOf(scale) * 255);
                    var leafy = (sbyte)(Climate.LeafyOf(name) + 1);

                    for (var i = 0; i < card.Count; i++)
                    {
                        float x = card.At[i * 3], y = card.At[i * 3 + 1], z = card.At[i * 3 + 2];
                        float nx = card.Normals[i * 3], nz = card.Normals[i * 3 + 2];
                        // The engine's turn about the vertical.
                        var at = foot + new Vector3((x * cos + z * sin) * scale, y * scale, (z * cos - x * sin) * scale);
                        corners.Add(new Corner
                        {
                            At = at, Nx = Short(nx * cos + nz * sin), Ny = Short(card.Normals[i * 3 + 1]), Nz = Short(nz * cos - nx * sin), Nw = leafy,
                            Colour = new Color32(card.Colours[i * 4], card.Colours[i * 4 + 1], card.Colours[i * 4 + 2], number),
                            U = (ushort)(Mathf.Clamp01(card.Uvs[i * 2]) * 65535), V = (ushort)(Mathf.Clamp01(card.Uvs[i * 2 + 1]) * 65535),
                        });
                        low = Vector3.Min(low, at);
                        high = Vector3.Max(high, at);
                    }

                    foreach (var i in card.Faces)
                    {
                        faces.Add(from + i);
                    }
                }
            }

            tile.Corners = corners.ToArray();
            tile.Faces = faces.ToArray();

            if (corners.Count > 0)
            {
                tile.Bounds.SetMinMax(low, high);
            }
        }

        static sbyte Short(float v) => (sbyte)Mathf.Clamp(Mathf.RoundToInt(v * 127), -127, 127);

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            // Two squares a frame become the engine's.
            for (var n = 0; n < 2; n++)
            {
                Tile tile;

                lock (work)
                {
                    if (made.Count == 0)
                    {
                        break;
                    }

                    tile = made.Dequeue();
                }

                Raise(tile);
            }

            wait -= Time.unscaledDeltaTime;
            var focus = new Vector2(Game.Focus.x, Game.Focus.z);

            if (wait > 0 && (focus - last).sqrMagnitude < 15 * 15 && turned == Gaze.Turn)
            {
                return;
            }

            turned = Gaze.Turn;
            wait = 0.5f;
            last = focus;
            Look(focus);
        }

        int turned = -1;

        /// <summary>In a thick fog nothing is seen of them: they are not drawn at all.</summary>
        bool lost;

        void Look(Vector2 focus)
        {
            lost = RenderSettings.fogEndDistance < 260;
            var reach = Mathf.CeilToInt(far / Side);
            int cx = Mathf.FloorToInt(focus.x / Side), cz = Mathf.FloorToInt(focus.y / Side);

            var now = Time.unscaledTime;

            foreach (var tile in tiles.Values)
            {
                tile.Distance = (tile.Centre - focus).magnitude;
                tile.Seen = Gaze.Sees(tile.X * Side, tile.Z * Side, Side, 0) ? now : tile.Seen;
            }

            if (Gaze.Only)
            {
                // What one has turned away from before it was even begun is not made.
                lock (work)
                {
                    for (var i = work.Count - 1; i >= 0; i--)
                    {
                        if (now - work[i].Seen > 0.5f && !work[i].Made)
                        {
                            tiles.Remove(Key(work[i].X, work[i].Z));
                            work.RemoveAt(i);
                        }
                    }
                }
            }

            for (var dz = -reach; dz <= reach; dz++)
            {
                for (var dx = -reach; dx <= reach; dx++)
                {
                    int x = cx + dx, z = cz + dz;
                    var centre = new Vector2((x + 0.5f) * Side, (z + 0.5f) * Side);
                    var distance = (centre - focus).magnitude;

                    if (distance > far || Mathf.Max(Mathf.Abs(centre.x), Mathf.Abs(centre.y)) > Massif.Half || tiles.ContainsKey(Key(x, z)) || !Gaze.Sees(x * Side, z * Side, Side, 0))
                    {
                        continue;
                    }

                    var tile = new Tile { X = x, Z = z, Centre = centre, Distance = distance, Seen = now, Origin = new Vector3(centre.x, Massif.Smooth(centre.x, centre.y), centre.y) };
                    tiles[Key(x, z)] = tile;
                    Ask(tile);
                }
            }

            List<long> gone = null;

            foreach (var pair in tiles)
            {
                var tile = pair.Value;

                if ((tile.Distance > far + 300 || now - tile.Seen > Gaze.Keep) && tile.Made && !tile.Asked)
                {
                    (gone ?? (gone = new List<long>())).Add(pair.Key);
                }
                else if (tile.Distance < 500 && !tile.Asked && tile.Made && Forest.Hidden.Count > 0 && Count(tile) != tile.Hidden)
                {
                    Ask(tile);
                }

                if (tile.Renderer != null)
                {
                    tile.Renderer.enabled = !lost && !Forest.Holds(tile.X, tile.Z);
                }
            }

            if (gone != null)
            {
                foreach (var key in gone)
                {
                    var tile = tiles[key];
                    tiles.Remove(key);

                    if (tile.Mesh != null)
                    {
                        Destroy(tile.Mesh);
                    }

                    if (tile.Renderer != null)
                    {
                        tile.Renderer.enabled = false;
                        spare.Push(tile.Renderer);
                    }
                }
            }
        }

        static bool Inside(Tile tile, long key)
        {
            var (x, z) = LivingWorld.PlaceOf(key);

            return Mathf.Abs(x - tile.Centre.x) <= Side / 2 && Mathf.Abs(z - tile.Centre.y) <= Side / 2;
        }

        static int Count(Tile tile)
        {
            var n = 0;

            foreach (var key in Forest.Hidden)
            {
                n += Inside(tile, key) ? 1 : 0;
            }

            return n;
        }

        void Ask(Tile tile)
        {
            tile.Asked = true;
            tile.Hidden = 0;
            tile.Leave = null;

            if (Forest.Hidden.Count > 0)
            {
                var leave = new List<long>();

                foreach (var key in Forest.Hidden)
                {
                    if (Inside(tile, key))
                    {
                        leave.Add(key);
                    }
                }

                tile.Hidden = leave.Count;
                tile.Leave = leave.Count > 0 ? leave.ToArray() : null;
            }

            lock (work)
            {
                work.Add(tile);
                Monitor.Pulse(work);
            }
        }

        void Raise(Tile tile)
        {
            tile.Asked = false;
            tile.Made = true;

            // It was left behind meanwhile.
            if (!tiles.TryGetValue(Key(tile.X, tile.Z), out var known) || known != tile)
            {
                return;
            }

            if (tile.Corners.Length == 0)
            {
                if (tile.Renderer != null)
                {
                    tile.Renderer.enabled = false;
                    spare.Push(tile.Renderer);
                    tile.Renderer = null;
                }

                tile.Corners = null;
                tile.Faces = null;

                return;
            }

            if (tile.Renderer == null)
            {
                if (spare.Count > 0)
                {
                    tile.Renderer = spare.Pop();
                }
                else
                {
                    var made = new GameObject("Far wood");
                    made.transform.SetParent(transform, false);
                    made.AddComponent<MeshFilter>();
                    tile.Renderer = made.AddComponent<MeshRenderer>();
                    tile.Renderer.sharedMaterial = material;
                    tile.Renderer.shadowCastingMode = ShadowCastingMode.Off;
                    tile.Renderer.receiveShadows = false;
                    tile.Renderer.lightProbeUsage = LightProbeUsage.Off;
                    tile.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }

                tile.Renderer.transform.position = tile.Origin;
            }

            const MeshUpdateFlags quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            var mesh = tile.Mesh != null ? tile.Mesh : new Mesh { name = "Far wood" };
            mesh.Clear();
            mesh.SetVertexBufferParams(tile.Corners.Length, layout);
            mesh.SetVertexBufferData(tile.Corners, 0, 0, tile.Corners.Length, 0, quick);
            mesh.SetIndexBufferParams(tile.Faces.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(tile.Faces, 0, 0, tile.Faces.Length, quick);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, tile.Faces.Length) { vertexCount = tile.Corners.Length }, quick);
            mesh.bounds = tile.Bounds;
            tile.Mesh = mesh;
            tile.Renderer.GetComponent<MeshFilter>().sharedMesh = mesh;
            tile.Renderer.enabled = !lost && !Forest.Holds(tile.X, tile.Z);
            tile.Corners = null;
            tile.Faces = null;
        }
    }
}
