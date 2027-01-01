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

        // Rime: from the foot up on a clear winter night, in spring and autumn from the middle of the mountain, never in summer, never by day.
        float Cold(float d) => Climate.ColdFrom(Climate.Warmth(d, 3, Sky.Clear, 0));
        check("rime of a cold clear night", Cold(35) < 0 && Cold(5) > 600 && Cold(5) < 1500 && Cold(15) > 2306 && Climate.Rime(3) == 1 && Climate.Rime(14) == 0 && Climate.Rime(9.5f) == 0, $"spring from {Cold(5):0} m, summer from {Cold(15):0} m");

        // The snow's edge goes up and down by a hillside, and on the whole lies where the height says.
        double sum = 0;
        float lowest = 0, highest = 0, steepest = 0;
        var of = 0;

        for (var z = -16000; z <= 16000; z += 160)
        {
            for (var x = -16000; x <= 16000; x += 160)
            {
                var edge = Climate.Edge(x, z);
                (lowest, highest, sum, of) = (Math.Min(lowest, edge), Math.Max(highest, edge), sum + edge, of + 1);
                steepest = Math.Max(steepest, Math.Max(Math.Abs(Climate.Edge(x + 10, z) - edge), Math.Abs(Climate.Edge(x, z + 10) - edge)));
            }
        }

        check("the snow's edge", lowest > -160 && lowest < -110 && highest < 160 && highest > 110 && Math.Abs(sum / of) < 4 && steepest < 20, $"{lowest:0}…{highest:0} m, mean {sum / of:0.0}, {steepest / 10:0.00} m in a metre");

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
                full &= kind == Climate.Leafy.Blossom ? Mean(kind, d, 1200).leaves == 0 : Mean(kind, d, 1200).leaves > 0.97f;
            }
        }

        check("all in leaf from the ninth day to the nineteenth", full, "");

        // The plum: bare, then in blossom, then in leaf, and never for long with neither.
        float BlossomOn(float d) => Mean(Climate.Leafy.Blossom, d, 500).leaves;
        check("the plum flowers on bare wood in the last days of winter", BlossomOn(34) < 0.05f && BlossomOn(38.5f) > 0.9f && BlossomOn(0.5f) > 0.7f && BlossomOn(6) < 0.02f && Mean(Climate.Leafy.Plum, 38.5f, 500).leaves < 0.03f && Mean(Climate.Leafy.Plum, 7, 500).leaves > 0.95f,
            $"{BlossomOn(34):0.00} {BlossomOn(38.5f):0.00} {BlossomOn(0.5f):0.00} {BlossomOn(2.6f):0.00} {BlossomOn(6):0.00}; leaves {Mean(Climate.Leafy.Plum, 2.6f, 500).leaves:0.00} {Mean(Climate.Leafy.Plum, 4, 500).leaves:0.00}");
        check("its picture is changed while the blossom lasts", Climate.Blossoms(36) && Climate.Blossoms(1) && !Climate.Blossoms(5) && !Climate.Blossoms(20), "");

        // What is called so goes so through the year.
        bool Is(string name, Climate.Leafy kind) => Climate.LeafyOf(name) == (int)kind;
        check("names and kinds", Is("qm_leaf_plum", Climate.Leafy.Plum) && Is("qm_bough_plum_flower", Climate.Leafy.Blossom) && Is("Maple_Old", Climate.Leafy.Maple) && Is("Giant_Old_A", Climate.Leafy.Fir) && Is("Azalea_Broken", Climate.Leafy.Azalea) && Is("Wild_Rose", Climate.Leafy.Rose)
            && Is("Red_Berry", Climate.Leafy.Berry) && Is("Fern_Large", Climate.Leafy.Shrub) && Climate.LeafyOf("Dead_Adult") < 0 && Climate.LeafyOf("qm_rock") < 0, "");

        // A tree's number is its own, by its size, and all numbers are about as many.
        var tenths = new int[10];

        for (var i = 0; i < 5000; i++)
        {
            tenths[Math.Min(9, (int)(Climate.NumberOf(0.7f + i * 0.0001337f) * 10))]++;
        }

        check("numbers by size are spread evenly", Array.TrueForAll(tenths, n => n > 330 && n < 670) && Climate.NumberOf(1.0734f) == Climate.NumberOf(1.0734f), string.Join(" ", tenths));

        // The woods from afar: green in summer, red or gold in autumn, the twigs' grey in winter; no jump from one day's hour to the next.
        (float r, float g, float b) Seen(Climate.Leafy kind, float d, float height)
        {
            var (own, turned) = Climate.Afar(kind, d, height);
            // A summer crown there: its green, its brightness.
            return (0.055f * own.r + 0.073f * turned.r, 0.087f * own.g + 0.073f * turned.g, 0.032f * own.b + 0.073f * turned.b);
        }

        var green = Seen(Climate.Leafy.Maple, 15, 700);
        var scarlet = Seen(Climate.Leafy.Maple, 25, 700);
        var bare = Seen(Climate.Leafy.Broad, 35, 700);
        check("woods from afar", green.g > green.r * 1.3f && scarlet.r > scarlet.g * 2.5f && Math.Abs(bare.r - bare.g) < 0.04f && bare.r < 0.12f, $"summer {green.r:0.000} {green.g:0.000} {green.b:0.000}, autumn {scarlet.r:0.000} {scarlet.g:0.000} {scarlet.b:0.000}, winter {bare.r:0.000} {bare.g:0.000} {bare.b:0.000}");
        var leap = 0f;
        var leapAt = 0f;

        for (var d = 0f; d < 40; d += 0.05f)
        {
            foreach (var kind in new[] { Climate.Leafy.Maple, Climate.Leafy.Broad })
            {
                var a = Seen(kind, d, 900);
                var b = Seen(kind, (d + 0.05f) % 40, 900);
                var by = Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)));
                (leap, leapAt) = by > leap ? (by, d) : (leap, leapAt);
            }
        }

        check("they change without a jump", leap < 0.02f, $"{leap:0.000} at day {leapAt:0.0}");

        // Beasts by the season.
        check("beasts keep to their season", Climate.Stirs(Beast.Cricket, 15, 24) > 0.9f && Climate.Stirs(Beast.Cricket, 35, 3) == 0 && Climate.Stirs(Beast.Butterfly, 15, 10) == 0 && Climate.Stirs(Beast.Dragonfly, 15, 27) > 0.9f && Climate.Stirs(Beast.Leaf, 27, 12) > 1.5f
            && Climate.Stirs(Beast.Bee, 38, 13) > 0.25f && Climate.Stirs(Beast.Petal, 38, 5) == 1 && Climate.Stirs(Beast.Petal, 20, 25) == 0, "");

        // Snow on the boughs: it comes with the fall and goes before the snow on the ground does.
        var fell = new SnowCover();

        for (var h = 0; h < 10; h++)
        {
            fell.Live(1, 35, h, Sky.Snow, -4);
        }

        int onTop = (int)(1300 / SnowCover.Every);
        float laid = fell.Boughs[onTop], ground = fell.Depth[onTop];

        for (var h = 10; h < 34; h++)
        {
            fell.Live(1, 35 + h / 24, h % 24, Sky.Clear, 2);
        }

        check("boughs are white after a fall and clear within a day, the ground is not", laid > 0.03f && fell.Boughs[onTop] < 0.01f && ground > 0.08f && fell.Depth[onTop] > 0.02f, $"{laid * 100:0.0} and {ground * 100:0} cm, then {fell.Boughs[onTop] * 100:0.0} and {fell.Depth[onTop] * 100:0} cm");
        watch.Restart();
        var whitest = SnowCover.Deepest(33, 39, 12);
        check("the key finds a white day in the middle of winter", whitest >= 33 && whitest <= 39, $"day {whitest}, {watch.ElapsedMilliseconds} ms");

        // The clock: at midnight the hour turns a frame before the day is counted.
        var clock = new Elapsed();
        clock.Next(3, 23.9f);
        float still = clock.Next(3, 0.01f), midnight = clock.Next(4, 0.02f), on = clock.Next(4, 1.02f), back = clock.Next(1, 5);
        check("midnight is no jump, and a day set back is known", still == 0 && Math.Abs(midnight - 0.12f) < 0.01f && Math.Abs(on - 1) < 0.01f && back < 0, $"{still:0.00} {midnight:0.00} {on:0.00} {back:0.0}");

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
