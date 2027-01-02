using System;
using System.Collections.Generic;
using System.Diagnostics;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;

/// <summary>
/// The water that runs (<see cref="Flow"/>): from a river down a ditch into a pit, over its rim into the next, against a
/// bank; poured on a slope; how much of it there is, and how long it takes the machine.
/// </summary>
static class WaterChecks
{
    sealed class Place
    {
        /// <summary>The land, what was dug out of it (or heaped on it), and what it is made of.</summary>
        public Func<float, float, float> Land = (x, z) => 100, Dug = (x, z) => 0;
        public Func<float, float, Matter> Of = (x, z) => Matter.RockLight;
        public Func<float, float, float, float?> Stream = (x, z, reach) => null;
        public readonly Flow Flow;

        public Place() => Flow = new Flow(-500, (x, z) => Land(x, z), (x, z) => Land(x, z) + Dug(x, z), (x, z, r) => Stream(x, z, r), (x, z) => Of(x, z));

        public void Run(float seconds, float rain = 0, Action<float> each = null)
        {
            for (var t = 0f; t < seconds; t += 1 / 60f)
            {
                Flow.Live(1 / 60f, rain, 15, 0, 0);
                each?.Invoke(t);
            }
        }
    }

    /// <summary>A round pit with steep sides.</summary>
    static float Pit(float x, float z, float px, float pz, float radius, float depth)
    {
        var far = (float)Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)) / radius;

        return far >= 1 ? 0 : -depth * Math.Min(1, (1 - far) * 3);
    }

    public static void Run(Action<bool, string> check, List<string> notes)
    {
        // 1. A river at x < 0, its water at 99.6; a ditch from it to a pit whose rim is higher than the river.
        var one = new Place
        {
            Land = (x, z) => x < 0 ? 98.8f : 100,
            Stream = (x, z, reach) => x < reach ? 99.6f : (float?)null,
            Dug = (x, z) => x < 0 ? 0 : Math.Min(Pit(x, z, 7, 0, 2, 1.2f), x < 6 && Math.Abs(z) < 0.5f ? -0.7f - x * 0.02f : 0),
        };
        one.Flow.Again(4, 0, 5);
        var reached = -1f;
        one.Run(60, 0, t => reached = reached < 0 && one.Flow.DeepAt(7, 0) > 0.05f ? t : reached);
        var face = one.Flow.FaceAt(7, 0) ?? 0;
        check(reached > 1 && reached < 12, $"water from the river comes down the ditch and is in the pit, 6 m off, after {reached:0.0} s");
        check(Math.Abs(face - 99.6f) < 0.02f, $"the pit fills to the river's own height and no higher: {face:0.00} of 99.60");
        check(one.Flow.DeepAt(7, 4) == 0 && one.Flow.DeepAt(3, 2) == 0, "the land beside the ditch stays dry");

        // 1a. A pit a step from the river, and no ditch to it: the ground there is full of the river's water, and it comes in by itself.
        foreach (var (of, minutes, least, most) in new[] { (Matter.Sand, 2f, 0.35f, 0.62f), (Matter.Pebble, 2f, 0.35f, 0.62f), (Matter.Soil, 5f, 0.20f, 0.60f), (Matter.Clay, 5f, 0.003f, 0.20f) })
        {
            var pit = new Place { Land = one.Land, Stream = one.Stream, Of = (x, z) => x < 0 ? Matter.Pebble : of, Dug = (x, z) => x < 0.4f ? 0 : Pit(x, z, 1.5f, 0, 1.1f, 0.9f) };
            pit.Flow.Again(1.5f, 0, 1.2f);
            pit.Run(20);
            var soon = pit.Flow.DeepAt(1.25f, 0);

            // As the game does it: what runs is reckoned all the time, what has come to rest every three seconds.
            for (var step = 1; step < (minutes * 60 - 20) * 20; step++)
            {
                pit.Flow.Live(0.05f, 0, 15, 0, 0);

                if (step % 60 == 0)
                {
                    pit.Flow.Looks();
                    pit.Flow.Ages(0.05f, 0, 15);
                }
            }

            var late = pit.Flow.DeepAt(1.25f, 0);
            check(late > least && late < most && late >= soon, $"a pit by the river with no ditch to it, in {Matters.Of(of).Name.ToLowerInvariant()}: {soon:0.00} m after twenty seconds, {late:0.00} after {minutes:0} minutes (the river stands 0.50 over its floor)");
        }

        // 1b. What it carries: brown in the fresh ditch, clear again where it has stood.
        var brown = new Place { Land = one.Land, Stream = one.Stream, Dug = one.Dug, Of = (x, z) => x < 0 ? Matter.Pebble : Matter.Soil };
        brown.Flow.Again(4, 0, 5);
        brown.Run(12);
        var (_, _) = brown.Flow.SpeedAt(3, 0);
        float Mud(float x)
        {
            var sheet = brown.Flow.Of(brown.Flow.SquareOf(x), brown.Flow.SquareOf(0));

            return sheet.Mud[(int)Math.Round((x - brown.Flow.CornerOf(sheet.X)) / Flow.Step)];
        }

        float fresh = Mud(7);
        brown.Run(300);
        check(fresh > 0.5f && Mud(7) < fresh * 0.5f, $"water in a fresh pit in the soil is muddy and clears by and by: {fresh:0.00}, five minutes later {Mud(7):0.00}");

        // 1c. Beside the great river, yellow with loess all the year, the pit it has filled to its own height is as yellow as it, and stays so; one filled from elsewhere is not.
        foreach (var fed in new[] { true, false })
        {
            var yellow = new Place { Land = one.Land, Stream = one.Stream, Dug = fed ? one.Dug : (x, z) => x < 0 ? 0 : Pit(x, z, 5, 0, 2, 0.7f), Of = (x, z) => fed ? Matter.Pebble : Matter.RockLight };
            yellow.Flow.Carries = (x, z) => x < 6 ? 1 : 0.9f;
            yellow.Flow.Again(4, 0, 5);

            if (!fed)
            {
                yellow.Flow.Pour(new V3(5, 100.5f, 0), 1, 5200, new V3(0, -1, 0), 0);
            }

            yellow.Run(240);
            var sheet = yellow.Flow.Of(yellow.Flow.SquareOf(5), yellow.Flow.SquareOf(0));
            var k = (int)Math.Round((5 - yellow.Flow.CornerOf(sheet.X)) / Flow.Step);
            check(sheet.Deep[k] > 0.02f && (fed ? sheet.Mud[k] > 0.8f && Flow.Yellow(sheet, k) : sheet.Mud[k] < 0.3f && !Flow.Yellow(sheet, k)), $"by the yellow river a pit filled {(fed ? "by it" : "from a jet")} is {(fed ? "yellow" : "clear")} after four minutes: mud {sheet.Mud[k]:0.00}, its face at {sheet.Ground[k] + sheet.Deep[k]:0.00}");
        }

        // 2. The same ditch with a bank of earth across it.
        var bank = new Place { Land = one.Land, Stream = one.Stream };
        bank.Dug = (x, z) => x > 3 && x < 3.8f ? 0.1f : one.Dug(x, z);
        bank.Flow.Again(4, 0, 5);
        bank.Run(40);
        check(bank.Flow.DeepAt(2, 0) > 0.2f && bank.Flow.DeepAt(7, 0) == 0, $"a bank across the ditch holds it: {bank.Flow.DeepAt(2, 0):0.00} m before it, {bank.Flow.DeepAt(7, 0):0.00} m behind");
        // Then the bank is dug through.
        bank.Dug = one.Dug;
        bank.Flow.Again(3.4f, 0, 1);
        bank.Run(60);
        check(Math.Abs((bank.Flow.FaceAt(7, 0) ?? 0) - 99.6f) < 0.03f, $"dug through, it lets the water by: {bank.Flow.FaceAt(7, 0) ?? 0:0.00}");

        // 3. Nobody dug: the river stays in its bed, though the land beyond the bank lies lower than its water.
        var calm = new Place { Land = (x, z) => x < 0 ? 98.8f : 99.3f, Stream = one.Stream };
        calm.Flow.Again(4, 0, 2);
        calm.Run(10);
        check(calm.Flow.DeepAt(3, 0) == 0, "an unopened bank holds the river even where the land behind it is lower");

        // 4. Two pits on a slope: the upper fills, runs over the lowest of its rim, and the lower gets the rest.
        var two = new Place { Land = (x, z) => 100 - 0.15f * x };
        two.Dug = (x, z) => Math.Min(Pit(x, z, -4, 0, 1.6f, 0.6f), Pit(x, z, 2, 0, 1.6f, 0.6f));
        two.Flow.Pour(new V3(-4, 101, 0), 1.2f, 6000, new V3(0, -1, 0), 0);
        two.Run(45);
        float upper = two.Flow.Litres(-4, 0, 2.2f), lower = two.Flow.Litres(2, 0, 2.2f), all = (float)two.Flow.Whole();
        check(upper > 800 && lower > 800, $"6000 litres poured into the upper pit: {upper:0} stay there, {lower:0} have run over into the lower");
        check(Math.Abs(all + two.Flow.Lost - 6000) < 30, $"nothing of it is lost or made on the way: {all:0} litres are there, {two.Flow.Lost:0} dried up, of 6000");
        notes.Add($"running water: two pits {upper:0} and {lower:0} litres, {all:0} in all, {two.Flow.Lost:0} dried up");

        // 5. A jet of 320 litres down a slope of soil.
        var jet = new Place { Land = (x, z) => 100 - 0.36f * x, Of = (x, z) => Matter.Soil };
        jet.Flow.Springs.Add(new Flow.Spring { At = new V3(0, 100, 0), Way = new V3(1, 0, 0), Radius = 0.7f, Litres = 320, Left = 0.7f, Speed = 2 });
        float farthest = 0, at2 = 0, fastest = 0;
        jet.Run(40, 0, t =>
        {
            for (var x = farthest; x < 30; x += 0.25f)
            {
                if (jet.Flow.DeepAt(x, 0) > 0.003f)
                {
                    farthest = x;
                }
            }

            at2 = t < 2 ? farthest : at2;
            var (vx, _) = jet.Flow.SpeedAt(3, 0);
            fastest = Math.Max(fastest, vx);
        });
        check(farthest > 4 && farthest < 22, $"a jet of 320 litres runs {farthest:0.0} m down a slope of twenty degrees ({at2:0.0} m in the first two seconds, {fastest:0.0} m/s at most)");
        notes.Add($"running water: a jet runs {farthest:0.0} m in all, {at2:0.0} m in two seconds, {fastest:0.0} m/s; the ditch is through in {reached:0.0} s, its pit at {face:0.00}");
        check(jet.Flow.Whole() < 6, $"and the soil has drunk it in forty seconds: {jet.Flow.Whole():0.0} litres are left");

        // 6. Rest: a pool that is full lies still and costs nothing.
        var rests = -1f;
        two.Run(150, 0, t => rests = rests < 0 && two.Flow.Running == 0 ? t : rests);
        check(rests >= 0, $"when it has come to rest nothing is reckoned any more: {two.Flow.Running} squares of {two.Flow.Sheets.Count} run");
        notes.Add($"running water: the last of it is over the rim and all lies still {rests + 45:0} s after");
        var low = float.MaxValue;
        var high = float.MinValue;

        for (var x = 1f; x < 3; x += 0.25f)
        {
            if (two.Flow.FaceAt(x, 0, 0.05f) is float y)
            {
                low = Math.Min(low, y);
                high = Math.Max(high, y);
            }
        }

        check(high - low < 0.005f, $"the face of a pool is level: {(high - low) * 1000:0.0} mm from end to end");

        // 7. Rain gathers in what was dug; on the meadow round it there is none.
        var wet = new Place { Dug = (x, z) => Pit(x, z, 0, 0, 1.5f, 0.6f) };
        wet.Flow.Make(wet.Flow.SquareOf(0), wet.Flow.SquareOf(0));

        for (var i = 0; i < 60; i++)
        {
            wet.Flow.Ages(1 / 60f, 1, 15);
            wet.Run(1, 1);
        }

        check(wet.Flow.DeepAt(0, 0) > 0.15f && wet.Flow.DeepAt(3, 0) == 0, $"an hour of heavy rain leaves {wet.Flow.DeepAt(0, 0):0.00} m in a pit, and none on the grass");

        // 8. The save.
        var saved = two.Flow.Save();
        var before = two.Flow.Whole();
        two.Flow.Load(saved);
        check(Math.Abs(two.Flow.Whole() - before) < before * 0.02, $"saved and read again it is as much: {two.Flow.Whole():0} of {before:0} litres in {saved.Length} letters");

        // 9. How long it takes: a flood over thirty squares.
        var flood = new Place { Land = (x, z) => 100 - 0.05f * x + 0.15f * (float)Math.Sin(x * 0.7f) * (float)Math.Cos(z * 0.6f) };
        flood.Flow.Pour(new V3(0, 101, 0), 12, 90000, new V3(0, -1, 0), 0);
        flood.Run(3);
        var clock = Stopwatch.StartNew();
        flood.Run(5);
        var ms = clock.Elapsed.TotalMilliseconds;
        var bad = 0;

        foreach (var sheet in flood.Flow.Sheets.Values)
        {
            foreach (var deep in sheet.Deep)
            {
                bad += float.IsNaN(deep) || deep < 0 || deep > 3 ? 1 : 0;
            }
        }

        check(bad == 0, "no node has less than none of it, or a wall of it");
        notes.Add($"running water: {flood.Flow.Running} squares of {flood.Flow.Sheets.Count} cost {ms / 5:0.0} ms a second here, {ms / 300:0.00} ms a frame");
    }
}
