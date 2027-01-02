using System.Threading.Tasks;
using GuWorld.Core.Gen;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace GuWorld.World
{
    /// <summary>
    /// The mountain as a map shows it: its heights and the distance to its waters' banks are reckoned once beside the game, the card draws the
    /// rest (Shaders/Map): any window of it, as near as one likes, with no picture kept of it.
    /// </summary>
    public static class MapPicture
    {
        const int Dots = 2048;
        static Texture2D high, wet;
        static Task making;
        static NativeArray<ushort> heights;
        static NativeArray<byte> banks;
        static readonly int WindowId = Shader.PropertyToID("_Window"), CornerId = Shader.PropertyToID("_Corner"), EdgeId = Shader.PropertyToID("_Edge");

        /// <summary>Begins to reckon it; asked again it does nothing.</summary>
        public static void Begin(WorldPlan plan)
        {
            if (making != null || high != null)
            {
                return;
            }

            heights = new NativeArray<ushort>(Dots * Dots, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            banks = new NativeArray<byte>(Dots * Dots * 2, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            making = Task.Run(() => Reckon(plan, heights, banks));
        }

        /// <summary>Whether it can be shown; the first time it is asked after the reckoning is done, it goes to the card.</summary>
        public static bool Ready
        {
            get
            {
                if (high != null)
                {
                    return true;
                }

                if (making == null || !making.IsCompleted)
                {
                    return false;
                }

                if (making.Exception != null)
                {
                    Debug.LogError("GU World: the map could not be drawn: " + making.Exception);
                }

                high = new Texture2D(Dots, Dots, TextureFormat.RHalf, false, true) { name = "Map: heights", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                high.SetPixelData(heights, 0);
                high.Apply(false, true);
                wet = new Texture2D(Dots, Dots, TextureFormat.RG16, false, true) { name = "Map: waters", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                wet.SetPixelData(banks, 0);
                wet.Apply(false, true);
                heights.Dispose();
                banks.Dispose();
                making = null;
                Shader.SetGlobalTexture("_GuMapHigh", high);
                Shader.SetGlobalTexture("_GuMapWet", wet);
                Shader.SetGlobalVector("_GuMapIs", new Vector4(1f / Dots, Dots, 0, 0));

                return true;
            }
        }

        static void Reckon(WorldPlan plan, NativeArray<ushort> heights, NativeArray<byte> banks)
        {
            var cell = Massif.Half * 2 / Dots;
            const float reach = 128;
            var off = new float[Dots * Dots];
            Parallel.For(0, Dots, new ParallelOptions { MaxDegreeOfParallelism = 3 }, j =>
            {
                for (var i = 0; i < Dots; i++)
                {
                    float x = (i + 0.5f) * cell - Massif.Half, z = (j + 0.5f) * cell - Massif.Half;
                    heights[j * Dots + i] = Mathf.FloatToHalf(Massif.Smooth(x, z));
                    off[j * Dots + i] = reach;
                }
            });

            foreach (var river in plan.Waters.Rivers)
            {
                for (var k = 0; k + 1 < river.Points.Count; k++)
                {
                    Vec2 a = river.Points[k], b = river.Points[k + 1];
                    float wa = river.Widths[k] * 0.5f, wb = river.Widths[k + 1] * 0.5f, far = Mathf.Max(wa, wb) + 50;
                    int x0 = Mathf.Max(0, (int)((Mathf.Min(a.X, b.X) - far + Massif.Half) / cell)), x1 = Mathf.Min(Dots - 1, (int)((Mathf.Max(a.X, b.X) + far + Massif.Half) / cell));
                    int z0 = Mathf.Max(0, (int)((Mathf.Min(a.Z, b.Z) - far + Massif.Half) / cell)), z1 = Mathf.Min(Dots - 1, (int)((Mathf.Max(a.Z, b.Z) + far + Massif.Half) / cell));
                    float dx = b.X - a.X, dz = b.Z - a.Z, long2 = Mathf.Max(1e-4f, dx * dx + dz * dz);

                    for (var j = z0; j <= z1; j++)
                    {
                        for (var i = x0; i <= x1; i++)
                        {
                            float x = (i + 0.5f) * cell - Massif.Half - a.X, z = (j + 0.5f) * cell - Massif.Half - a.Z;
                            var t = Mathf.Clamp01((x * dx + z * dz) / long2);
                            float ex = x - dx * t, ez = z - dz * t;
                            var d = Mathf.Sqrt(ex * ex + ez * ez) - (wa + (wb - wa) * t);
                            var n = j * Dots + i;
                            off[n] = Mathf.Min(off[n], d);
                        }
                    }
                }
            }

            foreach (var pool in plan.Waters.Pools)
            {
                var far = pool.Radius + 60;

                for (var j = Mathf.Max(0, (int)((pool.At.Z - far + Massif.Half) / cell)); j <= Mathf.Min(Dots - 1, (int)((pool.At.Z + far + Massif.Half) / cell)); j++)
                {
                    for (var i = Mathf.Max(0, (int)((pool.At.X - far + Massif.Half) / cell)); i <= Mathf.Min(Dots - 1, (int)((pool.At.X + far + Massif.Half) / cell)); i++)
                    {
                        float x = (i + 0.5f) * cell - Massif.Half - pool.At.X, z = (j + 0.5f) * cell - Massif.Half - pool.At.Z;
                        off[j * Dots + i] = Mathf.Min(off[j * Dots + i], Mathf.Sqrt(x * x + z * z) - pool.Radius);
                    }
                }
            }

            for (var j = 0; j < Dots; j++)
            {
                for (var i = 0; i < Dots; i++)
                {
                    float x = (i + 0.5f) * cell - Massif.Half, z = (j + 0.5f) * cell - Massif.Half;
                    var n = j * Dots + i;
                    banks[n * 2] = (byte)Mathf.Clamp(Mathf.RoundToInt((off[n] / 256 + 0.5f) * 255), 0, 255);
                    banks[n * 2 + 1] = (byte)(Massif.InMarsh(x, z) ? 255 : 0);
                }
            }
        }

        // ------------------------------------------------------------------ Shown

        /// <summary>A picture of it in the interface.</summary>
        /// <param name="corner">How round: 1 is a circle.</param>
        /// <param name="edge">A white ring at its edge, as a share of half its side.</param>
        public static RawImage Frame(string name, Transform parent, float corner, float edge)
        {
            var image = UI.UiKit.Rect(name, parent).gameObject.AddComponent<RawImage>();
            image.texture = Texture2D.whiteTexture;
            image.raycastTarget = false;
            image.material = new Material(Resources.Load<Shader>("Shaders/Map")) { name = name };
            image.material.SetFloat(CornerId, corner);
            image.material.SetFloat(EdgeId, edge);
            image.enabled = false;

            return image;
        }

        /// <summary>Which part of the mountain it shows: the middle and half its height, metres; how many times as wide as high it is.</summary>
        public static void Look(RawImage frame, float x, float z, float half, float wide = 1)
        {
            frame.enabled = Ready;
            frame.material.SetVector(WindowId, new Vector4(x, z, half, wide));
        }
    }
}
