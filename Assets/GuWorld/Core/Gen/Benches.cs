using System;
using System.Collections.Generic;

namespace GuWorld.Core.Gen
{
    /// <summary>
    /// The clans' places. A clan needs room for hundreds of houses, and the mountain as it was made has only a shelf a few hundred metres wide
    /// where each is to stand: round it the slopes soon grow too steep for a house. So the shelf is drawn out along the slope, as great old
    /// slides leave them: in its middle the land rises a third as fast as it did, towards the rim ever more as before, until beyond the rim
    /// it is the mountain's own again. Rivers, the great fall and its pool keep their banks.
    /// </summary>
    public static class Benches
    {
        /// <summary>A clan's place: an oval drawn out along the slope.</summary>
        public sealed class Clan
        {
            public readonly string Name;
            public readonly Vec2 At;
            /// <summary>Half its length along the slope, half its breadth up the slope, metres.</summary>
            public readonly float Along, Across;
            /// <summary>Which way is uphill, degrees from north.</summary>
            public readonly float Uphill;
            readonly float ux, uz;

            public Clan(string name, Vec2 at, float along, float across, float uphill)
            {
                Name = name;
                At = at;
                Along = along;
                Across = across;
                Uphill = uphill;
                ux = (float)Math.Sin(uphill * Math.PI / 180);
                uz = (float)Math.Cos(uphill * Math.PI / 180);
            }

            /// <summary>How far out a place is: 0 in the middle, 1 on the rim.</summary>
            public float Share(float x, float z)
            {
                float dx = x - At.X, dz = z - At.Z, up = (dx * ux + dz * uz) / Across, side = (dx * uz - dz * ux) / Along;

                return (float)Math.Sqrt(up * up + side * side);
            }

            /// <summary>Metres from the middle to the rim, towards a place.</summary>
            public float Rim(float x, float z)
            {
                var far = Vec2.Distance(At, new Vec2(x, z));

                return far < 1 ? Across : far / Math.Max(1e-4f, Share(x, z));
            }

            public float Area => (float)Math.PI * Along * Across;
        }

        /// <summary>Four and a half times as large as the glades they were at first (radii of 300, 220 and 180 m).</summary>
        public static readonly Clan[] Clans =
        {
            new Clan("Гу Юэ", new Vec2(262, 1160), 830, 490, -84), new Clan("Бай", new Vec2(-2672, 8588), 590, 370, -104), new Clan("Сюн", new Vec2(3610, -9300), 480, 305, -78),
        };

        /// <summary>So far out, in parts of the rim, the mountain is touched at all.</summary>
        const float Reach = 1.95f;

        static readonly Noise rims = new Noise(28411);

        /// <summary>Draws the shelves out, in the heights as they were read (any thread, before anyone asks for a height).</summary>
        public static void Level(ushort[] heights, byte[] bare, byte[] soft, int n, float half, float cell, float low, float step, List<Massif.Course> courses)
        {
            foreach (var clan in Clans)
            {
                Level(clan, heights, bare, soft, n, half, cell, low, step, courses);
            }
        }

        static void Level(Clan clan, ushort[] heights, byte[] bare, byte[] soft, int n, float half, float cell, float low, float step, List<Massif.Course> courses)
        {
            // A margin for the smoothing.
            const int margin = 24;
            var reach = clan.Along * Reach;
            int i0 = Math.Max(0, (int)((clan.At.X - reach + half) / cell) - margin), i1 = Math.Min(n - 1, (int)((clan.At.X + reach + half) / cell) + margin);
            int j0 = Math.Max(0, (int)((clan.At.Z - reach + half) / cell) - margin), j1 = Math.Min(n - 1, (int)((clan.At.Z + reach + half) / cell) + margin);
            int wide = i1 - i0 + 1, deep = j1 - j0 + 1;
            var was = new float[wide * deep];

            for (var j = 0; j < deep; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    was[j * wide + i] = low + step * heights[(j0 + j) * n + i0 + i];
                }
            }

            // The land at large, its gullies and humps smoothed away: thrice the mean of some 120 m.
            var large = (float[])was.Clone();

            for (var pass = 0; pass < 3; pass++)
            {
                large = Evened(large, wide, deep, 7);
            }

            // As high as the land is there in the mean: as much is dug away above as is laid down below.
            double sum = 0, many = 0;

            for (var j = 0; j < deep; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    if (clan.Share(-half + (i0 + i) * cell, -half + (j0 + j) * cell) < 0.8f)
                    {
                        sum += large[j * wide + i];
                        many++;
                    }
                }
            }

            var middle = (float)(sum / Math.Max(1, many));
            var share = Keeps(courses, -half + i0 * cell, -half + j0 * cell, cell, wide, deep);
            var made = (float[])was.Clone();

