using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The grass, flowers, ferns, fallen leaves and reeds round the hero, planted by Core (<see cref="Grass"/>)
    /// in cells of 24 m on worker threads as the hero walks, and drawn in instanced batches (no objects at all):
    /// only the cells the camera sees, each tuft by its distance — whole close by, a few blades farther out,
    /// thinner and thinner to where the grass ends (there it sinks into the ground). It sways in the wind of the
    /// hour and lies down under the hero's feet (Shaders/Grass). How far and how thick by the quality.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class GrassField : MonoBehaviour
    {
        const float CellSize = 24;
        const int Levels = 3;
        /// <summary>The share of the tufts that is already gone at the reach's end.</summary>
        const float Thins = 0.6f;

        /// <summary>One model of the ground's growth: its levels of detail and its material.</summary>
        sealed class Look
        {
            public readonly Mesh[] Lods = new Mesh[Levels];
            public Material Material;
        }

        sealed class Cell
        {
            /// <summary>The tufts by their look, in an order of chance (so that the first half of them is an even half).</summary>
            public Matrix4x4[][] All;
            public int[] Count;
            /// <summary>Those that are seen from <see cref="From"/>: the near ones, then the middle, then the far; how many of each.</summary>
            public Matrix4x4[][] Sorted;
            public int[] Shares;
            public Vector3 From;
            public bool Ready, Stale;
            public Bounds Bounds;
            /// <summary>When it was last before the eyes (<see cref="Gaze"/>).</summary>
            public float Seen;
        }

        WorldPlan plan;
        float radius;
        float baseRadius;
        float detailUsed = 1;
        float density;
        /// <summary>Where the whole model gives way to a few blades, and those to the farthest shape.</summary>
        float near, middle;
        Look[] looks;
        /// <summary>The first look of each kind; the kind of each look.</summary>
        int[] first, kinds;
        readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
        readonly ConcurrentQueue<(long key, int generation, List<Tuft> tufts)> planted = new ConcurrentQueue<(long, int, List<Tuft>)>();
        Vector2Int lastCell = new Vector2Int(int.MinValue, int.MinValue);
        Matrix4x4[][] chunks;
        int[] filled;
        byte[] level = new byte[2048];
        static readonly Plane[] sides = new Plane[6];
        static readonly int FeetId = Shader.PropertyToID("_GuFeet"), EndId = Shader.PropertyToID("_GuGrassEnd"), WindId = Shader.PropertyToID("_GuWind");

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        static readonly List<GrassField> fields = new List<GrassField>();

        void OnEnable() => fields.Add(this);
        void OnDisable() => fields.Remove(this);

        public static GrassField Make(Transform parent, WorldPlan plan)
        {
            var root = new GameObject("Grass");
            root.transform.SetParent(parent, false);
            var field = root.AddComponent<GrassField>();
            field.plan = plan;
            field.Tune();
            field.Models();

            return field;
        }

        // ------------------------------------------------------------------ Models

        static readonly Dictionary<string, Look> made = new Dictionary<string, Look>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

        /// <summary>The looks of every kind, one after another; they are read once and kept.</summary>
        void Models()
        {
            var all = new List<Look>();
            var ofKind = new List<int>();
            first = new int[Grass.Kinds];

            for (var kind = 0; kind < Grass.Kinds; kind++)
            {
                first[kind] = all.Count;

                foreach (var name in Grass.Models[kind])
                {
                    if (!made.TryGetValue(name, out var look) || look.Lods[0] == null)
                    {
                        made[name] = look = Read(name, kind);
                    }

                    all.Add(look);
                    ofKind.Add(kind);
                }
            }

            looks = all.ToArray();
            kinds = ofKind.ToArray();
            chunks = new Matrix4x4[looks.Length * Levels][];
            filled = new int[looks.Length * Levels];
        }

        static Look Read(string name, int kind)
        {
            var look = new Look();
            var file = Resources.Load<TextAsset>("Flora/" + name);

            if (file != null)
            {
                try
                {
                    var model = Authored.Read(file.bytes, null);
                    Resources.UnloadAsset(file);

                    for (var i = 0; i < Levels; i++)
                    {
                        look.Lods[i] = Meshes.From(model.Lods[i].Parts[0].Mesh, name + " LOD" + i);
                    }

                    look.Material = MaterialOf(model.Lods[0].Parts[0].Material, GrowsOf(name), name == "Leaves_Maple");

                    return look;
                }
                catch (System.Exception error)
                {
                    Debug.LogError($"GU World: the plant {name} is not read: {error.Message}");
                }
            }

            // Its shape made in code stands in for a missing model.
            var plain = Meshes.From(Grass.Mesh(kind), "Grass " + kind);

            for (var i = 0; i < Levels; i++)
            {
                look.Lods[i] = plain;
            }

            look.Material = Actors.Models.VertexLit(Color.white, 0.12f);

            return look;
        }

        /// <summary>The herbs the hero gathers that have a model made by hand, and how much larger than in the field they stand (to be seen and picked).</summary>
        static readonly Dictionary<string, (string[] models, float scale)> herbs = new Dictionary<string, (string[], float)>
        {
            { "moon_orchid", (new[] { "Moon_Orchid", "Moon_Orchid_Pair", "Moon_Orchid_Young" }, 1.2f) },
            { "red_cap", (new[] { "Mushroom_Red" }, 2.4f) },
            { "sun_bloom", (new[] { "Flower_Gold" }, 1.3f) },
            { "marsh_reed", (new[] { "Cattail", "Reed_Short" }, 0.8f) },
        };

        /// <summary>A herb as it grows; false when it has no model (then its shape is made in code).</summary>
        /// <param name="top">How high it stands (metres).</param>
        public static bool Herb(string item, string id, Transform parent, out float top)
        {
            top = 0;

            if (!herbs.TryGetValue(item, out var herb))
            {
                return false;
            }

            var name = herb.models[(Noise.Hash(id.Length, id[id.Length - 1], 5) & int.MaxValue) % herb.models.Length];

            if (!made.TryGetValue(name, out var look) || look.Lods[0] == null)
            {
                if (Resources.Load<TextAsset>("Flora/" + name) == null)
                {
                    return false;
                }

                made[name] = look = Read(name, Grass.Tufts);
            }

            // Seen from afar as well: it does not sink where the grass ends.
            var key = "herb " + look.Material.name;

            if (!materials.TryGetValue(key, out var material) || material == null)
            {
                materials[key] = material = new Material(look.Material) { name = key };
                material.SetFloat("_Sinks", 0);
            }

            Actors.Models.Part("Herb", parent, look.Lods[0], material, Vector3.zero, Vector3.one * herb.scale);
            top = look.Lods[0].bounds.max.y * herb.scale;

            return true;
        }

        /// <summary>How it goes through the year (Grass.shader, _Grows).</summary>
        static int GrowsOf(string name)
            => name.StartsWith("Flower_") ? 1 : name.StartsWith("Fern_") ? 2 : name.StartsWith("Reed_") || name == "Cattail" ? 3 : name == "Leaves_Maple" || name == "Leaves_Willow" ? 4 : name == "Leaves_Brown" ? 5
                : name == "Needles" || name == "Twigs" || name.StartsWith("Moon_") ? 6 : name.StartsWith("Mushroom_") ? 7 : 0;

        /// <summary>Blades by their own colour; ferns and fallen leaves by a sheet of leaves.</summary>
        static Material MaterialOf(string part, int grows, bool bright = false)
        {
            var sheet = part.StartsWith("leaf:") ? part.Substring(5) : "";
            var key = sheet + " " + grows + (bright ? " bright" : "");

            if (materials.TryGetValue(key, out var material) && material != null)
            {
                return material;
            }

            var shader = Resources.Load<Shader>("Shaders/Grass");

            if (shader == null)
            {
                return Actors.Models.VertexLit(Color.white, 0.12f);
            }

            material = new Material(shader) { name = "Grass " + key, enableInstancing = true };
            material.SetFloat("_Grows", grows);

            if (sheet != "")
            {
                var texture = Resources.Load<Texture2D>("Trees/" + sheet);

                if (texture != null)
                {
                    texture.wrapMode = TextureWrapMode.Clamp;
                }

                material.SetTexture("_BaseMap", texture);
                material.EnableKeyword("_ALPHATEST_ON");

                if (sheet == "qm_leaf_litter")
                {
                    // Leaves that lie are dull and brown beside the ground they lie on; the maples' keep their red.
                    material.SetColor("_BaseColor", bright ? new Color(0.86f, 0.72f, 0.60f, 1) : new Color(0.56f, 0.50f, 0.46f, 1));
                }
            }

            materials[key] = material;

            return material;
        }

        // ------------------------------------------------------------------ How far, how thick

        /// <summary>How far and how thick: the tier's own, times the settings' share (thicker and a little farther, or thinner and nearer).</summary>
        void Tune()
        {
            var share = Quality.Grass;
            baseRadius = (Quality.Level >= 2 ? 70 : Quality.Level == 1 ? 46 : 28) * Mathf.Lerp(0.8f, 1.2f, (share - 0.3f) / 1.3f);
            radius = baseRadius * Mathf.Lerp(0.55f, 1, (detailUsed - 0.4f) / 0.6f);
            density = (Quality.Level >= 2 ? 4f : Quality.Level == 1 ? 2.6f : 1.5f) * share * (Massif.On ? 1.35f : 1);
            near = Quality.Level >= 2 ? 15 : Quality.Level == 1 ? 10 : 6;
            middle = Quality.Level >= 2 ? 34 : Quality.Level == 1 ? 24 : 14;
        }

        /// <summary>The settings changed the grass: every field planted again round the hero at the new thickness and reach (ROADMAP 2.7.3: no reload).</summary>
        public static void Retune()
        {
            foreach (var field in fields)
            {
                var radius = field.radius;
                var density = field.density;
                field.Tune();

                if (Mathf.Abs(radius - field.radius) > 0.01f || Mathf.Abs(density - field.density) > 0.001f)
                {
                    // What the workers are still planting at the old thickness is dropped as it comes (its cell is gone).
                    field.cells.Clear();
                    field.generation++;
                    field.lastCell = new Vector2Int(int.MinValue, int.MinValue);
                }
            }
        }

        int generation;

        /// <summary>How much of a tuft is left where it stands: a patch of fallen leaves needs all its ground.</summary>
        static float LeftOf(int kind, float x, float z, out float down)
        {
            var left = LivingField.Growth01(x, z, out down);

            if (kind == Grass.Litter && left > 0)
            {
                for (var i = 0; i < 4 && left > 0; i++)
                {
                    left = Mathf.Min(left, LivingField.Growth01(x + (i < 2 ? i * 1.4f - 0.7f : 0), z + (i < 2 ? 0 : i * 1.4f - 3.5f), out _));
                }

                return left < 1 ? 0 : 1;
            }

            return left;
        }

        /// <summary>Something mowed, burnt or buried the grass round a point (the living world): what stands there is taken down now.</summary>
        public static void Touched(Vector3 at, float radius)
        {
            foreach (var field in fields)
            {
                var reach = radius + 0.8f;
                var x0 = Mathf.FloorToInt((at.x - reach) / CellSize);
                var x1 = Mathf.FloorToInt((at.x + reach) / CellSize);
                var z0 = Mathf.FloorToInt((at.z - reach) / CellSize);
                var z1 = Mathf.FloorToInt((at.z + reach) / CellSize);

                for (var z = z0; z <= z1; z++)
                {
                    for (var x = x0; x <= x1; x++)
                    {
                        if (field.cells.TryGetValue(Key(x, z), out var cell) && cell.Ready)
                        {
                            field.Cut(cell, at, radius);
                        }
                    }
                }
            }
        }

        void Cut(Cell cell, Vector3 at, float radius)
        {
            cell.Stale = true;

            for (var look = 0; look < looks.Length; look++)
            {
                var all = cell.All[look];
                var reach = radius + (kinds[look] == Grass.Litter ? 0.8f : 0);

                for (var i = cell.Count[look] - 1; i >= 0; i--)
                {
                    ref var m = ref all[i];
                    var dx = m.m03 - at.x;
                    var dz = m.m23 - at.z;

                    if (dx * dx + dz * dz > reach * reach)
                    {
                        continue;
                    }

                    var left = LeftOf(kinds[look], m.m03, m.m23, out _);

                    if (left <= 0)
                    {
                        all[i] = all[--cell.Count[look]];
                    }
                    else if (left < 1)
                    {
                        // Its height by its width: a stubble cut twice is not cut lower.
                        m.m11 = Mathf.Min(m.m11, new Vector3(m.m00, m.m10, m.m20).magnitude * left);
                    }
                }
            }
        }

        /// <summary>A new day: what was mown may have grown, so the field round the hero is planted again.</summary>
        public static void Again()
        {
            foreach (var field in fields)
            {
                field.cells.Clear();
                field.generation++;
                field.lastCell = new Vector2Int(int.MinValue, int.MinValue);
            }
        }

        // ------------------------------------------------------------------ Planting

        void Update()
        {
            if (!Game.Someone)
            {
                return;
            }

            // What the workers have planted becomes matrices here (the engine's types belong to this thread), two cells a frame.
            for (var n = 0; n < 2 && planted.TryDequeue(out var done);)
            {
                if (done.generation != generation || !cells.TryGetValue(done.key, out var cell))
                {
                    continue;
                }

                Fill(cell, done.tufts);
                n++;
            }

            var p = Game.Focus;
            var here = new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));

            // The governor's detail shortens the reach (and the cells beyond it go).
            if (Mathf.Abs(Governor.Detail - detailUsed) > 0.01f)
            {
                detailUsed = Governor.Detail;
                radius = baseRadius * Mathf.Lerp(0.55f, 1, (detailUsed - 0.4f) / 0.6f);
                lastCell = new Vector2Int(int.MinValue, int.MinValue);

                foreach (var cell in cells.Values)
                {
                    cell.Stale = true;
                }
            }

            if (here != lastCell || turned != Gaze.Turn || (Gaze.Only && Time.unscaledTime > looks2))
            {
                lastCell = here;
                turned = Gaze.Turn;
                looks2 = Time.unscaledTime + 1;
                Refresh(p);
            }
        }

        void Fill(Cell cell, List<Tuft> tufts)
        {
            var count = new int[looks.Length];

            foreach (var t in tufts)
            {
                count[first[t.Kind] + t.Look]++;
            }

            cell.All = new Matrix4x4[looks.Length][];
            cell.Sorted = new Matrix4x4[looks.Length][];
            cell.Count = new int[looks.Length];
            cell.Shares = new int[looks.Length * Levels];

            for (var i = 0; i < looks.Length; i++)
            {
                if (count[i] > 0)
                {
                    cell.All[i] = new Matrix4x4[count[i]];
                    cell.Sorted[i] = new Matrix4x4[count[i]];
                }
            }

            var low = float.MaxValue;
            var high = float.MinValue;
            var ground = Streamer.Instance;

            foreach (var t in tufts)
            {
                var left = LeftOf(t.Kind, t.X, t.Z, out var down);

                if (left <= 0)
                {
                    continue;
                }

                // On the ground as it is drawn: its steps are two metres wide, the land's own height is finer.
                var y = ground != null ? ground.Base(new Vector3(t.X, 0, t.Z)) : t.Y;
                var turn = Quaternion.Euler(0, t.Yaw, 0);

                if (t.Lies && ground != null)
                {
                    var slope = new Vector3(y - ground.Base(new Vector3(t.X + 0.5f, 0, t.Z)), 0.5f, y - ground.Base(new Vector3(t.X, 0, t.Z + 0.5f)));
                    turn = Quaternion.FromToRotation(Vector3.up, slope) * turn;
                }

                var look = first[t.Kind] + t.Look;
                // Mown grass stands as stubble until it has grown again.
                cell.All[look][cell.Count[look]++] = Matrix4x4.TRS(new Vector3(t.X, y + (t.Lies ? t.Lift : -0.02f) + down, t.Z), turn, new Vector3(t.Scale, t.Scale * left, t.Scale));
                low = Mathf.Min(low, y);
                high = Mathf.Max(high, y);
            }

            var (x, z) = (Mathf.Floor((tufts.Count > 0 ? tufts[0].X : 0) / CellSize), Mathf.Floor((tufts.Count > 0 ? tufts[0].Z : 0) / CellSize));
            cell.Bounds = new Bounds();
            cell.Bounds.SetMinMax(new Vector3(x * CellSize - 1, low - 1, z * CellSize - 1), new Vector3((x + 1) * CellSize + 1, high + 3.5f, (z + 1) * CellSize + 1));
            cell.Stale = true;
            cell.Ready = high >= low;
        }

        int turned = -1;
        float looks2;

        /// <summary>How many squares of it stand.</summary>
        public static int Squares => fields.Count == 0 ? 0 : fields[0].cells.Count;

        void Refresh(Vector3 focus)
        {
            var moment = Time.unscaledTime;
            var reach = Mathf.CeilToInt(radius / CellSize);
            var keep = new HashSet<long>();

            for (var dz = -reach; dz <= reach; dz++)
            {
                for (var dx = -reach; dx <= reach; dx++)
                {
                    var cx = lastCell.x + dx;
                    var cz = lastCell.y + dz;
                    var centre = new Vector2((cx + 0.5f) * CellSize, (cz + 0.5f) * CellSize);

                    if (Vector2.Distance(centre, new Vector2(focus.x, focus.z)) > radius + CellSize * 0.7f)
                    {
                        continue;
                    }

                    var key = Key(cx, cz);
                    var seen = Gaze.Sees(cx * CellSize, cz * CellSize, CellSize, 8);

                    if (cells.TryGetValue(key, out var known))
                    {
                        known.Seen = seen ? moment : known.Seen;

                        if (moment - known.Seen <= Gaze.Keep)
                        {
                            keep.Add(key);
                        }

                        continue;
                    }

                    if (!seen)
                    {
                        continue;
                    }

                    keep.Add(key);
                    cells[key] = new Cell { Seen = moment };
                    var world = plan;
                    var thick = density;
                    var x0 = cx * CellSize;
                    var z0 = cz * CellSize;
                    var now = generation;
                    Task.Run(() =>
                    {
                        var tufts = new List<Tuft>();

                        try
                        {
                            Grass.Plant(world, x0, z0, CellSize, thick, tufts);
                            Caves.Clear(world.Land.Height, x0, z0, CellSize, tufts);
                            // Shuffled: far off only the first of them are drawn.
                            var rng = new Rng(Noise.Hash((int)x0, (int)z0, 97));

                            for (var i = tufts.Count - 1; i > 0; i--)
                            {
                                var other = rng.Range(0, i + 1);
                                (tufts[i], tufts[other]) = (tufts[other], tufts[i]);
                            }
                        }
                        catch (System.Exception)
                        {
                            tufts.Clear();
                        }

                        planted.Enqueue((key, now, tufts));
                    });
                }
            }

            var drop = new List<long>();

            foreach (var key in cells.Keys)
            {
                if (!keep.Contains(key))
                {
                    drop.Add(key);
                }
            }

            foreach (var key in drop)
            {
                cells.Remove(key);
            }
        }

        // ------------------------------------------------------------------ Drawing

        /// <summary>How far the wind has blown so far: the gusts run over the field with it.</summary>
        Vector2 blown;

        /// <summary>After the camera has moved (CameraRig's LateUpdate comes first by the order above).</summary>
        void LateUpdate()
        {
            if (!Game.Someone || looks == null)
            {
                return;
            }

            var at = Game.Focus;
            var camera = Game.Rig != null ? Game.Rig.Camera : null;
            var eye = camera != null ? camera.transform.position : at;
            var wind = LivingField.Wind;
            Shader.SetGlobalVector(FeetId, new Vector4(at.x, at.y, at.z, 0.75f));
            Shader.SetGlobalVector(EndId, new Vector4(at.x, at.z, radius, radius * 0.12f));
            blown += wind * Time.deltaTime;
            Shader.SetGlobalVector(WindId, new Vector4(wind.x, wind.y, blown.x, blown.y));

            if (camera != null)
            {
                GeometryUtility.CalculateFrustumPlanes(camera, sides);
            }

            Drawn = 0;

            foreach (var cell in cells.Values)
            {
                if (!cell.Ready || (camera != null && !GeometryUtility.TestPlanesAABB(sides, cell.Bounds)))
                {
                    continue;
                }

                if (cell.Stale || (eye - cell.From).sqrMagnitude > 1)
                {
                    Sort(cell, eye, at);
                }

                for (var look = 0; look < looks.Length; look++)
                {
                    var from = 0;

                    for (var lod = 0; lod < Levels; lod++)
                    {
                        var count = cell.Shares[look * Levels + lod];

                        if (count > 0)
                        {
                            Gather(look * Levels + lod, cell.Sorted[look], from, count);
                            from += count;
                        }
                    }
                }
            }

            for (var slot = 0; slot < filled.Length; slot++)
            {
                if (filled[slot] > 0)
                {
                    Send(slot);
                }
            }
        }

        /// <summary>Which of a cell's tufts are seen from here, and how finely.</summary>
        void Sort(Cell cell, Vector3 eye, Vector3 middleOf)
        {
            cell.From = eye;
            cell.Stale = false;

            for (var look = 0; look < looks.Length; look++)
            {
                var all = cell.All[look];
                var count = cell.Count[look];
                // A mushroom is lost to the eye long before the grass is.
                var reach = kinds[look] == Grass.Mushroom ? Mathf.Min(radius, middle * 1.5f) : radius;
                int a = 0, b = 0, c = 0;

                if (level.Length < count)
                {
                    level = new byte[count * 2];
                }

                for (var i = 0; i < count; i++)
                {
                    ref var m = ref all[i];
                    float hx = m.m03 - middleOf.x, hz = m.m23 - middleOf.z;
                    var own = reach * (1 - Thins * i / count);

                    if (hx * hx + hz * hz > own * own)
                    {
                        level[i] = 3;
                        continue;
                    }

                    float dx = m.m03 - eye.x, dy = m.m13 - eye.y, dz = m.m23 - eye.z;
                    var far = dx * dx + dy * dy + dz * dz;

                    if (far < near * near)
                    {
                        level[i] = 0;
                        a++;
                    }
                    else if (far < middle * middle)
                    {
                        level[i] = 1;
                        b++;
                    }
                    else
                    {
                        level[i] = 2;
                        c++;
                    }
                }

                cell.Shares[look * Levels] = a;
                cell.Shares[look * Levels + 1] = b;
                cell.Shares[look * Levels + 2] = c;
                int ia = 0, ib = a, ic = a + b;
                var into = cell.Sorted[look];

                for (var i = 0; i < count; i++)
                {
                    if (level[i] < 3)
                    {
                        into[level[i] == 0 ? ia++ : level[i] == 1 ? ib++ : ic++] = all[i];
                    }
                }
            }
        }

        void Gather(int slot, Matrix4x4[] from, int start, int count)
        {
            var chunk = chunks[slot] ?? (chunks[slot] = new Matrix4x4[1023]);

            while (count > 0)
            {
                var some = Mathf.Min(count, chunk.Length - filled[slot]);
                System.Array.Copy(from, start, chunk, filled[slot], some);
                filled[slot] += some;
                start += some;
                count -= some;

                if (filled[slot] == chunk.Length)
                {
                    Send(slot);
                }
            }
        }

        void Send(int slot)
        {
            var look = looks[slot / Levels];
            Graphics.DrawMeshInstanced(look.Lods[slot % Levels], 0, look.Material, chunks[slot], filled[slot], null, ShadowCastingMode.Off, true);
            Drawn += filled[slot];
            filled[slot] = 0;
        }

        /// <summary>How many tufts the camera saw in the last frame.</summary>
        public int Drawn { get; private set; }

        /// <summary>How many tufts stand round the hero and how many are drawn now (for the autotest's log).</summary>
        public string Count()
        {
            var total = 0;

            foreach (var cell in cells.Values)
            {
                if (cell.Ready)
                {
                    foreach (var count in cell.Count)
                    {
                        total += count;
                    }
                }
            }

            return $"grass: {total} tufts in {cells.Count} cells, {Drawn} drawn";
        }
    }
}
