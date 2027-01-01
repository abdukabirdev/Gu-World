using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The crowns of the far trees are all on one picture, a row for every kind; there is one such picture for spring, for summer,
    /// for autumn, for winter and for the snow, laid one upon the other, and the shader (TreeLeaf, GU_FAR) goes from one
    /// to the next as the year goes, each tree in its own time. The pictures are one and the same but for the colours, so nothing else changes.
    /// </summary>
    public static class FarCrowns
    {
        static readonly string[] names = { "qm_far_spring", "qm_far", "qm_far_autumn", "qm_far_winter", "qm_far_snow" };
        static Texture2DArray all;

        /// <summary>The material of a far crown goes through the year; when a picture is missing it stays as it is.</summary>
        public static void Wear(Material material)
        {
            if (all == null && !Gather())
            {
                return;
            }

            material.SetTexture("_Year", all);
            material.EnableKeyword("GU_FAR");
        }

        static bool Gather()
        {
            var summer = Resources.Load<Texture2D>("Trees/qm_far");

            if (summer == null || (SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.DifferentTypes) == 0)
            {
                return false;
            }

            var made = new Texture2DArray(summer.width, summer.height, names.Length, summer.graphicsFormat, TextureCreationFlags.MipChain, summer.mipmapCount)
            {
                name = "The far crowns through the year", wrapMode = TextureWrapMode.Clamp, filterMode = summer.filterMode, anisoLevel = summer.anisoLevel,
            };

            for (var i = 0; i < names.Length; i++)
            {
                var one = i == 1 ? summer : Resources.Load<Texture2D>("Trees/" + names[i]);

                if (one == null || one.width != summer.width || one.height != summer.height || one.graphicsFormat != summer.graphicsFormat || one.mipmapCount != summer.mipmapCount)
                {
                    Debug.LogWarning($"GU World: {names[i]} is missing or is not made as the other pictures of the far crowns are; they stay as they are in summer");
                    Object.Destroy(made);

                    return false;
                }

                Graphics.CopyTexture(one, 0, made, i);

                if (i != 1)
                {
                    Resources.UnloadAsset(one);
                }
            }

            all = made;

            return true;
        }
    }
}
