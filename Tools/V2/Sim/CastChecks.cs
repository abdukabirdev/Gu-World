using System;
using System.Collections.Generic;
using System.Linq;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;

/// <summary>What is thrown by hand: a blade on its way through a wood and over a meadow, molten rock that runs down a slope and sets.</summary>
static class CastChecks
{
    public static void Run(Action<bool, string> check, List<string> notes, Func<(LivingWorld world, Action<string, float, float, float, float> plant)> meadow)
    {
        Blade(check, meadow);
        Lavas(check, notes);
    }

    /// <summary>It flies by steps, as the engine makes it fly.</summary>
    static (Impact left, float far) Flies(LivingWorld world, Impact blade, float far, float step = 0.75f)
    {
        var gone = 0f;

        while (gone < far && blade.Power > 0.05f)
        {
            blade.Flies = step;
            world.Sweep(blade.At, blade.At + blade.Dir * step, blade.Edge, blade.Radius, blade);
            blade.Power = world.Strike(blade, false);
            blade.At += blade.Dir * step;
            gone += step;
        }

        return (blade, gone);
    }

    static void Blade(Action<bool, string> check, Func<(LivingWorld world, Action<string, float, float, float, float> plant)> meadow)
    {
        var (world, plant) = meadow();

        // Three thin stems in a row, a thick oak behind them: the blade goes through the first ones and stays in the last.
        plant("bamboo", 300, 300, 12, 0.05f);
        plant("bamboo", 303, 300.3f, 12, 0.05f);
        plant("bamboo", 306, 299.8f, 12, 0.05f);
        plant("oak", 312, 300, 24, 0.9f);
        var (left, far) = Flies(world, new Impact(ImpactKind.Cut, 14, new V3(290, 101.2f, 300), new V3(1, 0, 0), 1.2f), 40);
        var down = world.Trees.Values.Count(t => t.Down);
        var oak = world.Trees[LivingWorld.KeyOf(312, 300)];
        check(down == 3 && !oak.Down && oak.Notches.Count == 1, $"cast: a blade in flight fells three thin stems ({down}) and stays in an oak behind them ({oak.Notches.Count} notch), {left.Power:0.0} left after {far:0} m");

        // Each stem is cut once, however many steps the flight is made of.
        (world, plant) = meadow();
        plant("oak", 312, 300, 18, 0.45f);
        Flies(world, new Impact(ImpactKind.Cut, 6, new V3(290, 101.2f, 300), new V3(1, 0, 0), 1.2f), 40, 0.13f);
        check(world.Trees[LivingWorld.KeyOf(312, 300)].Notches.Count == 1, $"cast: small steps of its flight cut a trunk once ({world.Trees[LivingWorld.KeyOf(312, 300)].Notches.Count})");

        // Beside a tree, out of reach, it does nothing to it.
        (world, plant) = meadow();
        plant("bamboo", 300, 303, 12, 0.05f);
        Flies(world, new Impact(ImpactKind.Cut, 14, new V3(290, 101.2f, 300), new V3(1, 0, 0), 1.2f), 30);
        check(!world.Trees.Values.Any(t => t.Down), "cast: a blade three metres off leaves a stem standing");

        // Flat and low over the meadow it mows a strip as wide as it is, and does not dig; high over it nothing is touched.
        (world, plant) = meadow();
        Flies(world, new Impact(ImpactKind.Cut, 14, new V3(290, 100.3f, 500), new V3(1, 0, 0), 1.2f), 20);
        check(!world.Grows(300.5f, 500.5f) && !world.Grows(300.5f, 499.5f) && world.Grows(300.5f, 503.5f) && world.Soil.Squares.Count == 0, "cast: flat and low over a meadow it mows a strip and digs nothing");
        (world, plant) = meadow();
        Flies(world, new Impact(ImpactKind.Cut, 14, new V3(290, 101.8f, 500), new V3(1, 0, 0), 1.2f), 20);
        check(world.Grows(300.5f, 500.5f), "cast: at the height of a man's head it touches no grass");
    }

    static void Lavas(Action<bool, string> check, List<string> notes)
    {
        // A hillside one in three, falling to the east.
        float Slope(float x, float z) => 100 - x * 0.33f;
        var lava = new Lava(Slope, (x, z) => 0);

        for (var i = 0; i < 80; i++)
        {
            lava.Pour(0, 0, 0.04f);
            lava.Live(0.1f, 0);
        }

        var poured = lava.Volume;
        check(Math.Abs(poured - 3.2f) < 0.05f, $"cast: of 3.2 cubic metres of lava {poured:0.00} are there: none is lost on the way");

        for (var i = 0; i < 900; i++)
        {
            lava.Live(0.1f, 0);
        }

        float low = lava.Cells.Max(c => c.MiddleX), high = lava.Cells.Min(c => c.MiddleX), wide = lava.Cells.Max(c => c.MiddleZ) - lava.Cells.Min(c => c.MiddleZ);
        check(Math.Abs(lava.Volume - 3.2f) < 0.06f && low > 4 && high > -2.5f && low > wide * 0.5f, $"cast: it runs {low:0.0} m down the slope, {-high:0.0} m up it, {wide:0.0} m wide; {lava.Volume:0.00} cubic metres");
        check(lava.Running == 0, $"cast: in a minute and a half it has set ({lava.Running} cells creep yet, {lava.Glowing} glow)");

        // Water on it: dark at once where it fell.
        lava = new Lava(Slope, (x, z) => 0);
        lava.Pour(0, 0, 1);
        lava.Live(0.3f, 0);
        var ran = lava.Running;
        lava.Cool(0, 0, 4, 0.9f);
        lava.Live(0.1f, 0);
        check(ran > 4 && lava.Running <= ran / 8, $"cast: a pail of water sets it where it runs ({ran} cells before, {lava.Running} after)");

        // What comes after runs over what has set.
        var top = lava.Of(0, 0).Top;
        lava.Pour(0, 0, 0.5f);
        check(lava.Of(0, 0).Top > top + 0.1f && lava.Of(0, 0).Set > 0, $"cast: more of it lies on what has set ({(lava.Of(0, 0).Top - top) * 100:0} cm higher)");

        // In a pool it is stone in a moment.
        lava = new Lava(Slope, (x, z) => 1);
        lava.Pour(0, 0, 1);

        for (var i = 0; i < 30; i++)
        {
            lava.Live(0.1f, 0);
        }

        check(lava.Running == 0, "cast: under water it sets in three seconds");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        lava = new Lava(Slope, (x, z) => 0);

        for (var i = 0; i < 300; i++)
        {
            lava.Pour(0, 0, 0.1f);
            lava.Live(0.1f, 0);
        }

        notes.Add($"living: thirty cubic metres of lava over {lava.Cells.Count} cells cost {watch.ElapsedMilliseconds / 300f:0.00} ms a beat");
        check(watch.ElapsedMilliseconds < 1500 && lava.Cells.Count <= Lava.Most, $"cast: {lava.Cells.Count} cells of lava, {watch.ElapsedMilliseconds / 300f:0.00} ms a beat");
    }
}
