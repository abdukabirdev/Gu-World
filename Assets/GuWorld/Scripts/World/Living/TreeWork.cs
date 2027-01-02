using System.Collections.Generic;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// What is made of a hurt tree's mesh, on a worker: its lost limbs taken off (each with the twigs and leaves that grow on
    /// it), its top riven, its trunk cut through or split in halves. The rules say what is gone (<see cref="TreeWounds"/>);
    /// this gives the pieces, in the tree's own space.
    /// </summary>
    public static class TreeWork
    {
        public sealed class Order
        {
            public CutMesh Whole, Solid;
            public bool[] Cards;
            public TreeShape Shape;
            public BoughGone[] Gone;
            /// <summary>From this number on, the lost limbs are wanted as pieces of their own.</summary>
            public int Wanted;
            /// <summary>Cut through at a height (own space), along a plane; 0: it stands.</summary>
            public bool Down, Uprooted, Halves;
            public float Cut;
            public V3 Plane;
            /// <summary>Its top was broken off before, at this height (0: it was not).</summary>
            public float Top;
            public V3 TopPlane;
            /// <summary>Riven from the top down to this height (0: it is not), the halves parted this way.</summary>
            public float SplitFrom;
            public V3 SplitWay;
            /// <summary>Riven by lightning, its middle charred; the number its fibres are laid by.</summary>
            public bool Seared;
            public int Seed;
            /// <summary>The cuts that did not go through, and how wide one may gape at the bark.</summary>
            public Wedge[] Notches = System.Array.Empty<Wedge>();
            public float Gape = 0.5f;
        }

        /// <summary>The pieces: what stands (a whole tree without some limbs, a stump), what comes down, of a tree split in two its other half, the limbs asked for.</summary>
        public sealed class Cutting
        {
            public Arrays Stands, Falls, Other, StandsSolid, FallsSolid, OtherSolid;
            /// <summary>What comes down as the cutter has it: it may be cut again (<see cref="Logs"/>).</summary>
            public CutMesh Fell, FellToo;
            public Arrays[] Limbs;
            /// <summary>How thick the trunk is where it was cut (own space), and the middle of it there.</summary>
            public float Radius;
            public V3 Middle;
            /// <summary>The part of the cuts' faces, after the tree's own parts (-1: there is none); those of splits and of beaten wounds.</summary>
            public int Faces = -1;
            public readonly List<int> Grain = new List<int>();
        }

        /// <summary>A mesh as the engine takes it, packed on the worker.</summary>
        public sealed class Arrays
        {
            public Vector3[] At, Normals;
            public Vector2[] Uv;
            public Color32[] Colours;
            public Vector4[] Stems, Ways;
            public int[][] Parts;
        }

        // ------------------------------------------------------------------ The worker's part

        public static Cutting Do(Order order)
        {
            var done = new Cutting();
            var shape = order.Shape;
            // The limbs' owners are worked out once for a mesh that is kept.
            Own(order.Whole, order.Cards, shape);
            var whole = order.Whole;

            if (order.Gone.Length > 0)
            {
                var (rest, limbs) = TreeCut.Prune(whole, order.Cards, shape, order.Gone, order.Wanted);
                whole = rest;
                done.Limbs = new Arrays[limbs.Length];

                for (var i = order.Wanted; i < limbs.Length; i++)
                {
                    done.Limbs[i] = limbs[i] != null && limbs[i].Triangles > 3 ? Pack(limbs[i]) : null;
                }
            }

            var beaten = -1;

            foreach (var wedge in order.Notches)
            {
                whole = TreeCut.Notch(whole, order.Cards, shape, wedge, order.Gape, ref beaten);
            }

            if (beaten >= 0)
            {
                done.Grain.Add(beaten);
            }

            var (stands, falls, other) = Parted(order, whole, order.Cards, true, out done.Radius, out var grain);

            if (grain >= 0)
            {
                done.Grain.Add(grain);
            }

            done.Stands = stands != null ? Pack(stands) : null;
            done.Falls = falls != null ? Pack(falls) : null;
            done.Other = other != null ? Pack(other) : null;
            (done.Fell, done.FellToo) = (falls, other);
            done.Faces = (stands ?? falls).Faces;
            done.Middle = TreeCut.Foot(shape, order.Down && !order.Uprooted ? order.Cut : 0);
            done.Radius = done.Radius > 0.01f ? done.Radius : shape.ThickAt(order.Cut);

            if (order.Solid != null)
            {
                var none = new bool[order.Solid.Parts.Length];
                Own(order.Solid, none, shape);
                var solid = order.Gone.Length > 0 ? TreeCut.Prune(order.Solid, none, shape, order.Gone, int.MaxValue).rest : order.Solid;
                (stands, falls, other) = Parted(order, solid, none, false, out _, out _);
                done.StandsSolid = stands != null && stands.Triangles > 3 ? Pack(stands) : null;
                done.FallsSolid = falls != null && falls.Triangles > 3 ? Pack(falls) : null;
                done.OtherSolid = other != null && other.Triangles > 3 ? Pack(other) : null;
            }

            return done;
        }

        static (CutMesh stands, CutMesh falls, CutMesh other) Parted(Order order, CutMesh whole, bool[] cards, bool fine, out float radius, out int grain)
        {
            var shape = order.Shape;
            radius = 0;
            grain = -1;

            if (order.SplitFrom > 0 && !order.Halves)
            {
                // Its top stands open: the two sides lean apart from where the split ends.
                var (below, back, front) = TreeCut.Split(whole, cards, shape, order.SplitFrom, order.SplitWay, out grain, fine, order.Seared, order.Seed);
                var foot = TreeCut.Foot(shape, order.SplitFrom);
                var over = Mathf.Max(0.4f, (shape.Trunk.Tip.Y - order.SplitFrom) * 0.35f);
                TreeCut.Bend(front, foot, order.SplitWay, 0.24f, over);
                TreeCut.Bend(back, foot, order.SplitWay * -1, 0.19f, over);
                below.Append(front);
                below.Append(back);
                whole = below;
            }

            if (!order.Down)
            {
                return (whole, null, null);
            }

            if (order.Top > 0)
            {
                whole = TreeCut.Through(whole, cards, shape, TreeCut.Foot(shape, order.Top), order.TopPlane).below;
            }

            if (order.Uprooted)
            {
                return (null, whole, null);
            }

            if (order.Halves)
            {
                var (below, back, front) = TreeCut.Split(whole, cards, shape, order.Cut, order.SplitWay, out grain, fine, order.Seared, order.Seed, true);
                radius = shape.Trunk.ThickOn(Mathf.Clamp01(order.Cut / Mathf.Max(0.1f, shape.Trunk.Tip.Y)));

                return (below, front, back);
            }

            CutMesh stump, trunk;
            (stump, trunk, radius) = TreeCut.Through(whole, cards, shape, TreeCut.Foot(shape, order.Cut), order.Plane);

            return (stump, trunk, null);
        }

        static void Own(CutMesh mesh, bool[] cards, TreeShape shape)
        {
            lock (mesh)
            {
                if (mesh.Owner == null)
                {
                    TreeCut.Own(mesh, cards, shape);
                }
            }
        }

        public static Arrays Pack(CutMesh cut)
        {
            var count = cut.At.Count;
            var made = new Arrays { At = new Vector3[count], Normals = new Vector3[count], Uv = new Vector2[count], Colours = new Color32[count], Parts = new int[cut.Parts.Length][] };

            for (var i = 0; i < count; i++)
            {
                made.At[i] = LivingField.From(cut.At[i]);
                made.Normals[i] = LivingField.From(cut.Normal[i]);
                made.Uv[i] = new Vector2(cut.Uv[i].X, cut.Uv[i].Z);
                made.Colours[i] = new Color(cut.Colour[i * 4], cut.Colour[i * 4 + 1], cut.Colour[i * 4 + 2], cut.Colour[i * 4 + 3]);
            }

            if (cut.Stemmed)
            {
                made.Stems = new Vector4[count];
                made.Ways = new Vector4[count];

                for (var i = 0; i < count; i++)
                {
                    made.Stems[i] = new Vector4(cut.Stem[i * 4], cut.Stem[i * 4 + 1], cut.Stem[i * 4 + 2], cut.Stem[i * 4 + 3]);
                    made.Ways[i] = new Vector4(cut.Way[i * 4], cut.Way[i * 4 + 1], cut.Way[i * 4 + 2], cut.Way[i * 4 + 3]);
                }
            }

            for (var p = 0; p < made.Parts.Length; p++)
            {
                made.Parts[p] = cut.Parts[p].ToArray();
            }

            return made;
        }

        // ------------------------------------------------------------------ The main thread's part

        /// <summary>Meshes read lately: a tree is struck again and again, and its limbs are told apart once.</summary>
        static readonly List<(Mesh mesh, CutMesh read)> kept = new List<(Mesh, CutMesh)>();
        const int Most = 10;

        /// <summary>A mesh's arrays as the cutter takes them, from the ones read lately or afresh. They are not to be changed.</summary>
        public static CutMesh Taken(Mesh mesh)
        {
            for (var i = 0; i < kept.Count; i++)
            {
                if (kept[i].mesh == mesh)
                {
                    var found = kept[i];
                    kept.RemoveAt(i);
                    kept.Add(found);

                    return found.read;
                }
            }

            var read = Read(mesh);
            kept.Add((mesh, read));

            if (kept.Count > Most)
            {
                kept.RemoveAt(0);
            }

            return read;
        }

        /// <summary>A mesh's arrays as the cutter takes them (the main thread's part of the work: a copy).</summary>
        public static CutMesh Read(Mesh mesh)
        {
            var parts = mesh.subMeshCount;
            // The boughs painted on cards bring two more sets of numbers (see Forest.MeshOf): without them their corners fly apart.
            var stemmed = mesh.HasVertexAttribute(VertexAttribute.TexCoord1) && mesh.HasVertexAttribute(VertexAttribute.TexCoord2);
            var cut = new CutMesh(parts, stemmed);
            var at = mesh.vertices;
            var normals = mesh.normals;
            var uv = mesh.uv;
            var colours = mesh.colors32;
            var stems = new List<Vector4>();
            var ways = new List<Vector4>();
            float[] stem = new float[4], way = new float[4];

            if (stemmed)
            {
                mesh.GetUVs(1, stems);
                mesh.GetUVs(2, ways);
            }

            for (var i = 0; i < at.Length; i++)
            {
                var n = i < normals.Length ? normals[i] : Vector3.up;
                var t = i < uv.Length ? uv[i] : Vector2.zero;
                var c = i < colours.Length ? colours[i] : new Color32(255, 255, 255, 255);
                cut.Add(LivingField.To(at[i]), LivingField.To(n), new Vec2(t.x, t.y), c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);

                if (stemmed && i < stems.Count && i < ways.Count)
                {
                    for (var k = 0; k < 4; k++)
                    {
                        stem[k] = stems[i][k];
                        way[k] = ways[i][k];
                    }

                    cut.Stems(i, stem, way);
                }
            }

            for (var p = 0; p < parts; p++)
            {
                cut.Parts[p].AddRange(mesh.GetTriangles(p));
            }

            return cut;
        }

        public static Mesh Make(CutMesh cut, string name) => Make(Pack(cut), name);

        public static Mesh Make(Arrays arrays, string name)
        {
            var mesh = new Mesh { name = name, indexFormat = arrays.At.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = arrays.At;
            mesh.normals = arrays.Normals;
            mesh.uv = arrays.Uv;
            mesh.colors32 = arrays.Colours;

            if (arrays.Stems != null)
            {
                mesh.SetUVs(1, arrays.Stems);
                mesh.SetUVs(2, arrays.Ways);
            }

            mesh.subMeshCount = arrays.Parts.Length;

            for (var p = 0; p < arrays.Parts.Length; p++)
            {
                mesh.SetTriangles(arrays.Parts[p], p, false);
            }

            mesh.RecalculateBounds();

            if (arrays.Stems != null)
            {
                // The cards turn to the eye: they reach out of the box of their corners.
                var box = mesh.bounds;
                box.Expand(2);
                mesh.bounds = box;
            }

            return mesh;
        }
    }
}
