using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;

namespace GuWorld.Core.Living
{
    /// <summary>A limb of a tree (or its trunk) as the rules know it: a line with a thickness, in the tree's own space.</summary>
    public sealed class Limb
    {
        public V3[] Points;
        public float[] Radii;
        public float Long;
        /// <summary>The limb it grows from (-1: the trunk), and from what place along that.</summary>
        public int Parent = -1;
        public float On;

        public Limb(V3[] points, float[] radii)
        {
            Points = points;
            Radii = radii;

            for (var i = 1; i < points.Length; i++)
            {
                Long += (points[i] - points[i - 1]).Length;
            }

            Long = Math.Max(0.01f, Long);
        }

        public V3 Start => Points[0];
        public V3 Tip => Points[Points.Length - 1];
        /// <summary>How thick it is where it leaves the trunk.</summary>
        public float Radius => Radii[0];

        /// <summary>A point of it by its share of the length, how thick it is there and which way it goes.</summary>
        public V3 At(float share, out float thick, out V3 way)
        {
            var left = Math.Max(0, Math.Min(1, share)) * Long;

            for (var i = 1; i < Points.Length; i++)
            {
                var step = Points[i] - Points[i - 1];
                var length = Math.Max(1e-5f, step.Length);

                if (left <= length || i == Points.Length - 1)
                {
                    var t = Math.Min(1, left / length);
                    thick = Radii[i - 1] + (Radii[i] - Radii[i - 1]) * t;
                    way = step * (1 / length);

                    return Points[i - 1] + step * t;
                }

                left -= length;
            }

            thick = Radii[0];
            way = new V3(0, 1, 0);

            return Points[0];
        }

        public float ThickOn(float share)
        {
            At(share, out var thick, out _);

            return thick;
        }

        /// <summary>How far a point is from its line, and where along it (a share of the length) the nearest place is.</summary>
        public float Gap(V3 p, out float share)
        {
            var best = float.MaxValue;
            var gone = 0f;
            share = 0;

            for (var i = 1; i < Points.Length; i++)
            {
                var step = Points[i] - Points[i - 1];
                var length = Math.Max(1e-5f, step.Length);
                var t = Math.Max(0, Math.Min(1, V3.Dot(p - Points[i - 1], step) / (length * length)));
                var far = (p - Points[i - 1] - step * t).Length;

                if (far < best)
                {
                    best = far;
                    share = (gone + t * length) / Long;
                }

                gone += length;
            }

            return best;
        }

        /// <summary>Where it goes through a plane (a share of the length); null where it does not.</summary>
        public float? Through(V3 at, V3 normal)
        {
            var gone = 0f;

            for (var i = 1; i < Points.Length; i++)
            {
                float a = V3.Dot(Points[i - 1] - at, normal), b = V3.Dot(Points[i] - at, normal);
                var length = (Points[i] - Points[i - 1]).Length;

                if (a > 0 != b > 0)
                {
                    return (gone + length * a / (a - b)) / Long;
                }

                gone += length;
            }

            return null;
        }
    }

    /// <summary>A limb that is gone from a tree: which, and from what place on (0 at the trunk, 1 at its tip).</summary>
    public struct BoughGone
    {
        public int Number;
        public float From;
        /// <summary>Cut, not torn off.</summary>
        public bool Clean;
    }

    /// <summary>A cut in a trunk that did not go through, as the tree's own space has it.</summary>
    public struct Wedge
    {
        /// <summary>How high it is, and what share of the trunk's section is gone there.</summary>
        public float Height, Share;
        /// <summary>The way it went into the trunk, and the blade's plane.</summary>
        public V3 Way, Plane;
        /// <summary>Beaten in or burst, not cut; the number its splinters are drawn by.</summary>
        public bool Torn;
        public int Seed;
    }

    /// <summary>The make of a tree: its trunk and its limbs, in its own space (the foot at zero, Y up). Every tree of one model shares it.</summary>
    public sealed class TreeShape
    {
        public Limb Trunk;
        public readonly List<Limb> Limbs = new List<Limb>();
        public float Height, Radius;
        /// <summary>How high the lowest limb leaves the trunk.</summary>
        public float CrownBase;

        static readonly ConditionalWeakTable<TreeModel, TreeShape> known = new ConditionalWeakTable<TreeModel, TreeShape>();

        public static TreeShape Of(TreeModel model) => model == null ? null : known.GetValue(model, Make);

        static TreeShape Make(TreeModel model)
        {
            var shape = new TreeShape { Height = Math.Max(0.5f, model.Height), Radius = Math.Max(0.02f, model.TrunkRadius) };

            foreach (var limb in model.Boughs.Count > 0 ? model.Boughs : model.Climb)
            {
                if (limb.Depth > 0 && limb.Points.Length > 1)
                {
                    shape.Limbs.Add(new Limb(limb.Points, limb.Radii));
                }
            }

            // A model handed over to the engine has lost its own meshes: then the trunk is a straight pole.
            shape.Trunk = model.Lods != null && model.Lods.Length > 0 && model.Lods[0] != null ? TreeCut.TrunkOf(model.Lods[0], shape.Height, shape.Radius)
                : new Limb(new[] { new V3(0, 0, 0), new V3(0, shape.Height, 0) }, new[] { shape.Radius, shape.Radius * 0.15f });
            shape.Join();
            shape.CrownBase = shape.Height * 0.35f;

            if (shape.Limbs.Count > 0)
            {
                shape.CrownBase = float.MaxValue;

                foreach (var limb in shape.Limbs)
                {
                    shape.CrownBase = Math.Min(shape.CrownBase, limb.Start.Y);
                }
            }

            return shape;
        }

        /// <summary>Which limb grows from which: one after another they join the tree, the nearest to what is already on it first.</summary>
        void Join()
        {
            var n = Limbs.Count;
            var least = new float[n];
            var on = new bool[n];

            for (var i = 0; i < n; i++)
            {
                least[i] = Trunk.Gap(Limbs[i].Start, out var share) - Trunk.ThickOn(share);
                Limbs[i].On = share;
            }

            for (var step = 0; step < n; step++)
            {
                var next = -1;

                for (var i = 0; i < n; i++)
                {
                    next = !on[i] && (next < 0 || least[i] < least[next]) ? i : next;
                }

                on[next] = true;

                for (var i = 0; i < n; i++)
                {
                    if (on[i])
                    {
                        continue;
                    }

                    var gap = Limbs[next].Gap(Limbs[i].Start, out var share) - Limbs[next].ThickOn(share);

                    // The trunk has the better claim to what starts at a fork.
                    if (gap < least[i] - 0.03f)
                    {
                        least[i] = gap;
                        Limbs[i].Parent = next;
                        Limbs[i].On = share;
                    }
                }
            }
        }

        /// <summary>Whether a limb hangs on another one, farther out than a place on it.</summary>
        public bool Hangs(int limb, int on, float from)
        {
            for (var guard = 0; limb >= 0 && guard < 64; guard++)
            {
                if (Limbs[limb].Parent == on)
                {
                    return Limbs[limb].On >= from;
                }

                limb = Limbs[limb].Parent;
            }

            return false;
        }

