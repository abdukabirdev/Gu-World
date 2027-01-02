using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// Wood that is no longer a tree: the trunk that came down, the top that was blown off, and whatever is made of them by the next
    /// blow. Each is a true body: it topples, rolls down a slope, leans on its boughs, lies on another one, floats. And each answers to
    /// every force as the tree did: it is cut where the blade goes through it, and both halves are such pieces again; it is broken, burnt,
    /// wetted, frozen, blown along; until what is left is shorter than a forearm, and goes to splinters.
    /// </summary>
    public sealed class Logs
    {
        /// <summary>Shorter than this (metres) a piece is no body any more: the next blow makes splinters of it.</summary>
        const float Least = 0.55f;
        /// <summary>The share of a section that is gone when what is left of it breaks by itself.</summary>
        const float Through = 0.72f;

        static int Most => Quality.Level >= 2 ? 56 : Quality.Level == 1 ? 40 : 20;

        public sealed class Log
        {
            /// <summary>The body, and the child that carries its mesh in the tree's own space.</summary>
            public GameObject Root, Body;
            public Rigidbody Rigid;
            /// <summary>Its mesh as lists, in the tree's own space: the next cut is made in them.</summary>
            public CutMesh Whole;
            public bool[] Cards;
            public Forest.Stand Stand;
            public TreeWounds Tree;
            public TreeShape Shape;
            /// <summary>Which part of the trunk it is: from what height to what height of its own space. The limbs that are on it.</summary>
            public float Low, High;
            public List<int> Limbs;
            /// <summary>Cuts that did not go through (heights, ways and planes of its own space), and what each limb has borne.</summary>
            public readonly List<Notch> Cuts = new List<Notch>();
            public readonly Dictionary<int, float> Bruised = new Dictionary<int, float>();
            /// <summary>Burnt, wet, frozen, bare. Where the tree's own fire had been (y, z, w).</summary>
            public Vector4 State, Fire;
            public float Glow, Alight, Burns;
            public float Long, Thick, Mass;
            /// <summary>Its pieces are being made: till then it is what it was.</summary>
            public bool Parting, Leafy;
            public float Age, Lay, Loud, Wets, Spreads;
            public float Level = float.NaN;
            /// <summary>Called once, when it first strikes something hard: how fast.</summary>
            public System.Action<float> Lands;
            /// <summary>Called once, when it is struck before it has landed: what would break under it comes off now.</summary>
            public System.Action Sheds;
            /// <summary>The fallen tree it is, while it is in one piece (Felling keeps its account).</summary>
            public object Owner;
            /// <summary>What of its limbs is in the ground holds nothing up; it has its root ball yet; of a riven trunk which half it is (own space).</summary>
            public bool Laid, Rooted;
            public Vector3 Half;
            public Vector4 Shown = new Vector4(-9, 0, 0, 0), ShownFire;

            public float Scale => Stand.Scale;
            public Matter Wood => Tree.Wood;
            public Vector3 Middle => Rigid != null ? Rigid.worldCenterOfMass : Root.transform.position;
            public Vector3 At(float height) => Body.transform.TransformPoint(LivingField.From(TreeCut.Foot(Shape, height)));
            public float ThickAt(float height) => Shape.Trunk.ThickOn(Mathf.Clamp01(height / Mathf.Max(0.1f, Shape.Trunk.Tip.Y))) * Scale;
        }

        /// <summary>How a body begins.</summary>
        public struct Make
        {
            public Vector3 Speed, Spin;
            /// <summary>It has lain there long.</summary>
            public bool Asleep;
            public bool Laid, Rooted;
            public Vector3 Half;
        }

        sealed class Made
        {
            public CutMesh Low, High;
            public TreeWork.Arrays LowArrays, HighArrays;
            public TreeWork.Arrays[] Limbs;
            public int Grain = -1;
        }

        sealed class Job
        {
            public Log Of;
            public Task<Made> Work;
            public BoughGone[] Gone;
            public float Cut;
            public bool Parts, Torn;
            public Impact By;
            public Vector3 Push;
        }

        readonly LivingField field;
        readonly Felling felling;
        readonly Transform root;
        readonly List<Log> all = new List<Log>();
        readonly List<Job> jobs = new List<Job>();
        readonly List<(Vector3 at, float radius, float left)> wakes = new List<(Vector3, float, float)>();
        static PhysicsMaterial bark;
        float look;

        public Logs(LivingField field, Felling felling, Transform parent)
        {
            this.field = field;
            this.felling = felling;
            root = new GameObject("Logs").transform;
            root.SetParent(parent, false);
        }

        public IReadOnlyList<Log> All => all;

        static PhysicsMaterial Bark => bark != null ? bark : bark = new PhysicsMaterial("Bark") { dynamicFriction = 0.72f, staticFriction = 0.85f, bounciness = 0.04f, frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Minimum };

        // ------------------------------------------------------------------ Made

        /// <summary>A piece of a tree becomes a body where it is.</summary>
        public Log Take(GameObject holder, GameObject body, CutMesh whole, bool[] cards, in Forest.Stand stand, TreeWounds tree, float low, float high, List<int> limbs, in Make how)
        {
            var shape = TreeShape.Of(stand.Tree.Model);
            var log = new Log
            {
                Root = holder, Body = body, Whole = whole, Cards = cards, Stand = stand, Tree = tree, Shape = shape, Low = Mathf.Max(0, low), High = Mathf.Min(high, shape.Trunk.Tip.Y), Limbs = limbs,
                Laid = how.Laid, Rooted = how.Rooted, Half = how.Half,
            };
            log.High = Mathf.Max(log.High, log.Low + 0.05f);
            log.Long = (log.High - log.Low) * stand.Scale;
            log.Thick = log.ThickAt(Mathf.Lerp(log.Low, log.High, 0.3f));
            log.Leafy = limbs.Count > 2 && tree.Leaves > 0.2f && tree.Wood != Matter.DeadWood;
            log.State = Felling.StateOf(tree);
            log.Fire = felling.FireOf(tree, stand);
            Solids(log);
            var rigid = holder.AddComponent<Rigidbody>();
            log.Rigid = rigid;
            rigid.mass = log.Mass;
            rigid.linearDamping = log.Leafy ? 0.15f : 0.02f;
            rigid.angularDamping = log.Leafy ? 1.1f : 0.35f;
            // Out of what it was pressed into it comes softly, not with a leap.
            rigid.maxDepenetrationVelocity = 0.8f;
            rigid.maxAngularVelocity = 10;
            rigid.sleepThreshold = 0.02f;
            rigid.solverIterations = 10;
            rigid.interpolation = RigidbodyInterpolation.Interpolate;
            rigid.collisionDetectionMode = log.Long < 1.5f ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete;
            var tell = holder.AddComponent<LogBody>();
            tell.Log = log;
            tell.Of = this;

            if (how.Asleep)
            {
                rigid.Sleep();
            }
            else
            {
                rigid.linearVelocity = Vector3.ClampMagnitude(how.Speed, 16);
                rigid.angularVelocity = Vector3.ClampMagnitude(how.Spin, 7);
            }

            all.Add(log);
            Room();

            return log;
        }

        /// <summary>What it is solid by: rods along the trunk and along its greatest limbs.</summary>
        void Solids(Log log)
        {
            float volume = 0;
            var holder = log.Root.transform;
            // A riven trunk is half as thick, and its middle is not the tree's.
            var halved = log.Half.sqrMagnitude > 0.1f;
            var aside = halved ? log.Body.transform.TransformDirection(log.Half) : Vector3.zero;

            void Rod(Vector3 a, Vector3 b, float thick, bool boxed)
            {
                var along = b - a;
                var length = along.magnitude;

                if (length < 0.02f)
                {
                    return;
                }

                var made = new GameObject("Solid");
                made.transform.SetParent(holder, true);
                made.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, along / length));

                if (boxed || length < thick * 2.4f)
                {
                    // A short thick piece stands and lies on its cuts: it is no ball.
                    var box = made.AddComponent<BoxCollider>();
                    box.size = new Vector3(thick * 1.74f, length, thick * 1.74f);
                    box.sharedMaterial = Bark;
                }
                else
                {
                    var rod = made.AddComponent<CapsuleCollider>();
                    rod.radius = thick;
                    rod.height = length;
                    rod.sharedMaterial = Bark;
                }
            }

            var n = Mathf.Clamp(Mathf.CeilToInt(log.Long / 2.4f), 1, 7);

            for (var i = 0; i < n; i++)
            {
                float from = Mathf.Lerp(log.Low, log.High, i / (float)n), to = Mathf.Lerp(log.Low, log.High, (i + 1f) / n);
                var thick = Mathf.Max(0.025f, log.ThickAt((from + to) * 0.5f));
                Vector3 a = log.At(from), b = log.At(to);

                if (halved)
                {
                    a += aside * thick * 0.45f;
                    b += aside * thick * 0.45f;
                    thick *= 0.56f;
                }

                // Each reaches a little into the next, so that nothing catches between them.
                Rod(a, i < n - 1 ? b + (b - a).normalized * thick : b, thick, false);
                volume += Mathf.PI * thick * thick * (b - a).magnitude * (halved ? 1.6f : 1);
            }

            if (log.Rooted)
            {
                // Roots and the earth in them.
                var ball = log.Root.AddComponent<SphereCollider>();
                ball.center = holder.InverseTransformPoint(log.At(0));
                ball.radius = Mathf.Clamp(log.Stand.Radius * 2.1f, 0.25f, 1.6f);
                ball.sharedMaterial = Bark;
                volume += ball.radius * ball.radius * ball.radius * 2;
            }

            var order = new List<int>();

            foreach (var i in log.Limbs)
            {
                var limb = log.Shape.Limbs[i];

                if (limb.Parent < 0 && limb.Long * log.Scale > 0.6f)
                {
                    order.Add(i);
                }

                volume += Mathf.PI * limb.Radius * limb.Radius * limb.Long * log.Scale * log.Scale * log.Scale * 0.33f;
            }

            order.Sort((a, b) => (log.Shape.Limbs[b].Long * log.Shape.Limbs[b].Radius).CompareTo(log.Shape.Limbs[a].Long * log.Shape.Limbs[a].Radius));
            var most = Quality.Level >= 2 ? 11 : 7;

            for (var k = 0; k < order.Count && k < most; k++)
            {
                var limb = log.Shape.Limbs[order[k]];
                var to = log.Body.transform;
                var a = to.TransformPoint(LivingField.From(limb.Start));
                var b = to.TransformPoint(LivingField.From(limb.At(0.72f, out _, out _)));

                // One that is pressed into the ground already holds nothing up.
                if (log.Laid && b.y < Ground.SampleHeight(b) + 0.05f)
                {
                    continue;
                }

                Rod(a, b, Mathf.Max(0.03f, limb.Radius * log.Scale * 0.75f) + (log.Leafy ? 0.04f : 0), false);
            }

            log.Mass = Mathf.Clamp(volume * Matters.Of(log.Wood).Density * (log.Wood == Matter.Bamboo ? 0.4f : 1), 0.7f, 30000);
        }

        /// <summary>The oldest small one, or the farthest, makes room.</summary>
        void Room()
        {
            while (all.Count > Most)
            {
                var hero = Game.Focus;
                var worst = 0;
                var most = float.MinValue;

                for (var i = 0; i < all.Count - 1; i++)
                {
                    var far = (all[i].Root.transform.position - hero).magnitude;
                    var bad = far + all[i].Age * 0.4f - Mathf.Min(40, all[i].Long * 6);

                    if (bad > most)
                    {
                        (most, worst) = (bad, i);
                    }
                }

                Remove(all[worst]);
            }
        }

        public void Remove(Log log)
        {
            all.Remove(log);
            jobs.RemoveAll(job => job.Of == log);
            Felling.Drop(log.Root);
        }

        /// <summary>The tree it was has grown again: nothing of it lies there any more.</summary>
        public void Forget(long key)
        {
            for (var i = all.Count - 1; i >= 0; i--)
            {
                if (all[i].Stand.Key == key)
                {
                    Remove(all[i]);
                }
            }
        }

        /// <summary>It was cut out of a plainer mesh; here is the finest, cut the same way.</summary>
        public void Finer(Log log, CutMesh whole, Mesh mesh, Material[] worn)
        {
            if (log.Parting || log.Cuts.Count > 0)
            {
                Object.Destroy(mesh);

                return;
            }

            var filter = log.Body.GetComponent<MeshFilter>();
            var old = filter.sharedMesh;
            filter.sharedMesh = mesh;
            log.Body.GetComponent<MeshRenderer>().sharedMaterials = worn;
            log.Whole = whole;
            log.Shown.x = -9;
            Object.Destroy(old);
        }

        // ------------------------------------------------------------------ What it meets

        public void Touched(Log log, Vector3 at, float speed, Collider by)
        {
            if (speed < 1.2f)
            {
                return;
            }

            // Its own stump is the first thing it meets.
            if (speed > 2.6f && log.Lands != null && log.Age > 0.3f)
            {
                var lands = log.Lands;
                log.Lands = null;
                log.Sheds = null;
                lands(speed);
            }

            if (Time.time < log.Loud)
            {
                return;
            }

            log.Loud = Time.time + 0.28f;
            var weight = Mathf.Clamp01(log.Mass / 900);
            Sound.AudioDirector.Play(log.Mass > 250 ? "slam" : "hit_wood", at, Mathf.Clamp01((0.15f + weight) * speed * 0.14f), 0.2f);

            if (log.Mass * speed > 260 && !(field.Rules.Water(at.x, at.z) > at.y))
            {
                field.Fx.Dust(at, Mathf.Clamp(0.4f + log.Thick * 2.2f, 0.4f, 2));
            }

            if (log.Mass * speed > 2400)
            {
                // It leaves its mark in the ground.
                field.Rules.Strike(new Impact(ImpactKind.Weight, Mathf.Min(14, log.Mass * speed / 1500), LivingField.To(at), new V3(0, -1, 0), Mathf.Clamp(log.Thick * 1.5f, 0.3f, 1)));
            }

            var actor = by != null ? by.GetComponentInParent<Actors.Actor>() : null;

            if (actor != null && actor.Alive)
            {
                var harm = Mathf.Clamp(log.Mass * speed * 0.02f, 1, 70);

                if (actor is Actors.Hero hero)
                {
                    hero.TakeHit(Mathf.Min(harm, Game.Session.Stats.MaxHealth * 0.35f), at);
                }
                else if (actor is Actors.Enemy enemy)
                {
                    enemy.TakeHit(harm, false, at, 0.6f);
                }
            }
        }

        /// <summary>A step of the bodies' own time: water bears it and carries it along; the ground never swallows it.</summary>
        public void Step(Log log, float dt)
        {
            if (log.Rigid == null || log.Rigid.IsSleeping() || log.Rigid.isKinematic)
            {
                return;
            }

            log.Wets -= dt;
            Vector3 low = log.At(log.Low), high = log.At(log.High);
            var rules = field.Rules;

            if (log.Wets <= 0)
            {
                log.Wets = 0.3f;
                var middle = (low + high) * 0.5f;
                log.Level = rules.Water(middle.x, middle.z) ?? rules.Water(low.x, low.z) ?? rules.Water(high.x, high.z) ?? float.NaN;

                // What has come under the ground (its tile was made anew just then) is set upon it again.
                foreach (var p in new[] { low, middle, high })
                {
                    var under = Ground.SampleHeight(p) - p.y;

                    if (under > Mathf.Max(0.6f, log.Thick * 2))
                    {
                        log.Rigid.position += Vector3.up * (under + log.Thick);
                        log.Rigid.linearVelocity *= 0.2f;
                        break;
                    }
                }
            }

            if (float.IsNaN(log.Level) || Mathf.Min(low.y, high.y) > log.Level + log.Thick)
            {
                return;
            }

            const int parts = 5;
            var wood = log.Mass / Mathf.Max(60, Matters.Of(log.Wood).Density * (log.Wood == Matter.Bamboo ? 0.4f : 1));
            var (east, north, _) = field.Current((low.x + high.x) * 0.5f, (low.z + high.z) * 0.5f);
            var stream = new Vector3(east, 0, north);
            var wet = 0f;

            for (var i = 0; i < parts; i++)
            {
                var p = Vector3.Lerp(low, high, (i + 0.5f) / parts);
                var deep = Mathf.Clamp01((log.Level - p.y + log.Thick) / Mathf.Max(0.05f, log.Thick * 2));

                if (deep <= 0 || Ground.SampleHeight(p) > log.Level)
                {
                    continue;
                }

                wet += deep / parts;
                var up = 9.81f * 1000 * wood / parts * deep;
                var against = (log.Rigid.GetPointVelocity(p) - stream) * (log.Mass / parts * deep * 1.5f);
                log.Rigid.AddForceAtPosition(Vector3.up * up - against, p);
            }

            if (wet > 0)
            {
                log.Rigid.angularVelocity *= 1 - Mathf.Min(0.5f, wet * dt * 1.6f);

                if (wet > 0.1f)
                {
                    log.State.y = 1;
                    log.Alight = 0;
                    var speed = log.Rigid.linearVelocity.magnitude;

                    if (speed > 0.5f && Random.value < dt * speed * 3)
                    {
                        var at = Vector3.Lerp(low, high, Random.value);
                        at.y = log.Level;
                        field.Fx.Ring(at, Mathf.Clamp(log.Thick + speed * 0.1f, 0.25f, 1.3f));
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Struck

        /// <summary>A force upon all that lies within its reach. Returns whether it met any.</summary>
        public bool Strike(in Impact force)
        {
            if (force.Kind == ImpactKind.Weight || force.Power <= 0)
            {
                return false;
            }

            var at = LivingField.From(force.At);
            var any = false;

            foreach (var log in all.ToArray())
            {
                if (log.Root == null || !log.Root.activeSelf)
                {
                    continue;
                }

                var reach = force.Radius + force.Flies + log.Long * 0.6f + 4;

                if ((log.Middle - at).sqrMagnitude < reach * reach)
                {
                    any |= Hit(log, force, at);
                }
            }

            if (force.Kind == ImpactKind.Blast || force.Kind == ImpactKind.Blow || force.Kind == ImpactKind.Cut || force.Kind == ImpactKind.Water || force.Kind == ImpactKind.Fire)
            {
                Wake(at, force.Radius + 3, 0.1f);
                Wake(at, force.Radius + 3, 0.8f);
                Wake(at, force.Radius + 3, 2.2f);
            }

            return any;
        }

        /// <summary>The ground about a place has changed: what lay on it looks how it lies now.</summary>
        public void Wake(Vector3 at, float radius, float after = 0)
        {
            if (all.Count > 0 && wakes.Count < 40)
            {
                wakes.Add((at, radius, after));
            }
        }

        bool Hit(Log log, in Impact force, Vector3 at)
        {
            var body = log.Body.transform;
            var own = LivingField.To(body.InverseTransformPoint(at));
            var back = Quaternion.Inverse(body.rotation);
            V3 Turned(V3 way) => LivingField.To(back * LivingField.From(way));
            var trunk = log.Shape.Trunk;
            trunk.Gap(own, out var share);
            var height = Mathf.Clamp(trunk.At(share, out _, out _).Y, log.Low, log.High);
            var thick = Mathf.Max(0.02f, log.ThickAt(height));
            var gap = Mathf.Max(0, (log.At(height) - at).magnitude - thick);
            var works = Matters.Works(log.Wood, force.Kind, new Matters.State { Burnt = log.State.x, Wet = log.State.y, Frozen = log.State.z });
            var way = LivingField.From(force.Dir);
            var feels = force.Kind == ImpactKind.Cut ? gap <= Mathf.Max(0.4f, force.Radius) ? 1 : 0 : gap < 0.25f ? 1 : force.Fades(gap);
            var flies = force.Flies;

            // Whether the blade goes through a place: that lies on this part of its way, or about the place it strikes.
            bool Comes(Vector3 place, float most)
            {
                var off = place - at;
                var far = Vector3.Dot(off, way);

                return flies > 0 ? far >= 0 && far < flies && (off - way * far).magnitude < most : off.magnitude < most;
            }

            if (force.Kind != ImpactKind.Cut && feels <= 0.02f)
            {
                return false;
            }

            switch (force.Kind)
            {
                case ImpactKind.Fire:
                    Light(log, force.Power * feels);

                    return true;
                case ImpactKind.Water:
                    log.State.y = Mathf.Min(1, log.State.y + 0.5f);
                    log.State.z *= 0.4f;
                    log.Alight = log.Alight > 0 && Random.value < 0.3f + force.Power * 0.1f ? 0 : log.Alight;
                    Push(log, way, at, force.Power * 14 * feels, 5);

                    return true;
                case ImpactKind.Cold:
                    log.State.z = Mathf.Min(1, log.State.z + force.Power * feels / (1.5f + 30 * thick * thick));
                    log.Alight *= 0.3f;

                    return true;
                case ImpactKind.Wind:
                {
                    // By the face it offers: leaves are a sail.
                    var face = log.Long * log.Thick * 2 + (log.Leafy ? log.Limbs.Count * 0.35f : log.Limbs.Count * 0.05f);
                    Push(log, way + Vector3.up * 0.12f, log.Middle, force.Power * 10 * face * feels, 7);

                    if (log.Leafy)
                    {
                        field.Fx.Leaves(log.Middle, 0.2f * feels, log.Wood, log.Tree.Kind, log.Scale);
                        log.State.w = Mathf.Min(1, log.State.w + 0.08f * feels);
                    }

                    if (log.Alight > 0)
                    {
                        // Fanned, unless it is blown out.
                        log.Alight += 4;
                        log.Glow = 1;
                    }

                    return true;
                }
            }

            if (log.Parting)
            {
                Push(log, way, at, force.Power * 5 * feels, 4);

                return true;
            }

            if (force.Kind == ImpactKind.Lightning)
            {
                Light(log, force.Power * 1.5f * feels + 2);
            }

            var cut = force.Kind == ImpactKind.Cut;
            var plane = Turned(force.Plane);
            var gone = new List<BoughGone>();
            var budget = works * force.Power * feels;
            var clean = cut;
            float where = height, met = float.NaN;

            if (cut)
            {
                // A blade is a disc: what it goes through is cut there, and nowhere else.
                budget = works * force.Power;

                if (trunk.Through(own, plane) is float s)
                {
                    var on = trunk.At(s, out _, out _);

                    if (on.Y > log.Low && on.Y < log.High && Comes(body.TransformPoint(LivingField.From(on)), Mathf.Max(0.4f, force.Radius) + thick))
                    {
                        met = on.Y;
                    }
                }

                if (float.IsNaN(met) && gap < (flies > 0 ? 0.12f : 0.3f))
                {
                    // Along the grain: it is opened lengthwise, and comes apart where it is thinnest.
                    met = Mathf.Lerp(log.Low, log.High, 0.5f);
                    plane = new V3(0, 1, 0);
                    clean = false;
                }

                foreach (var i in log.Limbs)
                {
                    var limb = log.Shape.Limbs[i];

                    if (!(limb.Through(own, plane) is float on) || !Comes(body.TransformPoint(LivingField.From(limb.At(on, out var there, out _))), Mathf.Max(0.5f, force.Radius)))
                    {
                        continue;
                    }

                    if (Bears(log, i, Mathf.Max(0.01f, there * log.Scale), ref budget))
                    {
                        gone.Add(new BoughGone { Number = i, From = Mathf.Clamp(on, 0.02f, 0.95f), Clean = true });
                    }
                }
            }
            else
            {
                met = height;
                var reach = force.Kind == ImpactKind.Blow ? 0.5f : force.Radius;

                foreach (var i in log.Limbs)
                {
                    var limb = log.Shape.Limbs[i];
                    var off = limb.Gap(own, out _) * log.Scale;

                    if (off < reach && (force.Kind != ImpactKind.Blow || off < gap + 0.1f) && Bears(log, i, limb.Radius * log.Scale, ref budget))
                    {
                        gone.Add(new BoughGone { Number = i, From = Mathf.Clamp(0.12f / Mathf.Max(0.3f, limb.Long * log.Scale), 0.02f, 0.6f), Clean = false });
                    }
                }
            }

            var push = force.Kind == ImpactKind.Blast ? ((log.Middle - at).normalized + Vector3.up * 0.55f).normalized : force.Kind == ImpactKind.Lightning ? Vector3.up : way + Vector3.up * 0.15f;
            var strong = force.Power * feels * (force.Kind == ImpactKind.Blast ? 62 : cut ? 5 : 20);

            if (float.IsNaN(met) && gone.Count == 0)
            {
                return false;
            }

            var chips = 4;
            var parts = false;

            if (!float.IsNaN(met) && budget > 0)
            {
                var section = Timber.Section(log.Wood, thick) * Matters.Of(log.Wood).Hard * (log.State.x > 0.8f ? 0.6f : 1);
                var bites = budget / Mathf.Max(1e-4f, section);
                chips = 6 + (int)(Mathf.Min(1, bites) * 18);
                var here = Gone(log, met, thick) + bites;
                var short_ = log.Long < Least || log.Mass < 2;

                if (short_)
                {
                    if (here > 0.25f)
                    {
                        Crumble(log, at, way, force);

                        return true;
                    }
                }
                else if (here >= Through)
                {
                    parts = true;
                    // Not a slice off its very end: where it breaks there is something to either side.
                    var room = (clean ? 0.06f : 0.16f) * (log.High - log.Low);
                    where = Mathf.Clamp(met, log.Low + room, log.High - room);
                }

                if (!parts && bites > 0.02f)
                {
                    log.Cuts.Add(new Notch { Height = met, Share = Mathf.Min(1, bites), Dir = Turned(force.Dir), Plane = clean ? plane : new V3(0, 1, 0), Torn = !clean });
                }
            }

            field.Fx.Chips(at, way, chips, log.Wood);
            Sound.AudioDirector.Play(parts || gone.Count > 0 ? "crack" : "hit_wood", at, 0.9f, 0.15f);
            Push(log, push, at, strong, force.Kind == ImpactKind.Blast ? 11 : 6);

            if (log.Leafy)
            {
                field.Fx.Leaves(at, 0.25f, log.Wood, log.Tree.Kind, log.Scale);
            }

            if (parts || gone.Count > 0 || clean && log.Cuts.Count > 0)
            {
                Order(log, parts, where, clean, plane, gone.ToArray(), force, push);
            }

            return true;
        }

        /// <summary>How much of its section is gone about a height.</summary>
        static float Gone(Log log, float height, float thick)
        {
            var gone = 0f;

            foreach (var cut in log.Cuts)
            {
                gone += Mathf.Abs(cut.Height - height) * log.Scale < 0.2f + thick ? cut.Share : 0;
            }

            return gone;
        }

        /// <summary>A limb bears what it is given until it has had its price; true when it is off.</summary>
        static bool Bears(Log log, int limb, float thick, ref float budget)
        {
            if (budget <= 0)
            {
                return false;
            }

            var price = Mathf.PI * thick * thick * Matters.Of(log.Wood).Hard;
            log.Bruised.TryGetValue(limb, out var had);
            var gives = Mathf.Min(budget, price * (1 - had));
            budget -= gives;
            had += gives / Mathf.Max(1e-5f, price);
            log.Bruised[limb] = had;

            return had >= 0.98f;
        }

        void Push(Log log, Vector3 way, Vector3 at, float impulse, float fastest)
        {
            if (log.Rigid == null)
            {
                return;
            }

            log.Rigid.isKinematic = false;
            log.Rigid.WakeUp();
            log.Lay = 0;
            impulse = Mathf.Min(impulse, log.Mass * fastest);
            log.Rigid.AddForceAtPosition(way.normalized * impulse, Vector3.Lerp(log.Middle, at, 0.6f), ForceMode.Impulse);
        }

        // ------------------------------------------------------------------ Parted

        void Order(Log log, bool parts, float cut, bool clean, V3 plane, BoughGone[] gone, in Impact by, Vector3 push)
        {
            log.Parting = true;
            log.Owner = null;
            log.Sheds?.Invoke();
            log.Sheds = null;
            var whole = log.Whole;
            var cards = log.Cards;
            var shape = log.Shape;
            var own = 1 / log.Scale;
            var wedges = new List<Wedge>();

            if (!parts && clean && log.Cuts.Count > 0)
            {
                // Only the newest: the others are in its mesh already.
                var last = log.Cuts[log.Cuts.Count - 1];

                if (!last.Torn && last.Share > 0.03f)
                {
                    wedges.Add(new Wedge { Height = last.Height, Share = Mathf.Min(0.8f, last.Share), Way = last.Dir, Plane = last.Plane, Seed = (int)(log.Stand.Key % 9973) + log.Cuts.Count * 31 });
                }
            }

            var seed = (int)(log.Stand.Key % 977) + log.Cuts.Count;
            var ragged = Mathf.Max(0.02f, log.ThickAt(cut)) * own;
            var job = new Job { Of = log, Gone = gone, Cut = cut, Parts = parts, Torn = !clean, By = by, Push = push };
            job.Work = Task.Run(() =>
            {
                var made = new Made();
                lock (whole)
                {
                    if (whole.Owner == null)
                    {
                        TreeCut.Own(whole, cards, shape);
                    }
                }

                var rest = whole;

                if (gone.Length > 0)
                {
                    var (left, limbs) = TreeCut.Prune(rest, cards, shape, gone);
                    rest = left;
                    made.Limbs = new TreeWork.Arrays[limbs.Length];

                    for (var i = 0; i < limbs.Length; i++)
                    {
                        made.Limbs[i] = limbs[i] != null && limbs[i].Triangles > 3 ? TreeWork.Pack(limbs[i]) : null;
                    }
                }

                foreach (var wedge in wedges)
                {
                    rest = TreeCut.Notch(rest, cards, shape, wedge, 0.55f * own, ref made.Grain);
                }

                if (!parts)
                {
                    made.Low = rest;
                    made.LowArrays = TreeWork.Pack(rest);

                    return made;
                }

                var foot = TreeCut.Foot(shape, cut);
                // Broken, not cut: along its fibres, here longer, there shorter.
                float Torn(V3 p) => ragged * 1.5f * Mathf.Sin(p.X / ragged * 4.1f + seed) * Mathf.Cos(p.Z / ragged * 3.3f + seed * 1.7f) + ragged * 0.7f * Mathf.Sin(p.X / ragged * 11 + p.Z / ragged * 9 + seed);
                var (below, above, _) = TreeCut.Through(rest, cards, shape, foot, clean ? plane : new V3(0, 1, 0), clean ? null : (System.Func<V3, float>)Torn);
                made.Low = below;
                made.High = above;
                made.LowArrays = TreeWork.Pack(below);
                made.HighArrays = TreeWork.Pack(above);

                return made;
            });
            jobs.Add(job);
        }

        void Done(Job job)
        {
            var log = job.Of;
            Made made;
            log.Parting = false;

            try
            {
                made = job.Work.Result;
            }
            catch (System.Exception error)
            {
                Debug.LogError($"GU World: a log of {log.Tree.Kind} was not cut: {error}");

                return;
            }

            if (!all.Contains(log) || log.Root == null)
            {
                return;
            }

            if (made.Limbs != null)
            {
                Shed(log, job, made);
            }

            if (!job.Parts)
            {
                // The same piece, less its limbs or with one more notch in it.
                log.Whole = made.Low;
                var filter = log.Body.GetComponent<MeshFilter>();
                var old = filter.sharedMesh;
                filter.sharedMesh = TreeWork.Make(made.LowArrays, "Log");
                log.Body.GetComponent<MeshRenderer>().sharedMaterials = Worn(log, made.Low.Parts.Length, made.Grain, job.Torn);
                Object.Destroy(old);
                Recast(log);

                return;
            }

            var speed = log.Rigid.linearVelocity;
            var spin = log.Rigid.angularVelocity;
            var along = (log.At(log.High) - log.At(log.Low)).normalized;
            Piece(log, job, made.Low, made.LowArrays, log.Low, job.Cut, speed - along * 0.5f, spin, made.Grain, false);
            Piece(log, job, made.High, made.HighArrays, job.Cut, log.High, speed + along * 0.5f, spin, made.Grain, true);
            Remove(log);
        }

        Material[] Worn(Log log, int parts, int grain, bool torn)
        {
            var had = log.Body.GetComponent<MeshRenderer>().sharedMaterials;
            var worn = new Material[parts];

            for (var i = 0; i < parts; i++)
            {
                worn[i] = i < had.Length ? had[i] : i == grain ? Felling.Grain : felling.FaceOf(log.Wood, torn);
            }

            return worn;
        }

        /// <summary>A limb that is gone holds nothing any more.</summary>
        void Recast(Log log)
        {
            var asleep = log.Rigid.IsSleeping();

            foreach (var solid in log.Root.GetComponentsInChildren<Collider>())
            {
                solid.enabled = false;
                Object.Destroy(solid.gameObject != log.Root ? solid.gameObject : (Object)solid);
            }

            Solids(log);
            log.Rigid.mass = log.Mass;
            log.Rigid.ResetCenterOfMass();
            log.Rigid.ResetInertiaTensor();

            if (!asleep)
            {
                log.Rigid.WakeUp();
            }

            log.Shown.x = -9;
        }

        void Piece(Log from, Job job, CutMesh mesh, TreeWork.Arrays arrays, float low, float high, Vector3 speed, Vector3 spin, int grain, bool upper)
        {
            if (mesh == null || mesh.Triangles < 4)
            {
                return;
            }

            var holder = new GameObject("Log");
            holder.transform.SetParent(root, false);
            var body = new GameObject("Body");
            body.transform.SetParent(holder.transform, false);
            var was = from.Body.transform;
            // Its body's own place is its middle.
            holder.transform.position = (from.At(low) + from.At(high)) * 0.5f;
            body.transform.SetPositionAndRotation(was.position, was.rotation);
            body.transform.localScale = was.lossyScale;
            body.AddComponent<MeshFilter>().sharedMesh = TreeWork.Make(arrays, "Log");
            var renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = Worn(from, mesh.Parts.Length, grain, job.Torn);
            renderer.shadowCastingMode = Quality.Level >= 1 ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            var limbs = new List<int>();

            foreach (var i in from.Limbs)
            {
                var y = from.Shape.Limbs[from.Shape.Bough(i)].Start.Y;

                if (y >= job.Cut == upper)
                {
                    limbs.Add(i);
                }
            }

            var log = Take(holder, body, mesh, from.Cards, from.Stand, from.Tree, low, high, limbs, new Make { Speed = speed, Spin = spin, Laid = from.Laid, Rooted = from.Rooted && !upper, Half = from.Half });
            log.State = from.State;
            log.Fire = from.Fire;
            log.Alight = from.Alight;
            log.Burns = from.Burns;
            log.Glow = from.Glow;

            foreach (var cut in from.Cuts)
            {
                if (cut.Height > low + 0.02f && cut.Height < high - 0.02f)
                {
                    log.Cuts.Add(cut);
                }
            }

            foreach (var pair in from.Bruised)
            {
                if (limbs.Contains(pair.Key))
                {
                    log.Bruised[pair.Key] = pair.Value;
                }
            }

            if (job.Torn)
            {
                var along = from.Shape.Trunk.ThickOn(Mathf.Clamp01(job.Cut / Mathf.Max(0.1f, from.Shape.Trunk.Tip.Y)));
                felling.TornEnd(body.transform, from.Stand, from.Tree.Kind, job.Cut, along, upper);
            }
        }

        /// <summary>The limbs that came off fly by themselves.</summary>
        void Shed(Log log, Job job, Made made)
        {
            var stood = log.Body.transform.localToWorldMatrix;
            var most = Quality.Level >= 2 ? 14 : 8;
            var at = LivingField.From(job.By.At);

            for (var i = 0; i < job.Gone.Length; i++)
            {
                var limb = job.Gone[i];
                log.Limbs.RemoveAll(n => n == limb.Number || log.Shape.Hangs(n, limb.Number, limb.From));

                if (made.Limbs[i] == null || i >= most)
                {
                    continue;
                }

                var of = log.Shape.Limbs[limb.Number];
                var middle = stood.MultiplyPoint3x4(LivingField.From(of.At(0.5f, out _, out _)));
                var away = job.By.Kind == ImpactKind.Blast ? (middle - at).normalized : LivingField.From(job.By.Dir);
                var fast = Mathf.Clamp(job.By.Power * 0.25f, 0.6f, 7) * Random.Range(0.5f, 1) / (1 + of.Radius * log.Scale * 8);
                var worn = Worn(log, made.Limbs[i].Parts.Length, -1, !limb.Clean);
                felling.Loose(TreeWork.Make(made.Limbs[i], "Limb"), worn, stood, of, limb.From, log.Stand, log.Tree, away * fast + Vector3.up * fast * 0.4f + log.Rigid.linearVelocity, Random.insideUnitSphere * (0.5f + fast * 0.4f));
            }
        }

        /// <summary>What is too small to be cut again goes to splinters and dust.</summary>
        void Crumble(Log log, Vector3 at, Vector3 way, in Impact by)
        {
            var middle = log.Middle;
            felling.Scraps(Felling.Breed(log.Tree.Kind), middle, by, Mathf.Max(0.12f, log.Thick), 5 + (int)(log.Thick * 22), 3);
            field.Fx.Chips(middle, way, 24, log.Wood);
            field.Fx.Dust(middle, 0.35f + log.Thick);
            Sound.AudioDirector.Play("crack", at, 1, 0.2f);
            Remove(log);
        }

        // ------------------------------------------------------------------ Its fire

        void Light(Log log, float power)
        {
            if (log.State.x > 0.96f || power < Matters.Of(log.Wood).Catches * (0.35f + log.State.y * 2) * (log.State.z > 0.4f ? 2 : 1))
            {
                log.State.y = Mathf.Max(0, log.State.y - power * 0.08f);
                log.State.z = Mathf.Max(0, log.State.z - power * 0.12f);

                return;
            }

            if (log.Alight <= 0)
            {
                // A stick is gone in a quarter of a minute, a trunk burns for two or three.
                log.Burns = Mathf.Clamp(14 + 300 * log.Thick, 14, 170) * field.Rules.FireLasts;
                log.Alight = log.Burns * (1 - log.State.x);
                Sound.AudioDirector.Play("crack", log.Middle, 0.5f, 0.2f);
            }
        }

        void Burn(Log log, float dt, Vector3 blow, Vector3 hero)
        {
            var rain = LivingField.RainNow;
            log.Alight -= dt * (1 + rain * 7);
            log.State.x = Mathf.Min(1, log.State.x + dt / Mathf.Max(5, log.Burns));
            log.State.w = Mathf.Min(1, log.State.w + dt / 5);
            log.State.y = Mathf.Max(0, log.State.y - dt * 0.2f);
            log.State.z = Mathf.Max(0, log.State.z - dt * 0.2f);
            log.Glow = Mathf.MoveTowards(log.Glow, 1, dt);

            if ((log.Middle - hero).sqrMagnitude < 120 * 120)
            {
                var strong = Mathf.Clamp01(log.Alight / 6);
                var count = dt * strong * Mathf.Clamp(6 + log.Long * 7, 6, 46) * (Quality.Level >= 2 ? 1 : 0.6f);

                for (count += Random.value; count >= 1; count--)
                {
                    var at = log.At(Random.Range(log.Low, log.High)) + Random.insideUnitSphere * log.Thick * 0.8f;
                    at.y = Mathf.Max(at.y, field.Rules.Ground(at.x, at.z) + 0.04f);
                    field.Fx.Flame(at, Mathf.Clamp(0.22f + log.Thick * 1.9f, 0.22f, 1.25f) * Random.Range(0.7f, 1.2f), blow);
                }

                if (log.Limbs.Count > 0 && log.State.w < 0.97f && Random.value < dt * 22)
                {
                    // Its leaves go up in one blaze.
                    var limb = log.Shape.Limbs[log.Limbs[Random.Range(0, log.Limbs.Count)]];
                    field.Fx.Flame(log.Body.transform.TransformPoint(LivingField.From(limb.At(Random.Range(0.3f, 1), out _, out _))), Random.Range(0.5f, 1.3f), blow);
                }
            }

            log.Spreads -= dt;

            if (log.Spreads <= 0)
            {
                // What it lies on and what lies by it takes fire from it.
                log.Spreads = Random.Range(1.6f, 3);
                var at = log.At(Random.Range(log.Low, log.High));
                var ground = field.Rules.Ground(at.x, at.z);

                if (at.y < ground + log.Thick + 0.5f)
                {
                    at.y = ground;
                    var warms = new Impact(ImpactKind.Fire, 2.2f, LivingField.To(at), new V3(0, -1, 0), 0.8f);
                    field.Rules.Strike(warms);

                    foreach (var other in all)
                    {
                        if (other != log && other.Alight <= 0 && other.Root.activeSelf && (other.Middle - at).sqrMagnitude < (other.Long * 0.6f + 1) * (other.Long * 0.6f + 1) && Random.value < 0.3f)
                        {
                            Light(other, 3);
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Every frame

        readonly List<Log> spent = new List<Log>();

        public void Update(Vector3 hero, Vector2 wind, float dt)
        {
            for (var i = 0; i < jobs.Count; i++)
            {
                if (jobs[i].Work.IsCompleted)
                {
                    var job = jobs[i];
                    jobs.RemoveAt(i);
                    Done(job);

                    // One a frame: a great mesh takes its time to hand over.
                    break;
                }
            }

            for (var i = wakes.Count - 1; i >= 0; i--)
            {
                var (at, radius, left) = wakes[i];

                if (left > dt)
                {
                    wakes[i] = (at, radius, left - dt);
                    continue;
                }

                wakes.RemoveAt(i);

                foreach (var log in all)
                {
                    if (log.Root.activeSelf && (log.Middle - at).sqrMagnitude < (radius + log.Long * 0.6f) * (radius + log.Long * 0.6f))
                    {
                        log.Rigid.WakeUp();
                    }
                }
            }

            var blow = new Vector3(wind.x, 0, wind.y);
            spent.Clear();

            foreach (var log in all)
            {
                log.Age += dt;

                if (log.Alight > 0)
                {
                    Burn(log, dt, blow, hero);

                    if (log.Alight <= 0 && log.State.x > 0.85f && log.Thick < 0.10f)
                    {
                        spent.Add(log);
                    }
                }
                else if (log.Glow > 0)
                {
                    log.Glow = Mathf.Max(0, log.Glow - dt * (0.04f + LivingField.RainNow * 0.5f));
                }

                if (log.Rigid.IsSleeping())
                {
                    log.Lay += dt;

                    // Sticks and blocks sink away after some minutes; a trunk stays.
                    if (log.Long < 0.9f && log.Lay > 240 && (log.Middle - hero).sqrMagnitude > 20 * 20)
                    {
                        spent.Add(log);
                    }
                }

                if ((log.State - log.Shown).sqrMagnitude > 1e-4f || Mathf.Abs(log.Glow - log.ShownFire.x) > 0.02f)
                {
                    log.Shown = log.State;
                    log.ShownFire = new Vector4(log.Glow, log.Fire.y, log.Fire.z, log.Fire.w);
                    felling.Paint(log.Root, log.State, log.ShownFire);
                }
            }

            foreach (var log in spent)
            {
                if (log.Alight <= 0 && log.State.x > 0.85f)
                {
                    field.Fx.Dust(log.Middle, 0.5f + log.Thick, new Color(0.22f, 0.21f, 0.20f));
                }

                Remove(log);
            }

            look -= dt;

            if (look > 0)
            {
                return;
            }

            look = 0.6f;

            foreach (var log in all)
            {
                var far = (log.Root.transform.position - hero).magnitude;

                // Put away with the remains round about, and there again as one comes back.
                if (log.Root.activeSelf != far < (log.Root.activeSelf ? 170 : 150))
                {
                    log.Root.SetActive(!log.Root.activeSelf);
                }

                // Far off the ground is drawn coarser than it is, or is not solid at all.
                var still = far > 110;

                if (log.Root.activeSelf && log.Rigid.isKinematic != still)
                {
                    log.Rigid.isKinematic = still;
                }
            }
        }
    }

    /// <summary>Tells its log what the engine's body meets.</summary>
    public sealed class LogBody : MonoBehaviour
    {
        public Logs.Log Log;
        public Logs Of;

        void OnCollisionEnter(Collision hit)
        {
            if (Of != null)
            {
                Of.Touched(Log, hit.contactCount > 0 ? hit.GetContact(0).point : transform.position, hit.relativeVelocity.magnitude, hit.collider);
            }
        }

        void FixedUpdate() => Of?.Step(Log, Time.fixedDeltaTime);
    }
}
