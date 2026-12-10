using System;
using System.Collections.Generic;
using System.Linq;
using GuWorld.Core;
using GuWorld.Core.Gen;

/// <summary>
/// Why the autotest once read "Деревня Гу Юэ: 0 raised, 0 drawn far" and "0 townsfolk shown"
/// (ROADMAP 9): a town (Scripts/World/Town.cs) raises its houses only in the cells round the hero and
/// draws the rest from afar only within its far reach, and the crowd (Townsfolk.cs) gives bodies only
/// within a few dozen metres — and the autotest counted them once, after its tour, with the hero at its
/// last and farthest stop. This mirrors the engine's rules (the same cell size, reaches and caps for
/// each quality) at every stop of the autotest's big tour, so the numbers the engine should log at
/// each stop (AutoTest.NoteHere) can be checked against these.
/// </summary>
static class AutotestReach
{
    // Town.cs: cells of 80 m; near (raised) and far (drawn in batches) by quality 0 / 1 / 2.
    const float Cell = 80;
    static readonly float[] Near = { 150, 210, 300 };
    static readonly float[] Far = { 520, 850, 1300 };
    // Townsfolk.cs: the reach and the most bodies by quality (People share 1).
    static readonly float[] Reach = { 45, 70, 95 };
    static readonly int[] Most = { 14, 28, 48 };

    public static void Run(WorldPlan plan, Action<bool, string> check, List<string> report)
    {
        // The big tour of AutoTest.Run, in its order.
        var stops = new List<(string name, Vec2 at)>
        {
            ("town_market", new Vec2(0, -104)),
            ("town_street_east", new Vec2(180, 10)),
            ("town_outskirts", new Vec2(-300, 120)),
        };

        foreach (var id in new[] { "bai_village", "xiong_village", "willow", "trade_post", "bandit_fort" })
        {
            var settlement = Regions.Settlement(id);

            if (settlement != null)
            {
                stops.Add((id, new Vec2(settlement.At.X, settlement.At.Z - 12)));
            }
        }

        foreach (var id in new[] { "peak", "great_tree", "tomb", "marsh" })
        {
            var place = Regions.Place(id);

            if (place != null)
            {
                stops.Add((id, new Vec2(place.At.X, place.At.Z - place.Radius - 6)));
            }
        }

        const int q = 1;
        var town = plan.Settlements.FirstOrDefault(s => s.Def.City);

        foreach (var (name, at) in stops)
        {
            var parts = new List<string>();

            foreach (var settlement in plan.Settlements)
            {
                var (raised, drawn) = Houses(settlement, at, Near[q], Far[q]);
                var shown = Folk(settlement, at, Reach[q], Most[q], 12);

                if (raised + drawn + shown > 0)
                {
                    parts.Add($"{settlement.Def.Name}: {raised} raised, {drawn} drawn far, {shown} townsfolk shown");
                }
            }

            report.Add($"  autotest stop {name,-17} ({at.X:0}, {at.Z:0}), quality 1, noon: " + (parts.Count > 0 ? string.Join("; ", parts) : "no town near (all 0)"));
        }

        if (town != null)
        {
            var market = stops[0].at;
            var last = stops[stops.Count - 1];
            var (raisedMarket, drawnMarket) = Houses(town, market, Near[q], Far[q]);
            var (raisedLast, drawnLast) = Houses(town, last.at, Near[q], Far[q]);
            var away = Vec2.Distance(last.at, town.Centre);
            check(raisedMarket > 50 && Folk(town, market, Reach[q], Most[q], 12) > 0, $"autotest reach: at the town's market the town raises houses ({raisedMarket}) and shows people");
            check(raisedLast == 0 && drawnLast == 0 && away > Far[q] + Cell, $"autotest reach: at the tour's last stop ({last.name}, {away:0} m from the town) nothing of it is raised or drawn — the old zeros were counted there");
            report.Add($"  autotest reach: the town at its market {raisedMarket} raised + {drawnMarket} drawn far; at {last.name} ({away:0} m away) {raisedLast} + {drawnLast}: the counts are now noted at every stop (AutoTest.NoteHere)");
        }
    }

    /// <summary>As Town.Refresh: cells whose middle is within `near` are raised (all their houses, once up), the rest within `far` + a cell drawn far.</summary>
    static (int raised, int drawn) Houses(SettlementPlan plan, Vec2 focus, float near, float far)
    {
        var cells = new Dictionary<(int, int), int>();

        foreach (var building in plan.Buildings)
        {
            var key = ((int)Math.Floor(building.At.X / Cell), (int)Math.Floor(building.At.Z / Cell));
            cells[key] = cells.TryGetValue(key, out var n) ? n + 1 : 1;
        }

        int raised = 0, drawn = 0;

        foreach (var kv in cells)
        {
            var middle = new Vec2((kv.Key.Item1 + 0.5f) * Cell, (kv.Key.Item2 + 0.5f) * Cell);
            var d = Vec2.Distance(middle, focus);

            if (d < near)
            {
                raised += kv.Value;
            }
            else if (d <= far + Cell)
            {
                drawn += kv.Value;
            }
        }

        return (raised, drawn);
    }

    /// <summary>As Townsfolk.Choose: the people out of doors within reach, at most `most`.</summary>
    static int Folk(SettlementPlan plan, Vec2 focus, float reach, int most, float hour)
    {
        var near = 0;

        foreach (var walker in plan.Walkers)
        {
            var pose = Crowd.At(walker, hour);

            if (!pose.Indoors && Vec2.Distance(pose.At, focus) < reach)
            {
                near++;
            }
        }

        return Math.Min(near, Math.Max(6, most));
    }
}
