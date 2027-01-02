using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// The great fall as one sees it and strikes it: the river's last water over the edge, the curtain, and what was done to either.
    /// A force tears the curtain open for a moment; cold binds it to ice, and under the ice nothing comes down until it has thawed; and where the
    /// river before the edge is frozen the fall is cut off: its last water drops away there, and frozen from bank to bank the wall stands bare.
    /// </summary>
    public sealed class Cataracts
    {
        const int Most = 8;

        sealed class Spot
        {
            public Vector3 At;
            public float Side, Reach, Ice, Wants, Open;
        }

        static readonly int AtId = Shader.PropertyToID("_GuFallAt"), HowId = Shader.PropertyToID("_GuFallHow"), NowId = Shader.PropertyToID("_GuFallNow"), CutId = Shader.PropertyToID("_GuFallCut"), LipId = Shader.PropertyToID("_GuFallLip"),
            ColumnId = Shader.PropertyToID("_GuFallColumn"), FootId = Shader.PropertyToID("_GuFallFoot"), FootWayId = Shader.PropertyToID("_GuFallFootWay");

        public static Cataracts Instance { get; private set; }

        /// <summary>The fall's own water.</summary>
        public readonly Material Curtain;
        /// <summary>The strip that goes on from the river: it stands as high as that one does by the time of the year.</summary>
        public readonly MeshRenderer Edge;
        readonly Cataract shape;
        readonly List<Spot> spots = new List<Spot>();
        readonly Vector4[] places = new Vector4[Most], hows = new Vector4[Most], columns = new Vector4[Cataract.Across + 1];
        /// <summary>For each column: whether the ice before the edge holds its water back, and how long it has or has not.</summary>
        readonly bool[] shut = new bool[Cataract.Across];
        readonly float[] since = new float[Cataract.Across];
        float look;
        bool told, near;
        /// <summary>A little still finds its way under the ice.</summary>
        const float Seeps = 0.03f;
        /// <summary>So thick the ice must be to hold a column back; once it does, so thin for it to give way.</summary>
        const float Holds = 0.09f, Gives = 0.045f;

        /// <summary>How much of the water comes down now: 1 all of it.</summary>
        public float Flows { get; private set; } = 1;

        /// <summary>The mean of where it comes down, half as broad as it is there, the way out from the wall.</summary>
        public Vector2 Foot { get; private set; }
        public float Breadth { get; private set; }
        public Vector3 Away { get; private set; }

        /// <summary>What is thrown up at its foot: as much of it as comes down.</summary>
        public readonly List<ParticleSystem> Spouts = new List<ParticleSystem>();
        readonly List<float> rates = new List<float>();

        public Cataracts(Transform root, WorldPlan plan, Material brook)
        {
            Instance = this;
            shape = Cataract.Of(plan);

            if (shape == null)
            {
                return;
            }

            LivingField.Over = shape;
            Curtain = new Material(Resources.Load<Shader>("Shaders/Cascade")) { name = "The great fall" };
            Edge = Models.Part("The river's edge", root, Lip(), brook, Vector3.zero, Vector3.one).GetComponent<MeshRenderer>();
            Models.Part("The great fall's curtain", root, Sheet(), Curtain, Vector3.zero, Vector3.one);
            Models.Part("The great fall", root, Strands(), Curtain, Vector3.zero, Vector3.one);
            var foot = Vector2.zero;
            var wet = 0f;

            for (var c = 0; c < Cataract.Across; c++)
            {
                var at = shape.Place(c, shape.Out[(Cataract.Rows - 1) * Cataract.Across + c]);
                foot += new Vector2(at.X, at.Z) * shape.Wet[c];
                wet += shape.Wet[c];
            }

            Foot = foot / Mathf.Max(0.01f, wet);
            Breadth = Mathf.Max(3, shape.Half * wet / Cataract.Across * 0.9f);
            Away = new Vector3(shape.Way.X, 0, shape.Way.Z).normalized;
            var right = shape.Way.Right;
            Shader.SetGlobalVector(LipId, new Vector4(shape.Lip.X, shape.Lip.Z, right.X, right.Z));
            Shader.SetGlobalVector(FootWayId, new Vector4(right.X, right.Z, shape.Low, 0));

            for (var c = 0; c < Cataract.Across; c++)
            {
                since[c] = 99;
            }

            heap = Heap(root);
            Tell();
        }

        // ------------------------------------------------------------------ Its make

        /// <summary>What bears the stones at its foot; drawn only for one who is under the water.</summary>
        readonly MeshRenderer heap;

        /// <summary>
        /// The rock that has come down with the water in all its years stands on the pool's bed in a broken ring round the place where it strikes, and the stones
        /// seen in the foam lie on it: without it they hung in the deep, and whoever dived there saw it.
        /// </summary>
        MeshRenderer Heap(Transform root)
        {
            const int round = 96, rows = 22;
            const float near = 3.5f, far = 32;
            var places = new List<Vector3>();
            var colours = new List<Color>();
            var faces = new List<int>();
            var middle = new Vector3(Massif.Foot.X, Massif.PoolLevel, Massif.Foot.Z);

            for (var k = 0; k <= rows; k++)
            {
                // Closer together where it is steep.
                var off = Mathf.Lerp(near, far, Mathf.Pow(k / (float)rows, 1.3f));

                for (var i = 0; i < round; i++)
                {
                    var way = i * Mathf.PI * 2 / round;
                    float x = middle.x + Mathf.Cos(way) * off, z = middle.z + Mathf.Sin(way) * off;
                    var bed = Ground.HeightAt(x, z);
                    float broad = Grain.Fbm(x * 0.11f, 3, z * 0.11f, 3, 41), rough = Grain.Fbm(x * 0.42f, 9, z * 0.42f, 3, 43), sharp = 1 - 2 * Mathf.Abs(Grain.At(x * 0.23f, 5, z * 0.23f, 47));
                    // Under the falling water it is worn down to a kettle; outward it runs out in scree.
                    var stands = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(3.5f, 8.5f, off)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(17 + 5 * broad, 31, off)));
                    var top = middle.y - 1.35f - 1.7f * Mathf.Max(0, 0.35f - broad) - 0.9f * Mathf.Max(0, sharp);
                    var y = Mathf.Lerp(bed - 1.5f, top, stands) + (1.1f * rough + 0.8f * sharp) * Mathf.Clamp01(stands * 3) * Mathf.Clamp01((1.2f - stands) * 1.6f);
                    places.Add(new Vector3(x + 0.9f * Grain.At(x * 0.5f, y * 0.5f, z * 0.5f, 51), Mathf.Min(y, middle.y - 1.05f), z + 0.9f * Grain.At(x * 0.5f, y * 0.5f, z * 0.5f, 53)) - middle);
                    colours.Add(new Color(0.34f + 0.10f * rough, 0.72f + 0.2f * sharp, 0.52f, 1));

                    if (k == 0)
                    {
                        continue;
                    }

                    int a = (k - 1) * round + i, b = (k - 1) * round + (i + 1) % round, c = k * round + i, d = k * round + (i + 1) % round;
                    // (Each face with corners of its own after this: broken rock has edges.)
                    faces.AddRange((i + k) % 2 == 0 ? new[] { a, b, d, a, d, c } : new[] { a, b, c, b, d, c });
                }
            }

            var mesh = new Mesh { name = "The heap at the fall's foot" };
            mesh.SetVertices(faces.ConvertAll(at => places[at]));
            mesh.SetColors(faces.ConvertAll(at => colours[at]));
            var order = new int[faces.Count];

            for (var i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            mesh.SetTriangles(order, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            // (By hand, not by `Models.Part`: the stones' material is not read yet, it is taken when one first dives.)
            var made = new GameObject("The heap at the fall's foot");
            made.transform.SetParent(root, false);
            made.transform.localPosition = middle;
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            made.AddComponent<MeshCollider>().sharedMesh = mesh;
            var shown = made.AddComponent<MeshRenderer>();
            shown.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shown.enabled = false;

            return shown;
        }

        Vector3 Corner(int i)
        {
            var at = shape.Place(i % Cataract.Across, shape.Out[i]);

            return new Vector3(at.X, shape.High[i], at.Z);
        }

        /// <summary>Rows `from` to `to` of the whole net, each corner told by its own number.</summary>
        static Mesh Net(string name, int from, int to, System.Func<int, Vector3> at, System.Func<int, Vector2> uv, System.Func<int, Color> colour)
        {
            const int n = Cataract.Across;
            var count = (to - from + 1) * n;
            var corners = new Vector3[count];
            var places = new Vector2[count];
            var tints = new Color[count];
            var faces = new List<int>();

            for (var i = 0; i < count; i++)
            {
                corners[i] = at(i + from * n);
                places[i] = uv(i + from * n);
                tints[i] = colour(i + from * n);

                if (i >= n && i % n > 0)
                {
                    int a = i - n - 1, b = i - n, c = i - 1;
                    // Seen from above and from before.
                    faces.AddRange(new[] { a, c, i, a, i, b });
                }
            }

            var mesh = new Mesh { name = name, vertices = corners, uv = places, colors = tints };
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();

            return mesh;
        }

        /// <summary>The river from the end of its strip over the edge and the first three metres down.</summary>
        Mesh Lip()
        {
            const int n = Cataract.Across, last = Cataract.Bed + 8;
            var flow = new Vector2(shape.Way.X, shape.Way.Z);
            var mesh = Net("The river's edge", 0, last, Corner, i => new Vector2(shape.Side(i % n), shape.Gone[i]), i =>
            {
                int row = i / n, c = i % n;
                var t = Mathf.Clamp01(row / (float)Cataract.Bed);

                return new Color(flow.x * 0.5f + 0.5f, flow.y * 0.5f + 0.5f, 1 - Mathf.Abs(c / (float)(n - 1) * 2 - 1), 0.25f + 0.65f * t * t);
            });
            var normals = new Vector3[mesh.vertexCount];

            for (var i = 0; i < normals.Length; i++)
            {
                int row = i / n, before = Mathf.Max(0, row - 1) * n + i % n, after = Mathf.Min(last, row + 1) * n + i % n;
                float along = Mathf.Max(0.02f, shape.Out[after] - shape.Out[before]), down = shape.High[before] - shape.High[after];
                normals[i] = new Vector3(flow.x * down, along, flow.y * down).normalized;
            }

            mesh.normals = normals;
            return mesh;
        }

        /// <summary>The curtain: from just before the edge to the pool. Metres down and across lie along it, how far down it is (r), a number of its own (g), how near to nothing (a).</summary>
        Mesh Sheet()
        {
            const int n = Cataract.Across, first = Cataract.Bed - 1;

            return Net("The great fall's curtain", first, Cataract.Rows - 1, Corner, i => new Vector2(shape.Gone[i] - shape.Gone[first * n + i % n], shape.Side(i % n)), i =>
            {
                var t = (shape.Level - shape.High[i]) / (shape.Level - shape.Low);

                return new Color(Mathf.Clamp01(t), 0.37f, 0, 1 - shape.Wet[i % n] * 0.92f);
            });
        }

        /// <summary>The strands brought from Blender, hung on the curtain.</summary>
        Mesh Strands()
        {
            Massif.Fall(shape, out var corners, out var uv, out var colours, out var quads);
            var count = corners.Length / 3;
            var wide = colours.Length / Mathf.Max(1, count);
            var at = new Vector3[count];
            var on = new Vector2[count];
            var tint = new Color[count];

            for (var i = 0; i < count; i++)
            {
                at[i] = new Vector3(corners[i * 3], corners[i * 3 + 2], corners[i * 3 + 1]);
                on[i] = new Vector2(uv[i * 2], uv[i * 2 + 1]);
                tint[i] = new Color(colours[i * wide], colours[i * wide + 1], colours[i * wide + 2], wide > 3 ? colours[i * wide + 3] : 0);
            }

            var faces = new int[quads.Length / 4 * 6];

            for (int i = 0, f = 0; i < quads.Length; i += 4)
            {
                faces[f++] = quads[i]; faces[f++] = quads[i + 2]; faces[f++] = quads[i + 1];
                faces[f++] = quads[i]; faces[f++] = quads[i + 3]; faces[f++] = quads[i + 2];
            }

            var mesh = new Mesh { name = "The great fall", vertices = at, uv = on, colors = tint };
            mesh.triangles = faces;
            mesh.RecalculateBounds();

            return mesh;
        }

        // ------------------------------------------------------------------ What is done to it

        float Out(Vector3 p, out float side)
        {
            float dx = p.x - shape.Lip.X, dz = p.z - shape.Lip.Z;
            var right = shape.Way.Right;
            side = dx * right.X + dz * right.Z;

            return dx * shape.Way.X + dz * shape.Way.Z;
        }

        /// <summary>Where a look or a throw meets the falling water, if it does so nearer than `far`.</summary>
        public bool Meets(Vector3 eye, Vector3 way, float far, out Vector3 at)
        {
            at = eye;

            if (shape == null || Flows < 0.2f || (eye - new Vector3(shape.Lip.X, eye.y, shape.Lip.Z)).sqrMagnitude > (far + 30) * (far + 30))
            {
                return false;
            }

            var before = 0f;

            for (var t = 0f; t <= far; t += 0.5f)
            {
                var p = eye + way * t;
                var off = Out(p, out var side) - shape.Hangs(Mathf.Clamp(side, -shape.Half, shape.Half), p.y);
                var within = p.y < shape.Level - 0.3f && p.y > shape.Low + 0.3f && Mathf.Abs(side) < shape.Half;

                if (t > 0 && within && off * before <= 0)
                {
                    var c = Mathf.RoundToInt((side / shape.Half + 1) * 0.5f * (Cataract.Across - 1));

                    c = Mathf.Clamp(c, 0, Cataract.Across - 1);

                    if (shape.Wet[c] > 0.3f && !(shut[c] && shape.Level - p.y < Gone(c)))
                    {
                        at = p;

                        return true;
                    }
                }

                before = off;
            }

            return false;
        }

        /// <summary>A force upon the falling water.</summary>
        public void Struck(in Impact force, Vector3 at)
        {
            Out(at, out var side);
            var reach = Mathf.Max(0.8f, force.Radius);

            switch (force.Kind)
            {
                case ImpactKind.Cold:
                {
                    reach = Mathf.Clamp(reach + force.Power * 0.06f, 1.5f, 8);
                    var near = Near(at, reach * 0.5f);

                    if (near != null)
                    {
                        near.Wants = Mathf.Min(1.6f, near.Wants + 0.5f);
                        near.Reach = Mathf.Min(9, Mathf.Max(near.Reach, reach) + 0.4f);
                    }
                    else
                    {
                        Add(new Spot { At = at, Side = side, Reach = reach, Wants = Mathf.Clamp(0.5f + force.Power * 0.06f, 0.6f, 1.4f) });
                    }

                    Sound.AudioDirector.Play("crack", at, 0.6f, 0.2f);

                    break;
                }
                case ImpactKind.Fire:
                    foreach (var spot in spots)
                    {
                        if ((spot.At - at).magnitude < spot.Reach + reach)
                        {
                            spot.Wants = Mathf.Max(0, spot.Wants - force.Power * 0.09f);
                        }
                    }

                    break;
                case ImpactKind.Water:
                    break;
                default:
                {
                    // What is ice there breaks off; what is water is torn open and closes again.
                    foreach (var spot in spots)
                    {
                        if (spot.Ice > 0.3f && (spot.At - at).magnitude < spot.Reach + reach * 0.5f && force.Kind != ImpactKind.Wind)
                        {
                            spot.Wants = Mathf.Max(0, spot.Wants - force.Power * 0.03f);
                            LivingField.Instance?.Fx?.Shatter(at, Mathf.Min(reach, 2), force.Power);
                        }
                    }

                    Add(new Spot { At = at, Side = side, Reach = reach * (force.Kind == ImpactKind.Blast ? 1.1f : 0.8f), Open = Mathf.Clamp01(0.4f + force.Power * 0.03f) });

                    break;
                }
            }

            LivingField.Instance?.Fx?.Torn(force, at, new Vector3(shape.Way.X, 0, shape.Way.Z));
        }

        Spot Near(Vector3 at, float reach)
        {
            foreach (var spot in spots)
            {
                if (spot.Wants > 0 && (spot.At - at).magnitude < reach + spot.Reach * 0.4f)
                {
                    return spot;
                }
            }

            return null;
        }

        void Add(Spot spot)
        {
            if (spots.Count >= Most)
            {
                // The least of them makes room.
                var least = 0;

                for (var i = 1; i < spots.Count; i++)
                {
                    least = spots[i].Ice + spots[i].Open + spots[i].Wants < spots[least].Ice + spots[least].Open + spots[least].Wants ? i : least;
                }

                spots.RemoveAt(least);
            }

            spots.Add(spot);
        }

        public void Update(float dt)
        {
            if (shape == null)
            {
                return;
            }

            var rules = LivingField.Instance != null ? LivingField.Instance.Rules : null;
            look -= dt;

            if (heap != null && heap.enabled != Depths.Under)
            {
                heap.enabled = Depths.Under;
                heap.sharedMaterial = heap.sharedMaterial != null ? heap.sharedMaterial : Forest.StoneMaterial(false);
            }

            if (look <= 0)
            {
                look = 0.4f;
                var eye = Game.Rig != null ? Game.Rig.transform.position : Vector3.zero;
                var here = (new Vector2(eye.x, eye.z) - Foot).sqrMagnitude < 400 * 400;
                told &= here == near;
                near = here;

                if (rules != null && near)
                {
                    Hold(rules);
                }
            }

            float comes = 0, all = 0;

            for (var c = 0; c < Cataract.Across; c++)
            {
                if (since[c] < 20)
                {
                    since[c] += dt;
                    told = false;
                }

                // The foot knows of it when the last water has come down, and when the first is there again.
                comes += shape.Wet[c] * (shut[c] == since[c] > Falls ? Seeps : 1);
                all += shape.Wet[c];
            }

            comes /= Mathf.Max(0.01f, all);
            var settled = Mathf.Abs(Flows - comes) < 0.001f;
            told &= settled;
            Flows = Mathf.MoveTowards(Flows, comes, dt * 0.9f);

            for (var i = 0; i < Spouts.Count; i++)
            {
                if (rates.Count <= i)
                {
                    rates.Add(Spouts[i].emission.rateOverTime.constant);
                }

                var emission = Spouts[i].emission;
                emission.rateOverTime = near ? rates[i] * Mathf.Clamp01(Flows * 1.1f - 0.05f) : 0;
            }

            var warm = rules != null ? rules.Warmth(shape.Level) : 10;

            for (var i = spots.Count - 1; i >= 0; i--)
            {
                var spot = spots[i];
                spot.Wants = Mathf.Max(0, spot.Wants - (warm > 0 ? dt * (0.004f + warm * 0.0006f) : 0));
                spot.Ice = Mathf.MoveTowards(spot.Ice, Mathf.Clamp01(spot.Wants), dt * 1.8f);
                spot.Open = Mathf.Max(0, spot.Open - dt * 1.1f);
                told = false;

                if (spot.Ice <= 0 && spot.Wants <= 0 && spot.Open <= 0)
                {
                    spots.RemoveAt(i);
                }
            }

            if (!told)
            {
                told = spots.Count == 0 && settled;
                Tell();
            }
        }

        /// <summary>How long the water takes from the edge to the pool.</summary>
        float Falls => Mathf.Sqrt(Mathf.Max(1, shape.Level - shape.Low) / 4.9f);

        /// <summary>How far down the last water of a column that is held back has gone.</summary>
        float Gone(int column) => 4.9f * since[column] * since[column] + 1;

        /// <summary>Which of its columns the ice on the river before the edge holds back.</summary>
        void Hold(LivingWorld rules)
        {
            const int n = Cataract.Across;
            var thick = new float[n];

            for (var c = 0; c < n; c++)
            {
                for (var r = 2; r < Cataract.Bed; r++)
                {
                    var at = shape.Place(c, shape.Out[r * n + c]);
                    thick[c] = Mathf.Max(thick[c], rules.Ice.At(at.X, at.Z));
                }
            }

            for (var c = 0; c < n; c++)
            {
                // Round a small floe the water still comes.
                var ice = Mathf.Min(thick[c], Mathf.Max(thick[Mathf.Max(0, c - 1)], thick[Mathf.Min(n - 1, c + 1)]));
                var now = ice > (shut[c] ? Gives : Holds);

                if (now != shut[c])
                {
                    shut[c] = now;
                    since[c] = 0;
                    told = false;
                }
            }
        }

        void Tell()
        {
            for (var i = 0; i < spots.Count; i++)
            {
                var spot = spots[i];
                places[i] = new Vector4(spot.At.x, spot.At.y, spot.At.z, spot.Reach);
                hows[i] = new Vector4(spot.Ice, spot.Open, Mathf.Clamp01(spot.Ice * 1.6f - 0.5f), spot.Side);
            }

            var any = false;

            for (var c = 0; c < Cataract.Across; c++)
            {
                columns[c] = new Vector4(Gone(c), shut[c] ? 0 : 1, Seeps, 0);
                any |= shut[c] || since[c] < 20;
            }

            columns[Cataract.Across] = columns[Cataract.Across - 1];
            Shader.SetGlobalVectorArray(AtId, places);
            Shader.SetGlobalVectorArray(HowId, hows);
            Shader.SetGlobalFloat(NowId, spots.Count);
            Shader.SetGlobalVectorArray(ColumnId, columns);
            Shader.SetGlobalVector(CutId, new Vector4(any ? 1 : 0, shape.Half, 0, 0));
            Shader.SetGlobalVector(FootId, new Vector4(Foot.x, Foot.y, Breadth, near ? Flows : 0));
        }

        public void Close()
        {
            Instance = Instance == this ? null : Instance;
            LivingField.Over = LivingField.Over == shape ? null : LivingField.Over;
            Shader.SetGlobalFloat(NowId, 0);
            Shader.SetGlobalVector(CutId, Vector4.zero);
            Shader.SetGlobalVector(FootId, Vector4.zero);
        }
    }
}