        /// <summary>The limb on the trunk that carries this one (itself, if it grows from the trunk).</summary>
        public int Bough(int limb)
        {
            for (var guard = 0; Limbs[limb].Parent >= 0 && guard < 64; guard++)
            {
                limb = Limbs[limb].Parent;
            }

            return limb;
        }

        public float ThickAt(float height) => Radius * Math.Max(0.12f, 1 - 0.85f * height / Height);
    }

    /// <summary>
    /// Cuts trees by their limbs. Each piece of the bark that hangs together (a limb, a twig) and each card of leaves belongs to
    /// a limb or to the trunk; what is cut off a tree goes with all that grows on it, and a limb that hangs lower than the place
    /// where the trunk was cut still goes with the part it grows from.
    /// </summary>
    public static class TreeCut
    {
        /// <summary>A piece of the wood that hangs together: its corners, and the middle of its thicker end (where it grows from).</summary>
        sealed class Piece
        {
            public readonly List<int> Corners = new List<int>();
            public V3 Low = new V3(float.MaxValue, float.MaxValue, float.MaxValue), High = new V3(float.MinValue, float.MinValue, float.MinValue);
            public V3 Base;
            public int Owner = Unknown, Parent = -1;
        }

        const int Unknown = -2;

        /// <summary>The pieces that hang together by their corners' places: the seams of the picture part them, a millimetre's grid joins them again.</summary>
        static List<Piece> Pieces(List<V3> at, IEnumerable<List<int>> parts, out int[] of)
        {
            var root = new int[at.Count];
            var spots = new Dictionary<(int, int, int), int>();

            for (var i = 0; i < root.Length; i++)
            {
                root[i] = i;
            }

            int Find(int v)
            {
                while (root[v] != v)
                {
                    v = root[v] = root[root[v]];
                }

                return v;
            }

            foreach (var t in parts)
            {
                for (var i = 0; i < t.Count; i++)
                {
                    if (i % 3 > 0)
                    {
                        root[Find(t[i])] = Find(t[i - 1]);
                    }

                    var p = at[t[i]];
                    var spot = ((int)Math.Round(p.X * 1000), (int)Math.Round(p.Y * 1000), (int)Math.Round(p.Z * 1000));

                    if (spots.TryGetValue(spot, out var other))
                    {
                        root[Find(t[i])] = Find(other);
                    }
                    else
                    {
                        spots[spot] = t[i];
                    }
                }
            }

            var pieces = new List<Piece>();
            of = new int[at.Count];

            for (var i = 0; i < of.Length; i++)
            {
                of[i] = -1;
            }

            var number = new Dictionary<int, int>();

            foreach (var t in parts)
            {
                foreach (var v in t)
                {
                    if (of[v] >= 0)
                    {
                        continue;
                    }

                    var r = Find(v);

                    if (!number.TryGetValue(r, out var n))
                    {
                        number[r] = n = pieces.Count;
                        pieces.Add(new Piece());
                    }

                    of[v] = n;
                    var piece = pieces[n];
                    var p = at[v];
                    piece.Corners.Add(v);
                    piece.Low = new V3(Math.Min(piece.Low.X, p.X), Math.Min(piece.Low.Y, p.Y), Math.Min(piece.Low.Z, p.Z));
                    piece.High = new V3(Math.Max(piece.High.X, p.X), Math.Max(piece.High.Y, p.Y), Math.Max(piece.High.Z, p.Z));
                }
            }

            foreach (var piece in pieces)
            {
                piece.Base = ThickEnd(at, piece.Corners);
            }

            return pieces;
        }

        /// <summary>The middle of the thicker end of a stick.</summary>
        static V3 ThickEnd(List<V3> at, List<int> corners)
        {
            V3 Farthest(V3 from)
            {
                var best = at[corners[0]];

                foreach (var v in corners)
                {
                    best = (at[v] - from).Length > (best - from).Length ? at[v] : best;
                }

                return best;
            }

            var a = Farthest(at[corners[0]]);
            var b = Farthest(a);
            var way = b - a;
            var length = Math.Max(1e-4f, way.Length);
            way *= 1 / length;
            V3 one = default, two = default;
            float n1 = 0, n2 = 0, r1 = 0, r2 = 0;

            foreach (var v in corners)
            {
                var s = V3.Dot(at[v] - a, way) / length;

                if (s < 0.22f)
                {
                    one += at[v];
                    n1++;
                }
                else if (s > 0.78f)
                {
                    two += at[v];
                    n2++;
                }
            }

            one *= 1 / Math.Max(1, n1);
            two *= 1 / Math.Max(1, n2);

            foreach (var v in corners)
            {
                var s = V3.Dot(at[v] - a, way) / length;
                var off = s < 0.22f ? at[v] - one : s > 0.78f ? at[v] - two : default;
                off -= way * V3.Dot(off, way);
                r1 += s < 0.22f ? off.Length : 0;
                r2 += s > 0.78f ? off.Length : 0;
            }

            // The end itself, not the middle of that fifth.
            return r1 / Math.Max(1, n1) >= r2 / Math.Max(1, n2) ? one - way * (V3.Dot(one - a, way) * 0.8f) : two + way * (V3.Dot(b - two, way) * 0.8f);
        }

        /// <summary>The trunk among the pieces: the tallest of those that stand on the ground.</summary>
        static Piece TrunkAmong(List<Piece> pieces, float height)
        {
            Piece trunk = null;

            foreach (var piece in pieces)
            {
                var stands = piece.Low.Y < height * 0.08f + 0.1f;
                var best = trunk != null && trunk.Low.Y < height * 0.08f + 0.1f;

                if (trunk == null || stands && !best || stands == best && piece.High.Y - piece.Low.Y > trunk.High.Y - trunk.Low.Y)
                {
                    trunk = piece;
                }
            }

            return trunk;
        }