            for (var j = 0; j < deep; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    float x = -half + (i0 + i) * cell, z = -half + (j0 + j) * cell;
                    // No oval cut with a knife: here the shelf runs out, there the slope comes in.
                    var out_ = clan.Share(x, z) * (1 + 0.16f * rims.Fbm(x / 310, z / 310, 3));

                    if (out_ >= Reach)
                    {
                        continue;
                    }

                    var k = j * wide + i;
                    var keeps = share[k];

                    if (keeps <= 0)
                    {
                        continue;
                    }

                    var t = Noise.Smooth(0.78f, Reach, out_);
                    // Long low swells are left in it, and broad shallow steps, so that it is no floor.
                    var slope = Noise.Lerp(0.30f, 1, t);
                    var grain = Noise.Lerp(0.16f, 1, Noise.Smooth(0.72f, 1.35f, out_));
                    var level = middle + (large[k] - middle) * slope + (was[k] - large[k]) * grain;
                    made[k] = was[k] + (level - was[k]) * keeps;
                }
            }

            for (var j = 1; j < deep - 1; j++)
            {
                for (var i = 1; i < wide - 1; i++)
                {
                    var k = j * wide + i;

                    if (Math.Abs(made[k] - was[k]) < 0.02f)
                    {
                        continue;
                    }

                    var whole = (j0 + j) * n + i0 + i;
                    heights[whole] = (ushort)Math.Max(0, Math.Min(65535, (int)Math.Round((made[k] - low) / step)));
                    // What lay bare on a slope that is no more is overgrown.
                    float east = (made[k + 1] - made[k - 1]) / (2 * cell), north = (made[k + wide] - made[k - wide]) / (2 * cell);
                    var steep = (float)(Math.Atan(Math.Sqrt(east * east + north * north)) * 180 / Math.PI);
                    var bareStill = Noise.Smooth(22, 40, steep);
                    int rock = bare[whole] >> 4, scree = bare[whole] & 15, green = soft[whole] >> 4, wet = soft[whole] & 15;
                    rock = (int)Math.Round(rock * bareStill);
                    scree = (int)Math.Round(scree * (0.25f + 0.75f * bareStill));
                    green = Math.Max(green, (int)Math.Round(12.5f * (1 - bareStill)));
                    bare[whole] = (byte)(rock << 4 | scree);
                    soft[whole] = (byte)(green << 4 | wet);
                }
            }
        }

        /// <summary>How much of the change each place takes: none on a river's banks, at the great fall and its pool. A river's point speaks only for the places about it.</summary>
        static float[] Keeps(List<Massif.Course> courses, float x0, float z0, float cell, int wide, int deep)
        {
            const float shore = 130;
            var share = new float[wide * deep];

            for (var j = 0; j < deep; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    var at = new Vec2(x0 + i * cell, z0 + j * cell);
                    share[j * wide + i] = Math.Min(Noise.Smooth(Massif.PoolRadius + 25, Massif.PoolRadius + 190, Vec2.Distance(at, Massif.PoolAt)), Noise.Smooth(90, 260, Vec2.Distance(at, Massif.Lip)));
                }
            }

            foreach (var course in courses)
            {
                for (var p = 0; p < course.X.Length; p++)
                {
                    float off = 30 + course.Width[p] * 0.5f, far = off + shore, u = (course.X[p] - x0) / cell, v = (course.Z[p] - z0) / cell, r = far / cell;

                    if (u < -r || v < -r || u > wide + r || v > deep + r)
                    {
                        continue;
                    }

                    for (var j = Math.Max(0, (int)(v - r)); j <= Math.Min(deep - 1, (int)(v + r) + 1); j++)
                    {
                        for (var i = Math.Max(0, (int)(u - r)); i <= Math.Min(wide - 1, (int)(u + r) + 1); i++)
                        {
                            var away = (float)Math.Sqrt((i - u) * (i - u) + (j - v) * (j - v)) * cell;

                            if (away < far)
                            {
                                share[j * wide + i] = Math.Min(share[j * wide + i], Noise.Smooth(off, far, away));
                            }
                        }
                    }
                }
            }

            return share;
        }

        /// <summary>Each place the mean of its neighbours so many steps about it, first along, then across.</summary>
        static float[] Evened(float[] of, int wide, int deep, int steps)
        {
            var half = new float[of.Length];
            var made = new float[of.Length];

            for (var j = 0; j < deep; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    float sum = 0;
                    var many = 0;

                    for (var k = Math.Max(0, i - steps); k <= Math.Min(wide - 1, i + steps); k++, many++)
                    {
                        sum += of[j * wide + k];
                    }

                    half[j * wide + i] = sum / many;
                }
            }

            for (var j = 0; j < deep; j++)
            {
                for (var i = 0; i < wide; i++)
                {
                    float sum = 0;
                    var many = 0;

                    for (var k = Math.Max(0, j - steps); k <= Math.Min(deep - 1, j + steps); k++, many++)
                    {
                        sum += half[k * wide + i];
                    }

                    made[j * wide + i] = sum / many;
                }
            }

            return made;
        }
    }
}
