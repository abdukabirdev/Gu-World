using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The bushes that were hurt (<see cref="Shrubs"/>, Core/Living/Bushes.cs): bowed by a gale and straightening again, stripped,
    /// broken, cut clean through their own mesh, split in two, burnt, thrown out with their roots, leaning over a pit. The woods
    /// leave such a bush out (<see cref="Forest.Hidden"/>) and it is drawn here, near the walker only.
    /// </summary>
    public sealed class Thickets
    {
        /// <summary>Where bushes are no longer drawn, as in the woods.</summary>
        const float End = 85;

        sealed class Hurt
        {
            public Forest.Shrub Stand;
            public BushWounds Wounds;
            /// <summary>What it is drawn with: its own whole mesh (null), a model of the remains, or the pieces it was cut into.</summary>
            public Remains.Shape Shape;
            public Mesh Below, Above;
            public Material[] Faces;
            public Task<(CutMesh below, CutMesh above)> Work;
            public float CutAt = -1;
            /// <summary>The top is to fly off when the cutting is done; the way it goes.</summary>
            public bool Topples;
            public Vector3 Way;
            /// <summary>How it bows now (radians), how fast, which way, to how much it is held and for how long.</summary>
            public float Bow, Goes, Held, HeldFor;
            public Vector3 BowWay = Vector3.right;
            /// <summary>Seconds since it was thrown out (negative: it lies, or stands), how long it flies, how often it turns over.</summary>
            public float Since = -1, Takes, Turns;
            public Vector3 From;
            /// <summary>What is seen of its lean over the pit, of how deep it sank, of how far its halves came apart.</summary>
            public float Leans, Sunk, Parted;
            public float Hot;
            public BushForm Shown;
            public int Hides;
        }

        readonly LivingField field;
        readonly Felling felling;
        readonly Dictionary<long, Hurt> hurt = new Dictionary<long, Hurt>();
        readonly List<long> gone = new List<long>();
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int StateId = Shader.PropertyToID("_State"), FireId = Shader.PropertyToID("_Fire");
        static readonly string[] endings = { "_Broken", "_Stump", "_Burnt", "_Uprooted", "_Sprig_1", "_Sprig_2", "_Sprig_3" };
        float look, reads;

        public Thickets(LivingField field, Felling felling)
        {
            this.field = field;
            this.felling = felling;
        }

        // ------------------------------------------------------------------ What happened

        public void Show(in Happening h)
        {
            if (!field.Rules.Bushes.TryGetValue(h.Key, out var wounds) || !Of(wounds, out var one))
            {
                return;
            }

            var at = LivingField.From(h.At);
            var way = LivingField.From(h.Dir);
            var fx = field.Fx;

            switch (h.Kind)
            {
                case Happening.What.BushStruck:
                    var answer = h.Bush;
                    fx.Foliage(at, one.Stand.Width * 0.42f, answer.Leaves, wounds.Kind, way * (h.By.Kind == ImpactKind.Blast ? 5 : h.By.Kind == ImpactKind.Wind ? 6 : 2));

                    if (answer.Bows > 0.02f)
                    {
                        Bend(one, LivingField.From(wounds.Way), answer.Bows, h.By.Kind == ImpactKind.Water ? 0.9f : h.By.Kind == ImpactKind.Wind ? 0.5f : 0);
                    }

                    if (answer.Cut)
                    {
                        Cut(one, true, way);
                        Sound.AudioDirector.Play("hit_wood", at, 0.5f, 0.2f);
                    }

                    if (answer.Sprigs > 0)
                    {
                        Scatter(one, at, way, answer, h.By.Kind);
                        Crunch(at, answer.Sprigs);
                    }

                    if (answer.Now == BushForm.Uprooted && answer.Was != BushForm.Uprooted)
                    {
                        Fly(one, answer.Thrown);
                    }

                    if (h.By.Kind == ImpactKind.Lightning)
                    {
                        one.Hot = 1;
                    }

                    break;

                case Happening.What.BushLit:
                    Sound.AudioDirector.Play("crack", at, 0.35f, 0.3f);
                    break;

                case Happening.What.BushBurnt:
                    one.Hot = 1;
                    fx.Dust(at + Vector3.up * 0.3f, 0.7f, new Color(0.30f, 0.29f, 0.28f));
                    break;

                case Happening.What.BushSlid:
                    Crunch(at, 2);

                    if (wounds.Form == BushForm.Uprooted && one.Since < 0)
                    {
                        Fly(one, 1);
                    }

                    break;
            }

            Hide(one);
        }

        /// <summary>A bush's own record here, or a new one.</summary>
        bool Of(BushWounds wounds, out Hurt one)
        {
            if (hurt.TryGetValue(wounds.Key, out one))
            {
                one.Wounds = wounds;

                return true;
            }

            if (!Forest.FindShrub(wounds.Key, out var stand))
            {
                return false;
            }

            hurt[wounds.Key] = one = new Hurt { Stand = stand, Wounds = wounds, Shown = BushForm.Whole, Leans = 0, Sunk = 0 };

            return true;
        }

        void Hide(Hurt one)
        {
            if (Forest.Hidden.Add(one.Stand.Key))
            {
                Forest.Again();
            }
        }

        static void Bend(Hurt one, Vector3 way, float much, float held)
        {
            way = Vector3.ProjectOnPlane(way, Vector3.up);
            one.BowWay = way.sqrMagnitude > 0.01f ? way.normalized : one.BowWay;
            one.Held = held > 0 ? much : 0;
            one.HeldFor = held;
            // So fast that it comes to that bow before it swings back.
            one.Goes = held > 0 ? one.Goes : Mathf.Max(one.Goes, much * Springs * 1.35f);
        }

        /// <summary>Radians a second of its own swing, and how soon that dies down.</summary>
        const float Springs = 7.5f, Dies = 2.1f;

        static void Crunch(Vector3 at, int twigs)
        {
            Sound.AudioDirector.Play("crack", at, Mathf.Clamp01(0.3f + twigs * 0.06f), 0.35f);
        }

        /// <summary>Its twigs fly: most of them the way the blow went.</summary>
        void Scatter(Hurt one, Vector3 at, Vector3 way, in BushAnswer answer, ImpactKind by)
        {
            var much = Quality.Level >= 1 ? 1 : 0.6f;
            var level = Vector3.ProjectOnPlane(way, Vector3.up);
            var fast = by == ImpactKind.Blast ? 6.5f : by == ImpactKind.Blow ? 3.6f : 2.4f;

            for (var i = 0; i < Mathf.CeilToInt(answer.Sprigs * much); i++)
            {
                var from = Random.insideUnitSphere;
                from = new Vector3(from.x * one.Stand.Width * 0.32f, Mathf.Abs(from.y) * one.Stand.Height * 0.6f, from.z * one.Stand.Width * 0.32f);
                var out_ = (from + Vector3.up * 0.2f).normalized;
                var speed = out_ * Random.Range(0.6f, 1.6f) * fast * 0.5f + level * Random.Range(0.4f, 1.1f) * fast + Vector3.up * Random.Range(1.2f, 3.4f);
                var piece = field.Fx.Loose.Throw($"{one.Stand.Kind}_Sprig_{Random.Range(1, 4)}", one.Stand.At + Vector3.up * 0.15f + from, Random.rotationUniform, one.Stand.Scale * Random.Range(0.75f, 1.1f), speed, Random.Range(3f, 9f), 0.05f * one.Stand.Scale);

                if (piece != null)
                {
                    piece.Drag = 1.1f;
                    piece.Rests = Random.Range(70f, 140f);
                    // What lightning tore off is charred already.
                    var burnt = by == ImpactKind.Lightning || by == ImpactKind.Fire ? Random.Range(0.4f, 1) : 0;
                    piece.State = new Vector4(Mathf.Max(burnt, one.Wounds.State.Burnt), one.Wounds.State.Wet, one.Wounds.State.Frozen, Mathf.Max(burnt * 0.6f, 1 - one.Wounds.Leaves));
                    piece.Glow = one.Wounds.Alight > 0 || by == ImpactKind.Lightning ? 1 : 0;
                }
            }
        }

        void Fly(Hurt one, float speed)
        {
            one.Since = 0;
            one.From = one.Stand.At + Vector3.up * one.Stand.Height * 0.25f;
            one.Takes = Mathf.Clamp(2 * speed * 0.64f / 9.81f, 0.4f, 1.5f);
            one.Turns = speed < 2 ? 0.2f : Random.Range(0.7f, 1.3f) * (speed > 6 ? 1.5f : 1);
            field.Fx.Dust(one.Stand.At + Vector3.up * 0.3f, 0.6f);
            Sound.AudioDirector.Play("dig_soil", one.Stand.At, 0.8f, 0.2f);
        }

        // ------------------------------------------------------------------ Cut clean

        /// <summary>Its mesh along the blade's plane, on a worker: twigs cut across show their wood.</summary>
        void Cut(Hurt one, bool topples, Vector3 way)
        {
            var variant = one.Stand.Whole;
            var eye = Game.Rig != null ? Game.Rig.transform.position : one.Stand.At;
            var lod = (eye - one.Stand.At).sqrMagnitude < 30 * 30 ? 0 : 1;
            var whole = variant.Lods[lod];

            if (whole == null)
            {
                return;
            }

            var mesh = Felling.Read(whole);
            var wears = variant.Materials[lod];
            var cards = new bool[wears.Length];

            for (var i = 0; i < cards.Length; i++)
            {
                cards[i] = Felling.Leaves(wears[i]);
            }

            one.Faces = new Material[wears.Length + 1];
            wears.CopyTo(one.Faces, 0);
            one.Faces[wears.Length] = felling.FaceOf(Matter.Hardwood, false);
            var normal = LivingField.To(Quaternion.Inverse(one.Stand.Turn) * LivingField.From(one.Wounds.Plane));
            normal = normal.Y < 0 ? normal * -1 : normal;
            var at = one.Wounds.Split ? new V3(0, 0, 0) : new V3(0, one.Wounds.Cut / Mathf.Max(0.05f, one.Stand.Scale), 0);
            one.Topples = topples && !one.Wounds.Split;
            one.Way = way;
            one.CutAt = one.Wounds.Cut;
            one.Work = Task.Run(() =>
            {
                var (below, above, _) = MeshCut.Cut(mesh, at, normal, cards, true);

                return (below, above);
            });
        }

        void Made(Hurt one)
        {
            var work = one.Work;
            one.Work = null;

            if (work.Exception != null)
            {
                Debug.LogError($"GU World: cutting {one.Stand.Kind} failed: {work.Exception.InnerException?.Message}");

                return;
            }

            Free(one);
            one.Below = Felling.Make(work.Result.below, "Cut bush");
            one.Above = Felling.Make(work.Result.above, "Cut bush, the other part");
            one.Parted = 0;

            if (one.Wounds.Split)
            {
                return;
            }

            // What was above goes off as a piece of its own.
            var top = one.Above;
            one.Above = null;

            if (!one.Topples || top.vertexCount < 3)
            {
                Object.Destroy(top);

                return;
            }

            var stood = Stands(one);
            Vector3 from = one.Stand.At + Vector3.up * one.Wounds.Cut, to = one.Stand.At + Vector3.up * one.Stand.Height;
            var way = Vector3.ProjectOnPlane(one.Way, Vector3.up).normalized;
            var axis = Vector3.Cross(Vector3.up, way);
            var piece = field.Fx.Loose.Loose(top, one.Faces, stood, from, to, one.Stand.Scale, way * Random.Range(1.4f, 2.2f) + Vector3.up * Random.Range(1.2f, 2), axis * Random.Range(1.5f, 2.8f), one.Stand.Width * 0.10f, one.Stand.Width * 0.24f);
            piece.Drag = 0.6f;
            piece.Rests = Random.Range(120f, 200f);
            piece.State = StateOf(one);
        }

        static void Free(Hurt one)
        {
            if (one.Below != null)
            {
                Object.Destroy(one.Below);
            }

            if (one.Above != null)
            {
                Object.Destroy(one.Above);
            }

            one.Below = one.Above = null;
        }

        // ------------------------------------------------------------------ Every frame

        static Vector4 StateOf(Hurt one) => new Vector4(one.Wounds.State.Burnt, one.Wounds.State.Wet, one.Wounds.State.Frozen, 1 - one.Wounds.Leaves);

        public void Update(Vector3 hero, float dt)
        {
            look -= Time.unscaledDeltaTime;

            if (look <= 0)
            {
                look = 0.8f;
                Come(hero);
            }

            if (hurt.Count == 0)
            {
                return;
            }

            gone.Clear();

            foreach (var pair in hurt)
            {
                var one = pair.Value;

                if (one.Work != null)
                {
                    if (one.Work.IsCompleted)
                    {
                        Made(one);
                    }
                }

                Live(one, dt);

                if (!field.Rules.Bushes.TryGetValue(pair.Key, out var wounds))
                {
                    gone.Add(pair.Key);
                }
                else
                {
                    one.Wounds = wounds;
                    Draw(one);
                }
            }

            foreach (var key in gone)
            {
                Free(hurt[key]);
                hurt.Remove(key);
                Forest.Whole(key);
            }
        }

        /// <summary>Those hurt before come into sight with the walker, those left far behind are put away; the models of the remains of whatever grows near are read in good time.</summary>
        void Come(Vector3 hero)
        {
            foreach (var wounds in field.Rules.Bushes.Values)
            {
                if (hurt.ContainsKey(wounds.Key))
                {
                    continue;
                }

                var (x, z) = LivingWorld.PlaceOf(wounds.Key);

                if ((x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) < (End + 10) * (End + 10) && Of(wounds, out var one))
                {
                    one.Shown = wounds.Form;
                    one.Leans = wounds.Leans;
                    one.Sunk = wounds.Sunk;
                    one.Parted = 1;

                    if (wounds.Cut > 0 && (wounds.Form == BushForm.Broken || wounds.Form == BushForm.Stump))
                    {
                        Cut(one, false, Vector3.zero);
                    }

                    Hide(one);
                }
            }

            gone.Clear();

            foreach (var pair in hurt)
            {
                if ((pair.Value.Stand.At - hero).sqrMagnitude > (End + 40) * (End + 40) && pair.Value.Work == null)
                {
                    gone.Add(pair.Key);
                }
            }

            foreach (var key in gone)
            {
                Free(hurt[key]);
                hurt.Remove(key);
            }

            reads -= 0.8f;

            if (reads > 0)
            {
                return;
            }

            reads = 3;
            near.Clear();
            Forest.Shrubs(hero, 40, near);

            foreach (var bush in near)
            {
                if (Shrubs.Woody(bush.Kind) && asked.Add(bush.Kind))
                {
                    foreach (var ending in endings)
                    {
                        Remains.Has(bush.Kind + ending);
                    }
                }
            }
        }

        readonly List<Forest.Shrub> near = new List<Forest.Shrub>();
        readonly HashSet<string> asked = new HashSet<string>();

        void Live(Hurt one, float dt)
        {
            // It swings about where it is held, or about straight.
            one.HeldFor -= dt;
            var to = one.HeldFor > 0 ? one.Held * (0.9f + 0.1f * Mathf.Sin(Time.time * 17 + one.Stand.At.x)) : 0;

            for (var left = Mathf.Min(dt, 0.1f); left > 0; left -= 0.016f)
            {
                var step = Mathf.Min(left, 0.016f);
                one.Goes += ((to - one.Bow) * Springs * Springs - one.Goes * Dies * (one.HeldFor > 0 ? 3 : 1)) * step;
                one.Bow = Mathf.Clamp(one.Bow + one.Goes * step, -1.3f, 1.3f);
            }

            var wounds = one.Wounds;
            one.Leans = Mathf.MoveTowards(one.Leans, wounds.Leans, dt * 1.1f);
            one.Sunk = Mathf.MoveTowards(one.Sunk, wounds.Sunk, dt * 0.9f);
            one.Parted = Mathf.MoveTowards(one.Parted, 1, dt * 1.8f);
            one.Hot = Mathf.MoveTowards(one.Hot, wounds.Alight > 0 ? 1 : 0, dt * (wounds.Alight > 0 ? 0.7f : 0.045f + LivingField.RainNow * 0.5f));

            if (one.Since < 0 || one.Since > one.Takes + 1)
            {
                return;
            }

            var before = one.Since;
            one.Since += dt;

            if (one.Since < one.Takes && Random.value < dt * 22)
            {
                // Earth falls out of its roots as it goes.
                field.Fx.Lumps.Throw(Matter.Soil, Flight(one, one.Since, out _), new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f)), Random.Range(0.03f, 0.10f), 0, 0);
            }

            if (before < one.Takes && one.Since >= one.Takes)
            {
                var lies = LivingField.From(wounds.Lies);
                field.Fx.Dust(lies + Vector3.up * 0.2f, 0.7f);
                field.Fx.Foliage(lies + Vector3.up * 0.4f, one.Stand.Width * 0.4f, (int)(14 * wounds.Leaves), wounds.Kind, Vector3.up);
                Sound.AudioDirector.Play("dig_soil", lies, 0.7f, 0.25f);

                for (var i = 0; i < 7; i++)
                {
                    field.Fx.Lumps.Throw(Matter.Soil, lies + Random.insideUnitSphere * 0.3f + Vector3.up * 0.4f, Random.insideUnitSphere * 1.6f + Vector3.up, Random.Range(0.04f, 0.14f), 0, 0);
                }
            }
        }

        /// <summary>Where a bush thrown out is at a moment of its flight, and how far it still has to turn over (0: it lies).</summary>
        static Vector3 Flight(Hurt one, float since, out float turned)
        {
            var t = Mathf.Clamp01(since / one.Takes);
            var high = 9.81f * one.Takes * one.Takes / 8;
            var lies = LivingField.From(one.Wounds.Lies);
            lies.y = Ground.SampleHeight(lies);
            // It comes down with its weight, rocks a little and is still.
            var after = since - one.Takes;
            turned = t < 1 ? (1 - t) * one.Turns * Mathf.PI * 2 : 0.22f * Mathf.Exp(-5 * after) * Mathf.Sin(13 * after);

            return Vector3.Lerp(one.From, lies, t) + Vector3.up * (4 * high * t * (1 - t));
        }

        /// <summary>A bush where it grew: sunk with its ground, leaning over the pit, bowed by the blow.</summary>
        static Matrix4x4 Stands(Hurt one, bool bows = true)
        {
            var way = LivingField.From(one.Wounds.Way);
            way = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.right;
            var at = one.Stand.At + Vector3.down * one.Sunk;
            var turn = Quaternion.AngleAxis(one.Leans * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, way));
            var place = Matrix4x4.TRS(at, turn, Vector3.one);

            if (bows && Mathf.Abs(one.Bow) > 0.002f)
            {
                // Its stems bend: what is high goes aside and comes lower, its foot stays.
                var bow = Matrix4x4.identity;
                var up = one.BowWay * Mathf.Sin(one.Bow) + Vector3.up * Mathf.Cos(one.Bow);
                bow.SetColumn(1, new Vector4(up.x, up.y, up.z, 0));
                place *= bow;
            }

            return place * Matrix4x4.TRS(Vector3.zero, one.Stand.Turn, Vector3.one * one.Stand.Scale);
        }

        // ------------------------------------------------------------------ Drawn

        void Draw(Hurt one)
        {
            var wounds = one.Wounds;
            var eye = Game.Rig != null ? Game.Rig.transform.position : Game.Focus;
            var far = (one.Stand.At - eye).magnitude;

            if (far > End || wounds.Form == BushForm.Gone)
            {
                return;
            }

            var lod = far < 16 ? 0 : far < 40 ? 1 : 2;
            block.SetVector(StateId, StateOf(one));
            block.SetVector(FireId, new Vector4(one.Hot, 0, 0, 0));

            if (one.Below != null && one.CutAt == wounds.Cut && (wounds.Form == BushForm.Broken || wounds.Form == BushForm.Stump))
            {
                if (one.Above == null)
                {
                    Put(one.Below, one.Faces, Stands(one));

                    return;
                }

                // Split: its halves lean apart.
                var plane = Vector3.ProjectOnPlane(LivingField.From(wounds.Plane), Vector3.up).normalized;
                var apart = 30 * one.Parted * one.Parted * (3 - 2 * one.Parted);
                var axis = Vector3.Cross(Vector3.up, plane);
                var at = one.Stand.At + Vector3.down * one.Sunk;
                var own = Matrix4x4.TRS(Vector3.zero, one.Stand.Turn, Vector3.one * one.Stand.Scale);
                // The mesh above the plane lies on the side its normal looks to, whichever sign the plane had.
                var side = Vector3.Dot(one.Stand.Turn * (Quaternion.Inverse(one.Stand.Turn) * plane), plane) >= 0 && wounds.Plane.Y >= 0 ? 1 : -1;
                Put(one.Above, one.Faces, Matrix4x4.TRS(at, Quaternion.AngleAxis(apart * side, axis), Vector3.one) * own);
                Put(one.Below, one.Faces, Matrix4x4.TRS(at, Quaternion.AngleAxis(-apart * side, axis), Vector3.one) * own);

                return;
            }

            var ending = wounds.Form == BushForm.Broken ? "_Broken" : wounds.Form == BushForm.Stump ? "_Stump" : wounds.Form == BushForm.Burnt ? "_Burnt" : wounds.Form == BushForm.Uprooted ? "_Uprooted" : null;
            one.Shape = ending == null ? null : Remains.Get(one.Stand.Kind + ending);

            if (one.Shape == null)
            {
                // Whole, or what is left of it is still being read or cut.
                Put(one.Stand.Whole.Lods[lod], one.Stand.Whole.Materials[lod], Stands(one));

                return;
            }

            var way = LivingField.From(wounds.Way);
            way = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.right;
            // Its hurt side (roots, if it was torn out) looks to where the blow came from: the model's +Z.
            var turn = Quaternion.LookRotation(-way, Vector3.up);

            if (wounds.Form == BushForm.Uprooted)
            {
                var at = LivingField.From(wounds.Lies);
                var turned = 0f;

                if (one.Since >= 0)
                {
                    at = Flight(one, one.Since, out turned);
                }

                at.y = one.Since >= 0 && one.Since < one.Takes ? at.y : Ground.SampleHeight(at);
                const float d = 0.5f;
                var ground = Ground.SampleHeight(at);
                var normal = new Vector3(ground - Ground.SampleHeight(at + new Vector3(d, 0, 0)), d, ground - Ground.SampleHeight(at + new Vector3(0, 0, d))).normalized;
                var settled = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, normal, Mathf.Clamp01(one.Since < 0 ? 1 : one.Since / one.Takes))) * turn;
                var half = one.Shape.Height * one.Stand.Scale * 0.4f;
                var spin = Quaternion.AngleAxis(-turned * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, way));
                Put(one.Shape.Lods[lod], one.Shape.Materials[lod], Matrix4x4.TRS(at + Vector3.up * half, spin, Vector3.one) * Matrix4x4.TRS(settled * Vector3.down * half, settled, Vector3.one * one.Stand.Scale));

                return;
            }

            var squeezed = wounds.Flat ? new Vector3(1.25f, 0.5f, 1.25f) : Vector3.one;
            var leaning = Stands(one, false) * Matrix4x4.TRS(Vector3.zero, one.Stand.Turn, Vector3.one * one.Stand.Scale).inverse;
            Put(one.Shape.Lods[lod], one.Shape.Materials[lod], leaning * Matrix4x4.TRS(Vector3.zero, turn, squeezed * one.Stand.Scale));
        }

        void Put(Mesh mesh, Material[] wears, Matrix4x4 at)
        {
            var shadows = Quality.Level >= 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;

            for (var p = 0; p < mesh.subMeshCount && p < wears.Length; p++)
            {
                Graphics.DrawMesh(mesh, at, wears[p], 0, null, p, block, shadows, true);
            }
        }
    }
}
