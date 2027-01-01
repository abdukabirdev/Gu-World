using System;

namespace GuWorld.Core.Living
{
    public enum Season { Spring, Summer, Autumn, Winter }

    /// <summary>What comes out of the clouds at a place: by its temperature, not by a line on the slope.</summary>
    public enum Falls { Nothing, Rain, Sleet, Snow }

    /// <summary>
    /// The mountain's year: forty days, the warmth at a place and an hour, what falls from the sky there, how damp the air and
    /// how dry the grass is, and what all that does to fire, leaves, grass, rivers, beasts and a man
    /// (Claude/together/design/climate.md; the length of the year and the chances are the game's own decision).
    /// Everything here is counted from the day and the hour alone, so that every machine has the same year.
    /// </summary>
    public static class Climate
    {
        /// <summary>Days in a year and in a season.</summary>
        public const int Year = 40, Quarter = 10;
        /// <summary>Degrees colder with every thousand metres.</summary>
        public const float Lapse = 6.5f;
        /// <summary>Colder than the first it snows, warmer than the second it rains, between them both at once.</summary>
        public const float Freezes = 1, Rains = 3;
        /// <summary>The bare mountain opens on this day of its year, at this hour.</summary>
        public const int Opens = 14;
        public const float OpensAt = 14;

        static readonly float[] middles = { 16, 27, 15, 5 };

        // ------------------------------------------------------------------ The calendar

        /// <summary>The day of the year with its hours, 0–40; day 1 of a game is the first of spring.</summary>
        public static float DayOf(int day, float hour) => ((day - 1) % Year + Year) % Year + hour / 24;

        public static Season SeasonOf(float d) => (Season)Math.Max(0, Math.Min(3, (int)(d / Quarter)));

        public static string Name(Season season)
        {
            switch (season)
            {
                case Season.Spring: return "Весна";
                case Season.Summer: return "Лето";
                case Season.Autumn: return "Осень";
                default: return "Зима";
            }
        }

        /// <summary>The day a game has to turn to for the middle of the next season (never back).</summary>
        public static int NextSeason(int day)
        {
            var d = ((day - 1) % Year + Year) % Year;
            var season = d / Quarter;

            return day - d + (season + 1) * Quarter + 5;
        }

        /// <summary>Goes from the middle of one season to the middle of the next without a jump.</summary>
        static float Between(float d, float spring, float summer, float autumn, float winter)
        {
            var t = (d - 5) / Quarter;
            var i = (int)Math.Floor(t);
            var k = t - i;
            k = 0.5f - 0.5f * (float)Math.Cos(k * Math.PI);
            float Of(int season) => season == 0 ? spring : season == 1 ? summer : season == 2 ? autumn : winter;
            var from = Of((i % 4 + 4) % 4);

            return from + (Of((i + 1) % 4 < 0 ? (i + 1) % 4 + 4 : (i + 1) % 4) - from) * k;
        }

        /// <summary>Numbers for the four seasons (linear colours, shares), at a day of the year.</summary>
        public static float Turning(float d, float spring, float summer, float autumn, float winter) => Between(d, spring, summer, autumn, winter);

        // ------------------------------------------------------------------ Warmth

        /// <summary>The season's own warmth at the foot of the mountain.</summary>
        public static float Foot(float d) => Between(d, middles[0], middles[1], middles[2], middles[3]);

        /// <summary>1 at three in the afternoon, -1 at three at night.</summary>
        static float Noon(float hour) => (float)Math.Cos((hour - 15) / 24 * 2 * Math.PI);

        /// <summary>What the sky adds to it.</summary>
        public static float Under(Sky sky, float hour)
        {
            switch (sky)
            {
                case Sky.Cloudy: return -Noon(hour);
                case Sky.Fog: return -2;
                case Sky.Rain:
                case Sky.Snow: return -4;
                case Sky.Storm: return -6;
                default: return 2 * Noon(hour);
            }
        }

        /// <summary>Degrees in the open, at a height, under a sky.</summary>
        public static float Warmth(float d, float hour, Sky sky, float height) => Warmth(d, hour, Under(sky, hour), height);

        /// <param name="weather">What the sky adds (it changes little by little when the weather does).</param>
        public static float Warmth(float d, float hour, float weather, float height) => Foot(d) + 6 * Noon(hour) + weather - Lapse * height / 1000;

