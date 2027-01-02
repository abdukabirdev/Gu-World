using System.Collections.Generic;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// Loose wood: twigs torn off a bush, limbs off a tree, snags, strips of bark, splinters, the tops that were cut off. Each
    /// is a rod with two ends that fly, strike the ground and slide on it by themselves, so it tumbles, lies along the slope and
    /// leans on a rim without the engine's bodies. It lies for some minutes, then sinks away.
    /// </summary>
    public sealed class Debris
    {
        /// <summary>One loose piece.</summary>
        public sealed class Piece
        {
            /// <summary>What it is drawn with: a model of the library, or a mesh of its own (cut from what stood there), which goes with it.</summary>
            public Remains.Shape Shape;
            public Mesh Own;
            public Material[] Wears;
            /// <summary>Its two ends now and a moment ago.</summary>
            public Vector3 A, B, OldA, OldB;
            /// <summary>How far each end keeps off the ground: a limb lies on its twigs.</summary>
            public float ThickA, ThickB;
            public float Long, Scale = 1;
            /// <summary>The model's own point that is the rod's middle, and the turn that lays its length along the rod.</summary>
            public Vector3 Middle;
            public Quaternion Into = Quaternion.identity;
            /// <summary>Which of its sides is up, and how fast it rolls about its length (radians a second).</summary>
            public Vector3 Up = Vector3.up;
            public float Rolls;
            /// <summary>Burnt, wet, frozen, leaves gone; how it glows (1: as it burns; it dies down by itself).</summary>
            public Vector4 State;
            public float Glow;
            /// <summary>From what height to what height of its own mesh the fire has been, and whether the leaves are gone there (y, z, w; z not over y: all of it).</summary>
            public Vector4 Burnt;
            /// <summary>What the air does to it: a twig in leaf flies worse than a splinter.</summary>
            public float Drag = 0.5f;
            public float Rests = 90;
            /// <summary>Whose wood it is: what it breaks into is called by it.</summary>
            public string Breed, Kind;
            public Matter Wood = Matter.Hardwood;
            public bool Leafy;
            /// <summary>It burns by itself, so many seconds yet; the water it floats on.</summary>
            public float Alight, Level = float.NaN;
            public bool Afloat;
            public bool Lies;
            public int Still;
            public float Struck;
        }

        sealed class Batch
        {
            public readonly List<Matrix4x4> At = new List<Matrix4x4>();
        }

        const float Weight = 9.81f;
        readonly List<Piece> all = new List<Piece>();
        readonly Dictionary<(Mesh, int), (Batch batch, Material[] wears)> batches = new Dictionary<(Mesh, int), (Batch, Material[])>();
        readonly Matrix4x4[] places = new Matrix4x4[128];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly int most;
        static readonly int StateId = Shader.PropertyToID("_State"), FireId = Shader.PropertyToID("_Fire");
        int turn;

        /// <summary>A heavy piece came down: where, how long it is, how fast.</summary>
        public System.Action<Vector3, float, float> Falls;

        public int Count => all.Count;

        /// <summary>Not drawn: to learn what they cost (AutoMap's `tune`).</summary>
        public static bool Unseen;

        public Debris() => most = Quality.Level >= 2 ? 260 : Quality.Level == 1 ? 160 : 70;

        // ------------------------------------------------------------------ Thrown

        /// <summary>A piece of the library into the air. Its length lies along the model's X, its middle is the model's own zero.</summary>
        public Piece Throw(string name, Vector3 at, Quaternion turn, float size, Vector3 speed, float spin, float thick)
        {
            var shape = Remains.Get(name);

            if (shape == null)
            {
                return null;
            }

            var breed = name.IndexOf('_');
            var piece = new Piece { Shape = shape, Scale = size, Long = Mathf.Max(0.08f, shape.Width * size), ThickA = thick, ThickB = thick, Breed = breed > 0 ? name.Substring(0, breed) : name };
            Cast(piece, at, turn * Vector3.right, turn * Vector3.up, speed, spin);

            return piece;
        }

        /// <summary>A piece with a mesh of its own, from where it stood: its rod goes from `from` to `to` (in the world).</summary>
        /// <param name="stood">The mesh's own transform as it stood.</param>
        public Piece Loose(Mesh mesh, Material[] wears, Matrix4x4 stood, Vector3 from, Vector3 to, float scale, Vector3 speed, Vector3 spin, float thickFrom, float thickTo)
        {
            var along = to - from;
            var length = Mathf.Max(0.1f, along.magnitude);
            var own = stood.inverse;
            var into = own.MultiplyVector(along).normalized;
            var up = Mathf.Abs(into.y) > 0.9f ? Vector3.forward : Vector3.up;
            up = Vector3.ProjectOnPlane(up, into).normalized;
            var piece = new Piece
            {
                Own = mesh, Wears = wears, Long = length, Scale = scale, Middle = own.MultiplyPoint3x4((from + to) * 0.5f), ThickA = thickFrom, ThickB = thickTo,
                // What lies along the mesh's `into` has to lie along the rod's X.
                Into = Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(into, up), up)),
            };
            var side = stood.MultiplyVector(up).normalized;
            // What was pressed into the ground as its tree lay down comes off on top of it: pushed out as it flies it was thrown into the sky.
            var middle = (from + to) * 0.5f;
            var sunk = Mathf.Max(Ground.SampleHeight(from) + thickFrom - from.y, Ground.SampleHeight(to) + thickTo - to.y, Ground.SampleHeight(middle) + Mathf.Min(thickFrom, thickTo) * 0.7f - middle.y);

            if (sunk > 0)
            {
                from.y += sunk;
                to.y += sunk;
                speed.y = Mathf.Clamp(speed.y, -1, 1.5f);
            }

            Cast(piece, (from + to) * 0.5f, along / length, side, speed, 0);
            const float moment = 1 / 60f;
            piece.OldA = piece.A - (speed + Vector3.Cross(spin, piece.A - (from + to) * 0.5f)) * moment;
            piece.OldB = piece.B - (speed + Vector3.Cross(spin, piece.B - (from + to) * 0.5f)) * moment;

            return piece;
        }

        void Cast(Piece piece, Vector3 at, Vector3 along, Vector3 up, Vector3 speed, float spin)
        {
            var half = along * (piece.Long * 0.5f);
            piece.A = at - half;
            piece.B = at + half;
            piece.Up = up;
            var whirls = Random.onUnitSphere * spin;
            const float moment = 1 / 60f;
            piece.OldA = piece.A - (speed + Vector3.Cross(whirls, -half)) * moment;
            piece.OldB = piece.B - (speed + Vector3.Cross(whirls, half)) * moment;
            piece.Rolls = Random.Range(-1f, 1f) * spin;
            all.Add(piece);

            if (all.Count > most)
            {
                // The longest lain of the small ones makes room.
                var oldest = -1;

                for (var i = 0; i < all.Count - 1; i++)
                {
                    if (all[i].Lies && (oldest < 0 || all[i].Rests * (1 + all[i].Long) < all[oldest].Rests * (1 + all[oldest].Long)))
                    {
                        oldest = i;
                    }
                }

                Drop(oldest < 0 ? 0 : oldest);
            }
        }

        void Drop(int i)
        {
            if (all[i].Own != null)
            {
                Object.Destroy(all[i].Own);
            }

            all.RemoveAt(i);
        }

        // ------------------------------------------------------------------ Struck

        /// <summary>A force upon what lies about: it is thrown, broken shorter and shorter until there are only chips and dust, takes fire, is put out.</summary>
        public bool Strike(in Impact force, LivingField field)
        {
            if (all.Count == 0 || force.Kind == ImpactKind.Weight || force.Power <= 0)
            {
                return false;
            }

            Vector3 at = LivingField.From(force.At), way = LivingField.From(force.Dir);
            var hard = force.Kind == ImpactKind.Cut || force.Kind == ImpactKind.Blow;
            var reach = force.Flies > 0 ? 0.15f : hard ? Mathf.Max(0.5f, force.Radius * 0.6f) : force.Radius;
            var some = false;

            for (var i = all.Count - 1; i >= 0; i--)
            {
                if (i >= all.Count)
                {
                    continue;
                }

                var one = all[i];
                var along = one.B - one.A;
                var from = at;

                if (force.Flies > 0)
                {
                    // A blade comes by: by the place of its edge nearest to the twig.
                    var middle = LivingField.To((one.A + one.B) * 0.5f);

                    if (!force.Passes(middle))
                    {
                        continue;
                    }

                    from = LivingField.From(force.Edged(middle));
                }

                var share = Mathf.Clamp01(Vector3.Dot(from - one.A, along) / Mathf.Max(1e-4f, along.sqrMagnitude));
                var gap = Mathf.Max(0, (one.A + along * share - from).magnitude - Mathf.Lerp(one.ThickA, one.ThickB, share));

                if (gap > reach)
                {
                    continue;
                }

                some = true;
                var feels = hard || gap < 0.3f ? 1 : force.Fades(gap);
                var light = 1 / (1 + one.Long * 0.7f);
                var off = (one.A + one.B) * 0.5f - at;

                switch (force.Kind)
                {
                    case ImpactKind.Fire:
                        Lit(one, force.Power * feels);
                        break;
                    case ImpactKind.Water:
                        one.Alight = one.Glow = 0;
                        one.State.y = Mathf.Min(1, one.State.y + 0.6f);
                        one.State.z *= 0.3f;
                        Kick(one, (way + Vector3.up * 0.15f) * Mathf.Min(6, force.Power * 0.55f * feels * light), Random.insideUnitSphere);
                        break;
                    case ImpactKind.Cold:
                        one.Alight = 0;
                        one.Glow = 0;
                        one.State.z = Mathf.Min(1, one.State.z + force.Power * 0.12f * feels);
                        break;
                    case ImpactKind.Wind:
                        one.Alight += one.Alight > 0 ? 3 : 0;
                        Kick(one, (way + Vector3.up * Random.Range(0.1f, 0.4f)) * Mathf.Min(11, force.Power * 0.6f * feels * light * (one.Leafy ? 1.4f : 1)), Random.insideUnitSphere * 4);
                        break;
                    default:
                        if (force.Kind == ImpactKind.Lightning)
                        {
                            Lit(one, force.Power * 2);
                        }

                        if (hard || gap < reach * 0.55f)
                        {
                            Break(one, from, way, force, field);
                        }
                        else
                        {
                            Kick(one, (off.normalized + Vector3.up * 0.6f) * Mathf.Min(13, force.Power * 0.55f * feels * light), Random.insideUnitSphere * 6);
                        }

                        break;
                }
            }

            return some;
        }

        void Kick(Piece one, Vector3 speed, Vector3 spin)
        {
            var half = (one.B - one.A) * 0.5f;
            one.Lies = false;
            one.Still = 0;
            one.Struck = 0;
            one.Rests = Mathf.Max(one.Rests, 30);
            one.OldA = one.A - (speed - Vector3.Cross(spin, half)) * last;
            one.OldB = one.B - (speed + Vector3.Cross(spin, half)) * last;
        }

        static void Lit(Piece one, float power)
        {
            if (one.State.y > 0.3f || one.State.z > 0.3f)
            {
                one.State.y = Mathf.Max(0, one.State.y - power * 0.12f);
                one.State.z = Mathf.Max(0, one.State.z - power * 0.2f);

                return;
            }

            if (one.Alight <= 0 && one.State.x < 0.9f && power > 0.5f)
            {
                one.Alight = Mathf.Clamp(5 + one.Long * 14, 5, 45) * Random.Range(0.8f, 1.2f);
            }
        }

        /// <summary>Broken into lengths, those into splinters, those into chips and dust.</summary>
        void Break(Piece one, Vector3 at, Vector3 way, in Impact by, LivingField field)
        {
            var middle = (one.A + one.B) * 0.5f;
            var dir = (one.B - one.A).normalized;
            field.Fx.Chips(middle, way, 4 + (int)Mathf.Min(14, one.Long * 7), one.Wood);

            if (one.Leafy && one.State.w < 0.8f)
            {
                field.Fx.Leaves(middle, 0.35f, one.Wood, one.Kind, one.Scale);
            }

            var n = one.Long < 0.3f ? 0 : one.Own != null ? Mathf.Clamp(Mathf.RoundToInt(one.Long / 0.7f), 2, 6) : 2;
            var thrown = by.Kind == ImpactKind.Blast || by.Kind == ImpactKind.Lightning ? 5.5f : 2.6f;
            all.Remove(one);

            for (var k = 0; k < n; k++)
            {
                var each = one.Long / n * Random.Range(0.75f, 1.1f);
                var name = each > 0.42f ? $"{one.Breed}_Snag_{Random.Range(1, 6)}" : $"{one.Breed}_Splinter_{Random.Range(1, 5)}";
                var place = Vector3.Lerp(one.A, one.B, (k + 0.5f) / n);
                var speed = ((place - at).normalized * 0.7f + way * 0.3f + Vector3.up * 0.55f + Random.insideUnitSphere * 0.4f) * thrown * Random.Range(0.5f, 1);

                if (!(Remains.Get(name) is Remains.Shape shape))
                {
                    continue;
                }

                var piece = Throw(name, place, Quaternion.FromToRotation(Vector3.right, dir) * Quaternion.Euler(Random.Range(0, 360), 0, 0), Mathf.Clamp(each / Mathf.Max(0.05f, shape.Width), 0.25f, 2.2f), speed, Random.Range(2, 9), each > 0.42f ? 0.05f : 0.02f);

                if (piece != null)
                {
                    (piece.State, piece.Glow, piece.Wood, piece.Kind, piece.Alight) = (one.State, one.Glow, one.Wood, one.Kind, one.Alight * 0.4f);
                    piece.Rests = Random.Range(60, 130);
                    piece.Drag = 0.35f;
                }
            }

            if (n == 0)
            {
                field.Fx.Dust(middle, 0.22f);
            }

            if (one.Own != null)
            {
                Object.Destroy(one.Own);
            }
        }

        void Burns(Piece one, float dt)
        {
            one.Alight -= dt * (1 + LivingField.RainNow * 7);
            one.Glow = 1;
            one.State.x = Mathf.Min(1, one.State.x + dt / Mathf.Clamp(4 + one.Long * 8, 4, 26));
            one.State.w = Mathf.Min(1, one.State.w + dt / 3);
            one.Rests = Mathf.Max(one.Rests, 8);

            if (one.Alight <= 0 && one.State.x > 0.9f && one.Long < 1.6f)
            {
                // Nothing is left of a stick but what the wind takes.
                one.Rests = Mathf.Min(one.Rests, 2);
            }

            var field = LivingField.Instance;

            if (field != null && Random.value < dt * Mathf.Clamp(3 + one.Long * 5, 3, 16))
            {
                var at = Vector3.Lerp(one.A, one.B, Random.value);

                if ((at - Game.Focus).sqrMagnitude < 70 * 70)
                {
                    field.Fx.Flame(at, Mathf.Clamp(0.16f + one.Long * 0.16f, 0.16f, 0.7f) * Random.Range(0.7f, 1.2f), LivingField.Wind.x * Vector3.right + LivingField.Wind.y * Vector3.forward);
                }
            }
        }

        // ------------------------------------------------------------------ Their way

        public void Update(float dt)
        {
            if (all.Count == 0)
            {
                return;
            }

            turn++;
            var steps = Mathf.Clamp(Mathf.CeilToInt(dt * 60 - 0.2f), 1, 4);
            var step = Mathf.Min(dt, 0.066f) / steps;
            // The steps of this frame are not as long as the last one's were: what it went then is told in these.
            var holds = Mathf.Clamp(step / Mathf.Max(0.002f, last), 0.5f, 2);
            last = step;

            for (var i = all.Count - 1; i >= 0; i--)
            {
                var one = all[i];
                one.Glow = Mathf.Max(0, one.Glow - dt * (0.05f + LivingField.RainNow * 0.4f));

                if (one.Alight > 0)
                {
                    Burns(one, dt);
                }

                if (one.Lies)
                {
                    one.Rests -= dt;

                    if (one.Rests < 0)
                    {
                        var down = Vector3.down * (dt * (0.05f + Mathf.Max(one.ThickA, one.ThickB) * 0.4f));
                        one.A += down;
                        one.B += down;

                        if (one.Rests < -5)
                        {
                            Drop(i);
                        }
                    }
                    else if ((i + turn) % 50 == 25)
                    {
                        // It chars where the ground burns under it.
                        var middle = (one.A + one.B) * 0.5f;

                        if (one.State.x < 0.95f && LivingField.Instance != null && LivingField.Instance.Rules.Fire.Lit(middle.x, middle.z))
                        {
                            Lit(one, 3);
                            one.Glow = 1;

                            if (one.Burnt.z > one.Burnt.y)
                            {
                                // From where it has burnt the fire goes on along it.
                                var goes = 0.35f / Mathf.Max(0.05f, one.Scale);
                                one.Burnt.y -= goes;
                                one.Burnt.z += goes;
                                one.Burnt.w = 1;
                            }
                            else
                            {
                                one.State.x = Mathf.Min(1, one.State.x + 0.30f);
                                one.State.w = Mathf.Min(1, one.State.w + 0.20f);
                            }
                        }
                    }
                    else if ((i + turn) % 50 == 0 && !(one.Level > Middle(one).y - 0.5f) && (one.A.y - one.ThickA > Ground.SampleHeight(one.A) + 0.08f || one.B.y - one.ThickB > Ground.SampleHeight(one.B) + 0.08f))
                    {
                        // The ground was dug away from under it.
                        one.Lies = false;
                        one.Still = 0;
                        one.OldA = one.A;
                        one.OldB = one.B;
                    }

                    continue;
                }

                if ((i + turn) % 20 == 0 && LivingField.Instance != null)
                {
                    var middle = Middle(one);
                    one.Level = LivingField.Instance.Rules.Water(middle.x, middle.z) ?? float.NaN;
                }

                for (var s = 0; s < steps; s++)
                {
                    Step(one, step, s == 0 ? holds : 1);
                }
            }

            if (!Unseen)
            {
                Draw();
            }
        }

        static Vector3 Middle(Piece one) => (one.A + one.B) * 0.5f;

        float last = 1 / 60f;

        /// <summary>Wood floats: the water bears each end, holds it back, and carries it along.</summary>
        static int Float(ref Vector3 at, ref Vector3 was, float thick, float level, Vector3 stream, float dt)
        {
            var deep = Mathf.Clamp01((level - at.y + thick) / (thick * 2 + 0.06f));

            if (deep <= 0)
            {
                return 0;
            }

            var moved = at - was;
            moved.y += Weight * 1.8f * deep * dt * dt;
            moved.y *= Mathf.Max(0, 1 - 5 * deep * dt);
            var drags = Mathf.Min(1, 2.2f * deep * dt);
            moved.x = Mathf.Lerp(moved.x, stream.x * dt, drags);
            moved.z = Mathf.Lerp(moved.z, stream.z * dt, drags);
            was = at - moved;

            return 1;
        }

        void Step(Piece one, float dt, float holds)
        {
            var keeps = Mathf.Max(0, 1 - one.Drag * dt) * holds;
            var fall = Vector3.down * (Weight * dt * dt);
            Vector3 a = one.A, b = one.B;
            var went = Mathf.Max((a - one.OldA).magnitude, (b - one.OldB).magnitude) * holds;
            var dir = (b - a).normalized;
            one.A += (one.A - one.OldA) * keeps + fall;
            one.B += (one.B - one.OldB) * keeps + fall;
            one.OldA = a;
            one.OldB = b;

            // The rod keeps its length.
            var along = one.B - one.A;
            var off = along * ((along.magnitude - one.Long) / Mathf.Max(1e-4f, along.magnitude) * 0.5f);
            one.A += off;
            one.B -= off;
            var fast = Mathf.Max(((one.A - one.OldA) / dt).magnitude, ((one.B - one.OldB) / dt).magnitude);
            var hit = Lay(ref one.A, ref one.OldA, one.ThickA, dt) + Lay(ref one.B, ref one.OldB, one.ThickB, dt);

            if (!float.IsNaN(one.Level) && Mathf.Min(one.A.y, one.B.y) < one.Level + 0.1f && LivingField.Instance != null)
            {
                var (east, north, _) = LivingField.Instance.Current((one.A.x + one.B.x) * 0.5f, (one.A.z + one.B.z) * 0.5f);
                var stream = new Vector3(east, 0, north);
                var floats = Float(ref one.A, ref one.OldA, Mathf.Min(one.ThickA, 0.15f), one.Level, stream, dt) + Float(ref one.B, ref one.OldB, Mathf.Min(one.ThickB, 0.15f), one.Level, stream, dt);

                if (floats > 0)
                {
                    if (!one.Afloat && fast > 1)
                    {
                        LivingField.Instance.Fx.Ring(new Vector3(one.A.x + one.B.x, one.Level * 2, one.A.z + one.B.z) * 0.5f, Mathf.Clamp(one.Long * 0.5f, 0.15f, 1));
                    }

                    one.Afloat = true;
                    one.Alight = 0;
                    one.State.y = 1;
                    hit += floats;
                }
            }

            // Its middle too: it does not lie through a hump.
            var middle = (one.A + one.B) * 0.5f;
            var under = Ground.SampleHeight(middle) + Mathf.Min(one.ThickA, one.ThickB) * 0.7f - middle.y;

            if (one.Long > 0.7f && under > 0)
            {
                one.A.y += under;
                one.B.y += under;
                hit++;
            }

            // The ground holds it and never throws it: no end leaves faster than it came and its fall has added.
            var most = Mathf.Max(went, 1.5f * dt) + 1.5f * Weight * dt * dt;
            one.OldA = one.A - Vector3.ClampMagnitude(one.A - one.OldA, most);
            one.OldB = one.B - Vector3.ClampMagnitude(one.B - one.OldB, most);

            if (hit > 0)
            {
                one.OldA.y = Mathf.Max(one.OldA.y, one.A.y - 1.2f * dt);
                one.OldB.y = Mathf.Max(one.OldB.y, one.B.y - 1.2f * dt);
            }

            var now = (one.B - one.A).normalized;
            one.Up = Quaternion.FromToRotation(dir, now) * one.Up;

            if (Mathf.Abs(one.Rolls) > 0.05f)
            {
                one.Up = Quaternion.AngleAxis(one.Rolls * dt * Mathf.Rad2Deg, now) * one.Up;
                one.Rolls *= hit > 0 ? Mathf.Max(0, 1 - 9 * dt) : 1;
            }

            if (hit > 0 && one.Struck < 0.01f && fast > 2)
            {
                one.Struck = fast;
                Falls?.Invoke(middle, one.Long, fast);
            }

            var moves = Mathf.Max((one.A - a).sqrMagnitude, (one.B - b).sqrMagnitude) / (dt * dt);
            one.Still = hit > 0 && moves < 0.02f ? one.Still + 1 : 0;

            if (one.Still > 14)
            {
                one.Lies = true;
            }
            else if (middle.y < -500)
            {
                one.Lies = true;
                one.Rests = -4;
            }
        }

        /// <summary>One end against the ground; 1 when it touched.</summary>
        static int Lay(ref Vector3 at, ref Vector3 was, float thick, float dt)
        {
            var ground = Ground.SampleHeight(at) + thick;

            if (at.y >= ground)
            {
                return 0;
            }

            const float d = 0.2f;
            var normal = new Vector3(ground - thick - Ground.SampleHeight(at + new Vector3(d, 0, 0)), d, ground - thick - Ground.SampleHeight(at + new Vector3(0, 0, d))).normalized;
            var moved = at - was;
            at.y = ground;
            var into = Mathf.Min(0, Vector3.Dot(moved, normal));
            var level = moved - normal * Vector3.Dot(moved, normal);
            var slides = level.magnitude;
            // Twigs hold fast to the ground: on a slope of less than some forty degrees it stays where it is.
            var hold = (-into + Weight * dt * dt * normal.y) * 0.9f;
            level = slides > 1e-6f ? level * Mathf.Max(0, 1 - hold / slides) : Vector3.zero;
            was = at - level + normal * (into * 0.18f);

            return 1;
        }

        // ------------------------------------------------------------------ Drawn

        static Matrix4x4 Place(Piece one)
        {
            var along = (one.B - one.A).normalized;
            var up = Vector3.ProjectOnPlane(one.Up, along);
            up = up.sqrMagnitude > 1e-5f ? up.normalized : Vector3.Cross(along, Vector3.right).normalized;
            one.Up = up;
            var turn = Quaternion.LookRotation(Vector3.Cross(along, up), up) * one.Into;

            return Matrix4x4.TRS((one.A + one.B) * 0.5f - turn * (one.Middle * one.Scale), turn, Vector3.one * one.Scale);
        }

        void Draw()
        {
            var eye = Game.Rig != null ? Game.Rig.transform.position : Game.Focus;
            var shadows = Quality.Level >= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;

            foreach (var pair in batches.Values)
            {
                pair.batch.At.Clear();
            }

            foreach (var one in all)
            {
                var far = ((one.A + one.B) * 0.5f - eye).magnitude / Mathf.Max(0.5f, Mathf.Sqrt(one.Long));

                if (far > 90)
                {
                    continue;
                }

                if (one.Own != null)
                {
                    block.SetVector(StateId, one.State);
                    block.SetVector(FireId, new Vector4(one.Glow, one.Burnt.y, one.Burnt.z, one.Burnt.w));
                    var at = Place(one);

                    for (var p = 0; p < one.Own.subMeshCount && p < one.Wears.Length; p++)
                    {
                        Graphics.DrawMesh(one.Own, at, one.Wears[p], 0, null, p, block, far < 40 ? shadows : ShadowCastingMode.Off, true);
                    }

                    continue;
                }

                var lod = far < 11 ? 0 : 1;
                // Alike ones go together: burnt or not, glowing or not, frozen or not; and those whose shadow one would see (a splinter's only at one's feet).
                var look = (one.State.x > 0.5f ? 1 : 0) + (one.Glow > 0.66f ? 6 : one.Glow > 0.33f ? 4 : one.Glow > 0.08f ? 2 : 0) + (one.State.z > 0.4f ? 8 : 0) + (one.State.w > 0.6f ? 16 : 0) + (far < (one.Long > 0.9f ? 26 : 7) ? 32 : 0);
                var key = (one.Shape.Lods[lod], look);

                if (!batches.TryGetValue(key, out var into))
                {
                    batches[key] = into = (new Batch(), one.Shape.Materials[lod]);
                }

                into.batch.At.Add(Place(one));
            }

            foreach (var pair in batches)
            {
                var list = pair.Value.batch.At;
                var look = pair.Key.Item2;

                if (list.Count == 0)
                {
                    continue;
                }

                block.SetVector(StateId, new Vector4(look & 1, 0, (look & 8) > 0 ? 0.9f : 0, (look & 16) > 0 ? 0.85f : 0));
                block.SetVector(FireId, new Vector4((look & 6) / 6f, 0, 0, 0));
                var throws = (look & 32) > 0 ? shadows : ShadowCastingMode.Off;

                for (var from = 0; from < list.Count; from += places.Length)
                {
                    var n = Mathf.Min(places.Length, list.Count - from);
                    list.CopyTo(from, places, 0, n);

                    for (var p = 0; p < pair.Value.wears.Length; p++)
                    {
                        if (pair.Value.wears[p].enableInstancing)
                        {
                            Graphics.DrawMeshInstanced(pair.Key.Item1, p, pair.Value.wears[p], places, n, block, throws, true);
                            continue;
                        }

                        for (var i = 0; i < n; i++)
                        {
                            Graphics.DrawMesh(pair.Key.Item1, places[i], pair.Value.wears[p], 0, null, p, block, throws, true);
                        }
                    }
                }
            }
        }
    }
}
