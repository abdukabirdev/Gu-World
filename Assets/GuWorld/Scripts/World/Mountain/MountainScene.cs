using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using UnityEngine;
using UnityEngine.Rendering;
using Climate = GuWorld.Core.Living.Climate;

namespace GuWorld.World
{
    /// <summary>
    /// The bare mountain as it is seen beyond the terrain's tiles (<see cref="Massif"/>): the whole of its square in pieces
    /// of a kilometre, finer near and coarser far, the land and the ranges round it to thirty-six kilometres; its rivers,
    /// the great fall with its spray, the pool, the black marsh and the great river that flows on past the map's edge.
    /// Everything of the ground wears one face (Shaders/Mountain.hlsl), whose pictures are set here.
    /// </summary>
    public sealed class MountainScene : MonoBehaviour
    {
        const int Side = 16, Fine = 64;
        const float Piece = 1000;

        sealed class Chunk
        {
            public Vector2 Centre;
            public float[] Heights;
            public readonly Mesh[] Meshes = new Mesh[3];
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public int Level = -1;
            public bool Holed;
        }

        sealed class Reach
        {
            public Vector2 Centre;
            public float Far;
            public MeshRenderer Renderer;
            /// <summary>How it stands by the time of the year: as the great river does (1), as a brook (0), between the two near a brook's mouth (of each corner its own); below nought: always the same.</summary>
            public float Great = -1;
            public float[] Nears;
            public Mesh Mesh;
            public Vector3[] At;
        }

        static MountainScene instance;
        readonly Chunk[] chunks = new Chunk[Side * Side];
        readonly List<Reach> waters = new List<Reach>();
        Material whole, holed;
        float wait;

        // ------------------------------------------------------------------ What is worked out beforehand, off the main thread

        /// <summary>The far land's heights, its slopes as a picture and the clouds' noise: worked out while the loading screen shows.</summary>
        public sealed class Work
        {
            public float[][] Heights;
            public byte[] Lies, Clouds;
            /// <summary>How the land lies at large: how level, how hollow (<see cref="MountainScene.Form"/>).</summary>
            public byte[] Form;
            /// <summary>The heights its own shadow is thrown by (MountainShade).</summary>
            public float[] Tall;
        }

        const int LieSize = 2048, CloudSize = 256;

        public static Work Prepare()
        {
            var work = new Work { Heights = new float[Side * Side][], Lies = new byte[LieSize * LieSize * 2], Clouds = new byte[CloudSize * CloudSize] };
            var few = new ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(2, System.Environment.ProcessorCount - 4) };

            Parallel.For(0, Side * Side, few, n =>
            {
                var x0 = -Massif.Half + n % Side * Piece;
                var z0 = -Massif.Half + n / Side * Piece;
                var heights = new float[(Fine + 1) * (Fine + 1)];

                for (var j = 0; j <= Fine; j++)
                {
                    for (var i = 0; i <= Fine; i++)
                    {
                        heights[j * (Fine + 1) + i] = Massif.Smooth(x0 + i * Piece / Fine, z0 + j * Piece / Fine);
                    }
                }

                work.Heights[n] = heights;
            });

            // The slopes of the near relief too, so that far rock has its ribs in the light.
            const float dot = Massif.Half * 2 / LieSize;
            var land = new float[(LieSize + 2) * (LieSize + 2)];

            Parallel.For(0, LieSize + 2, few, j =>
            {
                for (var i = 0; i < LieSize + 2; i++)
                {
                    land[j * (LieSize + 2) + i] = Massif.Relief(-Massif.Half + (i - 0.5f) * dot, -Massif.Half + (j - 0.5f) * dot);
                }
            });

            Parallel.For(0, LieSize, few, j =>
            {
                for (var i = 0; i < LieSize; i++)
                {
                    var at = (j + 1) * (LieSize + 2) + i + 1;
                    work.Lies[(j * LieSize + i) * 2] = Packed((land[at + 1] - land[at - 1]) / (2 * dot));
                    work.Lies[(j * LieSize + i) * 2 + 1] = Packed((land[at + LieSize + 2] - land[at - LieSize - 2]) / (2 * dot));
                }
            });

            work.Tall = MountainShade.Heights(few);
            work.Form = Form(work.Tall, few);

            // Clouds: soft noise in five sizes that joins itself at the edges, stretched to fill 0–1.
            var values = new float[CloudSize * CloudSize];
            float low = 1, high = 0;

            for (var j = 0; j < CloudSize; j++)
            {
                for (var i = 0; i < CloudSize; i++)
                {
                    float sum = 0, weight = 0.5f;

                    for (var o = 0; o < 6; o++)
                    {
                        sum += weight * Joined(i / (float)CloudSize, j / (float)CloudSize, 4 << o, 91 + o);
                        weight *= 0.55f;
                    }

                    values[j * CloudSize + i] = sum;
                    low = Mathf.Min(low, sum);
                    high = Mathf.Max(high, sum);
                }
            }

