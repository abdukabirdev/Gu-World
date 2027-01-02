using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>A grown tree's solid shape in the world: what the hero stands on and climbs (see Hero's climbing).</summary>
    public class TreeSolid : MonoBehaviour
    {
        public TreeSpecies Species;
        public float Height;
        /// <summary>The trunk and the limbs one can climb or stand on, in the tree's own space (TreeModel.Climb; the transform scales them).</summary>
        public List<Core.Gen.Flora.TreeLimb> Limbs;

        /// <summary>The limb at a point of the world (its radius in metres, its depth: 0 the trunk), if one is within a hand of it.</summary>
        public bool LimbAt(Vector3 point, out float radius, out int depth)
        {
            radius = 0;
            depth = -1;
            var local = transform.InverseTransformPoint(point);
            var scale = Mathf.Max(0.01f, transform.lossyScale.x);

            if (!Core.Movement.NearestLimb(Limbs, new Core.Gen.V3(local.x, local.y, local.z), out var r, out var d, out var gap) || gap * scale > 0.35f)
            {
                return false;
            }

            radius = r * scale;
            depth = d;

            return true;
        }

        /// <summary>The tree's key among the tops reached (its foot, to the metre).</summary>
        public string Key => Core.Movement.TreeKey(transform.position.x, transform.position.z);
    }

    /// <summary>
    /// The woods, groves and rocks of the plan's scatter, round the hero. Every tree is grown by the
    /// generator (Core/Gen/Flora): variants of each kind — open and crowded, straight and leaning,
    /// a few seeds — are grown on a worker thread as the hero comes near woods that need them, and
    /// each tree of the map wears the variant nearest its asking, turned so it leans where its wind
    /// and slope push it and scaled to its height.
    ///
    /// A variant is several materials: its bark (with moss), its foliage (cut out), what lives on
    /// it. Each level of detail is one mesh with a sub-mesh per material, drawn in instanced
    /// batches; the level is picked by distance. Near the hero every tree also has a solid — its
    /// trunk, roots and thick limbs as a mesh collider — to walk on and climb. Boulders, shrubs
    /// and reeds are shapes made in code, drawn the same way.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public partial class Forest : MonoBehaviour
    {
        WorldPlan plan;
        float near, far;
        float[] lodReach;
        float wait;
        Vector2Int lastCell = new Vector2Int(int.MinValue, int.MinValue);
        Vector3 lastFocus;

        // The plan's cells as worked out (shared with the worker thread).
        readonly Dictionary<long, List<Instance>> cells = new Dictionary<long, List<Instance>>();
        readonly HashSet<long> asked = new HashSet<long>();
        readonly Queue<(int x, int z)> toWork = new Queue<(int, int)>();
        System.Threading.Thread worker, grower;
        volatile bool stopping;

        // The trees' variants: asked for by the main thread, grown on their own thread, then turned into the engine's meshes a level a frame.
        TreeLibrary library;
        readonly Queue<int> toGrow = new Queue<int>();
        readonly HashSet<int> wanted = new HashSet<int>();
        readonly Queue<(int key, TreeModel model)> grownNow = new Queue<(int, TreeModel)>();

        /// <summary>One grown tree of a kind as the engine draws it.</summary>
        public sealed class Variant
        {
            public TreeModel Model;
            public Mesh[] Lods;
            public Material[][] Materials;
            public Mesh Solid;
            public int Uploaded;
            public float Height, TrunkRadius;
            public bool Ready => Uploaded >= 4;
        }

        readonly Dictionary<int, Variant> variants = new Dictionary<int, Variant>();
        readonly List<Variant> uploading = new List<Variant>();

        // Near: solids kept by cell.
        readonly Dictionary<long, List<GameObject>> placed = new Dictionary<long, List<GameObject>>();
        readonly Dictionary<int, Stack<GameObject>> solids = new Dictionary<int, Stack<GameObject>>();
        readonly Dictionary<string, Stack<GameObject>> rocks = new Dictionary<string, Stack<GameObject>>();

        // Everything drawn: batches of matrices by mesh.
        class Batch
        {
            public Mesh Mesh;
            public Material[] Materials;
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>();
            /// <summary>What each of them throws: no shadow, its own, or it is here for the shadow alone (of a thing drawn finer than that).</summary>
            public readonly List<byte> Throws = new List<byte>();
            /// <summary>The ball round each of them (its middle, its radius): what the camera does not see is not drawn.</summary>
            public readonly List<Vector4> Balls = new List<Vector4>();
            Vector3 middle;
            float reach = -1;

            public void Add(in Matrix4x4 at, byte throws)
            {
                if (reach < 0)
                {
                    middle = Mesh.bounds.center;
                    reach = Mesh.bounds.extents.magnitude;
                }

                Vector4 ball = at.MultiplyPoint3x4(middle);
                // Everything here is scaled alike every way; stones may lean with the slope.
                ball.w = reach * Mathf.Sqrt(at.m01 * at.m01 + at.m11 * at.m11 + at.m21 * at.m21);
                Matrices.Add(at);
                Balls.Add(ball);
                Throws.Add(throws);
            }

            public void Clear()
            {
                Matrices.Clear();
                Balls.Clear();
                Throws.Clear();
            }
        }

        readonly Dictionary<long, Batch> batches = new Dictionary<long, Batch>();
        readonly Dictionary<int, Mesh> shapes = new Dictionary<int, Mesh>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        Material vertexLit, swaying;

        // ------------------------------------------------------------------ For the living world

        /// <summary>One tree or stone of the woods as it stands: what a blow finds there.</summary>
        public struct Stand
        {
            public long Key;
            public Instance Thing;
            /// <summary>Its transform: where its own space's foot is, its turn and scale.</summary>
            public Vector3 At;
            public Quaternion Turn;
            public float Scale;
            /// <summary>Metres: a tree's height and trunk, a stone's size across.</summary>
            public float Height, Radius;
            /// <summary>A tree's meshes; null for a stone.</summary>
            public Variant Tree;
            /// <summary>A stone's mesh; null for a tree.</summary>
            public Mesh Stone;
            public Matrix4x4 Matrix => Matrix4x4.TRS(At, Turn, Vector3.one * Scale);
        }

        /// <summary>Things drawn by someone else now (a charred tree, a stone in pieces): left out of the batches.</summary>
        public static readonly HashSet<long> Hidden = new HashSet<long>();
        /// <summary>Of those, the ones whose solid is gone too (felled, rolled away, split).</summary>
        public static readonly HashSet<long> Gone = new HashSet<long>();

        /// <summary>The trees or the stones whose foot is within reach of a point (only of cells worked out and trees grown).</summary>
        public static void Near(Vector3 at, float radius, bool trees, List<Stand> into)
        {
            var forest = instance;

            if (forest == null)
            {
                return;
            }

            var x0 = Mathf.FloorToInt((at.x - radius) / Scatter.CellSize);
            var x1 = Mathf.FloorToInt((at.x + radius) / Scatter.CellSize);
            var z0 = Mathf.FloorToInt((at.z - radius) / Scatter.CellSize);
            var z1 = Mathf.FloorToInt((at.z + radius) / Scatter.CellSize);

            for (var z = z0; z <= z1; z++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    List<Instance> list;

                    lock (forest.cells)
                    {
                        forest.cells.TryGetValue(Key(x, z), out list);
                    }

                    if (list == null)
                    {
                        continue;
                    }

                    var grounds = forest.GroundsOf(Key(x, z), list);

                    for (var i = 0; i < list.Count; i++)
                    {
                        var thing = list[i];
                        var dx = thing.At.X - at.x;
                        var dz = thing.At.Z - at.z;
                        var spread = trees ? 1.5f : thing.Scale;

                        if ((thing.Kind == Strewn.Tree) == trees && (trees || thing.Kind == Strewn.Boulder) && dx * dx + dz * dz <= (radius + spread) * (radius + spread) && forest.StandOf(thing, grounds[i], out var stand))
                        {
                            into.Add(stand);
                        }
                    }
                }
            }
        }

        /// <summary>The thing that stands (or stood) at a place, by its name in the living world.</summary>
        public static bool Find(long key, bool tree, out Stand found)
        {
            var (x, z) = Core.Living.LivingWorld.PlaceOf(key);
            var near = new List<Stand>();
            Near(new Vector3(x, 0, z), 0.3f, tree, near);

            foreach (var stand in near)
            {
                if (stand.Key == key)
                {
                    found = stand;

                    return true;
                }
            }

            found = default;

            return false;
        }

        /// <summary>A bush of the woods as it stands: its model by name, its place, its size in metres.</summary>
        public struct Shrub
        {
            public long Key;
            public string Kind;
            public Vector3 At;
            public Quaternion Turn;
            public float Scale, Height, Width;
            public Variant Whole;
        }

        /// <summary>The bushes (and ferns, reeds, moss mounds) whose edge is within reach of a point; only those whose model is read.</summary>
        public static void Shrubs(Vector3 at, float reach, List<Shrub> into)
        {
            var forest = instance;

            if (forest == null)
            {
                return;
            }

            // The widest of them is some three metres across.
            var wide = reach + 1.8f;

            for (var z = Mathf.FloorToInt((at.z - wide) / Scatter.CellSize); z <= Mathf.FloorToInt((at.z + wide) / Scatter.CellSize); z++)
            {
                for (var x = Mathf.FloorToInt((at.x - wide) / Scatter.CellSize); x <= Mathf.FloorToInt((at.x + wide) / Scatter.CellSize); x++)
                {
                    List<Instance> list;

                    lock (forest.cells)
                    {
                        forest.cells.TryGetValue(Key(x, z), out list);
                    }

                    if (list == null)
                    {
                        continue;
                    }

                    var grounds = forest.GroundsOf(Key(x, z), list);

                    for (var i = 0; i < list.Count; i++)
                    {
                        var thing = list[i];
                        float dx = thing.At.X - at.x, dz = thing.At.Z - at.z;

                        if (thing.Kind != Strewn.Shrub || dx * dx + dz * dz > wide * wide || !forest.Modelled(thing, out var variant, out var key, out var scale) || variant == null)
                        {
                            continue;
                        }

                        var model = ModelOf(key);
                        var half = reach + model.Width * scale * 0.5f;

                        if (dx * dx + dz * dz <= half * half)
                        {
                            into.Add(new Shrub
                            {
                                Key = Core.Living.LivingWorld.KeyOf(thing.At.X, thing.At.Z), Kind = model.Name, At = new Vector3(thing.At.X, grounds[i] - 0.05f, thing.At.Z), Turn = Turned(thing, thing.Yaw),
                                Scale = scale, Height = model.Height * scale, Width = model.Width * scale, Whole = variant,
                            });
                        }
                    }
                }
            }
        }

        /// <summary>The first bush a look goes into: they have no solids, the eye's line is held against their domes.</summary>
        /// <param name="far">How far the look goes; how far it is to the bush.</param>
        public static bool ShrubOn(Vector3 eye, Vector3 way, ref float far, out Shrub found)
        {
            found = default;
            var met = false;
            var near = new List<Shrub>();
            var seen = new HashSet<long>();

            for (var at = 3f; at - 3 < far; at += 6)
            {
                near.Clear();
                Shrubs(eye + way * at, 3.2f, near);

                foreach (var one in near)
                {
                    if (!seen.Add(one.Key) || !Core.Living.Shrubs.Woody(one.Kind) || Hidden.Contains(one.Key) && LivingField.Instance != null && !LivingField.Instance.Bushes(one.Key))
                    {
                        continue;
                    }

                    // The dome as a ball of one metre.
                    var wide = new Vector3(one.Width * 0.42f, one.Height * 0.5f, one.Width * 0.42f);
                    var from = eye - one.At - Vector3.up * wide.y;
                    from = new Vector3(from.x / wide.x, from.y / wide.y, from.z / wide.z);
                    var to = new Vector3(way.x / wide.x, way.y / wide.y, way.z / wide.z);
                    float a = to.sqrMagnitude, b = Vector3.Dot(from, to), c = from.sqrMagnitude - 1, d = b * b - a * c;

                    if (d <= 0)
                    {
                        continue;
                    }

                    var enters = (-b - Mathf.Sqrt(d)) / a;

                    if (enters > 0.3f && enters < far)
                    {
                        // A third of the way into it.
                        far = enters + Mathf.Sqrt(d) / a * 0.66f;
                        found = one;
                        met = true;
                    }
                }
            }

            return met;
        }

        /// <summary>The bush that stands (or stood) at a place, by its name in the living world.</summary>
        public static bool FindShrub(long key, out Shrub found)
        {
            var (x, z) = Core.Living.LivingWorld.PlaceOf(key);
            var near = new List<Shrub>();
            Shrubs(new Vector3(x, 0, z), 0.3f, near);

            foreach (var one in near)
            {
                if (one.Key == key)
                {
                    found = one;

                    return true;
                }
            }

            found = default;

            return false;
        }

        bool StandOf(in Instance thing, float ground, out Stand stand)
        {
            stand = new Stand { Key = Core.Living.LivingWorld.KeyOf(thing.At.X, thing.At.Z), Thing = thing };

            if (thing.Kind == Strewn.Boulder)
            {
                stand.At = new Vector3(thing.At.X, ground - 0.05f, thing.At.Z);
                stand.Turn = Quaternion.Euler(0, thing.Yaw, 0);
                Lie(thing, ground, ref stand.At, ref stand.Turn);
                Vector3 size;

                if (Modelled(thing, out var made, out var key, out var own))
                {
                    if (made == null)
                    {
                        return false;
                    }

                    // The mesh's own bounds: a level of detail has room for the wind added.
                    var model = ModelOf(key);
                    stand.Stone = made.Lods[0];
                    stand.Scale = own;
                    size = new Vector3(model.Width, model.Height, model.Width);
                }
                else
                {
                    stand.Stone = Shape(thing);
                    stand.Scale = thing.Scale;
                    size = stand.Stone.bounds.size;
                }

                stand.Radius = (size.x + size.y + size.z) / 3 * stand.Scale;
                stand.Height = size.y * stand.Scale;

                return true;
            }

            if (thing.Kind != Strewn.Tree || thing.Species < 0 || thing.Species >= Trees.All.Length)
            {
                return false;
            }

            stand.Tree = VariantOf(thing.Species, library.Choose(thing));

            if (stand.Tree == null)
            {
                return false;
            }

            var (yaw, scale) = library.Place(thing, stand.Tree.Height);
            stand.At = new Vector3(thing.At.X, ground - 0.1f, thing.At.Z);
            stand.Turn = Turned(thing, yaw);
            stand.Scale = scale;
            stand.Height = stand.Tree.Height * scale;
            stand.Radius = stand.Tree.TrunkRadius * scale;

            return true;
        }

        /// <summary>Hidden or Gone changed: the batches are made again on the next frame, and the solids that are gone go to their pools.</summary>
        public static void Again()
        {
            var forest = instance;

            if (forest == null)
            {
                return;
            }

            forest.wait = 0;

            if (Gone.Count == 0)
            {
                return;
            }

            foreach (var made in forest.placed.Values)
            {
                for (var i = made.Count - 1; i >= 0; i--)
                {
                    if (made[i] != null && Gone.Contains(Core.Living.LivingWorld.KeyOf(made[i].transform.position.x, made[i].transform.position.z)))
                    {
                        forest.Release(made[i]);
                        made.RemoveAt(i);
                    }
                }
            }
        }

        /// <summary>A thing is whole again (a wood closed over an old wound): its cell's solids are made afresh.</summary>
        public static void Whole(long key)
        {
            Hidden.Remove(key);

            if (Gone.Remove(key) && instance != null)
            {
                var (x, z) = Core.Living.LivingWorld.PlaceOf(key);
                var cell = Key(Mathf.FloorToInt(x / Scatter.CellSize), Mathf.FloorToInt(z / Scatter.CellSize));

                if (instance.placed.TryGetValue(cell, out var made))
                {
                    foreach (var one in made)
                    {
                        instance.Release(one);
                    }

                    instance.placed.Remove(cell);
                }
            }

            Again();
        }

        static bool Left(HashSet<long> set, in Instance thing) => set.Count > 0 && set.Contains(Core.Living.LivingWorld.KeyOf(thing.At.X, thing.At.Z));

        public static int Drawn { get; private set; }
        public static string Count() => $"{Drawn} trees and shapes drawn; tree variants ready {(instance != null ? instance.ReadyCount() : 0)}";
        static Forest instance;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public static Forest Make(Transform parent, WorldPlan plan)
        {
            var root = new GameObject("Forest");
            root.transform.SetParent(parent, false);
            var forest = root.AddComponent<Forest>();
            instance = forest;
            Hidden.Clear();
            Gone.Clear();
            forest.plan = plan;
            forest.near = Quality.Level >= 2 ? 260 : Quality.Level == 1 ? 180 : 120;
            forest.far = Quality.Level >= 2 ? 1500 : Quality.Level == 1 ? 900 : 500;
            // Where each level of detail gives way to the next.
            forest.lodReach = Quality.Level >= 2 ? new[] { 130f, 320f, 700f } : Quality.Level == 1 ? new[] { 55f, 150f, 380f } : new[] { 40f, 110f, 260f };

            if (Massif.On)
            {
                forest.near = Quality.Level >= 2 ? 90 : Quality.Level == 1 ? 60 : 45;
                forest.lodReach = Quality.Level >= 2 ? new[] { 45f, 130f, 330f } : Quality.Level == 1 ? new[] { 24f, 75f, 190f } : new[] { 14f, 48f, 120f };
            }

            forest.vertexLit = Models.VertexLit(Color.white, 0);
            forest.swaying = Models.VertexLit(Color.white, 0.04f);
            forest.library = new TreeLibrary(Quality.Level >= 2 ? 3 : Quality.Level == 1 ? 2 : 1);
            forest.worker = new System.Threading.Thread(forest.Work) { IsBackground = true, Name = "GU World forest" };
            forest.worker.Start();
            forest.grower = new System.Threading.Thread(forest.GrowTrees) { IsBackground = true, Name = "GU World trees", Priority = System.Threading.ThreadPriority.BelowNormal };
            forest.grower.Start();

            return forest;
        }

        void OnDestroy()
        {
            stopping = true;

            lock (toWork)
            {
                System.Threading.Monitor.PulseAll(toWork);
            }

            lock (toGrow)
            {
                System.Threading.Monitor.PulseAll(toGrow);
            }

            if (instance == this)
            {
                instance = null;
            }
        }

        int ReadyCount()
        {
            var n = 0;

            foreach (var variant in variants.Values)
            {
                n += variant.Ready ? 1 : 0;
            }

            return n;
        }

        // ------------------------------------------------------------------ The workers

        void Work()
        {
            while (!stopping)
            {
                (int x, int z) next;

                lock (toWork)
                {
                    while (toWork.Count == 0 && !stopping)
                    {
                        System.Threading.Monitor.Wait(toWork);
                    }

                    if (stopping)
                    {
                        return;
                    }

                    next = toWork.Dequeue();
                }

                List<Instance> made;

                try
                {
                    made = plan.Scatter.Cell(next.x, next.z);
                }
                catch (System.Exception error)
                {
                    Debug.LogError($"GU World: forest cell {next.x},{next.z} failed: {error}");
                    made = new List<Instance>();
                }

                lock (cells)
                {
                    cells[Key(next.x, next.z)] = made;
                }
            }
        }

        /// <summary>Grows the variants the main thread asks for, in the order asked (nearest woods first).</summary>
        void GrowTrees()
        {
            while (!stopping)
            {
                int key;

                lock (toGrow)
                {
                    while (toGrow.Count == 0 && !stopping)
                    {
                        System.Threading.Monitor.Wait(toGrow);
                    }

                    if (stopping)
                    {
                        return;
                    }

                    key = toGrow.Dequeue();
                }

                try
                {
                    var model = key >= StoneKeys ? Authored.Take(ModelOf(key).Name, Trees.WildPlum) : library.Get(key / 64, key % 64);

                    lock (grownNow)
                    {
                        grownNow.Enqueue((key, model));
                    }
                }
                catch (System.Exception error)
                {
                    Debug.LogError($"GU World: {(key >= StoneKeys ? "reading " + ModelOf(key).Name : "growing tree " + Trees.All[key / 64].Id + " variant " + key % 64)} failed: {error}");
                }
            }
        }

        /// <summary>Asks for a variant (once); null until it is grown and its meshes are made.</summary>
        Variant VariantOf(int kind, int variant)
        {
            var key = kind * 64 + variant;

            if (variants.TryGetValue(key, out var found))
            {
                return found.Ready ? found : null;
            }

            if (wanted.Add(key))
            {
                var species = Trees.All[kind];

                if (species.Models != null && variant < species.Models.Length)
                {
                    Fetch(species.Models[variant].Name);
                }

                lock (toGrow)
                {
                    toGrow.Enqueue(key);
                    System.Threading.Monitor.Pulse(toGrow);
                }
            }

            return null;
        }

        /// <summary>A model made by hand is read from its file, and the engine opens files on the main thread only: held here for the grower. False when there is no such file.</summary>
        static bool Fetch(string name)
        {
            var file = Resources.Load<TextAsset>("Flora/" + name);

            if (file == null)
            {
                return false;
            }

            Authored.Hold(name, file.bytes);
            Resources.UnloadAsset(file);

            return true;
        }

        // The stones' and bushes' variants are numbered above the trees'.
        const int StoneKeys = 1 << 20, BushKeys = 1 << 21;
        readonly HashSet<int> missing = new HashSet<int>();

        static ThingModelled ModelOf(int key) => key >= BushKeys ? Authored.Bushes[key - BushKeys] : Authored.Stones[key - StoneKeys];

        /// <summary>
        /// The model made by hand that a stone or a bush wears, and its scale. False when it has none (then its shape is
        /// made in code); true with a null variant while it is being read.
        /// </summary>
        bool Modelled(in Instance thing, out Variant variant, out int key, out float scale)
        {
            variant = null;
            key = 0;
            scale = 1;

            if (thing.Kind != Strewn.Boulder && thing.Kind != Strewn.Shrub)
            {
                return false;
            }

            var stone = thing.Kind == Strewn.Boulder;
            var asked = stone ? thing.Scale : thing.Scale * 1.7f;

            if (thing.Species <= -2)
            {
                // The mountain's rules name the very model (MountainWoods.Forced).
                key = (stone ? StoneKeys : BushKeys) - 2 - thing.Species;
                scale = asked / ModelOf(key).Width;
            }
            else
            {
                key = (stone ? StoneKeys : BushKeys) + Authored.Choose(stone ? Authored.Stones : Authored.Bushes, asked, thing.Seed, out scale);
            }

            if (missing.Contains(key))
            {
                return false;
            }

            if (variants.TryGetValue(key, out var found))
            {
                variant = found.Ready ? found : null;

                return true;
            }

            if (wanted.Add(key))
            {
                if (!Fetch(ModelOf(key).Name))
                {
                    missing.Add(key);

                    return false;
                }

                lock (toGrow)
                {
                    toGrow.Enqueue(key);
                    System.Threading.Monitor.Pulse(toGrow);
                }
            }

            return true;
        }

        /// <summary>Takes what the grower has grown and turns it into the engine's meshes: one level of one variant a frame, so no frame stalls.</summary>
        void Upload()
        {
            lock (grownNow)
            {
                while (grownNow.Count > 0)
                {
                    var (key, model) = grownNow.Dequeue();
                    var variant = new Variant { Model = model, Lods = new Mesh[4], Materials = new Material[4][], Height = model.Height, TrunkRadius = model.TrunkRadius };
                    variants[key] = variant;
                    uploading.Add(variant);
                }
            }

            if (uploading.Count == 0)
            {
                return;
            }

            var next = uploading[0];
            var model0 = next.Model;
            // The far levels first: a wood shows as soon as its distant shape is ready.
            var lod = 3 - next.Uploaded;

            if (lod >= 0)
            {
                next.Lods[lod] = MeshOf(model0.Lods[lod], $"{model0.Name ?? model0.Species.Id} LOD{lod}", out var parts);
                next.Materials[lod] = new Material[parts.Count];

                for (var i = 0; i < parts.Count; i++)
                {
                    next.Materials[lod][i] = MaterialFor(model0.Species, Petals(parts[i], model0.Name));
                }

                // The generator's copy of this level is not needed again.
                model0.Lods[lod] = null;
                next.Uploaded++;
            }

            if (next.Uploaded >= 4)
            {
                next.Solid = model0.Collision != null ? Meshes.From(model0.Collision, (model0.Name ?? model0.Species.Id) + " solid") : null;
                model0.Collision = null;
                uploading.RemoveAt(0);
            }
        }

        /// <summary>What the stones of the woods are drawn with, outside and on their broken faces; null while their shapes are made in code.</summary>
        /// <summary>The shape of some boulder, to make another like it: of one that lies near a place, else one made in code.</summary>
        public static Mesh AnyStone(Vector3 about)
        {
            if (instance == null)
            {
                return null;
            }

            var near = new List<Stand>();
            Near(about, 70, false, near);
            near.RemoveAll(one => one.Stone == null || one.Radius < 0.35f);

            return near.Count > 0 ? near[Random.Range(0, near.Count)].Stone : instance.Shape(new Instance { Kind = Strewn.Boulder, Seed = Random.Range(0, 6) });
        }

        public static Material StoneMaterial(bool inner) => instance != null && instance.missing.Count == 0 ? MaterialFor(Trees.WildPlum, inner ? "rock:rock_inner" : "rock:rock") : null;

        /// <summary>A level of detail as one mesh, a sub-mesh per material.</summary>
        public static Mesh MeshOf(TreeLod lod, string name, out List<string> parts)
        {
            parts = new List<string>();
            var total = 0;

            foreach (var part in lod.Parts)
            {
                total += part.Mesh.VertexCount;
            }

            var vertices = new Vector3[total];
            var normals = new Vector3[total];
            var uvs = new Vector2[total];
            var colours = new Color32[total];
            // The mountain's middle crowns are whole boughs painted on cards, which turn to the eye (TreeLeaf).
            var boughs = Massif.On && lod.Parts.Exists(part => part.Material.StartsWith("leaf:qm_bough"));
            var stems = boughs ? new Vector4[total] : null;
            var ways = boughs ? new Vector4[total] : null;
            var mesh = new Mesh { name = name };

            if (total > 65000)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            var at = 0;
            var triangles = new List<int[]>();

            foreach (var part in lod.Parts)
            {
                var data = part.Mesh;
                var count = data.VertexCount;

                for (var i = 0; i < count; i++)
                {
                    vertices[at + i] = new Vector3(data.Positions[i * 3], data.Positions[i * 3 + 1], data.Positions[i * 3 + 2]);
                    normals[at + i] = new Vector3(data.Normals[i * 3], data.Normals[i * 3 + 1], data.Normals[i * 3 + 2]);
                    uvs[at + i] = new Vector2(data.Uvs[i * 2], data.Uvs[i * 2 + 1]);
                    colours[at + i] = new Color32((byte)(Mathf.Clamp01(data.Colours[i * 4]) * 255), (byte)(Mathf.Clamp01(data.Colours[i * 4 + 1]) * 255),
                        (byte)(Mathf.Clamp01(data.Colours[i * 4 + 2]) * 255), (byte)(Mathf.Clamp01(data.Colours[i * 4 + 3]) * 255));
                }

                var indices = new int[data.Triangles.Count];

                for (var i = 0; i < indices.Length; i++)
                {
                    indices[i] = data.Triangles[i] + at;
                }

                if (Massif.On && indices.Length == count / 4 * 6 && (part.Material.StartsWith("leaf:qm_leaf") || part.Material.StartsWith("leaf:qm_bough")))
                {
                    // Each card's number rides on its place across the sheet, in whole twos (GuCard in Leaves.hlsl): by it a bare crown leaves most of them out. What is cut off a tree keeps it.
                    for (var i = 0; i < count; i++)
                    {
                        uvs[at + i].x += (1 + i / 4 % 63) * 2 + 0.5f;
                    }

                    if (boughs && part.Material.StartsWith("leaf:qm_bough"))
                    {
                        Stems(vertices, at, count, stems, ways);
                    }
                }

                triangles.Add(indices);
                parts.Add(part.Material);
                at += count;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors32 = colours;

            if (boughs)
            {
                mesh.SetUVs(1, stems);
                mesh.SetUVs(2, ways);
            }

            mesh.subMeshCount = triangles.Count;

            for (var i = 0; i < triangles.Count; i++)
            {
                mesh.SetTriangles(triangles[i], i, false);
            }

            mesh.RecalculateBounds();
            // The foliage sways past the mesh's own bounds.
            var bounds = mesh.bounds;
            bounds.Expand(2);
            mesh.bounds = bounds;

            return mesh;
        }

        /// <summary>
        /// What a bough's card (four corners: two at its stem, two at its tip) is turned by: the middle of its stem and half its
        /// width at the corner; its way, and how far along it the corner is.
        /// </summary>
        static void Stems(Vector3[] corners, int from, int count, Vector4[] stems, Vector4[] ways)
        {
            for (var i = from; i + 3 < from + count; i += 4)
            {
                var stem = (corners[i] + corners[i + 1]) * 0.5f;
                var way = (corners[i + 2] + corners[i + 3]) * 0.5f - stem;
                var along = way.magnitude;

                if (along < 0.02f)
                {
                    continue;
                }

                way /= along;
                float low = (corners[i + 1] - corners[i]).magnitude * 0.5f, high = (corners[i + 3] - corners[i + 2]).magnitude * 0.5f;

                for (var k = 0; k < 4; k++)
                {
                    stems[i + k] = new Vector4(stem.x, stem.y, stem.z, (k % 2 == 0 ? -1 : 1) * (k < 2 ? low : high));
                    ways[i + k] = new Vector4(way.x, way.y, way.z, k < 2 ? 0 : along);
                }
            }
        }

        /// <summary>Petals and berries are out at their own time of the year: those of a kind that has one get a material of their own.</summary>
        public static string Petals(string part, string model)
        {
            if (part != "extra" || model == null || !WorldMode.Empty)
            {
                return part;
            }

            var kind = Core.Living.Climate.LeafyOf(model);

            return kind == (int)Core.Living.Climate.Leafy.Azalea || kind == (int)Core.Living.Climate.Leafy.Rose || kind == (int)Core.Living.Climate.Leafy.Berry ? part + ":" + kind : part;
        }

        static readonly List<(Material material, string name)> plums = new List<(Material, string)>();
        static bool blossom;

        /// <summary>The plums flower on the bare wood before their leaves open: their sprays and boughs are other pictures then.</summary>
        public static void Blossom(bool now)
        {
            if (now == blossom)
            {
                return;
            }

            blossom = now;

            foreach (var (material, name) in plums)
            {
                Blossom(material, name);
            }
        }

        static void Blossom(Material material, string name)
        {
            var wears = blossom ? name + "_flower" : name;
            var texture = Resources.Load<Texture2D>("Trees/" + wears);

            if (texture == null)
            {
                return;
            }

            texture.wrapMode = TextureWrapMode.Clamp;
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Leafy", Core.Living.Climate.LeafyOf(wears));
            Bare(material, wears);
        }

        static readonly Dictionary<string, Texture2D> bares = new Dictionary<string, Texture2D>();

        /// <summary>
        /// What is left of a sheet of leaves when they fall (qm_..._bare.bytes: the sheet's width, height and number of sizes, then each size's dots from the
        /// bottom row up): each leaf's own number and the bare twigs behind them. Only the kinds that shed their leaves have one; without it none falls.
        /// </summary>
        static void Bare(Material material, string name)
        {
            if (!bares.TryGetValue(name, out var sheet) || sheet == null)
            {
                var data = Resources.Load<TextAsset>("Trees/" + name + "_bare");

                if (data == null)
                {
                    return;
                }

                var bytes = data.bytes;
                int wide = System.BitConverter.ToInt32(bytes, 0), high = System.BitConverter.ToInt32(bytes, 4), sizes = System.BitConverter.ToInt32(bytes, 8);
                // The nearest dot and nothing between: a leaf's number is never the mean of two.
                sheet = new Texture2D(wide, high, TextureFormat.RG16, sizes, true) { name = name + " bare", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var at = 12;

                for (var size = 0; size < sizes; size++)
                {
                    sheet.SetPixelData(bytes, size, at);
                    at += 2 * Mathf.Max(1, wide >> size) * Mathf.Max(1, high >> size);
                }

                sheet.Apply(false, true);
                Resources.UnloadAsset(data);
                bares[name] = sheet;
            }

            material.SetTexture("_Bare", sheet);
        }

        /// <summary>The material of one part of a kind of tree: its bark (with the moss), its foliage, the rest.</summary>
        /// <summary>The material for a part of a tree (shared by every forest, and by the editor's baker).</summary>
        public static Material MaterialFor(TreeSpecies species, string part)
        {
            var vertexLit = Models.VertexLit(Color.white, 0);
            var key = part.StartsWith("bark:") ? part + "|" + species.Id : part;

            if (materials.TryGetValue(key, out var material))
            {
                return material;
            }

            if (part.StartsWith("bark:"))
            {
                var name = part.Substring(5);
                var shader = Resources.Load<Shader>("Shaders/TreeBark");
                var texture = Resources.Load<Texture2D>("Trees/" + name);

                if (shader != null && texture != null)
                {
                    material = new Material(shader) { name = "Bark " + name + " " + species.Id };
                    material.SetTexture("_BaseMap", texture);
                    material.SetTexture("_HeightMap", Resources.Load<Texture2D>("Trees/" + name + "_h"));
                    material.SetTexture("_MossMap", Resources.Load<Texture2D>("Trees/moss"));
                    material.SetTexture("_MossHeight", Resources.Load<Texture2D>("Trees/moss_h"));
                    // The barks brought from Blender have their own colours.
                    // Fresh wood is light, but not the brightest thing in the wood: as its picture is, it shone in the sun like a lamp.
                    material.SetColor("_BaseColor", name == "qm_wood_split" ? new Color(0.66f, 0.63f, 0.62f, 1) : name.StartsWith("qm_") ? new Color(1.1f, 1.1f, 1.1f, 1) : new Color(species.BarkTint.R, species.BarkTint.G, species.BarkTint.B, 1));

                    if (name == "qm_bark_pine")
                    {
                        // Its plates are as large as a palm, not as a plate: twice round where the model has it once.
                        material.SetTextureScale("_BaseMap", new Vector2(2, 1.6f));
                        material.SetFloat("_Bump", 0.036f);
                    }

                    if (name == "qm_bark_dead")
                    {
                        // The bare wood is nearly smooth: as deep as bark, its grain stood out in black and white stripes.
                        material.SetFloat("_Bump", 0.018f);
                    }
                }
                else
                {
                    Debug.LogWarning($"GU World: no bark shader or texture for {name}; the tree is drawn plain");
                    material = new Material(vertexLit) { name = "Bark (plain) " + name };
                    material.SetColor("_BaseColor", new Color(0.36f, 0.3f, 0.25f, 1));
                }
            }
            else if (part.StartsWith("leaf:"))
            {
                var name = part.Substring(5);
                var shader = Resources.Load<Shader>("Shaders/TreeLeaf");
                var texture = Resources.Load<Texture2D>("Trees/" + name);

                if (shader != null && texture != null)
                {
                    material = new Material(shader) { name = "Foliage " + name };
                    texture.wrapMode = TextureWrapMode.Clamp;
                    material.SetTexture("_BaseMap", texture);
                    // Curtains and beards swing more than sprays.
                    material.SetFloat("_Sway", name.StartsWith("hang_") ? 0.35f : name == "qm_far" ? 0 : 0.16f);

                    if (WorldMode.Empty)
                    {
                        // From the near to the far, and the ground after them (its shader asks for 2445): what a crown hides is not painted at all.
                        material.renderQueue = name.StartsWith("qm_leaf") ? 2440 : 2442;
                        material.SetFloat("_Boughs", name.StartsWith("qm_bough") ? 1 : 0);
                        material.SetFloat("_Leafy", Core.Living.Climate.LeafyOf(name));
                        Bare(material, name);

                        if (name == "qm_leaf_plum" || name == "qm_bough_plum")
                        {
                            plums.Add((material, name));
                            Blossom(material, name);
                        }

                        if (name == "qm_far")
                        {
                            FarCrowns.Wear(material);
                        }
                    }
                }
                else
                {
                    Debug.LogWarning($"GU World: no foliage shader or texture for {name}; the tree is drawn plain");
                    material = new Material(vertexLit) { name = "Foliage (plain) " + name };
                    material.SetColor("_BaseColor", new Color(0.25f, 0.45f, 0.2f, 1));
                }
            }
            else if (part.StartsWith("rock:"))
            {
                // The mountain's own rock from three sides; the broken faces are paler and clean.
                var inner = part.EndsWith("inner");
                var shader = Resources.Load<Shader>("Shaders/Rock");
                var texture = Resources.Load<Texture2D>(inner ? "Trees/qm_rockin" : "Trees/qm_rock");

                if (shader != null && texture != null)
                {
                    material = new Material(shader) { name = "Rock " + part.Substring(5) };
                    // The picture is nearly black: by the water's pebbles the boulders looked like coal. Grey they are, and what is freshly broken is paler than the crust.
                    material.SetColor("_BaseColor", inner ? new Color(1.25f, 1.25f, 1.25f) : new Color(1.42f, 1.33f, 1.30f));
                    material.SetTexture("_BaseMap", texture);
                    material.SetTexture("_HeightMap", Resources.Load<Texture2D>(inner ? "Trees/qm_rockin_h" : "Trees/qm_rock_h"));
                    material.SetTexture("_MossMap", Resources.Load<Texture2D>("Trees/moss"));
                    material.SetFloat("_Moss", inner ? 0 : 1);
                    material.SetFloat("_Tile", inner ? 1.1f : 2.4f);
                }
                else
                {
                    Debug.LogWarning("GU World: no rock shader or texture; the stones are drawn plain");
                    material = new Material(vertexLit) { name = "Rock (plain)" };
                    material.SetColor("_BaseColor", inner ? new Color(0.54f, 0.53f, 0.5f, 1) : new Color(0.33f, 0.35f, 0.36f, 1));
                }
            }
            else if (part.StartsWith("soil:") && Resources.Load<Shader>("Shaders/Clod") is Shader lumps && System.Enum.TryParse<Core.Living.Matter>(part.Substring(5), out var earth))
            {
                // A hummock of peat is drawn as a lump of it: the earth's number, wet, not frozen.
                material = new Material(lumps) { name = "Earth " + earth };
                material.SetVector("_Lump", new Vector4(Core.Living.Beds.NumberOf(earth), 0.55f, 0, 3));
            }
            else if (part.StartsWith("ice:"))
            {
                // Floes, shards, needles of frost, icicles.
                material = IceSheets.Solid;
            }
            else if (part.StartsWith("extra"))
            {
                // Petals, berries, spikes from Blender: coloured by their vertices as the eye sees them, seen from both sides.
                material = new Material(vertexLit) { name = "Petals and berries" };
                material.SetFloat("_Seen", 1);
                material.SetFloat("_Cull", 0);
                material.SetFloat("_Sway", 0.012f);

                if (part.Length > 6 && int.TryParse(part.Substring(6), out var kind))
                {
                    var year = Core.Living.Climate.Of((Core.Living.Climate.Leafy)kind);
                    material.SetVector("_Blooms", new Vector4(year.BloomsFrom, year.BloomsTo, year.FruitsFrom, year.FruitsTo));
                }
            }
            else if (part == "glow")
            {
                var shader = Resources.Load<Shader>("Shaders/TreeGlow");
                material = shader != null ? new Material(shader) { name = "Glowing moss" } : new Material(vertexLit);
            }
            else
            {
                material = vertexLit;
            }

            material.enableInstancing = true;
            materials[key] = material;

            return material;
        }

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            var focus = Game.Focus;

            if (Massif.On)
            {
                UpdateMountain(focus);

                return;
            }

            var cell = new Vector2Int(Mathf.FloorToInt(focus.x / Scatter.CellSize), Mathf.FloorToInt(focus.z / Scatter.CellSize));
            wait -= Time.unscaledDeltaTime;
            Upload();

            // Again when the cell changes, every second, or when the hero has gone far enough that the levels of detail are stale.
            if (cell != lastCell || wait <= 0 || (focus - lastFocus).sqrMagnitude > lodReach[0] * lodReach[0] * 0.04f)
            {
                wait = 1;
                lastCell = cell;
                lastFocus = focus;
                Refresh(focus);
            }

        }

        // After the camera has moved (CameraRig's LateUpdate, before this one's by the order above), so nothing is missing at the picture's edge.
        void LateUpdate() => Draw();

        /// <summary>Asks for the cells within the far radius, places the near solids, rebuilds the batches.</summary>
        void Refresh(Vector3 focus)
        {
            var reach = Mathf.CeilToInt(far / Scatter.CellSize);
            var cx = Mathf.FloorToInt(focus.x / Scatter.CellSize);
            var cz = Mathf.FloorToInt(focus.z / Scatter.CellSize);
            var wantNear = new HashSet<long>();
            var order = new List<(int x, int z, float d)>();

            for (var dz = -reach; dz <= reach; dz++)
            {
                for (var dx = -reach; dx <= reach; dx++)
                {
                    var centre = new Vector2((cx + dx + 0.5f) * Scatter.CellSize, (cz + dz + 0.5f) * Scatter.CellSize);
                    var d = (centre - new Vector2(focus.x, focus.z)).magnitude;

                    if (d <= far + Scatter.CellSize)
                    {
                        order.Add((cx + dx, cz + dz, d));
                    }
                }
            }

            order.Sort((a, b) => a.d.CompareTo(b.d));

            foreach (var (x, z, d) in order)
            {
                var key = Key(x, z);

                if (!asked.Contains(key))
                {
                    asked.Add(key);

                    lock (toWork)
                    {
                        toWork.Enqueue((x, z));
                        System.Threading.Monitor.Pulse(toWork);
                    }
                }

                if (d <= near + Scatter.CellSize * 0.7f)
                {
                    wantNear.Add(key);
                }
            }

            // Near cells: solids placed (once their cell is worked out and their trees grown); cells that left the near ring: back to the pools.
            foreach (var key in new List<long>(placed.Keys))
            {
                if (!wantNear.Contains(key))
                {
                    foreach (var made in placed[key])
                    {
                        Release(made);
                    }

                    placed.Remove(key);
                }
            }

            foreach (var key in wantNear)
            {
                if (placed.ContainsKey(key))
                {
                    continue;
                }

                List<Instance> list;

                lock (cells)
                {
                    cells.TryGetValue(key, out list);
                }

                if (list == null)
                {
                    continue;
                }

                var made = new List<GameObject>();
                var complete = true;

                foreach (var thing in list)
                {
                    var one = Solid(thing, ref complete);

                    if (one != null)
                    {
                        made.Add(one);
                    }
                }

                if (complete)
                {
                    placed[key] = made;
                }
                else
                {
                    // Some of its trees are not grown yet: try the cell again on the next refresh.
                    foreach (var one in made)
                    {
                        Release(one);
                    }
                }
            }

            // Everything into the batches, by its level of detail.
            foreach (var batch in batches.Values)
            {
                batch.Clear();
            }

            var drawn = 0;
            var here = new Vector2(focus.x, focus.z);
            var detail = Mathf.Lerp(0.6f, 1f, Governor.Detail);

            foreach (var (x, z, d) in order)
            {
                List<Instance> list;

                lock (cells)
                {
                    cells.TryGetValue(Key(x, z), out list);
                }

                if (list == null)
                {
                    continue;
                }

                var grounds = GroundsOf(Key(x, z), list);

                for (var i = 0; i < list.Count; i++)
                {
                    var thing = list[i];
                    var ground = grounds[i];
                    var distance = Vector2.Distance(here, new Vector2(thing.At.X, thing.At.Z));

                    if (distance > far || Left(Hidden, thing))
                    {
                        continue;
                    }

                    if (thing.Kind == Strewn.Tree)
                    {
                        // The understorey is lost among the great trees long before they are lost in the haze.
                        if (thing.Species >= Trees.Grown && distance > lodReach[2] * (thing.Height > 9 ? 1.2f : 0.75f))
                        {
                            continue;
                        }

                        // The far woods thinned on lighter quality: a tree drops out by its own number.
                        if (distance > lodReach[2] && ((uint)thing.Seed % 100) / 100f > Quality.Trees)
                        {
                            continue;
                        }

                        // A giant holds its detail farther than a sapling.
                        var size = Mathf.Clamp(thing.Height / 40f, 0.6f, 2.2f);
                        var lod = distance < lodReach[0] * detail * size ? 0 : distance < lodReach[1] * detail * size ? 1 : distance < lodReach[2] * detail * size ? 2 : 3;

                        if (AddTree(thing, lod, ground, distance))
                        {
                            drawn++;
                        }

                        continue;
                    }

                    // Shrubs and reeds only in the middle distance.
                    if ((thing.Kind == Strewn.Shrub || thing.Kind == Strewn.Reeds) && distance > far * 0.4f)
                    {
                        continue;
                    }

                    if (Modelled(thing, out var model, out var name, out var own))
                    {
                        if (model != null)
                        {
                            var size = Mathf.Clamp(thing.Scale / 3f, 0.35f, 2f);
                            var lod = distance < lodReach[0] * 0.5f * detail * size ? 0 : distance < lodReach[1] * 0.45f * detail * size ? 1 : 2;
                            var one = ((long)name << 3) | (long)lod;

                            if (!batches.TryGetValue(one, out var many))
                            {
                                many = new Batch { Mesh = model.Lods[lod], Materials = model.Materials[lod] };
                                batches[one] = many;
                            }

                            many.Add(Matrix4x4.TRS(new Vector3(thing.At.X, ground - 0.05f, thing.At.Z), Quaternion.Euler(0, thing.Yaw, 0), Vector3.one * own),
                                thing.Kind == Strewn.Boulder && distance < lodReach[1] && Quality.Level >= 1 ? Own : None);
                            drawn++;
                        }

                        continue;
                    }

                    if (thing.Kind == Strewn.Boulder || thing.Kind == Strewn.Shrub || thing.Kind == Strewn.Reeds)
                    {
                        var shape = Shape(thing);
                        var batch = BatchOf(1L << 40 | (long)((int)thing.Kind * 100 + thing.Seed % 6), shape, thing.Kind == Strewn.Boulder ? vertexLit : swaying);
                        batch.Add(Matrix4x4.TRS(new Vector3(thing.At.X, ground - 0.05f, thing.At.Z), Quaternion.Euler(0, thing.Yaw, 0), Vector3.one * thing.Scale),
                            thing.Kind == Strewn.Boulder && distance < lodReach[1] && Quality.Level >= 1 ? Own : None);
                        drawn++;
                    }
                }
            }

            Drawn = drawn;
        }

        /// <summary>
        /// The ground under each thing of a cell, worked out once: the height of the land costs ~13 µs a call (the
        /// big world's plan), and the look round asked it for every tree and stone in reach each second — 30–50 ms
        /// at once in the valley (2026-11-22).
        /// </summary>
        readonly Dictionary<long, float[]> grounds = new Dictionary<long, float[]>();

        float[] GroundsOf(long key, List<Instance> list)
        {
            if (grounds.TryGetValue(key, out var known) && known.Length == list.Count)
            {
                return known;
            }

            known = new float[list.Count];

            for (var i = 0; i < list.Count; i++)
            {
                known[i] = UnderOf(list[i]);
            }

            grounds[key] = known;

            return known;
        }

        /// <summary>A tree into its variant's batch at a level of detail; false if its variant is not ready yet.</summary>
        bool AddTree(in Instance thing, int lod, float ground, float distance)
        {
            if (thing.Species < 0 || thing.Species >= Trees.All.Length)
            {
                return false;
            }

            var index = library.Choose(thing);
            var variant = VariantOf(thing.Species, index);

            if (variant == null)
            {
                return false;
            }

            var (yaw, scale) = library.Place(thing, variant.Height);
            var casts = lod == 0 || (lod == 1 && Quality.Level >= 1) || (lod == 2 && Quality.Level >= 2);
            // A shadow from a plainer shape than the tree's own: nobody counts the leaves in it, and it is drawn again for every ring of the shadow map.
            var plain = !casts || distance < 12 ? lod : distance < 30 ? Mathf.Max(lod, 1) : Mathf.Max(lod, 2);
            var at = Matrix4x4.TRS(new Vector3(thing.At.X, ground - 0.1f, thing.At.Z), Quaternion.Euler(0, yaw, 0), Vector3.one * scale);
            BatchOf(thing.Species * 64 + index, variant, lod).Add(at, !casts || plain != lod ? None : Own);

            if (plain != lod)
            {
                BatchOf(thing.Species * 64 + index, variant, plain).Add(at, Alone);
            }

            return true;
        }

        const byte None = 0, Own = 1, Alone = 2;

        Batch BatchOf(int number, Variant variant, int lod)
        {
            var key = ((long)number << 3) | (long)lod;

            if (!batches.TryGetValue(key, out var batch))
            {
                batch = new Batch { Mesh = variant.Lods[lod], Materials = variant.Materials[lod] };
                batches[key] = batch;
            }

            return batch;
        }

        Batch BatchOf(long key, Mesh mesh, Material material)
        {
            if (!batches.TryGetValue(key, out var batch))
            {
                batch = new Batch { Mesh = mesh, Materials = new[] { material } };
                batches[key] = batch;
            }

            return batch;
        }

        Mesh Shape(in Instance thing)
        {
            // Shapes made in code: a handful of variants each, chosen by the seed.
            var variant = thing.Seed % 6;
            var key = (int)thing.Kind * 100 + variant;

            if (!shapes.TryGetValue(key, out var mesh))
            {
                var seed = (int)thing.Kind * 1000 + variant;
                var data = thing.Kind == Strewn.Boulder ? Shapes.Boulder(seed, 2) : thing.Kind == Strewn.Shrub ? Shapes.Shrub(seed) : Shapes.Reeds(seed);
                mesh = Meshes.From(data, thing.Kind + " " + variant);
                shapes[key] = mesh;
            }

            return mesh;
        }

        static readonly Plane[] sides = new Plane[6];
        static readonly Vector4[] bounds = new Vector4[4];

        /// <summary>
        /// The batches, without what the camera does not see: a whole batch lies all round the hero, so the engine itself
        /// can leave none of it out. Shadows are asked only of what stands near enough to throw one into the picture (each
        /// of them is drawn over again for every ring of the shadow map); of what stands behind the camera, the shadow alone.
        /// </summary>
        void Draw()
        {
            var camera = Game.Rig != null ? Game.Rig.Camera : null;
            var eye = Vector3.zero;
            var cast = 0f;

            if (camera != null)
            {
                // Left, right, bottom, top: nothing of the woods is nearer than the near plane or beyond the far one.
                GeometryUtility.CalculateFrustumPlanes(camera, sides);

                for (var i = 0; i < 4; i++)
                {
                    bounds[i] = new Vector4(sides[i].normal.x, sides[i].normal.y, sides[i].normal.z, sides[i].distance);
                }

                eye = camera.transform.position;
                var urp = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
                cast = urp != null ? urp.shadowDistance : QualitySettings.shadowDistance;
                // Where a shadow goes: down along the light, as far as a tall tree's reaches at a low sun.
                var sun = RenderSettings.sun;
                sweep = sun != null ? sun.transform.forward * 70 : Vector3.zero;
            }

            foreach (var batch in batches.Values)
            {
                var matrices = batch.Matrices;

                if (matrices.Count == 0 || batch.Mesh == null || batch.Materials == null)
                {
                    continue;
                }

                for (var i = 0; i < matrices.Count; i++)
                {
                    var ball = batch.Balls[i];
                    var throws = batch.Throws[i];
                    var seen = throws != Alone && (camera == null || Seen(ball));
                    var casts = throws != None && (camera == null || Casts(ball, eye, cast));

                    if (seen || casts)
                    {
                        var way = !casts ? 0 : seen ? 1 : 2;
                        chunks[way][counts[way]++] = matrices[i];

                        if (counts[way] == chunks[way].Length)
                        {
                            Send(batch, way);
                        }
                    }
                }

                for (var way = 0; way < 3; way++)
                {
                    if (counts[way] > 0)
                    {
                        Send(batch, way);
                    }
                }
            }

            DrawShades(camera != null);
        }

        // Seen and throwing no shadow, seen with its shadow, the shadow alone.
        static readonly ShadowCastingMode[] ways = { ShadowCastingMode.Off, ShadowCastingMode.On, ShadowCastingMode.ShadowsOnly };
        readonly Matrix4x4[][] chunks = { new Matrix4x4[1023], new Matrix4x4[1023], new Matrix4x4[1023] };
        readonly int[] counts = new int[3];

        void Send(Batch batch, int way)
        {
            for (var s = 0; s < batch.Materials.Length && s < batch.Mesh.subMeshCount; s++)
            {
                if (batch.Materials[s] != null)
                {
                    Graphics.DrawMeshInstanced(batch.Mesh, s, batch.Materials[s], chunks[way], counts[way], null, ways[way], true);
                }
            }

            counts[way] = 0;
        }

        static Vector3 sweep;

        /// <summary>Whether its shadow can be in the picture: near enough, and somewhere on its way along the light it is before the camera.</summary>
        static bool Casts(in Vector4 ball, in Vector3 eye, float cast)
        {
            var near = cast + ball.w * 2;

            if (cast <= 0 || (ball.x - eye.x) * (ball.x - eye.x) + (ball.y - eye.y) * (ball.y - eye.y) + (ball.z - eye.z) * (ball.z - eye.z) > near * near)
            {
                return false;
            }

            for (var i = 0; i < 4; i++)
            {
                var along = bounds[i].x * sweep.x + bounds[i].y * sweep.y + bounds[i].z * sweep.z;

                if (bounds[i].x * ball.x + bounds[i].y * ball.y + bounds[i].z * ball.z + bounds[i].w + Mathf.Max(0, along) < -ball.w)
                {
                    return false;
                }
            }

            return true;
        }

        static bool Seen(in Vector4 ball)
        {
            for (var i = 0; i < 4; i++)
            {
                if (bounds[i].x * ball.x + bounds[i].y * ball.y + bounds[i].z * ball.z + bounds[i].w < -ball.w)
                {
                    return false;
                }
            }

            return true;
        }

        // ------------------------------------------------------------------ The solids near the hero

        GameObject Solid(in Instance thing, ref bool complete)
        {
            if (Left(Gone, thing))
            {
                return null;
            }

            var at = new Vector3(thing.At.X, UnderOf(thing), thing.At.Z);

            if (thing.Kind == Strewn.Boulder)
            {
                var modelled = Modelled(thing, out var made, out var number, out var own);

                if (modelled && made == null)
                {
                    complete = false;

                    return null;
                }

                var mesh = modelled ? made.Solid != null ? made.Solid : made.Lods[2] : Shape(thing);
                var name = modelled ? "boulder m" + number : "boulder " + thing.Seed % 6;
                var rock = rocks.TryGetValue(name, out var stack) && stack.Count > 0 ? stack.Pop() : null;

                if (rock == null)
                {
                    rock = new GameObject(name);
                    rock.transform.SetParent(transform, false);
                    rock.AddComponent<MeshCollider>().sharedMesh = mesh;
                }

                var foot = at - new Vector3(0, 0.05f, 0);
                var turn = Quaternion.Euler(0, thing.Yaw, 0);
                Lie(thing, at.y, ref foot, ref turn);
                rock.transform.SetPositionAndRotation(foot, turn);
                rock.transform.localScale = Vector3.one * (modelled ? own : thing.Scale);
                rock.SetActive(true);

                return rock;
            }

            if (thing.Kind != Strewn.Tree || thing.Species < 0)
            {
                return null;
            }

            var index = library.Choose(thing);
            var variant = VariantOf(thing.Species, index);

            if (variant == null)
            {
                complete = false;

                return null;
            }

            // Thin stems (bamboo, saplings) are walked through.
            var (yaw, scale) = library.Place(thing, variant.Height);

            if (variant.TrunkRadius * scale < 0.07f || variant.Solid == null)
            {
                return null;
            }

            var key = thing.Species * 64 + index;
            var tree = solids.TryGetValue(key, out var pool) && pool.Count > 0 ? pool.Pop() : null;

            if (tree == null)
            {
                tree = new GameObject("Tree " + key);
                tree.transform.SetParent(transform, false);
                tree.AddComponent<MeshCollider>().sharedMesh = variant.Solid;
                var solid = tree.AddComponent<TreeSolid>();
                solid.Species = Trees.All[thing.Species];
            }

            tree.GetComponent<TreeSolid>().Height = variant.Height * scale;
            tree.GetComponent<TreeSolid>().Limbs = variant.Model?.Climb;
            tree.transform.SetPositionAndRotation(at - new Vector3(0, 0.1f, 0), Turned(thing, yaw));
            tree.transform.localScale = Vector3.one * scale;
            tree.SetActive(true);

            return tree;
        }

        void Release(GameObject made)
        {
            if (made == null)
            {
                return;
            }

            made.SetActive(false);

            if (made.name.StartsWith("Tree "))
            {
                var key = int.Parse(made.name.Substring(5));

                if (!solids.TryGetValue(key, out var pool))
                {
                    solids[key] = pool = new Stack<GameObject>();
                }

                pool.Push(made);

                return;
            }

            if (!rocks.TryGetValue(made.name, out var stack))
            {
                stack = new Stack<GameObject>();
                rocks[made.name] = stack;
            }

            stack.Push(made);
        }
    }
}
