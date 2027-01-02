using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// What one strikes with, seen: each of the eight forces on its way from the hand, in the moment it lands, and just after
    /// (Claude/together/design/water-ice-snow.md, 6). The force itself does its work when its picture arrives, not before.
    /// Nothing here changes the world.
    /// </summary>
    public sealed class Shots : MonoBehaviour
    {
        /// <summary>One picture that moves: for so many seconds it is told its age and the step, then it is taken away.</summary>
        sealed class Act
        {
            public float Age, Long;
            public System.Action<float, float> Each;
            public System.Action End;
        }

        static Shots instance;

        /// <summary>All of it goes at once; what comes next begins anew.</summary>
        public static void End()
        {
            if (instance != null)
            {
                DestroyImmediate(instance.gameObject);
            }
        }

        readonly List<Act> acts = new List<Act>();
        readonly List<Act> begun = new List<Act>();
        ParticleSystem tongues, ball, sparks, drops, mist, bits, plume;
        Light lamp;
        float glow;

        static float Much => Quality.Level >= 2 ? 1 : Quality.Level == 1 ? 0.7f : 0.4f;

        static Shots Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new GameObject("Shots").AddComponent<Shots>();
                    instance.Build();
                }

                return instance;
            }
        }

        // ------------------------------------------------------------------ Its means, for what flies and what is called up (Flights, Phenomena)

        public static float Share => Much;
        public static void Tongue(Vector3 at, Vector3 speed, float size, float life) => Instance.One(Instance.tongues, at, speed, size, life, Color.white);
        public static void Flare(Vector3 at, Vector3 speed, float size, float life) => Instance.One(Instance.ball, at, speed, size, life, Color.white);
        public static void Spark(Vector3 at, Vector3 speed, float size, float life, Color colour) => Instance.One(Instance.sparks, at, speed, size, life, colour);
        public static void Droplet(Vector3 at, Vector3 speed, float size, float life) => Instance.One(Instance.drops, at, speed, size, life, Water);
        public static void Mist(Vector3 at, Vector3 speed, float size, float life, Color colour) => Instance.One(Instance.mist, at, speed, size, life, colour);
        /// <summary>Thrown earth or smoke, drawn out along its flight; it falls.</summary>
        public static void Plume(Vector3 at, Vector3 speed, float size, float life, Color colour) => Instance.One(Instance.plume, at, speed, size, life, colour);
        public static void Bit(Vector3 at, Vector3 speed, float size, float life, Color colour) => Instance.One(Instance.bits, at, speed, size, life, colour);
        public static void Shine(Vector3 at, Color colour, float strength, float range) => Instance.Lamp(at, colour, strength, range);
        public static void Burst(Vector3 at, int count, float fast, Color colour) => Instance.Sparks(at, count, fast, colour);
        public static void Dusty(Vector3 at, float radius, int count, float fast) => Instance.Skirt(at, radius, count, fast);
        public static void Pillar(Vector3 at, float radius) => Instance.Column(at, radius);
        public static void Opens(Vector3 at, Vector3 edge, Vector3 goes, float radius) => Instance.Slit(at, edge, goes, radius);
        public static void Splashes(Vector3 at, float radius) => Instance.Crown(at, radius);
        public static void Chill(Vector3 at, float radius, System.Action strike) => Instance.Frost(at, at, radius, strike);
        public static void Blows(Vector3 hand, Vector3 at, Vector3 way, float radius) => Instance.Gust(hand, at, way, radius, null);
        public static void Lasts(float seconds, System.Action<float, float> each, System.Action end = null) => Instance.Play(seconds, each, end);
        public static void Later(float seconds, System.Action what) => Instance.After(seconds, what);
        public static void Needle(Vector3 at, Vector3 up, float size, float since = 0) =>
            Instance.needles.Add((Matrix4x4.TRS(at, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0, Random.Range(0, 360), 0), Vector3.one), "Frost_Needle_" + Random.Range(1, 4), Time.time + since, size));
        public static GameObject Shape(string name, Mesh mesh, Material material) => Thing(name, mesh, material);
        public static void Away(GameObject made) => Gone(made);
        public static LineRenderer Stroke(Transform parent, int points, float wide, bool bright) => Line(parent, points, wide, bright, true);
        /// <summary>The water that is thrown: white strands in clear water.</summary>
        public static Material Streaming => jet = jet != null ? jet : new Material(Resources.Load<Shader>("Shaders/Jet")) { name = "Jet" };
        /// <summary>A jet of water thrown with no aim: it goes up, over, and down where it will.</summary>
        public static void Spout(Vector3 hand, Vector3 at, float radius, float flight, System.Action strike) => Instance.Jet(hand, at, radius, strike, flight);

        // ------------------------------------------------------------------ The way in

        /// <summary>The right hand of one who looks that way: just under the picture's lower edge however wide it is. Nearer the middle a jet began in the air with a stump.</summary>
        public static Vector3 Hand(Vector3 eye, Vector3 look)
        {
            var right = Vector3.Cross(Vector3.up, look);
            right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
            var view = Camera.main;

            var hand = eye + look * 0.5f + right * 0.30f - Vector3.Cross(look, right).normalized * Mathf.Max(0.48f, 0.55f * Mathf.Tan((view != null ? view.fieldOfView : 60) * 0.5f * Mathf.Deg2Rad));
            var rules = LivingField.Instance != null ? LivingField.Instance.Rules : null;

            // One who swims throws over the water, not under it.
            if (rules != null && rules.Water(hand.x, hand.z) is float face && eye.y > face && hand.y < face + 0.06f)
            {
                hand.y = face + 0.06f;
            }

            return hand;
        }

        /// <summary>A force leaves the hand for a place; `strike` is called when it gets there.</summary>
        /// <param name="way">Where it goes as it lands.</param>
        /// <param name="edge">Of a cut: the line of its edge.</param>
        public static void Send(in Impact force, Vector3 eye, Vector3 look, System.Action strike)
        {
            var at = LivingField.From(force.At);
            var way = LivingField.From(force.Dir);
            var self = Instance;
            var hand = Hand(eye, look);
            var from = force.From;

            if (from == Side.Above && force.Kind != ImpactKind.Fire && force.Kind != ImpactKind.Water && force.Kind != ImpactKind.Cold && force.Kind != ImpactKind.Blast)
            {
                hand = at - way * 9;
            }
            else if (from == Side.Below)
            {
                hand = at - way * 1.2f;
            }

            switch (force.Kind)
            {
                case ImpactKind.Cut:
                case ImpactKind.Blow:
                case ImpactKind.Wind:
                    if (force.Round)
                    {
                        // From all round at once; only one of them is the force.
                        for (var i = 0; i < 5; i++)
                        {
                            var side = Quaternion.Euler(0, i * 72 + 20, 0) * Vector3.forward;
                            self.Go(force.Kind, at - side * 4, at, side, Vector3.Cross(Vector3.up, side), force.Radius, i == 0 ? strike : null);
                        }

                        return;
                    }

                    self.Go(force.Kind, hand, at, way, LivingField.From(force.Edge), force.Radius, strike);
                    break;
                case ImpactKind.Blast:
                    self.Bang(at, force.Radius, strike);
                    break;
                case ImpactKind.Fire:
                    self.Flames(hand, at, force.Radius, strike);
                    break;
                case ImpactKind.Water:
                    self.Jet(hand, at, force.Radius, strike);
                    break;
                case ImpactKind.Cold:
                    self.Frost(hand, at, force.Radius + force.Power * 0.06f, strike);
                    break;
                case ImpactKind.Lightning when Over(at) is float face:
                    strike?.Invoke();
                    self.Branches(new Vector3(at.x, face + 0.03f, at.z));
                    self.Lamp(at + Vector3.up, new Color(0.81f, 0.88f, 1), 14, 30);
                    break;
                case ImpactKind.Lightning:
                    strike?.Invoke();
                    self.Sparks(at, 46, 9, new Color(0.80f, 0.88f, 1));
                    self.Lamp(at + Vector3.up, new Color(0.81f, 0.88f, 1), 14, 30);
                    self.Scorch(at);
                    break;
                default:
                    strike?.Invoke();
                    break;
            }
        }

        /// <summary>The height of open water under a place that lies in it or close over it; null on dry land.</summary>
        static float? Over(Vector3 at)
        {
            var rules = LivingField.Instance != null ? LivingField.Instance.Rules : null;

            return rules != null && rules.Water(at.x, at.z) is float face && at.y < face + 1.2f && face - rules.Ground(at.x, at.z) > 0.08f ? face : (float?)null;
        }

        /// <summary>Lightning upon water runs out over its face in bright branches, three or four metres.</summary>
        void Branches(Vector3 at)
        {
            var n = Mathf.RoundToInt(Random.Range(6, 9));

            for (var i = 0; i < n; i++)
            {
                const int points = 9;
                var line = Line(transform, points, Random.Range(0.05f, 0.10f), true, true);
                var way = Quaternion.Euler(0, (i + Random.value * 0.7f) * 360f / n, 0) * Vector3.forward;
                var p = at;
                var step = Random.Range(2.4f, 4.2f) / (points - 1);

                for (var k = 0; k < points; k++)
                {
                    line.SetPosition(k, p);
                    way = Quaternion.Euler(0, Random.Range(-38f, 38), 0) * way;
                    p += way * step;
                }

                Play(0.30f, (age, dt) => line.startColor = line.endColor = new Color(0.80f, 0.88f, 1, (1 - age / 0.30f) * (Random.value < 0.25f ? 0.35f : 1)), () => Destroy(line.gameObject));
            }
        }

        void Go(ImpactKind kind, Vector3 hand, Vector3 at, Vector3 way, Vector3 edge, float radius, System.Action strike)
        {
            switch (kind)
            {
                case ImpactKind.Cut: Blade(hand, at, edge, radius, strike); break;
                case ImpactKind.Blow: Punch(at, way, radius, strike); break;
                default: Gust(hand, at, way, radius, strike); break;
            }
        }

        // ------------------------------------------------------------------ Its means

        void Build()
        {
            // A fire that flies grows dark as it cools, orange, red, soot; it does not pale.
            tongues = Fiery("Tongues", 1100, Blaze.Flying, 0.7f, 2.9f);
            ball = Fiery("Fireball", 420, Blaze.Ball, 0.6f, 2.0f);
            var flying = tongues.GetComponent<ParticleSystemRenderer>();
            // Drawn out along its flight, so that one runs into the next.
            flying.renderMode = ParticleSystemRenderMode.Stretch;
            flying.velocityScale = 0.008f;
            flying.lengthScale = 1;
            plume = System_("Plume", true, 340, 0.34f, 0.5f, 2.2f, null);
            Quarters(plume, Models.Glow(Color.white, false, Blaze.Smoke));
            var thrown = plume.GetComponent<ParticleSystemRenderer>();
            thrown.renderMode = ParticleSystemRenderMode.Stretch;
            thrown.velocityScale = 0.10f;
            thrown.lengthScale = 1.1f;
            sparks = System_("Sparks", true, 380, 0.9f, 1, 0.3f, null);
            var thin = sparks.GetComponent<ParticleSystemRenderer>();
            thin.renderMode = ParticleSystemRenderMode.Stretch;
            // As long as a finger or a hand: longer, they were strokes of a pen.
            thin.velocityScale = 0.010f;
            thin.lengthScale = 1.3f;
            drops = System_("Drops", false, 760, 1.1f, 1, 0.8f, null);
            var drop = drops.GetComponent<ParticleSystemRenderer>();
            drop.renderMode = ParticleSystemRenderMode.Stretch;
            drop.velocityScale = 0.022f;
            drop.lengthScale = 1.3f;
            mist = System_("Mist", false, 460, -0.01f, 0.5f, 2, null);
            // Torn clouds, each one of four: round spots hung in the air as balls.
            Quarters(mist, Models.Glow(Color.white, false, Blaze.Smoke));
            var still = mist.textureSheetAnimation;
            still.frameOverTime = new ParticleSystem.MinMaxCurve(0);
            bits = System_("Bits", false, 320, 0.05f, 1, 1, null);
            var noise = bits.noise;
            noise.enabled = true;
            noise.strength = 1.2f;
            noise.frequency = 0.5f;
            noise.octaveCount = 1;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var holder = new GameObject("Shot's light");
            holder.transform.SetParent(transform, false);
            lamp = holder.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
        }

        /// <summary>Puffs of fire, alive in their shader (Blaze): the age and a number of its own go with each.</summary>
        ParticleSystem Fiery(string name, int most, Material material, float from, float to)
        {
            var made = System_(name, true, most, -0.05f, from, to, null);
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.6f), new GradientAlphaKey(0, 1) });
            var colour = made.colorOverLifetime;
            colour.color = fade;
            var renderer = made.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            Blaze.Streams(renderer);

            return made;
        }

        /// <summary>Its picture is four in a square, each speck runs through them from one of its own.</summary>
        static void Quarters(ParticleSystem system, Material material)
        {
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            var sheet = system.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0, 0.999f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, 1));
        }

        ParticleSystem System_(string name, bool bright, int most, float gravity, float from, float to, (float at, Color colour)[] colours)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(transform, false);
            var system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = Mathf.Max(8, (int)(most * Much));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.startSpeed = 0;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, from, 1, to));
            var colour = system.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            var keys = new List<GradientColorKey>();

            foreach (var (at, c) in colours ?? new[] { (0f, Color.white), (1f, Color.white) })
            {
                keys.Add(new GradientColorKey(c, at));
            }

            fade.SetKeys(keys.ToArray(), new[] { new GradientAlphaKey(bright ? 1 : 0, 0), new GradientAlphaKey(1, 0.10f), new GradientAlphaKey(0.75f, 0.5f), new GradientAlphaKey(0, 1) });
            colour.color = fade;
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = Models.Glow(Color.white, bright);

            return system;
        }

        void One(ParticleSystem into, Vector3 at, Vector3 speed, float size, float life, Color colour)
        {
            if (into != tongues && into != sparks && into != ball)
            {
                // What takes no light of its own is not to glow by night.
                var day = LivingFx.Day;
                colour = new Color(colour.r * day, colour.g * day, colour.b * day, colour.a);
            }

            if (!into.isPlaying)
            {
                into.Play();
            }

            into.Emit(new ParticleSystem.EmitParams { position = at, velocity = speed, startSize = size, startLifetime = life, startColor = colour, rotation = Random.Range(0, 360) }, 1);
        }

        void Play(float seconds, System.Action<float, float> each, System.Action end = null) => begun.Add(new Act { Long = seconds, Each = each, End = end });

        void After(float seconds, System.Action what)
        {
            if (what == null)
            {
                return;
            }

            if (seconds <= 0)
            {
                what();

                return;
            }

            Play(seconds, null, what);
        }

        void Lamp(Vector3 at, Color colour, float strength, float range)
        {
            if (Quality.Level < 1)
            {
                return;
            }

            lamp.transform.position = at;
            lamp.color = colour;
            lamp.range = range;
            lamp.enabled = true;
            glow = strength;
        }

        void Update()
        {
            var dt = Time.deltaTime;
            acts.AddRange(begun);
            begun.Clear();

            for (var i = acts.Count - 1; i >= 0; i--)
            {
                var act = acts[i];
                act.Age += dt;
                act.Each?.Invoke(Mathf.Min(act.Age, act.Long), dt);

                if (act.Age >= act.Long)
                {
                    acts.RemoveAt(i);
                    act.End?.Invoke();
                }
            }

            if (acts.Count > 0)
            {
                Blaze.Light(LivingFx.Day);
            }

            if (lamp.enabled)
            {
                glow = Mathf.MoveTowards(glow, 0, dt * Mathf.Max(6, glow * 9));
                lamp.intensity = glow;
                lamp.enabled = glow > 0.02f;
            }
        }

        void OnDestroy() => instance = null;

        /// <summary>A mesh of its own for a while, drawn with a see-through material by its corners' colours.</summary>
        static GameObject Thing(string name, Mesh mesh, Material material)
        {
            var made = new GameObject(name);
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = made.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            return made;
        }

        static void Gone(GameObject made)
        {
            if (made != null)
            {
                Destroy(made.GetComponent<MeshFilter>().sharedMesh);
                Destroy(made);
            }
        }

        static LineRenderer Line(Transform parent, int points, float wide, bool bright, bool soft)
        {
            var holder = new GameObject("Line");
            holder.transform.SetParent(parent, false);
            var line = holder.AddComponent<LineRenderer>();
            line.sharedMaterial = Models.Glow(Color.white, bright, soft ? Streak : Texture2D.whiteTexture);
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = points;
            line.widthMultiplier = wide;
            line.textureMode = LineTextureMode.Stretch;

            return line;
        }

        static Texture2D streak;

        /// <summary>Bright along its middle, gone toward both edges and both ends.</summary>
        static Texture2D Streak
        {
            get
            {
                if (streak == null)
                {
                    const int wide = 128, high = 32;
                    streak = new Texture2D(wide, high, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Streak" };
                    var dots = new Color32[wide * high];

                    for (var y = 0; y < high; y++)
                    {
                        for (var x = 0; x < wide; x++)
                        {
                            float across = 1 - Mathf.Abs((y + 0.5f) / high * 2 - 1), along = Mathf.Clamp01(Mathf.Sin((x + 0.5f) / wide * Mathf.PI) * 1.6f);
                            dots[y * wide + x] = new Color(1, 1, 1, across * across * along);
                        }
                    }

                    streak.SetPixels32(dots);
                    streak.Apply();
                }

                return streak;
            }
        }

        void Sparks(Vector3 at, int count, float fast, Color colour)
        {
            for (var i = 0; i < count * Much; i++)
            {
                var out_ = Random.onUnitSphere;
                out_.y = Mathf.Abs(out_.y) * 0.9f + 0.15f;
                One(sparks, at + out_ * 0.1f, out_ * fast * Random.Range(0.3f, 1), Random.Range(0.03f, 0.08f), Random.Range(0.25f, 0.9f), colour);
            }
        }

        // ------------------------------------------------------------------ The lightning

        /// <summary>Where it ran into the ground: smoke goes up from the burn, its edges glow for a moment.</summary>
        void Scorch(Vector3 at)
        {
            for (var i = 0; i < 9 * Much; i++)
            {
                var t = i / (9 * Much);
                One(mist, at + Random.insideUnitSphere * 0.2f + Vector3.up * 0.2f, Vector3.up * Mathf.Lerp(0.6f, 2.6f, t) + Random.insideUnitSphere * 0.4f, Random.Range(0.35f, 0.7f), Random.Range(1.4f, 3), new Color(0.34f, 0.34f, 0.36f, 0.34f));
            }

            for (var i = 0; i < 8 * Much; i++)
            {
                var out_ = Random.insideUnitSphere;
                out_.y = Mathf.Abs(out_.y) * 0.6f;
                One(tongues, at + out_ * 0.25f, out_ * 2.5f, Random.Range(0.35f, 0.7f), Random.Range(0.10f, 0.2f), new Color(0.72f, 0.95f, 1.6f));
            }
        }

        // ------------------------------------------------------------------ The cut

        /// <summary>A crescent of light: white along its edge, blue behind it, gone in a seventh of a second where it has been.</summary>
        void Blade(Vector3 hand, Vector3 at, Vector3 edge, float radius, System.Action strike)
        {
            var goes = at - hand;
            var far = goes.magnitude;
            goes = far > 0.01f ? goes / far : Vector3.forward;
            edge = Vector3.ProjectOnPlane(edge, goes);
            edge = edge.sqrMagnitude > 0.01f ? edge.normalized : Vector3.Cross(Vector3.up, goes).normalized;
            var blade = Crescent(radius, out var line);
            blade.transform.rotation = Quaternion.LookRotation(goes, Vector3.Cross(goes, edge));
            var fly = Mathf.Max(0.05f, far / 40);
            var struck = false;
            var block = new MaterialPropertyBlock();
            Play(fly + 0.14f, (age, dt) =>
            {
                var t = age / fly;
                blade.transform.position = hand + goes * (far * t);
                blade.transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 1, Mathf.Clamp01(age / 0.09f));

                if (t >= 1)
                {
                    if (!struck)
                    {
                        struck = true;
                        strike?.Invoke();
                        Slit(at, edge, goes, radius);
                    }

                    var left = Mathf.Clamp01(1 - (age - fly) / 0.14f);
                    block.SetColor("_BaseColor", new Color(1, 1, 1, left));
                    blade.GetComponent<MeshRenderer>().SetPropertyBlock(block);
                    line.startColor = line.endColor = new Color(1, 1, 1, left);
                }
            }, () => Gone(blade));
            Sound.AudioDirector.Play("whoosh", hand, 0.8f, 0.12f);
        }

        /// <summary>The crescent itself: its middle is the point of its edge that flies first, its edge lies along its own x.</summary>
        public static GameObject Crescent(float radius, out LineRenderer line)
        {
            const int n = 20;
            var span = Mathf.Clamp(radius, 0.7f, 2.4f);
            var corners = new Vector3[(n + 1) * 3];
            var colours = new Color[corners.Length];
            var faces = new List<int>();
            var rim = new Vector3[n + 1];

            for (var i = 0; i <= n; i++)
            {
                var a = Mathf.Lerp(-1.25f, 1.25f, i / (float)n);
                var thick = Mathf.Cos(a * 1.25f);
                thick *= thick;
                var p = new Vector3(Mathf.Sin(a) * span, 0, (Mathf.Cos(a) - 1) * span * 0.9f);
                rim[i] = p;
                corners[i * 3] = p;
                corners[i * 3 + 1] = p + Vector3.back * (0.06f + 0.26f * span * thick);
                corners[i * 3 + 2] = p + Vector3.back * (0.10f + 1.35f * span * thick);
                colours[i * 3] = new Color(0.95f, 0.98f, 1, 0.95f);
                colours[i * 3 + 1] = new Color(0.56f, 0.80f, 1, 0.50f);
                colours[i * 3 + 2] = new Color(0.40f, 0.68f, 1, 0);

                if (i < n)
                {
                    var v = i * 3;
                    faces.AddRange(new[] { v, v + 1, v + 4, v, v + 4, v + 3, v + 1, v + 2, v + 5, v + 1, v + 5, v + 4 });
                }
            }

            var mesh = new Mesh { name = "Blade" };
            mesh.SetVertices(corners);
            mesh.SetColors(colours);
            mesh.SetUVs(0, new List<Vector2>(new Vector2[corners.Length]));
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();
            var blade = Thing("Blade", mesh, Models.Glow(Color.white, true, Texture2D.whiteTexture));
            // Seen edge on it is still a line of light.
            line = Line(blade.transform, n + 1, 0.07f, true, true);
            line.useWorldSpace = false;
            line.SetPositions(rim);

            return blade;
        }

        /// <summary>Light stands along the cut for a tenth of a second.</summary>
        void Slit(Vector3 at, Vector3 edge, Vector3 goes, float radius)
        {
            var line = Line(transform, 2, 0.16f, true, true);
            line.SetPositions(new[] { at - edge * radius * 1.1f - goes * 0.05f, at + edge * radius * 1.1f - goes * 0.05f });
            Play(0.14f, (age, dt) => line.startColor = line.endColor = new Color(0.75f, 0.89f, 1, 1 - age / 0.14f), () => Destroy(line.gameObject));
            Lamp(at - goes * 0.6f, new Color(0.75f, 0.89f, 1), 3.5f, 9);

            for (var i = 0; i < 16 * Much; i++)
            {
                One(sparks, at + edge * Random.Range(-radius, radius) * 0.8f, (-goes + Random.onUnitSphere * 1.1f + Vector3.up * 0.4f) * Random.Range(1.5f, 5), Random.Range(0.02f, 0.05f), Random.Range(0.15f, 0.5f), new Color(0.75f, 0.90f, 1));
            }
        }

        // ------------------------------------------------------------------ The blow

        /// <summary>The blow itself is not seen: the air shakes, a ring of it goes out from where it lands, and dust after that.</summary>
        void Punch(Vector3 at, Vector3 way, float radius, System.Action strike)
        {
            Play(0.05f, null, () =>
            {
                strike?.Invoke();
                // No bright rim: it looked like a soap bubble.
                var ring = Ring(new Color(0.93f, 0.95f, 1, 0.13f));
                ring.transform.position = at - way * 0.12f;
                ring.transform.rotation = Quaternion.LookRotation(way);
                var block = new MaterialPropertyBlock();
                Play(0.22f, (age, dt) =>
                {
                    var t = age / 0.22f;
                    ring.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 2.1f * Mathf.Max(0.8f, radius), 1 - (1 - t) * (1 - t));
                    block.SetColor("_BaseColor", new Color(1, 1, 1, (1 - t) * (1 - t)));
                    ring.GetComponent<MeshRenderer>().SetPropertyBlock(block);
                }, () => Gone(ring));

                // Streaks of pressed air, outward and back.
                for (var i = 0; i < 18 * Much; i++)
                {
                    var out_ = Vector3.ProjectOnPlane(Random.onUnitSphere, way).normalized;
                    One(mist, at + out_ * 0.3f - way * 0.1f, out_ * Random.Range(3, 7f) - way * Random.Range(0.3f, 1.5f), Random.Range(0.20f, 0.45f), Random.Range(0.18f, 0.35f), new Color(0.92f, 0.94f, 0.97f, 0.17f));
                }

                Skirt(at, radius, 52, 5.2f);
            });
        }

        /// <summary>Dust goes out along the ground in a ring, of the ground's own colour.</summary>
        void Skirt(Vector3 at, float radius, int count, float fast)
        {
            var rules = LivingField.Instance != null ? LivingField.Instance.Rules : null;

            if (rules == null)
            {
                return;
            }

            var ground = rules.Ground(at.x, at.z);

            if (at.y > ground + 1.3f || rules.Soil.StateAt(at.x, at.z, out _).Wet > 0.5f || Over(at) != null)
            {
                return;
            }

            var earth = EarthLook.Seen(Beds.EarthOf(rules.Soil.MatterAt(at.x, at.z)).Dust);
            earth.a = 0.55f;

            for (var i = 0; i < count * Much; i++)
            {
                var a = (i + Random.value) * Mathf.PI * 2 / (count * Much);
                var out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var from = at + out_ * radius * 0.35f;
                from.y = rules.Ground(from.x, from.z) + 0.15f;
                One(mist, from, out_ * fast * Random.Range(0.4f, 1) + Vector3.up * Random.Range(0.2f, 1.1f), Random.Range(0.45f, 1), Random.Range(0.8f, 1.8f), earth);
            }
        }

        /// <summary>A flat ring round its own z, soft to both sides.</summary>
        static GameObject Ring(Color colour)
        {
            const int n = 40;
            var corners = new Vector3[n * 3];
            var colours = new Color[n * 3];
            var faces = new List<int>();

            for (var i = 0; i < n; i++)
            {
                var a = i * Mathf.PI * 2 / n;
                var out_ = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                corners[i * 3] = out_ * 0.62f;
                corners[i * 3 + 1] = out_ * 0.92f;
                corners[i * 3 + 2] = out_;
                colours[i * 3] = colours[i * 3 + 2] = new Color(colour.r, colour.g, colour.b, 0);
                colours[i * 3 + 1] = colour;
                int v = i * 3, w = (i + 1) % n * 3;
                faces.AddRange(new[] { v, v + 1, w + 1, v, w + 1, w, v + 1, v + 2, w + 2, v + 1, w + 2, w + 1 });
            }

            var mesh = new Mesh { name = "Ring" };
            mesh.SetVertices(corners);
            mesh.SetColors(colours);
            mesh.SetUVs(0, new List<Vector2>(new Vector2[corners.Length]));
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();

            return Thing("Ring", mesh, Models.Glow(Color.white, false, Texture2D.whiteTexture));
        }

        // ------------------------------------------------------------------ The blast

        void Bang(Vector3 at, float radius, System.Action strike)
        {
            One(ball, at + Vector3.up * 0.15f, Vector3.zero, 0.7f, 0.3f, Color.white);
            Play(0.08f, null, () =>
            {
                var water = Over(at) != null;
                strike?.Invoke();

                if (water)
                {
                    // In the water it is the water that is seen (LivingFx.Spout), and the flash through it.
                    Lamp(at + Vector3.up * 1.2f, new Color(0.95f, 0.93f, 0.86f), 6, 14);

                    return;
                }

                // A seventh of a second of it lies on the grass for a dozen metres round, by day too: there it has the sun to outshine.
                Lamp(at + Vector3.up * 1.4f, new Color(1, 0.85f, 0.63f), Mathf.Lerp(26, 120, LivingFx.Day), 24);
                One(ball, at + Vector3.up * 0.4f, Vector3.zero, radius * 1.1f, 0.18f, Color.white);

                for (var i = 0; i < 110 * Much; i++)
                {
                    // A ball that is torn: most of it goes up and out, its slow part is the heart; in a fifth of a second the earth it threw up is seen in its place.
                    var out_ = Random.onUnitSphere;
                    out_.y = Mathf.Abs(out_.y) * 1.2f;
                    One(ball, at + out_ * 0.35f + Vector3.up * 0.3f, out_ * Random.Range(1.2f, 7), Random.Range(0.8f, 1.9f), Random.Range(0.13f, 0.34f), Color.white);
                }

                Sparks(at + Vector3.up * 0.3f, 34, 11, new Color(1, 0.72f, 0.36f));
                Skirt(at, radius, 48, 7.5f);
                Column(at, radius);
                // What is left of it is smoke, brown-black at first, and hangs.
                for (var i = 0; i < 26 * Much; i++)
                {
                    var t = i / (26 * Much);
                    var smoke = Color.Lerp(new Color(0.15f, 0.135f, 0.12f), new Color(0.30f, 0.29f, 0.28f), t * Random.Range(0.6f, 1.2f));
                    smoke.a = Random.Range(0.24f, 0.42f);
                    One(mist, at + Random.insideUnitSphere * radius * 0.3f + Vector3.up * (0.3f + t), Vector3.up * Mathf.Lerp(1.4f, 5.5f, t) + Random.insideUnitSphere * 0.9f, Random.Range(0.8f, 1.5f) * (1 + t * 0.4f), Random.Range(2.5f, 5), smoke);
                }
            });
        }

        /// <summary>Earth goes up in a pillar as high as two or three men, opens at its head and falls back; on rock and water, their dust and spray.</summary>
        void Column(Vector3 at, float radius)
        {
            var rules = LivingField.Instance != null ? LivingField.Instance.Rules : null;

            if (rules == null || at.y > rules.Ground(at.x, at.z) + 2.5f)
            {
                return;
            }

            var wet = rules.Water(at.x, at.z).HasValue;
            var earth = wet ? new Color(0.72f, 0.78f, 0.82f) : EarthLook.Seen(Beds.EarthOf(rules.Soil.MatterAt(at.x, at.z)).Dust) * 0.72f;

            for (var i = 0; i < 80 * Much; i++)
            {
                var t = Random.value;
                var out_ = Random.insideUnitCircle;
                // Of one colour and wide, so that they make one pillar and not a heap of balls.
                var colour = earth * Random.Range(0.86f, 1.10f);
                colour.a = Random.Range(0.18f, 0.32f);
                // The fastest are in the middle: they make its head.
                var up = Mathf.Lerp(1.5f, 10.5f, t) * (1 - 0.35f * out_.magnitude);
                One(plume, at + new Vector3(out_.x, 0, out_.y) * radius * 0.30f + Vector3.up * 0.25f, new Vector3(out_.x, 0, out_.y) * Mathf.Lerp(0.7f, 2.2f, t) + Vector3.up * up, Random.Range(0.75f, 1.45f) * (1 + t * 0.3f), Random.Range(0.9f, 1.9f), colour);
            }
        }

        // ------------------------------------------------------------------ The fire

        /// <summary>Where something thrown from the hand is after a share of its way.</summary>
        static Vector3 Arc(Vector3 from, Vector3 to, float sag, float t) => Vector3.LerpUnclamped(from, to, t) + Vector3.up * (sag * 4 * t * (1 - t));

        void Flames(Vector3 hand, Vector3 at, float radius, System.Action strike)
        {
            var far = (at - hand).magnitude;
            var fly = Mathf.Clamp(far / 15, 0.10f, 1.1f);
            var sag = far * 0.03f;
            const float lasts = 0.5f;
            var struck = false;
            var owed = 0f;
            var landed = 0f;
            var hot = 0f;
            Play(fly + lasts, (age, dt) =>
            {
                if (age < lasts)
                {
                    for (owed += dt * 560 * Much; owed >= 1; owed--)
                    {
                        // Each tongue is thrown so that it comes down where the hand points.
                        var aim = at + Random.insideUnitSphere * (0.25f + far * 0.05f);
                        var t = fly * Random.Range(0.9f, 1.15f);
                        var speed = (aim - hand) / t + Vector3.up * (sag * 4 / t);

                        if (Random.value < 0.62f)
                        {
                            // Billows between the tongues: of strokes alone it looked drawn with a pen.
                            One(ball, hand + Random.insideUnitSphere * 0.10f + speed * Random.value * dt, speed * Random.Range(0.86f, 1), Random.Range(0.26f, 0.54f) * (1 + far * 0.035f), t * 1.06f, Color.white);

                            continue;
                        }

                        One(tongues, hand + Random.insideUnitSphere * 0.08f + speed * Random.value * dt, speed, Random.Range(0.32f, 0.62f) * (1 + far * 0.03f), t * 1.03f, Color.white);

                        if (Random.value < 0.10f)
                        {
                            One(sparks, hand, speed * Random.Range(0.8f, 1.1f) + Random.insideUnitSphere, Random.Range(0.02f, 0.05f), t * 1.3f, new Color(1, 0.62f, 0.25f));
                        }
                    }
                }

                hot -= dt;

                if (hot <= 0)
                {
                    hot = 0.06f;
                    Lamp(Arc(hand, at, sag, Mathf.Clamp01(age / fly)) + Vector3.up * 0.5f, new Color(1, 0.60f, 0.24f), Random.Range(3.5f, 6), 15);
                }

                if (age < fly)
                {
                    return;
                }

                if (!struck)
                {
                    struck = true;
                    strike?.Invoke();
                    Sparks(at + Vector3.up * 0.2f, 34, 3.4f, new Color(1, 0.60f, 0.22f));
                }

                if (at.y > Floor(at) + 1.6f)
                {
                    return;
                }

                // It runs out over the ground from where it lands.
                for (landed += 110 * Much * dt; landed >= 1; landed--)
                {
                    var out_ = Random.insideUnitCircle;
                    var to = at + new Vector3(out_.x, 0, out_.y) * radius * 0.4f;
                    One(tongues, to + Vector3.up * 0.12f, new Vector3(out_.x, 0.35f, out_.y) * radius * Random.Range(1.2f, 2.4f), Random.Range(0.4f, 0.85f), Random.Range(0.3f, 0.6f), Color.white);
                }
            });
            Sound.AudioDirector.Play("cast_fire", hand, 0.8f, 0.12f);
        }

        // ------------------------------------------------------------------ The water

        /// <summary>An unbroken jet from the hand: it flies, stands for a while, and its end runs after it.</summary>
        /// <param name="flight">Of one thrown up with no aim: the seconds until it comes down.</param>
        void Jet(Vector3 hand, Vector3 at, float radius, System.Action strike, float flight = 0)
        {
            var far = Mathf.Max(0.3f, (at - hand).magnitude);
            var fast = Mathf.Max(16, far / 1.3f);
            var fly = far / fast;
            var sag = far * 0.045f;

            if (flight > 0)
            {
                // It falls as all that is thrown.
                fly = flight;
                fast = Mathf.Max(6, far / fly);
                sag = 9.8f * fly * fly / 8;
            }

            const float lasts = 1;
            const int around = 12;
            var along = Mathf.Clamp(Mathf.CeilToInt(far * 3.2f), 14, 56);
            var mesh = new Mesh { name = "Jet" };
            mesh.MarkDynamic();
            var corners = new Vector3[(along + 1) * (around + 1)];
            var normals = new Vector3[corners.Length];
            var uv = new Vector2[corners.Length];
            var colours = new Color[corners.Length];
            var faces = new List<int>();

            for (var i = 0; i < along; i++)
            {
                for (var k = 0; k < around; k++)
                {
                    int v = i * (around + 1) + k, w = v + around + 1;
                    faces.AddRange(new[] { v, v + 1, w + 1, v, w + 1, w });
                }
            }

            Streaming.SetFloat("_Speed", fast);
            var tube = Thing("Jet", mesh, jet);
            var struck = false;
            var owed = 0f;
            var spent = 0f;
            Play(fly + lasts, (age, dt) =>
            {
                float head = Mathf.Clamp01(age / fly), tail = Mathf.Clamp01((age - lasts) / fly);
                var aside = Vector3.Cross(Vector3.up, at - hand).normalized;
                aside = aside.sqrMagnitude > 0.5f ? aside : Vector3.right;

                for (var i = 0; i <= along; i++)
                {
                    var t = Mathf.Lerp(tail, head, i / (float)along);
                    var middle = Arc(hand, at, sag, t);
                    var ahead = (Arc(hand, at, sag, t + 0.01f) - middle).normalized;
                    var up = Vector3.Cross(ahead, aside);
                    var metres = t * far;
                    // As thick as an arm at the hand and wider as it goes; its lumps run with it.
                    var r = Thick(metres) * (1 + 0.20f * Mathf.Sin(metres * 3.1f - age * fast * 3.1f) + 0.12f * Mathf.Sin(metres * 7.3f - age * fast * 7.3f + 1.7f));
                    middle += (aside * Mathf.Sin(metres * 1.1f - age * 9) + up * Mathf.Cos(metres * 0.9f - age * 7)) * metres * 0.006f;
                    // Its ends are rags: it begins a span from the hand, its head and its tail thin out over a stride and more.
                    var whole = Mathf.Clamp01((metres - 0.02f) / 0.25f) * Mathf.Clamp01((head - t) * far / 1.5f + (struck ? 1 : 0)) * Mathf.Clamp01(tail > 0 ? (t - tail) * far / 2.2f : 1) * Mathf.Clamp01(tail > 0 ? (1 - tail) * far / 2 : 1);

                    for (var k = 0; k <= around; k++)
                    {
                        var a = k * Mathf.PI * 2 / around;
                        var out_ = aside * Mathf.Cos(a) + up * Mathf.Sin(a);
                        var v = i * (around + 1) + k;
                        corners[v] = middle + out_ * r;
                        normals[v] = out_;
                        uv[v] = new Vector2(k / (float)around, metres);
                        colours[v] = new Color(Mathf.Clamp01(metres / 12), 0, 0, whole);
                    }
                }

                mesh.Clear();
                mesh.SetVertices(corners);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colours);
                mesh.SetTriangles(faces, 0);
                mesh.RecalculateBounds();

                // Drops and spray leave it on the way, the more the farther it has come.
                for (owed += dt * 300 * Much; owed >= 1; owed--)
                {
                    var t = Mathf.Lerp(tail, head, Mathf.Sqrt(Random.value));

                    if (t * far < 1.2f)
                    {
                        continue;
                    }

                    var r = Thick(t * far);
                    var place = Arc(hand, at, sag, t) + Random.onUnitSphere * r;

                    if (Random.value < 0.22f)
                    {
                        One(mist, place, (at - hand).normalized * fast * 0.7f + Random.insideUnitSphere, r * Random.Range(1, 1.9f), Random.Range(0.16f, 0.34f), new Color(0.88f, 0.92f, 0.95f, 0.20f));
                    }
                    else
                    {
                        One(drops, place, (at - hand).normalized * fast * Random.Range(0.7f, 1) + Random.insideUnitSphere * 1.8f, Random.Range(0.02f, 0.06f), Random.Range(0.25f, 0.6f), Water);
                    }
                }

                if (age < fly)
                {
                    return;
                }

                if (!struck)
                {
                    struck = true;
                    strike?.Invoke();
                    Crown(at, radius);
                }

                if (tail >= 1)
                {
                    return;
                }

                // As long as it strikes it breaks: a fan forward, spray upward, mist over it.
                var level = Vector3.ProjectOnPlane(at - hand, Vector3.up).normalized;

                for (spent += 260 * Much * dt; spent >= 1; spent--)
                {
                    // Two or three strides forward, down again in half a second.
                    var out_ = Random.insideUnitCircle;
                    var go = new Vector3(out_.x, 0, out_.y) * 2.2f + level * Random.Range(0.5f, 5.2f) + Vector3.up * Random.Range(0.8f, 3.0f);
                    One(drops, at + new Vector3(out_.x, 0, out_.y) * 0.3f + Vector3.up * 0.08f, go, Random.Range(0.03f, 0.11f), Random.Range(0.35f, 0.8f), Water);
                }

                if (Random.value < 18 * Much * dt)
                {
                    // Thin spray, carried on the way the jet goes, gone in less than half a second.
                    One(mist, at + Random.insideUnitSphere * 0.3f + Vector3.up * 0.25f, Vector3.up * Random.Range(0.3f, 0.9f) + level * Random.Range(1.5f, 3.5f), Random.Range(0.35f, 0.65f), Random.Range(0.22f, 0.45f), new Color(0.86f, 0.90f, 0.93f, 0.17f));
                }
            }, () => Gone(tube));
            Sound.AudioDirector.Play("cast_water", hand, 0.8f, 0.12f);
        }

        /// <summary>How thick the jet is so many metres from the hand.</summary>
        static float Thick(float metres) => Mathf.Min(0.30f, 0.055f + metres * 0.018f);

        static readonly Color Water = new Color(0.82f, 0.88f, 0.92f, 0.75f);
        static Material jet;

        /// <summary>The first of the jet throws up a crown where it lands.</summary>
        void Crown(Vector3 at, float radius)
        {
            for (var i = 0; i < 60 * Much; i++)
            {
                var a = Random.value * Mathf.PI * 2;
                var out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                One(drops, at + out_ * 0.25f + Vector3.up * 0.05f, out_ * Random.Range(1.2f, 2.8f) + Vector3.up * Random.Range(2.4f, 4.6f), Random.Range(0.05f, 0.14f), Random.Range(0.5f, 1), Water);
            }
        }

        // ------------------------------------------------------------------ The cold

        /// <summary>A pale breath to the place, then a low wave of it over the ground; needles of ice stand up, glitter hangs, a mist lies for a while.</summary>
        void Frost(Vector3 hand, Vector3 at, float radius, System.Action strike)
        {
            var far = (at - hand).magnitude;
            var breath = new Color(0.86f, 0.94f, 1, 0.26f);
            var fly = Mathf.Clamp(far / 45, 0.06f, 0.6f);

            for (var i = 0; i < 34 * Much; i++)
            {
                var t = i / (34 * Much);
                var speed = (at + Random.insideUnitSphere * 0.4f - hand) / fly;
                One(mist, hand + speed * (fly * t * 0.5f), speed * (1 - t * 0.5f), Random.Range(0.25f, 0.5f), fly * 1.05f, breath);
            }

            Play(fly, null, () =>
            {
                strike?.Invoke();
                Lamp(at + Vector3.up * 0.8f, new Color(0.81f, 0.94f, 1), 2.6f, radius * 2.5f);
                const int n = 56;
                var mesh = new Mesh { name = "Wave of cold" };
                mesh.MarkDynamic();
                var corners = new Vector3[n * 2];
                var colours = new Color[n * 2];
                var faces = new List<int>();

                for (var i = 0; i < n; i++)
                {
                    int v = i * 2, w = (i + 1) % n * 2;
                    faces.AddRange(new[] { v, v + 1, w + 1, v, w + 1, w });
                }

                var wave = Thing("Wave of cold", mesh, Models.Glow(Color.white, false, Texture2D.whiteTexture));
                Play(0.75f, (age, dt) =>
                {
                    var t = Mathf.Clamp01(age / 0.5f);
                    var r = Mathf.Lerp(0.2f, radius, 1 - (1 - t) * (1 - t));
                    var whole = 0.55f * Mathf.Clamp01(1 - (age - 0.35f) / 0.4f);

                    for (var i = 0; i < n; i++)
                    {
                        var a = i * Mathf.PI * 2 / n;
                        var wide = r * (1 + 0.07f * Mathf.Sin(a * 5 + 2) + 0.05f * Mathf.Sin(a * 11));
                        var p = at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * wide;
                        p.y = Floor(p);
                        corners[i * 2] = p;
                        corners[i * 2 + 1] = p + Vector3.up * 0.42f * (0.6f + 0.4f * Mathf.Sin(a * 7 + age * 6)) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * -0.22f;
                        colours[i * 2] = new Color(0.90f, 0.96f, 1, whole);
                        colours[i * 2 + 1] = new Color(0.80f, 0.92f, 1, 0);
                    }

                    mesh.Clear();
                    mesh.SetVertices(corners);
                    mesh.SetColors(colours);
                    mesh.SetUVs(0, new List<Vector2>(new Vector2[corners.Length]));
                    mesh.SetTriangles(faces, 0);
                    mesh.RecalculateBounds();

                    for (var i = 0; i < 110 * Much * dt; i++)
                    {
                        var a = Random.value * Mathf.PI * 2;
                        var p = at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r * Random.Range(0.7f, 1.05f);
                        p.y = Floor(p) + 0.1f;
                        One(sparks, p, Vector3.up * Random.Range(0.3f, 1.2f) + Random.insideUnitSphere * 0.5f, Random.Range(0.015f, 0.035f), Random.Range(0.6f, 1.6f), new Color(0.86f, 0.95f, 1));
                    }
                }, () => Gone(wave));
                Needles(at, radius);

                // Knee deep, for some seconds.
                for (var i = 0; i < 34 * Much; i++)
                {
                    var p = at + Flat(Random.insideUnitCircle) * radius * 0.9f;
                    p.y = Floor(p) + 0.18f;
                    One(mist, p, Flat(Random.insideUnitCircle) * 0.18f, Random.Range(0.8f, 1.6f), Random.Range(4, 9f), new Color(0.88f, 0.94f, 0.98f, 0.13f));
                }
            });
            Sound.AudioDirector.Play("cast_ice", at, 0.9f, 0.12f);
        }

        static Vector3 Flat(Vector2 p) => new Vector3(p.x, 0, p.y);

        /// <summary>The height of the ground, or of the water or the ice over it.</summary>
        static float Floor(Vector3 p)
        {
            var rules = LivingField.Instance != null ? LivingField.Instance.Rules : null;

            if (Hollows.Floor(p, out var floor))
            {
                return floor;
            }

            if (rules == null)
            {
                return Ground.HeightAt(p.x, p.z);
            }

            return Mathf.Max(rules.Ground(p.x, p.z), rules.Water(p.x, p.z) ?? float.MinValue);
        }

        readonly List<(Matrix4x4 at, string name, float since, float size)> needles = new List<(Matrix4x4, string, float, float)>();

        /// <summary>Needles of ice stand up where it struck, and melt again in half a minute.</summary>
        void Needles(Vector3 at, float radius)
        {
            for (var i = Random.Range(4, 7); i > 0; i--)
            {
                var p = at + Flat(Random.insideUnitCircle) * radius * 0.62f;
                p.y = Floor(p) - 0.01f;
                var out_ = Vector3.ProjectOnPlane(p - at, Vector3.up);
                var turn = Quaternion.FromToRotation(Vector3.up, (Vector3.up * 2.4f + out_.normalized + Random.insideUnitSphere * 0.3f).normalized) * Quaternion.Euler(0, Random.Range(0, 360), 0);
                needles.Add((Matrix4x4.TRS(p, turn, Vector3.one), "Frost_Needle_" + Random.Range(1, 4), Time.time + (p - at).magnitude / Mathf.Max(0.5f, radius) * 0.45f, Random.Range(0.5f, 0.9f)));
            }

            while (needles.Count > 60)
            {
                needles.RemoveAt(0);
            }
        }

        void LateUpdate()
        {
            for (var i = needles.Count - 1; i >= 0; i--)
            {
                var (at, name, since, size) = needles[i];
                var age = Time.time - since;

                if (age > 34)
                {
                    needles.RemoveAt(i);
                    continue;
                }

                var shape = Remains.Get(name);

                if (age <= 0 || shape == null)
                {
                    continue;
                }

                var grown = size * Mathf.Clamp01(age / 0.22f) * Mathf.Clamp01((34 - age) / 9);
                var lod = Quality.Level >= 1 ? 0 : 1;

                for (var m = 0; m < shape.Materials[lod].Length; m++)
                {
                    Graphics.RenderMesh(new RenderParams(shape.Materials[lod][m]) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true }, shape.Lods[lod], m, at * Matrix4x4.Scale(Vector3.one * grown));
                }
            }
        }

        // ------------------------------------------------------------------ The wind

        /// <summary>Streaks of air, bent a little, with leaves and dust in them.</summary>
        void Gust(Vector3 hand, Vector3 at, Vector3 way, float radius, System.Action strike)
        {
            var far = (at - hand).magnitude;
            var fast = Mathf.Max(22, far / 1.1f);
            var fly = Mathf.Max(0.05f, far / fast);
            var goes = far > 0.1f ? (at - hand) / far : way;
            var aside = Vector3.Cross(Vector3.up, goes).normalized;
            aside = aside.sqrMagnitude > 0.5f ? aside : Vector3.right;
            var up = Vector3.Cross(goes, aside);
            var count = Mathf.RoundToInt(Random.Range(6, 10) * Mathf.Lerp(0.6f, 1, Much));
            var beyond = Mathf.Min(9, radius);
            After(fly, strike);

            if (Over(at) != null && LivingField.Instance.Fx != null)
            {
                After(fly * 0.8f, () => LivingField.Instance.Fx.Gust(at - goes * 2, goes, beyond + 2, 1.6f));
            }

            for (var s = 0; s < count; s++)
            {
                var line = Line(transform, 14, Random.Range(0.10f, 0.26f), false, true);
                var off = Random.insideUnitCircle;
                var long_ = Random.Range(3, 6f);
                float bend = Random.Range(-0.5f, 0.5f), late = Random.Range(0, 0.18f), turn = Random.Range(0, 6.28f);
                var wide = Mathf.Min(2.2f, radius * 0.3f);
                var whole = Random.Range(0.16f, 0.30f);
                Play(fly + late + (beyond + long_) / fast + 0.15f, (age, dt) =>
                {
                    var front = (age - late) * fast;

                    for (var i = 0; i < 14; i++)
                    {
                        var metres = Mathf.Clamp(front - long_ * i / 13f, 0, far + beyond);
                        // The bundle opens as it goes.
                        var open = Mathf.Lerp(0.15f, 1, Mathf.Clamp01(metres / 7));
                        var p = hand + goes * metres + (aside * off.x + up * off.y * 0.6f) * wide * open + (aside * Mathf.Sin(metres * 0.55f + turn) + up * Mathf.Cos(metres * 0.4f + turn)) * bend * open;
                        var floor = Floor(p) + 0.12f;
                        p.y = Mathf.Max(p.y, floor);
                        line.SetPosition(i, p);
                    }

                    var alpha = whole * Mathf.Clamp01(age / 0.08f) * Mathf.Clamp01((far + beyond + long_ - front) / 3);
                    line.startColor = line.endColor = new Color(0.94f, 0.96f, 0.98f, alpha);
                }, () => Destroy(line.gameObject));
            }

            // What it picks up on its way.
            for (var i = 0; i < 46 * Much; i++)
            {
                var t = Random.value;
                var p = Vector3.Lerp(hand + goes * 1.5f, at, t) + aside * Random.Range(-1.4f, 1.4f);
                p.y = Floor(p) + Random.Range(0.1f, 1.4f);
                var leaf = Random.value < 0.6f;
                var colour = leaf ? Color.Lerp(new Color(0.34f, 0.42f, 0.16f), new Color(0.55f, 0.42f, 0.18f), Random.value) : new Color(0.55f, 0.50f, 0.42f, 0.35f);
                var wait = t * fly;
                var size = leaf ? Random.Range(0.05f, 0.10f) : Random.Range(0.25f, 0.5f);

                if (Over(new Vector3(p.x, p.y - 1, p.z)) is float face)
                {
                    // Over water it tears drops off the crests.
                    After(wait, () => One(drops, new Vector3(p.x, face + 0.05f, p.z), goes * Random.Range(3, 7f) + Vector3.up * Random.Range(0.6f, 2), Random.Range(0.04f, 0.10f), Random.Range(0.3f, 0.6f), Water));
                    continue;
                }

                After(wait, () => One(leaf ? bits : mist, p, goes * Random.Range(6, 15f) + Vector3.up * Random.Range(0.5f, 2.5f), size, Random.Range(0.8f, 2), colour));
            }

            Sound.AudioDirector.Play("cast_wind", hand, 0.8f, 0.12f);
        }
    }
}