        /// <summary>A place of its own: a slope, a wood, a bank.</summary>
        public struct Spot
        {
            /// <summary>Metres above the sea; how steep the slope is, degrees; where it looks: 1 south, -1 north.</summary>
            public float Height, Slope, South;
            public bool Wood, Marsh;
            /// <summary>Metres to the nearest stream and to the nearest waterfall; 999: none.</summary>
            public float Water, Falls;
            /// <summary>The bottom of a valley; how deep in a cave, metres.</summary>
            public bool Floor;
            public float Cave;
        }

        /// <summary>What a place adds to the warmth of the open at its height.</summary>
        public static float Of(in Spot spot, float hour, Sky sky)
        {
            // By day and by night, turning with the sun.
            var noon = Noon(hour);
            float day = Math.Max(0, noon), night = Math.Max(0, -noon), sum = 0;
            var clear = sky == Sky.Clear ? 1 : sky == Sky.Cloudy ? 0.3f : 0;

            if (spot.Slope > 20 && Math.Abs(spot.South) > 0.3f)
            {
                sum += (spot.South > 0 ? 2 * clear : -2) * day;
            }

            if (spot.Wood)
            {
                sum += -2 * day + night;
            }

            if (spot.Water < 60 || spot.Marsh)
            {
                sum += -1.5f * day + 1.5f * night;
            }

            if (spot.Falls < 80)
            {
                sum -= 3;
            }

            if (spot.Floor)
            {
                sum -= 3 * night * clear;
            }

            return sum;
        }

        /// <summary>Degrees at a place. Fifteen metres into a cave there is neither day nor season.</summary>
        public static float Warmth(float d, float hour, Sky sky, in Spot spot)
        {
            var outside = Warmth(d, hour, sky, spot.Height) + Of(spot, hour, sky);

            return spot.Cave <= 0 ? outside : outside + (15.7f - Lapse * spot.Height / 1000 - outside) * Math.Min(1, spot.Cave / 15);
        }

        // ------------------------------------------------------------------ The sky

        /// <summary>Of a hundred halves of a day: clear, cloudy, rain, a storm; the rest is fog.</summary>
        static readonly int[][] chances =
        {
            new[] { 36, 22, 24, 6 },
            new[] { 42, 16, 14, 18 },
            new[] { 54, 22, 12, 2 },
            new[] { 50, 27, 13, 0 },
        };

        /// <summary>The sky over the whole mountain: two weathers a day, and fog in the valleys on every third morning.</summary>
        public static Sky SkyAt(int day, float hour)
        {
            var season = (int)SeasonOf(DayOf(day, 0));
            var roll = Hash(day * 2 + (hour < 12 ? 0 : 1)) % 100;
            var of = chances[season];
            var sky = roll < of[0] ? Sky.Clear : roll < of[0] + of[1] ? Sky.Cloudy : roll < of[0] + of[1] + of[2] ? Sky.Rain : roll < of[0] + of[1] + of[2] + of[3] ? Sky.Storm : Sky.Fog;

            return hour < 8 && sky != Sky.Storm && sky != Sky.Rain && Hash(day * 7 + 3) % 3 == 0 ? Sky.Fog : sky;
        }

        static int Hash(int n)
        {
            unchecked
            {
                var h = (uint)n * 2654435761u;
                h ^= h >> 15;
                h *= 2246822519u;
                h ^= h >> 13;

                return (int)(h & 0x7FFFFFFF);
            }
        }

        /// <summary>How hard it falls under a sky, 0–1.</summary>
        public static float Pours(Sky sky) => sky == Sky.Storm ? 1 : sky == Sky.Rain || sky == Sky.Snow ? 0.6f : 0;

        /// <summary>The share of it that falls as snow at so many degrees: all at one, none at three.</summary>
        public static float Snowy(float warmth) => Math.Max(0, Math.Min(1, (Rains - warmth) / (Rains - Freezes)));

        public static Falls FallsAt(Sky sky, float warmth) =>
            Pours(sky) <= 0 ? Falls.Nothing : warmth <= Freezes ? Falls.Snow : warmth <= Rains ? Falls.Sleet : Falls.Rain;

        /// <summary>The same sky as it is seen from a place: where it is cold the rain is snow, and a storm a blizzard without lightning.</summary>
        public static Sky SeenAt(Sky sky, float warmth) =>
            (sky == Sky.Rain || sky == Sky.Storm) && warmth <= (Freezes + Rains) / 2 ? Sky.Snow : sky == Sky.Snow && warmth > (Freezes + Rains) / 2 ? Sky.Rain : sky;

        // ------------------------------------------------------------------ Damp and dry

