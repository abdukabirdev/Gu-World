using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// What is on its way: a blade of light that cuts all it comes by and spends itself on it, balls of fire and of water, a spear
    /// of ice, a gust that runs over the land, a burning rock out of the sky. Each goes its way step by step and meets the world
    /// as it is at that moment; one that meets nothing ends in the air.
    /// </summary>
    public sealed class Flights : MonoBehaviour
    {
        abstract class Flight
        {
            /// <summary>A step of its way; false when it is over.</summary>
            public abstract bool Step(float dt);
            public virtual void Close() { }
        }

        static Flights instance;

        /// <summary>All of it goes at once; what comes next begins anew.</summary>
        public static void End()
        {
            if (instance != null)
            {
                DestroyImmediate(instance.gameObject);
            }
        }

        readonly List<Flight> all = new List<Flight>(), born = new List<Flight>();

        static void Send(Flight one)
        {
            if (instance == null)
            {
                instance = new GameObject("Flights").AddComponent<Flights>();
            }

            instance.born.Add(one);
        }

        /// <summary>How many are on their way.</summary>
        public static int Count => instance != null ? instance.all.Count : 0;

        void Update()
        {
            all.AddRange(born);
            born.Clear();
            var dt = Mathf.Min(Time.deltaTime, 0.05f);

            for (var i = all.Count - 1; i >= 0 && dt > 0; i--)
            {
                if (!all[i].Step(dt))
                {
                    all[i].Close();
                    all.RemoveAt(i);
                }
            }
        }

        void OnDestroy()
        {
            foreach (var one in all)
            {
                one.Close();
            }

            instance = null;
        }

        static V3 To(Vector3 v) => LivingField.To(v);

        /// <summary>The way from the hand to what the eye looks at.</summary>
        static Vector3 Aimed(Vector3 eye, Vector3 way, Vector3 hand, float far)
        {
            var met = Casting.Meet(eye + way * 0.4f, way, far, 0.3f);

            return ((met.Any ? met.At : eye + way * far) - hand).normalized;
        }

        // ------------------------------------------------------------------ A blade

        public static void Blade(Vector3 eye, Vector3 way, float power, float radius, float roll)
        {
            var side = Vector3.Cross(Vector3.up, way);
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
            var from = eye + way * 0.7f - Vector3.Cross(way, side) * 0.22f;
            Send(new Cutting(from, Aimed(eye, way, from, 90), Quaternion.AngleAxis(roll, way) * side, power, radius));
            Sound.AudioDirector.Play("whoosh", eye, 0.8f, 0.12f);
        }

        sealed class Cutting : Flight
        {
            const float Fast = 46, Far = 90;
            readonly GameObject body;
            readonly LineRenderer line;
            readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
            readonly Vector3 way, edge;
            readonly float first, span;
            Impact force;
            Vector3 at;
            float gone, ends = -1, scratched;

            public Cutting(Vector3 from, Vector3 way, Vector3 edge, float power, float radius)
            {
                this.way = way;
                edge = Vector3.ProjectOnPlane(edge, way);
                this.edge = edge.sqrMagnitude > 0.01f ? edge.normalized : Vector3.Cross(Vector3.up, way).normalized;
                at = from;
                first = power;
                span = radius;
                force = new Impact(ImpactKind.Cut, power, To(from), To(way), radius) { Edge = To(this.edge) };
                body = Shots.Crescent(radius, out line);
                body.transform.SetPositionAndRotation(at, Quaternion.LookRotation(way, Vector3.Cross(way, this.edge)));
                body.transform.localScale = Vector3.one * 0.25f;
            }

            public override bool Step(float dt)
            {
                if (ends >= 0)
                {
                    ends -= dt;
                    Shine(Mathf.Clamp01(ends / 0.14f) * 0.8f);

                    return ends > 0;
                }

                var step = Mathf.Min(Fast * dt, Far - gone);
                var met = Casting.Meet(at, way, step + 0.03f, 0, false, false);
                var far = met.Any ? Mathf.Min(met.Far, step) : step;
                force.At = To(at);
                force.Flies = Mathf.Max(0.01f, far);
                var left = LivingField.Fly(force);

                if (left < force.Power - 0.3f)
                {
                    // It has gone through something: light stands there for a moment.
                    Shots.Opens(at + way * (far * 0.5f), edge, way, Mathf.Min(span, 0.9f));
                    Sound.AudioDirector.Play("whoosh", at, 0.4f, 0.2f);
                }

                if (Cataracts.Instance != null && Cataracts.Instance.Meets(at, way, far, out var curtain))
                {
                    Cataracts.Instance.Struck(force, curtain);
                }

                force.Power = left;
                at += way * far;
                gone += far;

                if (met.Any)
                {
                    Lands(met);
                    ends = 0.14f;
                }
                else
                {
                    Scratches(far);
                    ends = force.Power < 0.5f || gone >= Far - 0.01f ? 0.14f : -1;
                }

                body.transform.position = at;
                body.transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 1, Mathf.Clamp01(gone / 3.5f));
                // What it has spent is seen: it pales.
                Shine(Mathf.Lerp(0.35f, 1, Mathf.Clamp01(force.Power / first)) * Mathf.Clamp01((Far - gone) / 12));

                return true;
            }

            void Shine(float much)
            {
                block.SetColor("_BaseColor", new Color(1, 1, 1, much));
                body.GetComponent<MeshRenderer>().SetPropertyBlock(block);
                line.startColor = line.endColor = new Color(1, 1, 1, much);
            }

            /// <summary>It comes to the ground, a stone or the water. How it lies and how steeply it comes makes the mark: a shaven strip, a long slit, a notch in a bank.</summary>
            void Lands(in Met met)
            {
                force.Flies = 0;
                force.At = To(met.At);

                if (met.Stone)
                {
                    force.Radius = 0.35f;
                    LivingField.Strike(force, false);
                    Shots.Opens(met.At, edge, way, span * 0.7f);
                    Shots.Burst(met.At, 26, 7, new Color(1, 0.86f, 0.6f));
                    Game.Shake(0.05f);

                    return;
                }

                var level = Vector3.ProjectOnPlane(way, Vector3.up);

                if (!met.Wet && Mathf.Abs(force.Plane.Y) < 0.5f && Mathf.Abs(edge.y) > 0.3f)
                {
                    // On its edge: the flatter it comes, the longer the slit it draws.
                    var into = Mathf.Max(0.05f, -Vector3.Dot(way, met.Out));
                    var longer = Mathf.Clamp(0.75f / Mathf.Max(0.28f, into), 1, 2.6f);
                    force.Radius = span * longer;
                    var middle = met.At + level.normalized * (span * (longer - 1) * 0.8f);
                    middle.y = Ground.SampleHeight(middle);
                    force.At = To(middle);
                }

                LivingField.Scar(force);

                // (Of water it is the water itself that parts: a white line stood over it.)
                if (!met.Wet)
                {
                    Shots.Opens(met.At, edge, way, span);
                }

                Game.Shake(0.08f);
            }

            /// <summary>Its lower end draws a line in the ground while its middle still flies over it.</summary>
            void Scratches(float far)
            {
                var low = edge.y > 0 ? -edge : edge;

                if (low.y > -0.25f)
                {
                    return;
                }

                var tip = at + low * span;
                var ground = Ground.SampleHeight(tip);
                var deep = ground - tip.y;

                if (deep < 0.05f || Casting.Under(at))
                {
                    scratched = 0.6f;

                    return;
                }

                scratched += far;

                if (scratched < 1.1f)
                {
                    return;
                }

                scratched = 0;
                tip.y = ground;
                var level = Vector3.ProjectOnPlane(way, Vector3.up).normalized;
                LivingField.Scar(new Impact(ImpactKind.Cut, Mathf.Min(force.Power, 1.5f + 7 * deep), To(tip), To(level), 0.75f) { Edge = new V3(0, 1, 0) });
                force.Power -= 0.2f + deep * 0.6f;
                Shots.Dusty(tip, 0.5f, 5, 1.6f);
            }

            public override void Close() => Shots.Away(body);
        }

        // ------------------------------------------------------------------ Thrown by hand

        /// <summary>It flies, drops a little on the way, and bursts on what it meets, or in the air when it has come as far as it goes.</summary>
        abstract class Thrown : Flight
        {
            protected Vector3 At, Speed;
            protected float Drops = 1.5f, Left = 80, Wide = 0.2f, Age;

            public override bool Step(float dt)
            {
                Age += dt;
                Speed += Vector3.down * (Drops * dt);

                if (Casting.Under(At))
                {
                    // The water holds it back.
                    Speed *= Mathf.Exp(-Heavy * dt);

                    if (Drowns(dt))
                    {
                        return false;
                    }
                }

                var far = Speed.magnitude * dt;
                var way = Speed.normalized;
                var met = Casting.Meet(At, way, far + 0.05f, Wide);

                if (Cataracts.Instance != null && Cataracts.Instance.Meets(At, way, far, out var curtain) && Through(curtain, way))
                {
                    return false;
                }

                if (met.Any)
                {
                    At = met.At;
                    Lands(met, way);

                    return false;
                }

                At += way * far;
                Left -= far;
                Shows(dt);

                if (Left > 0)
                {
                    return true;
                }

                Ends(way);

                return false;
            }

            /// <summary>How soon the water stops it.</summary>
            protected virtual float Heavy => 1.2f;
            /// <summary>It is under water. True: that is its end.</summary>
            protected virtual bool Drowns(float dt) => Speed.sqrMagnitude < 9;
            protected abstract void Shows(float dt);
            protected abstract void Lands(in Met met, Vector3 way);
            /// <summary>It has met nothing.</summary>
            protected abstract void Ends(Vector3 way);
            /// <summary>It goes into falling water. True: that is its end.</summary>
            protected virtual bool Through(Vector3 curtain, Vector3 way) => false;
        }

        public static void Fireball(Vector3 eye, Vector3 way, float power, float radius)
        {
            var hand = Shots.Hand(eye, way);
            Send(new Burning(hand, Aimed(eye, way, hand, 75) * 34, power, radius, 1, 75));
            Sound.AudioDirector.Play("cast_fire", hand, 0.9f, 0.12f);
        }

        static Mesh ball;

        /// <summary>A plain ball of half-width one.</summary>
        static Mesh Ball
        {
            get
            {
                if (ball != null)
                {
                    return ball;
                }

                const int around = 24, high = 16;
                var corners = new List<Vector3>();
                var faces = new List<int>();

                for (var j = 0; j <= high; j++)
                {
                    for (var i = 0; i <= around; i++)
                    {
                        float a = i * Mathf.PI * 2 / around, b = j * Mathf.PI / high;
                        corners.Add(new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Sin(b) * Mathf.Sin(a), Mathf.Cos(b)));

                        if (j < high && i < around)
                        {
                            var v = j * (around + 1) + i;
                            faces.AddRange(new[] { v, v + around + 2, v + 1, v, v + around + 1, v + around + 2 });
                        }
                    }
                }

                ball = new Mesh { name = "Ball", bounds = new Bounds(Vector3.zero, Vector3.one * 8) };
                ball.SetVertices(corners);
                ball.SetTriangles(faces, 0);
                ball.bounds = new Bounds(Vector3.zero, Vector3.one * 10);

                return ball;
            }
        }

        static Material comet;

        sealed class Burning : Thrown
        {
            readonly float power, radius, size;
            readonly GameObject body;
            float owed, lamp;

            public Burning(Vector3 from, Vector3 speed, float power, float radius, float size, float left)
            {
                (At, Speed, this.power, this.radius, this.size, Left) = (from, speed, power, radius, size, left);
                Drops = size < 0.8f ? 9 : 1.2f;
                comet = comet != null ? comet : new Material(Resources.Load<Shader>("Shaders/Comet")) { name = "Ball of fire" };
                body = Shots.Shape("Ball of fire", Ball, comet);
                var own = new MaterialPropertyBlock();
                own.SetFloat("_Seed", Random.Range(0, 99f));
                own.SetFloat("_Tail", size < 0.8f ? 2.2f : 3.2f);
                own.SetFloat("_Glow", 1);
                body.GetComponent<MeshRenderer>().SetPropertyBlock(own);
                Stands();
            }

            /// <summary>It grows out of the hand in a few steps.</summary>
            void Stands()
            {
                body.transform.SetPositionAndRotation(At, Quaternion.LookRotation(Speed.sqrMagnitude > 0.01f ? Speed : Vector3.forward));
                body.transform.localScale = Vector3.one * (0.40f * size * Mathf.Clamp01(0.25f + Age * 6));
            }

            public override void Close() => Shots.Away(body);

            protected override void Shows(float dt)
            {
                Stands();
                var back = Speed.normalized;

                for (owed += dt * (size < 0.8f ? 40 : 110) * Shots.Share; owed >= 1; owed--)
                {
                    var along = At - back * (Random.value * Speed.magnitude * dt + 0.5f * size);
                    // A mane of tongues falls behind it.
                    Shots.Tongue(along + Random.insideUnitSphere * 0.16f * size, Speed * Random.Range(0.25f, 0.55f) + Random.insideUnitSphere * 1.5f, Random.Range(0.36f, 0.7f) * size, Random.Range(0.18f, 0.36f));

                    if (Random.value < 0.16f)
                    {
                        Shots.Spark(along, Speed * Random.Range(0.2f, 0.5f) + Random.insideUnitSphere * 2.2f, Random.Range(0.025f, 0.055f), Random.Range(0.4f, 1), new Color(1, 0.62f, 0.25f));
                    }

                    if (Random.value < 0.14f)
                    {
                        Shots.Mist(along - back * 0.6f, Speed * 0.06f + Vector3.up * 0.7f, Random.Range(0.35f, 0.7f) * size, Random.Range(0.7f, 1.5f), new Color(0.17f, 0.155f, 0.145f, 0.20f));
                    }
                }

                lamp -= dt;

                if (lamp <= 0 && size > 0.6f)
                {
                    lamp = 0.05f;
                    Shots.Shine(At + Vector3.up * 0.3f, new Color(1, 0.60f, 0.24f), Random.Range(5, 7.5f) * size, 17);
                }
            }

            /// <summary>Under water it is a ball of steam in no time.</summary>
            protected override bool Drowns(float dt)
            {
                for (var i = 0; i < 3; i++)
                {
                    Shots.Mist(At + Random.insideUnitSphere * 0.5f * size, Vector3.up * Random.Range(1, 3f) + Speed * 0.1f, Random.Range(0.4f, 1) * size, Random.Range(0.5f, 1.2f), new Color(0.86f, 0.93f, 0.95f, 0.35f));
                }

                return Age > 0.4f;
            }

            protected override float Heavy => 5;

            protected override void Lands(in Met met, Vector3 way)
            {
                if (met.Wet)
                {
                    LivingField.Strike(new Impact(ImpactKind.Fire, power, To(At), new V3(0, -1, 0), radius));
                    Swell.Bowl(At, 0.75f * size, 0.34f * size);
                    Flash(Vector3.up, 0.4f);

                    return;
                }

                if (size > 0.8f)
                {
                    // It comes with a push: loose things fly, leaves come down.
                    LivingField.Strike(new Impact(ImpactKind.Blast, 2.4f, To(At), To(way), 1.7f));
                    Game.Shake(0.12f);
                }

                LivingField.Strike(new Impact(ImpactKind.Fire, power, To(At), new V3(0, -1, 0), radius));
                Flash(met.Out, 1);
            }

            protected override void Ends(Vector3 way)
            {
                if (size < 0.8f)
                {
                    return;
                }

                // Burst in the air: what is left of it falls in burning rags.
                Flash(way, 1);

                for (var i = 0; i < 7; i++)
                {
                    Send(new Burning(At, way * 7 + Random.onUnitSphere * 6.5f, 1.6f, 0.8f, 0.34f, 90));
                }
            }

            protected override bool Through(Vector3 curtain, Vector3 way)
            {
                Cataracts.Instance.Struck(new Impact(ImpactKind.Fire, power, To(curtain), To(way), radius), curtain);
                At = curtain;
                Flash(-way, 0.35f);

                return true;
            }

            void Flash(Vector3 out_, float much)
            {
                var n = (size < 0.8f ? 12 : 70) * much * Shots.Share;

                for (var i = 0; i < n; i++)
                {
                    var to = Random.onUnitSphere;
                    to = Vector3.Dot(to, out_) < -0.1f ? Vector3.Reflect(to, out_) : to;
                    Shots.Flare(At + to * 0.25f * size + out_ * 0.15f, to * Random.Range(1.2f, 6.5f) * size + out_ * 1.2f, Random.Range(0.6f, 1.6f) * size, Random.Range(0.12f, 0.34f));

                    // It runs out over what it struck.
                    var along = Vector3.ProjectOnPlane(to, out_).normalized;
                    Shots.Tongue(At + out_ * 0.12f, along * radius * Random.Range(1.0f, 2.9f) + out_ * Random.Range(0.2f, 1.6f), Random.Range(0.42f, 0.95f) * size, Random.Range(0.28f, 0.65f));
                }

                Shots.Burst(At + out_ * 0.1f, (int)(40 * size * much), 8, new Color(1, 0.64f, 0.27f));

                for (var i = 0; i < 12 * size * Shots.Share; i++)
                {
                    Shots.Mist(At + Random.insideUnitSphere * 0.6f * size, Vector3.up * Random.Range(1, 3.2f) + Random.insideUnitSphere * 0.9f, Random.Range(0.7f, 1.4f) * size, Random.Range(1.4f, 3), new Color(0.19f, 0.17f, 0.155f, 0.30f));
                }

                Shots.Shine(At + out_ * 0.9f, new Color(1, 0.68f, 0.34f), Mathf.Lerp(16, 60, LivingFx.Day) * size * much, 20);
                Sound.AudioDirector.Play("cast_fire", At, Mathf.Clamp01(0.3f + size * 0.6f), 0.2f);
            }
        }

        // ------------------------------------------------------------------ Water in one lump

        public static void WaterBall(Vector3 eye, Vector3 way, float power, float radius)
        {
            var hand = Shots.Hand(eye, way);
            Send(new Watery(hand, Aimed(eye, way, hand, 70) * 27 + Vector3.up * 0.8f, power, radius));
            Sound.AudioDirector.Play("cast_water", hand, 0.9f, 0.12f);
        }

        sealed class Watery : Thrown
        {
            const int Around = 20, High = 12;
            static Material look;
            readonly float power, radius;
            readonly GameObject body;
            readonly Mesh mesh;
            readonly Vector3[] ways = new Vector3[(Around + 1) * (High + 1)], corners = new Vector3[(Around + 1) * (High + 1)];
            readonly float turn = Random.Range(0, 9f);
            float owed;

            public Watery(Vector3 from, Vector3 speed, float power, float radius)
            {
                (At, Speed, this.power, this.radius) = (from, speed, power, radius);
                Drops = 3.2f;
                Left = 90;
                look = look != null ? look : new Material(Resources.Load<Shader>("Shaders/Lump")) { name = "Thrown water" };
                look.SetFloat("_Ripples", 5);
                mesh = new Mesh { name = "Ball of water" };
                mesh.MarkDynamic();
                var uv = new Vector2[ways.Length];
                var colours = new Color[ways.Length];
                var faces = new List<int>();

                for (var j = 0; j <= High; j++)
                {
                    for (var i = 0; i <= Around; i++)
                    {
                        float a = i * Mathf.PI * 2 / Around, b = j * Mathf.PI / High;
                        var v = j * (Around + 1) + i;
                        ways[v] = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a));
                        uv[v] = new Vector2(i / (float)Around, j * 0.16f);
                        colours[v] = new Color(0, 0, 0, 1);

                        if (j < High && i < Around)
                        {
                            faces.AddRange(new[] { v, v + 1, v + Around + 2, v, v + Around + 2, v + Around + 1 });
                        }
                    }
                }

                mesh.SetVertices(ways);
                mesh.SetNormals(ways);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colours);
                mesh.SetTriangles(faces, 0);
                body = Shots.Shape("Ball of water", mesh, look);
                body.transform.position = from;
            }

            protected override void Shows(float dt)
            {
                var size = 0.46f * Mathf.Clamp01(0.3f + Age * 5);

                for (var i = 0; i < ways.Length; i++)
                {
                    // It wobbles as it flies, and is a little longer that way.
                    var w = ways[i];
                    var swells = 1 + 0.11f * Mathf.Sin(w.x * 4 + Age * 13 + turn) + 0.10f * Mathf.Sin(w.y * 5 - Age * 11) + 0.08f * Mathf.Sin(w.z * 6 + Age * 9);
                    corners[i] = new Vector3(w.x, w.y, w.z * 1.22f) * (size * swells);
                }

                mesh.SetVertices(corners);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                body.transform.SetPositionAndRotation(At, Quaternion.LookRotation(Speed));

                for (owed += dt * 120 * Shots.Share; owed >= 1; owed--)
                {
                    var off = Random.onUnitSphere * size;
                    Shots.Droplet(At + off, Speed * Random.Range(0.6f, 0.9f) + off * 2.4f, Random.Range(0.025f, 0.08f), Random.Range(0.3f, 0.7f));

                    if (Random.value < 0.12f)
                    {
                        Shots.Mist(At + off, Speed * 0.5f, Random.Range(0.3f, 0.55f), Random.Range(0.18f, 0.35f), new Color(0.88f, 0.92f, 0.95f, 0.16f));
                    }
                }
            }

            protected override void Lands(in Met met, Vector3 way)
            {
                var level = Vector3.ProjectOnPlane(way, Vector3.up);
                LivingField.Strike(new Impact(ImpactKind.Water, power, To(At), To((level.normalized + Vector3.down * 0.7f).normalized), radius));
                LivingField.Strike(new Impact(ImpactKind.Blow, 5, To(At), To(way), 0.8f), false);

                if (met.Wet)
                {
                    Swell.Bowl(At, 1.1f, 0.7f);
                }

                Breaks(met.Out, level * 5);
            }

            protected override void Ends(Vector3 way) => Breaks(way, Speed * 0.4f);

            protected override bool Through(Vector3 curtain, Vector3 way)
            {
                Cataracts.Instance.Struck(new Impact(ImpactKind.Water, power, To(curtain), To(way), radius), curtain);

                return false;
            }

            void Breaks(Vector3 out_, Vector3 on)
            {
                for (var i = 0; i < 170 * Shots.Share; i++)
                {
                    var to = Random.onUnitSphere;
                    to = Vector3.Dot(to, out_) < 0 ? Vector3.Reflect(to, out_) : to;
                    Shots.Droplet(At + to * 0.3f, to * Random.Range(1.5f, 6.5f) + on * Random.Range(0.1f, 0.9f) + Vector3.up * Random.Range(0.4f, 2.6f), Random.Range(0.04f, 0.17f), Random.Range(0.45f, 1.1f));
                }

                for (var i = 0; i < 16 * Shots.Share; i++)
                {
                    Shots.Mist(At + Random.insideUnitSphere * 0.5f, Random.insideUnitSphere * 2.4f + on * 0.3f + Vector3.up, Random.Range(0.6f, 1.3f), Random.Range(0.35f, 0.8f), new Color(0.88f, 0.92f, 0.95f, 0.22f));
                }

                Shots.Splashes(At, radius);
                Sound.AudioDirector.Play("step_water", At, 1, 0.2f);
            }

            public override void Close() => Shots.Away(body);
        }

        // ------------------------------------------------------------------ A spear of ice

        public static void Icicle(Vector3 eye, Vector3 way, float power, float radius)
        {
            var hand = Shots.Hand(eye, way);
            Send(new Piercing(hand, Aimed(eye, way, hand, 90) * 48, power, radius));
            Sound.AudioDirector.Play("cast_ice", hand, 0.9f, 0.12f);
        }

        sealed class Piercing : Thrown
        {
            readonly float power, radius;
            float owed;

            public Piercing(Vector3 from, Vector3 speed, float power, float radius)
            {
                (At, Speed, this.power, this.radius) = (from, speed, power, radius);
                Drops = 2;
                Left = 90;
            }

            protected override void Shows(float dt)
            {
                var shape = Remains.Get("Frost_Needle_2");
                var way = Speed.normalized;

                if (shape != null)
                {
                    var size = 1.5f / Mathf.Max(0.2f, shape.Height) * Mathf.Clamp01(0.3f + Age * 7);
                    var turn = Quaternion.FromToRotation(Vector3.up, way) * Quaternion.Euler(0, Age * 540, 0);
                    var place = Matrix4x4.TRS(At - way * 1.1f, turn, new Vector3(size, size, size));

                    for (var m = 0; m < shape.Materials[0].Length; m++)
                    {
                        Graphics.RenderMesh(new RenderParams(shape.Materials[0][m]) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true }, shape.Lods[0], m, place);
                    }
                }

                for (owed += dt * 110 * Shots.Share; owed >= 1; owed--)
                {
                    var along = At - way * (Random.value * Speed.magnitude * dt + 0.5f);
                    Shots.Mist(along + Random.insideUnitSphere * 0.12f, Speed * 0.08f + Random.insideUnitSphere * 0.4f, Random.Range(0.22f, 0.5f), Random.Range(0.35f, 0.9f), new Color(0.84f, 0.93f, 1, 0.22f));
                    Shots.Spark(along, Speed * 0.15f + Random.insideUnitSphere * 1.1f, Random.Range(0.012f, 0.03f), Random.Range(0.4f, 1), new Color(0.82f, 0.94f, 1));
                }
            }

            protected override void Lands(in Met met, Vector3 way)
            {
                var (at, strong, wide, wet) = (At, power, radius, met.Wet);

                if (!wet)
                {
                    // It goes in before its cold does.
                    LivingField.Strike(new Impact(ImpactKind.Blow, 14, To(at), To(way), 0.5f), !met.Trunk && !met.Limb);
                }

                Shots.Chill(at, wide + strong * 0.04f, () => LivingField.Strike(new Impact(ImpactKind.Cold, strong, To(at), new V3(0, -1, 0), wide)));

                for (var i = 0; i < 6; i++)
                {
                    // It bursts into needles, each the way it was thrown.
                    var out_ = (met.Out * 1.3f - way * 0.3f + Random.onUnitSphere).normalized;
                    Shots.Needle(at - out_ * 0.05f, out_, Random.Range(0.7f, 1.35f));
                }

                LivingField.Instance?.Fx.Shatter(at, 0.6f, 8);
                Sound.AudioDirector.Play("crack", at, 0.9f, 0.15f);
                Game.Shake(0.08f);
            }

            protected override void Ends(Vector3 way)
            {
                LivingField.Instance?.Fx.Shatter(At, 0.5f, 6);

                for (var i = 0; i < 12 * Shots.Share; i++)
                {
                    Shots.Mist(At + Random.insideUnitSphere * 0.4f, Random.insideUnitSphere * 1.5f, Random.Range(0.4f, 0.9f), Random.Range(0.8f, 1.8f), new Color(0.84f, 0.93f, 1, 0.24f));
                }
            }

            protected override bool Through(Vector3 curtain, Vector3 way)
            {
                Cataracts.Instance.Struck(new Impact(ImpactKind.Cold, power, To(curtain), To(way), radius), curtain);

                return true;
            }
        }

        // ------------------------------------------------------------------ A stone by hand

        public static void Boulder(Vector3 eye, Vector3 way, float size)
        {
            var from = eye + way * (size + 1.1f) - Vector3.up * 0.1f;
            LivingField.Hurl(from, way * 25 + Vector3.up * 1.6f, size);
            Sound.AudioDirector.Play("whoosh", eye, 1, 0.3f);
        }

        // ------------------------------------------------------------------ A gust

        public static void Gale(Vector3 eye, Vector3 way, float power, float radius)
        {
            var hand = Shots.Hand(eye, way);
            var met = Casting.Meet(eye + way * 0.4f, way, 48, 1.5f, false);
            var far = met.Any ? met.Far + 0.4f : 48;

            if (Cataracts.Instance != null && Cataracts.Instance.Meets(eye, way, far, out var curtain))
            {
                Cataracts.Instance.Struck(new Impact(ImpactKind.Wind, power, To(curtain), To(way), radius), curtain);
            }

            Shots.Blows(hand, eye + way * far, way, radius);
            Send(new Blowing(eye, way, far, power, radius));
        }

        /// <summary>Its front runs out from the hand. What it comes by feels a part of it, and where it ends up all of it is felt.</summary>
        sealed class Blowing : Flight
        {
            readonly Vector3 from, way;
            readonly float far, power, radius;
            float gone, next = 5;
            bool struck;

            public Blowing(Vector3 from, Vector3 way, float far, float power, float radius) => (this.from, this.way, this.far, this.power, this.radius) = (from, way, far, power, radius);

            public override bool Step(float dt)
            {
                gone += Mathf.Max(26, far / 1.1f) * dt;

                for (; next <= Mathf.Min(gone, far - 3); next += 5)
                {
                    LivingField.Strike(new Impact(ImpactKind.Wind, power * 0.45f, To(from + way * next), To(way), 4.2f), false);
                }

                if (!struck && gone >= far)
                {
                    struck = true;
                    LivingField.Strike(new Impact(ImpactKind.Wind, power, To(from + way * far), To(way), radius), false);
                    Game.Shake(0.06f);
                    gone = far;
                    next = 0;
                }

                // Beyond where it struck it runs on along the ground, weaker and weaker.
                if (struck)
                {
                    var on = Vector3.ProjectOnPlane(way, Vector3.up).normalized * (gone - far);

                    if (gone - far >= next + 6)
                    {
                        next += 6;
                        var at = from + way * far + on;
                        at.y = Ground.SampleHeight(at) + 0.8f;
                        LivingField.Strike(new Impact(ImpactKind.Wind, power * (0.4f - next * 0.018f), To(at), To(way), 5), false);
                    }
                }

                return !struck || gone < far + 18;
            }
        }

        // ------------------------------------------------------------------ Out of the sky

        public static void Meteor(Vector3 at, Vector3 level, float power, float radius)
        {
            var aside = Vector3.Cross(Vector3.up, level) * Random.Range(-45f, 45f);
            var from = at + level * Random.Range(40f, 75f) + aside + Vector3.up * 190;
            Send(new Falling(from, (at - from).normalized * 92, at, power, radius));
            Sound.AudioDirector.Play("cast_fire", at + Vector3.up * 20, 1, 0.4f);
        }

        sealed class Falling : Thrown
        {
            readonly Vector3 goal;
            readonly float power, radius;
            readonly GameObject body;
            float owed, lamp;

            public Falling(Vector3 from, Vector3 speed, Vector3 goal, float power, float radius)
            {
                (At, Speed, this.goal, this.power, this.radius) = (from, speed, goal, power, radius);
                Drops = 0;
                Left = (goal - from).magnitude + 12;
                Wide = 0.8f;
                var shape = Forest.AnyStone(goal);

                if (shape != null)
                {
                    body = Shots.Shape("Meteor", Object.Instantiate(shape), Models.Glow(new Color(1, 0.46f, 0.16f), false));
                    body.transform.localScale = Vector3.one * (1.9f / Mathf.Max(0.1f, shape.bounds.size.magnitude * 0.58f));
                }
            }

            protected override void Shows(float dt)
            {
                var back = Speed.normalized;

                if (body != null)
                {
                    body.transform.SetPositionAndRotation(At, Quaternion.Euler(Age * 310, Age * 140, 0));
                }

                for (owed += dt * 210 * Shots.Share; owed >= 1; owed--)
                {
                    var along = At - back * (Random.value * Speed.magnitude * dt);
                    Shots.Flare(along + Random.insideUnitSphere * 0.5f, Speed * 0.96f, Random.Range(2.0f, 3.1f), Random.Range(0.07f, 0.13f));
                    Shots.Tongue(along + Random.insideUnitSphere * 0.8f, Speed * Random.Range(0.35f, 0.6f) + Random.insideUnitSphere * 3, Random.Range(1.5f, 2.9f), Random.Range(0.3f, 0.6f));

                    if (Random.value < 0.45f)
                    {
                        Shots.Mist(along - back * 3, Speed * 0.03f + Random.insideUnitSphere, Random.Range(1.6f, 3.2f), Random.Range(2.2f, 4.5f), new Color(0.16f, 0.145f, 0.135f, 0.34f));
                    }
                }

                lamp -= dt;

                if (lamp <= 0)
                {
                    lamp = 0.04f;
                    Shots.Shine(At, new Color(1, 0.62f, 0.28f), 22, 90);
                }
            }

            protected override void Lands(in Met met, Vector3 way)
            {
                // It does not stop at a crown: down it goes.
                var at = At;

                if (!met.Wet && At.y > Ground.SampleHeight(At) + 1.2f)
                {
                    at = goal;
                }

                LivingField.Strike(new Impact(ImpactKind.Blast, power, To(at), To(met.Wet ? Vector3.down : way), radius));
                LivingField.Strike(new Impact(ImpactKind.Fire, 14, To(at), new V3(0, -1, 0), radius * 1.15f));
                Atmosphere.Lighten();
                Game.Shake(Mathf.Lerp(1.3f, 0.3f, (Game.Focus - at).magnitude / 120));
                Sound.AudioDirector.Play("slam", at, 1, 0.1f);
                Shots.Shine(at + Vector3.up * 3, new Color(1, 0.72f, 0.42f), Mathf.Lerp(60, 260, LivingFx.Day), 60);

                if (met.Wet)
                {
                    return;
                }

                for (var i = 0; i < 130 * Shots.Share; i++)
                {
                    var out_ = Random.onUnitSphere;
                    out_.y = Mathf.Abs(out_.y) * 1.3f;
                    Shots.Flare(at + out_ + Vector3.up, out_ * Random.Range(4, 17f), Random.Range(1.8f, 4.2f), Random.Range(0.22f, 0.6f));
                }

                for (var i = 0; i < 60 * Shots.Share; i++)
                {
                    var a = Random.value * Mathf.PI * 2;
                    var out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Shots.Mist(at + out_ * 2 + Vector3.up * 0.6f, out_ * Random.Range(7, 15f) + Vector3.up * Random.Range(0.3f, 1.8f), Random.Range(1.6f, 3.2f), Random.Range(1.4f, 2.8f), new Color(0.42f, 0.37f, 0.31f, 0.34f));
                    Shots.Plume(at + out_ * Random.Range(0, 2f) + Vector3.up, out_ * Random.Range(1, 5f) + Vector3.up * Random.Range(6, 17f), Random.Range(1.2f, 2.4f), Random.Range(1.6f, 3), new Color(0.25f, 0.21f, 0.18f, 0.34f));
                }

                Shots.Burst(at + Vector3.up, 90, 20, new Color(1, 0.66f, 0.3f));

                for (var i = 0; i < 9; i++)
                {
                    // Burning pieces of it come down all round.
                    var out_ = Random.insideUnitCircle.normalized * Random.Range(4, 11f);
                    Send(new Burning(at + Vector3.up * 2.5f, new Vector3(out_.x, Random.Range(6, 13f), out_.y), 2.4f, 1.1f, 0.5f, 120));
                }

                // What is left of it lies in the pit it made.
                LivingField.Hurl(at + Vector3.up * 1.2f, Vector3.up * 2 + Random.insideUnitSphere, 1.25f);
            }

            protected override void Ends(Vector3 way) => Lands(new Met { Any = true, At = goal, Out = Vector3.up }, way);

            public override void Close() => Shots.Away(body);
        }
    }
}