        /// <summary>The line of a trunk: the middles of its rings from the foot up, and how thick it is there.</summary>
        public static Limb TrunkOf(TreeLod level, float height, float radius)
        {
            var at = new List<V3>();
            var parts = new List<List<int>>();

            foreach (var part in level.Parts)
            {
                if (!part.Material.StartsWith("bark:"))
                {
                    continue;
                }

                var first = at.Count;
                var mesh = part.Mesh;

                for (var i = 0; i < mesh.VertexCount; i++)
                {
                    at.Add(new V3(mesh.Positions[i * 3], mesh.Positions[i * 3 + 1], mesh.Positions[i * 3 + 2]));
                }

                var t = new List<int>(mesh.Triangles.Count);

                foreach (var v in mesh.Triangles)
                {
                    t.Add(first + v);
                }

                parts.Add(t);
            }

            var trunk = at.Count > 0 ? TrunkAmong(Pieces(at, parts, out _), height) : null;

            if (trunk == null || trunk.High.Y < height * 0.1f)
            {
                return new Limb(new[] { new V3(0, 0, 0), new V3(0, height, 0) }, new[] { radius, radius * 0.15f });
            }

            // Along its own length: some lean, some lie.
            V3 end = trunk.Base, start = trunk.Base;

            foreach (var v in trunk.Corners)
            {
                end = (at[v] - trunk.Base).Length > (end - trunk.Base).Length ? at[v] : end;
            }

            if (end.Y < start.Y)
            {
                (start, end) = (end, start);
            }

            const int steps = 12;
            var middle = new V3[steps];
            var weight = new float[steps];
            var thick = new float[steps];
            var way = end - start;
            var span = Math.Max(0.1f, way.Length);
            way *= 1 / span;

            void Each(Action<int, V3, float> put)
            {
                foreach (var v in trunk.Corners)
                {
                    var s = Math.Max(0, Math.Min(1, V3.Dot(at[v] - start, way) / span)) * (steps - 1);

                    for (var k = Math.Max(0, (int)s - 1); k <= Math.Min(steps - 1, (int)s + 2); k++)
                    {
                        // A ring's corners stand close on one side of a bend: nearer ones count far more.
                        var w = Math.Max(0, 1.3f - Math.Abs(s - k));
                        put(k, at[v], w * w * w);
                    }
                }
            }

            Each((k, p, w) =>
            {
                middle[k] += p * w;
                weight[k] += w;
            });

            var points = new List<V3>();
            var radii = new List<float>();

            for (var k = 0; k < steps; k++)
            {
                middle[k] = weight[k] > 0 ? middle[k] * (1 / weight[k]) : default;
                // In its own place along the trunk, not where most of the corners are.
                middle[k] += way * (span * k / (steps - 1) - V3.Dot(middle[k] - start, way));
            }

            Each((k, p, w) =>
            {
                var off = p - middle[k];
                thick[k] += (off - way * V3.Dot(off, way)).Length * w;
            });

            for (var k = 0; k < steps; k++)
            {
                if (weight[k] <= 0)
                {
                    continue;
                }

                // Its roots spread: they are not the trunk.
                points.Add(middle[k]);
                radii.Add(Math.Max(0.01f, Math.Min(thick[k] / weight[k], radius * (k == 0 ? 1.3f : 1.1f))));
            }

            if (points.Count > 0 && way.Y > 0.6f)
            {
                points[0] = new V3(points[0].X, 0, points[0].Z);
            }

            return points.Count > 1 ? new Limb(points.ToArray(), radii.ToArray()) : new Limb(new[] { new V3(0, 0, 0), new V3(0, height, 0) }, new[] { radius, radius * 0.15f });
        }

        /// <summary>Tells every corner of a tree's mesh the limb it belongs to (<see cref="CutMesh.Owner"/>): -1 the trunk.</summary>
        /// <param name="card">For each part: true for cards of foliage.</param>
        public static void Own(CutMesh mesh, bool[] card, TreeShape shape)
        {
            var n = mesh.At.Count;
            var owner = new List<int>(n);

            for (var i = 0; i < n; i++)
            {
                owner.Add(-1);
            }

            mesh.Owner = owner;

            if (shape == null || shape.Limbs.Count == 0)
            {
                return;
            }

            var bark = new List<List<int>>();

            for (var p = 0; p < mesh.Parts.Length; p++)
            {
                if (p >= card.Length || !card[p])
                {
                    bark.Add(mesh.Parts[p]);
                }
            }

            var pieces = Pieces(mesh.At, bark, out var of);
            var trunk = TrunkAmong(pieces, shape.Height);
            const float side = 0.35f;
            var wood = new Dictionary<(int, int, int), List<int>>();

            foreach (var piece in pieces)
            {
                foreach (var v in piece.Corners)
                {
                    var at = mesh.At[v];
                    var cell = ((int)Math.Floor(at.X / side), (int)Math.Floor(at.Y / side), (int)Math.Floor(at.Z / side));

                    if (!wood.TryGetValue(cell, out var list))
                    {
                        wood[cell] = list = new List<int>();
                    }

                    list.Add(v);
                }
            }

            // The corner of the wood nearest to a place (not of the piece itself).
            int Nearest(V3 at, int but, int rings, ref float least)
            {
                int x = (int)Math.Floor(at.X / side), y = (int)Math.Floor(at.Y / side), z = (int)Math.Floor(at.Z / side);
                var best = -1;

                for (var ring = 0; ring < rings && least > (ring - 1) * side; ring++)
                {
                    for (var i = -ring; i <= ring; i++)
                    {
                        for (var j = -ring; j <= ring; j++)
                        {
                            for (var k = -ring; k <= ring; k += Math.Abs(i) == ring || Math.Abs(j) == ring ? 1 : 2 * ring)
                            {
                                if (!wood.TryGetValue((x + i, y + j, z + k), out var list))
                                {
                                    continue;
                                }

                                foreach (var v in list)
                                {
                                    var far = (mesh.At[v] - at).Length;

                                    if (far < least && of[v] != but)
                                    {
                                        least = far;
                                        best = v;
                                    }
                                }
                            }
                        }
                    }
                }

                return best;
            }

            int ByLines(V3 at, out float least)
            {
                least = shape.Trunk.Gap(at, out var share) - shape.Trunk.ThickOn(share);
                var best = -1;

                for (var l = 0; l < shape.Limbs.Count; l++)
                {
                    var gap = shape.Limbs[l].Gap(at, out share);
                    gap -= shape.Limbs[l].ThickOn(share);

                    if (gap < least)
                    {
                        least = gap;
                        best = l;
                    }
                }

                return best;
            }

            // The limb a stick lies along best, by its ends and its middle.
            int Along(V3 middle, V3 half)
            {
                float Off(Limb limb) => limb.Gap(middle - half, out _) + limb.Gap(middle, out _) + limb.Gap(middle + half, out _);

                var least = Off(shape.Trunk);
                var best = -1;

                for (var l = 0; l < shape.Limbs.Count; l++)
                {
                    // None of it can be nearer than the middle is.
                    if ((shape.Limbs[l].Start - middle).Length > shape.Limbs[l].Long + least)
                    {
                        continue;
                    }

                    var off = Off(shape.Limbs[l]);

                    if (off < least)
                    {
                        least = off;
                        best = l;
                    }
                }

                return best;
            }

            for (var i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];

                if (piece == trunk)
                {
                    piece.Owner = -1;
                    continue;
                }

                // A piece that runs along a limb's line is that limb.
                var step = Math.Max(1, piece.Corners.Count / 24);
                var close = float.MaxValue;

                for (var l = 0; l < shape.Limbs.Count; l++)
                {
                    var limb = shape.Limbs[l];
                    var sum = 0f;
                    var count = 0;

                    for (var k = 0; k < piece.Corners.Count && sum < close * 24 + 1; k += step)
                    {
                        sum += limb.Gap(mesh.At[piece.Corners[k]], out _);
                        count++;
                    }

                    var mean = sum / Math.Max(1, count);

                    if (mean < close && mean < Math.Max(0.07f, limb.Radius * 1.25f))
                    {
                        close = mean;
                        piece.Owner = l;
                    }
                }

                if (piece.Owner != Unknown)
                {
                    continue;
                }

                // Else it grows from what its thicker end is in: a limb, the trunk, or a smaller branch of theirs.
                var on = ByLines(piece.Base, out var far);

                if (far < 0.06f)
                {
                    piece.Owner = on;
                    continue;
                }

                var least = 1f;
                var v = Nearest(piece.Base, i, 4, ref least);

                if (v >= 0 && least < far)
                {
                    piece.Parent = of[v];
                }
                else
                {
                    piece.Owner = on;
                }
            }