            for (var i = 0; i < values.Length; i++)
            {
                work.Clouds[i] = (byte)(255 * (values[i] - low) / (high - low));
            }

            return work;
        }

        /// <summary>
        /// How the land lies at large, by the heights of the smooth mountain: how level it is (the cosine of its slope), how hollow (a half: neither a
        /// hollow nor a rib; against the ground some fifty metres round). The snow lies by it (GuSnowLand).
        /// </summary>
        static byte[] Form(float[] tall, ParallelOptions few)
        {
            var size = Mathf.RoundToInt(Mathf.Sqrt(tall.Length));
            var cell = Massif.Half * 2 / size;
            var made = new byte[size * size * 2];

            Parallel.For(0, size, few, j =>
            {
                for (var i = 0; i < size; i++)
                {
                    float At(int di, int dj) => tall[Mathf.Clamp(j + dj, 0, size - 1) * size + Mathf.Clamp(i + di, 0, size - 1)];

                    float east = (At(1, 0) - At(-1, 0)) / (2 * cell), north = (At(0, 1) - At(0, -1)) / (2 * cell);
                    var here = At(0, 0);
                    var round = (At(3, 0) + At(-3, 0) + At(0, 3) + At(0, -3) + At(2, 2) + At(-2, 2) + At(2, -2) + At(-2, -2)) / 8;
                    var k = (j * size + i) * 2;
                    made[k] = (byte)(255 / Mathf.Sqrt(1 + east * east + north * north));
                    made[k + 1] = (byte)Mathf.Clamp(128 + (round - here) * 9, 0, 255);
                }
            });

            return made;
        }

        /// <summary>A slope as a byte: fine near level, coarse on the walls (Mountain.hlsl unpacks it).</summary>
        static byte Packed(float rise)
        {
            var r = Mathf.Clamp(rise / 3, -1, 1);

            return (byte)Mathf.Clamp(Mathf.RoundToInt((Mathf.Sign(r) * Mathf.Sqrt(Mathf.Abs(r)) * 0.5f + 0.5f) * 255), 0, 255);
        }

        static float Joined(float u, float v, int size, int seed)
        {
            float x = u * size, y = v * size;
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
            float a = x - i, b = y - j;
            a = a * a * (3 - 2 * a);
            b = b * b * (3 - 2 * b);
            float At(int p, int q) => Noise.Hash01(p % size, q % size, seed);

            return Mathf.Lerp(Mathf.Lerp(At(i, j), At(i + 1, j), a), Mathf.Lerp(At(i, j + 1), At(i + 1, j + 1), a), b);
        }

        // ------------------------------------------------------------------ Making it

        static readonly string[] faces = { "ground_grass", "ground_floor", "ground_rock", "ground_scree", "ground_moss", "ground_soil", "ground_mud" };
        static readonly string[] bumps = { "ground_moss_n", "ground_soil_n", "ground_rock_n", "ground_scree_n" };

        public static MountainScene Make(Transform parent, WorldPlan plan, Work work)
        {
            var root = new GameObject("Mountain");
            root.transform.SetParent(parent, false);
            var scene = root.AddComponent<MountainScene>();
            instance = scene;
            scene.Dress(work);
            scene.Land(work);
            scene.Ring();
            scene.Water(plan);
            DenScene.Make(root.transform);
            MountainShade.Make(root.transform, work.Tall);

            return scene;
        }

