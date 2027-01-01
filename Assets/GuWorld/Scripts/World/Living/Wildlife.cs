using System.Collections.Generic;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The small life round the camera: who lives here and is up now comes from the rules (<see cref="Beasts"/>), how
    /// each flies or swims is worked out in the shader (GuWorld/Life), so a glade of butterflies costs a draw call.
    /// Twice a day, in fair weather, a flock of the bright birds passes over.
    /// </summary>
    public class Wildlife : MonoBehaviour
    {
        /// <summary>How a kind moves, and how far off it is seen.</summary>
        sealed class Way
        {
            public float Range, Rise, Speed, Flap, Swing, Lift, Wag, Drop, Depth = 6, Spin, Drift, Steady, Glow, Least, Far = 50;
            /// <summary>Its range goes by its size; how far its head goes down as it fishes (m); within how many metres its whole model is drawn.</summary>
            public float Grows, Nod, Near = 8;
        }

        static readonly Dictionary<Beast, Way> ways = new Dictionary<Beast, Way>
        {
            [Beast.Cricket] = new Way { Range = 0.9f, Rise = 0.35f, Speed = 0.45f, Flap = 14, Swing = 0.5f, Lift = 0.4f, Glow = 9, Least = 0.0035f, Far = 85, Near = 6 },
            [Beast.Butterfly] = new Way { Range = 1.3f, Rise = 0.35f, Speed = 0.9f, Flap = 6.5f, Swing = 1.05f, Lift = 0.35f, Far = 45, Near = 10 },
            [Beast.Bee] = new Way { Range = 0.7f, Rise = 0.25f, Speed = 1.8f, Flap = 23, Swing = 0.7f, Lift = 0.2f, Far = 22, Near = 6 },
            [Beast.Fish] = new Way { Range = 1.6f, Rise = 0.05f, Speed = 0.32f, Flap = 0.9f, Wag = 0.22f, Far = 75, Grows = 1, Near = 16 },
            [Beast.Leaf] = new Way { Range = 0.45f, Rise = 0.1f, Speed = 1.1f, Drop = 0.75f, Depth = 9, Spin = 2.4f, Drift = 0.5f, Far = 48 },
            [Beast.Petal] = new Way { Range = 0.35f, Rise = 0.08f, Speed = 1.2f, Drop = 0.42f, Depth = 7, Spin = 3.1f, Drift = 0.45f, Far = 34 },
            [Beast.Pollen] = new Way { Range = 0.8f, Rise = 0.3f, Speed = 0.35f, Drop = 0.05f, Depth = 4, Spin = 0.3f, Drift = 0.1f, Glow = 0.8f, Least = 0.0011f, Far = 26 },
            [Beast.Bird] = new Way { Range = 0.5f, Rise = 0.3f, Speed = 0.6f, Flap = 2.3f, Swing = 0.55f, Lift = 0.12f, Steady = 1, Far = 700, Near = 30 },
            [Beast.Dragonfly] = new Way { Range = 1.4f, Rise = 0.18f, Speed = 0.8f, Flap = 19, Swing = 0.32f, Lift = 0.06f, Far = 38, Near = 8 },
            [Beast.Heron] = new Way { Steady = 1, Nod = 0.34f, Far = 320, Near = 30 },
            [Beast.Kite] = new Way { Range = 55, Rise = 5, Speed = 0.11f, Flap = 0.22f, Swing = 0.10f, Lift = 0.14f, Far = 900, Near = 60 },
        };

        sealed class Swarm
        {
            public Beast Kind;
            public Mesh Mesh;
            public Material Material;
            public readonly List<Matrix4x4> At = new List<Matrix4x4>();
        }

        static readonly int awake = Shader.PropertyToID("_Awake");

        readonly Dictionary<int, Swarm> swarms = new Dictionary<int, Swarm>();
        readonly Dictionary<long, List<BeastHome>> cells = new Dictionary<long, List<BeastHome>>();
        readonly List<BeastHome> flock = new List<BeastHome>();
        /// <summary>The herons and the kites of the bare mountain: seen from farther than the cells are asked for.</summary>
        readonly List<BeastHome> great = new List<BeastHome>();
        WorldPlan plan;
        Shader shader;
        Vector3 asked = new Vector3(float.MaxValue, 0, 0);
        float wait;
        Vector3 flockFrom, flockWay;
        float flockAge = -1;
        float lastHour = -1;

        /// <summary>How many creatures are drawn now (for the test).</summary>
        public static int Drawn { get; private set; }

        public static Wildlife Instance { get; private set; }

        public static Wildlife Make(Transform parent, WorldPlan plan)
        {
            var root = new GameObject("Wildlife");
            root.transform.SetParent(parent, false);
            var life = root.AddComponent<Wildlife>();
            life.plan = plan;
            life.shader = Resources.Load<Shader>("Shaders/Life");
            Instance = life;

            if (Massif.On)
            {
                life.great.AddRange(Beasts.Herons(plan));
                life.great.AddRange(Beasts.Kites(plan));
            }

            return life;
        }

        void OnDestroy()
        {
            foreach (var swarm in swarms.Values)
            {
                Destroy(swarm.Mesh);
                Destroy(swarm.Material);
            }
        }

        /// <summary>The swarm of one model of a kind, near by or farther off; null when its file is not there.</summary>
        Swarm Of(Beast kind, int model, float distance)
        {
            var level = distance < ways[kind].Near ? 0 : 1;
            var key = ((int)kind * 16 + model) * 2 + level;

            if (swarms.TryGetValue(key, out var swarm))
            {
                return swarm.Mesh != null ? swarm : null;
            }

            swarms[key] = swarm = new Swarm { Kind = kind };
            var file = Resources.Load<TextAsset>($"Flora/Life_{kind}_{model + 1}");

            if (file == null || shader == null)
            {
                return null;
            }

            var way = ways[kind];
            swarm.Mesh = Forest.MeshOf(Authored.Read(file.bytes, null).Lods[level], kind + " " + level, out _);
            swarm.Mesh.UploadMeshData(true);
            Resources.UnloadAsset(file);
            var material = swarm.Material = new Material(shader) { name = "Life " + kind, enableInstancing = true };
            material.SetFloat("_Range", way.Range);
            material.SetFloat("_Rise", way.Rise);
            material.SetFloat("_Speed", way.Speed);
            material.SetFloat("_Flap", way.Flap);
            material.SetFloat("_Swing", way.Swing);
            material.SetFloat("_Lift", way.Lift);
            material.SetFloat("_Wag", way.Wag);
            material.SetFloat("_Drop", way.Drop);
            material.SetFloat("_Depth", way.Drop > 0 ? way.Depth : 0);
            material.SetFloat("_Spin", way.Spin);
            material.SetFloat("_Drift", way.Drift);
            material.SetFloat("_Steady", way.Steady);
            material.SetFloat("_Glow", way.Glow);
            material.SetFloat("_Least", way.Least);
            material.SetFloat("_Far", way.Far);
            material.SetFloat("_Grows", way.Grows);
            material.SetFloat("_Nod", way.Nod);

            return swarm;
        }

        void Update()
        {
            var camera = Game.Rig != null ? Game.Rig.Camera : null;
            Drawn = 0;

            if (camera == null || plan == null || shader == null || !Game.Playing)
            {
                return;
            }

            var at = camera.transform.position;
            wait -= Time.deltaTime;

            // New homes as one walks: a cell or two at a time, looked up again only after some steps.
            if ((at - asked).sqrMagnitude > 9 || wait <= 0)
            {
                asked = at;
                wait = 3;

                if (cells.Count > 600)
                {
                    cells.Clear();
                }

                Gather(at);
            }

            Fly(at);

            foreach (var swarm in swarms.Values)
            {
                if (swarm.Mesh == null || swarm.At.Count == 0)
                {
                    continue;
                }

                var up = (swarm.Kind == Beast.Bird ? 1 : Beasts.Awake(swarm.Kind, Atmosphere.Hour, Atmosphere.Sky)) * Stirs(swarm.Kind);

                if (up <= 0.001f)
                {
                    continue;
                }

                swarm.Material.SetFloat(awake, up);
                var way = new RenderParams(swarm.Material) { worldBounds = new Bounds(at, Vector3.one * (ways[swarm.Kind].Far * 2 + 40)), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Drawn += Mathf.RoundToInt(swarm.At.Count * up);

                for (var i = 0; i < swarm.At.Count; i += 500)
                {
                    Graphics.RenderMeshInstanced(way, swarm.Mesh, 0, swarm.At, Mathf.Min(500, swarm.At.Count - i), i);
                }
            }
        }

        /// <summary>The share of a kind that the time of the year and the warmth leave awake (all of it in the old world).</summary>
        static float Stirs(Beast kind) => Massif.On ? Climate.Stirs(kind, Seasons.D, Seasons.Warmth(Game.Focus.y)) : 1;

        void Gather(Vector3 at)
        {
            foreach (var swarm in swarms.Values)
            {
                if (swarm.Kind != Beast.Bird)
                {
                    swarm.At.Clear();
                }
            }

            var reach = Quality.Level >= 2 ? 88f : Quality.Level == 1 ? 64f : 40f;
            var few = Quality.Level >= 1 ? 1f : 0.5f;
            var steps = Mathf.CeilToInt(reach / Beasts.CellSize);
            var mx = Mathf.FloorToInt(at.x / Beasts.CellSize);
            var mz = Mathf.FloorToInt(at.z / Beasts.CellSize);
            // Homes are looked for in a new cell; two at a time, so no frame waits for them.
            var fresh = 2;

            for (var z = -steps; z <= steps; z++)
            {
                for (var x = -steps; x <= steps; x++)
                {
                    var key = (long)(mx + x) << 32 | (uint)(mz + z);

                    if (!cells.TryGetValue(key, out var homes))
                    {
                        if (fresh-- <= 0)
                        {
                            wait = 0;
                            continue;
                        }

                        cells[key] = homes = new List<BeastHome>();
                        Beasts.Cell(plan, mx + x, mz + z, homes);
                    }

                    foreach (var home in homes)
                    {
                        // Its own size stands for its number: the same half is left out every time.
                        if (few >= 1 || Mathf.Repeat(home.Size * 97.31f, 1) < few)
                        {
                            Put(home, at, reach + 16);
                        }
                    }
                }
            }

            for (var i = 0; i < plan.Waters.Pools.Count; i++)
            {
                var pool = plan.Waters.Pools[i];
                var off = new Vector2(pool.At.X - at.x, pool.At.Z - at.z).magnitude;

                if (off < pool.Radius + 60)
                {
                    var homes = new List<BeastHome>();
                    Beasts.Pool(i, pool, homes);

                    foreach (var home in homes)
                    {
                        Put(home, at, 200);
                    }
                }
            }

            foreach (var home in great)
            {
                Put(home, at, ways[home.Kind].Far + ways[home.Kind].Range * 1.5f);
            }
        }

        void Put(in BeastHome home, Vector3 at, float reach)
        {
            var place = LivingField.From(home.At);

            var off = (place - at).magnitude;

            if (off > reach)
            {
                return;
            }

            Of(home.Kind, home.Model, off)?.At.Add(Matrix4x4.TRS(place, Quaternion.Euler(0, home.Turn, 0), Vector3.one * home.Size));
        }

        /// <summary>Where the n-th nearest of a kind is at this moment and which way it looks (as Life.shader moves it; for the test's close-ups).</summary>
        public bool Where(Beast kind, Vector3 near, int n, out Vector3 at, out Vector3 ahead)
        {
            at = ahead = Vector3.zero;
            var up = (kind == Beast.Bird ? 1 : Beasts.Awake(kind, Atmosphere.Hour, Atmosphere.Sky)) * Stirs(kind);
            var all = new List<(float off, Matrix4x4 place, float number)>();

            foreach (var swarm in swarms.Values)
            {
                foreach (var place in swarm.Kind == kind ? swarm.At : new List<Matrix4x4>())
                {
                    var number = Mathf.Repeat(place.lossyScale.x * 97.31f, 1);

                    if (up * 1.06f - number > 0.06f)
                    {
                        all.Add((new Vector2(place.m03 - near.x, place.m23 - near.z).sqrMagnitude, place, number));
                    }
                }
            }

            if (all.Count <= n)
            {
                return false;
            }

            all.Sort((a, b) => a.off.CompareTo(b.off));
            var (_, home, own) = all[n];
            var way = ways[kind];
            var size = home.lossyScale.x;
            var wide = Mathf.Lerp(1, size, way.Grows);

            Vector3 Way(float t) => new Vector3(
                (Mathf.Sin(t + own * 6.283f) + 0.45f * Mathf.Sin(t * 2.7f + own * 57.3f)) * way.Range,
                (Mathf.Sin(t * 1.7f + own * 57.3f) + 0.5f * Mathf.Sin(t * 3.9f + own * 141.1f)) * way.Rise,
                (Mathf.Sin(t + own * 6.283f + 1.571f) + 0.45f * Mathf.Sin(t * 2.3f + own * 141.1f)) * way.Range) * wide;

            var now = Time.time * way.Speed;
            var off = Way(now);
            at = new Vector3(home.m03, home.m13, home.m23) + off;
            ahead = way.Steady > 0.5f ? new Vector3(home.m02, 0, home.m22) : Way(now + 0.04f) - off;
            ahead.y = 0;
            ahead.Normalize();

            return true;
        }

        // ------------------------------------------------------------------ The flock

        /// <summary>Sends a flock over the place now (the hours do it by themselves; the test asks for it).</summary>
        public void Send(Vector3 over, float turn, float high = 26, float ahead = 0)
        {
            flock.Clear();
            flock.AddRange(Beasts.Flock(Mathf.RoundToInt(over.x * 7 + over.z) ^ (Game.Session?.State.Day ?? 0)));
            flockWay = Quaternion.Euler(0, turn, 0) * Vector3.forward;
            var top = over;
            top.y = Mathf.Max(Game.Ground(over).y, over.y) + high;
            flockFrom = top - flockWay * (260 - ahead);
            flockAge = 0;
        }

        void Fly(Vector3 at)
        {
            var hour = Atmosphere.Hour;

            if (lastHour >= 0 && hour > lastHour && hour - lastHour < 1 && flockAge < 0 && Beasts.FlockWeather(Atmosphere.Sky))
            {
                foreach (var when in Beasts.Flocks(Game.Session?.State.Day ?? 0))
                {
                    if (when > lastHour && when <= hour)
                    {
                        Send(at + Quaternion.Euler(0, when * 777, 0) * Vector3.forward * 30, when * 1313);
                    }
                }
            }

            lastHour = hour;

            foreach (var swarm in swarms.Values)
            {
                if (swarm.Kind == Beast.Bird)
                {
                    swarm.At.Clear();
                }
            }

            if (flockAge < 0)
            {
                return;
            }

            flockAge += Time.deltaTime;
            var gone = flockAge * 11;

            if (gone > 620)
            {
                flockAge = -1;
                return;
            }

            var turn = Quaternion.LookRotation(flockWay);
            var front = flockFrom + flockWay * gone + Vector3.up * (Mathf.Sin(flockAge * 0.45f) * 2.5f);

            foreach (var bird in flock)
            {
                var place = front + turn * LivingField.From(bird.At);
                Of(Beast.Bird, bird.Model, (place - at).magnitude)?.At.Add(Matrix4x4.TRS(place, turn, Vector3.one * bird.Size));
            }
        }
    }
}