        /// <summary>How damp the air is, 0–1.</summary>
        public static float Damp(float d, float hour, Sky sky, in Spot spot)
        {
            if (sky == Sky.Rain || sky == Sky.Storm || sky == Sky.Snow || sky == Sky.Fog)
            {
                return 1;
            }

            var noon = Noon(hour);
            var sum = Between(d, 75, 80, 65, 55) + (noon > 0 ? -10 * noon : -15 * noon);
            sum += spot.Marsh ? 20 : spot.Water < 60 ? 15 : spot.Slope < -900 ? -10 : 0;

            return Math.Max(0.1f, Math.Min(1, sum / 100));
        }

        /// <summary>Hours in which grass loses most of its water.</summary>
        static float Dries(float warmth) => 40 / (1 + Math.Max(0, warmth) / 9);

        /// <summary>How dry grass and litter are so many hours after rain, 0–1.</summary>
        public static float Dry(float hours, float warmth) => 1 - (float)Math.Exp(-Math.Max(0, hours) / Dries(warmth));

        /// <summary>How wet the ground is still, 0–1.</summary>
        public static float Wet(float hours, float warmth) => (float)Math.Exp(-Math.Max(0, hours) / (Dries(warmth) * 0.5f));

        /// <summary>Hours since it last rained or snowed (100 at the most).</summary>
        public static float SinceRain(int day, float hour)
        {
            if (Pours(SkyAt(day, hour)) > 0)
            {
                return 0;
            }

            // The sky changes at midnight, at eight and at noon.
            var back = hour;
            var at = day;
            float gone = 0;

            while (gone < 100)
            {
                var from = back > 12 ? 12 : back > 8 ? 8 : 0;
                gone += back - from;

                if (from == 0)
                {
                    at--;
                    back = 24;
                }
                else
                {
                    back = from;
                }

                if (Pours(SkyAt(at, back - 0.01f)) > 0)
                {
                    return gone;
                }
            }

            return 100;
        }

        // ------------------------------------------------------------------ Fire

        /// <summary>How strong a fire is: 0.9 in hard frost, 1 on a spring day, 1.05 in the heat.</summary>
        public static float Fire(float warmth) => Math.Max(0.90f, Math.Min(1.05f, 1 + 0.005f * (warmth - 15)));

        /// <summary>How long it burns.</summary>
        public static float Lasts(float warmth) => Fire(warmth) * Fire(warmth);

        /// <summary>How fast it runs over grass and litter.</summary>
        public static float Runs(float warmth, float dry) => Fire(warmth) * (0.35f + 0.85f * dry);

        /// <summary>How fast it runs over wood.</summary>
        public static float Climbs(float warmth, float dry) => Fire(warmth) * (0.75f + 0.3f * dry);

        // ------------------------------------------------------------------ Water

        /// <summary>Metres by which the large river and the brooks stand higher than in summer; how much more falls over the cliffs.</summary>
        public static float River(float d) => Between(d, 0.4f, 0, -0.1f, -0.3f);

        public static float Brook(float d) => Between(d, 0.15f, 0, -0.05f, -0.1f);
        public static float Waterfall(float d) => Between(d, 1.5f, 1, 0.8f, 0.5f);

        /// <summary>How fast puddles dry, 1 at the freezing point.</summary>
        public static float DriesPuddles(float warmth) => 1 + Math.Max(0, warmth) / 15;

        // ------------------------------------------------------------------ Leaves

        /// <summary>What grows leaves, by how it goes through the year.</summary>
        public enum Leafy { Maple, Broad, Willow, Plum, Pine, Fir, Bamboo, Shrub, Azalea, Rose, Berry }

        /// <summary>A kind's year: between which days it opens, between which it turns and how far, between which it drops them, how many stay.</summary>
        public struct Leafing
        {
            public float OpensFrom, OpensTo, TurnsFrom, TurnsTo, Turned, FallsFrom, FallsTo, Stays;
            /// <summary>Between which days it flowers (the second may be in the next year).</summary>
            public float BloomsFrom, BloomsTo;
        }

