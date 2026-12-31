using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// Water in the hollows and ice on the streams: a flat face for each puddle at the height the rules say (rain
    /// fills it, it soaks away), a slab of ice for each floe and frozen puddle, solid while it is thick enough
    /// to bear.
    /// </summary>
    public sealed class WaterMarks
    {
        const float Near = 110;

        sealed class Mark
        {
            public GameObject Object;
            public MeshRenderer Renderer;
            public MeshCollider Solid;
            public bool Used;
        }

        readonly LivingField field;
        readonly Transform root;
        readonly Dictionary<object, Mark> marks = new Dictionary<object, Mark>();
        readonly Stack<Mark> spare = new Stack<Mark>();
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int ColourId = Shader.PropertyToID("_BaseColor");
        Material water, ice;
        Mesh slab;
        float look;

        public WaterMarks(LivingField field, Transform parent)
        {
            this.field = field;
            root = new GameObject("Puddles and ice").transform;
            root.SetParent(parent, false);
        }

        public void Update(Vector3 hero)
        {
            look -= Time.deltaTime;

            if (look > 0 || (marks.Count == 0 && field.Rules.Puddles.Count == 0 && field.Rules.Floes.Count == 0))
            {
                return;
            }

            look = 0.12f;

            foreach (var mark in marks.Values)
            {
                mark.Used = false;
            }

            foreach (var pool in field.Rules.Puddles)
            {
                if (pool.Level < 0.03f || !Close(pool.At, hero))
                {
                    continue;
                }

                var floor = field.Rules.Ground(pool.At.X, pool.At.Z);
                var mark = MarkOf(pool);
                var frozen = pool.Ice > 0.12f;
                mark.Object.transform.position = new Vector3(pool.At.X, floor + pool.Level, pool.At.Z);
                // The rim is where the hollow's own wall meets this height; a little wider, the ground hides the rest.
                mark.Object.transform.localScale = new Vector3(pool.Width * 1.12f, frozen ? 1 : 0.02f, pool.Width * 1.12f);
                Look(mark, frozen, pool.Ice, pool.Holds(80));
            }

            foreach (var floe in field.Rules.Floes)
            {
                if (!Close(floe.At, hero))
                {
                    continue;
                }

                var mark = MarkOf(floe);
                mark.Object.transform.position = new Vector3(floe.At.X, floe.At.Y + 0.03f, floe.At.Z);
                mark.Object.transform.localScale = new Vector3(floe.Radius, 1, floe.Radius);
                Look(mark, true, floe.Thick, floe.Holds(80));
            }

            foreach (var key in new List<object>(marks.Keys))
            {
                if (!marks[key].Used)
                {
                    marks[key].Object.SetActive(false);
                    spare.Push(marks[key]);
                    marks.Remove(key);
                }
            }
        }

        static bool Close(V3 at, Vector3 hero) => (at.X - hero.x) * (at.X - hero.x) + (at.Z - hero.z) * (at.Z - hero.z) < Near * Near;

        Mark MarkOf(object of)
        {
            if (!marks.TryGetValue(of, out var mark))
            {
                if (spare.Count > 0)
                {
                    mark = spare.Pop();
                }
                else
                {
                    var made = new GameObject("Water mark");
                    made.transform.SetParent(root, false);
                    made.AddComponent<MeshFilter>().sharedMesh = Slab();
                    mark = new Mark { Object = made, Renderer = made.AddComponent<MeshRenderer>(), Solid = made.AddComponent<MeshCollider>() };
                    mark.Solid.sharedMesh = Slab();
                    mark.Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                mark.Object.SetActive(true);
                marks[of] = mark;
            }

            mark.Used = true;

            return mark;
        }

        void Look(Mark mark, bool frozen, float thick, bool holds)
        {
            water = water != null ? water : Still();
            ice = ice != null ? ice : Models.Lit(new Color(0.66f, 0.78f, 0.86f), 0.82f);
            mark.Renderer.sharedMaterial = frozen ? ice : water;

            if (frozen)
            {
                block.SetColor(ColourId, Color.Lerp(new Color(0.42f, 0.55f, 0.62f), new Color(0.80f, 0.89f, 0.95f), thick));
                mark.Renderer.SetPropertyBlock(block);
            }
            else
            {
                mark.Renderer.SetPropertyBlock(null);
            }

            if (mark.Solid.enabled != (frozen && holds))
            {
                mark.Solid.enabled = frozen && holds;
            }
        }

        static Material Still()
        {
            var shader = Resources.Load<Shader>("Shaders/Puddle");

            return shader != null ? new Material(shader) { name = "Puddle" } : Models.Glow(new Color(0.10f, 0.13f, 0.14f, 0.86f), false, Texture2D.whiteTexture);
        }

        /// <summary>A round slab of radius one, eight centimetres thick, its rim a little uneven.</summary>
        Mesh Slab()
        {
            if (slab != null)
            {
                return slab;
            }

            const int n = 28;
            var at = new List<Vector3> { Vector3.zero };
            var normals = new List<Vector3> { Vector3.up };
            var uv = new List<Vector2> { new Vector2(0.5f, 0.5f) };
            var triangles = new List<int>();

            for (var i = 0; i < n; i++)
            {
                var a = i * Mathf.PI * 2 / n;
                var r = 1 + 0.05f * Mathf.Sin(a * 3 + 1) + 0.03f * Mathf.Sin(a * 7);
                var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                at.Add(p);
                normals.Add(Vector3.up);
                uv.Add(new Vector2(p.x * 0.5f + 0.5f, p.z * 0.5f + 0.5f));
                triangles.AddRange(new[] { 0, 1 + (i + 1) % n, 1 + i });
            }

            for (var i = 0; i < n; i++)
            {
                var top = at[1 + i];
                var next = at[1 + (i + 1) % n];
                var v = at.Count;
                var out_ = new Vector3(top.x, 0, top.z).normalized;
                at.AddRange(new[] { top, next, top + Vector3.down * 0.08f, next + Vector3.down * 0.08f });
                normals.AddRange(new[] { out_, out_, out_, out_ });
                uv.AddRange(new[] { Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.one * 0.5f });
                triangles.AddRange(new[] { v, v + 1, v + 2, v + 1, v + 3, v + 2 });
            }

            slab = new Mesh { name = "Slab" };
            slab.SetVertices(at);
            slab.SetNormals(normals);
            slab.SetUVs(0, uv);
            slab.SetTriangles(triangles, 0);
            slab.RecalculateBounds();

            return slab;
        }
    }
}
