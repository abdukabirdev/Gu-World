using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>A tree near a force, as the engine side knows it.</summary>
    public struct TreeNear
    {
        public long Key;
        public string Kind;
        public V3 Foot;
        public float Height, Radius;
        public bool Dead;
        /// <summary>Which way it leans.</summary>
        public V3 Lean;
    }

    /// <summary>A stone near a force.</summary>
    public struct StoneNear
    {
        public long Key;
        public V3 At;
        public float Size;
    }

    /// <summary>What the engine tells the rules about the place, and does for them.</summary>
    public interface ILivingPlace
    {
        /// <summary>The land's height without what was dug.</summary>
        float Land(float x, float z);
        void TreesNear(V3 at, float radius, List<TreeNear> into);
        void StonesNear(V3 at, float radius, List<StoneNear> into);
        /// <summary>What grows on a metre of ground: grass, flowers, a bush.</summary>
        Fuel Growth(float x, float z);
        /// <summary>The height of a stream's water within reach of a point, or null.</summary>
        float? Stream(float x, float z, float reach);
    }

    /// <summary>Something that happened, for the engine to show: it draws, throws and sounds what the rules decided.</summary>
    public struct Happening
    {
        public enum What { Dug, Cut, TreeShook, TreeNotched, TreeFell, TreeLit, StoneMoved, StoneCracked, StoneSplit, GrassGone, Splash, Steam, PuddleFroze, Quenched, StreamFroze }

        public What Kind;
        public V3 At, Dir;
        public float Radius, Amount;
        public long Key;
        public int Count;
        public Impact By;
    }

    /// <summary>
    /// The living world's one door: every force comes in by <see cref="Strike"/>, and the ground, the trees,
    /// the stones, the grass, the water and the fire each answer by their passports. One thing sets off the
    /// next: a fallen tree strikes the ground, lightning lights the grass, rain puts it out and fills the
    /// crater, cold freezes the water in it. The engine only shows what is said in <see cref="Happenings"/>.
    /// </summary>
    public sealed class LivingWorld
    {
        public readonly Soil Soil;
        public readonly Ice Ice;
        public readonly Fire Fire;
        public readonly Dictionary<long, TreeWounds> Trees = new Dictionary<long, TreeWounds>();
        public readonly Dictionary<long, StoneWounds> Stones = new Dictionary<long, StoneWounds>();
        public readonly List<Puddle> Puddles = new List<Puddle>();
        /// <summary>The trees that burn now.</summary>
        public readonly List<long> Alight = new List<long>();
        /// <summary>Metres of ground where the growth is gone: the key of the metre and the day it is back.</summary>
        public readonly Dictionary<long, int> Bare = new Dictionary<long, int>();
        /// <summary>What happened since the engine last took it.</summary>
        public readonly List<Happening> Happenings = new List<Happening>();
        readonly ILivingPlace place;
        readonly List<TreeNear> trees = new List<TreeNear>();
        readonly List<StoneNear> stones = new List<StoneNear>();
        /// <summary>A chain of causes goes no deeper than this.</summary>
        const int DeepestChain = 4;
        /// <summary>The most trees, stones and metres of grass the save remembers.</summary>
        const int MostRemembered = 600, MostBare = 6000, MostAlight = 24;
        int depth;
        int day = 1;

        public LivingWorld(ILivingPlace place, float landHalf)
        {
            this.place = place;
            Soil = new Soil(-landHalf);
            Ice = new Ice(-landHalf);
            Fire = new Fire(Growth);
            Fire.BurntOut += cell =>
            {
                var at = new V3(cell.X + 0.5f, cell.Y, cell.Z + 0.5f);
                Soil.Strike(new Impact(ImpactKind.Fire, 4, at, new V3(0, -1, 0), 0.85f));
                Mow(cell.X + 0.5f, cell.Z + 0.5f, Matters.Of(Matter.Ash).Regrows);
            };
            Fire.Caught += Under;
        }

        public int Day
        {
            get => day;
            set
            {
                day = value;
                Soil.Day = value;
            }
        }

        /// <summary>The ground as it is now: the land and what was done to it.</summary>
        public float Ground(float x, float z) => place.Land(x, z) + Soil.Height(x, z);

        /// <summary>A tree's or a stone's name: where it stands, to ten centimetres (stems of bamboo stand closer than a metre).</summary>
        public static long KeyOf(float x, float z) => ((long)(int)Math.Round(x * 10) << 32) ^ (uint)(int)Math.Round(z * 10);

        /// <summary>A place's own number again.</summary>
        public static (float x, float z) PlaceOf(long key) => ((int)(key >> 32) * 0.1f, (int)(uint)key * 0.1f);

        static long Metre(float x, float z) => ((long)(int)Math.Floor(x) << 32) ^ (uint)(int)Math.Floor(z);

        public bool Grows(float x, float z) => !Bare.TryGetValue(Metre(x, z), out var back) || back <= day;

        void Mow(float x, float z, float days)
        {
            if (Bare.Count > MostBare)
            {
                Forget();
            }

            Bare[Metre(x, z)] = day + Math.Max(1, (int)Math.Round(days));
        }

        void Forget()
        {
            // The soonest to be back go first.
            var list = new List<KeyValuePair<long, int>>(Bare);
            list.Sort((a, b) => a.Value.CompareTo(b.Value));

            for (var i = 0; i < list.Count / 4; i++)
            {
                Bare.Remove(list[i].Key);
            }
        }

        Fuel Growth(float x, float z)
        {
            var fuel = Grows(x, z) ? place.Growth(x, z) : default;
            var state = Soil.StateAt(x, z, out var trodden);
            fuel.State.Wet = Math.Max(fuel.State.Wet, Math.Max(state.Wet, wet));
            fuel.State.Frozen = Math.Max(fuel.State.Frozen, state.Frozen);
            fuel.State.Burnt = Math.Max(fuel.State.Burnt, state.Burnt);
            fuel.Much *= 1 - 0.4f * trodden;

            return fuel;
        }

        /// <summary>How wet the weather has made everything, 0–1.</summary>
        float wet;

        public TreeWounds Tree(in TreeNear near)
        {
            if (!Trees.TryGetValue(near.Key, out var tree))
            {
                tree = new TreeWounds { Key = near.Key, Height = near.Height, Radius = near.Radius, Wood = Timber.MatterOf(near.Kind, near.Radius, near.Dead) };
            }

            return tree;
        }

        void Say(Happening.What what, V3 at, V3 dir, float radius, float amount, Impact by, long key = 0, int count = 0) =>
            Happenings.Add(new Happening { Kind = what, At = at, Dir = dir, Radius = radius, Amount = amount, By = by, Key = key, Count = count });

        // ------------------------------------------------------------------ A force

        /// <summary>
        /// A force upon the world. What is hit straight on takes all of it (a blade spends itself stem by stem,
        /// nearest first); what stands round takes what reaches it.
        /// </summary>
        /// <param name="ground">Whether it touches the ground (a blade flying at chest height does not).</param>
        /// <returns>What is left of its strength after the trees and stones in its way: a blade that went through flies on.</returns>
        public float Strike(Impact force, bool ground = true)
        {
            if (force.Power <= 0 || depth >= DeepestChain)
            {
                return 0;
            }

            depth++;
            float on;

            try
            {
                var left = force;
                Trees_(ref left);
                Stones_(ref left);
                on = left.Power;
                Growth_(force);

                if (ground)
                {
                    Ground_(left.Power > 0 ? left : force.With(force.Power * 0.2f));
                }

                Fires_(force);
            }
            finally
            {
                depth--;
            }

            return on;
        }

        // ------------------------------------------------------------------ Trees on fire

        void Light(TreeWounds tree, V3 foot)
        {
            if (tree.Alight > 0 || tree.State.Burnt > 0.9f || Alight.Count >= MostAlight)
            {
                return;
            }

            tree.Alight = Matters.Of(tree.Wood).BurnsFor;
            tree.Day = day;
            Trees[tree.Key] = tree;
            Alight.Add(tree.Key);
            Fire.Kindle(foot, 1.2f, 4);
        }

        /// <summary>The ground has caught fire under a tree's foot: its trunk gathers the heat.</summary>
        void Under(Fire.Cell cell) => Warm(new V3(cell.X + 0.5f, cell.Y, cell.Z + 0.5f), 1.1f, 0.8f + 1.6f * cell.Much * (cell.Matter == Matter.Bush ? 1.8f : 1));

        void Warm(V3 at, float reach, float heat)
        {
            var found = new List<TreeNear>();
            place.TreesNear(at, reach, found);

            foreach (var near in found)
            {
                var tree = Tree(near);

                if (tree.Down || tree.Alight > 0)
                {
                    continue;
                }

                // A thick trunk warms slowly; a stem no fire feeds cools again.
                tree.Heat = Math.Max(0, tree.Heat - (float)(clock - tree.HeatAt) * 0.06f) + heat / (1 + 8 * near.Radius);
                tree.HeatAt = clock;
                Trees[near.Key] = tree;

                if (Matters.Lights(tree.Wood, tree.Heat, tree.State))
                {
                    Light(tree, near.Foot);
                    Say(Happening.What.TreeLit, near.Foot, new V3(0, 1, 0), near.Radius, near.Height, new Impact(ImpactKind.Fire, heat, at, new V3(0, 1, 0), reach), near.Key);
                }
            }
        }

        float sparks;
        double clock;

        void Burn(float dt, float windX, float windZ, float rain)
        {
            if (Alight.Count == 0)
            {
                return;
            }

            sparks += dt;
            var jump = sparks >= 1;

            if (jump)
            {
                sparks = 0;
            }

            for (var i = Alight.Count - 1; i >= 0; i--)
            {
                if (!Trees.TryGetValue(Alight[i], out var tree))
                {
                    Alight.RemoveAt(i);
                    continue;
                }

                var (x, z) = PlaceOf(tree.Key);
                var foot = new V3(x, Ground(x, z), z);

                if (Timber.Burn(tree, dt, rain, tree.Height))
                {
                    var wind = new V3(windX, 0, windZ);
                    tree.Fell = wind.Length > 0.3f ? wind.Normalized : new V3((tree.Key & 1) == 0 ? 1 : -1, 0, 0);
                    Say(Happening.What.TreeFell, new V3(x, foot.Y + tree.Stump, z), tree.Fell, tree.Radius, tree.Height - tree.Stump, new Impact(ImpactKind.Fire, 1, foot, tree.Fell, 1), tree.Key);
                }

                if (tree.Alight <= 0)
                {
                    Alight.RemoveAt(i);
                    continue;
                }

                if (!jump)
                {
                    continue;
                }

                // Embers come down round it, and downwind into the next crowns.
                Fire.Kindle(foot, 1.4f + tree.Radius, 1.4f * (1 - rain));
                var far = tree.Height * 0.12f;
                Warm(new V3(x + windX * far * 0.25f, foot.Y, z + windZ * far * 0.25f), Math.Min(6, 1.5f + far), 0.35f * (1 - rain));
            }
        }

        /// <summary>Water, cold or a great wind over burning trees.</summary>
        int Douse(V3 at, float radius)
        {
            var n = 0;

            for (var i = Alight.Count - 1; i >= 0; i--)
            {
                var (x, z) = PlaceOf(Alight[i]);

                if ((x - at.X) * (x - at.X) + (z - at.Z) * (z - at.Z) <= radius * radius && Trees.TryGetValue(Alight[i], out var tree))
                {
                    tree.Alight = 0;
                    tree.Heat = 0;
                    Alight.RemoveAt(i);
                    n++;
                }
            }

            return n;
        }

        void Trees_(ref Impact force)
        {
            if (force.Kind == ImpactKind.Weight)
            {
                return;
            }

            trees.Clear();
            place.TreesNear(force.At, Math.Max(1, force.Radius) + 2.5f, trees);

            if (trees.Count == 0)
            {
                return;
            }

            var from = force.At;
            var way = new V3(force.Dir.X, 0, force.Dir.Z);
            trees.Sort((a, b) => V3.Dot(a.Foot - from, way).CompareTo(V3.Dot(b.Foot - from, way)));

            // A copy: a falling tree strikes in its turn, and asks for its own neighbours.
            foreach (var near in trees.ToArray())
            {
                var tree = Tree(near);

                if (tree.Down && force.At.Y - near.Foot.Y > tree.Stump)
                {
                    continue;
                }

                var dx = near.Foot.X - force.At.X;
                var dz = near.Foot.Z - force.At.Z;
                var gap = Math.Max(0, (float)Math.Sqrt(dx * dx + dz * dz) - near.Radius);
                var share = force.Kind == ImpactKind.Cut ? (gap <= Math.Max(0.4f, force.Radius) ? 1 : 0) : gap < 0.25f ? 1 : force.Fades(gap);

                if (share <= 0.02f)
                {
                    continue;
                }

                var height = Math.Max(0.12f, Math.Min(near.Height * 0.9f, force.At.Y - near.Foot.Y));
                var thick = near.Radius * Math.Max(0.12f, 1 - 0.85f * height / Math.Max(1, near.Height));
                var by = force.With(force.Power * share);

                if (force.Kind == ImpactKind.Blast)
                {
                    // A blast goes out from its middle.
                    by.Dir = (new V3(dx, 0, dz) + new V3(0, 0.1f, 0)).Normalized;
                }

                var answer = Timber.Strike(tree, by, height, thick, near.Lean);
                var at = new V3(near.Foot.X, near.Foot.Y + height, near.Foot.Z);

                if (tree.Notches.Count > 0 || tree.Down || tree.State.Burnt > 0.05f || tree.State.Frozen > 0.2f || tree.Leaves < 0.95f)
                {
                    tree.Day = day;
                    Trees[near.Key] = tree;
                }

                if (answer.Shaken > 0.05f)
                {
                    Say(Happening.What.TreeShook, at, by.Dir, near.Radius, answer.Shaken, by, near.Key);
                }

                if (answer.Falls)
                {
                    Say(Happening.What.TreeFell, at, answer.Fell, thick, near.Height - height, by, near.Key);
                }
                else if (answer.Notched > 0.02f)
                {
                    Say(Happening.What.TreeNotched, at, by.Dir, thick, answer.Notched, by, near.Key);
                }

                if (answer.Lights)
                {
                    Say(Happening.What.TreeLit, at, by.Dir, near.Radius, near.Height, by, near.Key);
                    Light(tree, near.Foot);
                }

                if (force.Kind == ImpactKind.Cut)
                {
                    force.Power = answer.Left;

                    if (force.Power < 0.05f)
                    {
                        break;
                    }
                }
            }
        }

        void Stones_(ref Impact force)
        {
            if (force.Power <= 0 || force.Kind == ImpactKind.Weight)
            {
                return;
            }

            stones.Clear();
            place.StonesNear(force.At, Math.Max(1, force.Radius) + 1, stones);

            foreach (var near in stones.ToArray())
            {
                var to = near.At - force.At;
                var gap = Math.Max(0, to.Length - near.Size * 0.5f);
                var share = gap < 0.25f ? 1 : force.Fades(gap);

                if (share <= 0.03f)
                {
                    continue;
                }

                if (!Stones.TryGetValue(near.Key, out var stone))
                {
                    stone = new StoneWounds { Key = near.Key, Size = near.Size };
                }

                var by = force.With(force.Power * share);

                if (force.Kind == ImpactKind.Blast)
                {
                    by.Dir = to.Length > 0.05f ? to.Normalized : force.Dir;
                }

                var answer = Living.Stones.Strike(stone, by);

                if (stone.Cracked > 0.05f || stone.Broken)
                {
                    stone.Day = day;
                    Stones[near.Key] = stone;
                }

                if (answer.Splits)
                {
                    Say(Happening.What.StoneSplit, force.At, answer.Leaves.Length > 0.1f ? answer.Leaves : by.Dir, near.Size, by.Power, by, near.Key, answer.Pieces);
                }
                else if (answer.Moves)
                {
                    Say(Happening.What.StoneMoved, near.At, answer.Leaves, near.Size, answer.Leaves.Length, by, near.Key);
                }
                else if (answer.Cracks)
                {
                    Say(Happening.What.StoneCracked, force.At, by.Dir, near.Size, stone.Cracked, by, near.Key);
                }
            }
        }

        /// <summary>Grass, flowers and bushes: mown by blades, torn by blasts, trodden by weight, gone in the fire.</summary>
        void Growth_(Impact force)
        {
            if (force.Kind == ImpactKind.Water || force.Kind == ImpactKind.Cold || force.Kind == ImpactKind.Weight || force.Kind == ImpactKind.Fire)
            {
                return;
            }

            // A blade or a wind over the grass's tips leaves it alone.
            var reach = Math.Min(Soil.WidestCrater, Math.Max(0.6f, force.Radius));
            var gone = 0;

            for (var z = (float)Math.Floor(force.At.Z - reach) + 0.5f; z <= force.At.Z + reach; z++)
            {
                for (var x = (float)Math.Floor(force.At.X - reach) + 0.5f; x <= force.At.X + reach; x++)
                {
                    var dx = x - force.At.X;
                    var dz = z - force.At.Z;
                    var share = force.Fades((float)Math.Sqrt(dx * dx + dz * dz));

                    if (share <= 0 || !Grows(x, z))
                    {
                        continue;
                    }

                    var fuel = place.Growth(x, z);

                    if (fuel.Much < 0.05f || force.At.Y - Ground(x, z) > (fuel.Matter == Matter.Bush ? 1.6f : fuel.Matter == Matter.Reeds ? 2.2f : 0.9f))
                    {
                        continue;
                    }

                    var pass = Matters.Of(fuel.Matter);

                    if (force.Power * share * pass.Share(force.Kind) > pass.Hard * fuel.Much * 4)
                    {
                        Mow(x, z, pass.Regrows);
                        gone++;
                    }
                }
            }

            if (gone > 0)
            {
                Say(Happening.What.GrassGone, force.At, force.Dir, reach, gone, force);
            }
        }

        void Ground_(Impact force)
        {
            var land = place.Land(force.At.X, force.At.Z);
            var high = force.At.Y - land - Soil.Height(force.At.X, force.At.Z);

            // It has to come near the ground to touch it.
            if (high > Math.Max(0.6f, force.Radius * 0.8f))
            {
                return;
            }

            var stream = place.Stream(force.At.X, force.At.Z, 0);

            if (stream != null)
            {
                Stream_(force, stream.Value);

                return;
            }

            var pool = PuddleAt(force.At.X, force.At.Z);

            if (pool != null && pool.Level > 0.05f)
            {
                switch (force.Kind)
                {
                    case ImpactKind.Fire:
                    case ImpactKind.Lightning:
                        Say(Happening.What.Steam, force.At, new V3(0, 1, 0), pool.Width, force.Power, force);
                        pool.Level = Math.Max(0, pool.Level - force.Power * 0.02f);
                        Ice.Thin(force.At, Math.Max(force.Radius, pool.Width), force.Power * 0.08f);

                        return;
                    case ImpactKind.Cold:
                        var thick = Ice.Freeze(force.At, Spread(force), Skin(force), 0.35f, Water);
                        Say(Happening.What.PuddleFroze, pool.At, new V3(0, 1, 0), pool.Width, thick, force);

                        break;
                    case ImpactKind.Weight when Ice.Holds(force.At.X, force.At.Z, force.Power * 100):
                        return;
                    default:
                        Say(Happening.What.Splash, force.At, new V3(0, 1, 0), Math.Max(0.5f, force.Radius), force.Power, force);
                        Ice.Thin(force.At, force.Radius, force.Power * 0.03f, 1);

                        break;
                }
            }
            // From the bank the cold goes out over the water too, and fire thaws the ice that lies by it.
            else if (force.Kind == ImpactKind.Cold && Shore(force.At, Spread(force)) is V3 shore)
            {
                Ice.Freeze(new V3(force.At.X, shore.Y, force.At.Z), Spread(force), Skin(force), 0.35f, Water);
                Say(Happening.What.StreamFroze, shore, new V3(0, 1, 0), Spread(force) * 0.5f, Ice.At(shore.X, shore.Z), force);
            }
            else if (force.Kind == ImpactKind.Fire || force.Kind == ImpactKind.Lightning || force.Kind == ImpactKind.Blast)
            {
                Ice.Thin(force.At, force.Radius, 0.05f + force.Power * 0.02f, force.Kind == ImpactKind.Blast ? 1 : 0);
            }

            var hole = Soil.Strike(new Impact(force.Kind, force.Power * Math.Max(0.15f, 1 - Math.Max(0, high) / Math.Max(1.2f, force.Radius * 1.6f)), new V3(force.At.X, land, force.At.Z), force.Dir, force.Radius) { Edge = force.Edge }, (int)(force.At.X * 7 + force.At.Z * 13));
            hole.At = new V3(force.At.X, Ground(force.At.X, force.At.Z), force.At.Z);

            if (!hole.Any || force.Kind == ImpactKind.Weight)
            {
                return;
            }

            Say(force.Kind == ImpactKind.Cut ? Happening.What.Cut : Happening.What.Dug, hole.At, force.Dir, hole.Radius, hole.Depth, force, 0, (int)hole.Reached);

            // Nothing grows on thrown earth for a while.
            if (force.Kind != ImpactKind.Cut)
            {
                for (var z = (float)Math.Floor(hole.At.Z - hole.Radius) + 0.5f; z <= hole.At.Z + hole.Radius; z++)
                {
                    for (var x = (float)Math.Floor(hole.At.X - hole.Radius) + 0.5f; x <= hole.At.X + hole.Radius; x++)
                    {
                        if ((x - hole.At.X) * (x - hole.At.X) + (z - hole.At.Z) * (z - hole.At.Z) <= hole.Radius * hole.Radius * 1.1f)
                        {
                            Mow(x, z, 4 + hole.Depth * 8);
                        }
                    }
                }
            }

            if (hole.Depth > 0.25f && force.Kind != ImpactKind.Cut)
            {
                var old = PuddleAt(hole.At.X, hole.At.Z);

                if (old == null)
                {
                    Puddles.Add(new Puddle { At = hole.At, Radius = hole.Radius, Depth = hole.Depth });

                    if (Puddles.Count > 60)
                    {
                        Puddles.RemoveAt(0);
                    }
                }
                else
                {
                    // The hollow grew: the water in it is lower now.
                    old.Level *= 0.5f;
                    old.Depth = Math.Max(old.Depth, -Soil.Height(old.At.X, old.At.Z));
                    old.Radius = Math.Max(old.Radius, hole.Radius);
                    old.At = new V3(old.At.X, Ground(old.At.X, old.At.Z), old.At.Z);
                }
            }
        }

        /// <summary>A stream or a pool takes the blow itself: rings and splashes, steam, ice; its bed is left as it is.</summary>
        void Stream_(Impact force, float level)
        {
            var at = new V3(force.At.X, level, force.At.Z);

            if (force.At.Y - level > Math.Max(0.8f, force.Radius))
            {
                return;
            }

            switch (force.Kind)
            {
                case ImpactKind.Cold:
                {
                    var thick = Ice.Freeze(at, Spread(force), Skin(force), 0.35f, Water);
                    Say(Happening.What.StreamFroze, at, new V3(0, 1, 0), Spread(force), thick, force);

                    break;
                }
                case ImpactKind.Fire:
                case ImpactKind.Lightning:
                {
                    Ice.Thin(at, force.Radius, 0.08f + force.Power * 0.03f);
                    Say(Happening.What.Steam, at, new V3(0, 1, 0), Math.Max(0.8f, force.Radius), force.Power, force);

                    break;
                }
                default:
                {
                    if (force.Kind != ImpactKind.Wind && Ice.At(at.X, at.Z) > 0)
                    {
                        // Ice takes the first of it, and goes to pieces under the rest.
                        if (force.Kind == ImpactKind.Weight && Ice.Holds(at.X, at.Z, force.Power * 100))
                        {
                            return;
                        }

                        Ice.Thin(at, force.Radius, force.Power * 0.03f, 1);
                    }

                    Say(Happening.What.Splash, at, new V3(0, 1, 0), Math.Max(0.5f, force.Radius), force.Power, force);

                    break;
                }
            }
        }

        /// <summary>The nearest open water within reach of a place on dry land, or null.</summary>
        V3? Shore(V3 at, float reach)
        {
            if (place.Stream(at.X, at.Z, reach) == null && !Puddles.Exists(p => p.Level > 0.03f && Math.Abs(p.At.X - at.X) < reach + p.Radius && Math.Abs(p.At.Z - at.Z) < reach + p.Radius))
            {
                return null;
            }

            for (var far = 0.3f; far < reach; far += 0.3f)
            {
                for (var k = 0; k < 16; k++)
                {
                    float x = at.X + far * (float)Math.Cos(k * 0.3927), z = at.Z + far * (float)Math.Sin(k * 0.3927);

                    if (Water(x, z) is float level)
                    {
                        return new V3(x, level, z);
                    }
                }
            }

            return null;
        }

        /// <summary>How far a blow of cold spreads over water, and how thick a skin it makes in the middle.</summary>
        static float Spread(Impact force) => Math.Min(9, force.Radius + force.Power * 0.06f);
        static float Skin(Impact force) => 0.05f + force.Power * 0.010f;

        /// <summary>The height of the water's face at a place: a stream's, or a puddle's; null where there is none (a hand's breadth into the bank there still is).</summary>
        public float? Water(float x, float z)
        {
            var stream = place.Stream(x, z, 0.35f);

            if (stream != null)
            {
                return stream;
            }

            var pool = PuddleAt(x, z);

            return pool == null || pool.Level < 0.03f || Ground(x, z) > pool.At.Y + pool.Level + 0.15f ? (float?)null : pool.At.Y + pool.Level;
        }

        void Fires_(Impact force)
        {
            switch (force.Kind)
            {
                case ImpactKind.Fire:
                    Fire.Kindle(force.At, Math.Max(0.8f, force.Radius), force.Power * 1.2f);
                    break;
                case ImpactKind.Lightning:
                    Fire.Kindle(force.At, 1.3f, 2 + force.Power);
                    break;
                case ImpactKind.Water:
                case ImpactKind.Cold:
                {
                    var out_ = Fire.Quench(force.At, Math.Max(1, force.Radius * 1.2f)) + Douse(force.At, Math.Max(1, force.Radius * 1.2f));

                    if (out_ > 0)
                    {
                        Say(Happening.What.Quenched, force.At, new V3(0, 1, 0), force.Radius, out_, force);
                    }

                    break;
                }
                case ImpactKind.Blast:
                    // A blast blows small flames out near it.
                    Fire.Quench(force.At, force.Radius * 0.5f);
                    break;
            }
        }

        public Puddle PuddleAt(float x, float z)
        {
            foreach (var p in Puddles)
            {
                if ((p.At.X - x) * (p.At.X - x) + (p.At.Z - z) * (p.At.Z - z) < p.Radius * p.Radius)
                {
                    return p;
                }
            }

            return null;
        }

        /// <summary>A tree has struck the ground along its length: it dents it, treads the grass, knocks stones.</summary>
        public void Landed(V3 foot, V3 way, float length, float radius, float speed, Matter wood)
        {
            var tons = Matters.Of(wood).Density * (float)Math.PI * radius * radius * length * 0.5f / 1000;

            for (var s = length * 0.25f; s <= length; s += Math.Max(1.5f, length / 6))
            {
                var at = foot + way * s;
                at.Y = Ground(at.X, at.Z);
                Strike(new Impact(ImpactKind.Blow, Math.Min(60, tons * speed * 0.16f * s / length), at, new V3(0, -1, 0), Math.Max(0.6f, radius * 3)));
            }
        }

        // ------------------------------------------------------------------ Time

        float slow;

        /// <summary>A frame of the world: fire runs; every half a minute of the game the slow things are looked at.</summary>
        /// <param name="hours">Hours of the game in this step.</param>
        /// <param name="frost">0 above freezing, 1 hard frost.</param>
        public void Live(float dt, float hours, float windX, float windZ, float rain, float frost)
        {
            clock += dt;
            wet = Math.Max(0, Math.Min(1, wet + (rain > 0.05f ? rain * dt * 0.06f : -dt * 0.004f)));
            Fire.Step(dt, windX, windZ, rain);
            Burn(dt, windX, windZ, rain);
            slow += hours;

            if (slow < 0.05f)
            {
                return;
            }

            Soil.Live(slow, rain, frost);

            for (var i = Puddles.Count - 1; i >= 0; i--)
            {
                var p = Puddles[i];
                p.Depth = Math.Max(0, -Soil.Height(p.At.X, p.At.Z));

                if (p.Depth < 0.12f)
                {
                    Puddles.RemoveAt(i);
                    continue;
                }

                var floor = place.Land(p.At.X, p.At.Z) - p.Depth;
                p.At = new V3(p.At.X, floor, p.At.Z);
                p.Live(slow, rain, (place.Stream(p.At.X, p.At.Z, p.Radius + 1.5f) ?? floor - 1) - floor);
            }

            if (frost > 0.05f)
            {
                // Standing water freezes over by itself.
                foreach (var p in Puddles)
                {
                    if (p.Level > 0.03f && Ice.At(p.At.X, p.At.Z) <= 0)
                    {
                        Ice.Freeze(new V3(p.At.X, p.At.Y + p.Level, p.At.Z), p.Width * 1.2f, 0.012f, 0.1f, Water);
                    }
                }
            }

            Ice.Live(slow, frost);

            foreach (var tree in Trees.Values)
            {
                tree.State.Wet = Math.Max(0, tree.State.Wet - slow * 0.08f);
                tree.State.Frozen = Math.Max(0, tree.State.Frozen - (frost > 0.05f ? 0 : slow * 0.25f));
                tree.Leaves = Math.Min(1, tree.Leaves + slow / 24 / Matters.Of(Matter.Leaves).Regrows);
            }

            foreach (var stone in Stones.Values)
            {
                stone.State.Wet = Math.Max(0, stone.State.Wet - slow * 0.3f);
                stone.State.Frozen = Math.Max(0, stone.State.Frozen - (frost > 0.05f ? 0 : slow * 0.25f));
            }

            slow = 0;
        }

        /// <summary>
        /// The woods and the rocks close over old wounds: what was felled forty days ago, and nobody is near to see it, is whole again.
        /// </summary>
        /// <param name="seen">Whether the hero is near a place (it does not change before their eyes).</param>
        public int Forget(Func<float, float, bool> seen)
        {
            var gone = new List<long>();

            foreach (var tree in Trees)
            {
                var (x, z) = PlaceOf(tree.Key);

                if (day - tree.Value.Day > (tree.Value.Wood == Matter.Bamboo ? 8 : 40) && !seen(x, z))
                {
                    gone.Add(tree.Key);
                }
            }

            foreach (var key in gone)
            {
                Trees.Remove(key);
            }

            var count = gone.Count;
            gone.Clear();

            foreach (var stone in Stones)
            {
                var (x, z) = PlaceOf(stone.Key);

                if (day - stone.Value.Day > 60 && !seen(x, z))
                {
                    gone.Add(stone.Key);
                }
            }

            foreach (var key in gone)
            {
                Stones.Remove(key);
            }

            return count + gone.Count;
        }

        // ------------------------------------------------------------------ The save

        static string N(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        /// <summary>Everything that changed, as text: the ground, the trees, the stones, the bare metres, the puddles.</summary>
        public string Save()
        {
            var text = new StringBuilder("1\n");
            text.Append(Soil.Save()).Append('\n');
            var list = new List<TreeWounds>(Trees.Values);
            // Felled trees matter more than scratched ones, late ones more than early.
            list.Sort((a, b) => a.Down != b.Down ? (a.Down ? -1 : 1) : b.Day.CompareTo(a.Day));

            for (var i = 0; i < list.Count && i < MostRemembered; i++)
            {
                var t = list[i];
                text.Append(string.Join(";", t.Key, (int)t.Wood, N(t.Height), N(t.Radius), N(t.Leaves), N(t.State.Burnt), t.Down ? 1 : 0, N(t.Stump), N(t.Plane.X), N(t.Plane.Y), N(t.Plane.Z), N(t.Fell.X), N(t.Fell.Z), N(t.Lies), t.Torn ? 1 : 0, t.Day));

                foreach (var n in t.Notches)
                {
                    text.Append(';').Append(string.Join(",", N(n.Height), N(n.Share), N(n.Dir.X), N(n.Dir.Y), N(n.Dir.Z), N(n.Plane.X), N(n.Plane.Y), N(n.Plane.Z)));
                }

                text.Append('|');
            }

            text.Append('\n');
            var kept = 0;

            foreach (var s in Stones.Values)
            {
                if (kept++ < MostRemembered)
                {
                    text.Append(string.Join(";", s.Key, N(s.Size), N(s.Cracked), s.Broken ? 1 : 0, s.Day)).Append('|');
                }
            }

            text.Append('\n');

            foreach (var b in Bare)
            {
                if (b.Value > day)
                {
                    text.Append((int)(b.Key >> 32)).Append(',').Append((int)(uint)b.Key).Append(',').Append(b.Value).Append('|');
                }
            }

            text.Append('\n');

            foreach (var p in Puddles)
            {
                text.Append(string.Join(",", N(p.At.X), N(p.At.Y), N(p.At.Z), N(p.Radius), N(p.Depth), N(p.Level), "0")).Append('|');
            }

            return text.ToString();
        }

        /// <summary>Reads a save back; a spoilt one leaves the world whole and untouched.</summary>
        public void Load(string saved)
        {
            Trees.Clear();
            Stones.Clear();
            Bare.Clear();
            Puddles.Clear();
            Ice.Clear();
            Alight.Clear();
            Fire.Clear();
            Happenings.Clear();
            var lines = (saved ?? "").Split('\n');
            Soil.Load(lines.Length > 1 && lines[0] == "1" ? lines[1] : "");

            if (lines.Length < 6 || lines[0] != "1")
            {
                return;
            }

            try
            {
                foreach (var one in lines[2].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var v = one.Split(';');
                    var t = new TreeWounds
                    {
                        Key = long.Parse(v[0]), Wood = (Matter)int.Parse(v[1]), Height = F(v[2]), Radius = F(v[3]), Leaves = F(v[4]), Down = v[6] == "1", Stump = F(v[7]),
                        Plane = new V3(F(v[8]), F(v[9]), F(v[10])), Fell = new V3(F(v[11]), 0, F(v[12])), Lies = F(v[13]), Torn = v[14] == "1", Day = int.Parse(v[15]),
                    };
                    t.State.Burnt = F(v[5]);

                    for (var i = 16; i < v.Length; i++)
                    {
                        var n = v[i].Split(',');
                        t.Notches.Add(new Notch { Height = F(n[0]), Share = F(n[1]), Dir = new V3(F(n[2]), F(n[3]), F(n[4])), Plane = new V3(F(n[5]), F(n[6]), F(n[7])) });
                    }

                    Trees[t.Key] = t;
                }

                foreach (var one in lines[3].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var v = one.Split(';');
                    Stones[long.Parse(v[0])] = new StoneWounds { Key = long.Parse(v[0]), Size = F(v[1]), Cracked = F(v[2]), Broken = v[3] == "1", Day = int.Parse(v[4]) };
                }

                foreach (var one in lines[4].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var v = one.Split(',');
                    Bare[((long)int.Parse(v[0]) << 32) ^ (uint)int.Parse(v[1])] = int.Parse(v[2]);
                }

                foreach (var one in lines[5].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var v = one.Split(',');
                    Puddles.Add(new Puddle { At = new V3(F(v[0]), F(v[1]), F(v[2])), Radius = F(v[3]), Depth = F(v[4]), Level = F(v[5]) });
                }
            }
            catch (Exception)
            {
                Trees.Clear();
                Stones.Clear();
                Bare.Clear();
                Puddles.Clear();
                Soil.Load("");
            }
        }
    }
}