            foreach (var piece in pieces)
            {
                var up = piece;

                for (var guard = 0; up.Owner == Unknown && guard < 24; guard++)
                {
                    up = pieces[up.Parent];
                }

                piece.Owner = up.Owner != Unknown ? up.Owner : ByLines(piece.Base, out _);

                foreach (var v in piece.Corners)
                {
                    owner[v] = piece.Owner;
                }
            }

            // The leaves go with the twig they sit on: the nearest corner of the wood to any of theirs.
            for (var p = 0; p < mesh.Parts.Length; p++)
            {
                if (p >= card.Length || !card[p])
                {
                    continue;
                }

                var t = mesh.Parts[p];

                for (var i = 0; i < t.Count;)
                {
                    // A card: the triangles one after another that share corners.
                    int low = Math.Min(t[i], Math.Min(t[i + 1], t[i + 2])), high = Math.Max(t[i], Math.Max(t[i + 1], t[i + 2]));
                    var end = i + 3;

                    while (end < t.Count)
                    {
                        int a = Math.Min(t[end], Math.Min(t[end + 1], t[end + 2])), b = Math.Max(t[end], Math.Max(t[end + 1], t[end + 2]));

                        if (a > high || b < low)
                        {
                            break;
                        }

                        (low, high) = (Math.Min(low, a), Math.Max(high, b));
                        end += 3;
                    }

                    int own;
                    var half = mesh.Stemmed ? Math.Abs(mesh.Way[low * 4 + 3]) : 0;

                    if (half > 1e-4f)
                    {
                        // A bough painted on a card is the limb it runs along: the wood of the thin ones is not in this mesh.
                        var at = new V3(mesh.Stem[low * 4], mesh.Stem[low * 4 + 1], mesh.Stem[low * 4 + 2]);
                        own = Along(at, new V3(mesh.Way[low * 4], mesh.Way[low * 4 + 1], mesh.Way[low * 4 + 2]) * half);
                    }
                    else
                    {
                        var least = 1.4f;
                        var best = -1;
                        var middle = new V3(0, 0, 0);

                        for (var v = low; v <= high; v++)
                        {
                            var at = mesh.At[v];
                            middle += at * (1f / (high - low + 1));
                            var near = Nearest(at, -2, 4, ref least);
                            best = near >= 0 ? near : best;
                        }

                        own = best >= 0 ? owner[best] : ByLines(middle, out _);
                    }

                    for (var v = low; v <= high; v++)
                    {
                        owner[v] = own;
                    }

                    i = end;
                }
            }
        }

        /// <summary>Takes the limbs that are gone off a tree's mesh: what is left of it, and each limb's own mesh with its broken end.</summary>
        /// <param name="wanted">From which of them on their meshes are wanted (the earlier ones lie somewhere already): the others' are null.</param>
        public static (CutMesh rest, CutMesh[] limbs) Prune(CutMesh mesh, bool[] card, TreeShape shape, IReadOnlyList<BoughGone> gone, int wanted = 0)
        {
            var faces = mesh.Faces >= 0 ? mesh.Faces : mesh.Parts.Length;
            var parts = Math.Max(mesh.Parts.Length, faces + 1);
            var rest = new CutMesh(parts, mesh.Stemmed) { Owner = new List<int>(), Faces = faces };
            var limbs = new CutMesh[gone.Count];
            var of = new int[shape.Limbs.Count];

            for (var i = 0; i < of.Length; i++)
            {
                of[i] = -1;
            }

            for (var k = 0; k < gone.Count; k++)
            {
                if (gone[k].Number >= 0 && gone[k].Number < of.Length)
                {
                    of[gone[k].Number] = k;
                    limbs[k] = new CutMesh(parts, mesh.Stemmed) { Owner = new List<int>(), Faces = faces };
                }
            }

            // What grows on a limb beyond its break goes with it (unless it came off before).
            for (var i = 0; i < of.Length; i++)
            {
                for (int l = i, guard = 0; of[i] < 0 && shape.Limbs[l].Parent >= 0 && guard < 64; guard++)
                {
                    var on = shape.Limbs[l].Parent;
                    of[i] = of[on] >= 0 && gone[of[on]].Number == on && shape.Limbs[l].On >= gone[of[on]].From ? of[on] : -1;
                    l = on;
                }
            }

            var map = new int[mesh.At.Count];

            for (var i = 0; i < map.Length; i++)
            {
                map[i] = -1;
            }

            for (var p = 0; p < mesh.Parts.Length; p++)
            {
                foreach (var v in mesh.Parts[p])
                {
                    var own = mesh.Owner[v];
                    var k = own >= 0 ? of[own] : -1;
                    var into = k < 0 ? rest : limbs[k];
                    into.Parts[p].Add(map[v] >= 0 ? map[v] : map[v] = into.Copy(mesh, v));
                }
            }

            for (var k = 0; k < gone.Count; k++)
            {
                if (limbs[k] == null)
                {
                    continue;
                }

                var limb = shape.Limbs[gone[k].Number];
                var at = limb.At(gone[k].From, out _, out var way);
                // Only the limb itself is cut there; what it carries goes whole.
                var sides = new float[shape.Limbs.Count];

                for (var i = 0; i < sides.Length; i++)
                {
                    sides[i] = i == gone[k].Number ? 0 : 1;
                }

                if (!gone[k].Clean)
                {
                    // Torn: never quite square.
                    var turn = (gone[k].Number * 37 % 11 - 5) * 0.09f;
                    way = (way + new V3(turn, 0.25f + turn, -turn)).Normalized;
                }

                var (stub, limb_, _) = MeshCut.Cut(limbs[k], at, way, card, true, sides);

                // The torn end is the stub's own: where the trunk splits, it goes with it.
                foreach (var v in stub.Parts[faces])
                {
                    stub.Owner[v] = gone[k].Number;
                }

                // A stub stays on what it grew from: if that bough is off too, it goes with it (on the trunk's mesh it hung in the air).
                var on = Carried(shape, gone, of, gone[k].Number);

                if (on < 0)
                {
                    rest.Append(stub);
                }
                else
                {
                    limbs[on]?.Append(stub);
                }

                limbs[k] = k >= wanted ? limb_ : null;
            }

            return (rest, limbs);
        }

