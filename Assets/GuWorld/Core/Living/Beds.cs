using System;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>
    /// How one of the thirteen earths looks and behaves once it is opened or thrown (Claude/together/design/soil.md). Colours as
    /// the eye sees them, 0xRRGGBB: how the whole comes out, its grain and all. Its picture is Resources/Ground/&lt;Matter&gt;_c and _n.
    /// </summary>
    public sealed class Earth
    {
        public Matter Matter;
        /// <summary>Dry (so its picture is), in the pit, wet, frozen, burnt; its dust.</summary>
        public int Dry, Pit, Wet, Frozen, Burnt, Dust;
        /// <summary>How strong its own relief is, and how smooth it is (0–1).</summary>
        public float Relief, Gloss;
        /// <summary>The steepest its wall stands, and where a piece of it begins to roll (degrees); how much of its speed it keeps when it strikes the ground.</summary>
        public float Stands, Rolls, Bounce;
        /// <summary>It goes to pieces when it strikes harder than this (metres a second; 0: never).</summary>
        public float Crumbles;
        public bool Rock => Matter == Matter.RockLight || Matter == Matter.RockDark;
        /// <summary>Lies loose: it comes down in a slope, its pieces never stand.</summary>
        public bool Loose;
    }

    /// <summary>What lies under a kind of place, from the top down.</summary>
    public sealed class Bed
    {
        public int Number;
        public string Name;
        public Matter[] Of;
        /// <summary>Down to how many metres each of them goes; the last has no end.</summary>
        public float[] To;
        /// <summary>How much harder its soil is than elsewhere (the bamboo's roots bind it).</summary>
        public float Bound = 1;

        public Matter At(float down)
        {
            for (var i = 0; i < To.Length; i++)
            {
                if (down < To[i])
                {
                    return Of[i];
                }
            }

            return Of[Of.Length - 1];
        }
    }

    /// <summary>
    /// The beds of Qing Mao: what one finds digging in a meadow, in a wood, in a bamboo grove, on a steep slope, on a
    /// scree, by the water, in the black marsh, on the summit, in bare rock. Everything that digs, shows, throws or sounds the ground asks here.
    /// </summary>
    public static class Beds
    {
        static Earth E(Matter matter, int dry, int pit, int wet, int frozen, int burnt, int dust, float relief, float gloss, float stands, float rolls, float bounce, float crumbles, bool loose = false)
            => new Earth { Matter = matter, Dry = dry, Pit = pit, Wet = wet, Frozen = frozen, Burnt = burnt, Dust = dust, Relief = relief, Gloss = gloss, Stands = stands, Rolls = rolls, Bounce = bounce, Crumbles = crumbles, Loose = loose };

        /// <summary>The earths in the order the shader knows them by (Resources/Shaders/Earth.hlsl).</summary>
        public static readonly Earth[] Earths =
        {
            E(Matter.Turf, 0x4E4231, 0x3D3426, 0x2E271B, 0x747B80, 0x27211A, 0x6A6250, 0.9f, 0.05f, 55, 30, 0.05f, 0),
            E(Matter.Litter, 0x6B4F35, 0x503A26, 0x3A291A, 0x7B7D80, 0x30241A, 0x6B5A44, 1, 0.06f, 35, 40, 0.02f, 3),
            E(Matter.Soil, 0x4A5661, 0x38424A, 0x293037, 0x737F89, 0x2D3339, 0x6A7076, 0.9f, 0.05f, 51, 22, 0.08f, 5),
            E(Matter.Clay, 0x8B6047, 0x6E4B36, 0x553A2A, 0x8F8382, 0xA5502F, 0x8A6A50, 0.7f, 0.36f, 70, 35, 0.02f, 0),
            E(Matter.Sand, 0xC2A877, 0x94805A, 0x6E5E41, 0xA09B8F, 0x726245, 0xCDB98D, 0.5f, 0.06f, 33, 25, 0, 2, true),
            E(Matter.Pebble, 0x8A8D88, 0x6D6F6B, 0x535552, 0x899296, 0x545552, 0x8A8A84, 1, 0.22f, 36, 12, 0.45f, 0, true),
            E(Matter.Silt, 0x8F7A4E, 0x564B33, 0x3E3625, 0x888984, 0x54472D, 0x6C5C3A, 0.6f, 0.62f, 18, 60, 0, 1, true),
            E(Matter.Peat, 0x4A3643, 0x34252F, 0x22171E, 0x717882, 0x231B1E, 0x4A3643, 0.9f, 0.10f, 40, 28, 0.10f, 0),
            E(Matter.Scree, 0x868A86, 0x6E726E, 0x585B58, 0x8A9398, 0x555754, 0xA5A49E, 1, 0.12f, 37, 30, 0.35f, 0, true),
            E(Matter.Rubble, 0x85745B, 0x6A5D48, 0x534737, 0x878988, 0x524737, 0xA08F72, 1, 0.08f, 65, 32, 0.20f, 7),
            E(Matter.RockLight, 0xA6A89F, 0x7E807A, 0x6E706B, 0x939A98, 0x5F5F5A, 0xB9B9B2, 0.9f, 0.14f, 85, 32, 0.40f, 0),
            E(Matter.RockDark, 0x4A5255, 0x5E615F, 0x474B4A, 0x6E777B, 0x403F3D, 0x7C807E, 0.9f, 0.18f, 85, 32, 0.40f, 0),
            E(Matter.Frost, 0x71808D, 0x697783, 0x5F6B77, 0x8696A2, 0x515B64, 0xB6BEC6, 0.8f, 0.50f, 80, 25, 0.30f, 6),
        };

        public const int Meadow = 0, Forest = 1, Bamboo = 2, Slope = 3, Scree = 4, Flood = 5, Bank = 6, Marsh = 7, RockLight = 8, RockDark = 9, Old = 10, Summit = 11;

        static Bed B(int number, string name, float bound, params object[] down)
        {
            var bed = new Bed { Number = number, Name = name, Bound = bound, Of = new Matter[(down.Length + 1) / 2], To = new float[down.Length / 2] };

            for (var i = 0; i < down.Length; i++)
            {
                if (i % 2 == 0)
                {
                    bed.Of[i / 2] = (Matter)down[i];
                }
                else
                {
                    bed.To[i / 2] = Convert.ToSingle(down[i]);
                }
            }

            return bed;
        }

        public static readonly Bed[] All =
        {
            B(Meadow, "Луг", 1, Matter.Turf, 0.12f, Matter.Soil, 0.70f, Matter.Clay, 2.1f, Matter.Rubble, 2.7f, Matter.RockDark),
            B(Forest, "Лес", 1, Matter.Litter, 0.06f, Matter.Soil, 1.10f, Matter.Clay, 2.4f, Matter.Rubble, 3.0f, Matter.RockDark),
            B(Bamboo, "Бамбуковая роща", 1.5f, Matter.Litter, 0.04f, Matter.Soil, 0.80f, Matter.Clay, 2.1f, Matter.Rubble, 2.7f, Matter.RockDark),
            B(Slope, "Крутой склон", 1, Matter.Turf, 0.06f, Matter.Soil, 0.25f, Matter.Rubble, 0.70f, Matter.RockDark),
            B(Scree, "Осыпь", 1, Matter.Scree, 0.90f, Matter.Rubble, 1.5f, Matter.RockDark),
            B(Flood, "Пойма", 1, Matter.Turf, 0.08f, Matter.Sand, 0.60f, Matter.Pebble, 1.10f, Matter.Clay, 2.6f, Matter.RockDark),
            B(Bank, "Берег", 1, Matter.Pebble, 0.35f, Matter.Sand, 1.20f, Matter.Clay, 2.6f, Matter.RockDark),
            B(Marsh, "Болото", 1, Matter.Peat, 1.40f, Matter.Silt, 2.40f, Matter.Clay, 3.5f, Matter.RockDark),
            B(RockLight, "Светлая скала", 1, Matter.RockLight),
            B(RockDark, "Тёмная скала", 1, Matter.RockDark),
            // Ground of the old map, which knows no places.
            B(Old, "Земля", 1, Matter.Turf, 0.12f, Matter.Soil, 0.70f, Matter.Clay, 2.1f, Matter.Bedrock),
            // The summit, by how deep the ground is frozen.
            B(Summit, "Вершина", 1, Matter.Scree, 0.10f, Matter.Soil, 0.60f, Matter.Frost, 1.20f, Matter.RockLight),
            B(Summit + 1, "Вершина", 1, Matter.Scree, 0.10f, Matter.Soil, 0.40f, Matter.Frost, 1.20f, Matter.RockLight),
            B(Summit + 2, "Вершина", 1, Matter.Scree, 0.10f, Matter.Soil, 0.20f, Matter.Frost, 1.20f, Matter.RockLight),
            B(Summit + 3, "Вершина", 1, Matter.Frost, 1.20f, Matter.RockLight),
        };

        /// <summary>An earth's number in <see cref="Earths"/>; what is none of them passes for dark rock.</summary>
        public static int NumberOf(Matter matter) => numbers[(int)matter];

        static readonly int[] numbers = Array.ConvertAll((Matter[])Enum.GetValues(typeof(Matter)), matter => Math.Max(Array.FindIndex(Earths, e => e.Matter == matter), -1) is var at && at >= 0 ? at : 11);

        public static Earth EarthOf(Matter matter) => Earths[NumberOf(matter)];

        static readonly Noise grain = new Noise(5519);

        /// <summary>Pale or dark rock: the mountain is made of slanting beds, dark ones and pale ones in turn; the pale ones prevail on high.</summary>
        public static bool Pale(float x, float z, float height)
        {
            var layers = (height + 0.10f * x - 0.06f * z + 16 * grain.Perlin(x / 90, z / 90)) / 84;
            layers -= (float)Math.Floor(layers);

            return layers > (height > 1300 ? 0.25f : 0.45f);
        }

        /// <summary>The bed of a place on the bare mountain: as its ground is painted (<see cref="MountainGround.Paint"/>), so that one digs what one sees.</summary>
        /// <param name="slope">How steep the ground itself is there, with its ledges and banks (degrees).</param>
        public static int At(Waters waters, float x, float z, float height, float slope)
        {
            var at = MountainWoods.Look(waters, x, z, height);

            if (slope > 47 || at.Rock > 0.6f || Massif.Bare(x, z, at.Steep) > 0.5f)
            {
                return Pale(x, z, height) ? RockLight : RockDark;
            }

            if (at.Marsh > 0.35f)
            {
                return Marsh;
            }

            if (at.Water < 3.5f * at.Shore)
            {
                return Bank;
            }

            if (at.Water < 40 && at.Steep < 8 && waters != null && waters.Nearest(new Vec2(x, z), out _, out _, out var width, out _) && at.Water < (width > 20 ? 40 : 9))
            {
                return Flood;
            }

            if (at.Scree > 0.55f)
            {
                return Scree;
            }

            if (height > 1700)
            {
                // How near to the face the ground is frozen for ever: nearer the higher.
                var down = 0.7f - (height - 1700) / 1000;

                return Summit + (down > 0.5f ? 0 : down > 0.3f ? 1 : down > 0.08f ? 2 : 3);
            }

            return at.Steep > 30 ? Slope : at.Grove > 0.35f ? Bamboo : at.Floor > 0.35f ? Forest : Meadow;
        }

        /// <summary>The beds lie here deeper, there shallower, by a quarter.</summary>
        public static float Swell(float x, float z) => 1 + 0.25f * Noise.Clamp(1.6f * grain.Fbm(x / 6, z / 6, 2), -1, 1);
    }
}
