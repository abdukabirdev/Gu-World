using System.Collections.Generic;
using GuWorld.Actors;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// What fire and smoke are drawn with: tongues that stand on what burns, puffs for a fire that flies, both alive in the
    /// shader (Resources/Shaders/Fire), and the ragged clouds of smoke, drawn once by noise.
    /// </summary>
    public static class Blaze
    {
        static Texture2D torn, smoke;
        static Material burning, flying, ball;

        /// <summary>A fire that stands on what burns: tongues that lick upward, each alive (Resources/Shaders/Fire).</summary>
        public static Material Burning => burning != null ? burning : burning = Of("Fire that stands", 0, 0);

        /// <summary>A fire that flies from the hand: it stays bright almost to its end. Not hot all through: near the hand it was one pale yellow cloth.</summary>
        public static Material Flying => flying != null ? flying : flying = Of("Fire that flies", 1, 0.55f, -0.10f);

        /// <summary>The fire of a blast: in a third of a second it is soot.</summary>
        public static Material Ball => ball != null ? ball : ball = Of("Fire of a blast", 1, 1.75f);

        static Material Of(string name, float puff, float cools, float hot = 0.35f)
        {
            var shader = Resources.Load<Shader>("Shaders/Fire");

            if (shader == null)
            {
                return Models.Glow(new Color(1, 0.5f, 0.15f));
            }

            var material = new Material(shader) { name = name, renderQueue = 3110 };
            material.SetTexture("_Torn", Torn);
            material.SetFloat("_Puff", puff);
            material.SetFloat("_Cools", cools);
            material.SetFloat("_Hot", hot);
            material.SetFloat("_Soft", Quality.Level < 1 ? 0 : puff > 0 ? 0.45f : 0.16f);

            return material;
        }

        /// <summary>How light it is now: soot is seen by that, fire is not.</summary>
        public static void Light(float day)
        {
            if (ball != null)
            {
                ball.SetFloat("_Day", day);
            }

            if (flying != null)
            {
                flying.SetFloat("_Day", day);
            }
        }

        /// <summary>What that shader asks of a speck: its place in the picture, its age and a number of its own, how broad and how high it is.</summary>
        public static void Streams(ParticleSystemRenderer renderer) => renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, ParticleSystemVertexStream.AgePercent, ParticleSystemVertexStream.StableRandomX,
            ParticleSystemVertexStream.SizeXY,
        });

        /// <summary>Two noises of four octaves (red, green), each running on into itself at every edge.</summary>
        static Texture2D Torn
        {
            get
            {
                if (torn == null)
                {
                    const int side = 128;
                    torn = new Texture2D(side, side, TextureFormat.RGBA32, true, true) { name = "What tears the fire", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                    float[] red = Running(side, 11), green = Running(side, 53);
                    var pixels = new Color32[side * side];

                    for (var i = 0; i < pixels.Length; i++)
                    {
                        pixels[i] = new Color(red[i], green[i], 0, 1);
                    }

                    torn.SetPixels32(pixels);
                    torn.Apply(true, true);
                }

                return torn;
            }
        }

        static float[] Running(int side, int seed)
        {
            var all = new float[side * side];
            float least = 9, most = -9;

            for (var y = 0; y < side; y++)
            {
                for (var x = 0; x < side; x++)
                {
                    float sum = 0, share = 0.5f;
                    var knots = 4;

                    for (var o = 0; o < 4; o++)
                    {
                        sum += Knotted((x + 0.5f) / side * knots, (y + 0.5f) / side * knots, knots, seed + o) * share;
                        share *= 0.5f;
                        knots *= 2;
                    }

                    all[y * side + x] = sum;
                    least = Mathf.Min(least, sum);
                    most = Mathf.Max(most, sum);
                }
            }

            for (var i = 0; i < all.Length; i++)
            {
                all[i] = (all[i] - least) / (most - least);
            }

            return all;
        }

        static float Knotted(float x, float y, int knots, int seed)
        {
            int i = Mathf.FloorToInt(x), k = Mathf.FloorToInt(y);
            float u = x - i, v = y - k;
            u = u * u * u * (u * (u * 6 - 15) + 10);
            v = v * v * v * (v * (v * 6 - 15) + 10);

            float At(int a, int b)
            {
                unchecked
                {
                    var h = (uint)((a % knots * 73856093) ^ (b % knots * 19349663) ^ (seed * 83492791));
                    h ^= h >> 15;
                    h *= 0x85ebca6b;
                    h ^= h >> 13;
                    h *= 0xc2b2ae35;
                    h ^= h >> 16;

                    return (h & 0xffff) / 65535f;
                }
            }

            return Mathf.Lerp(Mathf.Lerp(At(i, k), At(i + 1, k), u), Mathf.Lerp(At(i, k + 1), At(i + 1, k + 1), u), v);
        }

        /// <summary>Four ragged clouds of smoke or flung earth, two by two, white: they take the colour of what they are.</summary>
        public static Texture2D Smoke
        {
            get
            {
                if (smoke == null)
                {
                    const int side = 96;
                    smoke = Empty("Puffs of smoke", side * 2, side * 2);
                    var pixels = new Color32[side * side * 4];

                    for (var k = 0; k < 4; k++)
                    {
                        for (var y = 0; y < side; y++)
                        {
                            for (var x = 0; x < side; x++)
                            {
                                float u = (x + 0.5f) / side * 2 - 1, v = (y + 0.5f) / side * 2 - 1;
                                var far = Mathf.Sqrt(u * u + v * v);
                                var torn = Noise(u * 2.1f + k * 13.7f, v * 2.1f + k * 8.3f);
                                var body = Mathf.Clamp01((1 - far / (0.35f + 0.85f * torn)) * 1.6f);
                                // Lumps of light and shade in it, lit from above.
                                var shade = Mathf.Clamp01(0.62f + 0.55f * (Noise(u * 3.1f + k * 5.1f, v * 3.1f) - 0.4f) + 0.22f * v);
                                pixels[(y + k / 2 * side) * side * 2 + x + k % 2 * side] = new Color(shade, shade, shade, body * Mathf.SmoothStep(0, 1, (1 - far) * 4));
                            }
                        }
                    }

                    smoke.SetPixels32(pixels);
                    smoke.Apply(true, true);
                }

                return smoke;
            }
        }

        static Texture2D Empty(string name, int wide, int tall) => new Texture2D(wide, tall, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };

        static float Noise(float x, float y) => Mathf.PerlinNoise(x + 40, y + 40) * 0.58f + Mathf.PerlinNoise(x * 2.3f + 60, y * 2.3f + 20) * 0.28f + Mathf.PerlinNoise(x * 5.1f + 10, y * 5.1f + 70) * 0.14f;
    }
}
