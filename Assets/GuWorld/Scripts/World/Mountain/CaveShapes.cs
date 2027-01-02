using System.Collections.Generic;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>The small things of a cave, made of corners here: moon orchids, crystals, mushrooms, icicles of stone, the disc of a spring, its sparks.</summary>
    static class CaveShapes
    {
        static readonly Dictionary<string, Mesh> made = new Dictionary<string, Mesh>();

        sealed class Maker
        {
            readonly List<Vector3> places = new List<Vector3>();
            readonly List<Color> colours = new List<Color>();
            readonly List<int> faces = new List<int>();

            public void Face(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
            {
                faces.Add(places.Count);
                faces.Add(places.Count + 1);
                faces.Add(places.Count + 2);
                places.AddRange(new[] { a, b, c });
                colours.AddRange(new[] { ca, cb, cc });
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color low, Color high)
            {
                Face(a, b, c, low, low, high);
                Face(a, c, d, low, high, high);
            }

            public Mesh Done(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(places);
                mesh.SetColors(colours);
                mesh.SetTriangles(faces, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                return mesh;
            }
        }

        static Mesh Once(string name, System.Action<Maker, System.Random> make)
        {
            if (!made.TryGetValue(name, out var mesh) || mesh == null)
            {
                var maker = new Maker();
                make(maker, new System.Random(name.GetHashCode() & 0xffff));
                made[name] = mesh = maker.Done(name);
            }

            return mesh;
        }

        static float Range(System.Random random, float from, float to) => from + (to - from) * (float)random.NextDouble();

        static Vector3 Round(float angle, float far, float high) => new Vector3(Mathf.Cos(angle) * far, high, Mathf.Sin(angle) * far);

        /// <summary>A moon orchid: a tuft of narrow leaves, a bent stem, flowers of curved petals like a young moon that give light.</summary>
        public static Mesh Orchid(int kind) => Once("Moon orchid " + kind, (maker, random) =>
        {
            Color leaf = new Color(0.050f, 0.115f, 0.075f, 0.02f), tip = new Color(0.10f, 0.22f, 0.19f, 0.10f);

            for (var i = 0; i < 4 + kind; i++)
            {
                float a = i * 2.4f + Range(random, -0.3f, 0.3f), far = Range(random, 0.14f, 0.26f), high = Range(random, 0.10f, 0.22f), wide = Range(random, 0.012f, 0.020f);
                var side = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * wide;
                Vector3 foot = Round(a, 0.01f, 0), bend = Round(a, far * 0.55f, high), end = Round(a, far, high * 0.72f);
                maker.Quad(foot - side, foot + side, bend + side, bend - side, leaf, tip);
                maker.Face(bend - side, bend + side, end, tip, tip, tip);
            }

            for (var s = 0; s < 1 + kind % 2 + (kind == 3 ? 1 : 0); s++)
            {
                float a = s * 2.5f + kind, lean = Range(random, 0.05f, 0.12f), tall = Range(random, 0.30f, 0.46f);
                var was = Vector3.zero;
                const int parts = 5;

                for (var i = 1; i <= parts; i++)
                {
                    var t = i / (float)parts;
                    var at = Round(a, lean * t * t * 1.6f, tall * (t - 0.12f * t * t));
                    var side = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.0045f;
                    var away = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.0045f;
                    maker.Quad(was - side, was + side, at + side, at - side, leaf, tip);
                    maker.Quad(was - away, was + away, at + away, at - away, leaf, tip);

                    if (i >= 3)
                    {
                        Bloom(maker, random, at, a + (i - 4) * 1.9f, i == parts ? 0.060f : 0.052f);
                    }

                    was = at;
                }
            }
        });

        static void Bloom(Maker maker, System.Random random, Vector3 at, float turned, float size)
        {
            Color heart = new Color(0.86f, 0.90f, 1, 1), petal = new Color(0.52f, 0.62f, 0.98f, 0.85f), edge = new Color(0.34f, 0.40f, 0.86f, 0.55f);
            var turn = Quaternion.Euler(0, -turned * Mathf.Rad2Deg, 0) * Quaternion.Euler(0, 0, -62);

            for (var p = 0; p < 5; p++)
            {
                var a = p * Mathf.PI * 2 / 5 + Range(random, -0.1f, 0.1f);
                var long_ = size * (p == 0 ? 1.25f : 1);
                // Each bends over to one side: a sickle.
                Vector3 mid = Round(a, long_ * 0.55f, size * 0.16f), end = Round(a + 0.42f, long_ * 1.1f, size * 0.02f);
                var wide = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * size * 0.27f;
                Vector3 T(Vector3 v) => at + turn * v;
                maker.Face(T(Vector3.zero), T(mid - wide), T(mid + wide), heart, petal, petal);
                maker.Face(T(mid - wide), T(end), T(mid + wide), petal, edge, petal);
            }
        }

        /// <summary>A crystal: six uneven sides, broken to a slanting point; it is brightest at its heart.</summary>
        public static Mesh Crystal(int kind) => Once("Crystal " + kind, (maker, random) =>
        {
            const int round = 6;
            Color foot = new Color(0.30f, 0.36f, 0.40f, 0.18f), body = new Color(0.62f, 0.72f, 0.78f, 0.55f), top = new Color(0.90f, 0.97f, 1, 1);
            var far = new float[round];
            var tall = new float[round];
            var thick = 0.085f + 0.030f * kind;

            for (var i = 0; i < round; i++)
            {
                (far[i], tall[i]) = (thick * Range(random, 0.78f, 1.2f), Range(random, 0.62f, 0.84f));
            }

            var point = Round(Range(random, 0, 6.28f), thick * 0.4f, 1);

            for (var i = 0; i < round; i++)
            {
                int j = (i + 1) % round;
                float a = i * Mathf.PI * 2 / round, b = j * Mathf.PI * 2 / round;
                Vector3 p = Round(a, far[i] * 0.86f, 0), q = Round(b, far[j] * 0.86f, 0), r = Round(b, far[j], tall[j]), s = Round(a, far[i], tall[i]);
                maker.Quad(q, p, s, r, foot, body);
                maker.Face(s, point, r, body, top, body);
            }
        });

        /// <summary>A pale mushroom, its cap lit from beneath.</summary>
        public static Mesh Mushroom() => Once("Cave mushroom", (maker, random) =>
        {
            const int round = 8;
            Color stem = new Color(0.34f, 0.36f, 0.32f, 0.25f), under = new Color(0.55f, 0.72f, 0.60f, 1), cap = new Color(0.26f, 0.30f, 0.26f, 0.28f), rim = new Color(0.50f, 0.66f, 0.56f, 0.8f);
            const float high = 0.17f, wide = 0.105f;

            for (var i = 0; i < round; i++)
            {
                float a = i * Mathf.PI * 2 / round, b = (i + 1) * Mathf.PI * 2 / round;
                Vector3 sway = new Vector3(0.016f, 0, 0.008f), top = new Vector3(0, high, 0) + sway;
                maker.Quad(Round(b, 0.020f, 0), Round(a, 0.020f, 0), Round(a, 0.014f, high) + sway, Round(b, 0.014f, high) + sway, stem, under);
                maker.Face(Round(a, wide, high - 0.022f) + sway, Round(b, wide, high - 0.022f) + sway, top, rim, rim, under);
                Vector3 m0 = Round(a, wide * 0.72f, high + 0.030f) + sway, m1 = Round(b, wide * 0.72f, high + 0.030f) + sway;
                maker.Quad(Round(b, wide, high - 0.022f) + sway, Round(a, wide, high - 0.022f) + sway, m0, m1, rim, cap);
                maker.Face(m0, top + Vector3.up * 0.052f, m1, cap, cap, cap);
            }
        });

        /// <summary>An icicle of stone, a metre long, thick where it hangs; its colours are those of the walls (wet, open, level).</summary>
        public static Mesh Icicle() => Once("Icicle of stone", (maker, random) =>
        {
            const int round = 7, high = 5;
            var rings = new Vector3[high + 1, round];

            for (var j = 0; j <= high; j++)
            {
                var t = j / (float)high;

                for (var i = 0; i < round; i++)
                {
                    rings[j, i] = Round(i * Mathf.PI * 2 / round, 0.17f * Mathf.Pow(1 - t, 0.8f) * Range(random, 0.78f, 1.2f) + 0.10f * Mathf.Exp(-t * 9) + 0.004f, t) + new Vector3(0.03f * Mathf.Sin(t * 5), 0, 0.02f * Mathf.Sin(t * 7));
                }
            }

            for (var j = 0; j < high; j++)
            {
                // (The last number: out of doors. These hang within.)
                Color low = new Color(0.35f + 0.1f * j, 0.55f + 0.08f * j, 0, 0), up = new Color(0.45f + 0.1f * j, 0.63f + 0.07f * j, 0, 0);

                for (var i = 0; i < round; i++)
                {
                    var n = (i + 1) % round;
                    maker.Quad(rings[j, n], rings[j, i], rings[j + 1, i], rings[j + 1, n], low, up);
                }
            }
        });

        /// <summary>A flat disc of radius one.</summary>
        public static Mesh Disc()
        {
            if (made.TryGetValue("Disc", out var known) && known != null)
            {
                return known;
            }

            const int round = 40;
            var places = new Vector3[round + 1];
            var faces = new int[round * 3];

            for (var i = 0; i < round; i++)
            {
                places[i + 1] = Round(i * Mathf.PI * 2 / round, 1, 0);
                (faces[i * 3], faces[i * 3 + 1], faces[i * 3 + 2]) = (0, (i + 1) % round + 1, i + 1);
            }

            var mesh = new Mesh { name = "Disc", vertices = places, triangles = faces };
            mesh.RecalculateBounds();

            return made["Disc"] = mesh;
        }

        /// <summary>Sparks over a spring (Shaders/Motes): four corners in one place to each.</summary>
        public static Mesh Motes(float radius, int many, float high)
        {
            var random = new System.Random(5);
            var places = new List<Vector3>();
            var own = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new List<int>();

            for (var i = 0; i < many; i++)
            {
                var at = Round(Range(random, 0, 6.28f), radius * Mathf.Sqrt((float)random.NextDouble()) * (i % 3 == 0 ? 1.5f : 0.8f), 0);
                var kind = new Vector3(Range(random, 0.25f, 0.9f), (float)random.NextDouble(), Range(random, 0.012f, 0.034f));
                var first = places.Count;

                for (var k = 0; k < 4; k++)
                {
                    places.Add(at);
                    own.Add(kind);
                    uv.Add(new Vector2(k == 1 || k == 2 ? 1 : 0, k >= 2 ? 1 : 0));
                }

                faces.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }

            var mesh = new Mesh { name = "Motes" };
            mesh.SetVertices(places);
            mesh.SetNormals(own);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(faces, 0);
            mesh.bounds = new Bounds(Vector3.up * high * 0.5f, new Vector3(radius * 4, high + 2, radius * 4));

            return mesh;
        }
    }
}