        /// <summary>Which of the limbs that are gone carries this one, for it grows on it beyond its break; -1: none, it is on what is left.</summary>
        static int Carried(TreeShape shape, IReadOnlyList<BoughGone> gone, int[] of, int limb)
        {
            for (var guard = 0; shape.Limbs[limb].Parent >= 0 && guard < 64; guard++)
            {
                var on = shape.Limbs[limb].Parent;

                if (of[on] >= 0 && gone[of[on]].Number == on)
                {
                    return shape.Limbs[limb].On >= gone[of[on]].From ? of[on] : -1;
                }

                limb = on;
            }

            return -1;
        }

        /// <summary>Cuts a tree through its trunk. Its limbs are not cut by the blade's plane: each goes whole with the part it grows from.</summary>
        /// <param name="wave">How far the cut strays from the plane (<see cref="MeshCut.Cut"/>); <paramref name="into"/>: the part its faces go into.</param>
        public static (CutMesh below, CutMesh above, float radius) Through(CutMesh mesh, bool[] card, TreeShape shape, V3 at, V3 normal, Func<V3, float> wave = null, int into = -1)
        {
            normal = normal.Normalized;
            var sides = new float[shape.Limbs.Count];

            for (var i = 0; i < sides.Length; i++)
            {
                sides[i] = V3.Dot(shape.Limbs[shape.Bough(i)].Start - at, normal) > 0 ? 1 : -1;
            }

            return MeshCut.Cut(mesh, at, normal, card, false, sides, into, 0, wave);
        }

        /// <summary>
        /// Splits what stands over a height in two along the trunk. Each half has the limbs that grow on its side. The faces of the
        /// split are a part of their own, the last one (`grain` tells which): wood opened along its fibres, not across its rings.
        /// </summary>
        /// <param name="fine">With its fibres standing out and sunk in, and its edges torn (to be seen, not to throw a shadow).</param>
        /// <param name="seared">Lightning ran down it: its middle is charred.</param>
        /// <param name="off">The halves have torn off their stump: each runs out to the bark's side like a splinter, the heart of it has stayed behind. (Cut level, they looked sawn.)</param>
        public static (CutMesh below, CutMesh back, CutMesh front) Split(CutMesh mesh, bool[] card, TreeShape shape, float from, V3 across, out int grain, bool fine = false, bool seared = false, int seed = 0, bool off = false)
        {
            var at = Foot(shape, from);
            var (below, above, _) = Through(mesh, card, shape, at, new V3(0, 1, 0));
            across = new V3(across.X, 0, across.Z).Normalized;
            var sides = new float[shape.Limbs.Count];

            for (var i = 0; i < sides.Length; i++)
            {
                var limb = shape.Limbs[shape.Bough(i)];
                sides[i] = V3.Dot(limb.Tip - limb.Start, across) > 0 ? 1 : -1;
            }

            var rings = above.Faces;
            grain = below.Another();
            above.Faces = above.Another();
            // It follows the trunk's own lean.
            var line = Foot(shape, shape.Trunk.Tip.Y) - at;
            var plane = line.Length > 0.1f ? (across - line * (V3.Dot(across, line) / V3.Dot(line, line))).Normalized : across;
            var beside = V3.Cross(new V3(0, 1, 0), across);
            var thick = shape.ThickAt(from);
            // Wood does not split by a ruler: the crack runs after the grain, a finger or two to this side and that.
            var stray = fine ? Math.Min(0.09f, thick * 0.16f) : 0;
            var (back, front, _) = MeshCut.Cut(above, at, plane, card, false, sides, -1, 0, fine
                ? p => stray * (2 * Waver((p.Y - at.Y) * 1.9f, seed + (V3.Dot(p - at, beside) > 0 ? 7 : 3)) - 1)
                : (Func<V3, float>)null);

            if (off)
            {
                // All that grows on a half stays with it.
                for (var i = 0; i < sides.Length; i++)
                {
                    sides[i] = 1;
                }

                var root = at + new V3(0, thick * 2.3f, 0);
                back = MeshCut.Cut(back, root, new V3(0, 0.45f, 0) - plane * 0.9f, card, false, sides, grain, 1).above;
                front = MeshCut.Cut(front, root, new V3(0, 0.45f, 0) + plane * 0.9f, card, false, sides, grain, 1).above;
            }

            foreach (var half in new[] { back, front })
            {
                half.Faces = rings;
                Tuck(half, shape, at, half == front ? plane : plane * -1, fine ? Math.Min(0.15f, thick * 0.4f) : 0.012f);

                if (fine)
                {
                    Fray(half, grain, at, plane, beside, half == front, thick, seared, seed);

                    continue;
                }

                foreach (var v in half.Parts[grain])
                {
                    var p = half.At[v] - at;
                    half.Uv[v] = new Vec2(0.5f + V3.Dot(p, beside) * 1.3f, p.Y * 0.7f);
                    (half.Colour[v * 4], half.Colour[v * 4 + 1], half.Colour[v * 4 + 2], half.Colour[v * 4 + 3]) = (0, 1, 1, 1);
                }
            }

            return (below, back, front);
        }

        /// <summary>
        /// A limb is rooted in the trunk's heart: of one that went with its half, what reaches over the split into the other half's
        /// place is pressed into its own wood, or rings of bark would stand over the open grain.
        /// </summary>
        static void Tuck(CutMesh half, TreeShape shape, V3 at, V3 own, float under)
        {
            for (var v = 0; half.Owner != null && v < half.At.Count; v++)
            {
                var over = V3.Dot(half.At[v] - at, own) - under;

                if (half.Owner[v] >= 0 && over < 0 && shape.Trunk.Gap(half.At[v], out var share) < shape.Trunk.ThickOn(share) * 1.3f + 0.05f)
                {
                    half.At[v] -= own * over;
                }
            }
        }

