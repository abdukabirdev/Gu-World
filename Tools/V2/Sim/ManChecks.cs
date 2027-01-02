using System;
using System.Collections.Generic;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Mannequin;

/// <summary>The white man without the game: his feats keep to the ground and do not jerk, his feet stand while they bear him, his skin is whole.</summary>
static class ManChecks
{
    const float Step = 1 / 60f;

    public static void Run(Action<bool, string> check, List<string> notes)
    {
        Feats_(check, notes);
        Walks(check, notes, 1.4f, 0.55f);
        Walks(check, notes, 6.5f, 0.15f);
        Skin(check, notes);
    }

    static bool Whole(V3 at) => !float.IsNaN(at.X + at.Y + at.Z) && Math.Abs(at.X) + Math.Abs(at.Y) + Math.Abs(at.Z) < 50;

    static void Feats_(Action<bool, string> check, List<string> notes)
    {
        var all = new List<Feat>(Feats.All) { Feats.FromBack, Feats.FromFront, Feats.Cold, Feats.Fire, Feats.Throw };
        float deepest = 0, fastest = 0;
        string low = "", quick = "";

        foreach (var feat in all)
        {
            Figure now = new Figure(), was = new Figure();
            var whole = true;
            float own = 0, jerk = 0;
            string where = "", when = "";

            for (var t = 0f; t <= feat.Long; t += Step)
            {
                feat.At(t).Solve(now, (float x, float z, out V3 up) => { up = V3.Up; return 0; });

                for (var i = 0; i < Frame.Count; i++)
                {
                    whole &= Whole(now.At[i]);
                    var pace = t > 0 ? (now.At[i] - was.At[i]).Length / Step : 0;

                    if (now.At[i].Y < own)
                    {
                        (own, where) = (now.At[i].Y, $"{(Bone)i} {t:0.00}");
                    }

                    if (pace > jerk)
                    {
                        (jerk, when) = (pace, $"{(Bone)i} {t:0.00}");
                    }

                    if (now.At[i].Y < deepest)
                    {
                        (deepest, low) = (now.At[i].Y, $"{feat.Name}, {(Bone)i} at {t:0.00} s");
                    }

                    if (pace > fastest)
                    {
                        (fastest, quick) = (pace, $"{feat.Name}, {(Bone)i} at {t:0.00} s");
                    }
                }

                was.Take(now);
            }

            if (own < -0.05f || jerk > 20)
            {
                notes.Add($"white man: {feat.Name}: lowest {own:0.00} ({where}), fastest {jerk:0.0} ({when})");
            }

            check(whole, $"white man: {feat.Name} has a place for every bone at every moment");
        }

        check(deepest > -0.06f, $"white man: nothing of him goes under the ground (lowest {deepest * 100:0} cm: {low})");
        check(fastest < 34, $"white man: no limb jumps (fastest {fastest:0.0} m/s: {quick})");
        notes.Add($"white man: {all.Count} feats, the fastest limb {fastest:0.0} m/s ({quick})");
    }

    /// <summary>On level ground, as fast as told: at any moment of a walk one foot stands still on the earth; running, only while it bears him.</summary>
    static void Walks(Action<bool, string> check, List<string> notes, float fast, float least)
    {
        var stride = new Stride();
        Figure now = new Figure();
        var at = new V3(0, 0, 0);
        stride.Stand(at, 0, (x, z) => 0);
        var was = new V3[2];
        int stands = 0, all = 0;

        for (var t = 0f; t < 6; t += Step)
        {
            at += new V3(0, 0, fast * Step);
            stride.Go(at, 0, new V3(0, 0, fast), 0, (x, z) => 0, Step).Solve(now);
            var still = float.MaxValue;

            for (var side = 0; side < 2; side++)
            {
                var foot = at + now.At[side == 0 ? (int)Bone.ToesL : (int)Bone.ToesR];
                still = Math.Min(still, (foot - was[side]).Length / Step);
                was[side] = foot;
            }

            if (t > 2)
            {
                all++;
                stands += still < 0.12f ? 1 : 0;
            }
        }

        check(stands >= all * least, $"white man: at {fast} m/s a foot stands still {100f * stands / all:0} % of the time (at least {least * 100:0})");
        notes.Add($"white man: at {fast} m/s a foot stands {100f * stands / all:0} % of the time");
    }

    static void Skin(Action<bool, string> check, List<string> notes)
    {
        var made = Flesh.Make(0.6f);
        float low = 9, high = -9;
        var whole = true;

        foreach (var at in made.At)
        {
            whole &= Whole(at);
            low = Math.Min(low, at.Y);
            high = Math.Max(high, at.Y);
        }

        check(whole && made.At.Count > 3000, $"white man: his skin is whole ({made.At.Count} corners)");
        check(Math.Abs(low) < 0.03f && high > 1.70f && high < 1.88f, $"white man: he stands on the ground and is {high:0.00} m tall (lowest {low:0.000})");
    }
}
