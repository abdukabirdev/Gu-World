using System;
using System.Collections.Generic;
using GuWorld.Core;
using GuWorld.Core.Living;

/// <summary>The year against the tables of Claude/together/design/climate.md and water-ice-snow.md.</summary>
static class ClimateChecks
{
    public static void Run(Action<bool, string> told, List<string> notes)
    {
        void check(string what, bool holds, string numbers) => told(holds, numbers == "" ? what : $"{what}: {numbers}");

        // The table of warmth: clear, in the open, at three in the afternoon and at three at night.
        var places = new (string name, float height, int[] day, int[] night)[]
        {
            ("foot", 40, new[] { 24, 35, 23, 13 }, new[] { 8, 19, 7, -3 }),
            ("Xiong", 162, new[] { 23, 34, 22, 12 }, new[] { 7, 18, 6, -4 }),
            ("Bai", 440, new[] { 21, 32, 20, 10 }, new[] { 5, 16, 4, -6 }),
            ("Gu Yue", 769, new[] { 19, 30, 18, 8 }, new[] { 3, 14, 2, -8 }),
            ("summit", 2215, new[] { 10, 21, 9, -1 }, new[] { -6, 5, -7, -17 }),
        };
        var worst = 0f;

        foreach (var (_, height, day, night) in places)
        {
            for (var s = 0; s < 4; s++)
            {
                worst = Math.Max(worst, Math.Abs(Climate.Warmth(s * 10 + 5, 15, Sky.Clear, height) - day[s]));
                worst = Math.Max(worst, Math.Abs(Climate.Warmth(s * 10 + 5, 3, Sky.Clear, height) - night[s]));
            }
        }

        check("the table of warmth holds", worst < 0.75f, $"worst by {worst:0.00} degrees");

        // No jumps through the year.
        var jump = 0f;

        for (var d = 0f; d < 40; d += 0.05f)
        {
            jump = Math.Max(jump, Math.Abs(Climate.Foot(d) - Climate.Foot((d + 0.05f) % 40)));
        }

        check("the year has no jumps", jump < 0.12f, $"{jump:0.000}");

        // Where rain turns to snow.
        float Line(float d, float hour)
        {
            for (var h = 0f; h < 2300; h += 5)
            {
                if (Climate.Warmth(d, hour, Sky.Rain, h) <= 2)
                {
                    return h;
                }
            }

            return 9999;
        }

        check("a winter day's rain is snow above 900 m", Math.Abs(Line(35, 15) - 900) < 150, $"{Line(35, 15):0}");
        check("a spring night's above 750 m", Math.Abs(Line(5, 3) - 750) < 250, $"{Line(5, 3):0}");
        check("in summer it rains on the summit too, by day and by night", Line(15, 15) > 2300 && Line(15, 3) > 2215, $"{Line(15, 15):0}, {Line(15, 3):0}");
        check("on a winter night it snows at the foot", Climate.FallsAt(Sky.Rain, Climate.Warmth(35, 3, Sky.Rain, 80)) == Falls.Snow, "");
        check("sleet between", Climate.FallsAt(Sky.Rain, 2) == Falls.Sleet && Climate.FallsAt(Sky.Rain, 4) == Falls.Rain && Climate.FallsAt(Sky.Clear, -9) == Falls.Nothing, "");
        check("the sky seen from the heights", Climate.SeenAt(Sky.Storm, -2) == Sky.Snow && Climate.SeenAt(Sky.Storm, 12) == Sky.Storm && Climate.SeenAt(Sky.Snow, 9) == Sky.Rain, "");

        // The weather's chances over a hundred years.
        var seen = new int[4, 6];

        for (var day = 1; day <= 4000; day++)
        {
            var season = (int)Climate.SeasonOf(Climate.DayOf(day, 0));
            seen[season, (int)Climate.SkyAt(day, 10)]++;
            seen[season, (int)Climate.SkyAt(day, 20)]++;
        }

        check("storms in summer, none in winter", seen[1, (int)Sky.Storm] > 260 && seen[3, (int)Sky.Storm] == 0, $"{seen[1, (int)Sky.Storm] / 20f:0.0} %, {seen[3, (int)Sky.Storm] / 20f:0.0} %");
        check("autumn is the clearest", seen[2, 0] > seen[0, 0] && seen[2, 0] > seen[1, 0], $"{seen[0, 0] / 20f:0} {seen[1, 0] / 20f:0} {seen[2, 0] / 20f:0} {seen[3, 0] / 20f:0} %");

        // Thirty years of snow.
        var snow = new SnowCover();
        var heights = new[] { 160f, 440, 770, 1100, 1500, 1800, 2215 };
        var lies = new float[4, heights.Length];
        var deep = new float[heights.Length];
        var hours = new int[4];
        var watch = System.Diagnostics.Stopwatch.StartNew();

        for (var day = 1; day <= 1200 + 40; day++)
        {
            for (var hour = 0; hour < 24; hour++)
            {
                var sky = Climate.SkyAt(day, hour);
                var d = Climate.DayOf(day, hour);
                snow.Live(1, d, hour, sky, Climate.Under(sky, hour));

                if (day <= 40)
                {
                    continue;
                }

                var season = (int)Climate.SeasonOf(d);
                hours[season]++;

                for (var h = 0; h < heights.Length; h++)
                {
                    var at = snow.At(heights[h]);
                    lies[season, h] += at > 0.01f ? 1 : 0;

                    if (season == 3)
                    {
                        deep[h] = Math.Max(deep[h], at);
                    }
                }
            }
        }

        var line = new[] { "spring", "summer", "autumn", "winter" };

        for (var s = 0; s < 4; s++)
        {
            var text = "";

            for (var h = 0; h < heights.Length; h++)
            {
                text += $" {heights[h]:0} m {100 * lies[s, h] / hours[s]:0} %";
            }

            notes.Add($"snow lies in {line[s]}:{text}");
        }

        notes.Add($"deepest in thirty winters: {string.Join(", ", Array.ConvertAll(deep, d => (d * 100).ToString("0")))} cm; {watch.ElapsedMilliseconds} ms for 31 years");
        float Share(int s, int h) => 100 * lies[s, h] / hours[s];
        check("snow lies in winter about as the table says", Math.Abs(Share(3, 2) - 41) < 20 && Math.Abs(Share(3, 4) - 76) < 20 && Share(3, 6) > 70, $"{Share(3, 2):0} {Share(3, 4):0} {Share(3, 6):0}");
        check("no snow below the summit in summer", Share(1, 2) < 1 && Share(1, 4) < 10 && Share(1, 6) < 45, $"{Share(1, 4):0} {Share(1, 6):0}");

        var then = new SnowCover();
        watch.Restart();
        then.Since(14, 14);
        check("the bare mountain opens without snow", then.At(2215) < 0.02f && then.At(1000) == 0, $"{then.At(2215) * 100:0.0} cm on the summit, {watch.ElapsedMilliseconds} ms");
        then.Since(36, 12);
        notes.Add($"on the 36th day: {then.At(160) * 100:0} cm at Xiong, {then.At(770) * 100:0} at Gu Yue, {then.At(1500) * 100:0} at 1500 m, {then.At(2215) * 100:0} on the summit");

        // Fire.
        check("fire by the season", Math.Abs(Climate.Fire(5) - 0.95f) < 0.001f && Math.Abs(Climate.Lasts(27) - 1.10f) < 0.02f && Climate.Fire(-20) == 0.9f, $"{Climate.Fire(5):0.00} {Climate.Lasts(27):0.00}");
        check("grass burns faster in summer", Math.Abs(Climate.Runs(27, 0.9f) - 1.2f) < 0.1f && Math.Abs(Climate.Runs(5, 0.6f) - 0.8f) < 0.06f, $"{Climate.Runs(27, 0.9f):0.00} {Climate.Runs(5, 0.6f):0.00}");
        check("a day dries the grass", Math.Abs(Climate.Dry(24, 27) - 0.9f) < 0.05f && Math.Abs(Climate.Dry(24, 5) - 0.6f) < 0.06f, $"{Climate.Dry(24, 27):0.00} {Climate.Dry(24, 5):0.00}");

        // Leaves.
        (float leaves, float turned) Mean(Climate.Leafy kind, float d, float height)
        {
            float a = 0, b = 0;

            for (var i = 0; i < 200; i++)
            {
                var (leaf, turn) = Climate.Leaves(kind, d, height, (i + 0.5f) / 200);
                a += leaf / 200;
                b += turn / 200;
            }

            return (a, b);
        }

        var summer = Mean(Climate.Leafy.Maple, 15, 800);
        var red = 0;

        for (var i = 0; i < 1000; i++)
        {
            red += Climate.Leaves(Climate.Leafy.Maple, 15, 800, (i + 0.5f) / 1000).turned > 0.4f ? 1 : 0;
        }

        check("four maples in a hundred are red in summer", red > 20 && red < 60 && summer.leaves > 0.999f, $"{red / 10f:0.0} %, leaves {summer.leaves:0.00}");
        float high = Mean(Climate.Leafy.Maple, 22, 1500).turned, low = Mean(Climate.Leafy.Maple, 22, 160).turned;
        check("autumn comes down the mountain", high > 0.6f && low < 0.45f, $"{high:0.00} above, {low:0.00} below on day 22");
        check("winter is bare but for the evergreens", Mean(Climate.Leafy.Broad, 35, 500).leaves < 0.1f && Mean(Climate.Leafy.Maple, 35, 500).leaves < 0.06f && Mean(Climate.Leafy.Pine, 35, 500).leaves > 0.999f, "");
        check("the willow is first and last", Mean(Climate.Leafy.Willow, 1, 770).leaves > 0.55f && Mean(Climate.Leafy.Maple, 1, 770).leaves < 0.2f && Mean(Climate.Leafy.Willow, 30, 770).leaves > 0.4f && Mean(Climate.Leafy.Maple, 30, 770).leaves < 0.2f, $"{Mean(Climate.Leafy.Willow, 1, 770).leaves:0.00} {Mean(Climate.Leafy.Maple, 1, 770).leaves:0.00}, {Mean(Climate.Leafy.Willow, 30, 770).leaves:0.00} {Mean(Climate.Leafy.Maple, 30, 770).leaves:0.00}");
        var full = true;

        for (var d = 9f; d < 19; d += 0.5f)
        {
            foreach (Climate.Leafy kind in Enum.GetValues(typeof(Climate.Leafy)))
            {
                full &= Mean(kind, d, 1200).leaves > 0.97f;
            }
        }

        check("all in leaf from the ninth day to the nineteenth", full, "");

        // From season to season by the key.
        var when = 14;
        var order = "";

        for (var i = 0; i < 5; i++)
        {
            when = Climate.NextSeason(when);
            order += Climate.Name(Climate.SeasonOf(Climate.DayOf(when, 12))) + " ";
        }

        check("the key goes round the year", order == "Осень Зима Весна Лето Осень ", order + when);
        check("hunger in frost, weariness in the heat", Climate.Hunger(35, -3, false) == 1.5f && Climate.Hunger(35, 4, false) == 1.25f && Climate.Hunger(15, 25, false) == 1 && Climate.Tires(30, false, false) == 1.2f && Climate.Tires(20, false, false) == 1, "");
        check("hours without rain", Climate.SinceRain(3, 5) >= 0 && Climate.SinceRain(300, 23) <= 100, $"{Climate.SinceRain(3, 5):0.0}");
    }
}
