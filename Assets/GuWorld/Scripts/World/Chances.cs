using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// The random numbers the shaders' noise is made of (Resources/Shaders/Noise.hlsl): 256 x 256 cells. Each dot of the picture holds four of
    /// them, its own cell's and the next ones' (right, above, across), so that one look at it is enough for a whole patch.
    /// </summary>
    static class Chances
    {
        const int Side = 256;

        // Held here: what only the shaders know of is thrown away when the unused is cleared out.
        static Texture2D picture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Tell()
        {
            var own = new byte[Side * Side];
            var state = 0x9E3779B9u;

            for (var i = 0; i < own.Length; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                own[i] = (byte)(state >> 24);
            }

            var dots = new Color32[own.Length];

            for (var y = 0; y < Side; y++)
            {
                for (var x = 0; x < Side; x++)
                {
                    int right = (x + 1) % Side, above = (y + 1) % Side * Side;
                    dots[y * Side + x] = new Color32(own[y * Side + x], own[y * Side + right], own[above + x], own[above + right]);
                }
            }

            picture = new Texture2D(Side, Side, TextureFormat.RGBA32, false, true) { name = "Chances", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            picture.SetPixelData(dots, 0);
            picture.Apply(false, true);
            Shader.SetGlobalTexture("_GuChances", picture);
        }
    }
}
