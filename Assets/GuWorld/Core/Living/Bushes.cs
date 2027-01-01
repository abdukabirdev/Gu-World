using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>A bush near a force, as the engine side knows it.</summary>
    public struct BushNear
    {
        public long Key;
        /// <summary>Its model's name.</summary>
        public string Kind;
        public V3 Foot;
        public float Height, Width;
    }

    /// <summary>What is left of a bush.</summary>
    public enum BushForm { Whole, Broken, Stump, Burnt, Uprooted, Gone }

    /// <summary>What the world remembers of a bush something was done to.</summary>
    public sealed class BushWounds
    {
        /// <summary>Where it stands (<see cref="LivingWorld.KeyOf"/>).</summary>
        public long Key;
        public string Kind;
        public float Height, Width;
        public BushForm Form;
        public Matters.State State;
        /// <summary>The leaves left, 0–1.</summary>
        public float Leaves = 1;
        /// <summary>The strength it has taken: a second blow finishes what the first began.</summary>
        public float Hurt;
        /// <summary>The way, level, of the blow that broke it: to that side it was thrown, lies or leans.</summary>
        public V3 Way;
        /// <summary>Cut clean: how high over its foot (0: it was not), and by what plane; an upright plane has split it in two.</summary>
        public float Cut;
        public V3 Plane = new V3(0, 1, 0);
        /// <summary>How far it leans over the pit under its roots, radians; how much lower it sits than it grew.</summary>
        public float Leans, Sunk;
        /// <summary>Pressed into a rosette by a blow from above.</summary>
        public bool Flat;
        /// <summary>Torn out of the ground: where it came to lie.</summary>
        public V3 Lies;
        /// <summary>Seconds it will still burn; 0 when it does not.</summary>
        public float Alight;
        /// <summary>Heat gathered from the fires round it, and when.</summary>
        public float Heat;
        public double HeatAt;
        public int Day;

        /// <summary>It was split in two by a chop from above.</summary>
        public bool Split => Cut > 0 && Math.Abs(Plane.Y) < 0.5f;
        /// <summary>It stands where it grew and has something to burn.</summary>
        public bool Stands => Form == BushForm.Whole || Form == BushForm.Broken || Form == BushForm.Stump;
    }

    /// <summary>What a force did to a bush.</summary>
    public struct BushAnswer
    {
        public BushForm Was, Now;
        /// <summary>Its branches and leaves that flew off.</summary>
        public int Sprigs, Leaves;
        /// <summary>How far it bows under the force, radians: it straightens by itself.</summary>
        public float Bows;
        /// <summary>A blade went through it: what was above the cut comes off whole.</summary>
        public bool Cut;
        public bool Lights;
        /// <summary>Torn out: how fast it leaves, metres a second.</summary>
        public float Thrown;
        /// <summary>The strength left behind it.</summary>
        public float Left;
        public bool Changed => Was != Now || Cut;
        public bool Any => Changed || Sprigs > 0 || Leaves > 0 || Bows > 0.02f || Lights;
    }

    /// <summary>
    /// The rules of bushes: what it costs, by the bush's width, to break it, to leave only stubs of it, to tear it out by the
    /// roots; what each force does from the side, from above, from below; what a pit under it does
    /// (Claude/together/design/trees.md, 7). Reeds and ferns are here too: they are mown and do not have states.
    /// </summary>
    public static class Shrubs
    {
        /// <summary>The price of each state, times the width of the bush.</summary>
        public const float Breaks = 1.2f, Stumps = 3, Tears = 5;
        /// <summary>A pit of this mean depth under the roots makes it lean; of this one tears it out.</summary>
        public const float Undermined = 0.22f, Uprooted = 0.45f;
        /// <summary>Days it takes to be whole again: broken, a stump, burnt; torn out it dries, and is gone by then, and another stands there later.</summary>
        public static int Days(BushForm form) => form == BushForm.Broken ? 10 : form == BushForm.Stump ? 20 : form == BushForm.Burnt ? 30 : form == BushForm.Whole ? 3 : 40;
        public const int Dries = 15;

        static readonly Dictionary<string, (int stems, float burns)> kinds = new Dictionary<string, (int, float)>
        {
            ["Shrub_Low"] = (8, 9), ["Bare_Thicket"] = (10, 7), ["Azalea"] = (9, 14), ["Shrub_Round"] = (9, 14), ["Red_Berry"] = (7, 14),
            ["Dwarf_Bamboo"] = (12, 8), ["Wild_Rose"] = (9, 13), ["Shrub_Tall"] = (7, 18),
        };

        /// <summary>It has stems of wood and the states of a bush; reeds, ferns and the like are only mown.</summary>
        public static bool Woody(string kind) => kind != null && kinds.ContainsKey(kind);

        public static int Stems(string kind) => kind != null && kinds.TryGetValue(kind, out var k) ? k.stems : 4;

        public static float BurnsFor(string kind) => kind != null && kinds.TryGetValue(kind, out var k) ? k.burns : 5;

        /// <summary>How far a point is from a bush: it is a dome over its foot.</summary>
        public static float Gap(in BushNear bush, V3 at)
        {
            var half = Math.Max(0.15f, bush.Height * 0.5f);
            var wide = Math.Max(0.15f, bush.Width * 0.42f);
            var to = at - bush.Foot - new V3(0, half, 0);
            var round = new V3(to.X / wide, to.Y / half, to.Z / wide).Length;

            return round <= 1 ? 0 : to.Length * (1 - 1 / round);
        }

        /// <summary>How high over the bush's foot a blade's plane goes through its middle; null: it goes beside it.</summary>
        static float? Through(in Impact blade, in BushNear bush)
        {
            var n = blade.Plane;
            var to = blade.At - bush.Foot;

            if (Math.Abs(n.Y) < 0.5f)
            {
                // Upright: it splits the bush if it goes near its middle.
                return Math.Abs(V3.Dot(to, n)) < bush.Width * 0.3f ? bush.Height * 0.5f : (float?)null;
            }

            return to.Y + (n.X * to.X + n.Z * to.Z) / n.Y;
        }

        /// <summary>A force upon a bush.</summary>
        /// <param name="share">How much of it gets there.</param>
        public static BushAnswer Strike(BushWounds bush, Impact force, float share, in BushNear near)
        {
            var answer = new BushAnswer { Was = bush.Form, Now = bush.Form, Left = force.Power };

            if (bush.Form == BushForm.Gone || share <= 0.02f)
            {
                return answer;
            }

            var woody = Woody(bush.Kind);
            var works = Matters.Works(Matter.Bush, force.Kind, bush.State) * force.Power * share * (woody ? 1 : 4);
            var wide = Math.Max(0.3f, bush.Width);
            var level = new V3(force.Dir.X, 0, force.Dir.Z);
            var way = level.Length > 0.05f ? level.Normalized : new V3(0, 0, 0);
            var side = force.From;

            switch (force.Kind)
            {
                case ImpactKind.Water:
                    bush.State.Wet = Math.Min(1, bush.State.Wet + 0.5f * share + 0.3f);
                    bush.State.Frozen *= 0.4f;
                    answer.Bows = 1.25f * Math.Min(1, share * 1.3f);
                    answer.Leaves = (int)(8 * share * bush.Leaves);
                    answer.Left *= 0.85f;

                    return Bent(bush, answer, way);

                case ImpactKind.Cold:
                    bush.State.Frozen = Math.Min(1, bush.State.Frozen + share * force.Power / 6);
                    answer.Leaves = (int)(24 * share * bush.Leaves);
                    bush.Leaves *= 1 - 0.3f * share;

                    return answer;

                case ImpactKind.Fire:
                    answer.Lights = bush.Alight <= 0 && bush.Form != BushForm.Burnt && Matters.Lights(Matter.Bush, force.Power * share, bush.State);

                    return answer;

                case ImpactKind.Wind:
                    // It strips the leaves as it bends the bush; a gale breaks it at the second or third gust.
                    answer.Bows = Math.Min(1.2f, force.Power * share * 0.06f);
                    answer.Leaves = (int)(force.Power * share * 1.4f * bush.Leaves);
                    bush.Leaves *= 1 - Math.Min(0.3f, 0.008f * force.Power * share);
                    works *= force.Power * share > 12 ? 0.42f : 0;
                    answer.Left *= 0.9f;
                    Bent(bush, answer, way);
                    break;
            }

            if (force.Kind == ImpactKind.Cut)
            {
                return Cut(bush, force, near, works, way, answer);
            }

            if (works <= 0)
            {
                return answer;
            }

            if (bush.Form == BushForm.Burnt)
            {
                // Charcoal goes to pieces.
                answer.Now = works > 0.6f * wide ? BushForm.Gone : BushForm.Burnt;
                answer.Sprigs = answer.Changed ? Stems(bush.Kind) / 2 : 0;
                bush.Form = answer.Now;

                return answer;
            }

            bush.Hurt += works;

            if (!woody)
            {
                if (bush.Hurt > 0.25f * wide)
                {
                    answer.Now = BushForm.Gone;
                    answer.Leaves = 6 + (int)(10 * wide);
                }
                else
                {
                    answer.Bows = Math.Max(answer.Bows, 0.9f);
                }

                bush.Form = answer.Now;

                return Bent(bush, answer, way);
            }

            var most = bush.Form == BushForm.Uprooted || bush.Form == BushForm.Stump ? BushForm.Gone : BushForm.Uprooted;

            switch (force.Kind)
            {
                case ImpactKind.Blow:
                    // From the side its stems break and stick out the way it went; from below it is thrown out.
                    most = side == Side.Below || side == Side.Round || bush.Form == BushForm.Stump ? most : BushForm.Stump;
                    break;
                case ImpactKind.Blast:
                    most = side == Side.Above ? BushForm.Stump : share < 0.5f ? BushForm.Broken : most;
                    break;
                case ImpactKind.Lightning:
                    most = BushForm.Stump;
                    answer.Lights = bush.Alight <= 0;
                    break;
                case ImpactKind.Wind:
                case ImpactKind.Weight:
                    most = BushForm.Broken;
                    break;
            }

            var to = bush.Hurt >= Tears * wide ? (bush.Form == BushForm.Uprooted || bush.Form == BushForm.Stump ? BushForm.Gone : BushForm.Uprooted) : bush.Hurt >= Stumps * wide ? BushForm.Stump : bush.Hurt >= Breaks * wide ? BushForm.Broken : BushForm.Whole;

            if (bush.Form == BushForm.Uprooted && to != BushForm.Gone || (int)to < (int)bush.Form)
            {
                to = bush.Form;
            }

            to = (int)to > (int)most ? (BushForm)Math.Max((int)most, (int)bush.Form) : to;
            answer.Now = to;

            if (to != bush.Form)
            {
                bush.Form = to;
                bush.Way = way.Length > 0.05f ? way : bush.Way.Length > 0.05f ? bush.Way : new V3(1, 0, 0);
                bush.Flat = side == Side.Above && force.Kind == ImpactKind.Blow && to == BushForm.Stump;
                answer.Sprigs = force.Kind == ImpactKind.Blast ? 8 + (int)(6 * share) : force.Kind == ImpactKind.Lightning ? 6 : force.Kind == ImpactKind.Wind || force.Kind == ImpactKind.Weight ? 2 : 4 + (int)(2 * wide);
                answer.Leaves = (int)((force.Kind == ImpactKind.Blast ? 80 : 30 + 10 * wide) * bush.Leaves);
                bush.Leaves *= force.Kind == ImpactKind.Blast ? 0.35f : 0.75f;

                if (to == BushForm.Uprooted)
                {
                    // What was left of the force carries it: two to five metres for a blow, three to eight for a blast.
                    var over = Math.Min(3, works / (Tears * wide));
                    answer.Thrown = force.Kind == ImpactKind.Blast ? 4.2f + 2.2f * over : 3 + 1.6f * over;
                }

                if (to == BushForm.Gone)
                {
                    answer.Sprigs += Stems(bush.Kind) / 2;
                }
            }
            else
            {
                answer.Bows = Math.Max(answer.Bows, Math.Min(0.9f, 0.5f * works / wide));
                answer.Leaves = Math.Max(answer.Leaves, (int)(10 * Math.Min(1, works / wide) * bush.Leaves));
            }

            answer.Left = Math.Max(0, force.Power - Breaks * wide * 0.5f);

            return Bent(bush, answer, way);
        }

        static BushAnswer Bent(BushWounds bush, BushAnswer answer, V3 way)
        {
            if (answer.Bows > 0.02f && way.Length > 0.05f && bush.Form != BushForm.Uprooted && bush.Form != BushForm.Broken && bush.Form != BushForm.Stump)
            {
                bush.Way = way;
            }

            return answer;
        }

        static BushAnswer Cut(BushWounds bush, Impact blade, in BushNear near, float works, V3 way, BushAnswer answer)
        {
            var high = Through(blade, near);
            var tall = bush.Cut > 0 ? bush.Cut : bush.Form == BushForm.Stump ? bush.Height * 0.5f : bush.Form == BushForm.Uprooted ? bush.Height * 0.4f : bush.Height;

            // Over its tips, or a second chop into what is split already.
            if (high == null || high > tall * 0.95f || high < -0.25f || bush.Split)
            {
                return answer;
            }

            var h = Math.Max(0.05f, high.Value);
            // There is less to cut the higher it goes through.
            var price = 0.55f * bush.Width * (1.15f - 0.75f * Math.Min(1, h / Math.Max(0.2f, bush.Height)));

            if (bush.Hurt + works < price)
            {
                bush.Hurt += works;
                answer.Left = 0;
                answer.Leaves = 4;

                return answer;
            }

            answer.Cut = true;
            answer.Left = Math.Max(0, blade.Power - price);
            answer.Leaves = 20 + (int)(8 * bush.Width);
            bush.Cut = h;
            bush.Plane = blade.Plane;
            bush.Hurt = Math.Max(bush.Hurt, Breaks * bush.Width);

            if (bush.Form == BushForm.Whole || bush.Form == BushForm.Broken)
            {
                bush.Form = Math.Abs(blade.Plane.Y) < 0.5f || h < bush.Height * 0.55f ? BushForm.Stump : BushForm.Broken;
                bush.Hurt = Math.Max(bush.Hurt, (bush.Form == BushForm.Stump ? Stumps : Breaks) * bush.Width);
            }

            bush.Way = way.Length > 0.05f ? way : new V3(1, 0, 0);
            answer.Now = bush.Form;

            return answer;
        }

        /// <summary>The ground has gone from under it: it sinks with it, leans over the pit, or its roots no longer hold it and it slides in. True when that is to be seen.</summary>
        /// <param name="down">How deep the pit is under its roots, on the mean.</param>
        /// <param name="to">Where the pit is deeper (level).</param>
        public static bool Undermine(BushWounds bush, float down, V3 to)
        {
            if (!bush.Stands && bush.Form != BushForm.Burnt)
            {
                return false;
            }

            if (down < Undermined)
            {
                var moved = Math.Abs(bush.Sunk - down) > 0.03f || bush.Leans > 0 && down < Undermined * 0.5f;
                bush.Sunk = moved ? down : bush.Sunk;
                bush.Leans = down < Undermined * 0.5f ? 0 : bush.Leans;

                return moved;
            }

            bush.Sunk = Math.Min(down, 0.3f);

            var lean = 0.52f + 0.53f * Math.Min(1, (down - Undermined) / (Uprooted - Undermined));
            bush.Way = to.Length > 0.05f ? new V3(to.X, 0, to.Z).Normalized : bush.Way.Length > 0.05f ? bush.Way : new V3(1, 0, 0);

            if (down >= Uprooted)
            {
                bush.Form = !Woody(bush.Kind) || bush.Form == BushForm.Burnt || bush.Form == BushForm.Stump ? BushForm.Gone : BushForm.Uprooted;
                bush.Leans = 0;

                return true;
            }

            if (bush.Leans > lean - 0.08f)
            {
                return false;
            }

            bush.Leans = lean;

            return true;
        }

        /// <summary>A step of its own fire: the leaves go first, then it stands black. True when it has burnt out in this step.</summary>
        public static bool Burn(BushWounds bush, float dt, float rain, float lasts = 1)
        {
            var whole = BurnsFor(bush.Kind) * lasts;
            bush.Alight -= dt * (1 + rain * 4) / lasts;
            // Its leaves are black within two seconds; the rods take the rest of the time.
            bush.State.Burnt = Math.Min(1, bush.State.Burnt + dt / whole * (bush.State.Burnt < 0.6f ? 4.5f : 0.5f));
            bush.State.Wet = 0;
            bush.State.Frozen = 0;
            bush.Leaves = Math.Max(0, bush.Leaves - dt / (whole * 0.6f));

            if (bush.Alight > 0)
            {
                return false;
            }

            bush.Alight = 0;
            bush.Form = !Woody(bush.Kind) || bush.Form == BushForm.Uprooted ? BushForm.Gone : BushForm.Burnt;
            bush.Cut = 0;
            bush.Leaves = 0;

            return true;
        }
    }
}
