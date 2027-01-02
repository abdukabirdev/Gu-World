using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Actors;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The ice one sees on the water: a mesh for every square of the rules' ice (<see cref="Ice"/>), made again when it
    /// froze, thinned or broke. What of it bears a walker is solid. Its cracks, bubbles and rime are a picture made here once.
    /// </summary>
    public sealed class IceSheets
    {
        const float Near = 130;
        const int Side = Ice.Nodes + 1;

        sealed class Mark
        {
            public GameObject Object;
            public Mesh Mesh, Solid, Under;
            public MeshRenderer Below;
            public MeshCollider Collider;
            public int Version;
            public float Since;
        }

        readonly LivingField field;
        readonly Transform root;
        readonly Dictionary<long, Mark> marks = new Dictionary<long, Mark>();
        readonly Stack<Mark> spare = new Stack<Mark>();
        readonly List<long> gone = new List<long>();
        readonly Vector3[] at = new Vector3[Side * Side];
        readonly List<Vector4> ice = new List<Vector4>();
        readonly List<(int, Vector4, float)> under = new List<(int, Vector4, float)>();
        readonly List<int> faces = new List<int>(), solid = new List<int>();
        static Material material, solid_;
        static Texture2D grain;

        /// <summary>What a piece of ice is made of: a floe, a shard, a needle of frost.</summary>
        public static Material Solid
        {
            get
            {
                if (solid_ == null)
                {
                    var shader = Resources.Load<Shader>("Shaders/Floe");
                    solid_ = shader != null ? new Material(shader) { name = "Ice, in pieces", enableInstancing = true } : new Material(Models.VertexLit(new Color(0.7f, 0.85f, 0.92f), 0));

                    if (grain != null)
                    {
                        solid_.SetTexture("_Grain", grain);
                    }
                }

                return solid_;
            }
        }
        static Task<byte[]> drawing;

        public IceSheets(LivingField field, Transform parent)
        {
            this.field = field;
            root = new GameObject("Ice").transform;
            root.SetParent(parent, false);

            if (grain == null && drawing == null)
            {
                drawing = Task.Run(IceGrain.Draw);
            }
        }

        readonly Dictionary<string, List<Matrix4x4>> floes = new Dictionary<string, List<Matrix4x4>>();

        /// <summary>The pieces that float: as wide as the rules say and as thick as the ice was, rocking a little.</summary>
        void Floes(Ice rules, Vector3 eye)
        {
            if (rules.Floes.Count == 0)
            {
                return;
            }

            foreach (var list in floes.Values)
            {
                list.Clear();
            }

            foreach (var floe in rules.Floes)
            {
                var at = LivingField.From(floe.At);

                if ((at - eye).sqrMagnitude > 110 * 110)
                {
                    continue;
                }

                var name = "Ice_Floe_" + (floe.Shape + 1);

                if (!(Remains.Get(name) is Remains.Shape shape))
                {
                    continue;
                }

                // Just broken out it rocks hard; then only as the water does.
                var rocks = 1.2f + 9 * Mathf.Exp(-floe.Age * 1.1f);
                var wave = Time.time * 1.7f + floe.Shape * 2.1f + floe.At.X;
                var wide = floe.Size / Mathf.Max(0.2f, shape.Width);
                at.y += floe.Thick / 12 + Mathf.Sin(wave * 1.3f) * 0.006f * rocks * 0.5f;
                var turn = Quaternion.Euler(Mathf.Sin(wave) * rocks, floe.Turn, Mathf.Cos(wave * 0.83f) * rocks);

                if (!floes.TryGetValue(name, out var into))
                {
                    floes[name] = into = new List<Matrix4x4>();
                }

                into.Add(Matrix4x4.TRS(at, turn, new Vector3(wide, Mathf.Max(0.02f, floe.Thick), wide)));
            }

            foreach (var pair in floes)
            {
                if (pair.Value.Count > 0 && Remains.Get(pair.Key) is Remains.Shape shape)
                {
                    Graphics.RenderMeshInstanced(new RenderParams(Solid) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true }, shape.Lods[0], 0, pair.Value);
                }
            }
        }

        public void Update(Vector3 hero)
        {
            var rules = field.Rules.Ice;
            Floes(rules, hero);

            if (rules.Sheets.Count == 0 && marks.Count == 0)
            {
                return;
            }

            if (!Ready())
            {
                return;
            }

            var made = 0;

            foreach (var pair in rules.Sheets)
            {
                var sheet = pair.Value;
                float x = rules.CornerOf(sheet.X) + Ice.Side / 2 - hero.x, z = rules.CornerOf(sheet.Z) + Ice.Side / 2 - hero.z;

                if (x * x + z * z > Near * Near)
                {
                    continue;
                }

                // It is drawn up to the first nodes of the sheets beside it.
                var version = sheet.Version + (rules.Of(sheet.X + 1, sheet.Z)?.Version ?? 0) * 3 + (rules.Of(sheet.X, sheet.Z + 1)?.Version ?? 0) * 5 + (rules.Of(sheet.X + 1, sheet.Z + 1)?.Version ?? 0) * 7;

                if (!marks.TryGetValue(pair.Key, out var mark))
                {
                    marks[pair.Key] = mark = New();
                }

                if (mark.Version != version && made < 4)
                {
                    made++;
                    mark.Version = version;
                    Shape(mark, rules, sheet);
                }
            }

            gone.Clear();

            foreach (var pair in marks)
            {
                var sheet = rules.Sheets.TryGetValue(pair.Key, out var found) ? found : null;
                var far = true;

                if (sheet != null)
                {
                    float x = rules.CornerOf(sheet.X) + Ice.Side / 2 - hero.x, z = rules.CornerOf(sheet.Z) + Ice.Side / 2 - hero.z;
                    far = x * x + z * z > (Near + 15) * (Near + 15);
                }

                if (far)
                {
                    gone.Add(pair.Key);
                }
            }

            foreach (var key in gone)
            {
                marks[key].Object.SetActive(false);
                spare.Push(marks[key]);
                marks.Remove(key);
            }
        }

        static bool Ready()
        {
            if (material != null && grain != null)
            {
                return true;
            }

            if (drawing == null)
            {
                drawing = Task.Run(IceGrain.Draw);
            }

            if (!drawing.IsCompleted)
            {
                return false;
            }

            grain = new Texture2D(IceGrain.Size, IceGrain.Size, TextureFormat.RGBA32, true, true) { name = "Ice", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            grain.SetPixelData(drawing.Result, 0);
            grain.Apply(true, true);
            drawing = null;
            material = new Material(Resources.Load<Shader>("Shaders/Ice")) { name = "Ice" };
            material.SetTexture("_Grain", grain);
            material.SetTexture("_Rime", Resources.Load<Texture2D>("Ground/rime"));
            Solid.SetTexture("_Grain", grain);

            return true;
        }

        Mark New()
        {
            Mark mark;

            if (spare.Count > 0)
            {
                mark = spare.Pop();
            }
            else
            {
                var made = new GameObject("Ice");
                made.transform.SetParent(root, false);
                mark = new Mark { Object = made, Mesh = new Mesh { name = "Ice" }, Solid = new Mesh { name = "Ice that bears" } };
                mark.Mesh.MarkDynamic();
                made.AddComponent<MeshFilter>().sharedMesh = mark.Mesh;
                var renderer = made.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                mark.Collider = made.AddComponent<MeshCollider>();
                mark.Collider.enabled = false;
                // Its other side, down in the water: seen by whoever dives, and through clear ice from above.
                var other = new GameObject("Ice from below");
                other.transform.SetParent(made.transform, false);
                mark.Under = new Mesh { name = "Ice from below" };
                other.AddComponent<MeshFilter>().sharedMesh = mark.Under;
                mark.Below = other.AddComponent<MeshRenderer>();
                mark.Below.sharedMaterial = Solid;
                mark.Below.shadowCastingMode = ShadowCastingMode.Off;
                mark.Below.lightProbeUsage = LightProbeUsage.Off;
                mark.Below.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            mark.Version = -1;
            mark.Object.SetActive(true);

            return mark;
        }

        void Shape(Mark mark, Ice rules, Ice.Sheet sheet)
        {
            var corner = new Vector3(rules.CornerOf(sheet.X), 0, rules.CornerOf(sheet.Z));
            Ice.Sheet right = rules.Of(sheet.X + 1, sheet.Z), up = rules.Of(sheet.X, sheet.Z + 1), both = rules.Of(sheet.X + 1, sheet.Z + 1);
            var level = 0f;
            ice.Clear();

            for (var j = 0; j < Side; j++)
            {
                for (var i = 0; i < Side; i++)
                {
                    var from = i < Ice.Nodes ? j < Ice.Nodes ? sheet : up : j < Ice.Nodes ? right : both;
                    var k = j % Ice.Nodes * Ice.Nodes + i % Ice.Nodes;
                    var thick = from?.Thick[k] ?? 0;
                    var face = from?.Level[k] ?? 0;
                    level = face != 0 ? face : level;
                    at[j * Side + i] = new Vector3(i * Ice.Step, level == 0 ? float.NaN : level, j * Ice.Step);
                    pits[j * Side + i] = from?.Pit[k] ?? 0;
                    ice.Add(new Vector4(thick, from?.Rime[k] ?? 0, from?.Crack[k] ?? 0, 1));
                }
            }

            // Nodes no blow reached lie as high as those beside them; the whole stands a little out of the water, a tenth of its thickness.
            for (var v = at.Length - 1; v >= 0; v--)
            {
                if (float.IsNaN(at[v].y))
                {
                    at[v].y = level;
                }
            }

            // At the bank it goes on level under the ground, and every corner there knows how high it lies over the land (below nought under it): the shader ends it
            // where that is nought, on the very line where the land comes out of it, and not by the squares of the net.
            under.Clear();

            for (var v = 0; v < ice.Count; v++)
            {
                if (ice[v].x > 0)
                {
                    continue;
                }

                int i = v % Side, j = v / Side, n = 0;
                var sum = Vector4.zero;
                var stands = 0f;

                for (var k = 0; k < 8; k++)
                {
                    int x = i + (k < 3 ? -1 : k < 5 ? 0 : 1), z = j + (k < 3 ? k - 1 : k == 3 ? -1 : k == 4 ? 1 : k - 6);

                    if (x >= 0 && z >= 0 && x < Side && z < Side && ice[z * Side + x].x > 0)
                    {
                        sum += ice[z * Side + x];
                        stands += at[z * Side + x].y;
                        n++;
                    }
                }

                if (n > 0 && field.Rules.Water(corner.x + i * Ice.Step, corner.z + j * Ice.Step) == null)
                {
                    // A node on dry land was told the height of the blow, and that may have been up on the bank: the ice stood up there in teeth.
                    under.Add((v, sum / n, stands / n));
                }
            }

            foreach (var (v, own, stood) in under)
            {
                ice[v] = own;
                at[v].y = stood;
            }

            var middle = at[at.Length / 2].y;

            for (var v = 0; v < at.Length; v++)
            {
                at[v].y += 0.012f + (ice[v].x + pits[v]) * 0.09f - pits[v] - middle;
            }

            foreach (var (v, _, _) in under)
            {
                int i = v % Side, j = v / Side;

                for (var b = Mathf.Max(0, j - 1); b <= Mathf.Min(Side - 1, j + 1); b++)
                {
                    for (var a = Mathf.Max(0, i - 1); a <= Mathf.Min(Side - 1, i + 1); a++)
                    {
                        var n = b * Side + a;
                        var one = ice[n];

                        if (one.w == 1)
                        {
                            one.w = Mathf.Clamp(at[n].y + middle - field.Rules.Ground(corner.x + at[n].x, corner.z + at[n].z), -0.9f, 0.9f);
                            ice[n] = one;
                        }
                    }
                }
            }

            faces.Clear();
            solid.Clear();
            var bears = Mathf.Sqrt(80 / 50000f);

            for (var j = 0; j < Ice.Nodes; j++)
            {
                for (var i = 0; i < Ice.Nodes; i++)
                {
                    int a = j * Side + i, b = a + 1, c = a + Side, d = c + 1;
                    float most = Mathf.Max(Mathf.Max(ice[a].x, ice[b].x), Mathf.Max(ice[c].x, ice[d].x)), least = Mathf.Min(Mathf.Min(ice[a].x, ice[b].x), Mathf.Min(ice[c].x, ice[d].x));

                    if (most <= 0)
                    {
                        continue;
                    }

                    faces.Add(a); faces.Add(c); faces.Add(d);
                    faces.Add(a); faces.Add(d); faces.Add(b);

                    // Cracked through it bears less: whoever steps there is in the water.
                    var cracked = Mathf.Max(Mathf.Max(ice[a].z, ice[b].z), Mathf.Max(ice[c].z, ice[d].z));

                    if (least >= bears / Mathf.Sqrt(1 - 0.7f * cracked))
                    {
                        solid.Add(a); solid.Add(c); solid.Add(d);
                        solid.Add(a); solid.Add(d); solid.Add(b);
                    }
                }
            }

            mark.Object.transform.position = corner + Vector3.up * middle;
            Fill(mark.Mesh, faces);
            mark.Mesh.SetUVs(0, ice);
            mark.Collider.enabled = false;
            Body(mark, corner);

            if (solid.Count > 0)
            {
                // One bumps one's head against it from below.
                var n = at.Length;
                both_.Clear();
                both_.AddRange(at);
                both_.AddRange(low);

                for (int k = 0, all = solid.Count; k < all; k += 3)
                {
                    solid.Add(solid[k] + n);
                    solid.Add(solid[k + 2] + n);
                    solid.Add(solid[k + 1] + n);
                }

                mark.Solid.Clear();
                mark.Solid.SetVertices(both_);
                mark.Solid.SetTriangles(solid, 0);
                mark.Solid.RecalculateBounds();
                mark.Collider.sharedMesh = mark.Solid;
                mark.Collider.enabled = true;
            }
        }

        readonly Vector3[] low = new Vector3[Side * Side];
        readonly float[] pits = new float[Side * Side];
        readonly List<Vector3> both_ = new List<Vector3>();
        readonly Color[] bodies = new Color[Side * Side];
        readonly List<int> turned = new List<int>();

        /// <summary>How the ice ends below: as thick as the rules say, in lumps and teeth where it is thick.</summary>
        void Body(Mark mark, Vector3 corner)
        {
            var most = 0f;

            for (var v = 0; v < at.Length; v++)
            {
                var thick = ice[v].x;
                float x = corner.x + at[v].x, z = corner.z + at[v].z;
                var lumps = 0.72f + 0.56f * Mathf.PerlinNoise(x * 1.3f + 91, z * 1.3f + 17) + 0.34f * Mathf.Max(0, Mathf.PerlinNoise(x * 3.7f + 5, z * 3.7f + 41) * 2 - 1.1f);
                low[v] = at[v] - Vector3.up * (thick * Mathf.Lerp(1, lumps, Mathf.Clamp01(thick * 4)) + 0.004f);
                bodies[v] = new Color(1, 1, 1, Mathf.Clamp01(0.25f + thick * 1.6f));
                most = Mathf.Max(most, thick);
            }

            mark.Below.enabled = most > 0.03f;

            if (!mark.Below.enabled)
            {
                return;
            }

            turned.Clear();

            for (var k = 0; k < faces.Count; k += 3)
            {
                turned.Add(faces[k]);
                turned.Add(faces[k + 2]);
                turned.Add(faces[k + 1]);
            }

            mark.Under.Clear();
            mark.Under.SetVertices(low);
            mark.Under.SetColors(bodies);
            mark.Under.SetTriangles(turned, 0);
            mark.Under.RecalculateNormals();
            mark.Under.RecalculateBounds();
        }

        void Fill(Mesh mesh, List<int> of)
        {
            mesh.Clear();
            mesh.SetVertices(at);
            mesh.SetTriangles(of, 0);
            mesh.RecalculateBounds();
        }
    }

    /// <summary>
    /// What is seen in ice, drawn once (any thread): a tile of four metres that repeats without a seam. Red: the great
    /// cracks; green: the crazing a blow leaves; blue: bubbles; alpha: the feathers of rime.
    /// </summary>
    static class IceGrain
    {
        public const int Size = 1024;

        static uint Mix(int x, int y, int seed)
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 974711);
            h = (h ^ (h >> 13)) * 1274126177;

            return h ^ (h >> 16);
        }

        static float Chance(int x, int y, int seed) => (Mix(x, y, seed) & 0xffff) / 65535f;
        static int Wrap(int v, int period) => (v % period + period) % period;

        /// <summary>Smooth noise of so many cells to the tile.</summary>
        static float Value(float x, float y, int period, int seed)
        {
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
            float u = x - i, v = y - j;
            u = u * u * (3 - 2 * u);
            v = v * v * (3 - 2 * v);
            float At(int a, int b) => Chance(Wrap(a, period), Wrap(b, period), seed);

            return Mathf.Lerp(Mathf.Lerp(At(i, j), At(i + 1, j), u), Mathf.Lerp(At(i, j + 1), At(i + 1, j + 1), u), v);
        }

        /// <summary>How far a place is from the border between the two nearest of points scattered one to a cell (in cells), and the nearest point's chance.</summary>
        static float Border(float x, float y, int period, int seed, out float nearest)
        {
            int ci = Mathf.FloorToInt(x), cj = Mathf.FloorToInt(y);
            float first = 9, second = 9, ax = 0, ay = 0, bx = 0, by = 0;

            for (var j = -1; j <= 1; j++)
            {
                for (var i = -1; i <= 1; i++)
                {
                    int a = Wrap(ci + i, period), b = Wrap(cj + j, period);
                    float px = ci + i + Chance(a, b, seed), py = cj + j + Chance(a, b, seed + 1);
                    var d = (px - x) * (px - x) + (py - y) * (py - y);

                    if (d < first)
                    {
                        second = first;
                        bx = ax;
                        by = ay;
                        first = d;
                        ax = px;
                        ay = py;
                    }
                    else if (d < second)
                    {
                        second = d;
                        bx = px;
                        by = py;
                    }
                }
            }

            nearest = Mathf.Sqrt(first);
            float wx = bx - ax, wy = by - ay, far = Mathf.Sqrt(wx * wx + wy * wy);

            return far < 1e-5f ? 1 : Mathf.Abs(((ax + bx) / 2 - x) * wx + ((ay + by) / 2 - y) * wy) / far;
        }

        public static byte[] Draw()
        {
            var made = new byte[Size * Size * 4];
            Parallel.For(0, Size, new ParallelOptions { MaxDegreeOfParallelism = 3 }, j =>
            {
                for (var i = 0; i < Size; i++)
                {
                    float u = (float)i / Size, v = (float)j / Size;
                    // Cracks run crooked.
                    float wx = (Value(u * 8, v * 8, 8, 1) - 0.5f) * 0.10f + (Value(u * 32, v * 32, 32, 2) - 0.5f) * 0.022f, wy = (Value(u * 8, v * 8, 8, 3) - 0.5f) * 0.10f + (Value(u * 32, v * 32, 32, 4) - 0.5f) * 0.022f;
                    // Each great crack is now a hair, now as broad as a finger; some die out.
                    var wide = Value(u * 12, v * 12, 12, 5);
                    var great = Border((u + wx * 0.5f) * 4, (v + wy * 0.5f) * 4, 4, 6, out _) * 1.0f;
                    var red = Mathf.Clamp01(1 - great / (0.004f + 0.016f * wide * wide)) * Mathf.Clamp01(wide * 2.6f - 0.35f) + 0.30f * Mathf.Clamp01(1 - great / 0.07f) * wide;
                    var side = Border((u - wy * 0.4f) * 9, (v + wx * 0.4f) * 9, 9, 8, out _) / 9 * 4;
                    red = Mathf.Max(red, 0.55f * Mathf.Clamp01(1 - side / 0.006f) * Mathf.Clamp01(Value(u * 10, v * 10, 10, 9) * 3 - 1.7f));
                    var small = Border((u + wx * 0.2f) * 22, (v + wy * 0.2f) * 22, 22, 10, out _) / 22 * 4;
                    var green = Mathf.Clamp01(1 - small / 0.007f) * (0.45f + 0.55f * Value(u * 40, v * 40, 40, 11));
                    // Bubbles: one to some of the cells, in clouds.
                    var blue = 0f;

                    for (var n = 0; n < 2; n++)
                    {
                        var cells = n == 0 ? 70 : 128;
                        float x = u * cells, y = v * cells;
                        int ci = Mathf.FloorToInt(x), cj = Mathf.FloorToInt(y);
                        int a = Wrap(ci, cells), b = Wrap(cj, cells);
                        var cloud = Value(u * 6, v * 6, 6, 12 + n);

                        if (Chance(a, b, 14 + n) < cloud * 0.75f - 0.12f)
                        {
                            float r = 0.10f + 0.24f * Chance(a, b, 16 + n), ox = x - ci - 0.5f - (Chance(a, b, 18 + n) - 0.5f) * 0.3f, oy = y - cj - 0.5f - (Chance(a, b, 20 + n) - 0.5f) * 0.3f;
                            var d = Mathf.Sqrt(ox * ox + oy * oy) / r;
                            // A bubble is brighter round its rim.
                            blue = Mathf.Max(blue, d < 1 ? 0.35f + 0.65f * d * d : Mathf.Clamp01(1 - (d - 1) * 4));
                        }
                    }

                    // Rime: needles that branch.
                    var needles = 0f;

                    for (var n = 0; n < 3; n++)
                    {
                        var period = 16 << n;
                        var ridge = 1 - Mathf.Abs(Value((u + wx * 0.6f) * period, (v + wy * 0.6f) * period, period, 24 + n) * 2 - 1);
                        needles += ridge * ridge * (0.5f / (1 << n));
                    }

                    var alpha = Mathf.Clamp01(needles * 1.05f * (0.7f + 0.3f * Value(u * 256, v * 256, 256, 29)));
                    var k = (j * Size + i) * 4;
                    made[k] = (byte)(Mathf.Clamp01(red) * 255);
                    made[k + 1] = (byte)(green * 255);
                    made[k + 2] = (byte)(blue * 255);
                    made[k + 3] = (byte)(alpha * 255);
                }
            });

            return made;
        }
    }
}
