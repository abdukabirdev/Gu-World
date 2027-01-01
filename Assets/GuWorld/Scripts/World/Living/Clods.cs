using System.Collections.Generic;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The lumps a blow throws out of the ground and the pieces that break off rock. They fly, strike the ground, bounce as
    /// their earth does, roll on while the slope is steep enough for it, go to pieces if they are loose, then lie for a minute or so
    /// and sink away. Each shows the earth it was torn from (<see cref="Beds"/>). Reckoned by hand, not by the engine's bodies:
    /// some hundreds of them cost a fraction of a millisecond, and only while they move.
    /// </summary>
    public sealed class Clods
    {
        struct Lump
        {
            public Vector3 At, Speed, Shape;
            /// <summary>Round which way it turns, and how fast (radians a second).</summary>
            public Vector3 Spin;
            public Quaternion Turn;
            public float Size, Rests, Wet, Cold, Seed, Dried;
            public int Earth, Mesh;
            public bool Lies;
            public int Struck;
        }

        const int Batch = 480;
        const float Weight = 9.81f;
        /// <summary>The shapes: two soft lumps, a sod, a rolled stone, two shards, a crumb.</summary>
        const int SoftA = 0, SoftB = 1, Sod = 2, Round = 3, ShardA = 4, ShardB = 5, Crumb = 6;

        readonly List<Lump> all = new List<Lump>();
        readonly List<Lump> born = new List<Lump>();
        readonly int most;
        /// <summary>A shape lumps come in: near and from afar, how tall it is against its length, whether it lies on its flat side.</summary>
        public sealed class Form
        {
            public Mesh Near, Far;
            public float Tall = 0.84f;
            public bool Flat, Small;
            public readonly List<int> Here = new List<int>(), There = new List<int>();
        }

        readonly List<Form> forms = new List<Form>();
        /// <summary>The shapes made by hand, by their earth (Resources/Flora/Clod_*, Chip_*); until they are read the plain ones serve.</summary>
        readonly Dictionary<Matter, List<int>> made = new Dictionary<Matter, List<int>>();
        readonly List<(Matter earth, string name)> awaited = new List<(Matter, string)>();
        readonly Material material;
        readonly Matrix4x4[] places = new Matrix4x4[Batch];
        readonly Vector4[] tells = new Vector4[Batch];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int LumpId = Shader.PropertyToID("_Lump");
        int turn;

        /// <summary>A puff where a loose lump went to pieces: the place, its size, the colour of its dust.</summary>
        public System.Action<Vector3, float, Color> Puff;

        public int Count => all.Count;

        public Clods()
        {
            most = Quality.Level >= 2 ? 900 : Quality.Level == 1 ? 560 : 260;
            var shader = Resources.Load<Shader>("Shaders/Clod");
            material = shader != null ? new Material(shader) { name = "Lumps", enableInstancing = true } : null;

            foreach (var mesh in new[] { Ball("Lump A", 3, 0.24f, true), Ball("Lump B", 11, 0.30f, true), Slab("Sod", 5), Ball("Pebble", 21, 0.05f, true), Shard("Shard A", 31), Shard("Shard B", 47), Ball("Crumb", 8, 0.26f, false, 0) })
            {
                forms.Add(new Form { Near = mesh, Far = mesh, Small = mesh.name == "Crumb" });
            }

            foreach (var (earth, name, count) in new[]
            {
                (Matter.Clay, "Clod_Clay", 4), (Matter.Frost, "Clod_Frost", 3), (Matter.Peat, "Clod_Peat", 3), (Matter.Sand, "Clod_Sand", 3), (Matter.Scree, "Clod_Scree", 4), (Matter.Rubble, "Clod_Scree", 4),
                (Matter.Silt, "Clod_Silt", 3), (Matter.Soil, "Clod_Soil", 4), (Matter.Turf, "Clod_Turf", 4), (Matter.RockDark, "Chip_RockDark", 4), (Matter.RockLight, "Chip_RockLight", 4),
            })
            {
                for (var i = 1; i <= count; i++)
                {
                    awaited.Add((earth, name + "_" + i));
                }
            }
        }

        /// <summary>A shape made by hand has been read: it joins the others.</summary>
        void Await()
        {
            for (var i = awaited.Count - 1; i >= 0; i--)
            {
                var (earth, name) = awaited[i];
                var shape = Remains.Get(name);

                if (shape == null)
                {
                    if (!Remains.Has(name))
                    {
                        awaited.RemoveAt(i);
                    }

                    continue;
                }

                awaited.RemoveAt(i);

                if (!made.TryGetValue(earth, out var list))
                {
                    made[earth] = list = new List<int>();
                }

                var size = shape.Lods[0].bounds.size;
                list.Add(forms.Count);
                forms.Add(new Form { Near = Green(shape.Lods[0]), Far = Green(shape.Lods[1]), Tall = size.y, Flat = size.y < 0.6f });
            }
        }

        // ------------------------------------------------------------------ For what lies about (Crumbs)

        public Material Material => material;
        readonly Dictionary<string, Form> named = new Dictionary<string, Form>();

        /// <summary>A shape by its model's name; null while that is being read (`there`: whether there is such a model at all).</summary>
        public Form Of(string name, out bool there)
        {
            if (named.TryGetValue(name, out var form))
            {
                there = true;

                return form;
            }

            there = Remains.Has(name);
            var shape = Remains.Get(name);

            if (shape == null)
            {
                return null;
            }

            named[name] = form = new Form { Near = Green(shape.Lods[0]), Far = Green(shape.Lods[1]), Tall = shape.Lods[0].bounds.size.y };

            return form;
        }

        /// <summary>A lump of an earth, the same for the same number.</summary>
        public Form Of(Matter earth, bool small, int pick)
        {
            if (!small && made.TryGetValue(earth, out var hand))
            {
                return forms[hand[pick % hand.Count]];
            }

            switch (earth)
            {
                case Matter.Pebble: return forms[Round];
                case Matter.Scree: case Matter.Rubble: case Matter.RockLight: case Matter.RockDark: case Matter.Frost: return forms[pick % 2 == 0 ? ShardA : ShardB];
                default: return forms[small ? Crumb : pick % 2 == 0 ? SoftA : SoftB];
            }
        }

        /// <summary>The lump's shader wants to know one thing of a corner: whether it is grass. It is told by the red.</summary>
        static Mesh Green(Mesh mesh)
        {
            var copy = Object.Instantiate(mesh);
            copy.name = mesh.name;
            var colours = copy.colors32;

            for (var i = 0; i < colours.Length; i++)
            {
                colours[i] = new Color32((byte)(colours[i].g > colours[i].r * 1.05f ? 255 : 0), 0, 0, 255);
            }

            copy.colors32 = colours;

            return copy;
        }

        // ------------------------------------------------------------------ Thrown

        static int ShapeOf(Matter earth, bool small)
        {
            switch (earth)
            {
                case Matter.Turf: return small ? Crumb : Sod;
                case Matter.Litter: return Sod;
                case Matter.Pebble: return Round;
                case Matter.Scree: case Matter.Rubble: case Matter.RockLight: case Matter.RockDark: case Matter.Frost: return Random.value < 0.5f ? ShardA : ShardB;
                default: return small ? Crumb : Random.value < 0.5f ? SoftA : SoftB;
            }
        }

        /// <summary>One lump of an earth into the air.</summary>
        public void Throw(Matter earth, Vector3 at, Vector3 speed, float size, float wet, float cold)
        {
            if (material == null)
            {
                return;
            }

            var shape = ShapeOf(earth, size < 0.06f);

            if (shape != Crumb && shape != Round && made.TryGetValue(earth, out var hand))
            {
                shape = hand[Random.Range(0, hand.Count)];
            }

            var look = shape > Crumb ? new Vector3(Random.Range(0.88f, 1.12f), Random.Range(0.88f, 1.12f), Random.Range(0.88f, 1.12f)) :
                shape == Sod ? new Vector3(Random.Range(0.8f, 1.2f), earth == Matter.Litter ? 0.22f : Random.Range(0.28f, 0.42f), Random.Range(0.7f, 1.1f))
                : shape == Round ? new Vector3(Random.Range(0.85f, 1.1f), Random.Range(0.5f, 0.75f), Random.Range(0.7f, 1))
                : shape >= ShardA && shape <= ShardB ? new Vector3(Random.Range(0.8f, 1.3f), Random.Range(0.35f, 0.7f), Random.Range(0.6f, 1))
                : new Vector3(Random.Range(0.85f, 1.15f), Random.Range(0.65f, 0.95f), Random.Range(0.8f, 1.1f));
            // A sod is torn off as it lay, and most of them come down grass upward; all else tumbles.
            var level = earth == Matter.Turf && size > 0.06f && Random.value < 0.75f;
            born.Add(new Lump
            {
                At = at, Speed = speed, Size = size, Shape = look, Turn = level ? Quaternion.Euler(Random.Range(-22f, 22f), Random.Range(0f, 360f), Random.Range(-22f, 22f)) : Random.rotationUniform,
                Spin = Random.insideUnitSphere * (level ? 0.9f : Mathf.Min(14, 2 + speed.magnitude * 1.6f)), Earth = Beds.NumberOf(earth), Mesh = shape,
                Rests = size > 0.25f ? Random.Range(140f, 200f) : size > 0.06f ? Random.Range(40f, 90f) : Random.Range(20f, 45f), Wet = wet, Cold = cold, Seed = Random.value,
            });
        }

        // ------------------------------------------------------------------ Their way

        public void Update(float dt)
        {
            if (awaited.Count > 0)
            {
                Await();
            }

            Take();

            if (all.Count == 0)
            {
                return;
            }

            dt = Mathf.Min(dt, 0.05f);
            turn++;

            for (var i = all.Count - 1; i >= 0; i--)
            {
                var one = all[i];

                if (!Live(ref one, dt, i))
                {
                    all[i] = all[all.Count - 1];
                    all.RemoveAt(all.Count - 1);
                    continue;
                }

                all[i] = one;
            }

            Take();
            Draw();
        }

        /// <summary>The new ones come in; where there are too many, crumbs that lie make room first, then whatever has lain the longest.</summary>
        void Take()
        {
            if (born.Count == 0)
            {
                return;
            }

            var over = all.Count + born.Count - most;

            for (var pass = 0; pass < 2 && over > 0; pass++)
            {
                for (var i = all.Count - 1; i >= 0 && over > 0; i--)
                {
                    if (all[i].Lies && (pass == 1 || all[i].Size < 0.06f))
                    {
                        all[i] = all[all.Count - 1];
                        all.RemoveAt(all.Count - 1);
                        over--;
                    }
                }
            }

            for (var i = 0; i < born.Count && all.Count < most; i++)
            {
                all.Add(born[i]);
            }

            born.Clear();
        }

        bool Live(ref Lump one, float dt, int number)
        {
            var earth = Beds.Earths[one.Earth];
            var form = forms[one.Mesh];
            var high = one.Size * one.Shape.y * form.Tall * 0.5f;

            if (one.Lies)
            {
                one.Rests -= dt;
                // Torn out dark, it dries in some twenty seconds where it lies; rain keeps it dark.
                one.Dried = Mathf.Clamp01(one.Dried + dt * (LivingField.RainNow > 0.1f ? -0.1f : 0.05f));
                one.Wet = Mathf.Max(0, one.Wet - dt * 0.01f);

                if (one.Rests < 0)
                {
                    // It goes down into the ground whole, it does not shrink.
                    one.At.y -= dt * one.Size * 0.35f;

                    return one.Rests > -3;
                }

                // The ground may be dug away from under it.
                if ((number + turn) % 45 == 0 && one.At.y - high > Ground.SampleHeight(one.At) + 0.06f)
                {
                    one.Lies = false;
                }

                return true;
            }

            one.Speed.y -= Weight * dt;
            one.Speed *= 1 - 0.08f * dt;
            one.At += one.Speed * dt;
            var spin = one.Spin.magnitude;

            if (spin > 0.01f)
            {
                one.Turn = Quaternion.AngleAxis(spin * dt * Mathf.Rad2Deg, one.Spin / spin) * one.Turn;
            }

            var ground = Ground.SampleHeight(one.At);

            if (one.At.y - high > ground)
            {
                return one.At.y > ground - 50;
            }

            const float d = 0.16f;
            var normal = new Vector3(ground - Ground.SampleHeight(one.At + new Vector3(d, 0, 0)), d, ground - Ground.SampleHeight(one.At + new Vector3(0, 0, d))).normalized;
            var into = Vector3.Dot(one.Speed, normal);
            var steep = Mathf.Acos(Mathf.Clamp01(normal.y)) * Mathf.Rad2Deg;
            one.At.y = ground + high;

            if (into < 0)
            {
                // A loose lump goes to pieces when it strikes hard.
                if (earth.Crumbles > 0 && -into > earth.Crumbles && one.Size > 0.07f)
                {
                    Shatter(one, normal, earth);

                    return false;
                }

                one.Speed -= normal * (into * (1 + (into < -0.9f ? earth.Bounce : 0)));
                one.Struck++;
            }

            // It slides and rolls: what holds it back grows with the slope it can lie on.
            var along = one.Speed - normal * Vector3.Dot(one.Speed, normal);
            var fast = along.magnitude;
            var holds = Mathf.Tan(Mathf.Min(70, earth.Rolls) * Mathf.Deg2Rad) * Weight * normal.y * dt;
            one.Speed -= fast > 0.0001f ? along * Mathf.Min(1, holds / fast) : Vector3.zero;
            one.Spin = Vector3.Lerp(one.Spin, Vector3.ClampMagnitude(Vector3.Cross(normal, along) / Mathf.Max(0.03f, one.Size * 0.45f), 24), 0.35f);

            if (one.Speed.sqrMagnitude < 0.03f && steep < earth.Rolls + 2 || one.Struck > 260)
            {
                one.Lies = true;

                // What is flat lies flat.
                if (form.Flat || one.Mesh <= Crumb && one.Shape.y < 0.6f)
                {
                    var over = one.Turn * Vector3.up;
                    one.Turn = Quaternion.FromToRotation(over, over.y < 0 ? -normal : normal) * one.Turn;
                }

                // Sunk in a little: nothing stands on a point.
                one.At.y = ground + high * 0.72f;
            }

            return true;
        }

        void Shatter(in Lump one, Vector3 normal, Earth earth)
        {
            var n = one.Size > 0.16f ? 5 : 3;

            for (var i = 0; i < n; i++)
            {
                var away = Random.insideUnitSphere * 1.3f + normal * Random.Range(0.2f, 1.1f) + one.Speed * 0.25f;
                Throw(earth.Matter, one.At + Random.insideUnitSphere * one.Size * 0.3f + normal * 0.03f, away, one.Size * Random.Range(0.30f, 0.52f), one.Wet, one.Cold);
            }

            if (one.Wet < 0.5f && one.Cold < 0.5f)
            {
                Puff?.Invoke(one.At, one.Size * 2, EarthLook.Seen(earth.Dust));
            }
        }

        // ------------------------------------------------------------------ Drawn

        void Draw()
        {
            if (material == null)
            {
                return;
            }

            var shadows = Quality.Level >= 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            var eye = Game.Rig != null ? Game.Rig.transform.position : Game.Focus;

            for (var i = 0; i < all.Count; i++)
            {
                var one = all[i];
                var far = (one.At - eye).sqrMagnitude;

                // A crumb is not seen from afar.
                if (far < (one.Size < 0.06f ? 35 * 35 : 120 * 120))
                {
                    var form = forms[one.Mesh];
                    (far < 14 * 14 ? form.Here : form.There).Add(i);
                }
            }

            foreach (var form in forms)
            {
                Batched(form.Near, form.Here, form.Small ? ShadowCastingMode.Off : shadows);
                Batched(form.Far, form.There, ShadowCastingMode.Off);
            }
        }

        void Batched(Mesh mesh, List<int> lumps, ShadowCastingMode shadows)
        {
            for (var from = 0; from < lumps.Count; from += Batch)
            {
                var n = Mathf.Min(Batch, lumps.Count - from);

                for (var i = 0; i < n; i++)
                {
                    var one = all[lumps[from + i]];
                    places[i] = Matrix4x4.TRS(one.At, one.Turn, one.Shape * one.Size);
                    // Below nothing of water: how far it has dried.
                    tells[i] = new Vector4(one.Earth, one.Wet > 0.02f ? one.Wet : -one.Dried, one.Cold, one.Seed);
                }

                block.SetVectorArray(LumpId, tells);
                Graphics.DrawMeshInstanced(mesh, 0, material, places, n, block, shadows, true);
            }

            lumps.Clear();
        }

        // ------------------------------------------------------------------ Their shapes, a metre across

        /// <summary>A ball pushed in and out: a lump of earth, a pebble. `split` 1: eighty faces, 0: twenty.</summary>
        static Mesh Ball(string name, int seed, float rough, bool soft, int split = 1)
        {
            var random = new System.Random(seed);
            var t = (1 + Mathf.Sqrt(5)) / 2;
            var p = new List<Vector3>();

            foreach (var v in new[] { new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) })
            {
                p.Add(v.normalized);
            }

            var faces = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };

            for (var round = 0; round < split; round++)
            {
                var halves = new Dictionary<long, int>();
                var finer = new List<int>();

                int Half(int a, int b)
                {
                    var key = (long)Mathf.Min(a, b) << 32 | (uint)Mathf.Max(a, b);

                    if (!halves.TryGetValue(key, out var at))
                    {
                        halves[key] = at = p.Count;
                        p.Add((p[a] + p[b]).normalized);
                    }

                    return at;
                }

                for (var i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2], ab = Half(a, b), bc = Half(b, c), ca = Half(c, a);
                    finer.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }

                faces = finer;
            }

            for (var i = 0; i < p.Count; i++)
            {
                p[i] *= 0.5f * (1 + rough * ((float)random.NextDouble() * 2 - 1));
            }

            return soft ? Soft(name, p, faces) : Flat(name, p, faces, null);
        }

        /// <summary>A sod: flat, its outline ragged, grass on its upper side.</summary>
        static Mesh Slab(string name, int seed)
        {
            var random = new System.Random(seed);
            const int n = 11;
            var p = new List<Vector3> { new Vector3(0, 0.5f, 0), new Vector3(0, -0.5f, 0) };
            var faces = new List<int>();

            for (var i = 0; i < n; i++)
            {
                var a = i * Mathf.PI * 2 / n;
                var r = 0.36f + 0.16f * (float)random.NextDouble();
                var out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                p.Add(out_ * r + Vector3.up * (0.32f + 0.16f * (float)random.NextDouble()));
                p.Add(out_ * r * (0.72f + 0.3f * (float)random.NextDouble()) + Vector3.down * (0.26f + 0.24f * (float)random.NextDouble()));
            }

            for (var i = 0; i < n; i++)
            {
                int a = 2 + i * 2, b = 2 + (i + 1) % n * 2;
                faces.AddRange(new[] { 0, b, a, a, b, a + 1, b, b + 1, a + 1, 1, a + 1, b + 1 });
            }

            return Flat(name, p, faces, (x, y, z) => x == 0);
        }

        /// <summary>A shard of stone: a block cut by a few random planes, all its faces flat and its edges sharp.</summary>
        static Mesh Shard(string name, int seed)
        {
            var random = new System.Random(seed);
            float R(float from, float to) => from + (to - from) * (float)random.NextDouble();
            var planes = new List<(Vector3 n, float d)>();

            for (var i = 0; i < 11; i++)
            {
                var n = new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).normalized;
                planes.Add((n, R(0.24f, 0.46f)));
            }

            foreach (var n in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                planes.Add((n, 0.5f));
            }

            var p = new List<Vector3>();
            var faces = new List<int>();

            // Each face: a wide square on its plane, cut by all the others.
            for (var k = 0; k < planes.Count; k++)
            {
                var (n, d) = planes[k];
                var u = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                var v = Vector3.Cross(n, u);
                var ring = new List<Vector3> { n * d + (u + v) * 2, n * d + (v - u) * 2, n * d - (u + v) * 2, n * d + (u - v) * 2 };

                for (var j = 0; j < planes.Count && ring.Count > 2; j++)
                {
                    if (j == k)
                    {
                        continue;
                    }

                    var next = new List<Vector3>();

                    for (var i = 0; i < ring.Count; i++)
                    {
                        Vector3 a = ring[i], b = ring[(i + 1) % ring.Count];
                        float fa = Vector3.Dot(a, planes[j].n) - planes[j].d, fb = Vector3.Dot(b, planes[j].n) - planes[j].d;

                        if (fa <= 0)
                        {
                            next.Add(a);
                        }

                        if (fa <= 0 != fb <= 0)
                        {
                            next.Add(Vector3.Lerp(a, b, fa / (fa - fb)));
                        }
                    }

                    ring = next;
                }

                for (var i = 1; i + 1 < ring.Count; i++)
                {
                    var at = p.Count;
                    p.Add(ring[0]);
                    p.Add(ring[i]);
                    p.Add(ring[i + 1]);
                    faces.AddRange(Vector3.Dot(Vector3.Cross(ring[i] - ring[0], ring[i + 1] - ring[0]), n) > 0 ? new[] { at, at + 1, at + 2 } : new[] { at, at + 2, at + 1 });
                }
            }

            return Flat(name, p, faces, null);
        }

        static Mesh Soft(string name, List<Vector3> p, List<int> faces)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(p);
            mesh.SetTriangles(faces, 0);
            mesh.SetColors(new Color32[p.Count]);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            return mesh;
        }

        static Mesh Flat(string name, List<Vector3> p, List<int> faces, System.Func<int, int, int, bool> green)
        {
            var at = new List<Vector3>();
            var normals = new List<Vector3>();
            var colours = new List<Color32>();
            var order = new List<int>();

            for (var i = 0; i < faces.Count; i += 3)
            {
                Vector3 a = p[faces[i]], b = p[faces[i + 1]], c = p[faces[i + 2]];
                var n = Vector3.Cross(b - a, c - a).normalized;
                var grass = green != null && green(faces[i], faces[i + 1], faces[i + 2]);

                foreach (var v in new[] { a, b, c })
                {
                    order.Add(at.Count);
                    at.Add(v);
                    normals.Add(n);
                    colours.Add(new Color32((byte)(grass ? 255 : 0), 0, 0, 255));
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(at);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.SetTriangles(order, 0);
            mesh.RecalculateBounds();

            return mesh;
        }
    }
}
