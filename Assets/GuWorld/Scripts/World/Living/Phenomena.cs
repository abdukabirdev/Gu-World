using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// What is called up and then goes on by itself for a while: a whirlwind, a wave, molten rock, hail, a poisonous fog, a row of
    /// icy spikes, an earthquake. Each works upon the world by plain forces, and feels every force that others use: fire makes the
    /// whirlwind burn and the fog flash up, water and cold set the lava, a blow breaks the spikes.
    /// </summary>
    public sealed class Phenomena : MonoBehaviour
    {
        abstract class Lasting
        {
            public Vector3 At;
            /// <summary>A part of its life; false when it is over.</summary>
            public abstract bool Live(float dt);
            public virtual void Feel(in Impact force) { }
            public virtual void Close() { }

            /// <summary>It works upon the world, and does not feel that itself.</summary>
            protected void Strikes(in Impact force, bool ground = true)
            {
                var before = acts;
                acts = this;
                LivingField.Strike(force, ground);
                acts = before;
            }
        }

        static Phenomena instance;

        /// <summary>All of it goes at once; what comes next begins anew.</summary>
        public static void End()
        {
            if (instance != null)
            {
                DestroyImmediate(instance.gameObject);
            }
        }

        static Lasting acts;
        readonly List<Lasting> all = new List<Lasting>(), born = new List<Lasting>();

        static V3 To(Vector3 v) => LivingField.To(v);

        static Phenomena Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new GameObject("Phenomena").AddComponent<Phenomena>();
                    LivingField.Felt += Told;
                }

                return instance;
            }
        }

        public static int Count => instance != null ? instance.all.Count : 0;

        /// <summary>Where the last one that was called up is now.</summary>
        public static Vector3? Newest
        {
            get
            {
                var from = instance == null ? null : instance.born.Count > 0 ? instance.born : instance.all;

                return from != null && from.Count > 0 ? from[from.Count - 1].At : (Vector3?)null;
            }
        }

        static void Told(Impact force)
        {
            if (instance == null)
            {
                return;
            }

            foreach (var one in instance.all)
            {
                if (one != acts)
                {
                    one.Feel(force);
                }
            }
        }

        public static void Call(Casting.Kind kind, Vector3 eye, Vector3 way, Vector3 level)
        {
            var self = Instance;

            switch (kind.Spell)
            {
                case Spell.Whirl:
                    self.Add(new Whirl(Casting.Foot(eye, way, 90, 22), level, kind.Power, kind.Radius), 3);
                    break;
                case Spell.Wave:
                    // (From the air it gets up a little before the place one looks at, and runs over it.)
                    self.Add(new Wave(Casting.Aloft(eye) > 3 ? Casting.Foot(eye, way, 60, 20) - level * 9 + Vector3.up * 1.7f : eye + level * 3.5f, level, kind.Power), 3);
                    break;
                case Spell.Lava:
                    self.Molten().Opens(Casting.Foot(eye, way, 70, 10));
                    break;
                case Spell.Hail:
                    self.Add(new Hail(Casting.Foot(eye, way, 90, 16), kind.Radius), 2);
                    break;
                case Spell.Fog:
                    self.Add(new Fog(Casting.Foot(eye, way, 60, 14), kind.Radius), 3);
                    break;
                case Spell.Spikes:
                    self.Add(new Spikes(eye, way, level, kind.Power, kind.Radius), 6);
                    break;
                default:
                    self.Add(new Quake(Casting.Foot(eye, way, 60, 14), kind.Power, kind.Radius), 1);
                    break;
            }
        }

        /// <summary>One more of a kind; the oldest of them ends where there are too many.</summary>
        void Add(Lasting one, int most)
        {
            var same = all.FindAll(other => other.GetType() == one.GetType());

            if (same.Count >= most)
            {
                same[0].Close();
                all.Remove(same[0]);
            }

            born.Add(one);
        }

        Lavas Molten()
        {
            foreach (var one in all)
            {
                if (one is Lavas there)
                {
                    return there;
                }
            }

            foreach (var one in born)
            {
                if (one is Lavas there)
                {
                    return there;
                }
            }

            var made = new Lavas();
            born.Add(made);

            return made;
        }

        void Update()
        {
            all.AddRange(born);
            born.Clear();
            var dt = Mathf.Min(Time.deltaTime, 0.05f);

            for (var i = all.Count - 1; i >= 0 && dt > 0; i--)
            {
                if (i < all.Count && !all[i].Live(dt))
                {
                    all[i].Close();
                    all.RemoveAt(i);
                }
            }
        }

        void OnDestroy()
        {
            LivingField.Felt -= Told;

            foreach (var one in all)
            {
                one.Close();
            }

            instance = null;
        }

        // ------------------------------------------------------------------ Said of a place

        static LivingWorld Rules => LivingField.Instance != null ? LivingField.Instance.Rules : null;

        /// <summary>How deep the water is there.</summary>
        static float Wet(float x, float z) => Rules != null && Rules.Water(x, z) is float face ? Mathf.Max(0, face - Rules.Ground(x, z)) : 0;

        /// <summary>The ground, or the water's face over it.</summary>
        static float Floor(Vector3 at) => Mathf.Max(Ground.SampleHeight(at), LivingField.Top(at.x, at.z));

        /// <summary>Whether fire burns within a metre or two of a place.</summary>
        static bool Burns(Vector3 at, int reach)
        {
            if (Rules == null || Rules.Fire.Burning == 0)
            {
                return false;
            }

            for (var z = -reach; z <= reach; z++)
            {
                for (var x = -reach; x <= reach; x++)
                {
                    if (Rules.Fire.Lit(at.x + x, at.z + z))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        static Color Lit(Color colour)
        {
            var day = LivingFx.Day;

            return new Color(colour.r * day, colour.g * day, colour.b * day, colour.a);
        }

        // ------------------------------------------------------------------ A whirlwind

        /// <summary>
        /// It goes its own way over the land and takes up what it finds: leaves and dust, the water of a river, the flames of a fire, the
        /// cold of a frost. What it has taken up it is, for as long as that lasts: a pillar of fire lights what it comes by.
        /// </summary>
        sealed class Whirl : Lasting
        {
            const int Round = 28, High = 24, Grains = 240, Puffs = 46;
            const float Tall = 38, Lasts = 30;
            readonly GameObject body;
            readonly Mesh mesh;
            readonly Material look;
            readonly Vector3[] corners = new Vector3[(Round + 1) * High], ways = new Vector3[(Round + 1) * High];
            readonly Color[] colours = new Color[(Round + 1) * High];
            readonly Vector3[] bends = new Vector3[High];
            readonly Swarm grains = new Swarm("What the whirlwind carries", Grains, null), dust = new Swarm("The whirlwind's dust", Puffs, Blaze.Smoke);
            readonly Vector4[] own = new Vector4[Grains], ownPuff = new Vector4[Puffs];
            readonly Light lamp;
            readonly float power, radius, seed = Random.Range(0, 99f);
            Vector3 way;
            float age, beat, turn, fire, water, cold, poison, charged, owed, sounds;
            int quarter;

            public Whirl(Vector3 at, Vector3 level, float power, float radius)
            {
                (At, way, this.power, this.radius) = (at, level, power, radius);
                mesh = new Mesh { name = "Whirlwind" };
                mesh.MarkDynamic();
                var uv = new Vector2[corners.Length];
                var faces = new List<int>();

                for (var j = 0; j < High; j++)
                {
                    for (var i = 0; i <= Round; i++)
                    {
                        var v = j * (Round + 1) + i;
                        uv[v] = new Vector2(i / (float)Round, Level(j));

                        if (j < High - 1 && i < Round)
                        {
                            faces.AddRange(new[] { v, v + Round + 1, v + 1, v + 1, v + Round + 1, v + Round + 2 });
                        }
                    }

                    bends[j] = at;
                }

                mesh.SetVertices(corners);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(faces, 0);
                look = new Material(Resources.Load<Shader>("Shaders/Funnel")) { name = "Whirlwind" };
                body = Shots.Shape("Whirlwind", mesh, look);
                lamp = body.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.shadows = LightShadows.None;
                lamp.range = 34;
                lamp.enabled = false;

                for (var i = 0; i < Grains; i++)
                {
                    own[i] = new Vector4(Random.value * Mathf.PI * 2, Mathf.Pow(Random.value, 1.7f), Random.Range(0.85f, 1.7f), Random.Range(0.6f, 1.4f));
                }

                for (var i = 0; i < Puffs; i++)
                {
                    ownPuff[i] = new Vector4(Random.value * Mathf.PI * 2, i < Puffs / 2 ? Random.value * 0.07f : Random.value * 0.9f, Random.Range(0.9f, 1.5f), Random.Range(0.6f, 1.4f));
                }

                grains.Count = Grains;
                dust.Count = Puffs;
            }

            static float Level(int j) => Tall * Mathf.Pow(j / (High - 1f), 1.25f);
            /// <summary>How wide it is at a height: a stalk, then it opens like a flower.</summary>
            float Wide(float high) => radius * (0.20f + 0.10f * Mathf.Exp(-high * 0.8f) + 1.55f * Mathf.Pow(high / Tall, 1.5f));

            float Full => Mathf.Clamp01(age / 1.8f) * Mathf.Clamp01((Lasts - age) / 4);

            Vector3 Axis(float high)
            {
                var t = Mathf.Pow(Mathf.Clamp01(high / Tall), 1 / 1.25f) * (High - 1);
                var j = Mathf.Min(High - 2, (int)t);

                return Vector3.Lerp(bends[j], bends[j + 1], t - j);
            }

            public override bool Live(float dt)
            {
                age += dt;
                var wander = Mathf.Sin(age * 0.55f + seed) * 34 + Mathf.Sin(age * 1.3f + seed * 2) * 16;
                var wind = LivingField.Wind;
                var goes = (Quaternion.Euler(0, wander, 0) * way * 4.6f + new Vector3(wind.x, 0, wind.y) * 0.25f) * Mathf.Clamp01((age - 0.8f) / 1.5f);
                At += goes * dt;
                At.y = Mathf.Lerp(At.y, Floor(At), 1 - Mathf.Exp(-dt * 6));
                turn += dt * (5.5f + 2 * fire);
                Takes(dt);

                beat -= dt;

                if (beat <= 0 && Full > 0.3f)
                {
                    beat = 0.24f;
                    Blows(goes);
                }

                Shape(dt, goes);
                Carries(dt);
                Flames(dt);

                sounds -= dt;

                if (sounds <= 0)
                {
                    sounds = 1.1f;
                    Sound.AudioDirector.Play("whoosh", At + Vector3.up * 3, Full, 0.45f);
                }

                return age < Lasts;
            }

            /// <summary>What lies under it goes up into it, and is spent by and by.</summary>
            void Takes(float dt)
            {
                var wet = Wet(At.x, At.z) > 0.15f;
                water = Mathf.MoveTowards(water, wet ? 1 : 0, dt * (wet ? 0.9f : 0.16f));
                fire = Mathf.MoveTowards(fire, wet ? 0 : Burns(At, 2) ? 1 : fire > 0.5f ? 0.45f : 0, dt * (wet ? 1.2f : Burns(At, 2) ? 1.1f : 0.10f));
                cold = Mathf.MoveTowards(cold, Massif.On && Seasons.Deep(At) > 0.03f ? 0.8f : 0, dt * 0.25f);
                poison = Mathf.MoveTowards(poison, 0, dt * 0.07f);
                charged = Mathf.MoveTowards(charged, 0, dt * 0.25f);
            }

            /// <summary>Its wind goes round it: each beat another side of it feels that.</summary>
            void Blows(Vector3 goes)
            {
                quarter = (quarter + 1) % 4;
                var out_ = Quaternion.Euler(0, quarter * 90 + age * 40, 0) * Vector3.forward;
                var along = Vector3.Cross(Vector3.up, out_);
                var at = At + out_ * radius * 0.55f + Vector3.up * 1.2f;
                Strikes(new Impact(ImpactKind.Wind, power * Full * 0.75f, To(at), To((along * 1.1f - out_ * 0.45f + Vector3.up * 0.55f + goes * 0.05f).normalized), radius * 0.95f), false);

                if (quarter == 0)
                {
                    // In its very middle it pulls upward.
                    Strikes(new Impact(ImpactKind.Wind, power * Full, To(At + Vector3.up * 0.8f), To((Vector3.up + goes * 0.08f).normalized), radius * 0.6f), false);
                }

                if (fire > 0.35f && quarter % 2 == 0)
                {
                    Strikes(new Impact(ImpactKind.Fire, 5 * fire, To(At + out_ * radius * 0.3f), new V3(0, -1, 0), 1.7f));
                }

                if (cold > 0.5f && quarter == 1)
                {
                    Strikes(new Impact(ImpactKind.Cold, 5 * cold, To(At), new V3(0, -1, 0), 2.6f));
                }

                if (water > 0.3f && quarter == 2)
                {
                    if (Wet(At.x, At.z) > 0.15f)
                    {
                        Swell.Boil(At, 2.6f, 0.5f, 0.9f, 0.9f);
                    }
                    else
                    {
                        // What it has drunk comes down where it goes: it puts fires out.
                        Strikes(new Impact(ImpactKind.Water, 3 * water, To(At + out_ * radius * 0.5f), new V3(0, -1, 0), 2.4f));
                    }
                }

                if (charged > 0.2f && Random.value < 0.5f)
                {
                    var high = Random.Range(6, 20f);
                    Lightning.Strike(Axis(high) + out_ * Wide(high), At + out_ * Random.Range(2, 5f));
                }
            }

            void Shape(float dt, Vector3 goes)
            {
                for (var j = 0; j < High; j++)
                {
                    var high = Level(j);
                    // The top comes after the foot, and sways of its own.
                    var sways = new Vector3(Mathf.Sin(age * 1.1f + high * 0.14f + seed), 0, Mathf.Cos(age * 0.9f + high * 0.17f)) * (high * 0.055f);
                    var goal = At + sways - goes * (high * 0.035f);
                    bends[j] = Vector3.Lerp(bends[j], new Vector3(goal.x, At.y + high, goal.z), 1 - Mathf.Exp(-dt * Mathf.Lerp(20, 1.6f, high / Tall)));
                    bends[j].y = At.y + high;
                    var wide = Wide(high) * Mathf.Lerp(0.4f, 1, Full);
                    var thick = Full * Mathf.Clamp01(0.35f + high * 0.6f) * Mathf.Clamp01((Tall - high) / 14);

                    for (var i = 0; i <= Round; i++)
                    {
                        var a = i * Mathf.PI * 2 / Round;
                        var out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                        var v = j * (Round + 1) + i;
                        corners[v] = bends[j] - At + out_ * wide * (1 + 0.08f * Mathf.Sin(a * 3 + age * 5 + high * 0.4f));
                        ways[v] = out_;
                        colours[v] = new Color(1, 1, 1, thick);
                    }
                }

                body.transform.position = At;
                mesh.SetVertices(corners);
                mesh.SetNormals(ways);
                mesh.SetColors(colours);
                mesh.bounds = new Bounds(Vector3.up * Tall * 0.5f, new Vector3(44, Tall + 6, 44));
                var tint = Color.Lerp(new Color(0.46f, 0.42f, 0.36f), new Color(0.62f, 0.71f, 0.75f), water);
                tint = Color.Lerp(tint, new Color(0.86f, 0.91f, 0.97f), cold * 0.9f);
                tint = Color.Lerp(tint, new Color(0.45f, 0.56f, 0.20f), poison);
                look.SetColor("_Colour", tint);
                look.SetFloat("_Fire", fire);
                look.SetFloat("_Turn", turn);
            }

            void Carries(float dt)
            {
                var leaf = Massif.On && Seasons.Deep(At) > 0.03f ? new Color(0.9f, 0.94f, 1) : new Color(0.34f, 0.36f, 0.16f);
                leaf = Color.Lerp(leaf, new Color(0.85f, 0.92f, 0.96f), water);

                for (var i = 0; i < Grains; i++)
                {
                    var g = own[i];
                    g.x += dt * 5.2f * g.w / Mathf.Max(0.6f, g.z * (0.5f + g.y * 1.3f));
                    g.y += dt * 0.16f * g.w;

                    if (g.y > 1)
                    {
                        g.y = 0;
                        g.z = Random.Range(0.85f, 1.9f);
                    }

                    own[i] = g;
                    var high = Tall * 0.75f * g.y + 0.2f;
                    var at = Axis(high) + new Vector3(Mathf.Cos(-g.x), 0, Mathf.Sin(-g.x)) * (Wide(high) * g.z + 0.3f);
                    var colour = Color.Lerp(leaf, new Color(0.25f, 0.20f, 0.15f), g.w - 0.6f);
                    colour = Lit(colour);
                    colour = Color.Lerp(colour, new Color(1, 0.55f, 0.18f), fire * (i % 3 == 0 ? 1 : 0.35f));
                    colour.a = Full * Mathf.Clamp01((1 - g.y) * 4);
                    grains.Set(i, at, Random.Range(0.9f, 1.1f) * (0.07f + 0.13f * g.w), colour, g.x * 200);
                }

                for (var i = 0; i < Puffs; i++)
                {
                    var g = ownPuff[i];
                    g.x += dt * 2.6f * g.w / Mathf.Max(0.6f, g.z);
                    ownPuff[i] = g;
                    var low = g.y < 0.08f;
                    var high = Tall * 0.8f * g.y + 0.5f;
                    var at = Axis(high) + new Vector3(Mathf.Cos(-g.x), 0, Mathf.Sin(-g.x)) * (Wide(high) * g.z + (low ? 1.2f + 0.8f * g.w : 0));
                    var colour = Color.Lerp(new Color(0.47f, 0.42f, 0.35f), new Color(0.88f, 0.92f, 0.96f), Mathf.Max(water, cold));
                    colour = Lit(Color.Lerp(colour, new Color(0.42f, 0.52f, 0.18f), poison));
                    colour = Color.Lerp(colour, new Color(0.24f, 0.18f, 0.15f), fire * 0.7f);
                    colour.a = Full * (low ? 0.34f : 0.16f);
                    dust.Set(i, at, low ? 2.6f + g.w : 3 + 5 * g.y, colour, g.x * 30);
                }

                grains.Show();
                dust.Show();
            }

            void Flames(float dt)
            {
                lamp.enabled = fire > 0.1f;

                if (!lamp.enabled)
                {
                    return;
                }

                lamp.color = new Color(1, 0.58f, 0.24f);
                lamp.intensity = fire * Full * Random.Range(8, 11f) * Mathf.Lerp(1, 3, LivingFx.Day);

                for (owed += dt * 260 * fire * Full * Shots.Share; owed >= 1; owed--)
                {
                    var high = Tall * 0.62f * Mathf.Pow(Random.value, 1.5f);
                    var a = Random.value * Mathf.PI * 2;
                    var out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    var along = Vector3.Cross(Vector3.up, out_);
                    var wide = Wide(high);
                    Shots.Tongue(Axis(high) + out_ * wide * Random.Range(0.55f, 1.05f), along * (5 + wide * 2) + Vector3.up * Random.Range(4, 9f) - out_ * 2, Random.Range(0.8f, 2) * (0.7f + high / Tall), Random.Range(0.25f, 0.5f));
                }
            }

            public override void Feel(in Impact force)
            {
                var to = LivingField.From(force.At) - At;
                to.y = Mathf.Max(0, Mathf.Abs(to.y) - Tall * 0.5f);

                if (to.magnitude > radius + force.Radius || force.Flies > 0)
                {
                    return;
                }

                switch (force.Kind)
                {
                    case ImpactKind.Fire: fire = Mathf.Max(fire, Mathf.Clamp01(0.4f + force.Power * 0.07f)); break;
                    case ImpactKind.Water: (water, fire) = (1, fire * 0.25f); break;
                    case ImpactKind.Cold: (cold, fire) = (1, Mathf.Max(0, fire - 0.5f)); break;
                    case ImpactKind.Lightning: charged = 1; break;
                    // A blast in its heart tears it.
                    case ImpactKind.Blast: age += force.Power * 0.18f; break;
                }
            }

            /// <summary>A poisonous fog has come into it.</summary>
            public void Drinks(float much) => poison = Mathf.Min(1, poison + much);
            public bool Takes(Vector3 at, out Vector3 pull)
            {
                var to = At - at;
                to.y = 0;
                var far = to.magnitude;
                pull = Vector3.zero;

                if (far > radius * 4 || Full < 0.3f)
                {
                    return false;
                }

                pull = (to.normalized * 5 + Vector3.Cross(to.normalized, Vector3.up) * -6) * (1 - far / (radius * 4));

                return far < radius * 0.7f;
            }

            public override void Close()
            {
                grains.Close();
                dust.Close();
                Shots.Away(body);
            }
        }

        // ------------------------------------------------------------------ Ice within the water

        /// <summary>Cold let go deep in the water. True: a block of ice grows there.</summary>
        public static bool Floes(Vector3 at, float power, float radius, float face)
        {
            Instance.Add(new Floe(at, power, radius, face), 5);

            return true;
        }

        /// <summary>A block of ice grows where the cold was let go, and goes up, turning, in a cloud of bubbles; at the face it freezes into a floe.</summary>
        sealed class Floe : Lasting
        {
            static Material look;
            static readonly Mesh[] shapes = new Mesh[3];
            static int turnOf;
            readonly GameObject body;
            readonly Vector3 spins;
            readonly float size, power, radius, face;
            float age, rise, owed, ends = -1;

            public Floe(Vector3 at, float power, float radius, float face)
            {
                (this.power, this.radius, this.face) = (power, radius, face);
                size = Mathf.Clamp(0.7f + power * 0.045f, 0.8f, 2.4f);
                At = at + Vector3.up * size * 0.35f;
                spins = Random.onUnitSphere * 11;
                look = look != null ? look : Models.Lit(new Color(0.60f, 0.83f, 0.92f), 0.88f);
                turnOf = (turnOf + 1) % shapes.Length;
                shapes[turnOf] = shapes[turnOf] != null ? shapes[turnOf] : Block(turnOf);
                body = Shots.Shape("Block of ice", shapes[turnOf], look);
                body.transform.SetPositionAndRotation(At, Random.rotation);
                body.transform.localScale = Vector3.one * 0.05f;
                Sound.AudioDirector.Play("cast_ice", at, 0.8f, 0.3f);
            }

            /// <summary>Broken out of the cold: flat sides at all angles, no two alike.</summary>
            static Mesh Block(int kind)
            {
                var random = new System.Random(kind * 31 + 7);
                float Next(float from, float to) => from + (to - from) * (float)random.NextDouble();
                var sides = new List<(Vector3 way, float far)>();

                for (var i = 0; i < 15; i++)
                {
                    // Spread evenly, then shaken.
                    float high = 1 - 2 * (i + 0.5f) / 15, a = i * 2.399963f;
                    var way = new Vector3(Mathf.Sqrt(1 - high * high) * Mathf.Cos(a), high, Mathf.Sqrt(1 - high * high) * Mathf.Sin(a)) + new Vector3(Next(-0.3f, 0.3f), Next(-0.3f, 0.3f), Next(-0.3f, 0.3f));
                    sides.Add((way.normalized, Next(0.36f, 0.56f)));
                }

                const int round = 26, steps = 15;
                var corners = new List<Vector3>();
                var faces = new List<int>();

                Vector3 On(int i, int j)
                {
                    float a = i * Mathf.PI * 2 / round, b = j * Mathf.PI / steps;
                    var way = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a));
                    var far = 0.72f;

                    foreach (var side in sides)
                    {
                        var along = Vector3.Dot(way, side.way);
                        far = along > 0.05f ? Mathf.Min(far, side.far / along) : far;
                    }

                    return way * far;
                }

                for (var j = 0; j < steps; j++)
                {
                    for (var i = 0; i < round; i++)
                    {
                        foreach (var (p, q, r) in new[] { (On(i, j), On(i + 1, j), On(i + 1, j + 1)), (On(i, j), On(i + 1, j + 1), On(i, j + 1)) })
                        {
                            if (Vector3.Cross(q - p, r - p).sqrMagnitude > 1e-9f)
                            {
                                faces.AddRange(new[] { corners.Count, corners.Count + 1, corners.Count + 2 });
                                corners.AddRange(new[] { p, q, r });
                            }
                        }
                    }
                }

                var mesh = new Mesh { name = "Block of ice" };
                mesh.SetVertices(corners);
                mesh.SetTriangles(faces, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                return mesh;
            }

            public override bool Live(float dt)
            {
                age += dt;
                var grown = 1 - Mathf.Pow(1 - Mathf.Clamp01(age / 0.7f), 3);

                if (ends < 0)
                {
                    rise = Mathf.Lerp(rise, age > 0.5f ? 1.9f : 0, 1 - Mathf.Exp(-1.6f * dt));
                    At += Vector3.up * (rise * dt);
                    body.transform.Rotate(spins * (dt * Mathf.Clamp01(rise)), Space.World);

                    if (At.y + size * 0.42f > face && age > 0.7f)
                    {
                        ends = 1.1f;
                        Strikes(new Impact(ImpactKind.Cold, power, To(new Vector3(At.x, face, At.z)), new V3(0, -1, 0), radius));
                        LivingField.Instance?.Fx.Ring(new Vector3(At.x, face, At.z), 1.6f);
                        Sound.AudioDirector.Play("crack", At, 0.5f, 0.2f);
                    }
                }
                else
                {
                    // Frozen in: it bobs once and is a part of the floe.
                    ends -= dt;
                    At.y = Mathf.Lerp(At.y, face - size * 0.47f, 1 - Mathf.Exp(-3 * dt));
                }

                for (owed += dt * 46 * Shots.Share * (ends < 0 ? 1 : 0); owed >= 1; owed--)
                {
                    var off = Random.onUnitSphere * size * 0.45f;
                    Shots.Mist(At + off, off * 0.3f + Vector3.up * (rise + Random.Range(0.3f, 1.2f)), Random.Range(0.06f, 0.24f), Random.Range(0.5f, 1.3f), new Color(0.80f, 0.94f, 0.98f, 0.28f));
                }

                body.transform.position = At;
                body.transform.localScale = Vector3.one * (size * Mathf.Max(0.05f, grown));

                return ends < 0 ? age < 40 : ends > 0;
            }

            public override void Close() => Shots.Away(body);
        }

        // ------------------------------------------------------------------ A wave

        /// <summary>A wall of water runs ahead over the land as high as a man, pushes down what is weak, puts out every fire, and runs out flat.</summary>
        sealed class Wave : Lasting
        {
            const int Across = 30, Along = 15;
            const float Half = 6.5f, Far = 32, Fast = 8.5f;
            static Material look;
            readonly GameObject body;
            readonly Mesh mesh;
            readonly Vector3[] corners = new Vector3[(Across + 1) * Along];
            readonly Color[] colours = new Color[(Across + 1) * Along];
            readonly float[] floors = new float[Across + 1];
            readonly Vector3 way, side;
            readonly float power;
            float gone, struck, owed, high;
            int row;
            const float Stands = 18;
            static Material iced;
            /// <summary>For how long it has stood frozen; less than nothing: it runs.</summary>
            float stood = -1;

            public Wave(Vector3 at, Vector3 level, float power)
            {
                (At, way, side, this.power) = (at, level, Vector3.Cross(Vector3.up, level), power);
                look = look != null ? look : new Material(Resources.Load<Shader>("Shaders/Lump")) { name = "Wave" };
                look.SetFloat("_Ripples", 1.5f);
                look.SetFloat("_Runs", -2.4f);
                look.SetFloat("_Clear", 0.10f);
                look.SetVector("_Lace", new Vector4(3.94f, 1.9f, 0, 0));
                mesh = new Mesh { name = "Wave" };
                mesh.MarkDynamic();
                var uv = new Vector2[corners.Length];
                var faces = new List<int>();

                for (var j = 0; j < Along; j++)
                {
                    for (var i = 0; i <= Across; i++)
                    {
                        var v = j * (Across + 1) + i;
                        uv[v] = new Vector2(i * 0.11f, j * 0.22f);

                        if (j < Along - 1 && i < Across)
                        {
                            faces.AddRange(new[] { v, v + Across + 1, v + 1, v + 1, v + Across + 1, v + Across + 2 });
                        }
                    }
                }

                mesh.SetVertices(corners);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(faces, 0);
                body = Shots.Shape("Wave", mesh, look);
                Sound.AudioDirector.Play("cast_water", at, 1, 0.3f);
            }

            public override bool Live(float dt)
            {
                if (stood >= 0)
                {
                    return Ice(dt);
                }

                gone += Fast * dt;
                At += way * (Fast * dt);
                high = 2.3f * Mathf.Clamp01(gone / 3) * Mathf.Clamp01((Far - gone) / 13);

                for (; struck < gone; struck += 2)
                {
                    row++;

                    // Wet from side to side in one band: every other row lies between the places of the last.
                    for (var i = 0; i < 4; i++)
                    {
                        var at = At + side * ((i - 1.5f + (row % 2 == 0 ? 0.25f : -0.25f)) * Half * 0.5f) + way * Random.Range(0.2f, 1);
                        at.y = Floor(at) + 0.3f;
                        Strikes(new Impact(ImpactKind.Water, power * 0.09f * Mathf.Clamp01(high / 1.6f), To(at), To((way + Vector3.down * 0.25f).normalized), 2.3f) { RunsOn = true });

                        if (high > 1 && i < 3)
                        {
                            at += side * (Half * 0.25f);
                            Strikes(new Impact(ImpactKind.Blow, 6 * high, To(at + Vector3.up * 0.6f), To(way), 1.6f), false);
                        }
                    }
                }

                Shape();
                Foam(dt);

                return gone < Far;
            }

            void Shape()
            {
                for (var i = 0; i <= Across; i++)
                {
                    floors[i] = Floor(At + side * ((i * 2f / Across - 1) * Half));
                }

                for (var i = 0; i <= Across; i++)
                {
                    var u = i * 2f / Across - 1;
                    // It lies over the bumps of the ground as water does.
                    var near = 0f;

                    for (var k = -3; k <= 3; k++)
                    {
                        near += floors[Mathf.Clamp(i + k, 0, Across)] / 7;
                    }

                    var ends = Mathf.Clamp01((1 - Mathf.Abs(u)) * 3.2f);
                    var tall = high * (0.35f + 0.65f * ends) * (1 + 0.07f * Mathf.Sin(u * 4.3f + gone * 0.35f) + 0.035f * Mathf.Sin(u * 10 - gone * 0.6f));
                    // The middle runs ahead of the sides.
                    var ahead = -1.9f * u * u + 0.25f * Mathf.Sin(u * 7 + gone);

                    for (var j = 0; j < Along; j++)
                    {
                        var t = j / (Along - 1f);
                        // From behind it rises slowly, hangs over at its crest, and falls steep before.
                        float on, up;

                        if (t < 0.6f)
                        {
                            var s = t / 0.6f;
                            (on, up) = (Mathf.Lerp(-4.4f, 0.35f, s), s * s * (1.5f - 0.5f * s));
                        }
                        else
                        {
                            var s = (t - 0.6f) / 0.4f;
                            (on, up) = (0.35f + Mathf.Sin(s * Mathf.PI) * 0.55f - s * 0.25f, Mathf.Cos(s * Mathf.PI * 0.5f));
                        }

                        var v = j * (Across + 1) + i;
                        corners[v] = way * (ahead + on * (0.5f + 0.25f * tall)) + side * (u * Half) + Vector3.up * (near - At.y + up * tall - 0.05f);
                        // White along its crest, and at its foot where it ploughs the ground; clear between.
                        // (Before it the water runs down in white strands, behind it a torn lace is drawn out.)
                        var foam = Mathf.Clamp01(1 - Mathf.Abs(t - 0.66f) * 7) * 0.85f + Mathf.Clamp01((t - 0.80f) * 5) * 0.98f + (t > 0.6f ? 0.46f + 0.10f * Mathf.Sin(u * 17 + gone * 0.9f) : 0.30f + 0.16f * Mathf.Sin(u * 9 + t * 11));
                        colours[v] = new Color(Mathf.Clamp01(foam), 0, 0, Mathf.Clamp01(high * 1.4f) * ends * Mathf.Clamp01(t * 3.5f));
                    }
                }

                body.transform.position = At;
                mesh.SetVertices(corners);
                mesh.SetColors(colours);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }

            void Foam(float dt)
            {
                for (owed += dt * 420 * Mathf.Clamp01(high) * Shots.Share; owed >= 1; owed--)
                {
                    var u = Random.Range(-1f, 1);
                    var i = Mathf.Clamp(Mathf.RoundToInt((u + 1) * 0.5f * Across), 0, Across);
                    var at = At + side * (u * Half) + way * (-1.9f * u * u + Random.Range(0, 0.9f));
                    var crest = Random.value < 0.55f;
                    at.y = floors[i] + (crest ? high * Random.Range(0.75f, 1.05f) : 0.15f);

                    if (Random.value < 0.72f)
                    {
                        Shots.Droplet(at, way * Random.Range(6, 11f) + Vector3.up * Random.Range(0.5f, 3) + Random.insideUnitSphere * 1.2f, Random.Range(0.04f, 0.13f), Random.Range(0.4f, 0.9f));
                    }
                    else
                    {
                        Shots.Mist(at, way * Random.Range(5, 8f) + Vector3.up * 0.6f, Random.Range(0.6f, 1.4f), Random.Range(0.3f, 0.7f), new Color(0.90f, 0.94f, 0.96f, 0.30f));
                    }
                }
            }

            public override void Feel(in Impact force)
            {
                if ((LivingField.From(force.At) - At).magnitude > force.Radius + 5)
                {
                    return;
                }

                switch (force.Kind)
                {
                    case ImpactKind.Cold when stood < 0 && force.Power > 8 && high > 0.5f:
                        Freezes();
                        break;
                    case ImpactKind.Fire when stood >= 0:
                        stood += force.Power * 0.5f;
                        break;
                    case ImpactKind.Blow when stood >= 0 && force.Power > 12:
                    case ImpactKind.Blast when stood >= 0:
                        stood = Stands;
                        break;
                }
            }

            /// <summary>Caught in its run it stands as a wall of ice, one may walk up to it and break it, until it thaws and cracks.</summary>
            void Freezes()
            {
                stood = 0;

                if (iced == null)
                {
                    iced = new Material(look) { name = "Frozen wave" };
                    // (Ice full of air is pale: bluer, it looked like painted plaster.)
                    iced.SetColor("_Depth", new Color(0.36f, 0.45f, 0.50f));
                    iced.SetColor("_Through", new Color(0.62f, 0.72f, 0.77f));
                    iced.SetFloat("_Ripples", 1.1f);
                    iced.SetFloat("_Runs", 0);
                    iced.SetFloat("_Clear", 0.04f);
                }

                body.GetComponent<MeshRenderer>().sharedMaterial = iced;
                body.AddComponent<MeshCollider>().sharedMesh = mesh;

                for (var i = -1; i <= 1; i++)
                {
                    var at = At + side * (i * Half * 0.6f);
                    at.y = Floor(at);
                    Strikes(new Impact(ImpactKind.Cold, 7, To(at), new V3(0, -1, 0), 2.6f));
                }
            }

            bool Ice(float dt)
            {
                stood += dt;

                if (stood < Stands)
                {
                    return true;
                }

                for (var i = -1; i <= 1; i++)
                {
                    LivingField.Instance?.Fx.Shatter(At + side * (i * Half * 0.6f) + Vector3.up * high * 0.5f, 2.2f, 12);
                }

                return false;
            }

            public override void Close() => Shots.Away(body);
        }

        // ------------------------------------------------------------------ Molten rock

        sealed class Lavas : Lasting
        {
            sealed class Vent
            {
                public Vector3 At;
                public float Left, Owed;
            }

            readonly Lava rules;
            readonly List<Vent> vents = new List<Vent>();
            readonly GameObject body;
            readonly Mesh mesh;
            readonly MeshCollider hard;
            readonly Light lamp;
            readonly List<Vector3> corners = new List<Vector3>(), ways = new List<Vector3>();
            readonly List<Color> colours = new List<Color>();
            readonly List<Vector4> flows = new List<Vector4>();
            readonly List<int> faces = new List<int>();
            readonly Dictionary<long, int> numbers = new Dictionary<long, int>();
            readonly List<Lava.Cell> hot = new List<Lava.Cell>();
            int drawn = -1, solid = -1;
            float look, burns, firm, steams, quiet;

            public Lavas()
            {
                rules = new Lava((x, z) => Rules != null ? Rules.Ground(x, z) : Ground.HeightAt(x, z), Wet);
                mesh = new Mesh { name = "Lava", indexFormat = IndexFormat.UInt32 };
                mesh.MarkDynamic();
                body = Shots.Shape("Lava", mesh, new Material(Resources.Load<Shader>("Shaders/Lava")) { name = "Lava" });
                hard = body.AddComponent<MeshCollider>();
                var holder = new GameObject("Lava's light");
                holder.transform.SetParent(body.transform, false);
                lamp = holder.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.shadows = LightShadows.None;
                lamp.range = 16;
            }

            public void Opens(Vector3 at)
            {
                vents.Add(new Vent { At = at, Left = 9 });
                Strikes(new Impact(ImpactKind.Blast, 1.6f, To(at), new V3(0, -1, 0), 1.2f));
                Game.Shake(0.25f);
                Shots.Burst(at + Vector3.up * 0.2f, 40, 7, new Color(1, 0.55f, 0.2f));
                Sound.AudioDirector.Play("slam", at, 0.8f, 0.2f);
            }

            public override bool Live(float dt)
            {
                for (var i = vents.Count - 1; i >= 0; i--)
                {
                    var vent = vents[i];
                    vent.Left -= dt;

                    // It comes in gulps.
                    for (vent.Owed += dt * (0.34f + 0.26f * Mathf.Sin(vent.Left * 5)) * Mathf.Clamp01(vent.Left / 2); vent.Owed > 0.03f; vent.Owed -= 0.03f)
                    {
                        rules.Pour(vent.At.x, vent.At.z, 0.03f);

                        if (Random.value < 0.35f)
                        {
                            var up = Vector3.up * Random.Range(2, 5.5f) + Random.insideUnitSphere * 1.6f;
                            Shots.Flare(new Vector3(vent.At.x, (rules.Of(vent.At.x, vent.At.z)?.Top ?? vent.At.y) + 0.05f, vent.At.z), up, Random.Range(0.14f, 0.34f), Random.Range(0.3f, 0.7f));
                        }
                    }

                    if (vent.Left <= 0)
                    {
                        vents.RemoveAt(i);
                    }
                }

                rules.Live(dt, LivingField.RainNow);
                Burns(dt);
                look -= dt;

                if (look <= 0 && rules.Version != drawn)
                {
                    look = rules.Running > 0 ? 0.1f : 0.5f;
                    drawn = rules.Version;
                    Draws();
                }

                firm -= dt;

                if (firm <= 0 && solid != drawn && mesh.vertexCount > 3)
                {
                    firm = rules.Running > 0 ? 0.8f : 3;
                    solid = drawn;
                    hard.sharedMesh = null;
                    hard.sharedMesh = mesh;
                }

                quiet = rules.Glowing == 0 && vents.Count == 0 ? quiet + dt : 0;

                // Set rock stays where it is, till one has gone far off.
                return quiet < 30 || rules.Cells.Count > 0 && (Game.Focus - At).magnitude < 400;
            }

            void Burns(float dt)
            {
                hot.Clear();

                foreach (var cell in rules.Cells)
                {
                    if (cell.Hot > 0.22f)
                    {
                        hot.Add(cell);
                    }
                }

                lamp.enabled = hot.Count > 0;

                if (hot.Count == 0)
                {
                    return;
                }

                var middle = Vector3.zero;
                var heat = 0f;

                foreach (var cell in hot)
                {
                    middle += new Vector3(cell.MiddleX, cell.Top, cell.MiddleZ) * cell.Hot;
                    heat += cell.Hot;
                }

                At = middle / heat;
                lamp.transform.position = At + Vector3.up * 1.6f;
                lamp.color = new Color(1, 0.42f, 0.14f);
                lamp.range = 12 + Mathf.Sqrt(hot.Count) * 0.8f;
                lamp.intensity = Mathf.Min(14, heat * 0.14f) * (0.9f + 0.1f * Mathf.Sin(Time.time * 7));
                burns -= dt;

                if (burns <= 0)
                {
                    burns = 0.2f;
                    var cell = hot[Random.Range(0, hot.Count)];
                    var at = new Vector3(cell.MiddleX, cell.Top, cell.MiddleZ);

                    if (cell.Hot > Lava.Stiff && cell.Under < 0.05f)
                    {
                        Strikes(new Impact(ImpactKind.Fire, 2 + 5 * cell.Hot, To(at), new V3(0, -1, 0), 1.1f));
                    }

                    // The grass is under it now.
                    Rules?.Buried(cell.MiddleX, cell.MiddleZ, 40);
                    GrassField.Touched(at, 1.2f);
                }

                steams -= dt;

                if (steams <= 0)
                {
                    steams = 0.07f;
                    var cell = hot[Random.Range(0, hot.Count)];
                    var at = new Vector3(cell.MiddleX, cell.Top + 0.1f, cell.MiddleZ);

                    if (cell.Under > 0.05f || LivingField.RainNow > 0.1f)
                    {
                        Shots.Mist(at, Vector3.up * Random.Range(1.5f, 3.5f) + Random.insideUnitSphere, Random.Range(0.8f, 1.8f), Random.Range(1, 2.4f), new Color(0.90f, 0.93f, 0.95f, 0.34f));
                    }
                    else if (Random.value < 0.35f)
                    {
                        Shots.Mist(at, Vector3.up * Random.Range(0.6f, 1.6f), Random.Range(0.5f, 1), Random.Range(1.4f, 3), new Color(0.20f, 0.17f, 0.15f, 0.20f));
                    }
                    else if (cell.Hot > 0.6f)
                    {
                        Shots.Spark(at, Vector3.up * Random.Range(1, 3.4f) + Random.insideUnitSphere, Random.Range(0.02f, 0.05f), Random.Range(0.5f, 1.3f), new Color(1, 0.52f, 0.18f));
                    }
                }
            }

            int Corner(int x, int z)
            {
                var key = ((long)x << 32) ^ (uint)z;

                if (numbers.TryGetValue(key, out var number))
                {
                    return number;
                }

                float top = 0, heat = 0, east = 0, north = 0, deep = 0;
                var n = 0;

                for (var k = 0; k < 4; k++)
                {
                    if (rules.At(x - (k & 1), z - (k >> 1)) is Lava.Cell cell && cell.Whole > 0.012f)
                    {
                        top += cell.Top;
                        heat += cell.Hot;
                        east += cell.East;
                        north += cell.North;
                        deep += cell.Whole;
                        n++;
                    }
                }

                var at = new Vector3(x * Lava.Step, 0, z * Lava.Step);

                if (n == 4)
                {
                    at.y = top / 4;
                }
                else
                {
                    // Its edge goes down into the ground.
                    at.y = (Rules != null ? Rules.Ground(at.x, at.z) : Ground.HeightAt(at.x, at.z)) - 0.06f;
                }

                n = Mathf.Max(1, n);
                number = corners.Count;
                numbers[key] = number;
                corners.Add(at - body.transform.position);
                colours.Add(new Color(heat / n, Mathf.Clamp01(deep / n * 2), 0, 1));
                flows.Add(new Vector4(at.x, at.z, east / n, north / n));

                return number;
            }

            void Draws()
            {
                corners.Clear();
                colours.Clear();
                flows.Clear();
                faces.Clear();
                numbers.Clear();

                if (body.transform.position == Vector3.zero)
                {
                    body.transform.position = new Vector3(Mathf.Round(At.x), Mathf.Round(At.y), Mathf.Round(At.z));
                }

                foreach (var cell in rules.Cells)
                {
                    if (cell.Whole <= 0.012f)
                    {
                        continue;
                    }

                    int a = Corner(cell.X, cell.Z), b = Corner(cell.X + 1, cell.Z), c = Corner(cell.X, cell.Z + 1), d = Corner(cell.X + 1, cell.Z + 1);

                    // Cut along the shorter way, or its back is a saw.
                    if (Mathf.Abs(corners[a].y - corners[d].y) < Mathf.Abs(corners[b].y - corners[c].y))
                    {
                        faces.AddRange(new[] { a, c, d, a, d, b });
                    }
                    else
                    {
                        faces.AddRange(new[] { a, c, b, b, c, d });
                    }
                }

                mesh.Clear();
                mesh.SetVertices(corners);
                mesh.SetColors(colours);
                mesh.SetUVs(0, flows);
                mesh.SetTriangles(faces, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }

            public override void Feel(in Impact force)
            {
                if (force.Flies > 0 || rules.Cells.Count == 0)
                {
                    return;
                }

                var at = LivingField.From(force.At);

                if (rules.Of(at.x, at.z) == null && (at - At).magnitude > 30)
                {
                    return;
                }

                switch (force.Kind)
                {
                    case ImpactKind.Water:
                    case ImpactKind.Cold:
                        var before = rules.Glowing;
                        rules.Cool(at.x, at.z, force.Radius * 1.1f, Mathf.Clamp01(force.Power * (force.Kind == ImpactKind.Cold ? 0.06f : 0.045f)));

                        if (before > 0)
                        {
                            Hisses(at, force.Radius);
                        }

                        break;
                    case ImpactKind.Blast:
                    case ImpactKind.Blow when force.Power > 20:
                        var gone = rules.Break(at.x, at.z, force.Radius * (force.Kind == ImpactKind.Blast ? 0.7f : 0.5f));

                        for (var i = 0; i < Mathf.Min(40, gone * 2); i++)
                        {
                            var out_ = Random.onUnitSphere;
                            out_.y = Mathf.Abs(out_.y);
                            Shots.Flare(at + out_ * 0.3f, out_ * Random.Range(3, 9f), Random.Range(0.2f, 0.5f), Random.Range(0.4f, 1));
                        }

                        LivingField.Instance?.Fx.Shards(at, Vector3.up, Mathf.Min(24, gone), 0.14f);
                        break;
                }
            }

            static void Hisses(Vector3 at, float radius)
            {
                for (var i = 0; i < 18 * Shots.Share; i++)
                {
                    Shots.Mist(at + Random.insideUnitSphere * radius * 0.6f, Vector3.up * Random.Range(1.5f, 4) + Random.insideUnitSphere, Random.Range(0.9f, 2), Random.Range(1.2f, 2.8f), new Color(0.90f, 0.93f, 0.95f, 0.36f));
                }

                Sound.AudioDirector.Play("cast_fire", at, 0.5f, 0.5f);
            }

            public override void Close()
            {
                rules.Clear();
                Shots.Away(body);
            }
        }

        // ------------------------------------------------------------------ Hail

        sealed class Hail : Lasting
        {
            const int Most = 2200;
            const float Lasts = 10;
            readonly Swarm stones;
            readonly Vector3[] at = new Vector3[Most], speed = new Vector3[Most];
            readonly float[] size = new float[Most], rests = new float[Most], floor = new float[Most], turn = new float[Most];
            readonly float radius;
            float age, owed, beat;
            int next;

            public Hail(Vector3 at, float radius)
            {
                (At, this.radius) = (at, radius);
                stones = new Swarm("Hail", Most, null, Ball(), Models.Lit(new Color(0.80f, 0.88f, 0.93f), 0.75f));
            }

            static Mesh ball;

            /// <summary>A lump with a dozen corners: no two sides of it alike.</summary>
            static Mesh Ball()
            {
                if (ball != null)
                {
                    return ball;
                }

                const int round = 7, high = 5;
                var corners = new List<Vector3>();
                var faces = new List<int>();

                for (var j = 0; j <= high; j++)
                {
                    for (var i = 0; i <= round; i++)
                    {
                        float a = i % round * Mathf.PI * 2 / round, b = j * Mathf.PI / high;
                        var bulge = j == 0 || j == high ? 0.5f : 0.5f * (1 + 0.16f * Mathf.Sin(i % round * 2.4f + j * 1.7f));
                        corners.Add(new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a)) * bulge);

                        if (j < high && i < round)
                        {
                            var v = j * (round + 1) + i;
                            faces.AddRange(new[] { v, v + 1, v + round + 2, v, v + round + 2, v + round + 1 });
                        }
                    }
                }

                ball = new Mesh { name = "Hailstone" };
                ball.SetVertices(corners);
                ball.SetTriangles(faces, 0);
                ball.RecalculateNormals();
                ball.RecalculateBounds();

                return ball;
            }

            public override bool Live(float dt)
            {
                age += dt;
                var wind = LivingField.Wind;

                for (owed += age < Lasts ? dt * 430 * Mathf.Lerp(0.5f, 1, Shots.Share) * Mathf.Clamp01(age * 4) * Mathf.Clamp01((Lasts - age) / 2) : 0; owed >= 1; owed--)
                {
                    var i = next;
                    next = (next + 1) % Most;
                    stones.Count = Mathf.Max(stones.Count, i + 1);
                    var p = Random.insideUnitCircle * radius;
                    at[i] = At + new Vector3(p.x, 15 + Random.value * 7, p.y);
                    speed[i] = new Vector3(wind.x * 0.6f, -23, wind.y * 0.6f);
                    size[i] = Random.Range(0.032f, 0.072f) * (Random.value < 0.05f ? 1.8f : 1);
                    rests[i] = 0;
                    turn[i] = Random.Range(0, 360f);
                    floor[i] = Floor(at[i] + speed[i] * 0.7f);
                }

                var lie = false;

                for (var i = 0; i < stones.Count; i++)
                {
                    if (rests[i] > 0)
                    {
                        rests[i] -= dt;
                        lie |= rests[i] > 0;
                    }
                    else if (size[i] > 0 && rests[i] == 0)
                    {
                        lie = true;
                        Falls(i, dt);
                    }

                    var melts = rests[i] > 0 ? Mathf.Clamp01(rests[i] / 8) : rests[i] < 0 ? 0 : 1;
                    // One that falls is a white stroke to the eye.
                    var draws = rests[i] == 0 ? 1 + Mathf.Abs(speed[i].y) * 0.34f : 1;
                    stones.Set(i, at[i], new Vector3(size[i] * melts, size[i] * melts * draws, size[i] * melts), Color.white, draws > 1.6f ? 0 : turn[i]);
                }

                stones.Show();
                beat -= dt;

                if (beat <= 0 && age < Lasts)
                {
                    beat = 0.13f;
                    Beats();
                }

                return age < Lasts || lie;
            }

            void Falls(int i, float dt)
            {
                speed[i].y -= 9.8f * dt;
                at[i] += speed[i] * dt;
                turn[i] += dt * 700;

                if (at[i].y > floor[i] + size[i] * 0.4f)
                {
                    return;
                }

                floor[i] = Floor(at[i]);

                if (at[i].y > floor[i] + 0.6f)
                {
                    return;
                }

                at[i].y = floor[i] + size[i] * 0.4f;

                if (Wet(at[i].x, at[i].z) > 0.05f)
                {
                    rests[i] = -1;
                    Shots.Droplet(at[i], Vector3.up * Random.Range(1, 2.4f) + Random.insideUnitSphere * 0.5f, 0.05f, 0.4f);

                    if (Random.value < 0.4f)
                    {
                        LivingField.Instance?.Fx.Ring(at[i], 0.5f);
                    }

                    return;
                }

                var fast = -speed[i].y;

                if (fast < 1.6f)
                {
                    rests[i] = Random.Range(18, 46f);

                    return;
                }

                // Off hard ground it leaps, each time lower.
                var out_ = Random.insideUnitCircle * fast * 0.09f;
                speed[i] = new Vector3(out_.x, fast * Random.Range(0.14f, 0.24f), out_.y);
            }

            void Beats()
            {
                var p = Random.insideUnitCircle * radius;
                var spot = At + new Vector3(p.x, 0, p.y);
                spot.y = Floor(spot);

                if (LivingField.TreeAt(spot + Vector3.up * 3, out var tree))
                {
                    spot = tree.At + Vector3.up * tree.Height * Random.Range(0.5f, 0.9f);
                }

                Strikes(new Impact(ImpactKind.Blow, 1.7f, To(spot), new V3(0, -1, 0), 1.5f), false);
                Sound.AudioDirector.Play("hit_stone", spot, 0.16f, 0.4f);

                // It beats small flames down.
                Rules?.Fire.Quench(To(spot), 0.9f);
            }

            public override void Close() => stones.Close();
        }

        // ------------------------------------------------------------------ A poisonous fog

        /// <summary>It lies low and goes with the wind, and the green fades under it. Rain and water wash it out; the smallest flame sets it off.</summary>
        sealed class Fog : Lasting
        {
            const int Most = 54;
            const float Lasts = 46;
            readonly Swarm puffs = new Swarm("Poisonous fog", Most, Blaze.Smoke);
            readonly Vector3[] at = new Vector3[Most], speed = new Vector3[Most];
            readonly float[] left = new float[Most], size = new float[Most], turn = new float[Most], fuse = new float[Most];
            float age, beat;

            public Fog(Vector3 at, float radius)
            {
                At = at;
                puffs.Count = Most;

                for (var i = 0; i < Most; i++)
                {
                    var p = Random.insideUnitCircle * radius * 0.55f;
                    this.at[i] = at + new Vector3(p.x, 0.5f, p.y);
                    speed[i] = new Vector3(p.x, 0, p.y) * 0.55f;
                    left[i] = Random.Range(0.7f, 1.1f);
                    size[i] = Random.Range(3.4f, 6.2f);
                    turn[i] = Random.Range(0, 360f);
                }

                Sound.AudioDirector.Play("whoosh", at, 0.7f, 0.5f);
            }

            public override bool Live(float dt)
            {
                age += dt;
                var wind = LivingField.Wind;
                var any = false;
                var middle = Vector3.zero;
                var n = 0;
                Whirl near = null;

                foreach (var one in instance.all)
                {
                    near = one as Whirl ?? near;
                }

                for (var i = 0; i < Most; i++)
                {
                    if (left[i] <= 0)
                    {
                        puffs.Set(i, at[i], 0.01f, Color.clear);
                        continue;
                    }

                    any = true;

                    if (fuse[i] > 0)
                    {
                        fuse[i] -= dt;

                        if (fuse[i] <= 0)
                        {
                            Flashes(i);
                            continue;
                        }
                    }

                    speed[i] = Vector3.Lerp(speed[i], new Vector3(wind.x, 0, wind.y) * 0.35f, 1 - Mathf.Exp(-dt * 0.7f));

                    if (near != null && near.Takes(at[i], out var pull))
                    {
                        near.Drinks(0.05f);
                        left[i] = 0;
                        continue;
                    }
                    else if (near != null)
                    {
                        near.Takes(at[i], out pull);
                        speed[i] += pull * (dt * 2.4f);
                    }

                    at[i] += speed[i] * dt;
                    // Heavier than air: it finds its way down and lies in hollows.
                    var floor = Floor(at[i]) + size[i] * 0.16f;
                    at[i].y = Mathf.Lerp(at[i].y, floor, 1 - Mathf.Exp(-dt * 1.6f));
                    left[i] -= dt * (1 / Lasts + 0.07f * LivingField.RainNow);
                    turn[i] += dt * 5 * (i % 2 == 0 ? 1 : -1);
                    var colour = Lit(Color.Lerp(new Color(0.38f, 0.47f, 0.12f), new Color(0.58f, 0.66f, 0.26f), (i % 7) / 6f));
                    colour.a = 0.30f * Mathf.Clamp01(left[i] * 2.2f) * Mathf.Clamp01(age / 1.4f);
                    puffs.Set(i, at[i], size[i] * (1 + age * 0.012f), colour, turn[i]);
                    middle += at[i];
                    n++;
                }

                puffs.Show();

                if (n > 0)
                {
                    At = middle / n;
                }

                beat -= dt;

                if (beat <= 0)
                {
                    beat = 0.15f;
                    Withers();
                }

                return any;
            }

            void Withers()
            {
                var i = Random.Range(0, Most);

                if (left[i] <= 0 || Rules == null)
                {
                    return;
                }

                if (Burns(at[i], 2))
                {
                    fuse[i] = Mathf.Max(fuse[i], 0.02f);

                    return;
                }

                var spot = at[i];
                spot.y = Ground.SampleHeight(spot);
                Rules.Soil.Scorch(To(spot), size[i] * 0.5f, 0.05f);
                GrassField.Touched(spot, size[i] * 0.5f);

                if (Random.value < 0.25f && LivingField.TreeAt(spot + Vector3.up * 2, out var tree))
                {
                    LivingField.Instance.Fx.Leaves(tree.At + Vector3.up * tree.Height * 0.6f, 0.4f, Matter.Hardwood);
                }
            }

            /// <summary>It takes fire, and hands it on to the next.</summary>
            void Flashes(int i)
            {
                left[i] = 0;
                puffs.Set(i, at[i], 0.01f, Color.clear);

                for (var k = 0; k < 9 * Shots.Share; k++)
                {
                    var out_ = Random.insideUnitSphere;
                    out_.y = Mathf.Abs(out_.y) * 1.3f;
                    Shots.Flare(at[i] + out_ * size[i] * 0.3f, out_ * Random.Range(2, 6f) + Vector3.up * 1.5f, Random.Range(1.2f, 2.8f), Random.Range(0.16f, 0.38f));
                }

                Shots.Shine(at[i] + Vector3.up, new Color(0.9f, 0.86f, 0.35f), 12, 20);

                if (i % 3 == 0)
                {
                    Strikes(new Impact(ImpactKind.Fire, 3, To(at[i]), new V3(0, -1, 0), 2));
                    Strikes(new Impact(ImpactKind.Blast, 1.8f, To(at[i] + Vector3.up * 0.7f), new V3(0, -1, 0), 2.2f), false);
                    Sound.AudioDirector.Play("cast_fire", at[i], 0.8f, 0.3f);
                    Game.Shake(0.1f);
                }

                for (var k = 0; k < Most; k++)
                {
                    if (left[k] > 0 && fuse[k] <= 0 && (at[k] - at[i]).sqrMagnitude < 12)
                    {
                        fuse[k] = Random.Range(0.05f, 0.16f);
                    }
                }
            }

            public override void Feel(in Impact force)
            {
                var from = LivingField.From(force.At);

                if (force.Flies > 0 || (from - At).magnitude > force.Radius + 40)
                {
                    return;
                }

                for (var i = 0; i < Most; i++)
                {
                    if (left[i] <= 0)
                    {
                        continue;
                    }

                    var share = force.Fades(Mathf.Max(0, (at[i] - from).magnitude - size[i] * 0.4f));

                    if (share <= 0.05f)
                    {
                        continue;
                    }

                    switch (force.Kind)
                    {
                        case ImpactKind.Fire:
                        case ImpactKind.Lightning:
                            fuse[i] = fuse[i] > 0 ? fuse[i] : Random.Range(0.02f, 0.12f);
                            break;
                        case ImpactKind.Water:
                        case ImpactKind.Cold:
                            left[i] -= share * force.Power * 0.05f;
                            break;
                        case ImpactKind.Wind:
                            speed[i] += LivingField.From(force.Dir) * (share * force.Power * 0.5f);
                            break;
                        case ImpactKind.Blast:
                            speed[i] += (at[i] - from).normalized * (share * force.Power * 0.5f);
                            break;
                    }
                }
            }

            public override void Close() => puffs.Close();
        }

        // ------------------------------------------------------------------ Icy spikes

        /// <summary>A row of them breaks out of the ground, one after another, as far as one looks. They stand till they melt or are broken.</summary>
        sealed class Spikes : Lasting
        {
            sealed class Spike
            {
                public Vector3 At, Up;
                public float Since, Size, Left = 1;
                public int Shape;
                public bool Out;
                public GameObject Solid;
            }

            readonly List<Spike> all = new List<Spike>();
            readonly float power, radius;
            float age;

            public Spikes(Vector3 eye, Vector3 way, Vector3 level, float power, float radius)
            {
                (this.power, this.radius) = (power, radius);
                var goal = Casting.Foot(eye, way, 60, 16);
                var from = eye + level * 3;
                var along = Vector3.ProjectOnPlane(goal - from, Vector3.up);
                var far = Mathf.Clamp(along.magnitude, 9, 24);
                var goes = along.sqrMagnitude > 1 ? along.normalized : level;
                var side = Vector3.Cross(Vector3.up, goes);

                // Called up far off, the row ends where one looks.
                if (along.magnitude > 24)
                {
                    from = goal - goes * 24;
                }

                for (var on = 0f; on < far; on += 1.3f)
                {
                    var big = on / far;

                    for (var k = 0; k < (Random.value < 0.55f ? 2 : 1); k++)
                    {
                        var at = from + goes * (on + Random.Range(-0.3f, 0.3f)) + side * (k == 0 ? Random.Range(-0.35f, 0.35f) : Random.Range(-1.3f, 1.3f));
                        at.y = Floor(at) - 0.15f;
                        var leans = (Vector3.up * 2.4f + goes * Random.Range(0.5f, 1.3f) + side * Random.Range(-0.6f, 0.6f)).normalized;
                        all.Add(new Spike { At = at, Up = leans, Since = on * 0.035f + k * 0.05f, Size = Mathf.Lerp(1.5f, 3.3f, big) * (k == 0 ? 1 : 0.55f) * Random.Range(0.85f, 1.15f), Shape = Random.Range(0, crystals.Length) });
                    }
                }

                At = (from + goal) * 0.5f;
            }

            public override bool Live(float dt)
            {
                age += dt;
                var warm = Massif.On ? Seasons.Warmth(At.y) : 15;

                for (var i = all.Count - 1; i >= 0; i--)
                {
                    var one = all[i];
                    var old = age - one.Since;

                    if (old < 0)
                    {
                        continue;
                    }

                    if (!one.Out)
                    {
                        Rises(one);
                    }

                    one.Left -= dt * (warm > 0 ? 0.008f + warm * 0.0006f : 0.001f);

                    if (one.Left <= 0.12f)
                    {
                        Ends(one);
                        all.RemoveAt(i);
                        continue;
                    }

                    Draws(one, Mathf.Sin(Mathf.Clamp01(old / 0.16f) * Mathf.PI * 0.5f));
                }

                return all.Count > 0;
            }

            void Rises(Spike one)
            {
                one.Out = true;
                var strong = power * 1.6f;
                Strikes(new Impact(ImpactKind.Blow, strong, To(one.At + Vector3.up * 0.4f), To(one.Up), 0.55f), false);
                Strikes(new Impact(ImpactKind.Cold, power * 0.7f, To(one.At + Vector3.up * 0.15f), new V3(0, -1, 0), radius));
                Shots.Dusty(one.At + Vector3.up * 0.15f, 0.6f, 4, 2);

                for (var i = 0; i < 4; i++)
                {
                    Shots.Mist(one.At + Vector3.up * Random.Range(0.1f, one.Size), Random.insideUnitSphere * 0.6f, Random.Range(0.4f, 0.9f), Random.Range(0.5f, 1.2f), new Color(0.84f, 0.93f, 1, 0.25f));
                }

                one.Solid = new GameObject("Spike of ice");
                one.Solid.transform.SetPositionAndRotation(one.At, Quaternion.FromToRotation(Vector3.up, one.Up));
                var solid = one.Solid.AddComponent<CapsuleCollider>();
                solid.radius = one.Size * 0.14f;
                solid.height = one.Size * 0.9f;
                solid.center = Vector3.up * one.Size * 0.42f;
                Sound.AudioDirector.Play("crack", one.At, 0.5f, 0.25f);
                Game.Shake(0.04f);
            }

            static readonly Mesh[] crystals = new Mesh[5];

            /// <summary>A crystal a metre tall with its lesser ones about its foot: six flat sides each, drawn in toward a tip that stands aside.</summary>
            static Mesh Crystal(int number)
            {
                if (crystals[number] != null)
                {
                    return crystals[number];
                }

                var random = new System.Random(4100 + number);
                float Of(float from, float to) => from + (to - from) * (float)random.NextDouble();
                var corners = new List<Vector3>();
                var normals = new List<Vector3>();
                var colours = new List<Color>();
                var faces = new List<int>();

                void Face(Vector3 a, Vector3 b, Vector3 c, float ta, float tb, float tc)
                {
                    var normal = Vector3.Cross(b - a, c - a).normalized;
                    faces.AddRange(new[] { corners.Count, corners.Count + 1, corners.Count + 2 });
                    corners.AddRange(new[] { a, b, c });
                    normals.AddRange(new[] { normal, normal, normal });
                    colours.AddRange(new[] { new Color(1, 1, 1, ta), new Color(1, 1, 1, tb), new Color(1, 1, 1, tc) });
                }

                for (var n = 0; n < 5; n++)
                {
                    var main = n == 0;
                    var tall = main ? 1 : Of(0.28f, 0.62f);
                    var wide = main ? Of(0.125f, 0.155f) : tall * Of(0.15f, 0.21f);
                    var round = n * 1.57f + Of(-0.5f, 0.5f);
                    var aside = new Vector3(Mathf.Cos(round), 0, Mathf.Sin(round));
                    var foot = main ? Vector3.zero : aside * Of(0.07f, 0.16f);
                    var up = (Vector3.up + aside * (main ? 0 : Of(0.25f, 0.65f))).normalized;
                    var right = Vector3.Cross(up, Mathf.Abs(up.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
                    var ahead = Vector3.Cross(right, up);
                    var shoulder = Of(0.60f, 0.78f);
                    var tip = foot + up * tall + (right * Of(-0.5f, 0.5f) + ahead * Of(-0.5f, 0.5f)) * wide;
                    var low = new Vector3[6];
                    var high = new Vector3[6];

                    for (var k = 0; k < 6; k++)
                    {
                        var a = k * Mathf.PI / 3 + Of(-0.16f, 0.16f);
                        var out_ = right * Mathf.Cos(a) + ahead * Mathf.Sin(a);
                        low[k] = foot + out_ * wide;
                        high[k] = foot + up * (tall * (shoulder + Of(-0.09f, 0.09f))) + out_ * (wide * Of(0.68f, 0.86f));
                    }

                    for (var k = 0; k < 6; k++)
                    {
                        var m = (k + 1) % 6;
                        Face(low[k], low[m], high[k], 0.95f, 0.95f, 0.6f);
                        Face(low[m], high[m], high[k], 0.95f, 0.6f, 0.6f);
                        Face(high[k], high[m], tip, 0.6f, 0.6f, 0.12f);
                    }
                }

                // Whichever way the sides were laid, they look outward.
                for (var k = 0; k < faces.Count; k += 3)
                {
                    var middle = (corners[k] + corners[k + 1] + corners[k + 2]) / 3;
                    var heart = Vector3.zero;

                    // The axis of the crystal this face belongs to: the mean of its six sides at that height.
                    var first = k / 54 * 54;

                    for (var q = first; q < first + 54; q++)
                    {
                        heart += corners[q] / 54;
                    }

                    if (Vector3.Dot(normals[k], middle - heart) < 0)
                    {
                        (faces[k + 1], faces[k + 2]) = (faces[k + 2], faces[k + 1]);
                        normals[k] = normals[k + 1] = normals[k + 2] = -normals[k];
                    }
                }

                var made = new Mesh { name = "Crystal of ice " + number };
                made.SetVertices(corners);
                made.SetNormals(normals);
                made.SetColors(colours);
                made.SetTriangles(faces, 0);
                made.RecalculateBounds();

                return crystals[number] = made;
            }

            static void Draws(Spike one, float grown)
            {
                var thin = one.Left;
                var place = Matrix4x4.TRS(one.At - one.Up * one.Size * (1 - grown), Quaternion.FromToRotation(Vector3.up, one.Up) * Quaternion.Euler(0, one.Since * 999, 0), new Vector3(one.Size * thin, one.Size * Mathf.Lerp(0.5f, 1, thin), one.Size * thin));
                Graphics.RenderMesh(new RenderParams(IceSheets.Solid) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true }, Crystal(one.Shape), 0, place);
            }

            public override void Feel(in Impact force)
            {
                for (var i = all.Count - 1; i >= 0; i--)
                {
                    var one = all[i];

                    if (!one.Out)
                    {
                        continue;
                    }

                    var middle = one.At + one.Up * one.Size * 0.45f;

                    if (!force.Passes(To(middle)))
                    {
                        continue;
                    }

                    var gap = Mathf.Max(0, (LivingField.From(force.Edged(To(middle))) - middle).magnitude - one.Size * 0.45f);
                    var share = force.Flies > 0 ? gap < 0.1f ? 1 : 0 : force.Fades(gap);

                    if (share <= 0.05f)
                    {
                        continue;
                    }

                    switch (force.Kind)
                    {
                        case ImpactKind.Fire:
                            one.Left -= force.Power * share * 0.07f;

                            if (one.Left < 0.3f)
                            {
                                Rules?.Flow.Pour(To(one.At), 0.8f, 14 * one.Size, new V3(0, 0, 0), 0);
                            }

                            break;
                        case ImpactKind.Cut:
                        case ImpactKind.Blow:
                        case ImpactKind.Blast:
                        case ImpactKind.Weight:
                            if (force.Power * share > 2.5f)
                            {
                                LivingField.Instance?.Fx.Shatter(middle, one.Size * 0.4f, 7);
                                Ends(one);
                                all.RemoveAt(i);
                            }

                            break;
                    }
                }
            }

            static void Ends(Spike one)
            {
                if (one.Solid != null)
                {
                    Object.Destroy(one.Solid);
                }
            }

            public override void Close() => all.ForEach(Ends);
        }

        // ------------------------------------------------------------------ An earthquake

        /// <summary>The ground heaves, cracks run through it from its middle, trees sway and lean over them, stones hop, loose rock comes down the slopes.</summary>
        sealed class Quake : Lasting
        {
            const float Lasts = 6.5f;

            sealed class Crack
            {
                public Vector3 At, Way;
                public float Strong;
            }

            readonly List<Crack> cracks = new List<Crack>();
            readonly List<Forest.Stand> near = new List<Forest.Stand>();
            readonly float power, radius;
            float age, beat, falls, sways;
            int fallen;

            public Quake(Vector3 at, float power, float radius)
            {
                (At, this.power, this.radius) = (at, power, radius);
                var n = Random.Range(3, 5);
                var turn = Random.Range(0, 360f);

                for (var i = 0; i < n; i++)
                {
                    cracks.Add(new Crack { At = at, Way = Quaternion.Euler(0, turn + i * 360f / n + Random.Range(-25f, 25), 0) * Vector3.forward, Strong = 1 });
                }

                Forest.Near(at, radius, true, near);
                Forest.Near(at, radius, false, near);
                Sound.AudioDirector.Play("slam", at, 1, 0.1f);
                Sound.AudioDirector.Play("thunder", at, 1, 0.05f);
            }

            public override bool Live(float dt)
            {
                age += dt;
                var hard = Mathf.Sin(Mathf.Clamp01(age / Lasts) * Mathf.PI);
                Game.Shake(0.34f * hard * Mathf.Clamp01(1.3f - (Game.Focus - At).magnitude / (radius * 2)));
                beat -= dt;

                if (beat <= 0 && age < Lasts * 0.75f)
                {
                    beat = 0.17f;
                    Runs();
                }

                sways -= dt;

                if (sways <= 0 && near.Count > 0)
                {
                    sways = 0.16f;
                    Sways(near[Random.Range(0, near.Count)], hard);
                }

                falls -= dt;

                if (falls <= 0 && fallen < 9)
                {
                    falls = 0.35f;
                    Falls();
                }

                return age < Lasts;
            }

            /// <summary>Each crack runs a step on, turning as it goes, narrower and narrower.</summary>
            void Runs()
            {
                foreach (var crack in cracks)
                {
                    if (crack.Strong < 0.25f)
                    {
                        continue;
                    }

                    crack.Way = Quaternion.Euler(0, Random.Range(-32f, 32), 0) * crack.Way;
                    crack.At += crack.Way * 1.25f;
                    crack.At.y = Ground.SampleHeight(crack.At);

                    if (Wet(crack.At.x, crack.At.z) > 0.1f)
                    {
                        Swell.Boil(crack.At, 2.4f, 0.7f, 1.6f, 0.7f);
                        crack.Strong = 0;
                        continue;
                    }

                    var before = acts;
                    acts = this;
                    LivingField.Scar(new Impact(ImpactKind.Cut, power * 1.7f * crack.Strong, To(crack.At), To(crack.Way), 0.95f) { Edge = new V3(0, 1, 0) });
                    acts = before;
                    Shots.Dusty(crack.At + Vector3.up * 0.1f, 0.8f, 5, 2.2f);

                    for (var i = 0; i < 2; i++)
                    {
                        Shots.Mist(crack.At + Random.insideUnitSphere * 0.5f, Vector3.up * Random.Range(0.8f, 2.4f) + Random.insideUnitSphere * 0.5f, Random.Range(0.7f, 1.6f), Random.Range(1, 2.4f), new Color(0.46f, 0.41f, 0.34f, 0.26f));
                    }

                    crack.Strong *= 0.93f;
                }
            }

            void Sways(in Forest.Stand one, float hard)
            {
                if (one.Stone == null)
                {
                    var side = Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward;
                    Strikes(new Impact(ImpactKind.Blow, power * 0.55f * hard, To(one.At + Vector3.up * one.Height * 0.4f), To(side), 0.9f), false);
                }
                else
                {
                    Strikes(new Impact(ImpactKind.Blow, power * 1.5f * hard, To(one.At - Vector3.up * 0.1f), To((Vector3.up + Random.insideUnitSphere * 0.4f).normalized), 0.9f), false);
                }
            }

            /// <summary>Loose rock comes down where the slope is steep.</summary>
            void Falls()
            {
                for (var tries = 0; tries < 6; tries++)
                {
                    var p = Random.insideUnitCircle * radius * 1.3f;
                    var at = At + new Vector3(p.x, 0, p.y);
                    at.y = Ground.SampleHeight(at);
                    var east = Ground.SampleHeight(at + Vector3.right * 2) - at.y;
                    var north = Ground.SampleHeight(at + Vector3.forward * 2) - at.y;
                    var steep = new Vector3(east, 0, north) * 0.5f;

                    if (steep.magnitude < 0.55f || Wet(at.x, at.z) > 0)
                    {
                        continue;
                    }

                    var down = -steep.normalized;
                    LivingField.Hurl(at + Vector3.up * 0.9f, down * Random.Range(1.5f, 4) + Vector3.up * Random.Range(1, 2.5f), Random.Range(0.3f, 0.75f));
                    Shots.Dusty(at, 0.8f, 8, 1.8f);
                    fallen++;

                    return;
                }

                fallen++;
            }
        }
    }
}
