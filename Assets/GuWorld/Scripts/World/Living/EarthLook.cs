using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// Gives the shaders the thirteen earths (Resources/Shaders/Earth.hlsl): their pictures from Resources/Ground one over another in
    /// two arrays, the colours they take in a pit, wet, frozen and burnt, and what lies under every kind of place
    /// (<see cref="Beds"/>). One table for digging, drawing and throwing: change it there and all three change.
    /// </summary>
    public static class EarthLook
    {
        static Texture2DArray colours, reliefs;

        public static void Tell()
        {
            if (colours == null)
            {
                colours = Gather("_c");
                reliefs = Gather("_n");
            }

            Shader.SetGlobalTexture("_GuEarths", colours);
            Shader.SetGlobalTexture("_GuEarthReliefs", reliefs);
            Shader.SetGlobalTexture("_GuMarks", Resources.Load<Texture2D>("Ground/marks"));
            var count = Beds.Earths.Length;
            Vector4[] pit = new Vector4[count], wet = new Vector4[count], cold = new Vector4[count], burnt = new Vector4[count];

            for (var i = 0; i < count; i++)
            {
                var earth = Beds.Earths[i];
                var dry = Colour(earth.Dry);

                // The picture's own mean is the dry earth: what it is multiplied by brings it to each of the others.
                Vector4 Over(int to, float w)
                {
                    var c = Colour(to);

                    return new Vector4(c.r / dry.r, c.g / dry.g, c.b / dry.b, w);
                }

                pit[i] = Over(earth.Pit, earth.Gloss);
                wet[i] = Over(earth.Wet, earth.Rock ? 4 : 2);
                cold[i] = Over(earth.Frozen, earth.Relief);
                burnt[i] = Over(earth.Burnt, 0);
            }

            Shader.SetGlobalVectorArray("_GuEarthPit", pit);
            Shader.SetGlobalVectorArray("_GuEarthWet", wet);
            Shader.SetGlobalVectorArray("_GuEarthCold", cold);
            Shader.SetGlobalVectorArray("_GuEarthBurnt", burnt);
            // As many as the shader keeps room for (GU_BEDS).
            Vector4[] to_ = new Vector4[16], of = new Vector4[16], last = new Vector4[16];

            for (var i = 0; i < 16; i++)
            {
                var bed = Beds.All[Mathf.Min(i, Beds.All.Length - 1)];

                for (var k = 0; k < 4; k++)
                {
                    to_[i][k] = k < bed.To.Length ? bed.To[k] : 1e6f;
                    of[i][k] = Beds.NumberOf(bed.Of[Mathf.Min(k, bed.Of.Length - 1)]);
                }

                last[i].x = Beds.NumberOf(bed.Of[bed.Of.Length - 1]);
            }

            Shader.SetGlobalVectorArray("_GuBedTo", to_);
            Shader.SetGlobalVectorArray("_GuBedOf", of);
            Shader.SetGlobalVectorArray("_GuBedLast", last);
        }

        /// <summary>A colour as the eye counts it.</summary>
        public static Color Seen(int rgb) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>A colour as light, not as the eye counts it.</summary>
        public static Color Colour(int rgb) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f).linear;

        /// <summary>One picture of every earth, all of a size, one over another on the card; the single ones are let go.</summary>
        static Texture2DArray Gather(string which)
        {
            Texture2DArray all = null;

            // Over them all, sand as it lies level: its own picture is of a cut through its layers.
            for (var i = 0; i <= Beds.Earths.Length; i++)
            {
                var name = "Ground/" + (i < Beds.Earths.Length ? Beds.Earths[i].Matter.ToString() : "SandTop") + which;
                var one = Resources.Load<Texture2D>(name);

                if (one == null)
                {
                    Debug.LogWarning("GU World: no picture " + name);
                    continue;
                }

                if (all == null)
                {
                    all = new Texture2DArray(one.width, one.height, Beds.Earths.Length + 1, one.graphicsFormat, UnityEngine.Experimental.Rendering.TextureCreationFlags.MipChain)
                    {
                        name = "Earths" + which, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave,
                    };
                    all.Apply(false, true);
                }

                if (one.width == all.width && one.height == all.height && one.graphicsFormat == all.graphicsFormat && one.mipmapCount == all.mipmapCount)
                {
                    Graphics.CopyTexture(one, 0, all, i);
                }
                else
                {
                    Debug.LogWarning($"GU World: {name} is {one.width}x{one.height} {one.graphicsFormat}, not as the others");
                }

                Resources.UnloadAsset(one);
            }

            return all;
        }
    }
}
