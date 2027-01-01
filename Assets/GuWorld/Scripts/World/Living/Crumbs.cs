using System.Collections.Generic;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// What lies on changed ground: lumps and pebbles on the spoil and round it in the grass, coals and heaps of ash where fire has
    /// gone. Nothing is remembered of them: a place's own numbers and the state of its ground say what lies there, the same
    /// every time. Made anew for a square of ground when that changes, near the eye only, and drawn in a few batches.
    /// </summary>
    public sealed class Crumbs
    {
        struct Bit
        {
            public Vector3 At;
            public Quaternion Turn;
            public Vector3 Size;
            public Vector4 Tell;
            public Clods.Form Form;
            public float Seen;
        }

        sealed class Square
        {
            public int Version;
            public readonly List<Bit> Bits = new List<Bit>();
            public Vector3 Middle;
        }

        /// <summary>The numbers the lumps' shader knows coal and ash by, after the thirteen earths.</summary>
        public const int Coal = 13, Ash = 14;
        const int Batch = 480;
        const float Reach = 42;

        readonly LivingField field;
        readonly Clods clods;
        readonly Dictionary<long, Square> squares = new Dictionary<long, Square>();
        readonly Dictionary<Mesh, List<Bit>> sorted = new Dictionary<Mesh, List<Bit>>();
        readonly List<(Mesh mesh, Matrix4x4[] places, Vector4[] tells, int count, bool near)> batches = new List<(Mesh, Matrix4x4[], Vector4[], int, bool)>();
        readonly List<MaterialPropertyBlock> blocks = new List<MaterialPropertyBlock>();
        static readonly int LumpId = Shader.PropertyToID("_Lump");
        Vector3 drawnFrom = new Vector3(1e6f, 0, 0);
        float look;
        bool changed;

        public Crumbs(LivingField field, Clods clods)
        {
            this.field = field;
            this.clods = clods;
        }

        /// <summary>A number of a place's own, 0–1.</summary>
        static float Own(int a, int b, int c) => (((uint)a * 73856093u ^ (uint)b * 19349663u ^ (uint)c * 83492791u) * 2654435761u >> 8) / 16777216f;

        public void Update(Vector3 eye)
        {
            look -= Time.unscaledDeltaTime;

            if (look <= 0)
            {
                look = 0.2f;
                Around(eye);
            }

            if (changed || (eye - drawnFrom).sqrMagnitude > 2.5f * 2.5f)
            {
                changed = false;
                drawnFrom = eye;
                Sort(eye);
            }

            if (clods.Material == null)
            {
                return;
            }

            for (var i = 0; i < batches.Count; i++)
            {
                var (mesh, places, _, count, near) = batches[i];
                Graphics.DrawMeshInstanced(mesh, 0, clods.Material, places, count, blocks[i], near && Quality.Level >= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off, true);
            }
        }

        void Around(Vector3 eye)
        {
            var soil = field.Rules.Soil;
            var made = 0;

            foreach (var pair in soil.Squares)
            {
                var square = pair.Value;
                var middle = new Vector3(soil.CornerOf(square.X) + Soil.Side * 0.5f, 0, soil.CornerOf(square.Z) + Soil.Side * 0.5f);

                if ((middle.x - eye.x) * (middle.x - eye.x) + (middle.z - eye.z) * (middle.z - eye.z) > (Reach + 6) * (Reach + 6))
                {
                    continue;
                }

                if (squares.TryGetValue(pair.Key, out var known) && known.Version == square.Version)
                {
                    continue;
                }

                if (++made > 3)
                {
                    // The rest the next time.
                    look = 0;
                    break;
                }

                known = known ?? new Square();
                squares[pair.Key] = known;
                known.Middle = middle;
                Strew(soil, square, known.Bits);
                known.Version = missing ? -1 : square.Version;
                changed = true;
            }

            if (squares.Count <= 0)
            {
                return;
            }

            List<long> gone = null;

            foreach (var pair in squares)
            {
                var off = pair.Value.Middle - eye;

                if (off.x * off.x + off.z * off.z > (Reach + 20) * (Reach + 20) || !soil.Squares.ContainsKey(pair.Key))
                {
                    (gone = gone ?? new List<long>()).Add(pair.Key);
                }
            }

            if (gone != null)
            {
                gone.ForEach(key => squares.Remove(key));
                changed = true;
            }
        }

        bool missing;

        /// <summary>A shape by name; while it is being read the square is left to be made again.</summary>
        Clods.Form Named(string name)
        {
            var form = clods.Of(name, out var there);
            missing |= form == null && there;

            return form;
        }

        void Strew(Soil soil, Soil.Square square, List<Bit> bits)
        {
            bits.Clear();
            missing = false;
            float x0 = soil.CornerOf(square.X), z0 = soil.CornerOf(square.Z);
            var tries = Quality.Level >= 2 ? 620 : Quality.Level == 1 ? 420 : 160;

            for (var i = 0; i < tries; i++)
            {
                int a = square.X * 1021 + i, b = square.Z * 797 - i;
                float x = x0 + Own(a, b, 1) * Soil.Side, z = z0 + Own(a, b, 2) * Soil.Side;
                var rise = soil.Height(x, z);
                var burnt = soil.StateAt(x, z, out _);
                var draw = Own(a, b, 3);
                Bit bit;

                if (burnt.Burnt > 0.62f && rise > -0.05f)
                {
                    // Coals lie thick, a heap of ash here and there; the rain takes the ash.
                    if (draw < 0.45f)
                    {
                        var size = 0.03f + 0.08f * Own(a, b, 4) * Own(a, b, 5);
                        bit = new Bit { Form = Named("Charcoal_" + (1 + i % 4)), Size = Vector3.one * size, Tell = new Vector4(Coal, 0, 0, draw * 20), Seen = size < 0.06f ? 15 : 24 };
                    }
                    else if (draw > 0.982f && burnt.Wet < 0.5f)
                    {
                        // Low, soft-edged and sunk a little: a heap that stands up looks like a crumpled sheet.
                        var size = 0.35f + 0.5f * Own(a, b, 4);
                        bit = new Bit { Form = Named("Ash_Pile_" + (1 + i % 3)), Size = new Vector3(size, size * 0.55f, size), Tell = new Vector4(Ash, 0, 0, draw * 20), Seen = 42 };
                        bit.At = new Vector3(x, 0, z);
                        Lay(ref bit, a, b, -0.3f);

                        if (bit.Form != null)
                        {
                            bits.Add(bit);
                        }

                        continue;
                    }
                    else
                    {
                        continue;
                    }
                }
                else
                {
                    if (rise < -0.03f)
                    {
                        // The floor of a pit: what has slid down its walls.
                        if (draw > 0.10f)
                        {
                            continue;
                        }
                    }
                    else
                    {
                        // On the spoil, and as far as a lump may have rolled off it into the grass.
                        var spoil = Mathf.Max(rise, 0.55f * soil.Height(x + (Own(a, b, 6) - 0.5f) * 1.7f, z + (Own(a, b, 7) - 0.5f) * 1.7f));

                        if (spoil < 0.02f || draw > 0.12f + spoil * 5)
                        {
                            continue;
                        }
                    }

                    var earth = soil.Loose(x, z, rise);
                    var big = Own(a, b, 4);
                    var size = 0.025f + 0.15f * big * big * big + 0.03f * Own(a, b, 5);
                    bit = new Bit { Form = clods.Of(earth, size < 0.05f, i), Size = Vector3.one * size, Tell = new Vector4(Beds.NumberOf(earth), burnt.Wet > 0.05f ? burnt.Wet * 0.7f : -0.45f, burnt.Frozen, draw * 90), Seen = size < 0.05f ? 14 : size < 0.1f ? 25 : 42 };
                }

                if (bit.Form == null)
                {
                    continue;
                }

                bit.At = new Vector3(x, 0, z);
                Lay(ref bit, a, b, 0.22f);
                bits.Add(bit);
            }
        }

        /// <summary>Puts a thing down on the ground as it lies there: on its broad side, turned any way, sunk in a little.</summary>
        void Lay(ref Bit bit, int a, int b, float stands)
        {
            const float d = 0.12f;
            var y = Ground.SampleHeight(bit.At);
            var n = new Vector3(y - Ground.SampleHeight(bit.At + new Vector3(d, 0, 0)), d, y - Ground.SampleHeight(bit.At + new Vector3(0, 0, d))).normalized;
            bit.At.y = y + bit.Size.y * (bit.Form?.Tall ?? 0) * stands;
            bit.Turn = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(stands > 0 ? Own(a, b, 8) * 30 - 15 : 0, Own(a, b, 9) * 360, stands > 0 ? Own(a, b, 10) * 30 - 15 : 0);
        }

        /// <summary>What is seen from here goes into batches: the same until one has gone some steps.</summary>
        void Sort(Vector3 eye)
        {
            foreach (var list in sorted.Values)
            {
                list.Clear();
            }

            foreach (var square in squares.Values)
            {
                foreach (var bit in square.Bits)
                {
                    var far = (bit.At - eye).sqrMagnitude;

                    if (bit.Form == null || far > bit.Seen * bit.Seen)
                    {
                        continue;
                    }

                    var mesh = far < 9 * 9 ? bit.Form.Near : bit.Form.Far;

                    if (!sorted.TryGetValue(mesh, out var list))
                    {
                        sorted[mesh] = list = new List<Bit>();
                    }

                    list.Add(bit);
                }
            }

            var used = 0;

            foreach (var pair in sorted)
            {
                for (var from = 0; from < pair.Value.Count; from += Batch)
                {
                    if (used == batches.Count)
                    {
                        batches.Add((null, new Matrix4x4[Batch], new Vector4[Batch], 0, false));
                        blocks.Add(new MaterialPropertyBlock());
                    }

                    var (_, places, tells, _, _) = batches[used];
                    var n = Mathf.Min(Batch, pair.Value.Count - from);
                    var large = false;

                    for (var i = 0; i < n; i++)
                    {
                        var bit = pair.Value[from + i];
                        places[i] = Matrix4x4.TRS(bit.At, bit.Turn, bit.Size);
                        tells[i] = bit.Tell;
                        large |= bit.Seen > 40;
                    }

                    blocks[used].SetVectorArray(LumpId, tells);
                    batches[used] = (pair.Key, places, tells, n, large);
                    used++;
                }
            }

            if (used < batches.Count)
            {
                batches.RemoveRange(used, batches.Count - used);
                blocks.RemoveRange(used, blocks.Count - used);
            }
        }
    }
}
