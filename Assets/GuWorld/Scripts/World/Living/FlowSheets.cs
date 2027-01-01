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

        struct Corner
        {
            public Vector3 At;
            public Vector4 Water, Run;
            public Color32 Murk;
        }

        sealed class Mark
        {
            public GameObject Object;
            public Mesh Mesh;
            public int Version = -1, Seen;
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

        public FlowSheets(LivingField field, Transform parent)
        {
            this.field = field;
            root = new GameObject("Running water").transform;
            root.SetParent(parent, false);
        }

        public void Update(Flow flow, Vector3 eye)
        {
            if (flow.Sheets.Count == 0 && marks.Count == 0)
            {
                return;
            }

            frame++;
            order.Clear();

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
            mark.Object.SetActive(true);

            return mark;
        }

        /// <summary>The colour of water that carries this, and how far one sees into it, in two metres (Claude/together/design/water-ice-snow.md, 4).</summary>
        static Color32 Murk(Matter of)
        {
            switch (of)
            {
                case Matter.Turf:
                case Matter.Litter:
                case Matter.Soil: return Tint(0x3F3D3A, 0.10f);
                case Matter.Clay:
                case Matter.Rubble: return Tint(0xA07450, 0.08f);
                case Matter.Sand: return Tint(0x8C7F66, 0.16f);
                case Matter.Silt: return Tint(0x5A5648, 0.10f);
                case Matter.Peat: return Tint(0x2B1A10, 0.25f);
                default: return Tint(0x5C6462, 0.30f);
            }
        }

        static Color32 Tint(int seen, float clear)
        {
            // A colour in a mesh is taken as it is: the shader wants it as light.
            Color c = new Color32((byte)(seen >> 16), (byte)(seen >> 8), (byte)seen, 255);
            c = c.linear;
            c.a = clear / 2;

            return c;
        }

        void Shape(Mark mark, Flow flow, Flow.Sheet s)
        {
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
                    c.Water = new Vector4(float.IsNaN(ground[v]) ? -0.02f : y - ground[v], Mathf.Clamp01(white), from != null ? from.Mud[k] : 0, its);
                    c.Run = new Vector4(vx, vz, Mathf.Clamp(sx, -1.2f, 1.2f), Mathf.Clamp(sz, -1.2f, 1.2f));
                    c.Murk = from != null ? Murk(from.Of[k]) : default;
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
