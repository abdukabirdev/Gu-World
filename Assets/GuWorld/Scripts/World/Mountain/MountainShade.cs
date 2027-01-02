using System.Threading.Tasks;
using GuWorld.Core.Gen;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// The shadow the mountain throws on itself and on the land at its foot, kilometres long at dawn and at dusk, far beyond
    /// the reach of the engine's shadow map. A picture of the whole square, 1 where the sun (or the moon) comes, is swept on a
    /// worker thread for the light a little ahead of now; the shaders go from one picture to the next (Mountain.hlsl, GuSunAt).
    /// </summary>
    public sealed class MountainShade : MonoBehaviour
    {
        /// <summary>Dots a side: one for every sixteen metres or a little less.</summary>
        static int Size => Mathf.NextPowerOfTwo(Mathf.CeilToInt(Massif.Half * 2 / 16));
        static float Cell => Massif.Half * 2 / Size;
        /// <summary>Hours of the day from one picture to the next (two seconds of play).</summary>
        const float Ahead = 1 / 30f;

        static readonly int FirstId = Shader.PropertyToID("_GuShade"), NextId = Shader.PropertyToID("_GuShadeNext"), IsId = Shader.PropertyToID("_GuShadeIs");

        float[] land, edge;
        byte[] lit;
        Texture2D first, next, spare;
        float firstHour, nextHour, askedHour;
        Task work;
        bool whole;

        /// <summary>The heights it is thrown by (any thread).</summary>
        public static float[] Heights(ParallelOptions few)
        {
            int size = Size;
            float half = Massif.Half, cell = Cell;
            var heights = new float[size * size];
            Parallel.For(0, size, few, j =>
            {
                for (var i = 0; i < size; i++)
                {
                    heights[j * size + i] = Massif.Smooth(-half + (i + 0.5f) * cell, -half + (j + 0.5f) * cell);
                }
            });

            return heights;
        }

        public static void Make(Transform parent, float[] heights)
        {
            var made = new GameObject("Mountain's shadow");
            made.transform.SetParent(parent, false);
            var shade = made.AddComponent<MountainShade>();
            shade.land = heights;
            shade.edge = new float[heights.Length];
            shade.lit = new byte[heights.Length];
            shade.first = New();
            shade.next = New();
            shade.spare = New();
            shade.Ask(Atmosphere.Hour);
        }

        static Texture2D New() => new Texture2D(Size, Size, TextureFormat.R8, false, true) { name = "Mountain's shadow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };

        void OnDestroy()
        {
            Shader.SetGlobalVector(IsId, Vector4.zero);
            Destroy(first);
            Destroy(next);
            Destroy(spare);
        }

        void Ask(float hour)
        {
            askedHour = hour;
            var way = MountainAir.LightAt(hour);
            work = Task.Run(() => Sweep(way));
        }

        /// <summary>Row after row away from the light: how high the shadow of all that stood before reaches here.</summary>
        void Sweep(Vector3 way)
        {
            int size = Size;
            var wide = Mathf.Abs(way.x) >= Mathf.Abs(way.z);
            var major = wide ? way.x : way.z;
            var slant = (wide ? way.z : way.x) / Mathf.Max(1e-4f, Mathf.Abs(major));
            var toward = major >= 0 ? 1 : -1;
            var flat = Mathf.Max(1e-4f, Mathf.Sqrt(way.x * way.x + way.z * way.z));
            // How much the ray to the light rises from one row to the next.
            var rise = Cell * Mathf.Sqrt(1 + slant * slant) * Mathf.Max(way.y, 0.02f) / flat;

            for (var step = 0; step < size; step++)
            {
                var row = toward > 0 ? size - 1 - step : step;
                var before = row + toward;

                for (var c = 0; c < size; c++)
                {
                    var i = wide ? c * size + row : row * size + c;
                    var height = land[i];
                    var shadow = -10000f;

                    if (step > 0)
                    {
                        var at = c + slant;
                        var low = Mathf.FloorToInt(at);

                        if (low >= 0 && low < size - 1)
                        {
                            var k = at - low;
                            var a = edge[wide ? low * size + before : before * size + low];
                            var b = edge[wide ? (low + 1) * size + before : before * size + low + 1];
                            shadow = a + (b - a) * k - rise;
                        }
                    }

                    edge[i] = Mathf.Max(height, shadow);
                    lit[i] = (byte)(255 * (1 - Mathf.Clamp01((shadow - height) / 9)));
                }
            }
        }

        void Update()
        {
            var hour = Atmosphere.Hour;

            if (work != null && work.IsCompleted)
            {
                if (work.Exception != null)
                {
                    Debug.LogError("GU World: the mountain's shadow failed: " + work.Exception);
                    enabled = false;

                    return;
                }

                // What was asked is no longer near the time (the hour was turned): again, from here.
                if (Mathf.Abs(Mathf.DeltaAngle(askedHour * 15, hour * 15)) > 6 * Ahead * 15)
                {
                    whole = false;
                    Ask(hour);

                    return;
                }

                if (!whole || hour >= nextHour || nextHour - hour > 12)
                {
                    spare.SetPixelData(lit, 0);
                    spare.Apply(false);
                    (first, next, spare) = (next, spare, first);
                    firstHour = whole ? nextHour : askedHour - Ahead;
                    nextHour = askedHour;
                    Shader.SetGlobalTexture(FirstId, whole ? first : next);
                    Shader.SetGlobalTexture(NextId, next);
                    whole = true;
                    Ask(Mathf.Repeat(Mathf.Max(nextHour, hour) + Ahead, 24));
                }
            }

            Shader.SetGlobalVector(IsId, new Vector4(whole ? 1 : 0, Mathf.Clamp01(Mathf.InverseLerp(firstHour, nextHour, hour)), 0, 0));
        }
    }
}
