using System.Collections.Generic;
using System.Text;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// What is not seen, drawn as thin lines for whoever tries the world out: the bodies things are struck by, the ground's squares
    /// and what state each is in, how far the force in the hand reaches, the wind, the streams, the trees' limbs and cuts. Each is
    /// switched on by itself (the sheet, «Проверка»); with all of them off this costs nothing.
    /// </summary>
    [DefaultExecutionOrder(210)]
    public sealed class Lens : MonoBehaviour
    {
        public static bool Bodies, Soil, Reach, Wind, Stream, Limbs, Aim;

        /// <summary>A heap of lines that is one mesh.</summary>
        sealed class Lines
        {
            readonly List<Vector3> at = new List<Vector3>();
            readonly List<Vector4> other = new List<Vector4>();
            readonly List<Color32> colours = new List<Color32>();
            readonly List<int> faces = new List<int>();
            readonly Mesh mesh;

            public Lines(string name)
            {
                mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
            }

            public void Clear()
            {
                at.Clear();
                other.Clear();
                colours.Clear();
                faces.Clear();
            }

            public void Add(Vector3 a, Vector3 b, Color32 colour) => Add(a, b, colour, colour);

            public void Add(Vector3 a, Vector3 b, Color32 from, Color32 to)
            {
                var n = at.Count;
                at.Add(a);
                at.Add(a);
                at.Add(b);
                at.Add(b);
                other.Add(new Vector4(b.x, b.y, b.z, 1));
                other.Add(new Vector4(b.x, b.y, b.z, -1));
                // Seen from its other end the sides change places.
                other.Add(new Vector4(a.x, a.y, a.z, -1));
                other.Add(new Vector4(a.x, a.y, a.z, 1));
                colours.Add(from);
                colours.Add(from);
                colours.Add(to);
                colours.Add(to);
                faces.Add(n);
                faces.Add(n + 2);
                faces.Add(n + 1);
                faces.Add(n + 1);
                faces.Add(n + 2);
                faces.Add(n + 3);
            }

            public void Ring(Vector3 middle, Vector3 right, Vector3 up, float radius, Color32 colour, int sides = 28)
            {
                var last = middle + right * radius;

                for (var i = 1; i <= sides; i++)
                {
                    var a = i * Mathf.PI * 2 / sides;
                    var next = middle + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
                    Add(last, next, colour);
                    last = next;
                }
            }

            public void Ball(Vector3 middle, float radius, Color32 colour)
            {
                Ring(middle, Vector3.right, Vector3.forward, radius, colour);
                Ring(middle, Vector3.right, Vector3.up, radius, colour);
                Ring(middle, Vector3.forward, Vector3.up, radius, colour);
            }

            public void Box(Matrix4x4 to, Vector3 middle, Vector3 size, Color32 colour)
            {
                Vector3 Corner(int x, int y, int z) => to.MultiplyPoint3x4(middle + Vector3.Scale(size, new Vector3(x - 0.5f, y - 0.5f, z - 0.5f)));

                for (var a = 0; a < 2; a++)
                {
                    for (var b = 0; b < 2; b++)
                    {
                        Add(Corner(0, a, b), Corner(1, a, b), colour);
                        Add(Corner(a, 0, b), Corner(a, 1, b), colour);
                        Add(Corner(a, b, 0), Corner(a, b, 1), colour);
                    }
                }
            }

            /// <summary>A rod with round ends.</summary>
            public void Rod(Vector3 a, Vector3 b, float radius, Color32 colour)
            {
                var way = (b - a).sqrMagnitude > 1e-6f ? (b - a).normalized : Vector3.up;
                var right = Vector3.Cross(way, Mathf.Abs(way.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var up = Vector3.Cross(way, right);
                Ring(a, right, up, radius, colour, 18);
                Ring(b, right, up, radius, colour, 18);

                for (var i = 0; i < 4; i++)
                {
                    var turned = Quaternion.AngleAxis(i * 90, way) * right;
                    Add(a + turned * radius, b + turned * radius, colour);

                    for (var k = 0; k < 5; k++)
                    {
                        float p = k * Mathf.PI / 10, q = (k + 1) * Mathf.PI / 10;
                        Add(a + (turned * Mathf.Cos(p) - way * Mathf.Sin(p)) * radius, a + (turned * Mathf.Cos(q) - way * Mathf.Sin(q)) * radius, colour);
                        Add(b + (turned * Mathf.Cos(p) + way * Mathf.Sin(p)) * radius, b + (turned * Mathf.Cos(q) + way * Mathf.Sin(q)) * radius, colour);
                    }
                }
            }

            public void Arrow(Vector3 from, Vector3 way, Color32 colour)
            {
                var long_ = way.magnitude;

                if (long_ < 0.02f)
                {
                    return;
                }

                var to = from + way;
                var aside = Vector3.Cross(way / long_, Vector3.up).normalized;
                var head = Mathf.Min(0.35f, long_ * 0.35f);
                Add(from, to, new Color32(colour.r, colour.g, colour.b, (byte)(colour.a / 6)), colour);
                Add(to, to - way / long_ * head + aside * head * 0.6f, colour);
                Add(to, to - way / long_ * head - aside * head * 0.6f, colour);
            }

            /// <summary>What was added is the mesh from now on.</summary>
            public void Tell()
            {
                mesh.Clear();

                if (faces.Count == 0)
                {
                    return;
                }

                mesh.SetVertices(at);
                mesh.SetUVs(0, other);
                mesh.SetColors(colours);
                mesh.SetTriangles(faces, 0, false);
                mesh.bounds = new Bounds(Game.Focus, Vector3.one * 400);
            }

            public void Draw(Material look)
            {
                if (faces.Count > 0)
                {
                    Graphics.RenderMesh(new RenderParams(look) { worldBounds = mesh.bounds, shadowCastingMode = ShadowCastingMode.Off }, mesh, 0, Matrix4x4.identity);
                }
            }

            public void Close() => Destroy(mesh);
        }

        static readonly Color32 Wood = new Color32(70, 214, 120, 235), Log = new Color32(255, 168, 60, 240), Stone = new Color32(120, 184, 255, 235), Ice_ = new Color32(150, 236, 255, 235), Other = new Color32(216, 130, 255, 230), Self = new Color32(255, 255, 255, 220);

        static readonly Collider[] found = new Collider[420];
        readonly Dictionary<Mesh, (Vector3[] at, int[] ends)> edges = new Dictionary<Mesh, (Vector3[], int[])>();
        readonly List<Forest.Stand> stands = new List<Forest.Stand>();
        Lines now, slow;
        Material look;
        float wait;
        bool had;

        public static Lens Make(Transform parent)
        {
            var made = new GameObject("Lens");
            made.transform.SetParent(parent, false);

            return made.AddComponent<Lens>();
        }

        void Awake()
        {
            (now, slow) = (new Lines("Lens"), new Lines("Lens, slow"));
            look = new Material(Resources.Load<Shader>("Shaders/Lens")) { name = "Lens" };
        }

        void OnDestroy()
        {
            now.Close();
            slow.Close();
            Destroy(look);
            Bodies = Soil = Reach = Wind = Stream = Limbs = Aim = false;
        }

        void LateUpdate()
        {
            if (!(Bodies || Soil || Reach || Wind || Stream || Limbs) || !Game.Playing || LivingField.Instance == null)
            {
                had = false;

                return;
            }

            wait -= Time.unscaledDeltaTime;

            if (wait <= 0 || !had)
            {
                // The ground and the limbs stand still: a few times a second are enough.
                wait = 0.3f;
                had = true;
                slow.Clear();

                if (Soil)
                {
                    Squares();
                }

                if (Stream)
                {
                    Streams();
                }

                if (Limbs)
                {
                    Boughs();
                }

                slow.Tell();
            }

            now.Clear();

            if (Bodies)
            {
                Solids();
            }

            if (Reach)
            {
                Strikes();
            }

            if (Wind)
            {
                Winds();
            }

            now.Tell();
            slow.Draw(look);
            now.Draw(look);
        }

        // ------------------------------------------------------------------ Bodies

        void Solids()
        {
            var eye = Game.Focus;
            var n = Physics.OverlapSphereNonAlloc(eye, 42, found, ~0, QueryTriggerInteraction.Ignore);

            for (var i = 0; i < n; i++)
            {
                var one = found[i];

                if (one is TerrainCollider || one == null)
                {
                    continue;
                }

                var colour = one is CharacterController || one.name.StartsWith("White ") ? Self : one.GetComponent<TreeSolid>() != null ? Wood : one.GetComponentInParent<LogBody>() != null ? Log :
                    one.name.StartsWith("boulder") || one.name.StartsWith("Stone") || one.name.StartsWith("Loose") ? Stone : one.name.Contains("ce") && (one.name.StartsWith("Ice") || one.name.Contains("ice")) ? Ice_ : Other;
                var to = one.transform.localToWorldMatrix;

                switch (one)
                {
                    case BoxCollider box:
                        now.Box(to, box.center, box.size, colour);
                        break;
                    case SphereCollider ball:
                        now.Ball(to.MultiplyPoint3x4(ball.center), ball.radius * Mathf.Max(one.transform.lossyScale.x, Mathf.Max(one.transform.lossyScale.y, one.transform.lossyScale.z)), colour);
                        break;
                    case CapsuleCollider rod:
                    {
                        var axis = rod.direction == 0 ? Vector3.right : rod.direction == 1 ? Vector3.up : Vector3.forward;
                        var size = one.transform.lossyScale;
                        var thick = rod.radius * (rod.direction == 0 ? Mathf.Max(size.y, size.z) : rod.direction == 1 ? Mathf.Max(size.x, size.z) : Mathf.Max(size.x, size.y));
                        var half = Mathf.Max(0, rod.height * 0.5f - rod.radius);
                        now.Rod(to.MultiplyPoint3x4(rod.center - axis * half), to.MultiplyPoint3x4(rod.center + axis * half), thick, colour);
                        break;
                    }
                    case CharacterController walker:
                    {
                        // One's own body is seen from within: only its ring on the ground.
                        var at = one.transform.position + walker.center;

                        if (Wanderer.Instance != null && one.gameObject == Wanderer.Instance.gameObject)
                        {
                            now.Ring(one.transform.position + Vector3.up * 0.03f, Vector3.right, Vector3.forward, walker.radius, colour, 24);
                        }
                        else
                        {
                            var half = Vector3.up * Mathf.Max(0, walker.height * 0.5f - walker.radius);
                            now.Rod(at - half, at + half, walker.radius, colour);
                        }

                        break;
                    }
                    case MeshCollider mesh when mesh.sharedMesh != null:
                        Shape(mesh.sharedMesh, to, colour);
                        break;
                }
            }
        }

        /// <summary>A mesh's own edges, if they are few; else the box round it.</summary>
        void Shape(Mesh mesh, Matrix4x4 to, Color32 colour)
        {
            if (!edges.TryGetValue(mesh, out var own))
            {
                if (edges.Count > 500)
                {
                    edges.Clear();
                }

                own = (null, null);

                if (mesh.isReadable && mesh.vertexCount < 900)
                {
                    own = (mesh.vertices, Edges(mesh));
                }

                edges[mesh] = own;
            }

            if (own.at == null || own.ends.Length > 1400)
            {
                now.Box(to, mesh.bounds.center, mesh.bounds.size, colour);

                return;
            }

            for (var i = 0; i < own.ends.Length; i += 2)
            {
                now.Add(to.MultiplyPoint3x4(own.at[own.ends[i]]), to.MultiplyPoint3x4(own.at[own.ends[i + 1]]), colour);
            }
        }

        static int[] Edges(Mesh mesh)
        {
            var at = mesh.vertices;
            // Corners in one place are one corner.
            var first = new Dictionary<Vector3, int>();
            var same = new int[at.Length];

            for (var i = 0; i < at.Length; i++)
            {
                same[i] = first.TryGetValue(at[i], out var k) ? k : first[at[i]] = i;
            }

            var seen = new HashSet<long>();
            var ends = new List<int>();
            var faces = mesh.triangles;

            for (var i = 0; i < faces.Length; i++)
            {
                int a = same[faces[i]], b = same[faces[i % 3 == 2 ? i - 2 : i + 1]];
                var key = ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);

                if (a != b && seen.Add(key))
                {
                    ends.Add(a);
                    ends.Add(b);
                }
            }

            return ends.ToArray();
        }

        // ------------------------------------------------------------------ The ground

        void Squares()
        {
            const int half = 13;
            var focus = Game.Focus;
            int x0 = Mathf.RoundToInt(focus.x) - half, z0 = Mathf.RoundToInt(focus.z) - half;
            var rules = LivingField.Instance.Rules;
            var at = new Vector3[2 * half + 1, 2 * half + 1];
            var colours = new Color32[2 * half + 1, 2 * half + 1];

            for (var j = 0; j <= 2 * half; j++)
            {
                for (var i = 0; i <= 2 * half; i++)
                {
                    float x = x0 + i, z = z0 + j;
                    var high = Ground.HeightAt(x, z);
                    var state = rules.Soil.StateAt(x, z, out var trodden);
                    var wet = rules.Water(x, z) is float face && face > high;
                    at[j, i] = new Vector3(x, (wet ? Mathf.Max(high, rules.Water(x, z).Value) : high) + 0.05f, z);
                    var colour = wet ? new Color(0.20f, 0.72f, 1) : new Color(0.85f, 1, 0.80f);
                    colour = Color.Lerp(colour, new Color(0.15f, 0.50f, 1), state.Wet);
                    colour = Color.Lerp(colour, new Color(1, 0.86f, 0.25f), trodden * 0.8f);
                    colour = Color.Lerp(colour, new Color(1, 0.36f, 0.10f), state.Burnt);
                    colour = Color.Lerp(colour, new Color(0.75f, 0.97f, 1), state.Frozen);
                    var off = new Vector2(x - focus.x, z - focus.z).magnitude / half;
                    colour.a = Mathf.Clamp01((1 - off) * 3) * 0.85f;
                    colours[j, i] = colour;
                }
            }

            for (var j = 0; j <= 2 * half; j++)
            {
                for (var i = 0; i <= 2 * half; i++)
                {
                    if (i < 2 * half)
                    {
                        slow.Add(at[j, i], at[j, i + 1], colours[j, i], colours[j, i + 1]);
                    }

                    if (j < 2 * half)
                    {
                        slow.Add(at[j, i], at[j + 1, i], colours[j, i], colours[j + 1, i]);
                    }
                }
            }
        }

        void Streams()
        {
            var focus = Game.Focus;
            const int half = 9;
            const float step = 2.5f;
            float x0 = Mathf.Round(focus.x / step) * step, z0 = Mathf.Round(focus.z / step) * step;

            for (var j = -half; j <= half; j++)
            {
                for (var i = -half; i <= half; i++)
                {
                    float x = x0 + i * step, z = z0 + j * step;
                    var stands = LivingField.Stands(x, z);

                    if (float.IsNaN(stands) || stands < Ground.HeightAt(x, z))
                    {
                        continue;
                    }

                    var (east, north, _) = LivingField.Instance.Current(x, z);
                    var from = new Vector3(x, stands + 0.06f, z);

                    if (east * east + north * north < 0.0004f)
                    {
                        // It stands: a small cross.
                        slow.Add(from - Vector3.right * 0.1f, from + Vector3.right * 0.1f, new Color32(160, 220, 255, 200));
                        slow.Add(from - Vector3.forward * 0.1f, from + Vector3.forward * 0.1f, new Color32(160, 220, 255, 200));
                        continue;
                    }

                    slow.Arrow(from, new Vector3(east, 0, north), new Color32(70, 210, 255, 245));
                }
            }
        }

        // ------------------------------------------------------------------ The trees

        void Boughs()
        {
            stands.Clear();
            Forest.Near(Game.Focus, 22, true, stands);

            foreach (var stand in stands)
            {
                var near = LivingField.NearOf(stand);

                if (near.Shape == null)
                {
                    continue;
                }

                LivingField.Instance.Rules.Trees.TryGetValue(stand.Key, out var wounds);

                for (var i = 0; i < near.Shape.Limbs.Count; i++)
                {
                    if (wounds != null && wounds.LimbsGone.Exists(one => one.Number == i))
                    {
                        continue;
                    }

                    var limb = near.Shape.Limbs[i];
                    var borne = wounds != null && wounds.Bruised.TryGetValue(i, out var share) ? share : 0;
                    // From green to red the more of its strength is gone.
                    Color32 colour = Color.Lerp(new Color(0.55f, 1, 0.45f, 0.8f), new Color(1, 0.25f, 0.15f, 1), borne);
                    var last = LivingField.From(near.World(limb.At(0, out _, out _)));

                    for (var k = 1; k <= 4; k++)
                    {
                        var next = LivingField.From(near.World(limb.At(k / 4f, out _, out _)));
                        slow.Add(last, next, colour);
                        last = next;
                    }
                }

                if (wounds == null)
                {
                    continue;
                }

                foreach (var notch in wounds.Notches)
                {
                    var middle = stand.At + stand.Turn * Vector3.up * notch.Height;
                    var plane = LivingField.From(notch.Plane).normalized;
                    var right = Vector3.Cross(plane, Mathf.Abs(plane.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    slow.Ring(middle, right, Vector3.Cross(plane, right), stand.Radius * 1.25f, Color.Lerp(new Color(1, 0.9f, 0.2f), new Color(1, 0.15f, 0.1f), notch.Share), 24);
                }
            }
        }

        // ------------------------------------------------------------------ The force in the hand, the wind

        void Strikes()
        {
            var (eye, way) = Hand.Look;
            var kind = Hand.Kind;
            var met = Casting.Meet(eye + way * 0.4f, way, 220);
            Color colour = Color.Lerp(kind.Colour, Color.white, 0.15f);
            var at = met.Any ? met.At : eye + way * 60;
            now.Ball(at, Mathf.Max(0.1f, kind.Radius), new Color(colour.r, colour.g, colour.b, 0.9f));
            now.Arrow(at + met.Out * 0.01f, met.Any ? met.Out * Mathf.Min(1.2f, kind.Radius) : -way, new Color32(255, 255, 255, 230));

            if (kind.Spell == Spell.Blade)
            {
                // Along what line it will cut.
                var right = Vector3.Cross(Vector3.up, way).normalized;
                var edge = Quaternion.AngleAxis(Hand.Tilts[Hand.Tilt].roll, way) * right;
                now.Add(at - edge * kind.Radius * 1.6f, at + edge * kind.Radius * 1.6f, new Color32(255, 240, 120, 255));
            }
        }

        void Winds()
        {
            var wind = LivingField.Wind;
            var way = new Vector3(wind.x, 0, wind.y);
            var focus = Game.Focus;
            const float step = 6;
            const int half = 4;
            // The arrows go with the wind, each from its place to the next.
            var drift = way * Mathf.Repeat(Time.time * 0.6f, 1);

            for (var j = -half; j <= half; j++)
            {
                for (var i = -half; i <= half; i++)
                {
                    float x = (Mathf.Round(focus.x / step) + i) * step, z = (Mathf.Round(focus.z / step) + j) * step;
                    var at = new Vector3(x, 0, z) + drift;
                    at.y = Ground.HeightAt(at.x, at.z) + 1.6f;
                    var fades = Mathf.Sin(Mathf.Repeat(Time.time * 0.6f, 1) * Mathf.PI);
                    now.Arrow(at, way * 0.45f, new Color(0.80f, 1, 0.92f, 0.9f * fades));
                }
            }
        }

        // ------------------------------------------------------------------ In words

        static readonly Dictionary<string, string> Trees_ = new Dictionary<string, string>
        {
            ["pine"] = "Сосна", ["fir"] = "Ель", ["cypress"] = "Кипарис", ["camphor"] = "Камфорное дерево", ["maple"] = "Клён", ["plum"] = "Слива", ["willow"] = "Ива", ["birch"] = "Берёза",
            ["deadwood"] = "Сухое дерево", ["ancient"] = "Древнее дерево", ["bamboo"] = "Бамбук",
            ["young_pine"] = "Молодая сосна", ["young_fir"] = "Молодая ель", ["young_oak"] = "Молодой дуб", ["young_maple"] = "Молодой клён", ["young_willow"] = "Молодая ива",
            ["great_oak"] = "Большой дуб", ["wild_plum"] = "Дикая слива", ["spear_bamboo"] = "Копейный бамбук", ["snag"] = "Сухостой",
        };

        static string Share(float share) => $"{share * 100:0} %";

        static void State(StringBuilder into, Matters.State state)
        {
            if (state.Wet > 0.03f) into.Append($"\nмокро {Share(state.Wet)}");
            if (state.Burnt > 0.03f) into.Append($"\nобгорело {Share(state.Burnt)}");
            if (state.Frozen > 0.03f) into.Append($"\nзамёрзло {Share(state.Frozen)}");
        }

        /// <summary>What one looks at, in a few lines.</summary>
        public static string Told()
        {
            var field = LivingField.Instance;

            if (field == null || field.Rules == null)
            {
                return "";
            }

            var (eye, way) = Hand.Look;
            var met = Casting.Meet(eye + way * 0.3f, way, 400);

            if (!met.Any)
            {
                return "Небо";
            }

            var into = new StringBuilder();
            var far = $"{UI.Paper.Number(met.Far, met.Far < 20 ? 1 : 0)} м отсюда";

            if (met.Wet)
            {
                var bed = Ground.HeightAt(met.At.x, met.At.z);
                var (east, north, _) = field.Current(met.At.x, met.At.z);
                var fast = Mathf.Sqrt(east * east + north * north);
                into.Append($"<b>Вода</b>\nглубина {UI.Paper.Number(Mathf.Max(0, met.At.y - bed))} м\n{(fast > 0.02f ? $"течёт {UI.Paper.Number(fast)} м/с" : "стоит")}");
            }
            else if (met.Trunk || met.Limb)
            {
                if (LivingField.TreeAt(met.At, out var tree))
                {
                    var id = Core.Gen.Flora.Trees.All[tree.Thing.Species].Id;
                    into.Append($"<b>{(Trees_.TryGetValue(id, out var name) ? name : id)}</b>{(met.Limb ? ", ветка" : "")}\nвысота {tree.Height:0} м, ствол {UI.Paper.Number(tree.Radius * 2, 2)} м");

                    if (field.Rules.Trees.TryGetValue(tree.Key, out var wounds))
                    {
                        State(into, wounds.State);
                        into.Append(wounds.Notches.Count > 0 ? $"\nнадрезов {wounds.Notches.Count}, глубже всего {Share(Deepest(wounds))}" : "");
                        into.Append(wounds.LimbsGone.Count > 0 ? $"\nбез веток: {wounds.LimbsGone.Count}" : "");
                        into.Append(wounds.Alight > 0 ? "\nгорит" : "");
                    }
                }
                else
                {
                    into.Append("<b>Дерево</b>");
                }
            }
            else if (met.Log)
            {
                into.Append("<b>Бревно</b>");
            }
            else if (met.Stone)
            {
                into.Append("<b>Камень</b>");
            }
            else if (met.Bush)
            {
                into.Append($"<b>Куст</b>\nвысота {UI.Paper.Number(met.Tall)} м");
            }
            else if (Hollows.In(met.At + met.Out * 0.2f))
            {
                into.Append("<b>Стена пещеры</b>");
            }
            else
            {
                var matter = field.Rules.Soil.MatterAt(met.At.x, met.At.z);
                into.Append($"<b>{Matters.Of(matter).Name}</b>");
                var dug = LivingField.Dug(met.At.x, met.At.z);
                into.Append(Mathf.Abs(dug) > 0.02f ? $"\n{(dug < 0 ? "яма" : "насыпь")} {UI.Paper.Number(Mathf.Abs(dug), 2)} м" : "");
                State(into, field.Rules.Soil.StateAt(met.At.x, met.At.z, out var trodden));
                into.Append(trodden > 0.05f ? $"\nистоптано {Share(trodden)}" : "");
                var snow = Seasons.Deep(met.At);
                into.Append(snow > 0.01f ? $"\nснег {snow * 100:0} см" : "");
                var steep = Vector3.Angle(met.Out, Vector3.up);
                into.Append(steep > 8 ? $"\nуклон {steep:0}°" : "");
            }

            return into.Append("\n").Append(far).ToString();
        }

        static float Deepest(TreeWounds wounds)
        {
            var most = 0f;

            foreach (var notch in wounds.Notches)
            {
                most = Mathf.Max(most, notch.Share);
            }

            return most;
        }
    }
}
