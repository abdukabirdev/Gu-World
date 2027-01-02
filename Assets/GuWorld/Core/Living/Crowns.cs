using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>
    /// The rest of a tree: its limbs, its crown, its roots, and blows from above, from below, from every side at once
    /// (Claude/together/design/trees.md). What a force strikes is told by where it strikes: the nearest of the trunk, the limbs and
    /// the ball of the roots.
    /// </summary>
    public static partial class Timber
    {
        /// <summary>How a kind of tree takes things: how many seconds a fire must burn at its foot until it takes, how fast it climbs (metres a second) and how long the crown burns (seconds), how readily its limbs snap when it falls, how deep its roots hold.</summary>
        public struct Habit
        {
            public float Takes, Climbs, Crown, Snaps, Roots;
        }

        static readonly (string name, Habit habit)[] habits =
        {
            ("dead", new Habit { Takes = 1, Climbs = 0.60f, Crown = 4, Snaps = 2.2f, Roots = 0.5f }), ("snag", new Habit { Takes = 1, Climbs = 0.60f, Crown = 4, Snaps = 2.2f, Roots = 0.5f }), ("fir", new Habit { Takes = 3, Climbs = 0.55f, Crown = 7, Snaps = 1.1f, Roots = 0.7f }),
            ("bamboo", new Habit { Takes = 2, Climbs = 0.45f, Crown = 5, Snaps = 0.5f, Roots = 0.6f }), ("pine", new Habit { Takes = 3, Climbs = 0.35f, Crown = 9, Snaps = 1, Roots = 1.4f }),
            ("plum", new Habit { Takes = 8, Climbs = 0.16f, Crown = 12, Snaps = 0.8f, Roots = 0.9f }), ("maple", new Habit { Takes = 8, Climbs = 0.12f, Crown = 14, Snaps = 0.7f, Roots = 0.9f }),
            ("willow", new Habit { Takes = 8, Climbs = 0.07f, Crown = 18, Snaps = 0.4f, Roots = 0.8f }), ("giant", new Habit { Takes = 25, Climbs = 0.05f, Crown = 18, Snaps = 0.8f, Roots = 1 }),
            ("great", new Habit { Takes = 25, Climbs = 0.05f, Crown = 18, Snaps = 0.8f, Roots = 1 }), ("ancient", new Habit { Takes = 25, Climbs = 0.05f, Crown = 18, Snaps = 0.8f, Roots = 1 }),
            ("", new Habit { Takes = 8, Climbs = 0.10f, Crown = 16, Snaps = 0.75f, Roots = 1 }),
        };

        public static Habit HabitOf(string kind)
        {
            kind = (kind ?? "").ToLowerInvariant();

            foreach (var (name, habit) in habits)
            {
                if (kind.Contains(name))
                {
                    return habit;
                }
            }

            return habits[habits.Length - 1].habit;
        }

        /// <summary>How many seconds a fire must burn at its foot until it takes: leafy trees the longer the thicker their bark, those full of resin and hollow ones at once.</summary>
        public static float Takes(string kind, Matter wood, float radius) => HabitOf(kind).Takes * (wood == Matter.Hardwood ? 0.6f + radius / 0.35f : 1);

        /// <summary>The ball its roots hold: how wide and how deep.</summary>
        public static (float wide, float deep) Ball(string kind, float radius) => (0.5f + 3.2f * radius, (0.35f + 0.8f * radius) * HabitOf(kind).Roots);

        /// <summary>What it costs to tear a tree out with its roots.</summary>
        /// <param name="earth">How much harder the ground is than dry soil (frozen 3, soaked 0.6).</param>
        public static float RootPrice(string kind, float radius, float earth = 1)
        {
            var (wide, deep) = Ball(kind, radius);

            return (float)Math.PI / 2 * wide * wide * deep * 1.6f * 1.6f * earth;
        }

        /// <summary>How far down from its top a tree splits along the grain: eight times easier than across, and the easier the thinner it is up there.</summary>
        public static float SplitBy(float works, Matter wood, float radius, float height)
        {
            var c = works / Math.Max(1e-4f, 0.12f * Matters.Of(wood).Hard * radius);
            var a = 0.425f / Math.Max(0.5f, height);

            return Math.Min(height, (-0.15f + (float)Math.Sqrt(0.0225f + 4 * a * c)) / (2 * a));
        }

        /// <summary>A tree split farther down than this share of its height falls apart; less, and it stands with its top riven.</summary>
        public const float FallsApart = 0.6f;

        /// <summary>A limb that is still on the tree.</summary>
        public static bool Has(TreeWounds tree, in TreeNear near, int limb)
        {
            return !(tree.Down && (tree.Uprooted || near.Shape.Limbs[near.Shape.Bough(limb)].Start.Y * near.Size >= tree.Stump)) && !Lost(tree, near.Shape, limb);
        }

        static void Tear(TreeWounds tree, int limb, float from, bool clean) => tree.LimbsGone.Add(new BoughGone { Number = limb, From = Math.Max(0.02f, Math.Min(0.95f, from)), Clean = clean });

        /// <summary>Where a limb torn off breaks: a hand or two from the trunk.</summary>
        static float Fork(in TreeNear near, int limb) => (0.10f + (limb * 53 % 7) * 0.03f) / Math.Max(0.3f, near.Shape.Limbs[limb].Long * near.Size);

        static float Price(Matter wood, float radius) => (float)Math.PI * radius * radius * Matters.Of(wood).Hard;

        /// <summary>A force upon a limb. What does not take it off weakens it: the next blow has so much less to do. Returns what is left of the force.</summary>
        static float Bruise(TreeWounds tree, int limb, float price, float power, out bool off)
        {
            tree.Bruised.TryGetValue(limb, out var had);
            var needs = price * (1 - had);
            off = power >= needs;

            if (off)
            {
                tree.Bruised.Remove(limb);

                return power - needs;
            }

            tree.Bruised[limb] = had + Math.Max(0, power) / Math.Max(1e-4f, price);

            return 0;
        }

        /// <summary>A force upon a whole tree. Remembers what comes of it in the tree's wounds.</summary>
        /// <param name="high">How high over the ground the force is.</param>
        /// <param name="earth">How hard the ground is under it (<see cref="RootPrice"/>).</param>
        public static TreeAnswer Hit(TreeWounds tree, in TreeNear near, Impact force, float high, float earth = 1)
        {
            var side = force.From;
            var struck = force.At;
            var comes = true;

            if (force.Flies > 0)
            {
                var on = near.Meets(force);
                comes = force.Passes(on);
                struck = force.Edged(on);
            }

            var gap = near.Gap(struck, out var height, out var thick);

            if (force.Kind == ImpactKind.Fire || force.Kind == ImpactKind.Water || force.Kind == ImpactKind.Cold || force.Kind == ImpactKind.Wind || force.Kind == ImpactKind.Lightning)
            {
                // These take hold of a tree by whatever they touch, a bough's tip too.
                var limb = Nearest(tree, near, force.At, out var off, out var along);

                if (limb >= 0 && off < gap)
                {
                    gap = off;
                    height = Math.Max(0.12f, near.World(near.Shape.Limbs[limb].At(along, out _, out _)).Y - near.Foot.Y);
                }
            }

            if (force.Kind == ImpactKind.Lightning && side != Side.Below)
            {
                // It runs down whatever stands there: how far it passes from the trunk's line counts, not whether there is wood at the very top (there are only leaves).
                var axis = near.Scale > 0 ? near.Up : new V3(0, 1, 0);
                var off = force.At - near.Foot;
                var up = V3.Dot(off, axis);
                gap = up > near.Height * 0.3f && up < near.Height * 1.1f ? Math.Min(gap, Math.Max(0, (off - axis * up).Length - near.Radius)) : gap;
            }

            var share = force.Kind == ImpactKind.Cut ? (comes && gap <= (force.Flies > 0 ? 0.06f : Math.Max(0.4f, force.Radius)) ? 1 : 0) : gap < 0.25f ? 1 : force.Fades(gap);
            var answer = new TreeAnswer { Left = force.Power, First = tree.LimbsGone.Count };
            var limbs = near.Shape != null ? near.Shape.Limbs.Count : 0;
            var works = Matters.Works(tree.Wood, force.Kind, tree.State);
            var level = new V3(force.Dir.X, 0, force.Dir.Z);
            var way = level.Length > 0.08f ? level.Normalized : default;
            tree.CrownBase = near.Shape != null ? near.Shape.CrownBase * near.Size : tree.Height * 0.35f;
            tree.Kind = near.Kind;

            switch (force.Kind)
            {
                case ImpactKind.Lightning when !tree.Down && tree.Radius > 0.06f && share > 0.02f:
                    if (side == Side.Below)
                    {
                        // Into the root: riven from below, and if that goes far enough it comes down.
                        var far = SplitBy(works * force.Power * share, tree.Wood, tree.Radius, tree.Height);
                        Uproot(tree, near, far > tree.Height * 0.4f ? RootPrice(near.Kind, near.Radius, earth) : force.Power, earth, way, false, ref answer);
                        answer.Split = 0;
                    }
                    else
                    {
                        Rive(tree, near, works * force.Power * share, Across(tree.Key), ref answer);
                        tree.Seared = tree.Split > 0;
                    }

                    answer.Shaken = Math.Max(answer.Shaken, 0.5f);
                    answer.Lights = Matters.Lights(tree.Wood, force.Power * share * 1.5f + 2, tree.State);

                    if (tree.Alight <= 0)
                    {
                        // It burns in the crack first.
                        var open = tree.Split > 0 && side != Side.Below ? tree.Height - tree.SplitFrom : 0;
                        tree.FireFrom = open > 0 ? tree.SplitFrom + open * 0.3f : side == Side.Below ? 0.3f : height;
                        // The crack takes, not the whole crown at once: from there the fire goes up and down by itself.
                        tree.FireWide = 0.4f;
                    }

                    answer.Thrown = 5;
                    answer.Left = 0;

                    return answer;

                case ImpactKind.Cut when side == Side.Above && !tree.Down:
                    if (share > 0)
                    {
                        Rive(tree, near, works * force.Power, force.Plane, ref answer);
                        answer.Shaken = Math.Max(answer.Shaken, 0.3f);
                        answer.Left = answer.Falls ? force.Power * 0.2f : 0;
                    }

                    return answer;

                case ImpactKind.Cut when side == Side.Below && !tree.Down:
                    if (share > 0)
                    {
                        Uproot(tree, near, force.Power, earth * 0.35f, way, false, ref answer);
                    }

                    return answer;

                case ImpactKind.Cut:
                    Blade(tree, near, force, works, gap, height, thick, share, ref answer);

                    return answer;

                case ImpactKind.Blow when side == Side.Level:
                {
                    var limb = Nearest(tree, near, force.At, out var off, out var along);

                    // A limb in the way takes it before the trunk does.
                    if (limb >= 0 && off < gap && off < 0.6f)
                    {
                        var own = near.Shape.Limbs[limb];
                        own.At(along, out var wide, out _);
                        var price = Price(tree.Wood, Math.Max(own.Radius * 0.7f, wide) * near.Size) / works;
                        answer.Shaken = Math.Min(1, 0.15f + force.Power / (price + 4 + 60 * tree.Radius));
                        answer.Thrown = 2.5f;

                        answer.Left = Bruise(tree, limb, price, force.Power, out var broke);
                        answer.Bough = true;

                        if (broke)
                        {
                            Tear(tree, limb, along < 0.6f ? Fork(near, limb) : along - 0.06f, false);
                        }
                        else
                        {
                            answer.Notched = tree.Bruised[limb];
                            answer.Thick = own.Radius * near.Size;
                        }

                        return answer;
                    }

                    break;
                }

                case ImpactKind.Blow when side == Side.Above && !tree.Down && share > 0:
                {
                    // Its thin top breaks, and the upper third of its limbs are beaten down.
                    var from = tree.Height * Math.Min(0.97f, (1 - Math.Min(1, 0.06f / tree.Radius)) / 0.85f);
                    Beat(tree, near, works * force.Power, tree.Height * 0.66f, ref answer);

                    if (from < tree.Height * 0.95f && from > tree.Height * 0.3f)
                    {
                        Strike(tree, force, from, 0.06f, near.Lean, ref answer);
                    }

                    answer.Shaken = 1;
                    answer.Thrown = 2;
                    answer.Left = 0;

                    return answer;
                }

                case ImpactKind.Blow when side == Side.Below && !tree.Down && share > 0:
                    Uproot(tree, near, force.Power * share, earth, way, true, ref answer);

                    return answer;

                case ImpactKind.Blow when side == Side.Round && !tree.Down && share > 0:
                    // From every side: it gives where it is thinnest for so much strength.
                    Strike(tree, force.With(force.Power * share), tree.Height * 0.45f, near.ThickAt(tree.Height * 0.45f), near.Lean, ref answer);
                    tree.Leaves *= 0.7f;

                    return answer;

                case ImpactKind.Blast when side == Side.Above && !force.Round && share > 0 && high > 1.5f:
                case ImpactKind.Blast when side == Side.Round && share > 0:
                {
                    // From the top down one limb after another: a bare pole is left.
                    Beat(tree, near, works * force.Power * (force.Round ? 4 : 1.8f), 0, ref answer);
                    tree.Leaves *= force.Round ? 0.05f : 0.5f;
                    answer.Shaken = 1;
                    answer.Thrown = 6;
                    answer.Left = 0;

                    return answer;
                }

                case ImpactKind.Blast:
                {
                    var (wide, _) = Ball(near.Kind, near.Radius);
                    var flat = new V3(force.At.X - near.Foot.X, 0, force.At.Z - near.Foot.Z).Length;
                    var rooted = force.Fades(Math.Max(0, flat - wide * 0.6f));

                    // Under its foot: out it comes with its roots, if there is strength enough.
                    if (!tree.Down && high < 0.8f && rooted > 0.05f)
                    {
                        Uproot(tree, near, force.Power * rooted, earth, near.Foot - force.At, side == Side.Below || flat < wide * 0.5f, ref answer);

                        if (answer.Falls)
                        {
                            return answer;
                        }
                    }

                    var budget = works * force.Power;
                    var order = new List<(float gap, int limb)>();

                    for (var i = 0; i < limbs; i++)
                    {
                        if (Has(tree, near, i))
                        {
                            var off = near.LimbGap(i, force.At, out _);

                            if (off < force.Radius * 0.9f)
                            {
                                order.Add((off, i));
                            }
                        }
                    }

                    order.Sort((a, b) => a.gap.CompareTo(b.gap));

                    foreach (var (off, i) in order)
                    {
                        var price = Price(tree.Wood, near.Shape.Limbs[i].Radius * near.Size) / Math.Max(0.1f, force.Fades(off));

                        budget = Bruise(tree, i, price, budget, out var broke);

                        if (broke)
                        {
                            Tear(tree, i, Fork(near, i), false);
                        }
                    }

                    answer.Thrown = 7;
                    tree.Leaves *= 1 - 0.35f * share;
                    break;
                }

                case ImpactKind.Wind:
                {
                    // It takes the thin limbs of the lee side; a whirl strips it bare.
                    var thin = 0.004f * force.Power;

                    for (var i = 0; i < limbs && share > 0.05f; i++)
                    {
                        var own = near.Shape.Limbs[i];

                        if (own.Radius * near.Size < thin && (i * 31 + tree.LimbsGone.Count * 17 + (int)(tree.Key & 63)) % 5 == 0 && Has(tree, near, i) && (force.Round || V3.Dot(near.Turned(own.Tip - own.Start), force.Dir) > 0))
                        {
                            Tear(tree, i, Fork(near, i), false);
                        }
                    }

                    answer.Thrown = 4;
                    tree.Leaves *= force.Round ? 0.5f : 1;
                    break;
                }

                case ImpactKind.Fire when share > 0.02f && tree.Alight <= 0:
                    // It burns from where the flame touched it: at the foot, in the crown, or all round at once.
                    tree.FireFrom = side == Side.Round ? tree.Height * 0.3f : height > tree.Height * 0.8f ? tree.Height * 0.85f : height;
                    tree.FireWide = side == Side.Round ? tree.Height * 0.3f : 0.3f;
                    break;
            }

            if (share <= 0.02f)
            {
                answer.Left = force.Power;

                return answer;
            }

            var by = force.With(force.Power * share);

            if (force.Kind == ImpactKind.Blast)
            {
                // A blast goes out from its middle.
                by.Dir = (new V3(near.Foot.X - force.At.X, 0, near.Foot.Z - force.At.Z) + new V3(0, 0.1f, 0)).Normalized;
            }

            Strike(tree, by, height, thick, near.Lean, ref answer);

            return answer;
        }

        static void Strike(TreeWounds tree, Impact by, float height, float thick, V3 lean, ref TreeAnswer answer)
        {
            var on = Strike(tree, by, height, thick, lean);
            on.First = answer.First;
            on.Thrown = answer.Thrown;
            on.Split = answer.Split;
            on.Shaken = Math.Max(on.Shaken, answer.Shaken);
            on.Height = height;
            on.Thick = thick;
            answer = on;
        }

        /// <summary>A level way of the tree's own, always the same: along it the lightning opens it.</summary>
        static V3 Across(long key)
        {
            var a = (key % 360) * Math.PI / 180;

            return new V3((float)Math.Cos(a), 0, (float)Math.Sin(a));
        }

        static int Nearest(TreeWounds tree, in TreeNear near, V3 at, out float gap, out float along)
        {
            gap = float.MaxValue;
            along = 0;
            var best = -1;

            for (var i = 0; near.Shape != null && i < near.Shape.Limbs.Count; i++)
            {
                if (!Has(tree, near, i))
                {
                    continue;
                }

                var off = near.LimbGap(i, at, out var share);

                if (off < gap)
                {
                    (gap, along, best) = (off, share, i);
                }
            }

            return best;
        }

        /// <summary>A blade in flight is a disc: it cuts every limb it goes through and the trunk, the nearer first, and spends itself on each.</summary>
        static void Blade(TreeWounds tree, in TreeNear near, Impact force, float works, float gap, float height, float thick, float share, ref TreeAnswer answer)
        {
            var wide = Math.Max(0.35f, force.Radius);
            var order = new List<(float far, int limb, float along, float thick)>();

            if (share > 0)
            {
                order.Add((V3.Dot(near.Foot + new V3(0, height, 0) - force.At, force.Dir), -1, 0, thick));
            }

            for (var i = 0; near.Shape != null && i < near.Shape.Limbs.Count; i++)
            {
                var limb = near.Shape.Limbs[i];
                var through = limb.Through(near.Own(force.At), near.Back(force.Plane));

                if (through == null || !Has(tree, near, i))
                {
                    continue;
                }

                var at = near.World(limb.At(through.Value, out var there, out _));

                var off = at - force.At;
                var far = V3.Dot(off, force.Dir);

                if (force.Flies > 0 ? far >= 0 && far < force.Flies && (off - force.Dir * far).Length <= wide : off.Length <= wide)
                {
                    order.Add((far, i, through.Value, there * near.Size));
                }
            }

            order.Sort((a, b) => a.far.CompareTo(b.far));
            var left = force.Power;

            foreach (var (_, limb, along, there) in order)
            {
                if (limb < 0)
                {
                    if (tree.Down && height > tree.Stump)
                    {
                        continue;
                    }

                    // Not through the swell over its roots: what came off there was a pancake twice as broad as the trunk. One that leans has a long foot.
                    var high = tree.Down ? height : Math.Max(height, Math.Min(1.4f, near.Radius * (3 + Math.Min(3, near.Lean.Length * 6))));
                    Strike(tree, Aslant(force.With(left)), high, high > height ? near.ThickAt(high) : there, near.Lean, ref answer);
                    left = answer.Left;
                }
                else if (Has(tree, near, limb))
                {
                    var price = Price(tree.Wood, there) / Math.Max(0.05f, works);

                    left = Bruise(tree, limb, price, left, out var off);
                    answer.Shaken = Math.Max(answer.Shaken, off ? 0.12f : 0.2f);

                    if (off)
                    {
                        Tear(tree, limb, along, true);
                    }
                    else
                    {
                        answer.Bough = true;
                        answer.Notched = Math.Max(answer.Notched, tree.Bruised[limb]);
                        answer.Thick = there;
                    }
                }

                if (left < 0.05f)
                {
                    break;
                }
            }

            answer.Left = left;
        }

        /// <summary>A blade on its edge does not run down a trunk along the grain: it slides off and goes through aslant.</summary>
        static Impact Aslant(Impact force)
        {
            var out_ = force.Plane;

            if (out_.Y >= 0.5f || new V3(out_.X, 0, out_.Z).Length < 0.05f)
            {
                return force;
            }

            var edge = V3.Cross(new V3(out_.X, 0, out_.Z).Normalized * 0.835f + new V3(0, 0.55f, 0), force.Dir);
            force.Edge = edge.Length > 0.05f ? edge.Normalized : force.Edge;

            return force;
        }

        /// <summary>Limbs go from the top down while there is strength for the next.</summary>
        static void Beat(TreeWounds tree, in TreeNear near, float budget, float down, ref TreeAnswer answer)
        {
            var order = new List<(float y, int limb)>();

            for (var i = 0; near.Shape != null && i < near.Shape.Limbs.Count; i++)
            {
                var y = near.Shape.Limbs[i].Start.Y * near.Size;

                if (y >= down && Has(tree, near, i))
                {
                    order.Add((-y, i));
                }
            }

            order.Sort((a, b) => a.y.CompareTo(b.y));

            foreach (var (_, i) in order)
            {
                var price = Price(tree.Wood, near.Shape.Limbs[i].Radius * near.Size);

                if (price > budget)
                {
                    break;
                }

                budget -= price;
                Tear(tree, i, Fork(near, i), false);
            }
        }

        /// <summary>Opens a tree along its grain from the top down: it falls apart in two halves, or stands with a riven top.</summary>
        static void Rive(TreeWounds tree, in TreeNear near, float works, V3 across, ref TreeAnswer answer)
        {
            var length = SplitBy(works, tree.Wood, tree.Radius, tree.Height);

            if (length < 0.35f)
            {
                return;
            }

            // A second one goes on where the first ended.
            length = Math.Min(tree.Height, tree.Split > 0 ? tree.Split + length * 0.6f : length);
            across = new V3(across.X, 0, across.Z);
            tree.SplitWay = tree.Split > 0 ? tree.SplitWay : across.Length > 0.05f ? across.Normalized : Across(tree.Key);
            tree.Split = length;
            answer.Split = length;
            // The trunk may end below the crown's top: the split has its share of it.
            tree.SplitFrom = Math.Max(0.12f, (near.Shape != null ? near.Shape.Trunk.Tip.Y * near.Size : tree.Height) * (1 - length / tree.Height));
            var n = 0;

            // The limbs nearest to where it went in fly off.
            for (var i = 0; near.Shape != null && i < near.Shape.Limbs.Count && n < 5; i++)
            {
                if (near.Shape.Limbs[i].Start.Y * near.Size > tree.Height - length && (i * 29 + (int)(tree.Key & 31)) % 4 == 0 && Has(tree, near, i))
                {
                    Tear(tree, i, Fork(near, i), false);
                    n++;
                }
            }

            if (length < tree.Height * FallsApart)
            {
                return;
            }

            answer.Falls = true;
            answer.Fell = tree.SplitWay;
            answer.Height = tree.SplitFrom;
            answer.Thick = near.ThickAt(answer.Height);
            tree.Top = 0;
            tree.Down = true;
            tree.Halves = true;
            tree.Torn = true;
            tree.Stump = answer.Height;
            tree.Plane = new V3(0, 1, 0);
            tree.Fell = tree.SplitWay;
            tree.Notches.Clear();
        }

        /// <summary>At its roots: they give, and it goes over with a ball of earth, or it only settles and leans.</summary>
        static void Uproot(TreeWounds tree, in TreeNear near, float power, float earth, V3 to, bool hops, ref TreeAnswer answer)
        {
            var price = RootPrice(near.Kind, near.Radius, earth);
            tree.RootsHurt += power / Math.Max(0.01f, price);
            to = new V3(to.X + near.Lean.X * 0.3f, 0, to.Z + near.Lean.Z * 0.3f);
            to = to.Length > 0.05f ? to.Normalized : Across(tree.Key);
            answer.Shaken = 1;
            answer.Left = 0;

            if (tree.RootsHurt < 1)
            {
                // It has settled and leans.
                tree.Tilt = Math.Min(0.16f, tree.RootsHurt * 0.16f);
                tree.Fell = to;
                answer.Tilts = tree.Tilt;

                return;
            }

            TornOut(tree, to, hops ? Math.Min(4, 2 * (power / price - 1)) : 0, ref answer);
        }

        static void TornOut(TreeWounds tree, V3 to, float hop, ref TreeAnswer answer)
        {
            tree.Top = 0;
            tree.Down = true;
            tree.Uprooted = true;
            tree.Torn = true;
            tree.Stump = 0;
            tree.Tilt = 0;
            tree.Hop = Math.Max(0, hop);
            tree.Plane = new V3(0, 1, 0);
            tree.Fell = to;
            tree.Notches.Clear();
            answer.Falls = true;
            answer.Fell = to;
            answer.Height = 0;
            answer.Thick = tree.Radius;
        }

        /// <summary>The ground was dug under a tree: a third of its roots' ball bare, and it goes down into the pit; less, and it leans that way.</summary>
        /// <param name="bare">The share of the ball's depth that is gone, on the mean.</param>
        public static TreeAnswer Undermine(TreeWounds tree, string kind, float bare, V3 to)
        {
            var answer = new TreeAnswer { First = tree.LimbsGone.Count };
            tree.Kind = kind;

            if (tree.Down || bare < 0.14f || to.Length < 0.02f)
            {
                return answer;
            }

            to = new V3(to.X, 0, to.Z).Normalized;

            if (bare > 0.34f)
            {
                TornOut(tree, to, 0, ref answer);

                return answer;
            }

            var tilt = Math.Min(0.18f, bare * 0.5f);

            if (tilt > tree.Tilt + 0.02f)
            {
                tree.Tilt = tilt;
                tree.Fell = to;
                answer.Tilts = tilt;
            }

            return answer;
        }

        /// <summary>The most limbs a tree breaks by falling on them.</summary>
        const int MostBroken = 18;

        /// <summary>
        /// The limbs a falling tree breaks under itself: the lower ones at the touch, by how fast they come down and how thick
        /// they are. They are added to its wounds; their numbers in that list are returned by `first`.
        /// </summary>
        /// <param name="spin">How fast it turns when it strikes, radians a second.</param>
        public static int Crush(TreeWounds tree, in TreeNear near, float spin)
        {
            var first = tree.LimbsGone.Count;

            if (near.Shape == null)
            {
                return first;
            }

            var snaps = HabitOf(near.Kind).Snaps * (tree.State.Frozen > 0.5f ? 1.4f : 1) * (tree.State.Burnt > 0.5f ? 1.6f : 1);
            var breaks = new List<(float thick, int limb)>();

            for (var i = 0; i < near.Shape.Limbs.Count; i++)
            {
                var limb = near.Shape.Limbs[i];
                var high = limb.Start.Y * near.Size;

                var grows = near.Shape.Limbs[near.Shape.Bough(i)].Start.Y * near.Size;

                // What was over the place where it had been broken off before is not there to break.
                if (grows < tree.Stump || tree.Top > 0 && grows >= tree.Top || Lost(tree, near.Shape, i))
                {
                    continue;
                }

                // Under the trunk, beside it, or on top of it when it lies.
                var out_ = near.Turned(limb.Tip - limb.Start);
                out_ = new V3(out_.X, 0, out_.Z);
                var turned = out_.Length > 0.05f ? V3.Dot(out_.Normalized, tree.Fell) * (tree.Halves && V3.Dot(out_, tree.Fell) < 0 ? -1 : 1) : 0;
                var side = turned > 0.34f ? 1 : turned > -0.34f ? 0.35f : 0.06f;
                var fast = spin * (high - tree.Stump);
                var chance = side * snaps * fast * fast / 49 * (float)Math.Pow(0.10f / Math.Max(0.05f, limb.Radius * near.Size), 0.7);

                if (chance > ((uint)(tree.Key * 2654435761L + i * 40503L) >> 7 & 1023) / 1024f)
                {
                    breaks.Add((limb.Radius, i));
                }
            }

            // A fir has two hundred boughs: the thin ones are pressed flat and stay on it.
            breaks.Sort((a, b) => b.thick.CompareTo(a.thick));

            for (var k = 0; k < breaks.Count && k < MostBroken; k++)
            {
                if (!Lost(tree, near.Shape, breaks[k].limb))
                {
                    Tear(tree, breaks[k].limb, Fork(near, breaks[k].limb), false);
                }
            }

            return first;
        }

        /// <summary>It is off the tree: by itself, or with the limb it grew on.</summary>
        public static bool Lost(TreeWounds tree, TreeShape shape, int limb)
        {
            foreach (var gone in tree.LimbsGone)
            {
                if (gone.Number == limb || shape.Hangs(limb, gone.Number, gone.From))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How fast a tree turns when it strikes the ground at the angle it will rest at.</summary>
        public static float SpinAt(float length, float crown, float rest, float push = 0.12f)
        {
            var fall = new TreeFall(length, crown, rest, push);

            for (var i = 0; i < 3000 && fall.Struck <= 0; i++)
            {
                fall.Step(1 / 60f);
            }

            return fall.Struck / Math.Max(0.5f, length);
        }

        /// <summary>A tree that came down has swept past this one: it takes limbs on its way, and breaks a thin one.</summary>
        public static TreeAnswer Brushed(TreeWounds tree, in TreeNear near, Impact by, float high)
        {
            var answer = new TreeAnswer { First = tree.LimbsGone.Count, Thrown = 1.5f, Shaken = 0.7f };
            tree.Kind = near.Kind;

            for (var i = 0; near.Shape != null && i < near.Shape.Limbs.Count && tree.LimbsGone.Count < answer.First + 6; i++)
            {
                var limb = near.Shape.Limbs[i];
                var chance = 0.5f * HabitOf(near.Kind).Snaps * Math.Min(1, by.Power / 12) * (limb.Start.Y * near.Size < high + 2 ? 1 : 0.2f);

                if (chance > ((uint)(tree.Key * 2246822519L + i * 60493L) >> 9 & 1023) / 1024f && Price(tree.Wood, limb.Radius * near.Size) < by.Power && V3.Dot(near.Turned(limb.Tip - limb.Start), by.Dir) < 0.5f && Has(tree, near, i))
                {
                    Tear(tree, i, Fork(near, i), false);
                }
            }

            if (near.Radius < 0.10f && !tree.Down)
            {
                Strike(tree, by, Math.Min(high, 1.1f), near.ThickAt(1), near.Lean, ref answer);
            }

            return answer;
        }

        // ------------------------------------------------------------------ Its fire

        /// <summary>Sets a tree alight from where the fire took hold of it; it burns as long as the fire needs to go through it.</summary>
        public static void Kindle(TreeWounds tree)
        {
            var habit = HabitOf(tree.Kind);
            var crown = Math.Max(0, tree.Height - tree.CrownBase);
            tree.FireLow = Math.Max(0, tree.FireFrom - tree.FireWide);
            tree.FireHigh = Math.Min(tree.Height, tree.FireFrom + Math.Max(0.3f, tree.FireWide));
            var climbs = Math.Max(0, tree.CrownBase - tree.FireHigh) / habit.Climbs + crown / (habit.Climbs * 2.5f);
            tree.Burns = Math.Max(Matters.Of(tree.Wood).BurnsFor * 0.6f, climbs + habit.Crown + 12);
            tree.Alight = tree.Burns;
            tree.Before = tree.Leaves;
            tree.FireFrom = 0;
            tree.FireWide = 0;
        }

        /// <summary>A step of its fire up the trunk and through the crown; down it creeps five times slower.</summary>
        static void Climb(TreeWounds tree, float dt, float rain, float wind)
        {
            var habit = HabitOf(tree.Kind);
            var fast = (1 + 0.06f * wind) * (1 - 0.85f * rain) * (1 - 0.8f * tree.State.Wet) * (tree.State.Frozen > 0.4f ? 0 : 1) * dt;
            // Up a fir's trunk, all resin and dry twigs, it is in some five seconds at the boughs. In a crown it goes two and a half times as fast as up the bark, but where there is leaf to burn no faster than the eye can follow.
            var up = tree.FireHigh > tree.CrownBase ? habit.Climbs * (tree.Wood == Matter.DeadWood ? 2.5f : Math.Max(1, Math.Min(2.5f, 0.6f / habit.Climbs))) : habit.Climbs < 0.5f ? habit.Climbs : Math.Max(habit.Climbs, tree.CrownBase / 5);
            tree.FireHigh = Math.Min(tree.Height, tree.FireHigh + fast * up);
            tree.FireLow = Math.Max(0, tree.FireLow - fast * habit.Climbs * 0.2f);
        }
    }
}
