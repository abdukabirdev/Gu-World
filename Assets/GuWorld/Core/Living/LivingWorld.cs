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
        /// <summary>Its trunk and limbs in its own space (null: a plain pole), and how that space lies in the world: its axes, how big a metre of it is.</summary>
        public TreeShape Shape;
        public V3 East, Up, North;
        public float Scale;

        public float Size => Scale > 0 ? Scale : 1;

        /// <summary>A direction of its own space in the world, and back.</summary>
        public V3 Turned(V3 own) => Scale > 0 ? East * own.X + Up * own.Y + North * own.Z : own;
        public V3 Back(V3 way) => Scale > 0 ? new V3(V3.Dot(way, East), V3.Dot(way, Up), V3.Dot(way, North)) : way;
        public V3 World(V3 own) => Foot + Turned(own) * Size;
        public V3 Own(V3 at) => Back(at - Foot) * (1 / Size);

        public float ThickAt(float height) => Radius * Math.Max(0.12f, 1 - 0.85f * height / Math.Max(1, Height));

        /// <summary>How far a point is from its bark; at what height that is and how thick the trunk is there.</summary>
        public float Gap(V3 at, out float height, out float thick)
        {
            if (Shape == null)
            {
                var flat = new V3(at.X - Foot.X, 0, at.Z - Foot.Z).Length;
                height = Math.Max(0.12f, Math.Min(Height * 0.9f, at.Y - Foot.Y));
                thick = ThickAt(height);

                return Math.Max(0, new V3(flat - Radius, Math.Max(0, at.Y - Foot.Y - Height), 0).Length * (flat > Radius || at.Y - Foot.Y > Height ? 1 : 0));
            }

            var gap = Shape.Trunk.Gap(Own(at), out var share) * Size;
            height = Math.Max(0.12f, Math.Min(Height * 0.95f, Shape.Trunk.At(share, out _, out _).Y * Size));
            thick = ThickAt(height);

            return Math.Max(0, gap - Math.Max(thick, height < 1 ? Radius * 1.3f : 0));
        }

        /// <summary>The place on the trunk a flying blade comes nearest to.</summary>
        public V3 Meets(in Impact force)
        {
            var at = Foot + Turned(new V3(0, 1, 0)) * Math.Min(Height * 0.3f, 2);

            for (var i = 0; i < 4; i++)
            {
                var on = force.At + force.Dir * V3.Dot(at - force.At, force.Dir);

                if (Shape == null)
                {
                    at = new V3(Foot.X, Math.Max(Foot.Y, Math.Min(Foot.Y + Height, on.Y)), Foot.Z);
                    continue;
                }

                Shape.Trunk.Gap(Own(on), out var share);
                at = World(Shape.Trunk.At(share, out _, out _));
            }

            return at;
        }

        /// <summary>How far a point is from the bark of a limb, and where along it.</summary>
        public float LimbGap(int limb, V3 at, out float share)
        {
            var own = Shape.Limbs[limb];
            var gap = own.Gap(Own(at), out share);
            own.At(share, out var thick, out _);

            return Math.Max(0, gap - thick) * Size;
        }
    }

    /// <summary>A stone near a force: its middle, its size across, and how high its underside is.</summary>
    public struct StoneNear
    {
        public long Key;
        public V3 At;
        public float Size, Low;
    }

    /// <summary>What the engine tells the rules about the place, and does for them.</summary>
    public interface ILivingPlace
    {
        /// <summary>The land's height without what was dug.</summary>
        float Land(float x, float z);
        void TreesNear(V3 at, float radius, List<TreeNear> into);
        void StonesNear(V3 at, float radius, List<StoneNear> into);
        /// <summary>The bushes whose dome comes within reach of a point.</summary>
        void BushesNear(V3 at, float radius, List<BushNear> into);
        /// <summary>What grows on a metre of ground: grass, flowers, a bush.</summary>
        Fuel Growth(float x, float z);
        /// <summary>The height of a stream's water within reach of a point, or null. (The land there may still stand higher than it.)</summary>
        float? Stream(float x, float z, float reach);
        /// <summary>How fast the stream runs at a point along x and z, metres a second, and how much of a frost's strength makes ice there: all of it on standing water, 0.8 on a brook, 0.6 on a great river, 0.3 under a fall.</summary>
        (float east, float north, float chill) Current(float x, float z);
        /// <summary>How much earth the river at a place, or within reach of it, carries all the year: 1 the great yellow one, 0 any other.</summary>
        float Silt(float x, float z, float reach);
        /// <summary>The number of the bed under a place: what lies there, from the top down (<see cref="Beds.All"/>).</summary>
        int Bed(float x, float z);
    }

    /// <summary>Something that happened, for the engine to show: it draws, throws and sounds what the rules decided.</summary>
    public struct Happening
    {
        public enum What { Dug, Cut, TreeShook, TreeNotched, TreeFell, TreeLit, StoneMoved, StoneCracked, StoneSplit, GrassGone, Splash, Steam, Quenched, WaterFroze, RockBroke, RockCracked,
            /// <summary>Ice: a hole in it (<see cref="Radius"/> wide, <see cref="Amount"/> thick, <see cref="Count"/> pieces), or cracks run through it.</summary>
            IceBroke, IceCracked,
            /// <summary>A bush: struck (what came of it is in <see cref="Bush"/>), caught fire, burnt out, the ground gone from under it.</summary>
            BushStruck, BushLit, BushBurnt, BushSlid,
            /// <summary>Of a tree: limbs came off (from number <see cref="Count"/> on in its wounds' list, flying at <see cref="Amount"/>); its top was split, and it stands; it settled and leans.</summary>
            TreeLimbs, TreeSplit, TreeLeans }

        public What Kind;
        public V3 At, Dir;
        public float Radius, Amount;
        public long Key;
        public int Count;
        public Impact By;
        /// <summary>What it is of: the earth that lay on top, the rock.</summary>
        public Matter Of;
        /// <summary>What came of a bush that was struck.</summary>
        public BushAnswer Bush;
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
        public readonly Rocks Rocks = new Rocks();
        public readonly Ice Ice;
        public readonly Fire Fire;
        public readonly Dictionary<long, TreeWounds> Trees = new Dictionary<long, TreeWounds>();
        public readonly Dictionary<long, StoneWounds> Stones = new Dictionary<long, StoneWounds>();
        public readonly Dictionary<long, BushWounds> Bushes = new Dictionary<long, BushWounds>();
        /// <summary>The water that came where none lay: in the pits, down the ditches, poured on a slope.</summary>
        public readonly Flow Flow;
        /// <summary>Where the eye is, and how far from it water runs on into new places.</summary>
        public V3 Eye;
        public float Reach = float.MaxValue;
        /// <summary>The air's degrees at a height now.</summary>
        public Func<float, float> Warmth = height => 20;
        /// <summary>What the time of the year and the dry or wet days make of fire where one is: how strong it is thrown, how long it burns, how fast it climbs wood (1: a dry day of spring).</summary>
        public float FireStrong = 1, FireLasts = 1, FireClimbs = 1;
        /// <summary>The trees that burn now.</summary>
        public readonly List<long> Alight = new List<long>();
        /// <summary>The bushes that burn now.</summary>
        public readonly List<long> BushesAlight = new List<long>();
        /// <summary>Metres of ground where the growth is gone: the key of the metre and the day it is back.</summary>
        public readonly Dictionary<long, int> Bare = new Dictionary<long, int>();
        /// <summary>What happened since the engine last took it.</summary>
        public readonly List<Happening> Happenings = new List<Happening>();
        readonly ILivingPlace place;
        readonly List<TreeNear> trees = new List<TreeNear>();
        readonly List<StoneNear> stones = new List<StoneNear>();
        readonly List<BushNear> bushes = new List<BushNear>();
        /// <summary>A chain of causes goes no deeper than this.</summary>
        const int DeepestChain = 4;
        /// <summary>The most trees, stones and metres of grass the save remembers.</summary>
        const int MostRemembered = 600, MostBare = 6000, MostAlight = 24;
        int depth;
        int day = 1;

        public LivingWorld(ILivingPlace place, float landHalf)
        {
            this.place = place;
            Soil = new Soil(-landHalf, place.Bed) { Broken = (x, z) => Rocks.Over(x, z, Soil.Side).Count > 0 };
            Soil.Land = place.Land;
            Ice = new Ice(-landHalf);
            // The great river (the one a frost takes six tenths on) is yellow with loess, and what comes out of it is so too.
            Flow = new Flow(-landHalf, place.Land, Ground, place.Stream, (x, z) => Soil.MatterAt(x, z)) { Carries = (x, z) => place.Silt(x, z, Flow.Full) };
            Fire = new Fire(Growth);
            Fire.BurntOut += cell =>
            {
                var at = new V3(cell.X + 0.5f, cell.Y, cell.Z + 0.5f);
                Soil.Scorch(at, 1.45f, 1);
                Mow(cell.X + 0.5f, cell.Z + 0.5f, Matters.Of(Matter.Ash).Regrows);

                if (Smoulders.Count < MostSmoulders)
                {
                    Smoulders.Add(new Smoulder { At = at, Left = Smoulder.Long });
                }
            };
            Fire.Caught += Under;
        }

        /// <summary>A metre that has burnt out: coals glow in it for a while, and it smokes.</summary>
        public sealed class Smoulder
        {
            public const float Long = 90;
            public V3 At;
            public float Left;
            /// <summary>How its coals glow, 0–1: they are out in forty seconds.</summary>
            public float Glow => Math.Max(0, Math.Min(1, (Left - Long + 40) / 25));
        }

        const int MostSmoulders = 700;
        public readonly List<Smoulder> Smoulders = new List<Smoulder>();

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
        public float Ground(float x, float z)
        {
            var land = place.Land(x, z);

            return land + Dug(x, z, land);
        }

        /// <summary>How much lower (or higher) the ground is than the land's own height.</summary>
        public float Dug(float x, float z, float land) => Soil.Height(x, z) + Rocks.Drop(x, z, land);

        /// <summary>A tree's or a stone's name: where it stands, to ten centimetres (stems of bamboo stand closer than a metre).</summary>
        public static long KeyOf(float x, float z) => ((long)(int)Math.Round(x * 10) << 32) ^ (uint)(int)Math.Round(z * 10);

        /// <summary>A place's own number again.</summary>
        public static (float x, float z) PlaceOf(long key) => ((int)(key >> 32) * 0.1f, (int)(uint)key * 0.1f);

        static long Metre(float x, float z) => ((long)(int)Math.Floor(x) << 32) ^ (uint)(int)Math.Floor(z);

        public bool Grows(float x, float z) => !Bare.TryGetValue(Metre(x, z), out var back) || back <= day;

        /// <summary>A metre of the ground is buried: nothing grows there for so many days.</summary>
        public void Buried(float x, float z, float days) => Mow(x, z, days);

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

        void Say(Happening.What what, V3 at, V3 dir, float radius, float amount, Impact by, long key = 0, int count = 0, Matter of = Matter.Turf) =>
            Happenings.Add(new Happening { Kind = what, At = at, Dir = dir, Radius = radius, Amount = amount, By = by, Key = key, Count = count, Of = of });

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

            if (force.Kind == ImpactKind.Fire && depth == 0)
            {
                force.Power *= FireStrong;
            }

            depth++;
            float on;

            try
            {
                var left = force;
                Trees_(ref left);
                Stones_(ref left);
                Bushes_(ref left);
                on = left.Power;

                if (force.Flies <= 0)
                {
                    // What grows is mown by the whole flight at once (Sweep).
                    Growth_(force);
                }

                caught = 0;

                if (force.Kind == ImpactKind.Fire)
                {
                    // The grass burns first and blackens the ground as it burns out.
                    Fires_(force);
                }

                if (ground)
                {
                    Ground_(left.Power > 0 ? left : force.With(force.Power * 0.2f));
                }

                if (force.Kind != ImpactKind.Fire)
                {
                    Fires_(force);
                }

                if (force.Kind == ImpactKind.Wind)
                {
                    Fire.Fan(force.At, force.Dir, force.Radius, Math.Min(18, force.Power), 1.8f);
                }
            }
            finally
            {
                depth--;
            }

            return on;
        }

        /// <summary>A blade has come to the ground or the water: these alone answer, for all that stood in its way was cut as it came by.</summary>
        public void Scar(Impact force)
        {
            if (force.Power <= 0 || depth >= DeepestChain)
            {
                return;
            }

            depth++;

            try
            {
                Ground_(force);
            }
            finally
            {
                depth--;
            }
        }

        // ------------------------------------------------------------------ Trees on fire

        void Light(TreeWounds tree, V3 foot)
        {
            if (tree.Alight > 0 || tree.State.Burnt > 0.9f || Alight.Count >= MostAlight)
            {
                return;
            }

            Timber.Kindle(tree);
            tree.Day = day;
            Trees[tree.Key] = tree;
            Alight.Add(tree.Key);
            Fire.Kindle(foot, 1.2f, 4);
        }

        /// <summary>The metres of ground that burn beside a trunk, and how close: as long as they burn they warm it.</summary>
        readonly List<(Fire.Cell cell, TreeNear tree, float share)> beside = new List<(Fire.Cell, TreeNear, float)>();
        readonly Dictionary<long, (float sum, float hot)> warmth = new Dictionary<long, (float, float)>();
        readonly List<TreeNear> standing = new List<TreeNear>();

        /// <summary>A metre of the ground has caught fire: the bushes over it take the heat at once, the trunks beside it little by little.</summary>
        void Under(Fire.Cell cell)
        {
            var at = new V3(cell.X + 0.5f, cell.Y, cell.Z + 0.5f);
            Twigs(at, 1.1f, 0.8f + 1.6f * cell.Much * (cell.Matter == Matter.Bush ? 1.8f : 1));
            standing.Clear();
            place.TreesNear(at, 2.6f, standing);

            foreach (var near in standing)
            {
                var gap = new V3(at.X - near.Foot.X, 0, at.Z - near.Foot.Z).Length - near.Radius;

                if (gap < 1.5f)
                {
                    beside.Add((cell, near, Math.Min(1, 1.5f - gap)));
                }
            }
        }

        /// <summary>A fire that burns at a tree's foot long enough lights it (<see cref="Timber.Habit.Takes"/>); one that only runs by blackens it.</summary>
        void Beside(float dt)
        {
            if (beside.Count == 0)
            {
                return;
            }

            warmth.Clear();
            standing.Clear();

            for (var i = beside.Count - 1; i >= 0; i--)
            {
                var (cell, near, share) = beside[i];

                if (!cell.Lit || cell.Left <= 0)
                {
                    beside[i] = beside[beside.Count - 1];
                    beside.RemoveAt(beside.Count - 1);
                    continue;
                }

                if (!warmth.TryGetValue(near.Key, out var sum))
                {
                    standing.Add(near);
                }

                // Low fire over fallen leaves warms half as much as tall grass aflame.
                share *= Math.Min(1, cell.Flame / Math.Max(0.05f, cell.Much));
                warmth[near.Key] = (sum.sum + share, sum.hot + share * (0.2f + 0.8f * cell.Much));
            }

            foreach (var near in standing.ToArray())
            {
                var tree = Tree(near);
                var (sum, hot) = warmth[near.Key];

                if (!tree.Down && tree.Alight <= 0)
                {
                    Heat(tree, near, dt * hot / Math.Max(1, sum) * Matters.Of(tree.Wood).Catches / Timber.Takes(near.Kind, tree.Wood, near.Radius), near.Foot, 1);
                }
            }
        }

        /// <summary>A trunk takes some heat; enough of it, and it burns. A stem no fire feeds cools again.</summary>
        void Heat(TreeWounds tree, in TreeNear near, float heat, V3 from, float reach)
        {
            tree.Heat = Math.Max(0, tree.Heat - (float)(clock - tree.HeatAt) * 0.06f) + heat;
            tree.HeatAt = clock;
            Trees[near.Key] = tree;

            if (Matters.Lights(tree.Wood, tree.Heat, tree.State))
            {
                Light(tree, near.Foot);
                Say(Happening.What.TreeLit, near.Foot, new V3(0, 1, 0), near.Radius, near.Height, new Impact(ImpactKind.Fire, heat, from, new V3(0, 1, 0), reach), near.Key);
            }
        }

        /// <summary>Heat comes to whatever stands about a place.</summary>
        void Warm(V3 at, float reach, float heat)
        {
            var found = new List<TreeNear>();
            place.TreesNear(at, reach, found);
            Twigs(at, reach, heat);

            foreach (var near in found)
            {
                var tree = Tree(near);

                if (!tree.Down && tree.Alight <= 0)
                {
                    // A thick trunk warms slowly, one full of resin sooner.
                    Heat(tree, near, heat / (1 + (tree.Wood == Matter.Pine ? 3.5f : 8) * near.Radius), at, reach);
                }
            }
        }

        void Twigs(V3 at, float reach, float heat)
        {
            bushes.Clear();
            place.BushesNear(at, reach, bushes);

            foreach (var near in bushes.ToArray())
            {
                var bush = BushOf(near);

                if (bush.Alight > 0 || !bush.Stands)
                {
                    continue;
                }

                // Dry twigs close to the ground: they catch sooner than any trunk.
                bush.Heat = Math.Max(0, bush.Heat - (float)(clock - bush.HeatAt) * 0.10f) + heat * Math.Min(1, 2 - 2 * Shrubs.Gap(near, at) / reach);
                bush.HeatAt = clock;
                Bushes[near.Key] = bush;

                if (Matters.Lights(Matter.Bush, bush.Heat, bush.State))
                {
                    Light(bush, near.Foot);
                    Say(Happening.What.BushLit, near.Foot, new V3(0, 1, 0), near.Width, near.Height, new Impact(ImpactKind.Fire, heat, at, new V3(0, 1, 0), reach), near.Key);
                }
            }
        }

        float sparks;
        double clock;

        void Burn(float dt, float windX, float windZ, float rain)
        {
            if (Alight.Count == 0 && BushesAlight.Count == 0)
            {
                return;
            }

            sparks += dt;
            var jump = sparks >= 1;

            if (jump)
            {
                sparks = 0;
            }

            for (var i = BushesAlight.Count - 1; i >= 0; i--)
            {
                if (!Bushes.TryGetValue(BushesAlight[i], out var bush) || bush.Alight <= 0)
                {
                    BushesAlight.RemoveAt(i);
                    continue;
                }

                var (x, z) = bush.Form == BushForm.Uprooted ? (bush.Lies.X, bush.Lies.Z) : PlaceOf(bush.Key);
                var foot = new V3(x, Ground(x, z), z);

                if (Shrubs.Burn(bush, dt, rain, FireLasts))
                {
                    BushesAlight.RemoveAt(i);
                    bush.Day = day;
                    Mow(x, z, Matters.Of(Matter.Ash).Regrows);
                    Soil.Strike(new Impact(ImpactKind.Fire, 4, foot, new V3(0, -1, 0), Math.Max(0.6f, bush.Width * 0.5f)));
                    Say(Happening.What.BushBurnt, foot, new V3(0, 1, 0), bush.Width, bush.Height, new Impact(ImpactKind.Fire, 1, foot, new V3(0, 1, 0), 1), bush.Key);
                }
                else if (jump)
                {
                    // Its sparks and falling twigs light the grass under it, and what stands close beside it or down the wind.
                    Fire.Kindle(foot, bush.Width * 0.45f + 0.3f, 0.7f * (1 - rain));
                    Warm(new V3(x + windX * 0.25f, foot.Y, z + windZ * 0.25f), bush.Width * 0.5f + 0.9f, 0.5f * (1 - rain));
                }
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

                if (Timber.Burn(tree, dt, rain, tree.Height, (float)Math.Sqrt(windX * windX + windZ * windZ), FireClimbs, FireLasts))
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

        /// <summary>A bush's wounds, those it has or new ones (kept only if something comes of them).</summary>
        public BushWounds BushOf(in BushNear near)
        {
            if (!Bushes.TryGetValue(near.Key, out var bush))
            {
                bush = new BushWounds { Key = near.Key, Kind = near.Kind, Height = near.Height, Width = near.Width, Day = day };
            }

            return bush;
        }

        void Light(BushWounds bush, V3 foot)
        {
            if (bush.Alight > 0 || bush.Form == BushForm.Burnt || bush.Form == BushForm.Gone || BushesAlight.Count >= MostAlight)
            {
                return;
            }

            bush.Alight = Shrubs.BurnsFor(bush.Kind) * (bush.Form == BushForm.Stump ? 0.6f : 1);
            bush.Day = day;
            Bushes[bush.Key] = bush;
            BushesAlight.Add(bush.Key);
            Fire.Kindle(foot, bush.Width * 0.5f, 3);
        }

        /// <summary>The bushes in a force's way or within its reach: bowed, stripped, broken, cut, set alight, torn out by the roots.</summary>
        void Bushes_(ref Impact force)
        {
            if (force.Power <= 0 || force.Kind == ImpactKind.Weight)
            {
                return;
            }

            bushes.Clear();
            place.BushesNear(force.At, Math.Max(1, force.Radius) + 0.5f + force.Flies, bushes);

            if (bushes.Count == 0)
            {
                return;
            }

            var from = force.At;
            var way = new V3(force.Dir.X, 0, force.Dir.Z);
            bushes.Sort((a, b) => V3.Dot(a.Foot - from, way).CompareTo(V3.Dot(b.Foot - from, way)));

            foreach (var one in bushes.ToArray())
            {
                var near = one;
                var bush = BushOf(near);

                if (bush.Form == BushForm.Gone)
                {
                    continue;
                }

                if (bush.Form == BushForm.Uprooted)
                {
                    near.Foot = bush.Lies;
                    near.Height = near.Width * 0.6f;
                }

                var heart = near.Foot + new V3(0, near.Height * 0.45f, 0);

                if (!force.Passes(heart))
                {
                    continue;
                }

                var gap = Shrubs.Gap(near, force.Edged(heart));
                var share = force.Kind == ImpactKind.Cut ? (gap <= (force.Flies > 0 ? 0.05f : Math.Max(0.35f, force.Radius)) ? 1 : 0) : gap < 0.15f ? 1 : force.Fades(gap);

                if (share <= 0.02f)
                {
                    continue;
                }

                var by = force;
                var middle = near.Foot + new V3(0, near.Height * 0.4f, 0);

                if (force.Kind == ImpactKind.Blast && !force.Round)
                {
                    // A blast goes out from its middle: one that went off under it throws it up.
                    by.Dir = (middle - force.At).Length > 0.05f ? (middle - force.At).Normalized : new V3(0, 1, 0);
                }

                var answer = Shrubs.Strike(bush, by, share, near);

                if (!answer.Any && bush.State.Wet < 0.1f && bush.State.Frozen < 0.1f && bush.Hurt < 0.05f)
                {
                    continue;
                }

                bush.Day = day;
                Bushes[near.Key] = bush;

                if (answer.Now == BushForm.Uprooted && answer.Was != BushForm.Uprooted)
                {
                    // Thrown at some forty degrees: where that comes down.
                    var far = Math.Max(near.Width * 0.4f, answer.Thrown * answer.Thrown * 0.1f);
                    bush.Lies = near.Foot + bush.Way * far;
                    bush.Lies.Y = Ground(bush.Lies.X, bush.Lies.Z);
                }

                Happenings.Add(new Happening { Kind = Happening.What.BushStruck, At = middle, Dir = by.Dir, Radius = near.Width, Amount = answer.Bows, By = by.With(force.Power * share), Key = near.Key, Bush = answer });

                if (answer.Lights)
                {
                    Light(bush, near.Foot);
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

        /// <summary>The ground was dug: a bush at the edge of the pit sinks with it and leans over, one whose roots hang in the air slides in; a tree with a third of its roots bare goes over into it.</summary>
        internal void Undermined(V3 at, float radius)
        {
            // Where the ground is another now, water finds its way anew.
            Flow.Again(at.X, at.Z, radius * 1.75f);
            var near_ = new List<TreeNear>();
            place.TreesNear(at, radius + 1.5f, near_);

            foreach (var near in near_)
            {
                var (wide, deep) = Timber.Ball(near.Kind, near.Radius);
                var sum = 0f;
                var to = new V3(0, 0, 0);

                for (var k = 0; k < 16; k++)
                {
                    var far = wide * (k % 2 == 0 ? 0.45f : 0.85f);
                    var way = new V3((float)Math.Cos(k * Math.PI / 8), 0, (float)Math.Sin(k * Math.PI / 8));
                    float x = near.Foot.X + way.X * far, z = near.Foot.Z + way.Z * far;
                    var down = Math.Max(0, Math.Min(1, -Dug(x, z, Rocks.All.Count > 0 ? place.Land(x, z) : 0) / deep));
                    sum += down / 16;
                    to += way * down;
                }

                if (sum < 0.1f)
                {
                    continue;
                }

                var tree = Tree(near);
                var was = tree.Down;
                var answer = Timber.Undermine(tree, near.Kind, sum, to);

                if (answer.Falls || answer.Tilts > 0)
                {
                    Told(tree, near, answer, near.Foot, new Impact(ImpactKind.Weight, 1, at, to, radius), was);
                }
            }

            // A stone whose bed is gone from under it rolls in.
            stones.Clear();
            place.StonesNear(at, radius + 1, stones);

            foreach (var near in stones.ToArray())
            {
                if (near.Size > 6)
                {
                    continue;
                }

                var bare = 0;
                var to = new V3(0, 0, 0);

                for (var k = 0; k <= 8; k++)
                {
                    var way = k == 8 ? new V3(0, 0, 0) : new V3((float)Math.Cos(k * Math.PI / 4), 0, (float)Math.Sin(k * Math.PI / 4));
                    float x = near.At.X + way.X * near.Size * 0.33f, z = near.At.Z + way.Z * near.Size * 0.33f;
                    var hangs = near.Low - 0.03f - Ground(x, z);

                    if (hangs > 0 && Dug(x, z, Rocks.All.Count > 0 ? place.Land(x, z) : 0) < -0.05f)
                    {
                        bare += k == 8 ? 2 : 1;
                        to += way * hangs;
                    }
                }

                // A round one touches the ground with its middle only: it is let go as soon as that is gone, and lies down where it finds a hold.
                if (bare >= 2)
                {
                    to = to.Length > 0.02f ? to.Normalized * (bare >= 4 ? 0.8f : 0.35f) : new V3(0, -0.3f, 0);
                    Say(Happening.What.StoneMoved, near.At, to, near.Size, 0.5f, new Impact(ImpactKind.Weight, 1, at, to, radius), near.Key);
                }
            }

            bushes.Clear();
            place.BushesNear(at, radius, bushes);

            foreach (var near in bushes.ToArray())
            {
                var bush = BushOf(near);

                if (Settle(bush, near.Foot))
                {
                    bush.Day = day;
                    Bushes[near.Key] = bush;
                    Say(Happening.What.BushSlid, near.Foot, bush.Way, near.Width, bush.Leans, new Impact(ImpactKind.Weight, 1, at, bush.Way, radius), near.Key);
                }
            }
        }

        /// <summary>How deep the pit under a bush is (a ring of a third of its width and its middle), and what the bush does about it.</summary>
        bool Settle(BushWounds bush, V3 foot)
        {
            const int around = 12;
            var sum = 0f;
            var to = new V3(0, 0, 0);

            for (var k = 0; k <= around; k++)
            {
                var way = k == around ? new V3(0, 0, 0) : new V3((float)Math.Cos(k * Math.PI * 2 / around), 0, (float)Math.Sin(k * Math.PI * 2 / around));
                float x = foot.X + way.X * bush.Width * 0.3f, z = foot.Z + way.Z * bush.Width * 0.3f;
                var down = Math.Max(0, -Dug(x, z, Rocks.All.Count > 0 ? place.Land(x, z) : 0));
                sum += down;
                to += way * down;
            }

            var was = bush.Form;

            if (!Shrubs.Undermine(bush, sum / (around + 1), to))
            {
                return false;
            }

            if (bush.Form == BushForm.Uprooted && was != BushForm.Uprooted)
            {
                bush.Lies = foot + bush.Way * (bush.Width * 0.35f);
                bush.Lies.Y = Ground(bush.Lies.X, bush.Lies.Z);
            }

            return true;
        }

        /// <summary>Water, cold or a great wind over burning trees.</summary>
        int Douse(V3 at, float radius)
        {
            var n = 0;

            for (var i = BushesAlight.Count - 1; i >= 0; i--)
            {
                if (Bushes.TryGetValue(BushesAlight[i], out var bush))
                {
                    var (x, z) = bush.Form == BushForm.Uprooted ? (bush.Lies.X, bush.Lies.Z) : PlaceOf(bush.Key);

                    if ((x - at.X) * (x - at.X) + (z - at.Z) * (z - at.Z) <= radius * radius)
                    {
                        bush.Alight = 0;
                        bush.Heat = 0;
                        // What is half burnt has no leaf left to save.
                        bush.Form = bush.State.Burnt > 0.55f && bush.Stands ? BushForm.Burnt : bush.Form;
                        BushesAlight.RemoveAt(i);
                        n++;
                    }
                }
            }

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

        /// <summary>The tree that has just come down: it does not strike its own stump.</summary>
        long fallen;

        void Trees_(ref Impact force)
        {
            if (force.Kind == ImpactKind.Weight)
            {
                return;
            }

            trees.Clear();
            var high = force.At.Y - Ground(force.At.X, force.At.Z);
            // Up in the crowns limbs reach far from their foot.
            place.TreesNear(force.At + force.Dir * (force.Flies * 0.5f), Math.Max(1, force.Radius) + force.Flies * 0.5f + (high > 1.6f ? 8 : 2.5f), trees);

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

                if (tree.Uprooted || near.Key == fallen)
                {
                    continue;
                }

                var was = tree.Down;
                var state = Soil.StateAt(near.Foot.X, near.Foot.Z, out _);
                var answer = Timber.Hit(tree, near, force, high, (state.Frozen > 0.5f ? 3 : 1) * (1 - 0.4f * Math.Max(wet, state.Wet)));
                var height = answer.Height > 0 || tree.Uprooted ? answer.Height : Math.Max(0.12f, Math.Min(near.Height * 0.9f, force.At.Y - near.Foot.Y));
                var at = near.Foot + new V3(0, height, 0);
                Told(tree, near, answer, at, force, was);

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

        /// <summary>What came of a tree that was struck: remembered, and told to the engine.</summary>
        void Told(TreeWounds tree, in TreeNear near, in TreeAnswer answer, V3 at, Impact by, bool was)
        {
            if (tree.Notches.Count > 0 || tree.Down || tree.State.Burnt > 0.05f || tree.State.Frozen > 0.2f || tree.Leaves < 0.95f || tree.LimbsGone.Count > 0 || tree.Split > 0 || tree.RootsHurt > 0.1f || tree.Tilt > 0 || tree.Bruised.Count > 0)
            {
                tree.Day = day;
                Trees[near.Key] = tree;
            }

            if (answer.Bough)
            {
                // Out on a limb: there it is seen, not at the trunk.
                at = by.At;
            }

            if (answer.Shaken > 0.05f)
            {
                Say(Happening.What.TreeShook, at, by.Dir, near.Radius, answer.Shaken, by, near.Key);
            }

            if (tree.LimbsGone.Count > answer.First)
            {
                Say(Happening.What.TreeLimbs, at, by.Dir, near.Radius, answer.Thrown, by, near.Key, answer.First);
            }

            if (answer.Falls)
            {
                Say(Happening.What.TreeFell, at, answer.Fell, answer.Thick > 0 ? answer.Thick : near.Radius, near.Height - tree.Stump, by, near.Key);

                if (tree.Uprooted)
                {
                    // Its roots bring their ball of earth with them.
                    var (wide, deep) = Timber.Ball(near.Kind, near.Radius);

                    if (!Beds.EarthOf(Soil.MatterAt(near.Foot.X, near.Foot.Z)).Rock)
                    {
                        var hole = Soil.Pit(near.Foot, wide * 0.8f, Math.Min(1.1f, deep * 0.9f), (int)(near.Key & 255));
                        hole.At = new V3(near.Foot.X, Ground(near.Foot.X, near.Foot.Z), near.Foot.Z);
                        Say(Happening.What.Dug, hole.At, answer.Fell, hole.Radius, hole.Depth, new Impact(ImpactKind.Blow, by.Power, near.Foot, answer.Fell, wide), 0, 0, hole.Top);
                        Undermined(hole.At, hole.Radius + 0.4f);
                    }
                }
            }
            else if (answer.Split > 0)
            {
                Say(Happening.What.TreeSplit, at, tree.SplitWay, near.Radius, answer.Split, by, near.Key);
            }
            else if (answer.Notched > 0.02f)
            {
                Say(Happening.What.TreeNotched, at, by.Dir, answer.Thick > 0 ? answer.Thick : near.Radius, answer.Notched, by, near.Key);
            }

            if (answer.Tilts > 0)
            {
                Say(Happening.What.TreeLeans, near.Foot, tree.Fell, near.Radius, answer.Tilts, by, near.Key);
            }

            if (answer.Lights)
            {
                Say(Happening.What.TreeLit, at, by.Dir, near.Radius, near.Height, by, near.Key);
                Light(tree, near.Foot);
            }
        }

        /// <summary>A stone that strikes with its own weight does not strike itself.</summary>
        public long Spared;

        void Stones_(ref Impact force)
        {
            if (force.Power <= 0 || force.Kind == ImpactKind.Weight)
            {
                return;
            }

            stones.Clear();
            place.StonesNear(force.At, Math.Max(1, force.Radius) + 1 + force.Flies, stones);

            foreach (var near in stones.ToArray())
            {
                if (near.Key == Spared && Spared != 0 || !force.Passes(near.At))
                {
                    continue;
                }

                var from = force.Edged(near.At);
                var to = near.At - from;
                var gap = Math.Max(0, to.Length - near.Size * 0.5f);
                var share = force.Flies > 0 ? (gap < 0.05f ? 1 : 0) : gap < 0.25f ? 1 : force.Fades(gap);

                if (share <= 0.03f)
                {
                    continue;
                }

                if (!Stones.TryGetValue(near.Key, out var stone))
                {
                    stone = new StoneWounds { Key = near.Key, Size = near.Size };
                }

                var by = force.With(force.Power * share);
                by.At = from;
                by.Flies = 0;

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
                    Say(Happening.What.StoneSplit, from, answer.Leaves.Length > 0.1f ? answer.Leaves : by.Dir, near.Size, by.Power, by, near.Key, answer.Pieces);
                }
                else if (answer.Moves)
                {
                    Say(Happening.What.StoneMoved, near.At, answer.Leaves, near.Size, answer.Leaves.Length, by, near.Key);
                }
                else if (answer.Cracks)
                {
                    Say(Happening.What.StoneCracked, from, by.Dir, near.Size, stone.Cracked, by, near.Key);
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

                    if (fuel.Matter == Matter.Bush)
                    {
                        // The bush answers for itself; under it grows grass.
                        fuel.Matter = Matter.Grass;
                        fuel.Much *= 0.5f;
                    }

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

        /// <summary>
        /// A blade goes through the air over a place: what grows higher than it flies is mown, and nothing else is touched. Returns how many metres of it.
        /// </summary>
        /// <param name="edge">The line of its edge, and half its length.</param>
        public int Sweep(V3 from, V3 to, V3 edge, float half, Impact by)
        {
            var way = to - from;
            var length = (float)Math.Sqrt(way.X * way.X + way.Z * way.Z);

            if (length < 0.05f)
            {
                return 0;
            }

            var middle = (from + to) * 0.5f;
            var reach = length * 0.5f + half + 0.7f;
            var across = way.X * edge.Z - way.Z * edge.X;
            var gone = 0;

            for (var z = (float)Math.Floor(middle.Z - reach) + 0.5f; z <= middle.Z + reach; z++)
            {
                for (var x = (float)Math.Floor(middle.X - reach) + 0.5f; x <= middle.X + reach; x++)
                {
                    float dx = x - from.X, dz = z - from.Z, high;

                    if (Math.Abs(across) < 0.25f * length)
                    {
                        // On its edge it cuts a line.
                        var t = (dx * way.X + dz * way.Z) / (length * length);
                        var off = Math.Abs(dx * way.Z - dz * way.X) / length;

                        if (t < 0 || t > 1 || off > 0.5f)
                        {
                            continue;
                        }

                        high = from.Y + way.Y * t - Math.Abs(edge.Y) * half;
                    }
                    else
                    {
                        var t = (dx * edge.Z - dz * edge.X) / across;
                        var u = (way.X * dz - way.Z * dx) / across;

                        if (t < 0 || t > 1 || Math.Abs(u) > half)
                        {
                            continue;
                        }

                        high = from.Y + way.Y * t + edge.Y * u;
                    }

                    if (!Grows(x, z))
                    {
                        continue;
                    }

                    var fuel = place.Growth(x, z);
                    high -= Ground(x, z);

                    if (fuel.Much < 0.05f || high < -0.6f || high > (fuel.Matter == Matter.Reeds ? 1.9f : 0.5f))
                    {
                        continue;
                    }

                    Mow(x, z, Matters.Of(fuel.Matter == Matter.Bush ? Matter.Grass : fuel.Matter).Regrows);
                    gone++;
                }
            }

            if (gone > 0)
            {
                Say(Happening.What.GrassGone, middle, way.Normalized, Math.Max(0.6f, half), gone, by);
            }

            return gone;
        }

        void Ground_(Impact force)
        {
            var land = place.Land(force.At.X, force.At.Z);
            var floor = land + Soil.Height(force.At.X, force.At.Z);
            var high = force.At.Y - floor;
            var stream = place.Stream(force.At.X, force.At.Z, Banks);
            // The gravel beside a river lies within its bed too, and is dry; beyond the bed it is water wherever the land is lower than its face.
            var river = stream != null && (land < stream.Value - 0.02f || floor < stream.Value + 0.03f && place.Stream(force.At.X, force.At.Z, 0) != null);
            var pool = river ? stream : Flow.FaceAt(force.At.X, force.At.Z, 0.05f);

            // It has to come near the ground to touch it, or near the water's face, however deep the bed is under that.
            if (Math.Min(high, force.At.Y - (pool ?? floor)) > Math.Max(0.6f, force.Radius * 0.8f))
            {
                return;
            }

            if (river)
            {
                Stream_(force, stream.Value);

                return;
            }

            if (pool is float face)
            {
                if (!Pool_(force, new V3(force.At.X, face, force.At.Z)))
                {
                    return;
                }
            }
            // From the bank the cold goes out over the water too, and fire thaws the ice that lies by it.
            else if (force.Kind == ImpactKind.Cold && Shore(force.At, Spread(force)) is V3 shore)
            {
                Ice.Freeze(new V3(force.At.X, shore.Y, force.At.Z), Spread(force), Skin(force, shore), 0.35f, Water);
                Say(Happening.What.WaterFroze, shore, new V3(0, 1, 0), Spread(force) * 0.5f, Ice.At(shore.X, shore.Z), force);
            }
            else if (force.Kind == ImpactKind.Fire)
            {
                Ice.Thin(force.At, force.Radius, Melts * force.Power);
            }
            else if (force.Kind == ImpactKind.Blast)
            {
                Icy(force, force.At);
            }

            if (force.Kind == ImpactKind.Water && force.RunsOn)
            {
                Soil.Splashed(force.At, force.Radius);
            }
            else if (force.Kind == ImpactKind.Water)
            {
                // A bucket or two for each unit of its strength, in the time the jet is seen: it runs off and soaks in, and leaves no pond.
                Flow.Springs.Add(new Flow.Spring { At = force.At, Way = force.Dir, Radius = Math.Max(0.4f, Math.Min(1.2f, force.Radius * 0.3f)), Litres = 15 * force.Power, Left = 0.7f, Speed = 2.5f });
            }

            var reaches = force.Power * Math.Max(0.15f, 1 - Math.Max(0, high) / Math.Max(1.2f, force.Radius * 1.6f));
            var top = Soil.MatterAt(force.At.X, force.At.Z);

            if ((top == Matter.RockLight || top == Matter.RockDark) && Soil.Height(force.At.X, force.At.Z) > -0.3f && force.Kind != ImpactKind.Weight && Matters.Of(top).Share(force.Kind) > 0)
            {
                Rock_(force.With(reaches), top, high);

                return;
            }

            if (force.Kind == ImpactKind.Fire && caught > 2)
            {
                Soil.Scorch(force.At, force.Radius, 0.35f);

                return;
            }

            var hole = Soil.Strike(new Impact(force.Kind, reaches, new V3(force.At.X, land, force.At.Z), force.Dir, force.Radius) { Edge = force.Edge }, (int)(force.At.X * 7 + force.At.Z * 13));
            hole.At = new V3(force.At.X, Ground(force.At.X, force.At.Z), force.At.Z);

            if (!hole.Any || force.Kind == ImpactKind.Weight)
            {
                return;
            }

            Say(force.Kind == ImpactKind.Cut ? Happening.What.Cut : Happening.What.Dug, hole.At, force.Dir, hole.Radius, hole.Depth, force, 0, 0, hole.Top);
            Undermined(hole.At, hole.Radius + 0.4f);

            // Nothing grows on thrown earth for a while, nor where a blade has taken the turf off.
            if (force.Kind != ImpactKind.Cut || hole.Volume > 0.05f)
            {
                for (var z = (float)Math.Floor(hole.At.Z - hole.Radius) + 0.5f; z <= hole.At.Z + hole.Radius; z++)
                {
                    for (var x = (float)Math.Floor(hole.At.X - hole.Radius) + 0.5f; x <= hole.At.X + hole.Radius; x++)
                    {
                        if ((x - hole.At.X) * (x - hole.At.X) + (z - hole.At.Z) * (z - hole.At.Z) <= hole.Radius * hole.Radius * 1.1f && (force.Kind != ImpactKind.Cut || Soil.Height(x, z) < -0.04f))
                        {
                            Mow(x, z, 4 + hole.Depth * 8);
                        }
                    }
                }
            }

        }

        /// <summary>Metres of ice that a unit of a fire's strength melts.</summary>
        const float Melts = 0.009f;

        /// <summary>A force upon water that stands or runs where it was led. Returns whether the ground under it feels the force too.</summary>
        bool Pool_(Impact force, V3 at)
        {
            var wide = Math.Max(0.5f, force.Radius);

            switch (force.Kind)
            {
                case ImpactKind.Fire:
                case ImpactKind.Lightning:
                    if (Icy(force, at) is Ice.Break shell && shell.Any && !shell.Through)
                    {
                        return false;
                    }

                    Flow.Take(at, wide, Math.Min(0.8f, force.Power * 0.03f));
                    Say(Happening.What.Steam, at, new V3(0, 1, 0), wide, force.Power, force);

                    return false;
                case ImpactKind.Cold:
                    var thick = Ice.Freeze(at, Spread(force), Skin(force, at), 0.35f, Water);
                    Say(Happening.What.WaterFroze, at, new V3(0, 1, 0), Spread(force), thick, force);

                    return true;
                case ImpactKind.Weight:
                    return Ice.At(at.X, at.Z) <= 0 || Trod(at, force.Power * 100) == Ice.Tread.Breaks;
                case ImpactKind.Wind:
                    Icy(force, at);

                    return false;
                default:
                {
                    var broke = Icy(force, at);

                    if (broke.Any && !broke.Through)
                    {
                        return false;
                    }

                    Say(Happening.What.Splash, at, new V3(0, 1, 0), wide, force.Power, force);

                    if (force.Kind == ImpactKind.Blast || force.Kind == ImpactKind.Blow)
                    {
                        // What is thrown up comes down again, wider.
                        var up = Flow.Take(at, wide * 0.8f, force.Kind == ImpactKind.Blast ? 0.55f : 0.3f);

                        if (up > 1)
                        {
                            Flow.Springs.Add(new Flow.Spring { At = at, Way = new V3(0, -1, 0), Radius = wide * 1.1f, Litres = up * 0.92f, Left = 0.45f, Wait = 0.15f });
                            Soil.Splashed(at, wide * 1.4f);
                        }
                    }

                    return true;
                }
            }
        }

        /// <summary>A force upon the ice at a place: it breaks, or cracks, and is told of.</summary>
        Ice.Break Icy(Impact force, V3 at)
        {
            if (force.Kind == ImpactKind.Fire)
            {
                var was = Ice.At(at.X, at.Z);
                Ice.Thin(at, force.Radius, Melts * force.Power);

                return new Ice.Break { Any = was > 0, Thick = was, Through = was > 0 && Ice.At(at.X, at.Z) <= 0 };
            }

            var broke = Ice.Struck(force, at, Soil.Scores(force), (int)(at.X * 7 + at.Z * 13) + day);

            if (broke.Any && (broke.Through || force.Kind != ImpactKind.Water && force.Kind != ImpactKind.Wind))
            {
                Say(broke.Through ? Happening.What.IceBroke : Happening.What.IceCracked, at, new V3(0, 1, 0), Math.Max(0.4f, broke.Radius), broke.Through ? broke.Thick : broke.Bite, force, 0, broke.Pieces);
            }

            return broke;
        }

        /// <summary>Somebody sets a foot on the ice.</summary>
        /// <param name="kilograms">Their weight and what the step adds: ×1.2 at a walk, ×1.6 at a run, ×3 in landing.</param>
        public Ice.Tread Trod(V3 at, float kilograms)
        {
            var how = Ice.Trod(at, kilograms, out var broke, (int)(at.X * 11 + at.Z * 5 + clock * 3));

            if (how == Ice.Tread.Breaks || how == Ice.Tread.Creaks)
            {
                Say(how == Ice.Tread.Breaks ? Happening.What.IceBroke : Happening.What.IceCracked, at, new V3(0, 1, 0), Math.Max(0.3f, broke.Radius), broke.Thick, new Impact(ImpactKind.Weight, kilograms / 100, at, new V3(0, -1, 0), 0.3f), 0, broke.Pieces);
            }

            return how;
        }

        /// <summary>The way out of the land at a place.</summary>
        V3 OutOf(float x, float z)
        {
            const float d = 0.6f;

            return new V3(place.Land(x - d, z) - place.Land(x + d, z), 2 * d, place.Land(x, z - d) - place.Land(x, z + d)).Normalized;
        }

        /// <summary>Bare rock is not dug: it cracks, then pieces come off it, inward from the face of the wall.</summary>
        void Rock_(Impact force, Matter rock, float high)
        {
            var out_ = OutOf(force.At.X, force.At.Z);
            // What went off over it reaches the nearest of the wall.
            var at = high > 0.02f ? force.At - out_ * (high * out_.Y) : force.At;
            var chip = Rocks.Strike(force, at, out_, rock, day);

            if (chip == null)
            {
                return;
            }

            Soil.Mark(at.X, at.Z, chip.Reach);
            Flow.Again(at.X, at.Z, chip.Reach);
            Say(chip.Broken ? Happening.What.RockBroke : Happening.What.RockCracked, at, out_, chip.Radius, chip.Broken ? chip.Depth : chip.Crack(at), force, 0, 0, rock);

            if (force.Kind == ImpactKind.Lightning)
            {
                Soil.Strike(new Impact(ImpactKind.Fire, force.Power, at, force.Dir, Math.Max(0.8f, chip.Radius * 1.8f)));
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
                    var thick = Ice.Freeze(at, Spread(force), Skin(force, at), 0.35f, Water);
                    Say(Happening.What.WaterFroze, at, new V3(0, 1, 0), Spread(force), thick, force);

                    break;
                }
                case ImpactKind.Weight when Ice.At(at.X, at.Z) > 0:
                    Trod(at, force.Power * 100);
                    break;
                case ImpactKind.Wind:
                    Icy(force, at);
                    break;
                default:
                {
                    // Ice takes the first of it; what goes through strikes the water.
                    var broke = Icy(force, at);

                    if (broke.Any && !broke.Through)
                    {
                        break;
                    }

                    Say(force.Kind == ImpactKind.Fire || force.Kind == ImpactKind.Lightning ? Happening.What.Steam : Happening.What.Splash, at, new V3(0, 1, 0), Math.Max(0.5f, force.Radius), force.Power, force);

                    if (force.Kind == ImpactKind.Blast || force.Kind == ImpactKind.Blow)
                    {
                        // By a bank it comes down on the bank.
                        var wide = Math.Max(0.5f, force.Radius) * 1.7f;

                        for (var k = 0; k < 8; k++)
                        {
                            if (Ground(at.X + wide * (float)Math.Cos(k * 0.7854), at.Z + wide * (float)Math.Sin(k * 0.7854)) > level + 0.05f)
                            {
                                Soil.Splashed(at, wide);

                                break;
                            }
                        }
                    }

                    break;
                }
            }
        }

        /// <summary>The nearest open water within reach of a place on dry land, or null.</summary>
        V3? Shore(V3 at, float reach)
        {
            if (place.Stream(at.X, at.Z, reach) == null && !Flow.Near(at.X, at.Z, reach))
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
        /// <summary>1.4 cm for each unit of its strength on standing water, and of a great cold three more for each unit over fourteen: that goes down into the water, not only over it. A current takes some of it away.</summary>
        float Skin(Impact force, V3 at) => (0.014f * force.Power + 0.03f * Math.Max(0, force.Power - 14)) * (Flow.DeepAt(at.X, at.Z) > 0.03f ? 1 : place.Current(at.X, at.Z).chill);

        /// <summary>How far over its bed's edge a stream's face is drawn (Shapes.River, and a pool's in MountainScene): wherever the land there is lower than it, it is seen under water.</summary>
        const float Banks = 2.4f;

        /// <summary>The height of the water's face at a place: a stream's, or a puddle's; null where there is none (a hand's breadth into the bank there still is).</summary>
        public float? Water(float x, float z)
        {
            var stream = place.Stream(x, z, Banks);

            if (stream != null)
            {
                var land = place.Land(x, z);

                if (land < stream.Value - 0.02f || land < stream.Value + 0.15f && place.Stream(x, z, 0.35f) != null)
                {
                    return stream;
                }
            }

            return Flow.FaceNear(x, z, 0.03f);
        }

        /// <summary>The height of the water's face at a place and which way it runs; null on dry land.</summary>
        (float face, float east, float north)? Currents(float x, float z)
        {
            var stream = place.Stream(x, z, 0);

            if (stream != null && place.Land(x, z) < stream.Value - 0.02f)
            {
                var (east, north, _) = place.Current(x, z);

                return (stream.Value, east, north);
            }

            if (!(Flow.FaceAt(x, z, 0.03f) is float face))
            {
                return null;
            }

            var (vx, vz) = Flow.SpeedAt(x, z);

            return (face, vx, vz);
        }

        bool Runs(float x, float z)
        {
            if (!(Currents(x, z) is (float _, float east, float north)))
            {
                return false;
            }

            return east * east + north * north > 0.04f;
        }

        /// <summary>How many metres of grass the fire that is thrown now has lit.</summary>
        int caught;

        void Fires_(Impact force)
        {
            switch (force.Kind)
            {
                case ImpactKind.Fire:
                    caught = force.At.Y - Ground(force.At.X, force.At.Z) < Math.Max(1.2f, force.Radius) ? Fire.Kindle(force.At, Math.Max(0.8f, force.Radius), force.Power * 1.2f) : 0;
                    break;
                case ImpactKind.Lightning:
                    Fire.Kindle(force.At, 1.3f, 2 + force.Power);
                    break;
                case ImpactKind.Water:
                case ImpactKind.Cold:
                {
                    var wide = Math.Max(1, force.Radius * 1.2f);
                    var out_ = Fire.Quench(force.At, wide) + Douse(force.At, wide) + Smoulders.RemoveAll(one => (one.At.X - force.At.X) * (one.At.X - force.At.X) + (one.At.Z - force.At.Z) * (one.At.Z - force.At.Z) < wide * wide);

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

        /// <summary>A tree has struck the ground along its length: it dents it, treads the grass, knocks stones, and takes limbs off its neighbours or breaks the thin ones.</summary>
        /// <param name="key">The tree itself: it does not strike its own stump.</param>
        public void Landed(V3 foot, V3 way, float length, float radius, float speed, Matter wood, long key = 0)
        {
            fallen = key;
            var tons = Matters.Of(wood).Density * (float)Math.PI * radius * radius * length * 0.5f / 1000;

            for (var s = length * 0.25f; s <= length; s += Math.Max(1.5f, length / 6))
            {
                var at = foot + way * s;
                at.Y = Ground(at.X, at.Z);
                Strike(new Impact(ImpactKind.Blow, Math.Min(60, tons * speed * 0.16f * s / length), at, new V3(0, -1, 0), Math.Max(0.6f, radius * 3)));
            }

            // What stands in its way, as high as it swept past.
            var beside = new List<TreeNear>();
            place.TreesNear(foot + way * (length * 0.55f), length * 0.5f, beside);

            foreach (var near in beside)
            {
                var to = near.Foot - foot;
                var along = V3.Dot(new V3(to.X, 0, to.Z), way);
                var off = new V3(to.X, 0, to.Z) - way * along;

                if (near.Key == key || along < 1 || along > length || off.Length > near.Radius + radius + 1.2f)
                {
                    continue;
                }

                var tree = Tree(near);
                var was = tree.Down;
                var high = Math.Min(near.Height * 0.8f, Math.Max(1.5f, along * 0.6f));
                var by = new Impact(ImpactKind.Blow, Math.Min(60, tons * speed * 0.35f * along / length), new V3(near.Foot.X, near.Foot.Y + high, near.Foot.Z) - off * 0.3f, way, 1.4f);
                var answer = Timber.Brushed(tree, near, by, high);
                Told(tree, near, answer, near.Foot + new V3(0, Math.Max(answer.Height, 0.1f), 0), by, was);
            }

            fallen = 0;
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
            Beside(dt);
            Burn(dt, windX, windZ, rain);
            Flow.Live(dt, rain, Warmth(Eye.Y), Eye.X, Eye.Z, Reach);
            Soaks(dt);

            if (Ice.Floes.Count > 0)
            {
                Ice.Drift(dt, Currents);
            }

            for (var i = Smoulders.Count - 1; i >= 0; i--)
            {
                Smoulders[i].Left -= dt * (1 + rain * 5);

                if (Smoulders[i].Left <= 0)
                {
                    Smoulders[i] = Smoulders[Smoulders.Count - 1];
                    Smoulders.RemoveAt(Smoulders.Count - 1);
                }
            }

            slow += hours;

            if (slow < 0.05f)
            {
                return;
            }

            Soil.Live(slow, rain, frost);

            Rains(rain);
            Flow.Looks();
            Flow.Ages(slow, rain, Warmth(Eye.Y));
            Standing();
            Ice.Live(slow, Warmth, rain, Runs);

            foreach (var tree in Trees.Values)
            {
                tree.State.Wet = Math.Max(0, tree.State.Wet - slow * 0.08f);
                tree.State.Frozen = Math.Max(0, tree.State.Frozen - (frost > 0.05f ? 0 : slow * 0.25f));
                tree.Leaves = Math.Min(1, tree.Leaves + slow / 24 / Matters.Of(Matter.Leaves).Regrows);
            }

            foreach (var bush in Bushes.Values)
            {
                bush.State.Wet = Math.Max(0, bush.State.Wet - slow * 0.5f);
                bush.State.Frozen = Math.Max(0, bush.State.Frozen - (frost > 0.05f ? 0 : slow * 0.5f));
                bush.Leaves = bush.Stands ? Math.Min(1, bush.Leaves + slow / 24 / 8) : bush.Leaves;

                if (bush.Sunk > 0)
                {
                    // The pit under it closes, and it stands up again.
                    var (x, z) = PlaceOf(bush.Key);
                    Settle(bush, new V3(x, place.Land(x, z), z));
                }
            }

            foreach (var stone in Stones.Values)
            {
                stone.State.Wet = Math.Max(0, stone.State.Wet - slow * 0.3f);
                stone.State.Frozen = Math.Max(0, stone.State.Frozen - (frost > 0.05f ? 0 : slow * 0.25f));
            }

            slow = 0;
        }

        /// <summary>Rain gathers in what was dug: the squares with a hollow near the eye come under the water's reckoning, a few at a time.</summary>
        void Rains(float rain)
        {
            if (rain < 0.05f || Flow.Sheets.Count > 40)
            {
                return;
            }

            var left = 4;

            foreach (var square in Soil.Squares.Values)
            {
                float x = Soil.CornerOf(square.X) + Soil.Side / 2, z = Soil.CornerOf(square.Z) + Soil.Side / 2;

                if (Flow.Of(square.X, square.Z) != null || Math.Abs(x - Eye.X) > Math.Min(70, Reach) || Math.Abs(z - Eye.Z) > Math.Min(70, Reach) || !Array.Exists(square.Height, h => h < -0.15f))
                {
                    continue;
                }

                Flow.Opens(square.X, square.Z);

                if (--left <= 0)
                {
                    return;
                }
            }
        }

        float soaked;

        /// <summary>The ground is wet where water lies or runs; four times a second.</summary>
        void Soaks(float dt)
        {
            soaked += dt;

            if (soaked < 0.25f || Flow.Sheets.Count == 0)
            {
                return;
            }

            soaked = 0;

            foreach (var sheet in Flow.Sheets.Values)
            {
                if (sheet.Any && sheet.Runs)
                {
                    Soil.Soaks(sheet);
                }
            }
        }

        /// <summary>In the frost standing water skins over by itself; and where the water under it has gone, the ice comes down.</summary>
        void Standing()
        {
            if (Ice.Sheets.Count > 0 && Flow.Sheets.Count > 0)
            {
                Ice.Sinks((key, k) => Flow.Sheets.TryGetValue(key, out var sheet) && float.IsNaN(sheet.River[k]) ? sheet.Ground[k] + Math.Max(sheet.Deep[k], 0.01f) : (float?)null);
            }

            foreach (var sheet in Flow.Sheets.Values)
            {
                if (sheet.Any && sheet.Fast < 0.02f && Warmth(sheet.Ground[0]) < 0)
                {
                    Ice.Skins(sheet.X, sheet.Z, 0.006f, k => float.IsNaN(sheet.River[k]) && sheet.Deep[k] > 0.02f ? sheet.Ground[k] + sheet.Deep[k] : (float?)null);
                }
            }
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

            foreach (var bush in Bushes)
            {
                var (x, z) = PlaceOf(bush.Key);

                if (day - bush.Value.Day > Shrubs.Days(bush.Value.Form) && bush.Value.Sunk < 0.05f && !seen(x, z))
                {
                    gone.Add(bush.Key);
                }
            }

            foreach (var key in gone)
            {
                Bushes.Remove(key);
            }

            count += gone.Count;
            gone.Clear();

            foreach (var chip in Rocks.Forget(day, seen))
            {
                Soil.Mark(chip.At.X, chip.At.Z, chip.Reach);
            }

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
                    text.Append(';').Append(string.Join(",", N(n.Height), N(n.Share), N(n.Dir.X), N(n.Dir.Y), N(n.Dir.Z), N(n.Plane.X), N(n.Plane.Y), N(n.Plane.Z), n.Torn ? 1 : 0));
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

            text.Append(Flow.Save().Replace('\n', '|'));
            text.Append('\n').Append(Rocks.Save()).Append('\n');
            kept = 0;

            foreach (var b in Bushes.Values)
            {
                if (kept++ < MostRemembered)
                {
                    text.Append(string.Join(";", b.Key, b.Kind, N(b.Height), N(b.Width), (int)b.Form, N(b.State.Burnt), N(b.Leaves), N(b.Hurt), N(b.Way.X), N(b.Way.Z), N(b.Cut), N(b.Plane.X), N(b.Plane.Y), N(b.Plane.Z),
                        N(b.Leans), N(b.Sunk), b.Flat ? 1 : 0, N(b.Lies.X), N(b.Lies.Y), N(b.Lies.Z), b.Day)).Append('|');
                }
            }

            text.Append('\n');
            kept = 0;

            foreach (var t in Trees.Values)
            {
                if (kept++ >= MostRemembered || t.LimbsGone.Count == 0 && t.Split <= 0 && !t.Uprooted && t.Tilt <= 0 && t.FireHigh <= 0)
                {
                    continue;
                }

                text.Append(string.Join(";", t.Key, t.Kind, N(t.Split), N(t.SplitWay.X), N(t.SplitWay.Z), (t.Halves ? 1 : 0) + (t.Seared ? 2 : 0), t.Uprooted ? 1 : 0, N(t.RootsHurt), N(t.Tilt), N(t.FireLow), N(t.FireHigh), N(t.CrownBase), N(t.SplitFrom)));

                foreach (var gone in t.LimbsGone)
                {
                    text.Append(';').Append(gone.Number).Append(',').Append(N(gone.From)).Append(',').Append(gone.Clean ? 1 : 0);
                }

                text.Append('|');
            }

            return text.ToString();
        }

        /// <summary>Reads a save back; a spoilt one leaves the world whole and untouched.</summary>
        public void Load(string saved)
        {
            Trees.Clear();
            Stones.Clear();
            Bushes.Clear();
            Bare.Clear();
            Flow.Clear();
            Rocks.Clear();
            Ice.Clear();
            Alight.Clear();
            BushesAlight.Clear();
            Fire.Clear();
            beside.Clear();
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
                        t.Notches.Add(new Notch { Height = F(n[0]), Share = F(n[1]), Dir = new V3(F(n[2]), F(n[3]), F(n[4])), Plane = new V3(F(n[5]), F(n[6]), F(n[7])), Torn = n.Length > 8 && n[8] == "1" });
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

                // Saves from before rock could be broken have no such line.
                Rocks.Load(lines.Length > 6 ? lines[6] : "");

                foreach (var chip in Rocks.All)
                {
                    Soil.Mark(chip.At.X, chip.At.Z, chip.Reach);
                }

                // The water last: it asks how the ground lies now. (Of saves with round puddles nothing is read: the rain fills them again.)
                Flow.Load(lines[5].Replace('|', '\n'));

                foreach (var one in (lines.Length > 7 ? lines[7] : "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var v = one.Split(';');
                    var b = new BushWounds
                    {
                        Key = long.Parse(v[0]), Kind = v[1], Height = F(v[2]), Width = F(v[3]), Form = (BushForm)int.Parse(v[4]), Leaves = F(v[6]), Hurt = F(v[7]), Way = new V3(F(v[8]), 0, F(v[9])), Cut = F(v[10]),
                        Plane = new V3(F(v[11]), F(v[12]), F(v[13])), Leans = F(v[14]), Sunk = F(v[15]), Flat = v[16] == "1", Lies = new V3(F(v[17]), F(v[18]), F(v[19])), Day = int.Parse(v[20]),
                    };
                    b.State.Burnt = F(v[5]);
                    Bushes[b.Key] = b;
                }

                foreach (var one in (lines.Length > 8 ? lines[8] : "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var v = one.Split(';');

                    if (!Trees.TryGetValue(long.Parse(v[0]), out var t))
                    {
                        continue;
                    }

                    (t.Kind, t.Split, t.SplitWay, t.Halves, t.Uprooted) = (v[1], F(v[2]), new V3(F(v[3]), 0, F(v[4])), (int.Parse(v[5]) & 1) > 0, v[6] == "1");
                    t.Seared = (int.Parse(v[5]) & 2) > 0;
                    (t.RootsHurt, t.Tilt, t.FireLow, t.FireHigh, t.CrownBase, t.SplitFrom) = (F(v[7]), F(v[8]), F(v[9]), F(v[10]), F(v[11]), F(v[12]));

                    for (var i = 13; i < v.Length; i++)
                    {
                        var n = v[i].Split(',');
                        t.LimbsGone.Add(new BoughGone { Number = int.Parse(n[0]), From = F(n[1]), Clean = n[2] == "1" });
                    }
                }
            }
            catch (Exception)
            {
                Rocks.Clear();
                Bushes.Clear();
                Trees.Clear();
                Stones.Clear();
                Bare.Clear();
                Flow.Clear();
                Soil.Load("");
            }
        }
    }
}