        static readonly Leafing[] leafings =
        {
            new Leafing { OpensFrom = 1, OpensTo = 5, TurnsFrom = 20, TurnsTo = 24, Turned = 1, FallsFrom = 26, FallsTo = 30, Stays = 0.05f },
            new Leafing { OpensFrom = 2, OpensTo = 6, TurnsFrom = 20, TurnsTo = 25, Turned = 0.45f, FallsFrom = 25, FallsTo = 31, Stays = 0.08f },
            new Leafing { OpensFrom = -2, OpensTo = 2, TurnsFrom = 22, TurnsTo = 28, Turned = 0.35f, FallsFrom = 28, FallsTo = 33, Stays = 0 },
            new Leafing { OpensFrom = 2, OpensTo = 5, TurnsFrom = 21, TurnsTo = 25, Turned = 0.8f, FallsFrom = 25, FallsTo = 28, Stays = 0, BloomsFrom = -4, BloomsTo = 2 },
            new Leafing { Stays = 1 },
            new Leafing { Stays = 1 },
            new Leafing { Stays = 1 },
            new Leafing { OpensFrom = 0, OpensTo = 4, TurnsFrom = 21, TurnsTo = 27, Turned = 0.5f, FallsFrom = 27, FallsTo = 31, Stays = 0.1f },
            new Leafing { Stays = 1, BloomsFrom = 5, BloomsTo = 10 },
            new Leafing { OpensFrom = 0, OpensTo = 4, TurnsFrom = 22, TurnsTo = 27, Turned = 0.4f, FallsFrom = 27, FallsTo = 31, Stays = 0, BloomsFrom = 9, BloomsTo = 15 },
            new Leafing { OpensFrom = 0, OpensTo = 4, TurnsFrom = 21, TurnsTo = 27, Turned = 0.5f, FallsFrom = 27, FallsTo = 31, Stays = 0 },
        };

        public static Leafing Of(Leafy kind) => leafings[(int)kind];

        /// <summary>Spring climbs the slopes and autumn comes down them: a day for every 300 m, counted from Gu Yue.</summary>
        public static float Later(float height) => (height - 770) / 300;

        static float Ramp(float from, float to, float at) => to <= from ? (at >= to ? 1 : 0) : Math.Max(0, Math.Min(1, (at - from) / (to - from)));

        /// <summary>The share of its leaves a tree has, and how far they have turned (0 green, 0.45 gold, 0.7 orange, 1 red).</summary>
        /// <param name="number">The tree's own, 0–1: when its turn comes (a day and a half either way) and how red it gets.</param>
        public static (float leaves, float turned) Leaves(Leafy kind, float d, float height, float number)
        {
            var of = leafings[(int)kind];

            if (of.Stays >= 1)
            {
                return (1, 0);
            }

            var own = (number - 0.5f) * 3;
            // The height shifts spring one way and autumn the other.
            float late = d - own - Later(height), early = d - own + Later(height);
            // What is left of this year's leaves, and those of the next: a willow opens its first before the year does.
            var left = d > 12 ? 1 - Ramp(of.FallsFrom, of.FallsTo, early) : Ramp(of.OpensFrom, of.OpensTo, late);
            var next = d > 30 ? Ramp(of.OpensFrom, of.OpensTo, late - Year) : 0;
            var whole = Math.Max(of.Stays, Math.Max(left, next));
            var most = kind == Leafy.Broad && number * 5 % 1 < 0.2f ? 0.6f : kind == Leafy.Maple ? 0.45f + 0.55f * (number * 7.3f % 1) : of.Turned;
            var turned = d <= 12 || next > left ? 0 : most * Ramp(of.TurnsFrom, of.TurnsTo, early);

            // In the middle of summer one maple in twenty-five is red already.
            if (kind == Leafy.Maple && d >= 8)
            {
                turned = Math.Max(turned, number * 13.7f % 1 < 0.04f ? 0.55f : 0.25f * (number * 5.1f % 1) * Ramp(8, 14, d));
            }

            return (whole, turned);
        }

        /// <summary>What the summer colour of the grass and of the ground under it is multiplied by (linear).</summary>
        public static (float r, float g, float b) Grass(float d) => (Between(d, 1.20f, 1, 2.05f, 1.35f), Between(d, 1.36f, 1, 1.12f, 1.02f), Between(d, 0.58f, 1, 0.55f, 0.72f));

        public static (float r, float g, float b) Earth(float d) => (Between(d, 1.16f, 1, 1.75f, 1.10f), Between(d, 1.30f, 1, 1.05f, 1.02f), Between(d, 0.62f, 1, 0.52f, 0.92f));

        /// <summary>How high the grass stands; how many of the meadow's flowers are out; how much fallen leaf lies on the ground.</summary>
        public static float Tall(float d) => d < 8 ? 0.6f + 0.4f * Ramp(0, 8, d) : Between(d, 1, 1, 0.9f, 0.55f);