        void Dress(Work work)
        {
            // Where the peat is black, and where the great fall's spray keeps all wet (Mountain.hlsl).
            Shader.SetGlobalVector("_GuMarsh", new Vector4(Massif.MarshAt.X, Massif.MarshAt.Z, 1 / Massif.MarshHalfX, 1 / Massif.MarshHalfZ));
            Spray(false);

            Texture2D Take(string name)
            {
                var picture = Resources.Load<Texture2D>("Mountain/" + name);

                if (picture == null)
                {
                    Debug.LogError("GU World: no picture Mountain/" + name);

                    return Texture2D.grayTexture;
                }

                picture.anisoLevel = Quality.Level >= 2 ? 8 : Quality.Level == 1 ? 4 : 2;
                picture.filterMode = FilterMode.Trilinear;

                return picture;
            }

            for (var i = 0; i < faces.Length; i++)
            {
                Shader.SetGlobalTexture("_GuM" + i, Take(faces[i]));
            }

            for (var i = 0; i < bumps.Length; i++)
            {
                Shader.SetGlobalTexture("_GuN" + i, Take(bumps[i]));
            }

            var land = Take("land");
            land.wrapMode = TextureWrapMode.Clamp;
            Shader.SetGlobalTexture("_GuLand", land);
            var year = Take("land_year");
            year.wrapMode = TextureWrapMode.Clamp;
            Shader.SetGlobalTexture("_GuLandYear", year);
            var lies = new Texture2D(LieSize, LieSize, TextureFormat.RG16, true, true) { name = "The mountain's slopes", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
            lies.SetPixelData(work.Lies, 0);
            lies.Apply(true, true);
            Shader.SetGlobalTexture("_GuLandLie", lies);
            var wide = Mathf.RoundToInt(Mathf.Sqrt(work.Form.Length / 2));
            var form = new Texture2D(wide, wide, TextureFormat.RG16, false, true) { name = "How the land lies at large", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            form.SetPixelData(work.Form, 0);
            form.Apply(false, true);
            Shader.SetGlobalTexture("_GuLandForm", form);
            var clouds = new Texture2D(CloudSize, CloudSize, TextureFormat.R8, true, true) { name = "Clouds", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            clouds.SetPixelData(work.Clouds, 0);
            clouds.Apply(true, true);
            Shader.SetGlobalTexture("_GuClouds", clouds);
        }

        void Land(Work work)
        {
            var shader = Resources.Load<Shader>("Shaders/MountainFar");
            whole = new Material(shader) { name = "The far mountain" };
            holed = new Material(shader) { name = "The far mountain, cut away near" };
            holed.EnableKeyword("GU_HOLE");
            var root = new GameObject("Far land").transform;
            root.SetParent(transform, false);

            for (var n = 0; n < chunks.Length; n++)
            {
                var made = new GameObject($"Far land {n % Side},{n / Side}");
                made.transform.SetParent(root, false);
                made.transform.position = new Vector3(-Massif.Half + n % Side * Piece, 0, -Massif.Half + n / Side * Piece);
                var chunk = new Chunk { Centre = new Vector2(made.transform.position.x + Piece / 2, made.transform.position.z + Piece / 2), Heights = work.Heights[n], Filter = made.AddComponent<MeshFilter>(), Renderer = made.AddComponent<MeshRenderer>() };
                Plain(chunk.Renderer, whole);
                chunks[n] = chunk;
            }
        }

        static void Plain(MeshRenderer renderer, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>A piece of the land with a curtain hanging from its edges, so that no light comes through between a fine piece and a coarse one.</summary>
        static Mesh Sheet(float[] heights, int step)
        {
            var side = Fine / step;
            var wide = side + 1;
            var corners = new Vector3[wide * wide + wide * 4];

            for (var j = 0; j < wide; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    corners[j * wide + i] = new Vector3(i * Piece / side, heights[j * step * (Fine + 1) + i * step], j * Piece / side);
                }
            }

            var faces = new List<int>(side * side * 6 + side * 24);

            for (var j = 0; j < side; j++)
            {
                for (var i = 0; i < side; i++)
                {
                    var v = j * wide + i;
                    faces.AddRange(new[] { v, v + wide, v + wide + 1, v, v + wide + 1, v + 1 });
                }
            }

            var drop = 6 + Piece / side * 0.6f;

            for (var e = 0; e < 4; e++)
            {
                for (var k = 0; k < wide; k++)
                {
                    var from = Edge(e, k);
                    corners[wide * wide + e * wide + k] = corners[from] + Vector3.down * drop;

                    if (k < side)
                    {
                        int a = from, b = Edge(e, k + 1), c = wide * wide + e * wide + k;
                        faces.AddRange(new[] { a, b, c + 1, a, c + 1, c });
                    }
                }
            }

            int Edge(int e, int k) => e == 0 ? k : e == 1 ? side * wide + k : e == 2 ? k * wide : k * wide + side;
            var mesh = new Mesh { name = "Far land" };
            mesh.vertices = corners;
            mesh.SetTriangles(faces, 0, true);
            mesh.UploadMeshData(true);

            return mesh;
        }

        /// <summary>The land round the square and the ranges beyond, each sheet without the part a finer one covers.</summary>
        void Ring()
        {
            var material = new Material(whole) { name = "The land round the mountain" };
            material.DisableKeyword("GU_HOLE");
            material.EnableKeyword("GU_RING");
            var inner = Massif.Half;
            var root = new GameObject("The land round").transform;
            root.SetParent(transform, false);

            foreach (var ring in Massif.Rings())
            {
                // In sixteen pieces, so that what lies behind is not drawn.
                const int parts = 4;
                var cells = ring.N - 1;

                for (var q = 0; q < parts * parts; q++)
                {
                    int i0 = q % parts * cells / parts, i1 = (q % parts + 1) * cells / parts, j0 = q / parts * cells / parts, j1 = (q / parts + 1) * cells / parts;
                    var wide = i1 - i0 + 1;
                    var corners = new Vector3[wide * (j1 - j0 + 1)];
                    var normals = new Vector3[corners.Length];
                    var colours = new Color[corners.Length];
                    var faces = new List<int>();

                    for (var j = j0; j <= j1; j++)
                    {
                        for (var i = i0; i <= i1; i++)
                        {
                            float x = -ring.Half + i * ring.Cell, z = -ring.Half + j * ring.Cell;
                            var at = j * ring.N + i;
                            var v = (j - j0) * wide + i - i0;
                            // Under the finer sheet's edge the coarser one goes down a little.
                            var under = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) < inner - 1 ? ring.Cell * 0.12f : 0;
                            corners[v] = new Vector3(x, ring.Heights[at] - under, z);
                            float H(int di, int dj) => ring.Heights[Mathf.Clamp(j + dj, 0, cells) * ring.N + Mathf.Clamp(i + di, 0, cells)];
                            normals[v] = new Vector3(H(-1, 0) - H(1, 0), 2 * ring.Cell, H(0, -1) - H(0, 1)).normalized;
                            colours[v] = new Color(Linear(ring.R[at]), Linear(ring.G[at]), Linear(ring.B[at]), 1);

                            if (i < i1 && j < j1 && (Mathf.Max(Mathf.Abs(x), Mathf.Abs(x + ring.Cell)) > inner + 0.5f || Mathf.Max(Mathf.Abs(z), Mathf.Abs(z + ring.Cell)) > inner + 0.5f))
                            {
                                faces.AddRange(new[] { v, v + wide, v + wide + 1, v, v + wide + 1, v + 1 });
                            }
                        }
                    }

                    if (faces.Count == 0)
                    {
                        continue;
                    }

                    var mesh = new Mesh { name = $"Land round {ring.Cell:0} m {q}" };
                    mesh.vertices = corners;
                    mesh.normals = normals;
                    mesh.colors = colours;
                    mesh.SetTriangles(faces, 0, true);
                    mesh.UploadMeshData(true);
                    Plain(Models.Part(mesh.name, root, mesh, material, Vector3.zero, Vector3.one).GetComponent<MeshRenderer>(), material);
                }

                inner = ring.Half;
            }
        }

        static float Linear(byte c) => Mathf.GammaToLinearSpace(c / 255f);

        // ------------------------------------------------------------------ Water

        static Material Of(Shader shader, string name, Color deep, Color shallow, float clarity, float flow, float waves, float least, float rapids)
        {
            var material = new Material(shader) { name = name };
            material.SetColor("_Deep", deep);
            material.SetColor("_Shallow", shallow);
            material.SetFloat("_Clarity", clarity);
            material.SetFloat("_FlowSpeed", flow);
            material.SetFloat("_WaveStrength", waves);
            material.SetFloat("_Opacity", least);
            material.SetFloat("_FoamRapids", rapids);
            // The brooks are shallow: a band as wide as in the great rivers would lie over all of them.
            material.SetFloat("_FoamShore", 0.14f);

            return material;
        }

        void Water(WorldPlan plan)
        {
            var shader = Shader.Find("GuWorld/Water");

            if (shader == null)
            {
                Debug.LogError("GU World: no water shader");

                return;
            }

            var root = new GameObject("Water").transform;
            root.SetParent(transform, false);
            Shader.SetGlobalTexture("_GuFoamMap", Resources.Load<Texture2D>("Ground/foam"));
            var clear = Of(shader, "Mountain water", new Color(0.02f, 0.10f, 0.11f), new Color(0.12f, 0.29f, 0.26f), 1.9f, 1.8f, 0.16f, 0.12f, 1.3f);
            clear.SetFloat("_Sparks", 0.119f);
            // The river at the foot carries the yellow loess of its upper lands.
            var muddy = Of(shader, "Muddy water", new Color(0.20f, 0.138f, 0.050f), new Color(0.37f, 0.27f, 0.11f), 0.5f, 1.1f, 0.08f, 0.88f, 0.5f);
            muddy.SetColor("_MirrorTint", new Color(0.94f, 0.86f, 0.70f));
            muddy.SetFloat("_Muddy", 1);
            var still = Of(shader, "The pool's water", new Color(0.015f, 0.075f, 0.085f), new Color(0.10f, 0.26f, 0.23f), 2.6f, 0.5f, 0.06f, 0.5f, 0);
            still.SetFloat("_Sparks", 0.069f);
            var black = Of(shader, "Black water", new Color(0.0040f, 0.0040f, 0.0046f), new Color(0.0130f, 0.0112f, 0.0100f), 0.30f, 0.05f, 0.02f, 0.94f, 0);
            // Still and nearly black: no wind comes down between the reeds. Flat to the eye it is a mirror of the sky; a violet film lies on it here and there, duckweed along the peat.
            black.SetFloat("_Ripples", 0.05f);
            black.SetFloat("_Sparks", 0.038f);
            black.SetFloat("_Mirror", 0.66f);
            black.SetColor("_MirrorTint", new Color(0.86f, 0.88f, 0.90f));
            black.SetColor("_Film", new Color(0.87f, 0.84f, 0.93f));
            black.SetColor("_WeedTint", new Color(0.070f, 0.105f, 0.022f));
            black.SetFloat("_Weed", 1);
            black.SetTexture("_WeedMap", Resources.Load<Texture2D>("Ground/duckweed"));

            (loess, brooks) = (muddy, clear);

            foreach (var river in plan.Waters.Rivers)
            {
                const int piece = 50;
                var great = river.Def.Id == Massif.Great;
                var mouth = great ? null : Mouth(plan, river);

                for (var from = 0; from < river.Points.Count - 1; from += piece)
                {
                    var to = Mathf.Min(from + piece + 1, river.Points.Count);
                    var data = Shapes.River(river.Points, river.Levels, river.Widths, from, to);
                    var mesh3 = Meshes.From(data, river.Def.Id + " " + from);
                    var part = Models.Part(river.Def.Name, root, mesh3, great ? muddy : clear, Vector3.zero, Vector3.one);
                    var renderer = part.GetComponent<MeshRenderer>();
                    Plain(renderer, great ? muddy : clear);
                    var middle = river.Points[Mathf.Min(from + piece / 2, river.Points.Count - 1)];
                    var reach = new Reach { Centre = new Vector2(middle.X, middle.Z), Far = great ? 2600 : 620, Renderer = renderer, Great = great ? 1 : 0 };

                    if (mouth != null && mouth[to - 1] > 0)
                    {
                        reach.Mesh = mesh3;
                        reach.At = mesh3.vertices;
                        reach.Nears = new float[reach.At.Length];
                        var across = reach.At.Length / (to - from);

                        for (var v = 0; v < reach.Nears.Length; v++)
                        {
                            reach.Nears[v] = mouth[Mathf.Min(from + v / across, to - 1)];
                        }
                    }

                    waters.Add(reach);
                }
            }

            foreach (var pool in plan.Waters.Pools)
            {
                var part = Models.Part("Pool", root, Meshes.From(Shapes.Pool(pool.Radius + 3, 64), "Pool"), still, new Vector3(pool.At.X, pool.Level, pool.At.Z), Vector3.one);
                Plain(part.GetComponent<MeshRenderer>(), still);
                pools.Add((part.transform, pool.Level));
                Rim(still, pool, plan);
                // The river that runs out of it takes over at its edge.
                clear.SetTexture("_Rim", still.GetTexture("_Rim"));
                clear.SetVector("_FallWay", still.GetVector("_FallWay"));
                clear.SetVector("_PoolAt", new Vector4(pool.At.X, pool.At.Z, pool.Radius + 3, 2));
            }

            Marsh(root, black);
            Fall(root, plan);

            // The great river goes on beyond the map's edge.
            Massif.Sheet("sea", "QMS1", out var corners, out _, out _, out var quads);
            var data2 = new MeshData();

            for (var i = 0; i < corners.Length / 3; i++)
            {
                data2.Vertex(corners[i * 3], corners[i * 3 + 2], corners[i * 3 + 1], corners[i * 3] * 0.02f, corners[i * 3 + 1] * 0.02f, 1, 1, 1);
                data2.SetNormal(i, 0, 1, 0);
            }

            for (var i = 0; i < quads.Length; i += 4)
            {
                data2.Triangles.AddRange(new[] { quads[i], quads[i + 2], quads[i + 1], quads[i], quads[i + 3], quads[i + 2] });
            }

            var ringed = new Material(whole) { name = "The river beyond" };
            ringed.EnableKeyword("GU_RING");
            var mesh = Meshes.From(data2, "The river beyond");
            var tint = new Color[mesh.vertexCount];

            for (var i = 0; i < tint.Length; i++)
            {
                tint[i] = new Color(0.190f, 0.140f, 0.066f, 1);
            }

            mesh.colors = tint;
            Plain(Models.Part("The river beyond", root, mesh, ringed, Vector3.up * 0.4f, Vector3.one).GetComponent<MeshRenderer>(), ringed);
        }

        Material loess, brooks, cascade;
        readonly List<(Transform part, float level)> pools = new List<(Transform, float)>();
        Vector4 stands = new Vector4(-9, 0, 0, 0);

        /// <summary>Of a brook that runs out into the great river: by how much each of its points stands as that one does, 1 at the mouth and none ninety metres up from it.</summary>
        static float[] Mouth(WorldPlan plan, Waters.River brook)
        {
            var end = brook.Points[brook.Points.Count - 1];

            foreach (var river in plan.Waters.Rivers)
            {
                if (river.Def.Id != Massif.Great)
                {
                    continue;
                }

                for (var i = 0; i < river.Points.Count; i++)
                {
                    if (Vec2.Distance(river.Points[i], end) > river.Widths[i] * 0.5f + 12)
                    {
                        continue;
                    }

                    var of = new float[brook.Points.Count];
                    var up = 0f;

                    for (var p = brook.Points.Count - 1; p >= 0 && up < 90; p--)
                    {
                        of[p] = Mathf.SmoothStep(1, 0, up / 90);
                        up += p > 0 ? Vec2.Distance(brook.Points[p], brook.Points[p - 1]) : 0;
                    }

                    return of;
                }
            }

            return null;
        }

        /// <summary>The waters by the time of the year (Climate.River, Brook, Waterfall): in spring high and thick with loess, clear in autumn, in winter low, with the pebbles bare along them and half the fall.</summary>
        void Year()
        {
            var d = Seasons.D;
            var now = new Vector4(Seasons.River, Seasons.Brook, Climate.Waterfall(d), 0);

            if ((now - stands).sqrMagnitude < 0.0001f)
            {
                return;
            }

            stands = now;

            foreach (var water in waters)
            {
                if (water.Great < 0 || water.Renderer == null)
                {
                    continue;
                }

                if (water.Nears == null)
                {
                    water.Renderer.transform.localPosition = Vector3.up * Mathf.Lerp(now.y, now.x, water.Great);
                    continue;
                }

                var at = (Vector3[])water.At.Clone();

                for (var v = 0; v < at.Length; v++)
                {
                    at[v].y += Mathf.Lerp(now.y, now.x, water.Nears[v]);
                }

                water.Mesh.vertices = at;
                water.Mesh.RecalculateBounds();
            }

            foreach (var (part, level) in pools)
            {
                part.localPosition = new Vector3(part.localPosition.x, level + now.y, part.localPosition.z);
            }

            if (loess != null)
            {
                // Spring's river brings the soil down with it, autumn's is the clearest of the year.
                loess.SetFloat("_Opacity", Climate.Turning(d, 0.95f, 0.88f, 0.78f, 0.82f));
                loess.SetFloat("_Clarity", Climate.Turning(d, 0.38f, 0.5f, 0.75f, 0.65f));
                loess.SetFloat("_FoamShore", Climate.Turning(d, 0.26f, 0.14f, 0.10f, 0.08f));
                brooks.SetFloat("_FoamRapids", Climate.Turning(d, 1.6f, 1.3f, 1.15f, 1));
            }

            if (cascade != null)
            {
                cascade.SetFloat("_Much", now.z);
            }
        }

        /// <summary>One level sheet over the marsh, within its rim: the water shows wherever the land is lower. Its edge goes down into the rim.</summary>
        void Marsh(Transform root, Material material)
        {
            const float cell = 7;
            var n = Mathf.CeilToInt(2 * Massif.MarshReach / cell);
            var half = n * cell / 2;
            var data = new MeshData();

            for (var j = 0; j < n; j++)
            {
                for (var i = 0; i < n; i++)
                {
                    float x = -half + i * cell, z = -half + j * cell;
                    var within = false;

                    for (var k = 0; k < 4; k++)
                    {
                        within |= Massif.InMarsh(Massif.MarshAt.X + x + k % 2 * cell, Massif.MarshAt.Z + z + k / 2 * cell);
                    }

                    if (!within)
                    {
                        continue;
                    }

                    var low = float.MaxValue;

                    for (var k = 0; k < 9; k++)
                    {
                        low = Mathf.Min(low, Massif.Relief(Massif.MarshAt.X + x + k % 3 * cell / 2, Massif.MarshAt.Z + z + k / 3 * cell / 2));
                    }

                    if (low > Massif.MarshLevel + 0.1f)
                    {
                        continue;
                    }

                    var a = data.VertexCount;

                    for (var k = 0; k < 4; k++)
                    {
                        float px = x + (k == 1 || k == 2 ? cell : 0), pz = z + (k >= 2 ? cell : 0);
                        data.Vertex(px, Massif.InMarsh(Massif.MarshAt.X + px, Massif.MarshAt.Z + pz) ? 0 : -3, pz, 0.5f, pz * 0.05f, 1, 1, 1);
                        data.SetNormal(a + k, 0, 1, 0);
                    }

                    data.Triangles.AddRange(new[] { a, a + 3, a + 2, a, a + 2, a + 1 });
                }
            }

            var part = Models.Part("The black marsh", root, Meshes.From(data, "The black marsh"), material, new Vector3(Massif.MarshAt.X, Massif.MarshLevel, Massif.MarshAt.Z), Vector3.one);
            Plain(part.GetComponent<MeshRenderer>(), material);
            waters.Add(new Reach { Centre = new Vector2(Massif.MarshAt.X, Massif.MarshAt.Z), Far = 2200, Renderer = part.GetComponent<MeshRenderer>() });
        }

        void Fall(Transform root, WorldPlan plan)
        {
            Massif.Fall((x, z) => plan.Land.Height(x, z), out var corners, out var uv, out var colours, out var quads);
            var count = corners.Length / 3;
            var wide = colours.Length / Mathf.Max(1, count);
            var at = new Vector3[count];
            var on = new Vector2[count];
            var tint = new Color[count];

            for (var i = 0; i < count; i++)
            {
                at[i] = new Vector3(corners[i * 3], corners[i * 3 + 2], corners[i * 3 + 1]);
                on[i] = new Vector2(uv[i * 2], uv[i * 2 + 1]);
                tint[i] = new Color(colours[i * wide], colours[i * wide + 1], colours[i * wide + 2], wide > 3 ? colours[i * wide + 3] : 0);
            }

            var faces = new int[quads.Length / 4 * 6];

            for (int i = 0, f = 0; i < quads.Length; i += 4)
            {
                faces[f++] = quads[i]; faces[f++] = quads[i + 2]; faces[f++] = quads[i + 1];
                faces[f++] = quads[i]; faces[f++] = quads[i + 3]; faces[f++] = quads[i + 2];
            }

            var mesh = new Mesh { name = "The great fall" };
            mesh.vertices = at;
            mesh.uv = on;
            mesh.colors = tint;
            mesh.triangles = faces;
            mesh.RecalculateBounds();
            var material = new Material(Resources.Load<Shader>("Shaders/Cascade")) { name = "The great fall" };
            cascade = material;
            Plain(Models.Part("The great fall", root, mesh, material, Vector3.zero, Vector3.one).GetComponent<MeshRenderer>(), material);

            // Where the water comes down now that it hangs clear of the wall.
            var foot = Vector3.zero;
            var low = 0;

            for (var i = 0; i < count; i++)
            {
                if (tint[i].r > 0.97f)
                {
                    foot += at[i];
                    low++;
                }
            }

            foreach (var made in plan.Waters.Falls)
            {
                var fall = made;

                if (low > 0)
                {
                    fall.Foot = new Vec2(foot.x / low, foot.z / low);
                }

                Places.Spray(root, fall);
                Mist(root, fall);
            }

            // The drops shine by no light of their own: they are as bright as the day is (Light).
            vapour = new Material(Models.Glow(Color.white, false)) { name = "Mist and spray" };
            // The clouds end softly at the wall and at the water.
            vapour.SetFloat("_Soft", 4);
            vapour.SetFloat("_Near", 2.5f);

            foreach (var cloud in root.GetComponentsInChildren<ParticleSystemRenderer>())
            {
                cloud.sharedMaterial = vapour;
            }
        }

        Material vapour;
        static readonly int TintId = Shader.PropertyToID("_BaseColor");

        /// <summary>The mist of the fall is lit by the sky, and by the sun where the mountain does not stand before it.</summary>
        void Light()
        {
            var lamp = RenderSettings.sun;

            if (vapour == null || lamp == null)
            {
                return;
            }

            var sky = RenderSettings.ambientSkyColor;
            var lit = sky * 0.95f + lamp.color * (lamp.intensity * 0.09f);
            vapour.SetColor(TintId, new Color(Mathf.Min(1, lit.r), Mathf.Min(1, lit.g), Mathf.Min(1, lit.b), 1));
        }

        /// <summary>What a pool mirrors: how high the land stands round it by 64 ways from its middle, and where the fall comes down.</summary>
        static void Rim(Material water, Waters.Pool pool, WorldPlan plan)
        {
            const int ways = 64;
            var picture = new Texture2D(ways, 1, TextureFormat.RHalf, false, true) { name = "Round the pool", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var stands = new Color[ways];

            for (var i = 0; i < ways; i++)
            {
                var way = (i + 0.5f) / ways * Mathf.PI * 2;
                var most = 0f;

                for (var r = pool.Radius + 4; r < 1500; r *= 1.07f)
                {
                    most = Mathf.Max(most, (Massif.Smooth(pool.At.X + Mathf.Sin(way) * r, pool.At.Z + Mathf.Cos(way) * r) - pool.Level) / r);
                }

                stands[i] = new Color(Mathf.Clamp01(most / 4), 0, 0, 1);
            }

            picture.SetPixels(stands);
            picture.Apply(false, true);
            water.SetTexture("_Rim", picture);
            water.SetVector("_PoolAt", new Vector4(pool.At.X, pool.At.Z, pool.Radius + 3, 1));
            water.SetVector("_FallWay", new Vector4(0, 0, 0, pool.Level));

            foreach (var fall in plan.Waters.Falls)
            {
                var to = new Vector2(fall.Foot.X - pool.At.X, fall.Foot.Z - pool.At.Z);

                if (to.magnitude < pool.Radius * 2)
                {
                    water.SetVector("_FallWay", new Vector4(Mathf.Atan2(to.x, to.y) / (Mathf.PI * 2), fall.Width * 0.5f / Mathf.Max(10, pool.Radius) / (Mathf.PI * 2), (fall.Top - fall.Bottom) / Mathf.Max(10, pool.Radius), pool.Level));
                }
            }
        }

        /// <summary>What a hundred metres of falling water throw up at the foot: slow clouds that climb the wall and drift out over the pool.</summary>
        static void Mist(Transform root, Waters.Fall fall)
        {
            var mist = new GameObject("Mist of the great fall");
            mist.transform.SetParent(root, false);
            mist.transform.position = new Vector3(fall.Foot.X, fall.Bottom + 1.5f, fall.Foot.Z);
            var away = new Vector3(fall.Foot.X - fall.Lip.X, 0, fall.Foot.Z - fall.Lip.Z);
            mist.transform.rotation = Quaternion.LookRotation((away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) + Vector3.up * 1.1f);
            var particles = mist.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5, 10);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 4.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(8, 20);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startColor = new Color(0.90f, 0.94f, 1f, 0.17f);
            main.maxParticles = Quality.Level >= 1 ? 200 : 60;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.rateOverTime = Quality.Level >= 1 ? 24 : 7;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(fall.Width * 2.2f, 3, 9);
            var colour = particles.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.55f, 0.25f), new GradientAlphaKey(0, 1) });
            colour.color = gradient;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.5f, 1, 1.7f));
            var renderer = mist.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Models.Glow(Color.white, false);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.maxParticleSize = 1.4f;
        }

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            wait -= Time.unscaledDeltaTime;

            if (wait > 0)
            {
                return;
            }

            wait = 0.25f;
            Fit(4);
            Light();
            Year();
            var focus = Game.Rig != null ? Game.Rig.transform.position : Vector3.zero;
            var near = (new Vector2(focus.x - Massif.PoolAt.X, focus.z - Massif.PoolAt.Z)).sqrMagnitude < 320 * 320;

            if (near != sprayed)
            {
                Spray(near);
            }
        }

        bool sprayed;

        /// <summary>The shaders are told of the great fall's pool and its spray only while one is near: elsewhere no dot of the picture asks about it.</summary>
        void Spray(bool near)
        {
            sprayed = near;
            Shader.SetGlobalVector("_GuPool", new Vector4(Massif.PoolAt.X, Massif.PoolAt.Z, near ? Massif.PoolLevel : 0, Massif.MarshLevel));
        }

        /// <summary>Every piece of the far land in the fineness its distance asks; at most so many new ones made at once.</summary>
        public void Fit(int many)
        {
            var camera = Game.Rig != null ? Game.Rig.transform.position : Vector3.zero;
            var focus = new Vector2(camera.x, camera.z);
            var fine = Quality.Level >= 2 ? 3400f : Quality.Level == 1 ? 2100f : 1300f;

            foreach (var chunk in chunks)
            {
                var far = Mathf.Max(0, (chunk.Centre - focus).magnitude - Piece * 0.6f);
                var level = far < fine ? 0 : far < fine * 2.6f ? 1 : 2;

                if (chunk.Meshes[level] == null && many > 0)
                {
                    chunk.Meshes[level] = Sheet(chunk.Heights, 1 << level);
                    many--;
                }

                if (level != chunk.Level && chunk.Meshes[level] != null)
                {
                    chunk.Filter.sharedMesh = chunk.Meshes[level];
                    chunk.Level = level;
                }

                var cut = far < 900;

                if (cut != chunk.Holed)
                {
                    chunk.Holed = cut;
                    chunk.Renderer.sharedMaterial = cut ? holed : whole;
                }
            }

            foreach (var water in waters)
            {
                water.Renderer.enabled = (water.Centre - focus).sqrMagnitude < water.Far * water.Far;
            }
        }

        void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }
    }
}
