using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// What has become of the ground round the hero, as a picture the grass reads (Shaders/Grass): a dot each half
    /// metre, how burnt, wet, frozen and trodden it is there. Drawn again a few times a second while it changes.
    /// </summary>
    public sealed class GroundMap
    {
        const int Size = 128;
        const float Dot = 0.5f;
        static readonly int MapId = Shader.PropertyToID("_GuGround"), AtId = Shader.PropertyToID("_GuGroundAt");

        readonly Color32[] dots = new Color32[Size * Size];
        Texture2D map;
        float look;
        long drawn = long.MinValue;

        public void Update(Soil soil, Vector3 hero)
        {
            look -= Time.deltaTime;

            if (look > 0)
            {
                return;
            }

            look = 0.2f;
            // By steps of four metres, so the picture does not swim with the hero.
            var x0 = Mathf.Floor((hero.x - Size * Dot * 0.5f) / 4) * 4;
            var z0 = Mathf.Floor((hero.z - Size * Dot * 0.5f) / 4) * 4;
            var reach = Size * Dot;
            long now = 0;
            var any = false;

            foreach (var square in soil.Squares.Values)
            {
                if (Inside(soil, square, x0, z0, reach))
                {
                    any = true;
                    now = now * 31 + square.Version + square.X * 7919L + square.Z * 104729L;
                }
            }

            if (!any)
            {
                if (drawn != long.MinValue)
                {
                    drawn = long.MinValue;
                    Shader.SetGlobalVector(AtId, Vector4.zero);
                }

                return;
            }

            now = now * 31 + (long)(x0 * 13 + z0 * 7);

            if (now == drawn)
            {
                return;
            }

            drawn = now;
            System.Array.Clear(dots, 0, dots.Length);

            foreach (var square in soil.Squares.Values)
            {
                if (!Inside(soil, square, x0, z0, reach))
                {
                    continue;
                }

                var cx = soil.CornerOf(square.X) - x0;
                var cz = soil.CornerOf(square.Z) - z0;

                for (var j = 0; j < Soil.Nodes; j++)
                {
                    var row = Mathf.FloorToInt((cz + j * Soil.Step) / Dot);

                    if (row < 0 || row >= Size)
                    {
                        continue;
                    }

                    for (var i = 0; i < Soil.Nodes; i++)
                    {
                        var column = Mathf.FloorToInt((cx + i * Soil.Step) / Dot);

                        if (column < 0 || column >= Size)
                        {
                            continue;
                        }

                        var k = j * Soil.Nodes + i;
                        ref var dot = ref dots[row * Size + column];
                        dot.r = System.Math.Max(dot.r, square.Burnt[k]);
                        dot.g = System.Math.Max(dot.g, square.Wet[k]);
                        dot.b = System.Math.Max(dot.b, square.Frozen[k]);
                        dot.a = System.Math.Max(dot.a, square.Trodden[k]);
                    }
                }
            }

            if (map == null)
            {
                map = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true) { name = "Ground map", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            }

            map.SetPixels32(dots);
            map.Apply(false);
            Shader.SetGlobalTexture(MapId, map);
            Shader.SetGlobalVector(AtId, new Vector4(x0, z0, reach, 1));
        }

        static bool Inside(Soil soil, Soil.Square square, float x0, float z0, float reach)
        {
            var x = soil.CornerOf(square.X);
            var z = soil.CornerOf(square.Z);

            return x < x0 + reach && z < z0 + reach && x + Soil.Side > x0 && z + Soil.Side > z0;
        }

        public void Close()
        {
            Shader.SetGlobalVector(AtId, Vector4.zero);

            if (map != null)
            {
                Object.Destroy(map);
            }
        }
    }
}
