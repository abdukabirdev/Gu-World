using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>A mesh as plain lists, a list of triangles for each of its materials.</summary>
    public sealed class CutMesh
    {
        public readonly List<V3> At = new List<V3>();
        public readonly List<V3> Normal = new List<V3>();
        public readonly List<Vec2> Uv = new List<Vec2>();
        /// <summary>Four numbers a vertex.</summary>
        public readonly List<float> Colour = new List<float>();
        /// <summary>
        /// Two more sets of four numbers a vertex, for boughs painted on cards: where the middle of its stem is, and the way
        /// along it. The leaves' shader sets the corners of such a card by them, so a piece that lost them has its boughs
        /// pulled out into long shards. Empty when the mesh has none (<see cref="Stemmed"/>).
        /// </summary>
        public readonly List<float> Stem = new List<float>(), Way = new List<float>();
        /// <summary>Whether it has those two sets.</summary>
        public readonly bool Stemmed;
        public List<int>[] Parts;
        /// <summary>Of a tree: the limb each vertex belongs to, -1 the trunk (<see cref="TreeCut.Own"/>); null where nobody asked.</summary>
        public List<int> Owner;
        /// <summary>Which of its parts is the faces of the cuts made in it: another cut lays its own there too. -1: it is whole yet.</summary>
        public int Faces = -1;

        /// <summary>One more part, empty; its number.</summary>
        public int Another()
        {
            Array.Resize(ref Parts, Parts.Length + 1);
            Parts[Parts.Length - 1] = new List<int>();

            return Parts.Length - 1;
        }

        public CutMesh(int parts, bool stemmed = false)
        {
            Stemmed = stemmed;
            Parts = new List<int>[parts];

            for (var i = 0; i < parts; i++)
            {
                Parts[i] = new List<int>();
            }
        }

        public int Add(V3 at, V3 normal, Vec2 uv, float r, float g, float b, float a)
        {
            At.Add(at);
            Normal.Add(normal);
            Uv.Add(uv);
            Colour.Add(r);
            Colour.Add(g);
            Colour.Add(b);
            Colour.Add(a);
            Owner?.Add(-1);

            if (Stemmed)
            {
                for (var k = 0; k < 4; k++)
                {
                    Stem.Add(0);
                    Way.Add(0);
                }
            }

            return At.Count - 1;
        }

        /// <summary>The stem and the way of a vertex: four numbers each.</summary>
        public void Stems(int v, float[] stem, float[] way)
        {
            for (var k = 0; k < 4 && Stemmed; k++)
            {
                Stem[v * 4 + k] = stem[k];
                Way[v * 4 + k] = way[k];
            }
        }

        public int Copy(CutMesh from, int v)
        {
            var made = Add(from.At[v], from.Normal[v], from.Uv[v], from.Colour[v * 4], from.Colour[v * 4 + 1], from.Colour[v * 4 + 2], from.Colour[v * 4 + 3]);

            for (var k = 0; k < 4 && Stemmed && from.Stemmed; k++)
            {
                Stem[made * 4 + k] = from.Stem[v * 4 + k];
                Way[made * 4 + k] = from.Way[v * 4 + k];
            }

            if (Owner != null && from.Owner != null)
            {
                Owner[made] = from.Owner[v];
            }

            return made;
        }

        /// <summary>Another mesh of the same parts joins this one.</summary>
        public void Append(CutMesh other)
        {
            var map = new int[other.At.Count];

            for (var v = 0; v < map.Length; v++)
            {
                map[v] = Copy(other, v);
            }

            for (var p = 0; p < other.Parts.Length && p < Parts.Length; p++)
            {
                foreach (var v in other.Parts[p])
                {
                    Parts[p].Add(map[v]);
                }
            }
        }

        /// <summary>
        /// The vertex where the edge between two others meets the plane, by their distances from it. The edge is
        /// always walked from the same end, whichever triangle asks, so both its triangles get the very same point.
        /// </summary>
        public int Between(CutMesh from, int a, int b, float sideA, float sideB)
        {
            var p = from.At[a];
            var q = from.At[b];

            if (p.X > q.X || p.X == q.X && (p.Y > q.Y || p.Y == q.Y && p.Z > q.Z))
            {
                (a, b) = (b, a);
                (sideA, sideB) = (sideB, sideA);
            }

            var t = sideA / (sideA - sideB);
            var n = V3.Lerp(from.Normal[a], from.Normal[b], t);
            float C(int k) => from.Colour[a * 4 + k] + (from.Colour[b * 4 + k] - from.Colour[a * 4 + k]) * t;

            var made = Add(V3.Lerp(from.At[a], from.At[b], t), n.Length > 1e-5f ? n.Normalized : from.Normal[a],
                new Vec2(from.Uv[a].X + (from.Uv[b].X - from.Uv[a].X) * t, from.Uv[a].Z + (from.Uv[b].Z - from.Uv[a].Z) * t), C(0), C(1), C(2), C(3));

            for (var k = 0; k < 4 && Stemmed && from.Stemmed; k++)
            {
                Stem[made * 4 + k] = from.Stem[a * 4 + k] + (from.Stem[b * 4 + k] - from.Stem[a * 4 + k]) * t;
                Way[made * 4 + k] = from.Way[a * 4 + k] + (from.Way[b * 4 + k] - from.Way[a * 4 + k]) * t;
            }

            if (Owner != null && from.Owner != null)
            {
                Owner[made] = from.Owner[a];
            }

            return made;
        }

        public int Triangles
        {
            get
            {
                var n = 0;

                foreach (var part in Parts)
                {
                    n += part.Count / 3;
                }

                return n;
            }
        }

        /// <summary>The volume the triangles of a part enclose (right for a closed one).</summary>
        public float Volume(params int[] parts)
        {
            var v = 0.0;

            foreach (var p in parts)
            {
                var t = Parts[p];

                for (var i = 0; i < t.Count; i += 3)
                {
                    v += V3.Dot(At[t[i]], V3.Cross(At[t[i + 1]], At[t[i + 2]])) / 6.0;
                }
            }

            return (float)Math.Abs(v);
        }
    }

    /// <summary>
    /// Cuts a mesh in two by a plane, and closes the wound: on a trunk the cut shows its rings, on a stone its
    /// inside. The solid parts are split along the plane; cards of foliage are not torn, each goes whole to the
    /// side its middle is on. Works on any tree or stone of the game, grown or modelled, at the height and slant it was hit.
    /// </summary>
    public static class MeshCut
    {
        /// <summary>Loose ends of the wound's edge (a model that was not quite closed) are joined if they are nearer than this share of the wound.</summary>
        const float Joins = 0.35f;

        /// <param name="card">For each part: true for cards of foliage.</param>
        /// <param name="every">Close every ring, those inside another too (stones; in a tree they are limbs' roots inside the trunk).</param>
        /// <param name="limbs">Of a tree: the side each of its limbs goes to whole (above 0: with the upper piece), instead of being cut by the plane; 0: it is cut.</param>
        /// <param name="into">The part the faces of this cut go into, whatever part the others have; -1: with the others.</param>
        /// <param name="foliage">The side all the foliage goes to, wherever it is (above 0: with the upper piece); 0: each card by its own place.</param>
        /// <param name="wave">How far the cut strays from the plane at a place: wood that splits follows its grain. Null: a straight cut.</param>
        /// <returns>The piece the normal points away from (the stump), the piece it points into, and how thick the biggest cut is. Each has one more part than the mesh (unless that has been cut before): the cut itself, last.</returns>
        public static (CutMesh below, CutMesh above, float radius) Cut(CutMesh mesh, V3 at, V3 normal, bool[] card = null, bool every = false, float[] limbs = null, int into = -1, float foliage = 0, Func<V3, float> wave = null)
        {
            normal = normal.Normalized;
            var parts = mesh.Parts.Length;
            var faces = into >= 0 ? into : mesh.Faces >= 0 ? mesh.Faces : parts;
            var known = into >= 0 ? mesh.Faces : faces;
            var below = new CutMesh(Math.Max(parts, faces + 1), mesh.Stemmed) { Faces = known, Owner = mesh.Owner != null ? new List<int>() : null };
            var above = new CutMesh(Math.Max(parts, faces + 1), mesh.Stemmed) { Faces = known, Owner = mesh.Owner != null ? new List<int>() : null };
            var side = new float[mesh.At.Count];
            var toBelow = new int[mesh.At.Count];
            var toAbove = new int[mesh.At.Count];

            for (var i = 0; i < side.Length; i++)
            {
                side[i] = limbs != null && mesh.Owner != null && mesh.Owner[i] >= 0 && mesh.Owner[i] < limbs.Length && limbs[mesh.Owner[i]] != 0 ? limbs[mesh.Owner[i]] : V3.Dot(mesh.At[i] - at, normal) + (wave != null ? wave(mesh.At[i]) : 0);

                // A point on the plane itself is moved off it, so that no triangle is cut into slivers.
                if (Math.Abs(side[i]) < 1e-5f)
                {
                    side[i] = 1e-5f;
                }

                toBelow[i] = toAbove[i] = -1;
            }

            var edges = new List<(V3 a, V3 b)>();

            for (var p = 0; p < parts; p++)
            {
                var t = mesh.Parts[p];

                if (card != null && p < card.Length && card[p])
                {
                    if (foliage != 0)
                    {
                        foreach (var v in t)
                        {
                            (foliage > 0 ? above : below).Parts[p].Add(Map(mesh, foliage > 0 ? above : below, foliage > 0 ? toAbove : toBelow, v));
                        }

                        continue;
                    }

                    Cards(mesh, t, side, below, above, toBelow, toAbove, p);

                    continue;
                }

                for (var i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2];
                    var up = (side[a] > 0 ? 1 : 0) + (side[b] > 0 ? 1 : 0) + (side[c] > 0 ? 1 : 0);

                    if (up == 0 || up == 3)
                    {
                        var piece = up == 0 ? below : above;
                        var map = up == 0 ? toBelow : toAbove;
                        piece.Parts[p].Add(Map(mesh, piece, map, a));
                        piece.Parts[p].Add(Map(mesh, piece, map, b));
                        piece.Parts[p].Add(Map(mesh, piece, map, c));

                        continue;
                    }

                    // Turn it so that a is alone on its side.
                    var lone = up == 1;

                    while (side[a] > 0 != lone)
                    {
                        var x = a;
                        a = b;
                        b = c;
                        c = x;
                    }

                    var one = lone ? above : below;
                    var two = lone ? below : above;
                    var mapOne = lone ? toAbove : toBelow;
                    var mapTwo = lone ? toBelow : toAbove;
                    int ab1 = one.Between(mesh, a, b, side[a], side[b]), ac1 = one.Between(mesh, a, c, side[a], side[c]);
                    one.Parts[p].AddRange(new[] { Map(mesh, one, mapOne, a), ab1, ac1 });
                    int ab2 = two.Between(mesh, a, b, side[a], side[b]), ac2 = two.Between(mesh, a, c, side[a], side[c]);
                    int b2 = Map(mesh, two, mapTwo, b), c2 = Map(mesh, two, mapTwo, c);
                    two.Parts[p].AddRange(new[] { ab2, b2, c2, ab2, c2, ac2 });
                    // The wound's edge, running the same way round for every triangle: the solid lies to one side of it.
                    edges.Add(lone ? (one.At[ab1], one.At[ac1]) : (one.At[ac1], one.At[ab1]));
                }
            }

            var radius = Close(edges, normal, below, above, faces, every);

            return (below, above, radius);
        }

        static int Map(CutMesh from, CutMesh into, int[] map, int v) => map[v] >= 0 ? map[v] : map[v] = into.Copy(from, v);

        /// <summary>Cards that share corners go together, to the side their middle is on.</summary>
        static void Cards(CutMesh mesh, List<int> t, float[] side, CutMesh below, CutMesh above, int[] toBelow, int[] toAbove, int part)
        {
            var root = new Dictionary<int, int>();

            int Find(int v)
            {
                if (!root.TryGetValue(v, out var r))
                {
                    root[v] = v;

                    return v;
                }

                while (root[r] != r)
                {
                    r = root[r];
                }

                return root[v] = r;
            }

            for (var i = 0; i < t.Count; i += 3)
            {
                var a = Find(t[i]);
                root[Find(t[i + 1])] = a;
                root[Find(t[i + 2])] = a;
            }

            var middle = new Dictionary<int, (float sum, int n)>();

            foreach (var v in new List<int>(root.Keys))
            {
                var r = Find(v);
                middle.TryGetValue(r, out var m);
                middle[r] = (m.sum + side[v], m.n + 1);
            }

            for (var i = 0; i < t.Count; i++)
            {
                var up = middle[Find(t[i - i % 3])].sum > 0;
                (up ? above : below).Parts[part].Add(Map(mesh, up ? above : below, up ? toAbove : toBelow, t[i]));
            }
        }

        /// <summary>Joins the wound's edges into rings and lays a face over each on both pieces.</summary>
        static float Close(List<(V3 a, V3 b)> edges, V3 normal, CutMesh below, CutMesh above, int part, bool every)
        {
            var corners = new List<V3>();
            var known = new Dictionary<(float, float, float), int>();

            int Corner(V3 p)
            {
                var k = (p.X, p.Y, p.Z);

                if (!known.TryGetValue(k, out var i))
                {
                    known[k] = i = corners.Count;
                    corners.Add(p);
                }

                return i;
            }

            var next = new Dictionary<int, List<int>>();
            var into = new Dictionary<int, int>();

            foreach (var (a, b) in edges)
            {
                int i = Corner(a), j = Corner(b);

                if (i == j)
                {
                    continue;
                }

                if (!next.TryGetValue(i, out var list))
                {
                    next[i] = list = new List<int>(1);
                }

                list.Add(j);
                into.TryGetValue(j, out var n);
                into[j] = n + 1;
            }

            // The plane's own axes.
            var u = V3.Cross(normal, Math.Abs(normal.Y) < 0.9f ? new V3(0, 1, 0) : new V3(1, 0, 0)).Normalized;
            var w = V3.Cross(normal, u);
            var rings = new List<(List<int> ring, float area, V3 centre)>();
            // Open runs first (from a point nothing leads into), then the closed ones.
            var starts = new List<int>();

            foreach (var i in next.Keys)
            {
                into.TryGetValue(i, out var n);

                if (next[i].Count > n)
                {
                    starts.Add(i);
                }
            }

            starts.AddRange(next.Keys);
            var open = new List<List<int>>();

            foreach (var start in starts)
            {
                while (next.TryGetValue(start, out var first) && first.Count > 0)
                {
                    var run = new List<int> { start };
                    var placed = new Dictionary<int, int> { [start] = 0 };
                    var here = start;

                    while (next.TryGetValue(here, out var list) && list.Count > 0)
                    {
                        var to = list[list.Count - 1];
                        list.RemoveAt(list.Count - 1);
                        here = to;

                        // Back where it has been: a ring is closed, the run goes on from there.
                        if (placed.TryGetValue(to, out var from))
                        {
                            Ring(run.GetRange(from, run.Count - from));

                            for (var k = from + 1; k < run.Count; k++)
                            {
                                placed.Remove(run[k]);
                            }

                            run.RemoveRange(from + 1, run.Count - from - 1);

                            continue;
                        }

                        placed[to] = run.Count;
                        run.Add(to);
                    }

                    if (run.Count > 1)
                    {
                        open.Add(run);
                    }
                }
            }

            // Loose runs are joined end to start, the nearest first.
            while (open.Count > 0)
            {
                var run = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);

                for (; ; )
                {
                    var length = 0f;

                    for (var k = 1; k < run.Count; k++)
                    {
                        length += (corners[run[k]] - corners[run[k - 1]]).Length;
                    }

                    var best = -1;
                    var gap = (corners[run[0]] - corners[run[run.Count - 1]]).Length;

                    for (var k = 0; k < open.Count; k++)
                    {
                        var d = (corners[open[k][0]] - corners[run[run.Count - 1]]).Length;

                        if (d < gap && d < length * Joins)
                        {
                            gap = d;
                            best = k;
                        }
                    }

                    if (best < 0)
                    {
                        break;
                    }

                    run.AddRange(open[best]);
                    open.RemoveAt(best);
                }

                Ring(run);
            }

            void Ring(List<int> ring)
            {
                if (ring.Count < 3)
                {
                    return;
                }

                var centre = new V3(0, 0, 0);

                foreach (var i in ring)
                {
                    centre += corners[i];
                }

                centre *= 1f / ring.Count;
                var area = 0f;

                for (var i = 0; i < ring.Count; i++)
                {
                    var p = corners[ring[i]] - centre;
                    var q = corners[ring[(i + 1) % ring.Count]] - centre;
                    area += (V3.Dot(p, u) * V3.Dot(q, w) - V3.Dot(p, w) * V3.Dot(q, u)) * 0.5f;
                }

                rings.Add((ring, area, centre));
            }

            rings.Sort((a, b) => Math.Abs(b.area).CompareTo(Math.Abs(a.area)));
            var laid = new List<(List<int> ring, V3 centre)>();
            var biggest = 0f;

            foreach (var (ring, area, centre) in rings)
            {
                // A limb's root sunk in the trunk makes a ring inside the trunk's own: it is covered already.
                var inside = false;

                foreach (var other in laid)
                {
                    if (!every && Inside(centre, other.ring, corners, u, w))
                    {
                        inside = true;
                        break;
                    }
                }

                if (inside)
                {
                    continue;
                }

                laid.Add((ring, centre));
                var radius = (float)Math.Sqrt(Math.Abs(area) / Math.PI);
                biggest = Math.Max(biggest, radius);
                Face(below, part, ring, corners, centre, normal, u, w, radius, area, false);
                Face(above, part, ring, corners, centre, normal * -1, u, w, radius, area, true);
            }

            return biggest;
        }

        static bool Inside(V3 p, List<int> ring, List<V3> corners, V3 u, V3 w)
        {
            float x = V3.Dot(p, u), y = V3.Dot(p, w);
            var inside = false;

            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                float xi = V3.Dot(corners[ring[i]], u), yi = V3.Dot(corners[ring[i]], w), xj = V3.Dot(corners[ring[j]], u), yj = V3.Dot(corners[ring[j]], w);

                if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>
        /// Where a point of a cut lies on the picture of its rings, whose bark is at the rim. A trunk is not round: its buttresses
        /// and corners reach past the circle of its section, and would show nothing but the black of that bark; they are drawn in.
        /// </summary>
        public static Vec2 Rings(float x, float y, float radius)
        {
            var wide = Math.Max(1e-3f, radius * 1.12f);
            var far = (float)Math.Sqrt(x * x + y * y) / wide;
            var k = (far > 0.86f ? 0.86f / far : 1) * 0.5f / wide;

            return new Vec2(0.5f + x * k, 0.5f + y * k);
        }

        /// <summary>A face over a ring: cut into triangles by its ears, so that buttressed trunks and lying ends close well too. The rings of the wood run round its middle.</summary>
        static void Face(CutMesh mesh, int part, List<int> ring, List<V3> corners, V3 centre, V3 normal, V3 u, V3 w, float radius, float area, bool turned)
        {
            var points = new List<Vec2>();
            var first = mesh.At.Count;

            foreach (var i in ring)
            {
                var p = corners[i] - centre;
                float x = V3.Dot(p, u), y = V3.Dot(p, w);
                points.Add(new Vec2(x, y));
                mesh.Add(corners[i], normal, Rings(x, y, radius), 0, 1, 0, 0.5f);
            }

            var left = new List<int>();

            for (var i = 0; i < ring.Count; i++)
            {
                left.Add(area > 0 ? i : ring.Count - 1 - i);
            }

            float Turn(int a, int b, int c) => (points[b].X - points[a].X) * (points[c].Z - points[a].Z) - (points[b].Z - points[a].Z) * (points[c].X - points[a].X);

            var tries = 0;

            while (left.Count > 2 && tries < left.Count)
            {
                var found = false;

                for (var i = 0; i < left.Count; i++)
                {
                    int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];

                    if (Turn(a, b, c) <= 1e-12f && tries == 0)
                    {
                        continue;
                    }

                    var clear = true;

                    if (tries == 0)
                    {
                        foreach (var d in left)
                        {
                            if (d != a && d != b && d != c && Turn(a, b, d) >= 0 && Turn(b, c, d) >= 0 && Turn(c, a, d) >= 0)
                            {
                                clear = false;
                                break;
                            }
                        }
                    }

                    if (!clear)
                    {
                        continue;
                    }

                    // The ring is walked so that its triangles look along the plane's normal; the other piece's face looks the other way.
                    mesh.Parts[part].AddRange(turned ? new[] { first + a, first + c, first + b } : new[] { first + a, first + b, first + c });
                    left.RemoveAt(i);
                    found = true;
                    break;
                }

                // Nothing but folds left (a self-crossing ring): take them as they come.
                tries = found ? 0 : tries + 1;
            }
        }

        // ------------------------------------------------------------------ Stones

        /// <summary>
        /// A stone broken where it was struck: planes through the point, turned at random but never too close
        /// to one another, cut it again and again until the pieces are as many as asked. Small dust is left out.
        /// </summary>
        public static List<CutMesh> Break(CutMesh stone, V3 at, V3 dir, int pieces, int seed)
        {
            var random = new Random(seed);
            var done = new List<CutMesh>();
            var whole = Volume(stone);
            var list = new List<CutMesh> { stone };
            var tries = 0;

            while (list.Count < pieces && tries++ < pieces * 3)
            {
                // The biggest piece is next.
                var big = 0;
                var most = -1f;

                for (var i = 0; i < list.Count; i++)
                {
                    var v = Volume(list[i]);

                    if (v > most)
                    {
                        most = v;
                        big = i;
                    }
                }

                var piece = list[big];
                var (low, high) = Box(piece);
                var centre = (low + high) * 0.5f;
                // First splits run through the blow, later ones through the piece's middle.
                var share = list.Count < 3 ? 0.35f : 0.85f;
                var through = V3.Lerp(at, centre, share) + new V3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * ((high - low).Length * 0.12f);
                var turn = new V3((float)random.NextDouble() * 2 - 1, (float)random.NextDouble() * 2 - 1, (float)random.NextDouble() * 2 - 1);
                // Across the longest side, so that the pieces come out lumps and not slabs.
                var size = high - low;
                var longest = size.X >= size.Y && size.X >= size.Z ? new V3(1, 0, 0) : size.Y >= size.Z ? new V3(0, 1, 0) : new V3(0, 0, 1);
                var (one, two, _) = Cut(piece, through, (longest + turn * 0.55f).Normalized, null, true);
                Merge(one);
                Merge(two);

                if (Volume(one) < whole * 0.012f || Volume(two) < whole * 0.012f)
                {
                    continue;
                }

                list.RemoveAt(big);
                list.Add(one);
                list.Add(two);
            }

            done.AddRange(list);

            return done;
        }

        /// <summary>The cut's part is folded into the inside's: a stone has two materials however often it is cut.</summary>
        static void Merge(CutMesh mesh)
        {
            if (mesh.Parts.Length <= 2)
            {
                return;
            }

            for (var p = 2; p < mesh.Parts.Length; p++)
            {
                mesh.Parts[1].AddRange(mesh.Parts[p]);
            }

            mesh.Parts = new[] { mesh.Parts[0], mesh.Parts[1] };
            mesh.Faces = -1;
        }

        static float Volume(CutMesh mesh)
        {
            var parts = new int[mesh.Parts.Length];

            for (var i = 0; i < parts.Length; i++)
            {
                parts[i] = i;
            }

            return mesh.Volume(parts);
        }

        public static (V3 low, V3 high) Box(CutMesh mesh)
        {
            var low = new V3(1e9f, 1e9f, 1e9f);
            var high = new V3(-1e9f, -1e9f, -1e9f);

            foreach (var part in mesh.Parts)
            {
                foreach (var v in part)
                {
                    var p = mesh.At[v];
                    low = new V3(Math.Min(low.X, p.X), Math.Min(low.Y, p.Y), Math.Min(low.Z, p.Z));
                    high = new V3(Math.Max(high.X, p.X), Math.Max(high.Y, p.Y), Math.Max(high.Z, p.Z));
                }
            }

            return (low, high);
        }
    }
}