        static float Lot(int i, int j, int seed)
        {
            var h = (uint)(i * 374761393 + j * 668265263 + seed * 974634777);
            h = (h ^ (h >> 13)) * 1274126177;

            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        /// <summary>A smooth wandering between 0 and 1.</summary>
        static float Waver(float x, int seed)
        {
            var i = (int)Math.Floor(x);
            var t = x - i;
            t = t * t * (3 - 2 * t);

            return Lot(i, 1, seed) * (1 - t) + Lot(i + 1, 1, seed) * t;
        }

        struct Corner
        {
            public V3 At;
            /// <summary>It does not lie on the face's rim: it may stand out or sink.</summary>
            public bool Free;
            /// <summary>The edge from here to the next one is a part of the rim.</summary>
            public bool Rim;
        }

        /// <summary>Parts a polygon by a line over it: what has less than nothing of `over`, and the rest.</summary>
        static void Part(List<Corner> whole, Func<V3, float> over, List<Corner> low, List<Corner> high)
        {
            low.Clear();
            high.Clear();

            for (var i = 0; i < whole.Count; i++)
            {
                Corner a = whole[i], b = whole[(i + 1) % whole.Count];
                float sa = over(a.At), sb = over(b.At);
                (sa <= 0 ? low : high).Add(a);

                if (sa <= 0 == sb <= 0)
                {
                    continue;
                }

                // From the same end whichever polygon asks, as both its neighbours must get the same place.
                var turned = a.At.X > b.At.X || a.At.X == b.At.X && (a.At.Y > b.At.Y || a.At.Y == b.At.Y && a.At.Z > b.At.Z);
                var middle = turned ? V3.Lerp(b.At, a.At, sb / (sb - sa)) : V3.Lerp(a.At, b.At, sa / (sa - sb));
                (sa <= 0 ? low : high).Add(new Corner { At = middle, Free = !a.Rim, Rim = false });
                (sa <= 0 ? high : low).Add(new Corner { At = middle, Free = !a.Rim, Rim = a.Rim });
            }
        }

        /// <summary>
        /// Opens the flat face of a split along its fibres: strips a few fingers wide, each standing out or sunk by a finger or two,
        /// now more, now less along its length, and a long splinter here and there. Both halves are opened by one rule: what stands out
        /// of one has left its bed in the other. The rim stays where the bark holds it.
        /// </summary>
        static void Fray(CutMesh half, int grain, V3 at, V3 plane, V3 beside, bool front, float thick, bool seared, int seed)
        {
            var old = half.Parts[grain];
            var rims = new HashSet<(int, int)>();
            float left = 0, right = 0, top = 0, foot = 0;
            // Corners are one by their place: where a second cut went through the face, its triangles do not share them any more.
            var met = new Dictionary<(float, float, float), int>();
            var same = new Dictionary<int, int>();

            foreach (var v in old)
            {
                var p = half.At[v];

                if (!met.TryGetValue((p.X, p.Y, p.Z), out var first))
                {
                    met[(p.X, p.Y, p.Z)] = first = v;
                }

                same[v] = first;
            }

            for (var i = 0; i < old.Count; i++)
            {
                int a = same[old[i]], b = same[old[i - i % 3 + (i + 1) % 3]];

                if (!rims.Remove((b, a)))
                {
                    rims.Add((a, b));
                }

                var p = half.At[a] - at;
                (left, right) = (Math.Min(left, V3.Dot(p, beside)), Math.Max(right, V3.Dot(p, beside)));
                (foot, top) = (Math.Min(foot, p.Y), Math.Max(top, p.Y));
            }

            if (old.Count < 3 || right - left < 0.02f || top - foot < 0.05f)
            {
                return;
            }

            var strip = Math.Max(0.022f, Math.Min(0.07f, (right - left) / 12));
            var run = Math.Max(0.30f, Math.Min(0.95f, (top - foot) / 14));
            var deep = Math.Min(0.034f, Math.Min(strip * 0.62f, thick * 0.2f));
            float Line(int k) => (k + 0.5f * (Lot(k, 2, seed) - 0.5f)) * strip;

            // How far the wood stands out at a crossing of the lines (to the back half's side).
            float Node(int k, int j)
            {
                var lot = Lot(k, j + 40, seed);
                var far = (k & 1) == 0 ? 0.25f + 0.75f * lot : -0.25f - 0.75f * lot;

                return deep * (lot > 0.93f ? far * 2.1f : far);
            }

            float Stands(float b, float y)
            {
                var k = (int)Math.Floor(b / strip) - 1;

                while (Line(k + 1) <= b)
                {
                    k++;
                }

                var j = (int)Math.Floor(y / run);
                float s = (b - Line(k)) / (Line(k + 1) - Line(k)), t = y / run - j;

                return (Node(k, j) * (1 - s) + Node(k + 1, j) * s) * (1 - t) + (Node(k, j + 1) * (1 - s) + Node(k + 1, j + 1) * s) * t;
            }

            var fresh = new List<int>();
            List<Corner> rest = new List<Corner>(), low = new List<Corner>(), high = new List<Corner>(), piece = new List<Corner>(), under = new List<Corner>(), over = new List<Corner>();

            void Lay(List<Corner> made)
            {
                if (made.Count < 3)
                {
                    return;
                }

                var first = half.At.Count;
                var way = new V3(0, 0, 0);
                var places = new V3[made.Count];
                var shades = new float[made.Count];

                for (var i = 0; i < made.Count; i++)
                {
                    var p = made[i].At - at;
                    float b = V3.Dot(p, beside), h = made[i].Free ? Stands(b, p.Y) : 0;
                    places[i] = made[i].At + plane * h;
                    // What is sunk lies in the shade of what stands beside it.
                    shades[i] = 1 - 0.45f * Math.Max(0, Math.Min(1, (front ? h : -h) / deep));

                    if (seared)
                    {
                        var off = Math.Abs(b + strip * 1.6f * (Waver(p.Y * 1.1f, seed + 11) - 0.5f)) / (strip * (0.7f + 0.9f * Waver(p.Y * 2.3f, seed + 13)));
                        var s = Math.Max(0, Math.Min(1, (off - 0.45f) / 1.1f));
                        shades[i] *= 0.05f + 0.95f * s * s * (3 - 2 * s);
                    }
                }

                for (var i = 2; i < made.Count; i++)
                {
                    way += V3.Cross(places[i - 1] - places[0], places[i] - places[0]);
                }

                if (way.Length < 1e-9f)
                {
                    return;
                }

                way = way.Normalized;

                for (var i = 0; i < made.Count; i++)
                {
                    var p = made[i].At - at;
                    half.Add(places[i], way, new Vec2(0.5f + V3.Dot(p, beside) * 1.3f, p.Y * 0.7f), 0, shades[i], 1, 1);

                    if (i > 1)
                    {
                        fresh.Add(first);
                        fresh.Add(first + i - 1);
                        fresh.Add(first + i);
                    }
                }
            }

            for (var i = 0; i + 2 < old.Count; i += 3)
            {
                rest.Clear();
                float from = float.MaxValue, to = float.MinValue;

                for (var c = 0; c < 3; c++)
                {
                    int a = same[old[i + c]], b = same[old[i + (c + 1) % 3]];
                    rest.Add(new Corner { At = half.At[a], Rim = rims.Contains((a, b)) });
                    var aside = V3.Dot(half.At[a] - at, beside);
                    (from, to) = (Math.Min(from, aside), Math.Max(to, aside));
                }

                for (var k = (int)Math.Floor(from / strip) - 1; rest.Count > 2; k++)
                {
                    var line = Line(k);

                    if (line <= from)
                    {
                        continue;
                    }

                    if (line < to)
                    {
                        Part(rest, p => V3.Dot(p - at, beside) - line, low, high);
                        (rest, high) = (high, rest);
                    }
                    else
                    {
                        (low, rest) = (rest, low);
                        rest.Clear();
                    }

                    piece.Clear();
                    piece.AddRange(low);
                    float down = float.MaxValue, up = float.MinValue;

                    foreach (var c in piece)
                    {
                        (down, up) = (Math.Min(down, c.At.Y - at.Y), Math.Max(up, c.At.Y - at.Y));
                    }

                    for (var j = (int)Math.Floor(down / run) + 1; piece.Count > 2 && j * run < up; j++)
                    {
                        var height = at.Y + j * run;
                        Part(piece, p => p.Y - height, under, over);
                        Lay(under);
                        (piece, over) = (over, piece);
                    }

                    Lay(piece);
                }
            }

            half.Parts[grain] = fresh;
        }

        /// <summary>
        /// Takes a wedge out of a trunk where it was cut but not through. An axe leaves a floor along its blade and a roof that
        /// rises to the bark, both showing their rings; a blow, a hollow of some such wedges, higher than it is deep, its
        /// wood opened along the fibres (`grain`: the part that has such faces; -1: none yet).
        /// </summary>
        /// <param name="most">It gapes no wider than this at the bark.</param>
        public static CutMesh Notch(CutMesh mesh, bool[] card, TreeShape shape, in Wedge wedge, float most, ref int grain)
        {
            var at = Foot(shape, wedge.Height);
            var plane = wedge.Plane.Length > 0.1f ? wedge.Plane.Normalized : new V3(0, 1, 0);
            plane = plane.Y < 0 ? plane * -1 : plane;
            var back = wedge.Way.Length > 0.1f ? wedge.Way.Normalized * -1 : new V3(1, 0, 0);
            var side = back - plane * V3.Dot(back, plane);

            if (side.Length < 0.25f)
            {
                // Struck along the plane's own normal: it goes in level.
                plane = new V3(0, 1, 0);
                side = Math.Abs(back.Y) < 0.9f ? new V3(back.X, 0, back.Z) : new V3(1, 0, 0);
            }

            side = side.Normalized;
            var beside = V3.Cross(plane, side).Normalized;

            if (!Bark(mesh, card, at, plane, side, beside, shape.ThickAt(wedge.Height), out var front, out var behind))
            {
                return mesh;
            }

            var thick = front - behind;
            var deep = Deep(wedge.Share) * thick;
            var stay = new float[shape.Limbs.Count];

            for (var i = 0; i < stay.Length; i++)
            {
                stay[i] = -1;
            }

            var middle = at + side * ((front + behind) * 0.5f);

            if (!wedge.Torn)
            {
                // The roof is as steep as the cut is deep: about as high at the bark as it goes in, but no gate in a giant.
                var rises = (float)Math.Atan(Math.Min(0.92, most / Math.Max(1e-3f, deep)));

                return Gouge(mesh, card, stay, at + side * (front - deep), side, plane, 0.10f, rises, middle, thick * 0.5f, false, ref grain);
            }

            var random = new Random(wedge.Seed);
            float R(float from, float to) => from + (float)random.NextDouble() * (to - from);

            for (var k = -1; k <= 1; k++)
            {
                var turn = k * R(0.35f, 0.60f);
                var out_ = side * (float)Math.Cos(turn) + beside * (float)Math.Sin(turn);
                var d = deep * (k == 0 ? 1 : R(0.55f, 0.85f));
                var steep = Math.Min(1.15f, (float)Math.Atan(Math.Min(3, most / Math.Max(1e-3f, d))));
                var bottom = at + out_ * ((front + behind) * 0.5f * (float)Math.Cos(turn) + thick * 0.5f - d) + plane * (k * Math.Min(d, most * 0.7f) * R(0.35f, 0.75f));
                mesh = Gouge(mesh, card, stay, bottom, out_, plane, steep * R(0.72f, 0.95f), steep * R(0.85f, 1), middle, thick * 0.5f, true, ref grain);
            }

            return mesh;
        }

        /// <summary>How deep a cut goes into a round trunk, of its thickness, when this share of its section is gone.</summary>
        public static float Deep(float share)
        {
            double low = 0, high = Math.PI * 2;
            var all = Math.Max(0, Math.Min(0.86f, share)) * Math.PI * 2;

            for (var k = 0; k < 24; k++)
            {
                var mid = (low + high) * 0.5;

                if (mid - Math.Sin(mid) < all)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return (float)((1 - Math.Cos(low * 0.5)) * 0.5);
        }

        /// <summary>How far from the trunk's middle its bark is on the side a cut came from, and behind: where it crosses the cut's plane. False: there is no trunk.</summary>
        static bool Bark(CutMesh mesh, bool[] card, V3 at, V3 plane, V3 side, V3 beside, float thick, out float front, out float behind)
        {
            front = behind = 0;

            for (var p = 0; p < mesh.Parts.Length; p++)
            {
                if (card != null && p < card.Length && card[p])
                {
                    continue;
                }

                var t = mesh.Parts[p];

                for (var i = 0; i < t.Count; i += 3)
                {
                    if (mesh.Owner != null && mesh.Owner[t[i]] >= 0)
                    {
                        continue;
                    }

                    // The line in which the plane crosses this face, and where that passes before or behind the trunk's middle.
                    V3 one = default, two = default;
                    var n = 0;

                    for (var k = 0; k < 3; k++)
                    {
                        var (p0, p1) = (mesh.At[t[i + k]] - at, mesh.At[t[i + (k + 1) % 3]] - at);
                        float h0 = V3.Dot(p0, plane), h1 = V3.Dot(p1, plane);

                        if (h0 > 0 == h1 > 0)
                        {
                            continue;
                        }

                        (one, two) = (two, V3.Lerp(p0, p1, h0 / (h0 - h1)));
                        n++;
                    }

                    if (n < 2)
                    {
                        continue;
                    }

                    float b0 = V3.Dot(one, beside), b1 = V3.Dot(two, beside);

                    if (b0 > 0 == b1 > 0)
                    {
                        continue;
                    }

                    var x = V3.Dot(V3.Lerp(one, two, b0 / (b0 - b1)), side);
                    front = Math.Max(front, x);
                    behind = Math.Min(behind, x);
                }
            }

            return front > 0.004f && behind < 0 && front - behind < thick * 8;
        }

        /// <summary>One wedge out of the trunk: from a line across it outward, between a floor that falls so much and a roof that rises so much.</summary>
        static CutMesh Gouge(CutMesh mesh, bool[] card, float[] stay, V3 bottom, V3 out_, V3 up, float falls, float rises, V3 middle, float radius, bool torn, ref int grain)
        {
            var own = mesh.Parts.Length;
            var floor = up * (float)Math.Cos(falls) + out_ * (float)Math.Sin(falls);
            var roof = up * -(float)Math.Cos(rises) + out_ * (float)Math.Sin(rises);
            var (kept, beyond, _) = MeshCut.Cut(mesh, bottom, floor, card, false, stay, own, -1);
            var (over, _, _) = MeshCut.Cut(beyond, bottom, roof, card, false, stay, own, -1);
            kept.Append(over);
            var beside = V3.Cross(up, out_);
            // Rings run round the trunk's own middle on both faces, whatever their slant; fibres run up.
            var wide = new V3(out_.X, 0, out_.Z);
            wide = wide.Length > 0.1f ? wide.Normalized : out_;
            var fresh = kept.Parts[own];

            foreach (var v in fresh)
            {
                var p = kept.At[v] - middle;
                kept.Uv[v] = torn ? new Vec2(0.5f + V3.Dot(p, beside) * 1.3f, (p.Y + V3.Dot(p, out_) * 0.6f) * 0.7f)
                    : MeshCut.Rings(V3.Dot(p, wide), V3.Dot(p, beside), radius);

                if (torn)
                {
                    (kept.Colour[v * 4], kept.Colour[v * 4 + 1], kept.Colour[v * 4 + 2], kept.Colour[v * 4 + 3]) = (0, 1, 1, 1);
                }
            }

            var to = torn ? grain : mesh.Faces;

            if (to >= 0)
            {
                kept.Parts[to].AddRange(fresh);
                Array.Resize(ref kept.Parts, own);
            }
            else if (torn)
            {
                grain = own;
            }
            else
            {
                kept.Faces = own;
            }

            return kept;
        }

        /// <summary>The middle of the trunk at a height.</summary>
        public static V3 Foot(TreeShape shape, float height)
        {
            var line = shape.Trunk;

            for (var i = 1; i < line.Points.Length; i++)
            {
                if (height <= line.Points[i].Y || i == line.Points.Length - 1)
                {
                    var t = (height - line.Points[i - 1].Y) / Math.Max(1e-4f, line.Points[i].Y - line.Points[i - 1].Y);

                    return V3.Lerp(line.Points[i - 1], line.Points[i], Math.Max(0, Math.Min(1, t)));
                }
            }

            return new V3(0, height, 0);
        }

        /// <summary>Bends a piece about a level line through a point: the higher over it, the more, as split wood stands apart.</summary>
        public static void Bend(CutMesh piece, V3 about, V3 to, float angle, float over)
        {
            to = new V3(to.X, 0, to.Z).Normalized;

            for (var i = 0; i < piece.At.Count; i++)
            {
                var p = piece.At[i] - about;
                var a = angle * Math.Max(0, Math.Min(1, p.Y / Math.Max(0.1f, over)));
                piece.At[i] = about + Turned(p, to, a);
                piece.Normal[i] = Turned(piece.Normal[i], to, a);

                if (piece.Stemmed)
                {
                    var s = new V3(piece.Stem[i * 4], piece.Stem[i * 4 + 1], piece.Stem[i * 4 + 2]) - about;
                    a = angle * Math.Max(0, Math.Min(1, s.Y / Math.Max(0.1f, over)));
                    s = about + Turned(s, to, a);
                    var w = Turned(new V3(piece.Way[i * 4], piece.Way[i * 4 + 1], piece.Way[i * 4 + 2]), to, a);
                    (piece.Stem[i * 4], piece.Stem[i * 4 + 1], piece.Stem[i * 4 + 2]) = (s.X, s.Y, s.Z);
                    (piece.Way[i * 4], piece.Way[i * 4 + 1], piece.Way[i * 4 + 2]) = (w.X, w.Y, w.Z);
                }
            }
        }

        /// <summary>A direction turned from upright towards a level way by an angle.</summary>
        static V3 Turned(V3 p, V3 to, float angle)
        {
            float along = V3.Dot(p, to), up = p.Y, c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);

            return p + to * (along * (c - 1) + up * s) + new V3(0, up * (c - 1) - along * s, 0);
        }

        /// <summary>
        /// The limbs of a tree whose file tells none (the firs): the longest pieces of its wood that hang together and leave the trunk.
        /// </summary>
        public static List<TreeLimb> Find(TreeLod level, float height, float radius, int most = 260)
        {
            var found = new List<TreeLimb>();
            var at = new List<V3>();
            var parts = new List<List<int>>();

            foreach (var part in level.Parts)
            {
                if (!part.Material.StartsWith("bark:"))
                {
                    continue;
                }

                var first = at.Count;
                var mesh = part.Mesh;
                var t = new List<int>(mesh.Triangles.Count);

                for (var i = 0; i < mesh.VertexCount; i++)
                {
                    at.Add(new V3(mesh.Positions[i * 3], mesh.Positions[i * 3 + 1], mesh.Positions[i * 3 + 2]));
                }

                foreach (var v in mesh.Triangles)
                {
                    t.Add(first + v);
                }

                parts.Add(t);
            }

            var all = Pieces(at, parts, out _);
            var trunk = TrunkAmong(all, height);
            var pieces = new List<List<V3>>();

            foreach (var piece in all)
            {
                if (piece != trunk)
                {
                    pieces.Add(piece.Corners.ConvertAll(v => at[v]));
                }
            }

            var limbs = new List<(float size, TreeLimb limb)>();

            foreach (var piece in pieces)
            {
                // From its corner nearest to the trunk's axis to the one farthest from that.
                V3 start = piece[0], tip = piece[0];
                var low = float.MaxValue;
                float bottom = float.MaxValue, top = float.MinValue;

                foreach (var p in piece)
                {
                    var off = (float)Math.Sqrt(p.X * p.X + p.Z * p.Z);
                    (bottom, top) = (Math.Min(bottom, p.Y), Math.Max(top, p.Y));

                    if (off < low)
                    {
                        low = off;
                        start = p;
                    }
                }

                foreach (var p in piece)
                {
                    tip = (p - start).Length > (tip - start).Length ? p : tip;
                }

                var length = (tip - start).Length;

                if (length < 0.5f || low > radius + 0.5f || bottom < height * 0.04f || top - bottom > height * 0.5f)
                {
                    continue;
                }

                // Five places along it, each the middle of the corners round there.
                var points = new V3[5];
                var radii = new float[5];
                var way = (tip - start) * (1 / length);

                for (var k = 0; k < 5; k++)
                {
                    var sum = new V3(0, 0, 0);
                    var weight = 0f;

                    foreach (var p in piece)
                    {
                        var s = V3.Dot(p - start, way) / length;
                        var w = Math.Max(0, 1 - Math.Abs(s - k / 4f) * 5);
                        sum += p * w;
                        weight += w;
                    }

                    points[k] = weight > 0 ? sum * (1 / weight) : start + way * (length * k / 4);
                    var thick = 0f;
                    weight = 0;

                    foreach (var p in piece)
                    {
                        var s = V3.Dot(p - start, way) / length;
                        var w = Math.Max(0, 1 - Math.Abs(s - k / 4f) * 5);
                        var off = p - points[k];
                        thick += (off - way * V3.Dot(off, way)).Length * w;
                        weight += w;
                    }

                    radii[k] = Math.Max(0.012f, weight > 0 ? thick / weight : 0.02f);
                }

                limbs.Add((length * radii[0], new TreeLimb { Depth = 1, Points = points, Radii = radii }));
            }

            limbs.Sort((a, b) => b.size.CompareTo(a.size));

            for (var i = 0; i < Math.Min(most, limbs.Count); i++)
            {
                found.Add(limbs[i].limb);
            }

            return found;
        }
    }
}
