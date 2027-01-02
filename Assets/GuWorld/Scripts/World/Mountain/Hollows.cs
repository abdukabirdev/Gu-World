using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GuWorld.World
{
    /// <summary>
    /// The caves as they are seen and walked (<see cref="Caves"/>): their walls are made away from the main thread while one is still far off,
    /// the terrain is cut open at the mouth, inside it is dark but for what glows there and the light one carries, sounds come back from
    /// the walls, no rain falls. What is done to the rock within leaves its marks (<see cref="Struck"/>), and brings stone down from the roof.
    /// </summary>
    [DefaultExecutionOrder(190)]
    public sealed class Hollows : MonoBehaviour
    {
        /// <summary>The walls are put up when one is so near to the mouth; what is deep inside is drawn from so near.</summary>
        const float Comes = 1100, Opens = 75;
        const int MostScars = 60;

        internal sealed class Piece
        {
            public Vector3 Middle;
            public GameObject Object;
            public MeshRenderer Look;
            public Mesh Mesh;
            public Vector3[] Places, Normals;
            public int[] Faces;
            public Color32[] Kinds;
            public Task Baking;
            public bool Solid, Outer;
        }

        internal sealed class Crop
        {
            public Mesh Mesh;
            public Material Look;
            public readonly List<Matrix4x4> At = new List<Matrix4x4>();
        }

        public sealed class Hollow
        {
            public Cave Cave;
            public Vector3 Sill;
            internal List<Piece> Pieces;
            internal Cave.Light3 Light;
            /// <summary>Which cells of the terrain's tile are to be open, from which one on.</summary>
            internal bool[,] Cells;
            internal int FirstX, FirstZ;
            internal volatile bool Known;
            internal bool Up;
            internal Terrain Cut;
            internal GameObject Root, Within;
            internal Texture3D Dots;
            internal Material Wall, Scars;
            internal readonly List<Crop> Crops = new List<Crop>();
            internal Crop Icicles;
            internal Bounds Box;
        }

        public static Hollows Instance { get; private set; }

        /// <summary>The cave the eyes are in; null out of doors.</summary>
        public static Hollow Inside { get; private set; }
        /// <summary>How dark it is round the eyes, 0 out of doors to 1 deep in a cave.</summary>
        public static float Dark { get; private set; }
        /// <summary>To how much darkness the eyes are used.</summary>
        float used;

        readonly List<Hollow> all = new List<Hollow>();
        Hollow near;
        Light lamp;
        AudioReverbFilter echo;
        float look, drip = 4;
        readonly List<(GameObject made, Mesh mesh)> scars = new List<(GameObject, Mesh)>();
        static readonly RaycastHit[] hits = new RaycastHit[16];
        static readonly int SkyId = Shader.PropertyToID("_GuCaveSky"), LightId = Shader.PropertyToID("_CaveLight"), FromId = Shader.PropertyToID("_CaveFrom"), SizeId = Shader.PropertyToID("_CaveSize"), HueId = Shader.PropertyToID("_Hue");

        public static Hollows Make(Transform parent)
        {
            var root = new GameObject("Caves");
            root.transform.SetParent(parent, false);
            Instance = root.AddComponent<Hollows>();
            Instance.Begin();

            return Instance;
        }

        void Begin()
        {
            var land = Ground.Plan.Land;
            var cell = Quality.Level >= 1 ? Streamer.TileSize / 512 : Streamer.TileSize / 256;

            foreach (var cave in Caves.All(land.Height))
            {
                all.Add(new Hollow { Cave = cave, Sill = LivingField.From(cave.Sill) });
            }

            Streamer.Changed += Lost;

            // One after another beside the game: the nearest to where it opens first.
            var line = new List<Hollow>(all);

            Task.Run(() =>
            {
                foreach (var hollow in line)
                {
                    try
                    {
                        Reckon(hollow, cell);
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("GU World: the cave " + hollow.Cave.Name + " could not be made: " + e);
                    }
                }
            });
        }

        void OnDestroy()
        {
            Streamer.Changed -= Lost;
            Inside = null;
            Dark = 0;
            Instance = Instance == this ? null : Instance;

            if (Game.Rig != null)
            {
                Game.Rig.Dazzle(0);
            }
        }

        /// <summary>Beside the main thread: the walls' net, the light, the cells of the terrain that are to be open.</summary>
        static void Reckon(Hollow hollow, float cell)
        {
            var cave = hollow.Cave;
            var pieces = new List<Piece>();

            foreach (var net in cave.Carve().Values)
            {
                if (!Whole(net))
                {
                    continue;
                }

                var piece = new Piece { Places = new Vector3[net.Count], Normals = new Vector3[net.Count], Kinds = new Color32[net.Count], Faces = net.Faces.ToArray() };
                var sum = Vector3.zero;

                for (var i = 0; i < net.Count; i++)
                {
                    sum += piece.Places[i] = new Vector3(net.Places[i * 3], net.Places[i * 3 + 1], net.Places[i * 3 + 2]);
                    piece.Normals[i] = new Vector3(net.Normals[i * 3], net.Normals[i * 3 + 1], net.Normals[i * 3 + 2]);
                    piece.Kinds[i] = new Color32(net.Kinds[i * 4], net.Kinds[i * 4 + 1], net.Kinds[i * 4 + 2], net.Kinds[i * 4 + 3]);
                }

                piece.Middle = sum / net.Count;
                piece.Outer = piece.Middle.magnitude < cave.Outcrop + 14;
                pieces.Add(piece);
            }

            pieces.Sort((a, b) => a.Middle.sqrMagnitude.CompareTo(b.Middle.sqrMagnitude));
            hollow.Pieces = pieces;
            hollow.Light = cave.Shine();
            var many = Mathf.CeilToInt(cave.Outcrop / cell) * 2 + 3;
            hollow.FirstX = Mathf.FloorToInt((hollow.Sill.x + Massif.Half) / cell) - many / 2;
            hollow.FirstZ = Mathf.FloorToInt((hollow.Sill.z + Massif.Half) / cell) - many / 2;
            hollow.Cells = new bool[many, many];

            for (var j = 0; j < many; j++)
            {
                for (var i = 0; i < many; i++)
                {
                    hollow.Cells[j, i] = cave.Opens((hollow.FirstX + i + 0.5f) * cell - Massif.Half, (hollow.FirstZ + j + 0.5f) * cell - Massif.Half, cell);
                }
            }

            hollow.Known = true;
        }

        /// <summary>Whether a piece has anything one could touch: a splinter at a piece's edge is no wall, and the physics will not have it.</summary>
        static bool Whole(Cave.Net net)
        {
            for (var i = 0; i < net.Faces.Count; i += 3)
            {
                Vector3 At(int k) => new Vector3(net.Places[net.Faces[i + k] * 3], net.Places[net.Faces[i + k] * 3 + 1], net.Places[net.Faces[i + k] * 3 + 2]);

                if (Vector3.Cross(At(1) - At(0), At(2) - At(0)).sqrMagnitude > 1e-4f)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The cave near a place stands and may be walked into.</summary>
        public static bool Ready(Vector3 at)
        {
            var hollow = Instance != null ? Instance.At(at, 260) : null;

            return hollow == null || hollow.Up && hollow.Pieces.TrueForAll(p => p.Solid) && hollow.Cut != null;
        }

        Hollow At(Vector3 at, float within)
        {
            foreach (var hollow in all)
            {
                if ((new Vector2(hollow.Sill.x, hollow.Sill.z) - new Vector2(at.x, at.z)).sqrMagnitude < within * within)
                {
                    return hollow;
                }
            }

            return null;
        }

        // ------------------------------------------------------------------ Putting it up

        void Raise(Hollow hollow)
        {
            var rock = Forest.StoneMaterial(false);

            if (rock == null)
            {
                return;
            }

            var cave = hollow.Cave;
            var light = hollow.Light;
            hollow.Root = new GameObject("Cave " + cave.Name);
            hollow.Root.transform.SetParent(transform, false);
            hollow.Root.transform.position = hollow.Sill;
            hollow.Within = new GameObject("Within");
            hollow.Within.transform.SetParent(hollow.Root.transform, false);
            hollow.Dots = new Texture3D(light.X, light.Y, light.Z, TextureFormat.RGBA32, false) { name = "Light of " + cave.Name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            hollow.Dots.SetPixelData(light.Dots, 0);
            hollow.Dots.Apply(false, false);
            hollow.Wall = Lit(hollow, "Cave");
            hollow.Wall.SetTexture("_BaseMap", rock.GetTexture("_BaseMap"));
            hollow.Wall.SetTexture("_HeightMap", rock.GetTexture("_HeightMap"));
            hollow.Wall.SetColor(HueId, Color.Lerp(Color.white, Tinted(cave.Glow), 0.16f));
            hollow.Wall.enableInstancing = true;
            hollow.Scars = Lit(hollow, "Scar");
            hollow.Box = new Bounds(hollow.Sill + (LivingField.From(cave.Low) + LivingField.From(cave.High)) / 2, LivingField.From(cave.High) - LivingField.From(cave.Low));

            foreach (var piece in hollow.Pieces)
            {
                piece.Object = new GameObject("Rock");
                piece.Object.transform.SetParent(hollow.Root.transform, false);
                piece.Mesh = new Mesh { name = "A cave's rock", indexFormat = piece.Places.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                piece.Mesh.SetVertices(piece.Places);
                piece.Mesh.SetNormals(piece.Normals);
                piece.Mesh.SetColors(piece.Kinds);
                piece.Mesh.SetTriangles(piece.Faces, 0);
                piece.Object.AddComponent<MeshFilter>().sharedMesh = piece.Mesh;
                piece.Look = piece.Object.AddComponent<MeshRenderer>();
                piece.Look.sharedMaterial = hollow.Wall;
                piece.Look.lightProbeUsage = LightProbeUsage.Off;
                piece.Look.reflectionProbeUsage = ReflectionProbeUsage.Off;
                // Only the outcrop stands in the sun.
                piece.Look.shadowCastingMode = piece.Outer ? ShadowCastingMode.On : ShadowCastingMode.Off;
                var id = piece.Mesh.GetEntityId();
                piece.Baking = Task.Run(() => Physics.BakeMesh(id, false));
            }

            foreach (var basin in cave.Basins)
            {
                Water(hollow, basin);
            }

            Plant(hollow);
            hollow.Up = true;
        }

        static Color Tinted(Tint of) => new Color(of.R, of.G, of.B);

        Material Lit(Hollow hollow, string shader)
        {
            var light = hollow.Light;
            var made = new Material(Resources.Load<Shader>("Shaders/" + shader)) { name = shader + " of " + hollow.Cave.Name };
            var step = light.Step;
            made.SetTexture(LightId, hollow.Dots);
            made.SetVector(FromId, hollow.Sill + LivingField.From(light.From) - Vector3.one * (step * 0.5f));
            made.SetVector(SizeId, new Vector4(1 / (light.X * step), 1 / (light.Y * step), 1 / (light.Z * step), step));
            made.SetColor(HueId, Tinted(hollow.Cave.Glow));

            return made;
        }

        void Water(Hollow hollow, Basin basin)
        {
            var disc = CaveShapes.Disc();
            var made = new GameObject(basin.Spring ? "A spring" : "Still water");
            made.transform.SetParent(hollow.Within.transform, false);
            made.transform.localPosition = LivingField.From(basin.At);
            made.transform.localRotation = Quaternion.Euler(0, hollow.Cave.Turn, 0);
            made.transform.localScale = new Vector3(basin.Wide, 1, basin.Long);
            made.AddComponent<MeshFilter>().sharedMesh = disc;
            var look = made.AddComponent<MeshRenderer>();
            var water = Lit(hollow, "Spring");
            water.SetFloat("_Wells", basin.Spring ? 1 : 0);
            water.SetVector("_Wide", new Vector4(basin.Wide, basin.Long, 0, 0));
            look.sharedMaterial = water;
            look.shadowCastingMode = ShadowCastingMode.Off;
            look.lightProbeUsage = LightProbeUsage.Off;

            if (!basin.Spring)
            {
                return;
            }

            var motes = new GameObject("Motes");
            motes.transform.SetParent(hollow.Within.transform, false);
            motes.transform.localPosition = LivingField.From(basin.At) + Vector3.up * 0.1f;
            motes.AddComponent<MeshFilter>().sharedMesh = CaveShapes.Motes(Mathf.Max(basin.Wide, basin.Long) * 1.25f, 170, 7);
            var glow = new Material(Resources.Load<Shader>("Shaders/Motes")) { name = "Motes of " + hollow.Cave.Name };
            glow.SetColor(HueId, Tinted(hollow.Cave.Glow));
            glow.SetFloat("_High", 7);
            var sparks = motes.AddComponent<MeshRenderer>();
            sparks.sharedMaterial = glow;
            sparks.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Plant(Hollow hollow)
        {
            Crop New(Mesh mesh, Material look)
            {
                look.enableInstancing = true;
                var made = new Crop { Mesh = mesh, Look = look };
                hollow.Crops.Add(made);

                return made;
            }

            Material Glows(float sways, float clear)
            {
                var made = Lit(hollow, "Glimmer");
                made.SetFloat("_Sways", sways);
                made.SetFloat("_Clear", clear);

                return made;
            }

            Material soft = Glows(0.10f, 0), glass = Glows(0, 1);
            Crop[] orchids = { New(CaveShapes.Orchid(1), soft), New(CaveShapes.Orchid(2), soft), New(CaveShapes.Orchid(3), soft) };
            Crop[] crystals = { New(CaveShapes.Crystal(1), glass), New(CaveShapes.Crystal(2), glass), New(CaveShapes.Crystal(3), glass) };
            var mushrooms = New(CaveShapes.Mushroom(), soft);
            hollow.Icicles = New(CaveShapes.Icicle(), hollow.Wall);

            for (var i = 0; i < hollow.Cave.Growths.Count; i++)
            {
                var growth = hollow.Cave.Growths[i];
                var crop = growth.Kind switch { Growth.What.Orchid => orchids[i % 3], Growth.What.Crystal => crystals[i % 3], Growth.What.Mushroom => mushrooms, _ => hollow.Icicles };
                var up = LivingField.From(growth.Up);
                crop.At.Add(Matrix4x4.TRS(hollow.Sill + LivingField.From(growth.At), Quaternion.FromToRotation(Vector3.up, growth.Kind == Growth.What.Orchid ? Vector3.Lerp(Vector3.up, up, 0.3f) : up) * Quaternion.Euler(0, growth.Turn, 0), Vector3.one * growth.Size));
            }
        }

        /// <summary>A terrain goes to another part of the land: it is made whole again.</summary>
        void Lost(Terrain terrain)
        {
            foreach (var hollow in all)
            {
                if (hollow.Cut == terrain && terrain != null)
                {
                    Cut(hollow, terrain, true);
                    hollow.Cut = null;
                }
            }
        }

        static void Cut(Hollow hollow, Terrain terrain, bool whole)
        {
            var data = terrain.terrainData;
            var size = data.holesResolution;
            var cell = data.size.x / size;
            var corner = terrain.transform.position;
            int x0 = hollow.FirstX - Mathf.RoundToInt((corner.x + Massif.Half) / cell), z0 = hollow.FirstZ - Mathf.RoundToInt((corner.z + Massif.Half) / cell), many = hollow.Cells.GetLength(0);
            int ax = Mathf.Max(0, x0), az = Mathf.Max(0, z0), bx = Mathf.Min(size, x0 + many), bz = Mathf.Min(size, z0 + many);

            if (ax >= bx || az >= bz)
            {
                return;
            }

            var cells = new bool[bz - az, bx - ax];

            for (var j = az; j < bz; j++)
            {
                for (var i = ax; i < bx; i++)
                {
                    cells[j - az, i - ax] = whole || !hollow.Cells[j - z0, i - x0];
                }
            }

            data.SetHoles(ax, az, cells);
        }

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            var focus = Game.Focus;
            look -= Time.unscaledDeltaTime;

            foreach (var hollow in all)
            {
                var far = Vector3.Distance(hollow.Sill, focus);

                if (!hollow.Known || far > Comes)
                {
                    continue;
                }

                if (!hollow.Up)
                {
                    Raise(hollow);

                    return;
                }

                // One wall a frame becomes solid.
                foreach (var piece in hollow.Pieces)
                {
                    if (!piece.Solid && piece.Baking.IsCompleted)
                    {
                        piece.Object.AddComponent<MeshCollider>().sharedMesh = piece.Mesh;
                        piece.Solid = true;
                        break;
                    }
                }

                if (look <= 0 && hollow.Cut == null && Streamer.Instance.TerrainAt(hollow.Sill.x, hollow.Sill.z) is Terrain terrain && terrain != null)
                {
                    Cut(hollow, terrain, false);
                    hollow.Cut = terrain;
                }
            }

            look = look <= 0 ? 0.25f : look;
        }

        void LateUpdate()
        {
            if (Game.Rig == null)
            {
                return;
            }

            var eye = Game.Rig.transform.position;
            near = null;
            Inside = null;

            foreach (var hollow in all)
            {
                if (!hollow.Up)
                {
                    continue;
                }

                var at = LivingField.To(eye - hollow.Sill);
                var box = hollow.Box.SqrDistance(eye);

                if (box < 60 * 60)
                {
                    near = hollow;
                }

                var within = box <= 0 && hollow.Cave.Within(at, 0.8f);
                Inside = within ? hollow : Inside;
                Show(hollow, within || Vector3.Distance(hollow.Sill, eye) < Opens, Vector3.Distance(hollow.Sill, eye) < Comes);
            }

            var day = Inside != null ? Day(Inside, eye) : 1;
            Dark = Mathf.MoveTowards(Dark, 1 - Mathf.SmoothStep(0, 1, day * 1.25f), Time.unscaledDeltaTime * (CameraRig.Photo.HasValue ? 9 : 1.1f));
            // The eyes follow more slowly than the light changes: out of doors all is white for a moment, within one sees the better the longer one is there.
            used = CameraRig.Photo.HasValue ? Dark : Mathf.Lerp(used, Dark, 1 - Mathf.Exp(-Time.unscaledDeltaTime * (used > Dark ? 1.1f : 0.7f)));

            if (Game.Rig != null)
            {
                // (Quite used to it, one sees a little more than there is light for.)
                var off = Mathf.Abs(used - Dark) < 0.01f ? 0 : (used - Dark) * (used > Dark ? 1.5f : 0.9f);
                Game.Rig.Dazzle(off + 0.40f * Mathf.Min(used, Dark));
            }

            // The mouth is lit as it is out of doors, however dark it is where one stands.
            Shader.SetGlobalVector(SkyId, RenderSettings.ambientSkyColor * 0.95f);
            Mood(eye);
        }

        /// <summary>How much of the day comes to a place of a cave.</summary>
        static float Day(Hollow hollow, Vector3 at)
        {
            var light = hollow.Light;
            var p = (at - hollow.Sill - LivingField.From(light.From)) / light.Step;
            int i = Mathf.Clamp(Mathf.RoundToInt(p.x), 0, light.X - 1), j = Mathf.Clamp(Mathf.RoundToInt(p.y), 0, light.Y - 1), k = Mathf.Clamp(Mathf.RoundToInt(p.z), 0, light.Z - 1);

            return light.Dots[((k * light.Y + j) * light.X + i) * 4 + 3] / 255f;
        }

        void Show(Hollow hollow, bool inner, bool outer)
        {
            foreach (var piece in hollow.Pieces)
            {
                var shown = inner || outer && piece.Outer;

                if (piece.Look.enabled != shown)
                {
                    piece.Look.enabled = shown;
                }
            }

            if (hollow.Within.activeSelf != inner)
            {
                hollow.Within.SetActive(inner);
            }

            if (!inner)
            {
                return;
            }

            foreach (var crop in hollow.Crops)
            {
                for (var i = 0; i < crop.At.Count; i += 500)
                {
                    Graphics.RenderMeshInstanced(new RenderParams(crop.Look) { worldBounds = hollow.Box, shadowCastingMode = ShadowCastingMode.Off }, crop.Mesh, 0, crop.At, Mathf.Min(500, crop.At.Count - i), i);
                }
            }
        }

        /// <summary>The dark, the light one carries, the echo, water that drips.</summary>
        void Mood(Vector3 eye)
        {
            if (Dark > 0.001f)
            {
                var left = Mathf.Lerp(1, 0.26f, Dark);
                RenderSettings.ambientSkyColor *= left;
                RenderSettings.ambientEquatorColor *= left;
                RenderSettings.ambientGroundColor *= left;
                RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, new Color(0.004f, 0.005f, 0.008f), Dark);
                RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, 240, Dark * Dark);
            }

            if (lamp == null && Dark > 0.05f)
            {
                lamp = new GameObject("The light one carries").AddComponent<Light>();
                lamp.transform.SetParent(transform, false);
                lamp.type = LightType.Point;
                lamp.shadows = LightShadows.None;
                lamp.color = new Color(1, 0.84f, 0.64f);
                lamp.range = 24;
            }

            if (lamp != null)
            {
                lamp.enabled = Dark > 0.05f && Lamp;
                lamp.intensity = Dark * (5.2f + 0.18f * Mathf.Sin(Time.time * 7.3f) * Mathf.Sin(Time.time * 3.1f));
                var right = Game.Rig.transform.right;
                lamp.transform.position = eye + right * 0.45f - Vector3.up * 0.25f + Game.Rig.transform.forward * 0.35f;
            }

            if (echo == null && Inside != null)
            {
                echo = Game.Rig.gameObject.AddComponent<AudioReverbFilter>();
                echo.reverbPreset = AudioReverbPreset.Cave;
            }

            if (echo != null)
            {
                echo.enabled = Dark > 0.35f;
            }

            drip -= Time.deltaTime * (Dark > 0.5f ? 1 : 0);

            if (drip < 0 && Inside != null)
            {
                drip = Random.Range(0.6f, 4.5f);
                Sound.AudioDirector.Play("drip", eye + Random.onUnitSphere * Random.Range(4f, 14), Random.Range(0.10f, 0.34f), 0.25f);
            }
        }

        /// <summary>Whether the light one carries is on.</summary>
        public static bool Lamp = true;

        // ------------------------------------------------------------------ Asked by others

        /// <summary>Whether a place lies in a cave (not merely under the land).</summary>
        public static bool In(Vector3 at)
        {
            var hollow = Instance != null ? Instance.near : null;

            return hollow != null && hollow.Box.Contains(at) && hollow.Cave.Within(LivingField.To(at - hollow.Sill), 0.45f);
        }

        /// <summary>The floor under a place in a cave; false where there is no cave, and the land's own height counts.</summary>
        public static bool Floor(Vector3 at, out float floor)
        {
            floor = 0;

            if (!In(at))
            {
                return false;
            }

            var many = Physics.RaycastNonAlloc(at + Vector3.up * 0.5f, Vector3.down, hits, 60, ~0, QueryTriggerInteraction.Ignore);
            var found = false;

            for (var i = 0; i < many; i++)
            {
                if ((hits[i].collider is MeshCollider && hits[i].collider.transform.parent == Instance.near.Root.transform || hits[i].collider is TerrainCollider) && (!found || hits[i].point.y > floor))
                {
                    floor = hits[i].point.y;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>Whether a square of the land lies at a cave's mouth: it is not dug up, or the mouth would be closed with it.</summary>
        public static bool Keeps(Vector2 middle, float side)
        {
            if (Instance != null)
            {
                foreach (var hollow in Instance.all)
                {
                    if (Mathf.Max(Mathf.Abs(hollow.Sill.x - middle.x), Mathf.Abs(hollow.Sill.z - middle.y)) < hollow.Cave.Outcrop + side * 0.5f + 1)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ A force within

        /// <summary>A force meets a cave's rock: it is not the land's affair. False: there is no cave there.</summary>
        public static bool Struck(Impact force)
        {
            var self = Instance;
            var at = LivingField.From(force.At);
            var hollow = self != null ? self.near : null;

            if (hollow == null || !hollow.Up)
            {
                return false;
            }

            var p = LivingField.To(at - hollow.Sill);
            var flat = new Vector2(at.x - hollow.Sill.x, at.z - hollow.Sill.z).magnitude;

            var inside = hollow.Cave.Within(p, 1);

            if (!inside && !(flat < hollow.Cave.Outcrop + 3 && Mathf.Abs(p.Y) < 14))
            {
                return false;
            }

            var met = self.Answer(hollow, force, at);

            if (inside || force.Kind != ImpactKind.Cut && force.Kind != ImpactKind.Blow && force.Kind != ImpactKind.Blast)
            {
                // Round the mouth grass burns and gets wet as anywhere.
                return inside;
            }

            if (!met)
            {
                // The ground by the mouth is trodden hard: dust and no pit.
                LivingField.Instance.Fx.Dust(at, Mathf.Clamp(force.Radius, 0.5f, 2));
            }

            return true;
        }

        /// <summary>An earthquake under the ground: the roof lets go what hangs on it.</summary>
        public static void Rumble(Vector3 eye, float power)
        {
            Game.Shake(0.5f);
            Sound.AudioDirector.Play("thunder", eye, 0.8f, 0.2f);

            if (Instance != null && Instance.near != null)
            {
                Instance.Shake(Instance.near, eye, 34, power * 0.1f);
            }
        }

        /// <summary>False: there is no wall of the cave near it.</summary>
        bool Answer(Hollow hollow, Impact force, Vector3 at)
        {
            var way = LivingField.From(force.Dir);
            var fx = LivingField.Instance.Fx;
            var wide = Mathf.Max(0.3f, force.Radius);

            // The wall it meets: where it goes, or the nearest.
            if (!Wall(hollow, at, way, wide + 1.2f, out var hit))
            {
                return false;
            }

            var power = force.Power;

            switch (force.Kind)
            {
                case ImpactKind.Cut:
                {
                    var edge = Vector3.ProjectOnPlane(LivingField.From(force.Edge), hit.normal).normalized;
                    Scar(hollow, hit, edge.sqrMagnitude > 0.1f ? edge : Vector3.Cross(hit.normal, Vector3.up), new Vector2(wide * 1.25f, Mathf.Clamp(0.07f + power * 0.006f, 0.08f, 0.24f)), Mark.Slit, 1, 0);
                    Chips(hit, edge, wide, power * 0.5f);
                    break;
                }
                case ImpactKind.Blow:
                case ImpactKind.Blast:
                {
                    var size = Mathf.Clamp(wide * 0.5f + power * 0.045f, 0.6f, 3.4f);
                    Scar(hollow, hit, Random.onUnitSphere, Vector2.one * size, Mark.Crater, Mathf.Clamp01(power / 22), 0);
                    Chips(hit, Random.onUnitSphere, size, power);
                    Shake(hollow, at, 4 + power * 0.55f, power / 30);
                    break;
                }
                case ImpactKind.Fire:
                case ImpactKind.Lightning:
                    Scar(hollow, hit, Random.onUnitSphere, Vector2.one * (wide * 1.15f + 0.3f), Mark.Burnt, Mathf.Clamp01(power / 20), 0);

                    if (force.Kind == ImpactKind.Lightning)
                    {
                        Shots.Burst(hit.point + hit.normal * 0.1f, 26, 7, new Color(0.75f, 0.85f, 1));
                        Chips(hit, Random.onUnitSphere, 0.5f, power * 0.4f);
                    }

                    break;
                case ImpactKind.Cold:
                    Scar(hollow, hit, Random.onUnitSphere, Vector2.one * (wide * 1.3f + power * 0.06f), Mark.Frost, Mathf.Clamp01(power / 16), 90);
                    break;
                case ImpactKind.Water:
                    Scar(hollow, hit, Random.onUnitSphere, Vector2.one * (wide * 1.5f + 0.4f), Mark.Wet, 1, 45);
                    fx.Water(new Happening { Kind = Happening.What.Splash, At = LivingField.To(hit.point), Dir = LivingField.To(hit.normal), Radius = wide, Amount = power, By = force });
                    break;
            }

            if (power > 9 && (force.Kind == ImpactKind.Blast || force.Kind == ImpactKind.Blow))
            {
                Sound.AudioDirector.Play("crack", hit.point, 0.9f, 0.2f);
            }

            return true;
        }

        static bool Wall(Hollow hollow, Vector3 at, Vector3 way, float far, out RaycastHit best)
        {
            best = default;
            best.distance = float.MaxValue;

            void Try(Vector3 from, Vector3 to, float reach, ref RaycastHit found)
            {
                var n = Physics.RaycastNonAlloc(from, to, hits, reach, ~0, QueryTriggerInteraction.Ignore);

                for (var i = 0; i < n; i++)
                {
                    if (hits[i].collider is MeshCollider && hits[i].collider.transform.parent == hollow.Root.transform && hits[i].distance < found.distance)
                    {
                        found = hits[i];
                    }
                }
            }

            if (way.sqrMagnitude > 0.1f)
            {
                Try(at - way.normalized * 0.8f, way.normalized, far + 0.8f, ref best);
            }

            if (best.collider == null)
            {
                foreach (var to in new[] { Vector3.down, Vector3.up, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                {
                    Try(at - to * 0.3f, to, far + 0.3f, ref best);
                }
            }

            return best.collider != null;
        }

        void Chips(RaycastHit hit, Vector3 along, float wide, float power)
        {
            LivingField.Instance.Fx.Rock(new Happening { Kind = Happening.What.RockBroke, At = LivingField.To(hit.point + hit.normal * 0.06f), Dir = LivingField.To(hit.normal), Radius = Mathf.Min(1.6f, wide * 0.6f), Amount = Mathf.Clamp(power * 0.02f, 0.05f, 0.5f), By = new Impact(ImpactKind.Blow, power, LivingField.To(hit.point), LivingField.To(-hit.normal), wide), Of = Matter.Bedrock });
        }

        /// <summary>A blow shakes the roof: stone icicles round about come down.</summary>
        void Shake(Hollow hollow, Vector3 at, float reach, float much)
        {
            var hanging = hollow.Icicles.At;
            var fallen = 0;

            for (var i = hanging.Count - 1; i >= 0 && fallen < 14; i--)
            {
                var foot = (Vector3)hanging[i].GetColumn(3);
                var far = Vector3.Distance(foot, at);

                if (far > reach || Random.value > Mathf.Clamp01(1.25f - far / reach) * (0.35f + much))
                {
                    continue;
                }

                var one = hanging[i];
                hanging.RemoveAt(i);
                fallen++;
                StartCoroutine(Drop(hollow, one, Random.Range(0.02f, 0.5f) + far * 0.012f));
            }
        }

        System.Collections.IEnumerator Drop(Hollow hollow, Matrix4x4 from, float wait)
        {
            yield return new WaitForSeconds(wait);

            var size = from.lossyScale.x;
            var made = new GameObject("A fallen icicle of stone");
            made.transform.SetParent(transform, false);
            made.transform.SetPositionAndRotation(from.GetColumn(3), from.rotation);
            made.transform.localScale = Vector3.one * size;
            made.AddComponent<MeshFilter>().sharedMesh = hollow.Icicles.Mesh;
            made.AddComponent<MeshRenderer>().sharedMaterial = hollow.Wall;
            var solid = made.AddComponent<CapsuleCollider>();
            (solid.radius, solid.height, solid.center) = (0.11f, 0.95f, new Vector3(0, 0.45f, 0));
            var body = made.AddComponent<Rigidbody>();
            body.mass = 30 * size;
            body.angularVelocity = Random.insideUnitSphere * 0.7f;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            LivingField.Instance.Fx.Dust(made.transform.position, 0.3f * size);
            var fast = 0f;

            for (var t = 0f; t < 6; t += Time.deltaTime)
            {
                var was = fast;
                fast = body.linearVelocity.magnitude;

                // It has struck the floor: the brittle thing goes to pieces.
                if (was > 4.5f && fast < was * 0.6f)
                {
                    Chips(new RaycastHit { point = made.transform.position, normal = Vector3.up }, Vector3.right, 0.5f * size, was * size);
                    Sound.AudioDirector.Play("crack", made.transform.position, 0.55f, 0.3f);
                    Destroy(made);

                    yield break;
                }

                yield return null;
            }

            body.isKinematic = true;
        }

        // ------------------------------------------------------------------ Marks on the walls

        enum Mark { Slit, Crater, Burnt, Frost, Wet }

        /// <summary>A mark is laid over the wall itself: the faces round the place once more, a hair before it, with where each lies in the mark.</summary>
        void Scar(Hollow hollow, RaycastHit hit, Vector3 along, Vector2 half, Mark kind, float much, float lasts)
        {
            var normal = hit.normal;
            along = Vector3.ProjectOnPlane(along, normal).normalized;
            var across = Vector3.Cross(normal, along);
            var middle = hit.point - hollow.Sill;
            var reach = Mathf.Max(half.x, half.y) * 1.1f;
            var places = new List<Vector3>();
            var normals = new List<Vector3>();
            var where = new List<Vector4>();
            var colours = new List<Color32>();
            var faces = new List<int>();
            var seed = (byte)Random.Range(0, 256);

            foreach (var piece in hollow.Pieces)
            {
                if (piece.Mesh.bounds.SqrDistance(middle) > reach * reach)
                {
                    continue;
                }

                var known = new Dictionary<int, int>();

                for (var f = 0; f < piece.Faces.Length; f += 3)
                {
                    Vector3 a = piece.Places[piece.Faces[f]] - middle, b = piece.Places[piece.Faces[f + 1]] - middle, c = piece.Places[piece.Faces[f + 2]] - middle;

                    if (a.sqrMagnitude > reach * reach * 2.3f && b.sqrMagnitude > reach * reach * 2.3f && c.sqrMagnitude > reach * reach * 2.3f || Vector3.Dot(Vector3.Cross(b - a, c - a), normal) <= 0)
                    {
                        continue;
                    }

                    // Nothing of it lies in the mark's own square.
                    float u0 = Vector3.Dot(a, along), u1 = Vector3.Dot(b, along), u2 = Vector3.Dot(c, along), v0 = Vector3.Dot(a, across), v1 = Vector3.Dot(b, across), v2 = Vector3.Dot(c, across);

                    if (Mathf.Min(u0, u1, u2) > half.x || Mathf.Max(u0, u1, u2) < -half.x || Mathf.Min(v0, v1, v2) > half.y || Mathf.Max(v0, v1, v2) < -half.y)
                    {
                        continue;
                    }

                    for (var k = 0; k < 3; k++)
                    {
                        var corner = piece.Faces[f + k];

                        if (!known.TryGetValue(corner, out var index))
                        {
                            known[corner] = index = places.Count;
                            var p = piece.Places[corner] - middle;
                            places.Add(piece.Places[corner] + piece.Normals[corner] * 0.012f);
                            normals.Add(piece.Normals[corner]);
                            where.Add(new Vector4(Vector3.Dot(p, along) / half.x, Vector3.Dot(p, across) / half.y, Time.timeSinceLevelLoad, lasts));
                            colours.Add(new Color32((byte)((int)kind * 50), seed, (byte)(255 * much), piece.Kinds[corner].g));
                        }

                        faces.Add(index);
                    }
                }
            }

            if (faces.Count == 0)
            {
                return;
            }

            var mesh = new Mesh { name = "A mark on a cave's wall" };
            mesh.SetVertices(places);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, where);
            mesh.SetColors(colours);
            mesh.SetTriangles(faces, 0);
            var made = new GameObject("Mark");
            made.transform.SetParent(hollow.Root.transform, false);
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            var shown = made.AddComponent<MeshRenderer>();
            shown.sharedMaterial = hollow.Scars;
            shown.shadowCastingMode = ShadowCastingMode.Off;
            shown.lightProbeUsage = LightProbeUsage.Off;
            scars.Add((made, mesh));

            while (scars.Count > MostScars)
            {
                Destroy(scars[0].made);
                Destroy(scars[0].mesh);
                scars.RemoveAt(0);
            }
        }
    }
}