        public static float Flowers(float d) => Between(d, 1, 0.7f, 0.15f, 0);
        public static float Fallen(float d) => d < 10 ? 0.2f * (1 - Ramp(4, 10, d)) : d < 24 ? 0 : d < 30 ? Ramp(24, 29, d) : 1 - 0.3f * Ramp(30, 36, d);

        // ------------------------------------------------------------------ A man (rules only: there is none on the bare mountain yet)

        /// <summary>How much faster one grows hungry: winter, and frost the more; not by a fire.</summary>
        public static float Hunger(float d, float warmth, bool byFire) => byFire ? 1 : warmth < 0 ? 1.5f : SeasonOf(d) == Season.Winter ? 1.25f : 1;

        /// <summary>How much faster one tires of running: in the heat, less in the shade and by water.</summary>
        public static float Tires(float warmth, bool shade, bool soaked) => (warmth > 27 ? shade ? 1.05f : 1.2f : 1) * (soaked && warmth > 20 ? 0.95f : 1);

        /// <summary>How much faster one gets thirsty.</summary>
        public static float Thirst(float d) => Between(d, 1, 1.4f, 1, 0.9f);

        /// <summary>The warmth the body feels: eight degrees less when one is soaked.</summary>
        public static float Felt(float warmth, bool soaked) => warmth - (soaked ? 8 : 0);
    }

    /// <summary>
    /// How deep the snow lies, by the height alone: it falls where it is cold enough, melts where it is not, settles all the
    /// time. What a slope, a hollow or a wood makes of it is the picture's business (<see cref="Held"/>).
    /// </summary>
    public sealed class SnowCover
    {
        /// <summary>A depth for every so many metres of height, from the lowest river up.</summary>
        public const int Count = 33;
        public const float Every = 75;
        /// <summary>Metres of snow in an hour of the hardest fall.</summary>
        public const float Hour = 0.026f;

        public readonly float[] Depth = new float[Count];
        /// <summary>It goes up with every change one could see.</summary>
        public int Version { get; private set; } = 1;
        public bool Any { get; private set; }

        public float At(float height)
        {
            var u = Math.Max(0, Math.Min(Count - 1.001f, height / Every));
            var i = (int)u;

            return Depth[i] + (Depth[i + 1] - Depth[i]) * (u - i);
        }

        /// <summary>Hours under one sky.</summary>
        /// <param name="weather">What the sky adds to the warmth (<see cref="Climate.Under"/>).</param>
        public void Live(float hours, float d, float hour, Sky sky, float weather)
        {
            var pours = Climate.Pours(sky);
            var any = false;

            for (var i = 0; i < Count; i++)
            {
                var warmth = Climate.Warmth(d, hour, weather, i * Every);
                var deep = Depth[i];
                deep += Hour * pours * Climate.Snowy(warmth) * hours;

                if (deep > 0)
                {
                    var melts = 0.0022f * Math.Max(0, warmth) * (pours > 0 && warmth > Climate.Rains ? 1.6f : 1) * (sky == Sky.Clear && hour > 7 && hour < 18 ? 1.25f : 1);
                    deep = (deep - melts * hours) * (1 - 0.0035f * hours);
                }

                Depth[i] = deep < 0.002f ? 0 : deep;
                any |= Depth[i] > 0;
            }

            Any = any;
            Version++;
        }

        /// <summary>What lies there on a day of a year nobody was here for: the year before it is gone through by the hour.</summary>
        public void Since(int day, float hour)
        {
            Array.Clear(Depth, 0, Count);
            // Snow of the year before last is no more, but on the summit.
            var from = day - Climate.Year;

            for (var at = from * 24; at < (day - 1) * 24 + (int)hour; at++)
            {
                var then = (int)Math.Floor(at / 24f) + 1;
                var clock = at - (then - 1) * 24;
                var sky = Climate.SkyAt(then, clock);
                Live(1, Climate.DayOf(then, clock), clock, sky, Climate.Under(sky, clock));
            }
        }

        /// <summary>The share of it that stays on a slope so steep (degrees, of the slope's broad shape).</summary>
        public static float Held(float slope)
        {
            if (slope <= 25) return 1;
            if (slope <= 35) return 1 - 0.15f * (slope - 25) / 10;
            if (slope <= 45) return 0.85f - 0.35f * (slope - 35) / 10;
            if (slope <= 55) return 0.5f - 0.35f * (slope - 45) / 10;

            return Math.Max(0, 0.15f - 0.15f * (slope - 55) / 8);
        }
    }
}
