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
        /// <summary>A piece is a kilometre; how many there are along the map's side, and how many cells the finest shape of one has.</summary>
        const float Piece = 1000;
        const int Fine = 64;
        static int Side => Mathf.RoundToInt(Massif.Half * 2 / Piece);

        sealed class Chunk
        {
            public Vector2 Centre;
            public float[] Heights;
            public readonly Mesh[] Meshes = new Mesh[3];
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public int Level = -1;
            public bool Holed;

            public void Show(int level)
            {
                Filter.sharedMesh = Meshes[level];
                Level = level;
            }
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
        Chunk[] chunks;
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

        const int CloudSize = 256;
        /// <summary>Dots along the picture of the slopes: one for every eight metres or a little less.</summary>
        static int LieSize => Mathf.NextPowerOfTwo(Mathf.CeilToInt(Massif.Half * 2 / 8));

        public static Work Prepare()
        {
            int side = Side, size = LieSize;
            var half = Massif.Half;
            var work = new Work { Heights = new float[side * side][], Lies = new byte[size * size * 2], Clouds = new byte[CloudSize * CloudSize] };
            var few = new ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(2, System.Environment.ProcessorCount - 4) };

            Parallel.For(0, side * side, few, n =>
            {
                var x0 = -half + n % side * Piece;
                var z0 = -half + n / side * Piece;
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
            var dot = half * 2 / size;
            var land = new float[(size + 2) * (size + 2)];

            Parallel.For(0, size + 2, few, j =>
            {
                for (var i = 0; i < size + 2; i++)
                {
                    land[j * (size + 2) + i] = Massif.Relief(-half + (i - 0.5f) * dot, -half + (j - 0.5f) * dot);
                }
            });

            Parallel.For(0, size, few, j =>
            {
                for (var i = 0; i < size; i++)
                {
                    var at = (j + 1) * (size + 2) + i + 1;
                    work.Lies[(j * size + i) * 2] = Packed((land[at + 1] - land[at - 1]) / (2 * dot));
                    work.Lies[(j * size + i) * 2 + 1] = Packed((land[at + size + 2] - land[at - size - 2]) / (2 * dot));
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
            Shader.SetGlobalFloat("_GuHalf", Massif.Half);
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
            var kinds = Take("rock");
            kinds.wrapMode = TextureWrapMode.Clamp;
            Shader.SetGlobalTexture("_GuRockKind", kinds);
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
            var side = Side;
            chunks = new Chunk[side * side];

            for (var n = 0; n < chunks.Length; n++)
            {
                var made = new GameObject($"Far land {n % side},{n / side}");
                made.transform.SetParent(root, false);
                made.transform.position = new Vector3(-Massif.Half + n % side * Piece, 0, -Massif.Half + n / side * Piece);
                var chunk = new Chunk { Centre = new Vector2(made.transform.position.x + Piece / 2, made.transform.position.z + Piece / 2), Heights = work.Heights[n], Filter = made.AddComponent<MeshFilter>(), Renderer = made.AddComponent<MeshRenderer>() };
                Plain(chunk.Renderer, whole);
                // The coarsest shape of every piece is there from the start: whatever is still being made, the land has no holes.
                chunk.Meshes[2] = Sheet(chunk.Heights, 2);
                chunk.Show(2);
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

        /// <summary>A corner of a piece's edge: of the south one, the north, the west, the east.</summary>
        static int Edge(int side, int e, int k) => e == 0 ? k : e == 1 ? side * (side + 1) + k : e == 2 ? k * (side + 1) : k * (side + 1) + side;

        /// <summary>The faces of a piece in each fineness: the same for all the thousand of them.</summary>
        static readonly int[][] weaves = new int[3][];

        static int[] Weave(int level)
        {
            if (weaves[level] != null)
            {
                return weaves[level];
            }

            int side = Fine >> level, wide = side + 1;
            var faces = new List<int>(side * side * 6 + side * 24);

            for (var j = 0; j < side; j++)
            {
                for (var i = 0; i < side; i++)
                {
                    var v = j * wide + i;
                    faces.AddRange(new[] { v, v + wide, v + wide + 1, v, v + wide + 1, v + 1 });
                }
            }

            for (var e = 0; e < 4; e++)
            {
                for (var k = 0; k < side; k++)
                {
                    int a = Edge(side, e, k), b = Edge(side, e, k + 1), c = wide * wide + e * wide + k;
                    faces.AddRange(new[] { a, b, c + 1, a, c + 1, c });
                }
            }

            return weaves[level] = faces.ToArray();
        }

        /// <summary>A piece of the land with a curtain hanging from its edges, so that no light comes through between a fine piece and a coarse one. Level 0 is the finest.</summary>
        static Mesh Sheet(float[] heights, int level)
        {
            int step = 1 << level, side = Fine / step, wide = side + 1;
            var corners = new Vector3[wide * wide + wide * 4];

            for (var j = 0; j < wide; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    corners[j * wide + i] = new Vector3(i * Piece / side, heights[j * step * (Fine + 1) + i * step], j * Piece / side);
                }
            }

            var drop = 6 + Piece / side * 0.6f;

            for (var e = 0; e < 4; e++)
            {
                for (var k = 0; k < wide; k++)
                {
                    corners[wide * wide + e * wide + k] = corners[Edge(side, e, k)] + Vector3.down * drop;
                }
            }

            var mesh = new Mesh { name = "Far land" };
            mesh.vertices = corners;
            mesh.SetTriangles(Weave(level), 0, true);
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
            // The Yellow Dragon carries the loess of its upper lands: a brown with a little yellow in it, 6A5C44 (the same that runs out of it into a ditch, FlowSheets),
            // by its banks a little paler. Any yellower it shone like custard.
            var muddy = Of(shader, "Muddy water", new Color(0.392f, 0.341f, 0.255f), new Color(0.494f, 0.439f, 0.341f), 0.5f, 1.1f, 0.08f, 0.88f, 0.5f);
            muddy.SetColor("_MirrorTint", new Color(0.92f, 0.88f, 0.80f));
            muddy.SetFloat("_Muddy", 1);
            // A brook runs on in its own bed some way into the great river: that one's face goes over it.
            muddy.renderQueue++;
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
                var stains = great ? null : Stains(river, mouth, plan);
                var first = 0;

                // The brook that runs out of the marsh begins at its rim: within it its clear strip lay upon the black water.
                while (first < river.Points.Count - 2 && Massif.InMarsh(river.Points[first + 1].X, river.Points[first + 1].Z))
                {
                    first++;
                }

                for (var from = first; from < river.Points.Count - 1; from += piece)
                {
                    var to = Mathf.Min(from + piece + 1, river.Points.Count);
                    var data = Shapes.River(river.Points, river.Levels, river.Widths, from, to);
                    var mesh3 = Meshes.From(data, river.Def.Id + " " + from);

                    if (stains != null)
                    {
                        var across = mesh3.vertexCount / (to - from);
                        var places = mesh3.uv;
                        var told = new List<Vector4>(places.Length);

                        for (var v = 0; v < places.Length; v++)
                        {
                            // Beside its place, where a mesh that tells nothing of it reads 0 and 1 (GuWorld/Water).
                            var stain = stains[Mathf.Min(from + v / across, to - 1)];
                            told.Add(new Vector4(places[v].x, places[v].y, stain.x, 1 - stain.y));
                        }

                        mesh3.SetUVs(0, told);
                    }

                    var part = Models.Part(river.Def.Name, root, mesh3, great ? muddy : clear, Vector3.zero, Vector3.one);
                    var renderer = part.GetComponent<MeshRenderer>();
                    Plain(renderer, great ? muddy : clear);
                    var middle = river.Points[Mathf.Min(from + piece / 2, river.Points.Count - 1)];
                    // Half a kilometre of water is seen from every height: it is never left to the painted land.
                    var reach = new Reach { Centre = new Vector2(middle.X, middle.Z), Far = great ? 90000 : 620, Renderer = renderer, Great = great ? 1 : 0 };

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
                var part = Models.Part("Pool", root, Meshes.From(Shapes.Pool(pool.Radius + Waters.Pool.Rim, 64), "Pool"), still, new Vector3(pool.At.X, pool.Level, pool.At.Z), Vector3.one);
                Plain(part.GetComponent<MeshRenderer>(), still);
                pools.Add((part.transform, pool.Level));
                Rim(still, pool, plan);
                // The river that runs out of it takes over at its edge.
                clear.SetTexture("_Rim", still.GetTexture("_Rim"));
                clear.SetVector("_FallWay", still.GetVector("_FallWay"));
                clear.SetVector("_PoolAt", new Vector4(pool.At.X, pool.At.Z, pool.Radius + Waters.Pool.Rim, 2));
            }

            Marsh(root, black);
            Fall(root, plan);

            Beyond(root, muddy);
        }

        /// <summary>The rivers go on beyond the map's edge: the great one as the same water it is within, the clear ones as far water is painted (MountainChecks.Paint).</summary>
        void Beyond(Transform root, Material muddy)
        {
            Massif.Sheet("sea", "QMS1", out var corners, out _, out _, out var quads);
            // Row after row of five corners across.
            const int across = 5;
            var rows = corners.Length / 3 / across;
            var tied = new bool[rows + 1];

            for (var i = 0; i < quads.Length; i += 4)
            {
                tied[quads[i] / across] = true;
            }

            Vector2 At(int row, int c) => new Vector2(corners[(row * across + c) * 3], corners[(row * across + c) * 3 + 1]);

            var great = new MeshData();
            var clear = new MeshData();

            for (var from = 0; from < rows;)
            {
                var to = from;
                var wide = 0f;

                // One river: the rows that hang together.
                while (to < rows)
                {
                    wide = Mathf.Max(wide, Vector2.Distance(At(to, 0), At(to, across - 1)));

                    if (!tied[to++])
                    {
                        break;
                    }
                }

                var data = wide > 150 ? great : clear;
                var along = 0f;

                for (var row = from; row < to; row++)
                {
                    var way = (At(Mathf.Min(row + 1, to - 1), 2) - At(Mathf.Max(row - 1, from), 2)).normalized;
                    var half = Vector2.Distance(At(row, 0), At(row, across - 1)) * 0.5f;
                    along += row > from ? Vector2.Distance(At(row, 2), At(row - 1, 2)) : 0;

                    for (var c = 0; c < across; c++)
                    {
                        var k = c / (float)(across - 1) * 2 - 1;
                        var at = At(row, c);
                        // A hand's breadth or two over the land as it is drawn there.
                        var high = corners[(row * across + c) * 3 + 2] + 0.4f;
                        var v = data == great
                            ? data.Vertex(at.x, high, at.y, k * half, along, way.x * 0.5f + 0.5f, way.y * 0.5f + 0.5f, 1 - Mathf.Abs(k), 0.25f)
                            : data.Vertex(at.x, high, at.y, k * half, along, 0.16f, 0.20f, 0.20f);
                        data.SetNormal(v, 0, 1, 0);

                        if (row > from && c > 0)
                        {
                            // Whichever way its corners were told, its face looks up.
                            int a = v - across - 1, b = v - across, d = v - 1;
                            var side = At(row, c) - At(row, c - 1);
                            var turned = side.x * way.y - side.y * way.x > 0;
                            data.Triangles.AddRange(turned ? new[] { a, d, v, a, v, b } : new[] { a, v, d, a, b, v });
                        }
                    }
                }

                from = to;
            }

            var ringed = new Material(whole) { name = "The rivers beyond" };
            ringed.EnableKeyword("GU_RING");

            foreach (var (data, material) in new[] { (great, muddy), (clear, ringed) })
            {
                if (data.VertexCount == 0)
                {
                    continue;
                }

                var renderer = Models.Part(material == muddy ? "The great river beyond" : "The rivers beyond", root, Meshes.From(data, "Rivers beyond"), material, Vector3.zero, Vector3.one).GetComponent<MeshRenderer>();
                Plain(renderer, material);

                if (material == muddy)
                {
                    // It rises and falls by the time of the year with the river it goes on from.
                    waters.Add(new Reach { Far = 90000, Renderer = renderer, Great = 1 });
                }
            }
        }

        Material loess, brooks, cascade;
        Cataracts fall;
        readonly List<(Transform part, float level)> pools = new List<(Transform, float)>();
        Vector4 stands = new Vector4(-9, 0, 0, 0);

        /// <summary>
        /// What the water of a brook carries at each of its points: loess toward the great river (x), for the low land there is of it and every rain washes it in,
        /// and the marsh's black water below the marsh (y). Each comes and goes over hundreds of metres, not at a line. Null: it is clear all the way.
        /// </summary>
        static Vector2[] Stains(Waters.River brook, float[] mouth, WorldPlan plan)
        {
            var count = brook.Points.Count;
            var of = new Vector2[count];
            var any = false;

            if (mouth != null)
            {
                var up = 0f;

                for (var p = count - 1; p >= 0 && up < 900; p--)
                {
                    of[p].x = Mathf.Pow(1 - up / 900, 1.6f);
                    // Where it lies in the great river's own bed already it is as that one is.
                    up += p > 0 && mouth[p] < 0.999f ? Vec2.Distance(brook.Points[p], brook.Points[p - 1]) : 0;
                    any = true;
                }
            }

            var down = float.MaxValue;

            for (var p = 0; p < count; p++)
            {
                down = Massif.InMarsh(brook.Points[p].X, brook.Points[p].Z) ? 0 : down < 1000 ? down + Vec2.Distance(brook.Points[p], brook.Points[p - 1]) : down;

                if (down < 480)
                {
                    of[p].y = Mathf.SmoothStep(1, 0, down / 480);
                    any = true;
                }
            }

            return any ? of : null;
        }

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
                        var within = plan.Waters.Nearest(brook.Points[p], out var off, out _, out var wide, out var which) && plan.Waters.Rivers[which] == river && off < wide * 0.5f;
                        of[p] = Mathf.SmoothStep(1, 0, up / 90);
                        up += p > 0 && !within ? Vec2.Distance(brook.Points[p], brook.Points[p - 1]) : 0;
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
            fall = new Cataracts(root, plan, brooks);
            cascade = fall.Curtain;

            if (fall.Edge != null)
            {
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (renderer.sharedMaterial == cascade || renderer == fall.Edge)
                    {
                        Plain(renderer, renderer.sharedMaterial);
                    }
                }

                // It rises and falls by the time of the year with the river it goes on from.
                waters.Add(new Reach { Centre = new Vector2(Massif.Lip.X, Massif.Lip.Z), Far = 900, Renderer = fall.Edge, Great = 0 });
            }

            foreach (var made in plan.Waters.Falls)
            {
                var one = made;
                // Where the water comes down now that it hangs clear of the wall.
                one.Foot = fall.Edge != null ? new Vec2(fall.Foot.x, fall.Foot.y) : one.Foot;
                Places.Spray(root, one);
                Mist(root, one, true);
                Churn(root, one, fall);
            }

            // The small ones have theirs too, but only while one is near enough to see it.
            foreach (var step in plan.Waters.Steps)
            {
                var haze = new GameObject("The mist of a small fall").transform;
                haze.SetParent(root, false);
                Places.Spray(haze, step);
                Mist(haze, step, false);
                steps.Add((new Vector2(step.Foot.X, step.Foot.Z), haze.gameObject));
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

            foreach (var (_, haze) in steps)
            {
                haze.SetActive(false);
            }
        }

        readonly List<(Vector2 at, GameObject haze)> steps = new List<(Vector2, GameObject)>();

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
            // While the fall is cut off by ice hardly any of it is thrown up.
            vapour.SetColor(TintId, new Color(Mathf.Min(1, lit.r), Mathf.Min(1, lit.g), Mathf.Min(1, lit.b), fall == null ? 1 : Mathf.Lerp(0.15f, 1, fall.Flows)));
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
            water.SetVector("_PoolAt", new Vector4(pool.At.X, pool.At.Z, pool.Radius + Waters.Pool.Rim, 1));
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

        /// <summary>Where the curtain strikes the pool: white billows that stand there as long as it falls, and drops thrown up out of them.</summary>
        static void Churn(Transform root, Waters.Fall fall, Cataracts of)
        {
            if (of.Edge == null)
            {
                return;
            }

            var away = of.Away;

            for (var k = 0; k < 2; k++)
            {
                var drops = k == 1;
                var made = new GameObject(drops ? "Drops under the fall" : "Billows under the fall");
                made.transform.SetParent(root, false);
                made.transform.position = new Vector3(of.Foot.x, fall.Bottom + 0.2f, of.Foot.y) + away * 0.8f;
                made.transform.rotation = Quaternion.LookRotation(Vector3.up * 1.5f + away, -away);
                var particles = made.AddComponent<ParticleSystem>();
                var main = particles.main;
                main.loop = true;
                main.prewarm = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = drops ? new ParticleSystem.MinMaxCurve(0.6f, 1.5f) : new ParticleSystem.MinMaxCurve(1.1f, 2.6f);
                main.startSpeed = drops ? new ParticleSystem.MinMaxCurve(3, 9.5f) : new ParticleSystem.MinMaxCurve(1.2f, 4.4f);
                main.startSize = drops ? new ParticleSystem.MinMaxCurve(0.06f, 0.26f) : new ParticleSystem.MinMaxCurve(1.6f, 4.6f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                main.startColor = new Color(0.93f, 0.97f, 1, drops ? 0.75f : 0.34f);
                main.gravityModifier = drops ? 0.95f : 0.10f;
                main.maxParticles = (drops ? 240 : 110) / (Quality.Level >= 1 ? 1 : 2);
                var emission = particles.emission;
                emission.rateOverTime = (drops ? 190 : 52) / (Quality.Level >= 1 ? 1 : 2);
                var shape = particles.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(of.Breadth * 2, 2.2f, 0.4f);
                shape.randomDirectionAmount = drops ? 0.30f : 0.22f;
                var colour = particles.colorOverLifetime;
                colour.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.12f), new GradientAlphaKey(0, 1) });
                colour.color = gradient;
                var size = particles.sizeOverLifetime;
                size.enabled = !drops;
                size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.45f, 1, 1.5f));
                var renderer = made.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = Models.Glow(Color.white, false);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.maxParticleSize = 0.8f;

                if (drops)
                {
                    renderer.renderMode = ParticleSystemRenderMode.Stretch;
                    renderer.velocityScale = 0.05f;
                    renderer.lengthScale = 1.3f;
                }

                of.Spouts.Add(particles);
            }
        }

        /// <summary>What a hundred metres of falling water throw up at the foot: slow clouds that climb the wall and drift out over the pool.</summary>
        static void Mist(Transform root, Waters.Fall fall, bool great)
        {
            var mist = new GameObject("Mist of a fall");
            mist.transform.SetParent(root, false);
            mist.transform.position = new Vector3(fall.Foot.X, fall.Bottom + 1.5f, fall.Foot.Z);
            var away = new Vector3(fall.Foot.X - fall.Lip.X, 0, fall.Foot.Z - fall.Lip.Z);
            mist.transform.rotation = Quaternion.LookRotation((away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) + Vector3.up * 1.1f);
            var particles = mist.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5, 10);
            main.startSpeed = great ? new ParticleSystem.MinMaxCurve(1.0f, 4.2f) : new ParticleSystem.MinMaxCurve(0.6f, 2);
            main.startSize = great ? new ParticleSystem.MinMaxCurve(8, 20) : new ParticleSystem.MinMaxCurve(3, 7);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startColor = new Color(0.90f, 0.94f, 1f, great ? 0.17f : 0.13f);
            main.maxParticles = great ? Quality.Level >= 1 ? 200 : 60 : Quality.Level >= 1 ? 40 : 16;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.rateOverTime = great ? Quality.Level >= 1 ? 24 : 7 : Quality.Level >= 1 ? 6 : 2;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = great ? new Vector3(fall.Width * 2.2f, 3, 9) : new Vector3(fall.Width * 1.6f, 1.5f, 4);
            // Out of a bare box it rose with a straight edge. Told in parts of the box, not in metres: with a five here the cloud lay thin over a hundred metres, and nothing was left at the foot.
            shape.randomPositionAmount = 0.2f;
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
            fall?.Update(Time.deltaTime);

            if (wait > 0)
            {
                // After a leap across the map a hundred and more are asked for at once: some in every picture, till they are there.
                if (Waiting > 0)
                {
                    Fit(Waiting > 24 ? 6 : 2);
                }

                return;
            }

            wait = 0.25f;
            Fit(4);
            Light();
            Year();
            var focus = Game.Rig != null ? Game.Rig.transform.position : Vector3.zero;
            var near = (new Vector2(focus.x - Massif.PoolAt.X, focus.z - Massif.PoolAt.Z)).sqrMagnitude < 320 * 320;

            foreach (var (at, haze) in steps)
            {
                var seen = (new Vector2(focus.x, focus.z) - at).sqrMagnitude < 420 * 420;

                if (haze.activeSelf != seen)
                {
                    haze.SetActive(seen);
                }
            }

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

        /// <summary>How many pieces of the far land are still shown coarser than their distance asks.</summary>
        public static int Waiting { get; private set; }

        readonly List<(float far, Chunk chunk, int level)> late = new List<(float, Chunk, int)>();
        static readonly System.Comparison<(float far, Chunk chunk, int level)> nearer = (a, b) => a.far.CompareTo(b.far);

        /// <summary>Every piece of the far land in the fineness its distance asks; at most so many new ones made at once, the nearest first. Tells how many are left.</summary>
        public int Fit(int many)
        {
            var camera = Game.Rig != null ? Game.Rig.transform.position : Vector3.zero;
            var focus = new Vector2(camera.x, camera.z);
            var fine = Quality.Level >= 2 ? 3400f : Quality.Level == 1 ? 2100f : 1300f;
            late.Clear();

            foreach (var chunk in chunks)
            {
                var far = Mathf.Max(0, (chunk.Centre - focus).magnitude - Piece * 0.6f);
                var level = far < fine ? 0 : far < fine * 2.6f ? 1 : 2;

                if (chunk.Meshes[level] == null)
                {
                    late.Add((far, chunk, level));
                }
                else if (level != chunk.Level)
                {
                    chunk.Show(level);
                }

                // What lies far behind gives its fine shape back: a flight over all the map would gather a hundred and fifty megabytes of them.
                for (var k = 0; k < 2; k++)
                {
                    if (chunk.Meshes[k] != null && k != chunk.Level && far > fine * (k == 0 ? 1.4f : 3.4f))
                    {
                        Destroy(chunk.Meshes[k]);
                        chunk.Meshes[k] = null;
                    }
                }

                var cut = far < 900;

                if (cut != chunk.Holed)
                {
                    chunk.Holed = cut;
                    chunk.Renderer.sharedMaterial = cut ? holed : whole;
                }
            }

            if (late.Count > many)
            {
                late.Sort(nearer);
            }

            var made = Mathf.Min(many, late.Count);

            for (var i = 0; i < made; i++)
            {
                late[i].chunk.Meshes[late[i].level] = Sheet(late[i].chunk.Heights, late[i].level);
                late[i].chunk.Show(late[i].level);
            }

            Waiting = late.Count - made;

            foreach (var water in waters)
            {
                water.Renderer.enabled = (water.Centre - focus).sqrMagnitude < water.Far * water.Far;
            }

            return Waiting;
        }

        void OnDestroy()
        {
            fall?.Close();

            if (instance == this)
            {
                instance = null;
            }
        }
    }
}
