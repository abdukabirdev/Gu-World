using System.Collections.Generic;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The woods on the bare mountain (<see cref="Massif"/>), where a hectare holds a hundred and sixty things and not a
    /// score: only the squares of 128 m round the walker are drawn thing by thing, the rest are <see cref="FarWoods"/>.
    /// What a thing wears, where it stands and how far it is seen is worked out once and kept.
    /// </summary>
    public partial class Forest
    {
        /// <summary>A square of the far woods, in cells of the plan and in metres.</summary>
        public const int TileCells = 2;
        public const float TileSide = Scatter.CellSize * TileCells;

        /// <summary>Squares whose middle is nearer than this are drawn thing by thing.</summary>
        static float Close => Quality.Level >= 2 ? 330 : Quality.Level == 1 ? 225 : 165;

        struct Stood
        {
            public Matrix4x4 At;
            public Vector3 Foot;
            public Variant Wears;
            /// <summary>Its variant's own number; what it is; how much farther than others its detail holds, and where it is no longer drawn.</summary>
            public int Number;
            public Strewn Kind;
            public float Size, End;
            /// <summary>How the ground rises under it, eastward and northward, metres a metre.</summary>
            public Vector2 Rise;
            public long Name;
            public bool Lost;
        }

        readonly Dictionary<long, Stood[]> stood = new Dictionary<long, Stood[]>();
        /// <summary>The squares that are drawn here now, all of them.</summary>
        readonly HashSet<long> whole = new HashSet<long>();
        readonly List<long> wantNear1 = new List<long>();
        int unready, unplaced;

        /// <summary>Whether a square of the far woods is drawn here, thing by thing.</summary>
        public static bool Holds(int x, int z) => instance != null && instance.whole.Contains(Key(x, z));

        /// <summary>What is still missing round the walker: things without their model yet, cells without their solids.</summary>
        public static int Missing => instance == null ? 1 : instance.unready + instance.unplaced;

        void UpdateMountain(Vector3 focus)
        {
            wait -= Time.unscaledDeltaTime;
            Upload();

            // Two of the wood's cells a frame get their solids: no step is held up by a whole wood of them.
            Settle(focus, 2);

            since += Time.unscaledDeltaTime;

            if (wait > 0 && (focus - lastFocus).sqrMagnitude < 5 * 5 && (turned == Gaze.Turn || since < 0.12f))
            {
                return;
            }

            turned = Gaze.Turn;
            since = 0;
            wait = unready > 0 ? 0.25f : 1;
            lastFocus = focus;
            Look(focus);
            Forget(focus);
        }

        int turned = -1;
        float since, forgets;
        /// <summary>When each cell was last drawn.</summary>
        readonly Dictionary<long, float> drawnAt = new Dictionary<long, float>();

        /// <summary>How many trees are drawn one by one, and in how many squares.</summary>
        public static int TreesDrawn { get; private set; }
        public static int Squares => instance == null ? 0 : instance.whole.Count;

        /// <summary>Cells left far behind (or, when only what is before the eyes is loaded, out of sight for a while) are forgotten: one day's walk would else keep the whole mountain.</summary>
        void Forget(Vector3 focus)
        {
            if (Time.unscaledTime < forgets)
            {
                return;
            }

            forgets = Time.unscaledTime + 3;
            wantNear1.Clear();

            foreach (var key in stood.Keys)
            {
                var away = Away((int)(key >> 32), (int)(uint)key, focus);
                var idle = Time.unscaledTime - (drawnAt.TryGetValue(key, out var when) ? when : 0);

                if (away > Close + 250 || (Gaze.Only && idle > Gaze.Keep * 2 && away > near + Scatter.CellSize * 2))
                {
                    wantNear1.Add(key);
                }
            }

            foreach (var key in wantNear1)
            {
                stood.Remove(key);
                sources.Remove(key);
                grounds.Remove(key);
                drawnAt.Remove(key);
                asked.Remove(key);

                lock (cells)
                {
                    cells.Remove(key);
                }
            }
        }

        void Look(Vector3 focus)
        {
            foreach (var batch in batches.Values)
            {
                batch.Clear();
            }

            whole.Clear();
            unready = 0;
            int drawn = 0, trees = 0;
            var now = Time.unscaledTime;
            var reach = Mathf.CeilToInt(Close / TileSide) + 1;
            int cx = Mathf.FloorToInt(focus.x / TileSide), cz = Mathf.FloorToInt(focus.z / TileSide);
            var detail = Mathf.Lerp(0.6f, 1f, Governor.Detail);
            var urp = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            var shadowed = urp != null ? urp.shadowDistance : QualitySettings.shadowDistance;
            var cast = shadowed + 45;
            LightShades(shadowed);

            for (var dz = -reach; dz <= reach; dz++)
            {
                for (var dx = -reach; dx <= reach; dx++)
                {
                    int tx = cx + dx, tz = cz + dz;
                    float mx = (tx + 0.5f) * TileSide - focus.x, mz = (tz + 0.5f) * TileSide - focus.z;

                    // Behind one's back only what has to stand in the way, or throws its shadow before one.
                    if (mx * mx + mz * mz > Close * Close || !Gaze.Sees(tx * TileSide, tz * TileSide, TileSide, 45))
                    {
                        continue;
                    }

                    var missing = 0;

                    for (var c = 0; c < TileCells * TileCells; c++)
                    {
                        drawnAt[Key(tx * TileCells + c % TileCells, tz * TileCells + c / TileCells)] = now;
                        var things = StoodAt(tx * TileCells + c % TileCells, tz * TileCells + c / TileCells);

                        if (things == null)
                        {
                            missing++;
                            continue;
                        }

                        for (var i = 0; i < things.Length; i++)
                        {
                            ref var thing = ref things[i];

                            if (thing.Lost)
                            {
                                continue;
                            }

                            if (thing.Wears == null && !Worn(ref thing))
                            {
                                missing += thing.Lost ? 0 : 1;
                                continue;
                            }

                            float x = thing.Foot.x - focus.x, y = thing.Foot.y - focus.y, z = thing.Foot.z - focus.z;
                            var d = Mathf.Sqrt(x * x + y * y + z * z);

                            if (d > thing.End * detail || (Hidden.Count > 0 && Hidden.Contains(thing.Name)))
                            {
                                continue;
                            }

                            drawn++;
                            var far = d / (detail * thing.Size);

                            if (thing.Kind != Strewn.Tree)
                            {
                                var stone = far < lodReach[0] * 0.55f ? 0 : far < lodReach[1] * 0.5f ? 1 : 2;
                                BatchOf(thing.Number, thing.Wears, stone).Add(thing.At, thing.Kind == Strewn.Boulder && d < cast && thing.Size > 0.3f && Quality.Level >= 1 ? Own : None);
                                continue;
                            }

                            trees++;

                            if (d > shadowed * 0.6f)
                            {
                                Shade(thing);
                            }

                            var lod = far < lodReach[0] ? 0 : far < lodReach[1] ? 1 : far < lodReach[2] ? 2 : 3;
                            var casts = d < cast && lod < 3;
                            // Its shadow is thrown by a plainer shape: nobody counts the leaves in it, and it is drawn over for every ring of the shadow map.
                            var plain = !casts ? lod : Mathf.Max(lod, d < 9 ? 1 : d < 34 ? 2 : 3);
                            BatchOf(thing.Number, thing.Wears, lod).Add(thing.At, !casts || plain != lod ? None : Own);

                            if (plain != lod)
                            {
                                BatchOf(thing.Number, thing.Wears, plain).Add(thing.At, Alone);
                            }
                        }
                    }

                    unready += missing;

                    if (missing == 0)
                    {
                        whole.Add(Key(tx, tz));
                    }
                }
            }

            Drawn = drawn;
            TreesDrawn = trees;
        }

        /// <summary>A cell's things as they stand, or null while the worker has not come to it.</summary>
        Stood[] StoodAt(int x, int z)
        {
            var key = Key(x, z);

            if (stood.TryGetValue(key, out var known))
            {
                return known;
            }

            List<Instance> list;

            lock (cells)
            {
                cells.TryGetValue(key, out list);
            }

            if (list == null)
            {
                if (asked.Add(key))
                {
                    lock (toWork)
                    {
                        toWork.Enqueue((x, z));
                        System.Threading.Monitor.Pulse(toWork);
                    }
                }

                return null;
            }

            var ground = GroundsOf(key, list);
            known = new Stood[list.Count];

            for (var i = 0; i < known.Length; i++)
            {
                var thing = list[i];
                known[i] = new Stood
                {
                    Kind = thing.Kind, Name = Core.Living.LivingWorld.KeyOf(thing.At.X, thing.At.Z),
                    Foot = new Vector3(thing.At.X, ground[i] - (thing.Kind == Strewn.Tree ? 0.1f : 0.05f), thing.At.Z),
                    Size = thing.Kind == Strewn.Tree ? Mathf.Clamp(thing.Height / 15f, 0.55f, 1.9f) : Mathf.Clamp(thing.Scale / 3f, 0.16f, 3f),
                    // A stone is seen as far as it is big; a sapling as far as the woods are drawn one by one.
                    End = thing.Kind == Strewn.Tree ? thing.Height < 3 ? 95 : 900 : thing.Kind == Strewn.Shrub ? 85 : 26 + 62 * thing.Scale,
                    Number = i,
                };
            }

            stood[key] = known;
            sources[key] = list;

            for (var i = 0; i < known.Length; i++)
            {
                known[i].Number = -1 - i;
            }

            return known;
        }

        readonly Dictionary<long, List<Instance>> sources = new Dictionary<long, List<Instance>>();

        /// <summary>Finds what a thing wears once its model is read; until then false.</summary>
        bool Worn(ref Stood thing)
        {
            var cell = Key(Mathf.FloorToInt(thing.Foot.x / Scatter.CellSize), Mathf.FloorToInt(thing.Foot.z / Scatter.CellSize));

            if (!sources.TryGetValue(cell, out var list))
            {
                thing.Lost = true;

                return false;
            }

            var own = list[-1 - thing.Number];

            if (own.Kind == Strewn.Tree)
            {
                var index = library.Choose(own);
                var variant = VariantOf(own.Species, index);

                if (variant == null)
                {
                    return false;
                }

                var (yaw, scale) = library.Place(own, variant.Height);
                thing.At = Matrix4x4.TRS(thing.Foot, Turned(own, yaw), Vector3.one * scale);
                thing.Number = own.Species * 64 + index;
                thing.Wears = variant;
                float x = thing.Foot.x, z = thing.Foot.z;
                thing.Rise = new Vector2(Ground.HeightAt(x + 2, z) - Ground.HeightAt(x - 2, z), Ground.HeightAt(x, z + 2) - Ground.HeightAt(x, z - 2)) / 4;

                return true;
            }

            if (!Modelled(own, out var model, out var name, out var size))
            {
                // Its file is missing: nothing is drawn rather than a stand-in.
                thing.Lost = true;

                return false;
            }

            if (model == null)
            {
                return false;
            }

            var foot = thing.Foot;
            var turn = Turned(own, own.Yaw);

            if (own.Kind == Strewn.Boulder)
            {
                Lie(own, thing.Foot.y + 0.05f, ref foot, ref turn);
            }

            thing.At = Matrix4x4.TRS(foot, turn, Vector3.one * size);
            thing.Number = name;
            thing.Wears = model;

            return true;
        }

        // ------------------------------------------------------------------ The shade of the trees beyond the shadow map

        readonly List<Matrix4x4> shades = new List<Matrix4x4>();
        static readonly int ShadeReachId = Shader.PropertyToID("_GuShadeReach"), DeepId = Shader.PropertyToID("_Deep");
        Material shade;
        Mesh patch;
        /// <summary>The way the light goes over the ground, how much it falls a metre of that way, how dark the shade is.</summary>
        Vector2 lit;
        float falls, deep;

        /// <summary>Before the trees are gone through: where the light comes from now and how strong it is.</summary>
        void LightShades(float shadowed)
        {
            shades.Clear();
            var lamp = RenderSettings.sun;

            if (shade == null)
            {
                var shader = Resources.Load<Shader>("Shaders/Shade");

                if (shader == null || lamp == null)
                {
                    deep = 0;

                    return;
                }

                shade = new Material(shader) { name = "The shade of trees", enableInstancing = true };
                patch = new Mesh { name = "A patch of shade", vertices = new[] { new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1) }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
                patch.bounds = new Bounds(Vector3.zero, Vector3.one * 2);
            }

            var way = lamp != null ? lamp.transform.forward : Vector3.down;
            var flat = new Vector2(way.x, way.z);
            lit = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector2.up;
            falls = -way.y / Mathf.Max(0.05f, flat.magnitude);
            deep = lamp != null ? Mathf.Lerp(0.28f, 0.72f, Mathf.InverseLerp(0.3f, 2.4f, lamp.intensity)) : 0;
            shade.SetFloat(DeepId, deep);
            Shader.SetGlobalVector(ShadeReachId, new Vector4(shadowed * 0.72f, shadowed * 0.98f, Close * 0.92f, Close + TileSide * 0.7f));
        }

        /// <summary>A tree's shade: from its foot to where its crown's shadow meets the slope, as wide as the crown.</summary>
        void Shade(in Stood thing)
        {
            var model = thing.Wears.Model;

            if (deep <= 0 || model == null)
            {
                return;
            }

            var scale = thing.At.m11;
            float tall = model.Height * scale, crown = Mathf.Max(0.5f, model.CrownRadius * scale * 0.9f);

            if (tall < 2.5f)
            {
                return;
            }

            var rises = lit.x * thing.Rise.x + lit.y * thing.Rise.y;
            var reach = Mathf.Min(tall * 0.6f / Mathf.Max(0.12f, falls + rises), tall * 1.8f);
            var along = new Vector3(lit.x, rises, lit.y);
            var up = new Vector3(-thing.Rise.x, 1, -thing.Rise.y).normalized;
            var middle = thing.Foot + along * (reach * 0.5f) + up * 0.25f;
            shades.Add(Matrix4x4.TRS(middle, Quaternion.LookRotation(along.normalized, up), new Vector3(crown, 1, reach * 0.5f + crown)));
        }

        void DrawShades(bool culled)
        {
            if (shades.Count == 0 || shade == null)
            {
                return;
            }

            for (var i = 0; i < shades.Count; i++)
            {
                var at = shades[i];
                var ball = new Vector4(at.m03, at.m13, at.m23, Mathf.Sqrt(at.m02 * at.m02 + at.m12 * at.m12 + at.m22 * at.m22) * 1.2f);

                if (culled && !Seen(ball))
                {
                    continue;
                }

                chunks[0][counts[0]++] = at;

                if (counts[0] == chunks[0].Length)
                {
                    Graphics.DrawMeshInstanced(patch, 0, shade, chunks[0], counts[0], null, ShadowCastingMode.Off, false);
                    counts[0] = 0;
                }
            }

            if (counts[0] > 0)
            {
                Graphics.DrawMeshInstanced(patch, 0, shade, chunks[0], counts[0], null, ShadowCastingMode.Off, false);
                counts[0] = 0;
            }
        }

        // ------------------------------------------------------------------ How things sit on a slope

        /// <summary>How a thing is turned: by its yaw, or exactly as it was set by hand.</summary>
        static Quaternion Turned(in Instance thing, float yaw) => thing.Set == null ? Quaternion.Euler(0, yaw, 0) : new Quaternion(thing.Set.Qx, thing.Set.Qy, thing.Set.Qz, thing.Set.Qw);

        /// <summary>
        /// The ground a thing stands on. On the bare mountain a trunk is as wide as the slope is steep under it: it is set
        /// so deep that its foot does not hang in the air on the lower side.
        /// </summary>
        static float UnderOf(in Instance thing)
        {
            if (thing.Set != null)
            {
                // As it was set: a tree and a stone are put this much lower than the ground they are told.
                return thing.Set.Y + (thing.Kind == Strewn.Tree ? 0.1f : 0.05f);
            }

            var here = Ground.HeightAt(thing.At.X, thing.At.Z);

            if (!Massif.On || thing.Kind == Strewn.Boulder)
            {
                return here;
            }

            var tree = thing.Kind == Strewn.Tree;
            // The roots spread some three times wider than the trunk is thick.
            var across = tree ? 0.08f + thing.Height * (thing.Height > 20 ? 0.085f : 0.062f) * (1 + Mathf.Min(0.8f, thing.Lean * 0.02f)) : thing.Scale * 0.28f;
            var step = Mathf.Max(0.5f, across);
            var east = Ground.HeightAt(thing.At.X + step, thing.At.Z) - here;
            var north = Ground.HeightAt(thing.At.X, thing.At.Z + step) - here;
            var steep = Mathf.Min(1.2f, Mathf.Sqrt(east * east + north * north) / step);

            return here - Mathf.Min(1.5f, steep * across);
        }

        /// <summary>
        /// How a stone lies on the mountain: the flatter it is, the more it leans with the ground (a pillar stands upright),
        /// and it is sunk until no side of it hangs in the air. Elsewhere it is left as it is.
        /// </summary>
        void Lie(in Instance thing, float ground, ref Vector3 at, ref Quaternion turn)
        {
            if (thing.Set != null)
            {
                turn = Turned(thing, 0);

                return;
            }

            if (!Massif.On || !Modelled(thing, out _, out var key, out var size))
            {
                return;
            }

            var model = ModelOf(key);
            float x = thing.At.X, z = thing.At.Z, wide = model.Width * size, high = model.Height * size;

            if (model.Name.StartsWith("Marsh_"))
            {
                // They stand in the black water, and its face is where they begin.
                at = new Vector3(x, Massif.MarshLevel, z);

                return;
            }

            // Of a stone the very rim must lie in the slope (on a steep one it stood there as if put down); of a crag its foot.
            var r = Mathf.Clamp(wide * Mathf.Lerp(0.5f, 0.36f, Mathf.InverseLerp(3, 8, wide)), 0.12f, 7);
            float e = Ground.HeightAt(x + r, z), w = Ground.HeightAt(x - r, z), n = Ground.HeightAt(x, z + r), s = Ground.HeightAt(x, z - r);
            var rise = new Vector2((e - w) / (2 * r), (n - s) / (2 * r));
            var lean = Vector2.ClampMagnitude(rise * Mathf.Clamp01(1.3f - high / Mathf.Max(0.01f, wide)), 1);
            turn = Quaternion.FromToRotation(Vector3.up, new Vector3(-lean.x, 1, -lean.y).normalized) * turn;
            var hang = Mathf.Max(Mathf.Max(ground + lean.x * r - e, ground - lean.x * r - w), Mathf.Max(ground + lean.y * r - n, ground - lean.y * r - s));
            var into = Mathf.Min(0.4f, 0.02f + high * 0.08f) + Mathf.Max(0, hang) * Mathf.Lerp(1, 0.9f, Mathf.InverseLerp(3, 8, wide));
            at = new Vector3(x, ground - Mathf.Min(into, high * 0.6f + 0.03f), z);
        }

        // ------------------------------------------------------------------ Solids

        void Settle(Vector3 focus, int many)
        {
            var reach = Mathf.CeilToInt(near / Scatter.CellSize) + 1;
            int cx = Mathf.FloorToInt(focus.x / Scatter.CellSize), cz = Mathf.FloorToInt(focus.z / Scatter.CellSize);
            unplaced = 0;

            // What was left behind goes back to the pools.
            if (placed.Count > 0 && (Time.frameCount & 15) == 0)
            {
                wantNear1.Clear();

                foreach (var key in placed.Keys)
                {
                    int x = (int)(key >> 32), z = (int)(uint)key;

                    if (Away(x, z, focus) > near + Scatter.CellSize)
                    {
                        wantNear1.Add(key);
                    }
                }

                foreach (var key in wantNear1)
                {
                    foreach (var one in placed[key])
                    {
                        Release(one);
                    }

                    placed.Remove(key);
                }
            }

            for (var ring = 0; ring <= reach; ring++)
            {
                for (var dz = -ring; dz <= ring; dz++)
                {
                    for (var dx = -ring; dx <= ring; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring)
                        {
                            continue;
                        }

                        var key = Key(cx + dx, cz + dz);

                        if (Away(cx + dx, cz + dz, focus) > near || placed.ContainsKey(key))
                        {
                            continue;
                        }

                        unplaced++;
                        List<Instance> list;

                        lock (cells)
                        {
                            cells.TryGetValue(key, out list);
                        }

                        // Nothing else asks for a cell behind one's back.
                        if (list == null && asked.Add(key))
                        {
                            lock (toWork)
                            {
                                toWork.Enqueue((cx + dx, cz + dz));
                                System.Threading.Monitor.Pulse(toWork);
                            }
                        }

                        if (list == null || many <= 0)
                        {
                            continue;
                        }

                        many--;
                        var made = new List<GameObject>();
                        var complete = true;

                        foreach (var thing in list)
                        {
                            // Small stones are stepped over.
                            if (thing.Kind == Strewn.Boulder && thing.Scale < 0.65f)
                            {
                                continue;
                            }

                            var one = Solid(thing, ref complete);

                            if (one != null)
                            {
                                made.Add(one);
                            }
                        }

                        if (complete)
                        {
                            placed[key] = made;
                            unplaced--;
                        }
                        else
                        {
                            foreach (var one in made)
                            {
                                Release(one);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>How far a cell's nearest edge is.</summary>
        static float Away(int x, int z, Vector3 from)
        {
            var dx = Mathf.Max(x * Scatter.CellSize - from.x, 0, from.x - (x + 1) * Scatter.CellSize);
            var dz = Mathf.Max(z * Scatter.CellSize - from.z, 0, from.z - (z + 1) * Scatter.CellSize);

            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
