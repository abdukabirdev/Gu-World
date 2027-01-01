using System;

namespace GuWorld.Core.Gen.Flora
{
    /// <summary>
    /// The maples' autumn. The bare mountain has no seasons, and its maples stand turned all the year, each in its own way:
    /// some still green, most golden, orange or red (the game's own choice; <see cref="Red"/> at nought leaves them all green,
    /// with a few brown leaves under them). How far a tree has turned goes by its size's own number, the one thing that both
    /// this code and the shader that draws many trees at once (TreeLeaf.shader, GuTurned) know of it.
    /// </summary>
    public static class Autumn
    {
        /// <summary>The share of the maples that have turned.</summary>
        public const float Red = 0.86f;

        public static readonly int Kind = Biomes.KindIndex("young_maple");

        /// <summary>How far a tree of this size has turned: 0 green, 0.45 gold, 0.7 orange, 1 red.</summary>
        public static float Of(float scale)
        {
            if (Red <= 0)
            {
                return 0;
            }

            var number = scale * 97.31f;
            number -= (float)Math.Floor(number);

            return number < 1 - Red ? 0.3f * number / (1 - Red) : 0.45f + 0.55f * (number - 1 + Red) / Red;
        }

        /// <summary>The colour of a green leaf (linear) that has turned so far; the same as GuTurned's.</summary>
        public static (double r, double g, double b) Paint(double r, double g, double b, double turned)
        {
            double Smooth(double from, double to)
            {
                var t = Math.Max(0, Math.Min(1, (turned - from) / (to - from)));

                return t * t * (3 - 2 * t);
            }

            var light = 0.3 * r + 0.59 * g + 0.11 * b;
            double orange = Smooth(0.30, 0.62), red = Smooth(0.62, 1), share = Smooth(0.10, 0.40);
            double Mixed(double gold, double amber, double deep) => light * ((gold + (amber - gold) * orange) * (1 - red) + deep * red);

            return (r + (Mixed(2.30, 2.46, 2.20) - r) * share, g + (Mixed(1.28, 0.86, 0.24) - g) * share, b + (Mixed(0.09, 0.075, 0.05) - b) * share);
        }
    }
}
