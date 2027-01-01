using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The wolf dens of the bare mountain as they are seen (<see cref="Dens"/>): the hollow rock, which one may walk on and
    /// into; the bones on the yard, the prints of paws, the claw marks on the trees; and by night the eyes in the hollow, which
    /// go out when somebody comes near (the game's own choice: there are no wolves yet). The ground's shader is told of the den
    /// one is near to: it paints the trodden yard and the dark under the rock (GuLair in Mountain.hlsl). The stones, the trees
    /// and the plants about it stand in <see cref="Forest"/> with all the others.
    /// </summary>
    public sealed class DenScene : MonoBehaviour
    {
        /// <summary>The rock is drawn to here; what lies on the yard to here (metres).</summary>
        const float RockFar = 1900, YardFar = 130;

        sealed class Lair
        {
            public Den Den;
            public Vector3 At;
            public MeshFilter Shape;
            public MeshRenderer Rock;
            public Mesh Near, Far;
            public GameObject Yard;
            /// <summary>Its sheet for the ground's shader (<see cref="Den.Picture"/>).</summary>
            public Texture2D Sheet;
            public readonly List<(long tree, Renderer marks)> Claws = new List<(long, Renderer)>();
            public readonly List<Eye> Eyes = new List<Eye>();
        }

        sealed class Eye
        {
            public Vector3 At;
            public Transform Halo, Core;
            /// <summary>The wolf it belongs to (both its eyes blink at once).</summary>
            public int Wolf;
        }

        static readonly Dictionary<string, Mesh> things = new Dictionary<string, Mesh>();

        readonly List<Lair> lairs = new List<Lair>();
        Material print, halo, core;
        Lair told;
        float wait, shy;

        static float RockNear => Quality.Level >= 2 ? 110 : Quality.Level == 1 ? 70 : 40;

        public static DenScene Make(Transform parent)
        {
            var root = new GameObject("Dens");
            root.transform.SetParent(parent, false);
            var scene = root.AddComponent<DenScene>();

            foreach (var den in Dens.All)
            {
                scene.Raise(den);
            }

            return scene;
        }

        void Raise(Den den)
        {
            var lair = new Lair { Den = den, At = new Vector3(den.At.X, den.Ground, den.At.Z), Near = Meshes.From(den.Cave, "A den's rock"), Far = Meshes.From(den.Far, "A den's rock, plain") };
            var rock = Models.Part("A den's rock", transform, lair.Far, Forest.MaterialFor(Trees.WildPlum, "rock:rock"), lair.At, Vector3.one);
            lair.Shape = rock.GetComponent<MeshFilter>();
            lair.Rock = rock.GetComponent<MeshRenderer>();
            lair.Rock.lightProbeUsage = LightProbeUsage.Off;
            lair.Rock.reflectionProbeUsage = ReflectionProbeUsage.Off;
            rock.AddComponent<MeshCollider>().sharedMesh = lair.Far;
            lairs.Add(lair);

            for (var i = 0; i < den.Eyes.Length; i++)
            {
                lair.Eyes.Add(new Eye { At = new Vector3(den.Eyes[i].X, den.Eyes[i].Y, den.Eyes[i].Z), Wolf = i / 2 });
            }
        }

        // ------------------------------------------------------------------ The yard

        static Mesh Shape(string name)
        {
            if (!things.TryGetValue(name, out var mesh) || mesh == null)
            {
                var file = Resources.Load<TextAsset>("Flora/" + name);

                if (file == null)
                {
                    Debug.LogError("GU World: no model " + name);

                    return null;
                }

                things[name] = mesh = Forest.MeshOf(Authored.Read(file.bytes, null).Lods[0], name, out _);
                Resources.UnloadAsset(file);
            }

            return mesh;
        }

        /// <summary>The ground as it is drawn, and how far a thing of the den was set over it.</summary>
        static float Lies(Den den, float x, float z, float y)
        {
            den.Into(x, z, out var d, out var l);

            return Streamer.Instance.Base(new Vector3(x, 0, z)) + y - den.Height(d, l);
        }

        void Lay(Lair lair)
        {
            var den = lair.Den;
            var yard = lair.Yard = new GameObject("A den's yard");
            yard.transform.SetParent(transform, false);
            var painted = Forest.MaterialFor(Trees.WildPlum, "extra");
            var prints = new List<(Vector3 at, Vector3 right, Vector3 ahead)>();

            foreach (var bone in den.Bones)
            {
                var turn = new Quaternion(bone.Qx, bone.Qy, bone.Qz, bone.Qw);

                if (bone.Name == "Den_Paw")
                {
                    prints.Add((new Vector3(bone.X, 0, bone.Z), turn * Vector3.right * (0.2f * bone.Size), turn * Vector3.forward * (0.2f * bone.Size)));
                    continue;
                }

                var mesh = Shape(bone.Name);

                if (mesh != null)
                {
                    den.Into(bone.X, bone.Z, out var d, out var l);
                    Models.Part(bone.Name, yard.transform, mesh, Dim(painted, den.Dark(d, l)), new Vector3(bone.X, Lies(den, bone.X, bone.Z, bone.Y), bone.Z), Vector3.one * bone.Size, turn);
                }
            }

            Prints(yard.transform, prints);
            Marks(lair, painted);
        }

        readonly Material[] dims = new Material[4];

        /// <summary>What lies under the rock is as dark as the ground it lies on, in a few steps.</summary>
        Material Dim(Material painted, float dark)
        {
            var step = Mathf.RoundToInt(Mathf.Clamp01(dark) * dims.Length) - 1;

            if (step < 0)
            {
                return painted;
            }

            if (dims[step] == null)
            {
                dims[step] = new Material(painted) { name = painted.name + " in the dark " + step };
                dims[step].SetColor("_BaseColor", Color.white * (1 - 0.94f * (step + 1) / dims.Length));
            }

            return dims[step];
        }

        /// <summary>All the prints of a yard in one mesh: a square to each, its corners on the ground.</summary>
        void Prints(Transform yard, List<(Vector3 at, Vector3 right, Vector3 ahead)> prints)
        {
            if (print == null)
            {
                print = new Material(Resources.Load<Shader>("Shaders/Print")) { name = "Prints of paws" };
                print.SetTexture("_BaseMap", Paw());
                print.SetFloat("_Far", 42);
            }

            var corners = new Vector3[prints.Count * 4];
            var uvs = new Vector2[corners.Length];
            var colours = new Color32[corners.Length];
            var faces = new int[prints.Count * 6];

            for (var i = 0; i < prints.Count; i++)
            {
                var (at, right, ahead) = prints[i];

                for (var k = 0; k < 4; k++)
                {
                    var corner = at + right * (k == 1 || k == 2 ? 1 : -1) + ahead * (k >= 2 ? 1 : -1);
                    corner.y = Streamer.Instance.Base(corner) + 0.012f;
                    corners[i * 4 + k] = corner;
                    uvs[i * 4 + k] = new Vector2(k == 1 || k == 2 ? 1 : 0, k >= 2 ? 1 : 0);
                    // Some are fresh, some half gone.
                    colours[i * 4 + k] = new Color32(255, 255, 255, (byte)(150 + i * 73 % 105));
                }

                new[] { 0, 3, 2, 0, 2, 1 }.CopyTo(faces, i * 6);

                for (var k = 0; k < 6; k++)
                {
                    faces[i * 6 + k] += i * 4;
                }
            }

            Flat("Prints of paws", yard, corners, uvs, colours, faces, print);
        }

        static void Flat(string name, Transform yard, Vector3[] corners, Vector2[] uvs, Color32[] colours, int[] faces, Material material)
        {
            var mesh = new Mesh { name = name, vertices = corners, uv = uvs, colors32 = colours };
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();
            var renderer = Models.Part(name, yard, mesh, material, Vector3.zero, Vector3.one).GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>A wolf's print in wet earth, 13 cm in a square of 40 (the shape of life.paw() in Blender): how dark, 0.5 as the ground is.</summary>
        static Texture2D Paw()
        {
            const int size = 128;
            const float wide = 0.40f;
            var picture = new Texture2D(size, size, TextureFormat.R8, true, true) { name = "A wolf's print", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var dots = new Color[size * size];

            for (var j = 0; j < size; j++)
            {
                for (var i = 0; i < size; i++)
                {
                    float x = ((i + 0.5f) / size - 0.5f) * wide, y = ((j + 0.5f) / size - 0.5f) * wide;

                    float Oval(float cx, float cy, float rx, float ry, float turn)
                    {
                        float s = Mathf.Sin(turn * Mathf.Deg2Rad), c = Mathf.Cos(turn * Mathf.Deg2Rad);
                        float u = (x - cx) * c + (y - cy) * s, v = -(x - cx) * s + (y - cy) * c;

                        return (Mathf.Sqrt(u * u / (rx * rx) + v * v / (ry * ry)) - 1) * Mathf.Min(rx, ry);
                    }

                    var pad = Mathf.Min(Mathf.Min(Oval(0, -0.034f, 0.034f, 0.024f, 0), Oval(0, -0.020f, 0.020f, 0.018f, 0)), Mathf.Min(Oval(-0.020f, -0.046f, 0.019f, 0.018f, 0), Oval(0.020f, -0.046f, 0.019f, 0.018f, 0)));
                    var nail = 1f;

                    for (var side = -1; side <= 1; side += 2)
                    {
                        pad = Mathf.Min(pad, Mathf.Min(Oval(side * 0.044f, 0.010f, 0.0145f, 0.0215f, side * 14), Oval(side * 0.0175f, 0.041f, 0.0150f, 0.0235f, side * 4)));
                        nail = Mathf.Min(nail, Mathf.Min(Oval(side * 0.053f, 0.042f, 0.0042f, 0.0075f, side * 10), Oval(side * 0.0205f, 0.074f, 0.0042f, 0.0080f, 0)));
                    }

                    var deep = Mathf.Max(Mathf.Clamp01((0.0035f - pad) / 0.008f), 0.8f * Mathf.Clamp01((0.0025f - nail) / 0.005f));
                    var rim = Mathf.Exp(-Mathf.Pow((pad - 0.008f) / 0.0075f, 2)) * (1 - deep);
                    // The wet earth about it is a little darker; the wall of the print away from the light is the darkest.
                    var wet = Mathf.Clamp01(1 - Mathf.Sqrt(x * x + y * y * 0.85f) / (wide * 0.40f));
                    dots[j * size + i] = new Color(0.5f * (1 - 0.80f * deep) * (1 + 0.85f * rim) * (1 - 0.14f * wet * wet), 0, 0, 1);
                }
            }

            picture.SetPixels(dots);
            picture.Apply(true, true);

            return picture;
        }

        /// <summary>The claw marks, a mesh to each tree they are on: they go when the tree does.</summary>
        void Marks(Lair lair, Material painted)
        {
            var marks = lair.Den.Claws;
            var trees = lair.Den.Things.FindAll(t => t.Name.StartsWith("Pine_") || t.Name.StartsWith("Dead_"));

            if (marks.VertexCount == 0 || trees.Count == 0)
            {
                return;
            }

            var owners = new int[marks.VertexCount];

            for (var i = 0; i < owners.Length; i++)
            {
                var best = float.MaxValue;

                for (var k = 0; k < trees.Count; k++)
                {
                    float dx = lair.At.x + marks.Positions[i * 3] - trees[k].X, dz = lair.At.z + marks.Positions[i * 3 + 2] - trees[k].Z;

                    if (dx * dx + dz * dz < best)
                    {
                        best = dx * dx + dz * dz;
                        owners[i] = k;
                    }
                }
            }

            var all = Meshes.From(marks, "Claw marks");

            for (var k = 0; k < trees.Count; k++)
            {
                var faces = new List<int>();

                for (var i = 0; i < marks.Triangles.Count; i += 3)
                {
                    if (owners[marks.Triangles[i]] == k)
                    {
                        faces.AddRange(new[] { marks.Triangles[i], marks.Triangles[i + 1], marks.Triangles[i + 2] });
                    }
                }

                if (faces.Count == 0)
                {
                    continue;
                }

                var mesh = Instantiate(all);
                mesh.name = "Claw marks";
                mesh.SetTriangles(faces, 0);
                var made = Models.Part("Claw marks", lair.Yard.transform, mesh, painted, lair.At, Vector3.one).GetComponent<MeshRenderer>();
                made.shadowCastingMode = ShadowCastingMode.Off;
                lair.Claws.Add((LivingWorld.KeyOf(trees[k].X, trees[k].Z), made));
            }

            Destroy(all);
        }

        // ------------------------------------------------------------------ The eyes

        void Light(Lair lair)
        {
            if (halo == null)
            {
                halo = new Material(Models.Glow(Color.white)) { name = "The gleam of a wolf's eye" };
                halo.SetColor("_BaseColor", new Color(0.42f, 0.78f, 0.10f, 0.62f));
                core = new Material(Models.Glow(Color.white)) { name = "A wolf's eye" };
                core.SetColor("_BaseColor", new Color(1.5f, 1.9f, 0.62f, 1));
            }

            var quad = Models.Primitive(PrimitiveType.Quad);

            foreach (var eye in lair.Eyes)
            {
                eye.Halo = Models.Part("Gleam", transform, quad, halo, eye.At, Vector3.zero).transform;
                eye.Core = Models.Part("Eye", transform, quad, core, eye.At, Vector3.zero).transform;
            }
        }

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            var focus = Game.Rig != null ? Game.Rig.transform.position : Vector3.zero;
            wait -= Time.unscaledDeltaTime;

            if (wait <= 0)
            {
                wait = 0.3f;

                Lair near = null;

                foreach (var lair in lairs)
                {
                    Look(lair, focus);
                    near = (lair.At - focus).sqrMagnitude < 500 * 500 ? lair : near;
                }

                Tell(near);
            }

            var hour = Atmosphere.Hour;
            var night = Mathf.Clamp01(hour > 12 ? (hour - 19.2f) * 2 : (5.4f - hour) * 2);

            foreach (var lair in lairs)
            {
                var off = (lair.At - focus).magnitude;

                if (lair.Eyes.Count == 0 || lair.Eyes[0].Halo == null && (night <= 0 || off > 160))
                {
                    continue;
                }

                if (lair.Eyes[0].Halo == null)
                {
                    Light(lair);
                }

                Gleam(lair, focus, off < 160 ? night : 0);
            }
        }

        /// <summary>The ground's shader paints the yard and the dark of this den (of none: null).</summary>
        void Tell(Lair lair)
        {
            if (lair == told)
            {
                return;
            }

            told = lair;

            if (lair == null)
            {
                Shader.SetGlobalVector("_GuDenSheet", Vector4.zero);

                return;
            }

            var den = lair.Den;
            var (d, l, deep, wide, rows, columns) = den.Sheeted;

            if (lair.Sheet == null)
            {
                lair.Sheet = new Texture2D(columns, rows, TextureFormat.RG16, false, true) { name = "A den's yard", wrapMode = TextureWrapMode.Clamp };
                lair.Sheet.SetPixelData(den.Picture(), 0);
                lair.Sheet.Apply(false, true);
            }

            var way = den.Turn * Mathf.Deg2Rad;
            Shader.SetGlobalTexture("_GuDenMap", lair.Sheet);
            Shader.SetGlobalVector("_GuDen", new Vector4(den.At.X, den.At.Z, Mathf.Sin(way), Mathf.Cos(way)));
            Shader.SetGlobalVector("_GuDenSheet", new Vector4(d, l, 1 / deep, 1 / wide));
        }

        void OnDestroy() => Shader.SetGlobalVector("_GuDenSheet", Vector4.zero);

        void Look(Lair lair, Vector3 focus)
        {
            var off = (lair.At - focus).magnitude;
            lair.Rock.enabled = off < RockFar;
            var shape = off < RockNear ? lair.Near : lair.Far;

            if (lair.Shape.sharedMesh != shape)
            {
                lair.Shape.sharedMesh = shape;
            }

            if (off < YardFar && lair.Yard == null && Streamer.Instance != null && Streamer.Instance.TerrainAt(lair.At.x, lair.At.z) != null)
            {
                Lay(lair);
            }

            if (lair.Yard == null)
            {
                return;
            }

            if (lair.Yard.activeSelf != off < YardFar)
            {
                lair.Yard.SetActive(off < YardFar);
            }

            foreach (var (tree, marks) in lair.Claws)
            {
                // A felled or charred trunk is drawn by others, without them.
                marks.enabled = !Forest.Hidden.Contains(tree) && !Forest.Gone.Contains(tree);
            }
        }

        void Gleam(Lair lair, Vector3 focus, float night)
        {
            var near = float.MaxValue;

            foreach (var eye in lair.Eyes)
            {
                near = Mathf.Min(near, (eye.At - focus).magnitude);
            }

            // Somebody comes: they shut, and open again some time after he is gone.
            shy = near < 9 ? 7 : Mathf.Max(0, shy - Time.deltaTime);

            foreach (var eye in lair.Eyes)
            {
                var far = (eye.At - focus).magnitude;
                var round = Mathf.Repeat(Time.time + eye.Wolf * 2.3f, 4.7f + eye.Wolf * 1.9f);
                var lid = near < 9 || shy > 0 ? 0 : Mathf.Clamp01(Mathf.Abs(round - 0.12f) / 0.08f);
                // Small as they are, they are not lost to the eye across the yard.
                var size = Mathf.Max(1, far / 15) * night;
                var look = Quaternion.LookRotation(eye.At - focus);
                eye.Halo.rotation = eye.Core.rotation = look;
                eye.Halo.localScale = new Vector3(0.17f, 0.15f * (0.25f + 0.75f * lid), 1) * (size * (lid > 0.02f ? 1 : 0));
                eye.Core.localScale = new Vector3(0.062f, 0.050f * lid, 1) * size;
            }
        }
    }
}
