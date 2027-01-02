using System.Collections.Generic;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The water one sees running: a mesh for every square of the rules' water (<see cref="Flow"/>), its corners moved
    /// whenever the water has. At the edge the face goes on under the bank, so the line where it ends is the ground's own.
    /// </summary>
    public sealed class FlowSheets
    {
        const float Near = 105;
        const int N = Flow.Nodes, Side = N + 1, Wide = N + 3;

        /// <summary>A corner as the card reads it: in the very order of `layout` (the colour comes before the numbers, whatever order those are told in).</summary>
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Corner
        {
            public Vector3 At;
            public Color32 Murk;
            public Vector4 Water, Run;
        }

        sealed class Mark
        {
            public GameObject Object;
            public Mesh Mesh;
            public int Version = -1, Seen;
            /// <summary>What its water carries at every corner, mixed (<see cref="Mix"/>): its colour, how muddy it is; when that was last told.</summary>
            public readonly Color32[] Murk = new Color32[Side * Side];
            public readonly float[] Mud = new float[Side * Side];
            public float Mixed;
        }

        readonly LivingField field;
        readonly Transform root;
        readonly Dictionary<long, Mark> marks = new Dictionary<long, Mark>();
        readonly Stack<Mark> spare = new Stack<Mark>();
        readonly List<long> gone = new List<long>();
        readonly List<Flow.Sheet> order = new List<Flow.Sheet>();
        readonly Corner[] corners = new Corner[Side * Side];
        readonly ushort[] faces = new ushort[N * N * 6];
        // The nodes of a square and of one row round it: the ground, the depth, the face.
        readonly float[] ground = new float[Wide * Wide], deep = new float[Wide * Wide], face = new float[Wide * Wide];
        static readonly VertexAttributeDescriptor[] layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        };
        static Material material;
        int frame;

        /// <summary>Where this water is drawn and not the river's own strip (Shaders/Water): the bank that was opened, a dot for each node round the eye.</summary>
        const int MaskSize = 512;
        static readonly int MaskId = Shader.PropertyToID("_GuFlowMap"), MaskAtId = Shader.PropertyToID("_GuFlowAt");
        readonly byte[] dots = new byte[MaskSize * MaskSize];
        Texture2D mask;
        long masked = long.MinValue;
        float look;

        public FlowSheets(LivingField field, Transform parent)
        {
            this.field = field;
            root = new GameObject("Running water").transform;
            root.SetParent(parent, false);
        }

        public void Update(Flow flow, Vector3 eye)
        {
            if (flow.Sheets.Count == 0 && marks.Count == 0 && masked == long.MinValue)
            {
                return;
            }

            frame++;
            order.Clear();
            Mask(flow, eye);

            foreach (var sheet in flow.Sheets.Values)
            {
                float x = flow.CornerOf(sheet.X) + Flow.Side / 2 - eye.x, z = flow.CornerOf(sheet.Z) + Flow.Side / 2 - eye.z;

                if (!sheet.Any || x * x + z * z > Near * Near)
                {
                    continue;
                }

                if (!marks.TryGetValue(Soil.Key(sheet.X, sheet.Z), out var mark))
                {
                    marks[Soil.Key(sheet.X, sheet.Z)] = mark = New();
                }

                mark.Seen = frame;

                if (mark.Version != sheet.Version)
                {
                    order.Add(sheet);
                }
            }

            // Those that have waited longest go first; all of them in two or three frames.
            order.Sort((a, b) => (marks[Soil.Key(a.X, a.Z)].Version - a.Version).CompareTo(marks[Soil.Key(b.X, b.Z)].Version - b.Version));

            for (var i = 0; i < order.Count && i < 12; i++)
            {
                var mark = marks[Soil.Key(order[i].X, order[i].Z)];
                mark.Version = order[i].Version;
                Shape(mark, flow, order[i]);
            }

            gone.Clear();

            foreach (var pair in marks)
            {
                if (pair.Value.Seen != frame)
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

        void Mask(Flow flow, Vector3 eye)
        {
            look -= Time.deltaTime;

            if (look > 0)
            {
                return;
            }

            look = 0.15f;
            // By steps of sixteen metres, so that it is not laid anew at every stride.
            int i0 = Mathf.FloorToInt((eye.x - flow.CornerOf(0)) / 15.625f) * 64 - MaskSize / 2, j0 = Mathf.FloorToInt((eye.z - flow.CornerOf(0)) / 15.625f) * 64 - MaskSize / 2;
            var now = i0 * 7919L + j0 * 104729L;
            var any = false;

            foreach (var sheet in flow.Sheets.Values)
            {
                if (sheet.Dug)
                {
                    any = true;
                    now = now * 31 + sheet.Laid + sheet.X * 13L + sheet.Z * 7L;
                }
            }

            if (now == masked)
            {
                return;
            }

            masked = now;

            if (!any)
            {
                Shader.SetGlobalVector(MaskAtId, Vector4.zero);

                return;
            }

            System.Array.Clear(dots, 0, dots.Length);

            foreach (var sheet in flow.Sheets.Values)
            {
                // (Not by its bank alone: a great river's face reaches twenty metres into the land, and at the bottom of every pit deeper than its water there it was seen, in a square.)
                if (!sheet.Dug)
                {
                    continue;
                }

                int ci = sheet.X * N - i0, cj = sheet.Z * N - j0;

                if (ci <= -N || cj <= -N || ci >= MaskSize || cj >= MaskSize)
                {
                    continue;
                }

                for (var b = Mathf.Max(0, -cj); b < N && cj + b < MaskSize; b++)
                {
                    for (var a = Mathf.Max(0, -ci); a < N && ci + a < MaskSize; a++)
                    {
                        var k = b * N + a;

                        if (sheet.Open[k] && float.IsNaN(sheet.River[k]))
                        {
                            dots[(cj + b) * MaskSize + ci + a] = 255;
                        }
                    }
                }
            }

            if (mask == null)
            {
                mask = new Texture2D(MaskSize, MaskSize, TextureFormat.R8, false, true) { name = "Opened banks", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            }

            mask.SetPixelData(dots, 0);
            mask.Apply(false);
            Shader.SetGlobalTexture(MaskId, mask);
            // A dot's middle lies on its node.
            Shader.SetGlobalVector(MaskAtId, new Vector4(flow.CornerOf(0) + (i0 - 0.5f) * Flow.Step, flow.CornerOf(0) + (j0 - 0.5f) * Flow.Step, 1 / (MaskSize * Flow.Step), 1));
        }

        public void Close()
        {
            Shader.SetGlobalVector(MaskAtId, Vector4.zero);

            if (mask != null)
            {
                Object.Destroy(mask);
            }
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
                material = material != null ? material : new Material(Resources.Load<Shader>("Shaders/Flow")) { name = "Running water" };
                var made = new GameObject("Water");
                made.transform.SetParent(root, false);
                mark = new Mark { Object = made, Mesh = new Mesh { name = "Running water" } };
                mark.Mesh.MarkDynamic();
                mark.Mesh.SetVertexBufferParams(Side * Side, layout);
                mark.Mesh.SetIndexBufferParams(faces.Length, IndexFormat.UInt16);
                made.AddComponent<MeshFilter>().sharedMesh = mark.Mesh;
                var renderer = made.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            mark.Version = -1;
            mark.Mixed = 0;
            mark.Object.SetActive(true);

            return mark;
        }

        /// <summary>The colour of water that carries this, and how far one sees into it, in two metres (Claude/together/design/water-ice-snow.md, 4).</summary>
        static Vector4 Murk(Matter of)
        {
            switch (of)
            {
                case Matter.Turf:
                case Matter.Litter:
                case Matter.Soil: return Tint(0x3F3D3A, 0.10f);
                case Matter.Clay:
                case Matter.Rubble: return Tint(0x8A6E54, 0.08f);
                case Matter.Sand: return Tint(0x8C7F66, 0.16f);
                case Matter.Silt: return Tint(0x5A5648, 0.10f);
                case Matter.Peat: return Tint(0x2B1A10, 0.25f);
                default: return Tint(0x5C6462, 0.30f);
            }
        }

        static Vector4 Tint(int seen, float clear, float share = 0.38f)
        {
            // The colours are told as one sees them under the noon sun, which is twice as bright as what is lit by it; and a mesh takes a colour as it is: the shader wants light.
            Color c = new Color32((byte)(seen >> 16), (byte)(seen >> 8), (byte)seen, 255);
            c = c.linear * share;

            return new Vector4(c.r, c.g, c.b, clear / 2);
        }

        // So many nodes beyond a square's own its water is mixed with, and the square with that rim.
        const int Rim = 4, Broad = Side + 2 * Rim;
        static readonly Vector4[] murks = System.Array.ConvertAll((Matter[])System.Enum.GetValues(typeof(Matter)), Murk);
        /// <summary>The great river's own colour, brown with loess: as light as that river's own face (MountainScene.Water), or what runs out of it into a ditch is grey beside it.</summary>
        static readonly Vector4 loess = Tint(0x6A5C44, 0.36f, 1);
        /// <summary>Of each node its colour by how much it counts; how muddy it is by how deep, how deep, how much it counts.</summary>
        Vector4[] stain = new Vector4[Broad * Broad], load = new Vector4[Broad * Broad], other = new Vector4[Broad * Broad];

        /// <summary>A square's mean over five nodes along one way and then along the other, twice: a soft bell two metres wide.</summary>
        static void Spread(ref Vector4[] of, ref Vector4[] other)
        {
            for (var pass = 0; pass < 4; pass++)
            {
                int along = pass % 2 == 0 ? 1 : Broad, across = pass % 2 == 0 ? Broad : 1;

                for (var line = 0; line < Broad; line++)
                {
                    var from = line * across;
                    var sum = of[from] + of[from + along];

                    for (var i = 0; i < Broad; i++)
                    {
                        sum += i + 2 < Broad ? of[from + (i + 2) * along] : Vector4.zero;
                        other[from + i * along] = sum;
                        sum -= i >= 2 ? of[from + (i - 2) * along] : Vector4.zero;
                    }
                }

                (of, other) = (other, of);
            }
        }

        /// <summary>
        /// What the water of a square carries, mixed with what is round it. Every node knows only the earth it lies on: red over clay, black over soil, and
        /// drawn so a pit's water was a patchwork of squares a hand wide. Water mixes what it carries within a step or two.
        /// </summary>
        void Mix(Mark mark, Flow flow, Flow.Sheet s)
        {
            if (mark.Mixed > 0 && Time.time - mark.Mixed < 0.22f)
            {
                return;
            }

            mark.Mixed = Time.time;
            var some = false;

            for (var oz = -1; oz <= 1; oz++)
            {
                for (var ox = -1; ox <= 1; ox++)
                {
                    var from = ox == 0 && oz == 0 ? s : flow.Of(s.X + ox, s.Z + oz);
                    int i0 = Mathf.Max(0, Rim + ox * N), i1 = Mathf.Min(Broad, Rim + ox * N + N), j0 = Mathf.Max(0, Rim + oz * N), j1 = Mathf.Min(Broad, Rim + oz * N + N);

                    for (var j = j0; j < j1; j++)
                    {
                        for (var i = i0; i < i1; i++)
                        {
                            var v = j * Broad + i;
                            var k = from == null ? 0 : (j - Rim - oz * N) * N + i - Rim - ox * N;
                            var depth = from == null ? 0 : Mathf.Min(from.Deep[k], 0.4f);

                            if (depth <= 0.0008f)
                            {
                                stain[v] = load[v] = Vector4.zero;
                                continue;
                            }

                            var counts = depth * (from.Mud[k] + 0.02f);
                            some |= from.Mud[k] > 0.01f;
                            stain[v] = (from.Mud[k] > 0.5f && Flow.Yellow(from, k) ? loess : murks[(int)from.Of[k]]) * counts;
                            load[v] = new Vector4(from.Mud[k] * depth, depth, counts, 0);
                        }
                    }
                }
            }

            if (!some)
            {
                System.Array.Clear(mark.Mud, 0, mark.Mud.Length);

                return;
            }

            Spread(ref stain, ref other);
            Spread(ref load, ref other);

            for (var j = 0; j < Side; j++)
            {
                for (var i = 0; i < Side; i++)
                {
                    var v = (j + Rim) * Broad + i + Rim;
                    var c = j * Side + i;
                    var at = load[v];
                    mark.Mud[c] = at.y > 1e-5f ? at.x / at.y : 0;
                    var own = at.z > 1e-7f ? stain[v] / at.z : Vector4.zero;
                    // As its root: the darkest of them would be six steps of a byte from black.
                    mark.Murk[c] = new Color(Mathf.Sqrt(own.x), Mathf.Sqrt(own.y), Mathf.Sqrt(own.z), own.w);
                }
            }
        }

        void Shape(Mark mark, Flow flow, Flow.Sheet s)
        {
            Mix(mark, flow, s);
            Flow.Sheet right = flow.Of(s.X + 1, s.Z), left = flow.Of(s.X - 1, s.Z), ahead = flow.Of(s.X, s.Z + 1), behind = flow.Of(s.X, s.Z - 1);
            Flow.Sheet both = flow.Of(s.X + 1, s.Z + 1), rb = flow.Of(s.X + 1, s.Z - 1), la = flow.Of(s.X - 1, s.Z + 1), lb = flow.Of(s.X - 1, s.Z - 1);

            for (var j = -1; j <= N + 1; j++)
            {
                for (var i = -1; i <= N + 1; i++)
                {
                    var from = i < 0 ? j < 0 ? lb : j < N ? left : la : i < N ? j < 0 ? behind : j < N ? s : ahead : j < 0 ? rb : j < N ? right : both;
                    var v = (j + 1) * Wide + i + 1;

                    if (from == null)
                    {
                        ground[v] = float.NaN;
                        deep[v] = 0;
                        continue;
                    }

                    var k = (j + N) % N * N + (i + N) % N;
                    ground[v] = from.Ground[k];
                    deep[v] = from.Deep[k];
                }
            }

            // The face: where it is dry beside water, as high as that, but never over the ground.
            for (var j = 0; j < Wide; j++)
            {
                for (var i = 0; i < Wide; i++)
                {
                    var v = j * Wide + i;

                    if (deep[v] > 0.0008f)
                    {
                        face[v] = ground[v] + deep[v];
                        continue;
                    }

                    var sum = 0f;
                    var n = 0;

                    for (var b = Mathf.Max(0, j - 1); b <= Mathf.Min(Wide - 1, j + 1); b++)
                    {
                        for (var a = Mathf.Max(0, i - 1); a <= Mathf.Min(Wide - 1, i + 1); a++)
                        {
                            var w = b * Wide + a;

                            if (deep[w] > 0.0008f)
                            {
                                sum += ground[w] + deep[w];
                                n++;
                            }
                        }
                    }

                    face[v] = n == 0 ? float.NaN : float.IsNaN(ground[v]) ? sum / n : Mathf.Min(sum / n, ground[v] - 0.004f);
                }
            }

            float low = float.MaxValue, high = float.MinValue, floor = s.Ground[N * N / 2 + N / 2];

            for (var j = 0; j < Side; j++)
            {
                for (var i = 0; i < Side; i++)
                {
                    var v = (j + 1) * Wide + i + 1;
                    var from = i < N ? j < N ? s : ahead : j < N ? right : both;
                    var k = j % N * N + i % N;
                    var y = face[v];
                    ref var c = ref corners[j * Side + i];

                    if (float.IsNaN(y))
                    {
                        c.At = new Vector3(i * Flow.Step, 0, j * Flow.Step);
                        c.Water = new Vector4(-1, 0, 0, 0);
                        c.Run = Vector4.zero;
                        continue;
                    }

                    low = y < low ? y : low;
                    high = y > high ? y : high;
                    float e = face[v + 1], w = face[v - 1], n = face[v + Wide], o = face[v - Wide];
                    float sx = float.IsNaN(e) ? float.IsNaN(w) ? 0 : (y - w) / Flow.Step : float.IsNaN(w) ? (e - y) / Flow.Step : (e - w) / (2 * Flow.Step);
                    float sz = float.IsNaN(n) ? float.IsNaN(o) ? 0 : (y - o) / Flow.Step : float.IsNaN(o) ? (n - y) / Flow.Step : (n - o) / (2 * Flow.Step);
                    var (vx, vz) = from != null ? Flow.Speed(from, k) : (0, 0);
                    var fast = Mathf.Sqrt(vx * vx + vz * vz);
                    var white = 0f;

                    if (from != null && fast > 0.35f)
                    {
                        // White where it runs fast, where it drops, and where fast water comes into slow.
                        var drop = Mathf.Max(0, -(vx * sx + vz * sz) / fast);
                        white = Mathf.InverseLerp(0.9f, 2.4f, fast) * 0.7f + Mathf.InverseLerp(0.3f, 0.9f, drop) * Mathf.InverseLerp(0.35f, 1, fast);
                        var (nx, nz) = Flow.SpeedOf(flow, from, k, vx, vz);
                        white += Mathf.InverseLerp(0.4f, 1.3f, fast - Mathf.Sqrt(nx * nx + nz * nz));
                    }

                    var river = from != null && !float.IsNaN(from.River[k]);
                    var its = river || from != null && !from.Open[k] && deep[v] <= 0 && from.Shore ? 0 : 1;
                    c.At = new Vector3(i * Flow.Step, y - floor, j * Flow.Step);
                    c.Water = new Vector4(float.IsNaN(ground[v]) ? -0.02f : y - ground[v], Mathf.Clamp01(white), mark.Mud[j * Side + i], its);
                    c.Run = new Vector4(vx, vz, Mathf.Clamp(sx, -1.2f, 1.2f), Mathf.Clamp(sz, -1.2f, 1.2f));
                    c.Murk = mark.Murk[j * Side + i];
                }
            }

            var count = 0;

            for (var j = 0; j < N; j++)
            {
                for (var i = 0; i < N; i++)
                {
                    int a = j * Side + i, b = a + 1, c = a + Side, d = c + 1;
                    // A river's own squares it draws itself; a square is laid where there is any other water, and no corner is missing.
                    var wet = corners[a].Water.x > 0 && corners[a].Water.w > 0 || corners[b].Water.x > 0 && corners[b].Water.w > 0 || corners[c].Water.x > 0 && corners[c].Water.w > 0 || corners[d].Water.x > 0 && corners[d].Water.w > 0;

                    if (!wet || corners[a].Water.x <= -1 || corners[b].Water.x <= -1 || corners[c].Water.x <= -1 || corners[d].Water.x <= -1)
                    {
                        continue;
                    }

                    faces[count++] = (ushort)a; faces[count++] = (ushort)c; faces[count++] = (ushort)d;
                    faces[count++] = (ushort)a; faces[count++] = (ushort)d; faces[count++] = (ushort)b;
                }
            }

            const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
            mark.Object.transform.position = new Vector3(flow.CornerOf(s.X), floor, flow.CornerOf(s.Z));
            mark.Mesh.SetVertexBufferData(corners, 0, 0, corners.Length, 0, quiet);
            mark.Mesh.SetIndexBufferData(faces, 0, 0, count, quiet);
            mark.Mesh.subMeshCount = 1;
            mark.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, count), quiet);
            low = low > high ? 0 : low;
            mark.Mesh.bounds = new Bounds(new Vector3(Flow.Side / 2, (low + high) / 2 - floor, Flow.Side / 2), new Vector3(Flow.Side + 1, Mathf.Max(0.2f, high - low + 0.2f), Flow.Side + 1));
        }
    }
}
