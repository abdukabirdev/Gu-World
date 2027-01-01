using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>One flat face of a break: what stands before it is gone.</summary>
    public readonly struct Facet
    {
        /// <summary>How far before the face a place is, along the rock's way out: N·(place − At) + D.</summary>
        public readonly V3 N;
        public readonly float D;
        /// <summary>Which way the face looks.</summary>
        public readonly V3 Lies;

        public Facet(V3 n, float d)
        {
            N = n;
            D = d;
            Lies = n.Normalized;
        }
    }

    /// <summary>
    /// What a blow broke out of rock: not a bowl but a hollow of flat faces, cut inward from the face of the wall. Before a
    /// piece comes off, the rock only cracks (Depth 0) and keeps the strength spent on it.
    /// </summary>
    public sealed class Chip
    {
        /// <summary>The place struck, and the way out of the rock there.</summary>
        public V3 At, Out;
        /// <summary>Half its width; half its length along `Along` (the same for all but a blade's slit).</summary>
        public float Radius, Long;
        public V3 Along;
        public float Depth, Spent;
        public int Seed, Day;
        public Matter Of;

        Facet[][] cutters;

        /// <summary>How far its cracks run round it, and beyond what nothing of it is.</summary>
        public float Cracks => Slit ? Long + 0.6f : 0.35f + 1.5f * Math.Max(Radius, Long * 0.6f);
        public float Reach => Slit ? Cracks : Math.Max(Cracks, 1.5f * Math.Max(Radius, Long)) + 0.3f;
        public bool Broken => Depth > 0;
        /// <summary>A blade's cut no wider than a finger: it is drawn as a groove over the rock whatever its relief (Shaders/Soil), and nothing is cut out of the face for it.</summary>
        public bool Slit => Depth > 0 && Long > Radius * 4 && Radius < 0.12f;

        /// <summary>What is taken out of the rock: each is a hollow of flat faces; the great one, and small ones that broke off its edge.</summary>
        public Facet[][] Cutters => cutters ??= Cut();

        static float Chance(int i, int j)
        {
            var h = (uint)(i * 374761393 + j * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;

            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        Facet[][] Cut()
        {
            if (Depth <= 0 || Slit)
            {
                return Array.Empty<Facet[]>();
            }

            Out = Out.Normalized;
            var along = Along - Out * V3.Dot(Along, Out);
            along = along.Length > 0.05f ? along.Normalized : V3.Cross(Out, Math.Abs(Out.Y) > 0.9f ? new V3(1, 0, 0) : new V3(0, 1, 0)).Normalized;
            Along = along;
            var aside = V3.Cross(Out, along).Normalized;
            var list = new List<Facet[]> { Hollow(new V3(0, 0, 0), along, aside, Long, Radius, Depth, Seed) };
            var more = Radius < 0.16f ? 0 : 2 + (int)(Chance(Seed, 5) * 2.99f);

            for (var i = 0; i < more; i++)
            {
                var a = (i + Chance(Seed, 70 + i)) * 6.283f / more;
                var far = 0.62f + 0.25f * Chance(Seed, 80 + i);
                var size = Radius * (0.30f + 0.22f * Chance(Seed, 90 + i));
                list.Add(Hollow(along * (Long * far * (float)Math.Cos(a)) + aside * (Radius * far * (float)Math.Sin(a)), along, aside, size, size * 0.85f, Depth * (0.35f + 0.35f * Chance(Seed, 60 + i)), Seed * 31 + i));
            }

            return list.ToArray();
        }

        Facet[] Hollow(V3 from, V3 along, V3 aside, float length, float width, float depth, int seed)
        {
            var n = 5 + (int)(Chance(seed, 1) * 3.99f);
            // The floor of a wide one is no single slab: it rises to its sides by three or four broad steps.
            var floors = length > 0.3f ? 3 + (int)(Chance(seed, 6) * 1.99f) : 1;
            var faces = new Facet[n + floors + 4];
            var turn = Chance(seed, 2) * 6.283f;

            for (var i = 0; i < floors; i++)
            {
                // Each lies aslant, its own way.
                var a = turn + 0.5f + (i + 0.6f * (Chance(seed, 110 + i) - 0.5f)) * 6.283f / floors;
                var lean = floors > 1 ? 0.35f + 0.55f * Chance(seed, 120 + i) : 0.35f * Chance(seed, 3);
                var floor = Out + along * ((float)Math.Cos(a) * lean * depth / length) + aside * ((float)Math.Sin(a) * lean * depth / width);
                faces[n + i] = new Facet(floor, depth * (1 + 0.12f * Chance(seed, 130 + i)) - V3.Dot(floor, from));
            }

            for (var i = 0; i < n; i++)
            {
                var a = turn + (i + 0.55f * (Chance(seed, 10 + i) - 0.5f)) * 6.283f / n;
                var far = 0.74f + 0.26f * Chance(seed, 30 + i);
                // One side is broken steeply, another comes up gently.
                var steep = 1.1f + 2.1f * Chance(seed, 50 + i);
                var face = Out - along * (steep / far * (float)Math.Cos(a) * depth / length) - aside * (steep / far * (float)Math.Sin(a) * depth / width);
                faces[i] = new Facet(face, depth * steep - V3.Dot(face, from));
            }

            // Where the wall bulges over the place struck, a gentle side would run on for metres before it came out: steep ends stop it.
            for (var i = 0; i < 4; i++)
            {
                var wide = (i < 2 ? length : width) * 1.3f;
                var steep = Math.Max(5, 1.5f * depth / wide);
                var face = Out - (i < 2 ? along : aside) * (i % 2 == 0 ? steep : -steep);
                faces[n + floors + i] = new Facet(face, steep * wide - V3.Dot(face, from));
            }

            return faces;
        }

        /// <summary>Whether the break may reach into a piece of the ground with these corners (their places from `origin`): what it does not touch is left as it is.</summary>
        public bool Touches(V3 origin, V3 a, V3 b, V3 c, V3 d)
        {
            const float hair = 0.01f;
            var at = At - origin;

            foreach (var faces in Cutters)
            {
                var may = true;

                foreach (var face in faces)
                {
                    if (V3.Dot(face.N, a - at) + face.D < -hair && V3.Dot(face.N, b - at) + face.D < -hair && V3.Dot(face.N, c - at) + face.D < -hair && V3.Dot(face.N, d - at) + face.D < -hair)
                    {
                        may = false;
                        break;
                    }
                }

                if (may)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How cracked the rock is at a place (0–1).</summary>
        public float Crack(V3 place)
        {
            if (Slit)
            {
                // A blade's cut only tears on a little at its two ends.
                var run = V3.Dot(place - At, Along) < 0 ? -Long : Long;
                var off = (place - At - Along * run).Length / 0.55f;

                return off >= 1 ? 0 : 0.7f * Math.Min(1, (1 - off) * 2.2f);
            }

            var far = (place - At).Length / Cracks;
            var all = Depth > 0 ? 0.75f : Math.Min(1, 0.35f + 1.3f * Spent / Math.Max(0.1f, Rocks.Least(Of)));

            return far >= 1 ? 0 : all * Math.Min(1, (1 - far) * 2.2f);
        }
    }

    /// <summary>The broken places of bare rock, in the order they were broken: each next one is cut out of what the others left.</summary>
    public sealed class Rocks
    {
        const float Cell = 8;
        /// <summary>No more of them are kept: the oldest close first.</summary>
        const int Most = 400;
        readonly List<Chip> all = new List<Chip>();
        readonly Dictionary<long, List<Chip>> cells = new Dictionary<long, List<Chip>>();
        public IReadOnlyList<Chip> All => all;

        /// <summary>The strength the least piece takes to come off; less only cracks the rock.</summary>
        public static float Least(Matter rock) => 0.0074f * Matters.Of(rock).Hard;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>A force upon bare rock: cracks at first, then a hollow of flat faces broken out of it, inward from the wall.</summary>
        /// <param name="at">The place struck, on the rock's face as it is now.</param>
        /// <param name="out_">The way out of the rock there.</param>
        public Chip Strike(Impact force, V3 at, V3 out_, Matter rock, int day)
        {
            var share = Matters.Of(rock).Share(force.Kind);
            var works = force.Power * share;

            if (works < 0.02f)
            {
                return null;
            }

            out_ = out_.Normalized;
            // What was cracked there before gives sooner.
            Chip old = null;

            foreach (var near in Near(at, 0.1f))
            {
                if (!near.Broken && (near.At - at).Length < Math.Max(0.3f, near.Radius))
                {
                    old = near;
                }
            }

            var spent = works + (old?.Spent ?? 0);
            var chip = old ?? new Chip { At = at, Out = out_, Of = rock };
            chip.Spent = spent;
            chip.Day = day;
            chip.Seed = (int)(at.X * 97) * 31 + (int)(at.Z * 89) * 17 + (int)(at.Y * 83) + all.Count * 7;
            var hard = Matters.Of(rock).Hard;

            if (force.Kind == ImpactKind.Cut)
            {
                // A blade leaves a slit along its edge.
                var along = V3.Cross(out_, force.Plane);
                chip.Along = along.Length > 0.1f ? along.Normalized : new V3(0, 1, 0);
                chip.Long = Math.Max(0.4f, Math.Min(4.5f, force.Radius * 1.1f));
                chip.Depth = Math.Min(0.8f, (float)Math.Sqrt(spent / (hard * chip.Long * 7.2f)));
                chip.Radius = Math.Max(0.05f, chip.Depth * 0.65f);
            }
            else
            {
                var slim = force.Kind == ImpactKind.Blow ? 0.24f : force.Kind == ImpactKind.Lightning ? 0.55f : 0.46f;
                // A hollow of width r and depth slim·r holds π/2·slim·r³.
                chip.Radius = Math.Min(Math.Min(6, Math.Max(0.4f, force.Radius)), (float)Math.Pow(spent / (hard * Math.PI / 2 * slim), 1 / 3.0));
                chip.Long = chip.Radius * (1 + 0.5f * ((chip.Seed & 15) / 15f));
                chip.Depth = chip.Radius * slim;
                var way = force.Dir - out_ * V3.Dot(force.Dir, out_);
                chip.Along = way.Length > 0.25f ? way.Normalized : new V3(0, 1, 0);
            }

            if (spent < Least(rock) || chip.Depth < 0.025f)
            {
                chip.Depth = 0;
                chip.Radius = Math.Max(0.25f, chip.Radius);
            }

            if (old == null)
            {
                Put(chip);
            }

            return chip;
        }

        void Put(Chip chip)
        {
            if (all.Count >= Most)
            {
                Take(all[0]);
            }

            all.Add(chip);
            var r = chip.Reach + 2;

            for (var z = (int)Math.Floor((chip.At.Z - r) / Cell); z <= (int)Math.Floor((chip.At.Z + r) / Cell); z++)
            {
                for (var x = (int)Math.Floor((chip.At.X - r) / Cell); x <= (int)Math.Floor((chip.At.X + r) / Cell); x++)
                {
                    if (!cells.TryGetValue(Key(x, z), out var list))
                    {
                        cells[Key(x, z)] = list = new List<Chip>();
                    }

                    list.Add(chip);
                }
            }
        }

        void Take(Chip chip)
        {
            all.Remove(chip);

            foreach (var list in cells.Values)
            {
                list.Remove(chip);
            }
        }

        readonly List<Chip> over = new List<Chip>();

        /// <summary>The broken and cracked places that reach into a square of the land, the oldest first. The list is used again by the next asking.</summary>
        public List<Chip> Over(float x, float z, float side)
        {
            over.Clear();

            if (all.Count == 0)
            {
                return over;
            }

            foreach (var chip in all)
            {
                var r = chip.Reach;

                if (chip.At.X > x - r && chip.At.X < x + side + r && chip.At.Z > z - r && chip.At.Z < z + side + r)
                {
                    over.Add(chip);
                }
            }

            return over;
        }

        readonly List<Chip> found = new List<Chip>();

        /// <summary>The broken places whose reach comes within so many metres of a place, the oldest first. The list is used again by the next asking.</summary>
        public List<Chip> Near(V3 at, float radius)
        {
            found.Clear();

            if (all.Count == 0)
            {
                return found;
            }

            for (var z = (int)Math.Floor((at.Z - radius) / Cell); z <= (int)Math.Floor((at.Z + radius) / Cell); z++)
            {
                for (var x = (int)Math.Floor((at.X - radius) / Cell); x <= (int)Math.Floor((at.X + radius) / Cell); x++)
                {
                    if (!cells.TryGetValue(Key(x, z), out var list))
                    {
                        continue;
                    }

                    foreach (var chip in list)
                    {
                        if ((chip.At - at).Length < chip.Reach + radius && !found.Contains(chip))
                        {
                            found.Add(chip);
                        }
                    }
                }
            }

            if (found.Count > 1)
            {
                found.Sort((a, b) => all.IndexOf(a).CompareTo(all.IndexOf(b)));
            }

            return found;
        }

        /// <summary>How much lower the ground is at a place for what was broken out of it (0 or less); walls, which are not stood upon, are left out.</summary>
        public float Drop(float x, float z, float land)
        {
            if (all.Count == 0)
            {
                return 0;
            }

            var low = land;
            cells.TryGetValue(Key((int)Math.Floor(x / Cell), (int)Math.Floor(z / Cell)), out var list);

            for (var i = 0; list != null && i < list.Count; i++)
            {
                var chip = list[i];

                if (!chip.Broken || chip.Out.Y < 0.35f || Math.Abs(x - chip.At.X) > chip.Reach || Math.Abs(z - chip.At.Z) > chip.Reach)
                {
                    continue;
                }

                foreach (var faces in chip.Cutters)
                {
                    var to = float.MinValue;

                    foreach (var face in faces)
                    {
                        var before = V3.Dot(face.N, new V3(x, low, z) - chip.At) + face.D;

                        if (before <= 0 || face.N.Y < 0.05f)
                        {
                            to = low;
                            break;
                        }

                        to = Math.Max(to, low - before / face.N.Y);
                    }

                    low = Math.Min(low, to);
                }
            }

            return low - land;
        }

        /// <summary>Two months on, and nobody near to see it: the break has weathered to the colour of the wall and is forgotten. Tells where.</summary>
        public List<Chip> Forget(int day, Func<float, float, bool> seen)
        {
            var gone = all.FindAll(c => day - c.Day > (c.Broken ? 60 : 20) && !seen(c.At.X, c.At.Z));
            gone.ForEach(Take);

            return gone;
        }

        public void Clear()
        {
            all.Clear();
            cells.Clear();
        }

        static string N(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        public string Save()
        {
            var text = new StringBuilder();

            foreach (var c in all)
            {
                text.Append(string.Join(",", N(c.At.X), N(c.At.Y), N(c.At.Z), N(c.Out.X), N(c.Out.Y), N(c.Out.Z), N(c.Along.X), N(c.Along.Y), N(c.Along.Z), N(c.Radius), N(c.Long), N(c.Depth), N(c.Spent), c.Seed, c.Day, (int)c.Of)).Append('|');
            }

            return text.ToString();
        }

        public void Load(string saved)
        {
            Clear();
            float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

            foreach (var one in (saved ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var v = one.Split(',');
                Put(new Chip
                {
                    At = new V3(F(v[0]), F(v[1]), F(v[2])), Out = new V3(F(v[3]), F(v[4]), F(v[5])), Along = new V3(F(v[6]), F(v[7]), F(v[8])),
                    Radius = F(v[9]), Long = F(v[10]), Depth = F(v[11]), Spent = F(v[12]), Seed = int.Parse(v[13]), Day = int.Parse(v[14]), Of = (Matter)int.Parse(v[15]),
                });
            }
        }
    }

    /// <summary>A corner of a flat piece of the ground's face, with what the drawing needs to know there.</summary>
    public struct FaceCorner
    {
        public V3 At, Lies;
        /// <summary>How deep it was pushed in, and the state of the ground.</summary>
        public float Deep, Burnt, Wet, Frozen, Trodden, Crack;
        /// <summary>How far the ground is opened there, and how much of the square's second bed it is.</summary>
        public float Open, Second;

        public static FaceCorner Between(in FaceCorner a, in FaceCorner b, float t)
        {
            float L(float p, float q) => p + (q - p) * t;

            return new FaceCorner
            {
                At = V3.Lerp(a.At, b.At, t), Lies = V3.Lerp(a.Lies, b.Lies, t), Deep = L(a.Deep, b.Deep), Burnt = L(a.Burnt, b.Burnt), Wet = L(a.Wet, b.Wet),
                Frozen = L(a.Frozen, b.Frozen), Trodden = L(a.Trodden, b.Trodden), Crack = L(a.Crack, b.Crack), Open = L(a.Open, b.Open), Second = L(a.Second, b.Second),
            };
        }
    }

    /// <summary>A flat piece of the ground's face with straight sides, none of them bent inward.</summary>
    public sealed class FacePiece
    {
        public List<FaceCorner> Ring = new List<FaceCorner>();
        /// <summary>It is a face of a break, in this rock.</summary>
        public bool Fresh;
        public Matter Of;
    }

    /// <summary>
    /// Breaks the face of a rock exactly along the flat faces of its chips: every triangle is cut by their planes and what stood
    /// before them is pushed in, so the break has sharp edges and a few dozen faces, however coarse the wall is.
    /// </summary>
    public static class FaceCut
    {
        const float Hair = 1e-4f, Least = 1e-10f;

        public static void Break(List<FacePiece> pieces, Chip chip, V3 origin)
        {
            var at = chip.At - origin;

            foreach (var faces in chip.Cutters)
            {
                var count = pieces.Count;

                for (var i = 0; i < count; i++)
                {
                    Break(pieces, i, faces, at, chip);
                }

                pieces.RemoveAll(p => p.Ring.Count < 3);
            }
        }

        static void Break(List<FacePiece> pieces, int number, Facet[] faces, V3 at, Chip chip)
        {
            var piece = pieces[number];
            var ring = piece.Ring;

            // Most pieces are nowhere near: all of such a one lies behind some face.
            foreach (var face in faces)
            {
                var any = false;

                foreach (var corner in ring)
                {
                    any |= V3.Dot(face.N, corner.At - at) + face.D > 0;
                }

                if (!any)
                {
                    return;
                }
            }

            var inside = ring;

            foreach (var face in faces)
            {
                inside = Keep(inside, at, face.N, face.D);

                if (inside.Count < 3)
                {
                    return;
                }
            }

            if (Area(inside) < Least)
            {
                return;
            }

            // What is left of it outside the break.
            var rest = ring;

            foreach (var face in faces)
            {
                var beyond = Keep(rest, at, face.N * -1, -face.D);

                if (beyond.Count > 2 && Area(beyond) > Least)
                {
                    pieces.Add(new FacePiece { Ring = beyond, Fresh = piece.Fresh, Of = piece.Of });
                }

                rest = Keep(rest, at, face.N, face.D);
            }

            // And what was before each of its faces, pushed in on to it.
            for (var k = 0; k < faces.Length; k++)
            {
                var mine = faces[k];
                var part = inside;

                for (var j = 0; j < faces.Length && part.Count > 2; j++)
                {
                    if (j < k)
                    {
                        part = Keep(part, at, faces[j].N - mine.N, faces[j].D - mine.D);
                    }
                    else if (j > k)
                    {
                        // The same measure as the other face asks for, turned round: both then get the same corners.
                        part = Keep(part, at, mine.N - faces[j].N, mine.D - faces[j].D, -1);
                    }
                }

                if (part.Count < 3 || Area(part) < Least)
                {
                    continue;
                }

                var pushed = new FacePiece { Fresh = true, Of = chip.Of };

                foreach (var corner in part)
                {
                    var c = corner;
                    var by = Math.Max(0, V3.Dot(mine.N, c.At - at) + mine.D);
                    c.At -= chip.Out * by;
                    c.Deep += by;
                    c.Lies = mine.Lies;
                    pushed.Ring.Add(c);
                }

                pieces.Add(pushed);
            }

            // This one has gone to pieces.
            piece.Ring = new List<FaceCorner>();
        }

        /// <summary>The part of a piece where the measure, n·(place − at) + d, is not below nothing (`turn` −1: not above it).</summary>
        static List<FaceCorner> Keep(List<FaceCorner> ring, V3 at, V3 n, float d, float turn = 1)
        {
            var kept = new List<FaceCorner>(ring.Count + 2);

            if (ring.Count < 3)
            {
                return kept;
            }

            var a = ring[ring.Count - 1];
            var va = turn * (V3.Dot(n, a.At - at) + d);

            foreach (var b in ring)
            {
                var vb = turn * (V3.Dot(n, b.At - at) + d);

                if (va >= 0 != vb >= 0 && Math.Abs(va - vb) > 1e-9f)
                {
                    // From the same end for both pieces that share this side: the new corner is then the same to the last bit.
                    var turned = b.At.X < a.At.X || b.At.X == a.At.X && (b.At.Y < a.At.Y || b.At.Y == a.At.Y && b.At.Z < a.At.Z);
                    kept.Add(turned ? FaceCorner.Between(b, a, vb / (vb - va)) : FaceCorner.Between(a, b, va / (va - vb)));
                }

                if (vb >= 0)
                {
                    kept.Add(b);
                }

                a = b;
                va = vb;
            }

            return kept;
        }

        static float Area(List<FaceCorner> ring)
        {
            var sum = new V3(0, 0, 0);

            for (var i = 1; i + 1 < ring.Count; i++)
            {
                sum += V3.Cross(ring[i].At - ring[0].At, ring[i + 1].At - ring[0].At);
            }

            return sum.Length * 0.5f;
        }

        /// <summary>Where a corner of one piece lies on a side of another, that side gets the corner too: else light would come through between them.</summary>
        public static void Mend(List<FacePiece> pieces)
        {
            var all = new List<V3>();

            foreach (var piece in pieces)
            {
                foreach (var corner in piece.Ring)
                {
                    all.Add(corner.At);
                }
            }

            all.Sort((p, q) => p.X.CompareTo(q.X));
            var xs = new float[all.Count];

            for (var i = 0; i < xs.Length; i++)
            {
                xs[i] = all[i].X;
            }

            var on = new List<(float t, V3 at)>();

            foreach (var piece in pieces)
            {
                List<FaceCorner> ring = null;

                for (var i = 0; i < piece.Ring.Count; i++)
                {
                    var a = piece.Ring[i];
                    var b = piece.Ring[(i + 1) % piece.Ring.Count];
                    var side = b.At - a.At;
                    var length = side.Length;
                    ring?.Add(a);

                    if (length < 2e-3f)
                    {
                        continue;
                    }

                    on.Clear();
                    float low = Math.Min(a.At.X, b.At.X) - Hair * 5, high = Math.Max(a.At.X, b.At.X) + Hair * 5;
                    var k = Array.BinarySearch(xs, low);

                    for (k = k < 0 ? ~k : k; k < xs.Length && xs[k] <= high; k++)
                    {
                        var off = all[k] - a.At;
                        var t = V3.Dot(off, side) / (length * length);

                        if (t * length < 5e-4f || (1 - t) * length < 5e-4f || (off - side * t).Length > Hair * 5)
                        {
                            continue;
                        }

                        on.Add((t, all[k]));
                    }

                    if (on.Count == 0)
                    {
                        continue;
                    }

                    if (ring == null)
                    {
                        ring = new List<FaceCorner>(piece.Ring.GetRange(0, i + 1));
                    }

                    on.Sort((p, q) => p.t.CompareTo(q.t));
                    var last = -1f;

                    foreach (var (t, at) in on)
                    {
                        if (t - last < 2e-4f / length)
                        {
                            continue;
                        }

                        var c = FaceCorner.Between(a, b, t);
                        c.At = at;
                        ring.Add(c);
                        last = t;
                    }
                }

                if (ring != null)
                {
                    piece.Ring = ring;
                }
            }
        }
    }
}
