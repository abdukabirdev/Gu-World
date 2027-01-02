using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;

/// <summary>
/// The living world: forces, soil, trees, stones, fire and water, each by its passport, and the chains
/// between them. `living` on the command line runs these alone.
/// </summary>
static partial class Program
{
    static readonly V3 Down = new V3(0, -1, 0);

    /// <summary>A meadow with a grove, a few stones and a brook along z = 40.</summary>
    sealed class Meadow : ILivingPlace
    {
        public readonly List<TreeNear> Grove = new List<TreeNear>();
        public readonly List<StoneNear> Rocks = new List<StoneNear>();
        public readonly List<BushNear> Hedge = new List<BushNear>();
        public Func<float, float, float> Shape = (x, z) => 100;
        public Func<float, float, Fuel> Grass = (x, z) => new Fuel { Matter = Matter.Grass, Much = 0.8f, Y = 100 };
        // A brook runs through it: its water stands a hand below the banks, its bed half a metre lower.
        public float Land(float x, float z) => Math.Abs(z - 40) < 1 ? Math.Min(99.4f, Shape(x, z)) : Shape(x, z);
        public Fuel Growth(float x, float z) => Grass(x, z);
        public float? Stream(float x, float z, float reach) => Math.Abs(z - 40) < 1 + reach ? 99.9f : (float?)null;
        // It runs east at a walk, and a frost makes four fifths of its ice there.
        public (float east, float north, float chill) Current(float x, float z) => Math.Abs(z - 40) < 1 ? (0.7f, 0, 0.8f) : (0, 0, 1);
        // No yellow river is near, unless a check says so.
        public float Silts;
        public float Silt(float x, float z, float reach) => Math.Abs(z - 40) < 1 + reach ? Silts : 0;
        public Func<float, float, int> Under = (x, z) => Beds.Meadow;
        public int Bed(float x, float z) => Under(x, z);

        public void TreesNear(V3 at, float radius, List<TreeNear> into) => into.AddRange(Grove.Where(t => Flat(t.Foot, at) < radius + t.Radius));
        public void StonesNear(V3 at, float radius, List<StoneNear> into) => into.AddRange(Rocks.Where(s => (s.At - at).Length < radius + s.Size));

        public void BushesNear(V3 at, float radius, List<BushNear> into) => into.AddRange(Hedge.Where(b => Shrubs.Gap(b, at) <= radius));

        public BushNear Bush(string kind, float x, float z, float height, float width)
        {
            var bush = new BushNear { Key = LivingWorld.KeyOf(x, z), Kind = kind, Foot = new V3(x, Shape(x, z), z), Height = height, Width = width };
            Hedge.Add(bush);

            return bush;
        }

        static float Flat(V3 a, V3 b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

        public TreeNear Plant(string kind, float x, float z, float height, float radius, bool dead = false)
        {
            var tree = new TreeNear { Key = LivingWorld.KeyOf(x, z), Kind = kind, Foot = new V3(x, Shape(x, z), z), Height = height, Radius = radius, Dead = dead };
            Grove.Add(tree);

            return tree;
        }
    }

    static Impact Moon(V3 at, V3 dir, float power = 2) => new Impact(ImpactKind.Cut, power, at, dir, 0.6f);

    /// <summary>All of it, or one part by its name (`part=soil`): the parts do not depend on each other, so they may run side by side.</summary>
    static void LivingRules(string part = null)
    {
        void Part(string name, params Action[] checks)
        {
            if (part == null || part == name)
            {
                Array.ForEach(checks, check => check());
            }
        }

        Part("soil", Forces, SoilRules, BedRules, RockRules);
        Part("wood", TimberRules, FallRules, CutRules);
        Part("trees", () => TreeChecks.Run(Check, notes));
        Part("chain", StoneRules, BushRules, FireRules, ChainRules);
        Part("authored", () => AuthoredChecks.Run(Check, notes));
        Part("beasts", () => BeastChecks.Run(Check, notes));
        Part("water", () => WaterChecks.Run(Check, notes));
        Part("climate", () => ClimateChecks.Run(Check, notes));
        Part("cast", () => CastChecks.Run(Check, notes, () =>
        {
            var place = new Meadow();

            return (new LivingWorld(place, 10000), (kind, x, z, height, radius) => place.Plant(kind, x, z, height, radius));
        }));
        Part("man", () => ManChecks.Run(Check, notes));
    }

    static void Forces()
    {
        foreach (GuPath path in Enum.GetValues(typeof(GuPath)))
        {
            foreach (SkillShape shape in Enum.GetValues(typeof(SkillShape)))
            {
                var force = Impact.Of(new SkillDef { Shape = shape, Range = 10, Radius = 3 }, path, 22, new V3(1, 2, 3), new V3(0, 0, 5));
                Check(force.Power > 1.9f && force.Power < 2.1f && force.Radius > 0.3f && Math.Abs(force.Dir.Length - 1) < 1e-3f, $"living: {path} as {shape} makes a force");
            }
        }

        Check(Impact.KindOf(GuPath.Moon, StatusKind.None, SkillShape.Projectile) == ImpactKind.Cut, "living: the moon blade cuts");
        Check(Impact.KindOf(GuPath.Moon, StatusKind.Burn, SkillShape.Projectile) == ImpactKind.Fire, "living: whatever burns creatures burns the world");

        foreach (Matter matter in Enum.GetValues(typeof(Matter)))
        {
            var pass = Matters.Of(matter);
            Check(pass.Matter == matter && !string.IsNullOrEmpty(pass.Name) && pass.Takes.Length == Enum.GetValues(typeof(ImpactKind)).Length, $"living: the passport of {matter} is whole");
        }
    }

    static void SoilRules()
    {
        var soil = new Soil(-10000);
        var at = new V3(1234.5f, 0, -777.7f);
        var first = soil.Strike(new Impact(ImpactKind.Blast, 6, at, Down, 3));
        Check(first.Depth > 0.3f && first.Depth < 1.4f && first.Radius > 0.7f && first.Radius <= 3.01f, $"soil: a blast of 6 digs a crater ({first.Radius:0.0} m wide, {first.Depth:0.00} deep, {first.Volume:0.0} m³)");
        Check(Math.Abs(soil.Height(at.X, at.Z) + first.Depth) < 0.12f, "soil: the crater is as deep as it says");
        var rim = Enumerable.Range(0, 24).Max(k => soil.Height(at.X + first.Radius * 1.06f * (float)Math.Cos(k * 0.262), at.Z + first.Radius * 1.06f * (float)Math.Sin(k * 0.262)));
        Check(rim > 0.02f && rim < first.Depth * 0.5f, $"soil: earth lies round its edge ({rim:0.00} m)");
        Check(soil.Height(at.X + 12, at.Z) == 0, "soil: far from it nothing moved");
        var depths = new List<float> { first.Depth };
        var layers = new List<Matter> { first.Reached };

        for (var i = 0; i < 60; i++)
        {
            var hole = soil.Strike(new Impact(ImpactKind.Blast, 40, at, Down, 12), i);
            depths.Add(hole.Depth);
            layers.Add(hole.Reached);
        }

        Check(depths[30] < depths[1] * 0.6f, $"soil: rock gives less than earth ({depths[1]:0.00} m at first, {depths[30]:0.00} at the thirtieth)");
        Check(layers.Contains(Matter.Clay) || layers.Contains(Matter.Bedrock), "soil: digging goes through the layers");
        Check(layers.Last() == Matter.Bedrock && -soil.Height(at.X, at.Z) <= Soil.DeepestCrater + 1e-3f, $"soil: never deeper than {Soil.DeepestCrater} m ({-soil.Height(at.X, at.Z):0.0})");

        // The hollows run on across the squares without a step.
        var worst = 0f;

        for (var x = at.X - 14; x < at.X + 14; x += 0.05f)
        {
            worst = Math.Max(worst, Math.Abs(soil.Height(x + 0.05f, at.Z) - soil.Height(x, at.Z)));
        }

        Check(worst < 0.2f, $"soil: no steps between its squares ({worst:0.00} m in 5 cm at most)");

        // A blade's trench, a dent, a print, and the states.
        var other = new Soil(-10000);
        var trench = other.Strike(Moon(new V3(0, 0, 0), new V3(1, -0.4f, 0), 3));
        Check(trench.Depth > 0.05f && trench.Depth < 0.9f && other.Height(0, 0) < -0.03f, $"soil: a moon blade scores it ({trench.Depth:0.00} m)");
        var dent = other.Strike(new Impact(ImpactKind.Blow, 3, new V3(30, 0, 0), Down, 1));
        Check(dent.Any && dent.Depth < 0.5f, $"soil: a heavy blow dents it ({dent.Depth:0.00} m)");
        other.Strike(new Impact(ImpactKind.Cold, 5, new V3(60, 0, 0), Down, 3));
        var hard = other.Strike(new Impact(ImpactKind.Blast, 6, new V3(60, 0, 0), Down, 3)).Depth;
        other.Strike(new Impact(ImpactKind.Water, 1, new V3(90, 0, 0), Down, 3));
        var soft = other.Strike(new Impact(ImpactKind.Blast, 6, new V3(90, 0, 0), Down, 3)).Depth;
        Check(hard < first.Depth && soft > first.Depth, $"soil: frozen ground gives less, mud more ({hard:0.00} < {first.Depth:0.00} < {soft:0.00})");
        other.Strike(new Impact(ImpactKind.Fire, 4, new V3(120, 0, 0), Down, 2));
        Check(other.StateAt(120, 0, out _).Burnt > 0.5f && other.StateAt(126, 0, out _).Burnt == 0, "soil: fire leaves a burnt patch");
        var before = other.StateAt(60, 0, out _).Frozen;
        other.Live(1, 0, 0);
        Check(other.StateAt(60, 0, out _).Frozen < before, "soil: it thaws");

        // The save.
        var saved = other.Save();
        var read = new Soil(-10000);
        read.Load(saved);
        var same = true;

        for (var x = -5f; x < 130; x += 0.31f)
        {
            same &= Math.Abs(read.Height(x, 0.4f) - other.Height(x, 0.4f)) < 0.02f && Math.Abs(read.StateAt(x, 0.4f, out _).Burnt - other.StateAt(x, 0.4f, out _).Burnt) < 0.08f;
        }

        Check(same, "soil: the save brings the ground back as it was");
        read.Load("rubbish");
        Check(read.Squares.Count == 0, "soil: a spoilt save leaves it whole");

        for (var d = 0; d < 60; d++)
        {
            other.Live(24, 0, 0);
        }

        Check(other.Squares.Count == 0, $"soil: in two months it has healed ({other.Squares.Count} squares left)");

        var many = new Soil(-10000);
        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 100; i++)
        {
            many.Strike(new Impact(ImpactKind.Blast, 6, new V3(i * 17 % 400, 0, i * 31 % 400), Down, 3), i);
        }

        var ms = watch.ElapsedMilliseconds;
        var text = many.Save();
        Check(ms < 400 && text.Length < 420000, $"soil: a hundred craters in {ms} ms, {text.Length / 1024} KB in the save");
        notes.Add($"living: a hundred craters take {ms} ms and {text.Length / 1024} KB in the save");
    }

    /// <summary>Every place has its own layers, and the same force makes of each what the design's table says (Claude/together/design/soil.md, 6).</summary>
    static void BedRules()
    {
        foreach (var earth in Beds.Earths)
        {
            Check(Matters.Of(earth.Matter).Matter == earth.Matter && Beds.EarthOf(earth.Matter) == earth, $"beds: {earth.Matter} has its passport and its look");
        }

        for (var i = 0; i < Beds.All.Length; i++)
        {
            var bed = Beds.All[i];
            Check(bed.Number == i && bed.Of.Length == bed.To.Length + 1 && bed.Of.Length <= 5 && bed.To.SequenceEqual(bed.To.OrderBy(t => t)), $"beds: {bed.Name} ({i}) is in order");
        }

        Impact Of(ImpactKind kind) => kind == ImpactKind.Cut ? new Impact(kind, 14, new V3(0, 0, 0), new V3(1, -0.3f, 0), 1.2f) { Edge = new V3(0.287f, 0.958f, 0) } : kind == ImpactKind.Blow ? new Impact(kind, 40, new V3(0, 0, 0), Down, 1.2f)
            : kind == ImpactKind.Blast ? new Impact(kind, 18, new V3(0, 0, 0), Down, 5) : kind == ImpactKind.Water ? new Impact(kind, 8, new V3(0, 0, 0), Down, 2.6f) : new Impact(kind, 8, new V3(0, 0, 0), Down, 2);

        // A blade on its edge scores a trench along its way; one that lies goes under the turf and takes it off as wide as it is; into a steep bank it goes far in, and leaves a ledge.
        {
            var level = new Soil(-512);
            var shaved = level.Strike(new Impact(ImpactKind.Cut, 14, new V3(20, 0, 20), new V3(1, -0.3f, 0), 1.2f));
            var bank = new Soil(-512) { Land = (x, z) => Math.Max(0, x - 20) * 1.2f };
            var ledge = bank.Strike(new Impact(ImpactKind.Cut, 14, new V3(20.3f, 0.36f, 20), new V3(1, 0, 0), 1.2f));
            float wide = 0, inward = 0;

            for (var s = -3f; s <= 3; s += 0.12f)
            {
                wide += level.Height(20.35f, 20 + s) < -0.03f ? 0.12f : 0;
                inward += bank.Height(20.3f + Math.Max(0, s), 20) < -0.05f ? 0.06f : 0;
            }

            Check(shaved.Depth > 0.06f && shaved.Depth < 0.3f && wide > 1.2f && wide < 3.2f, $"cut: a lying blade takes the turf off as wide as it is ({shaved.Depth:0.00} deep, {wide:0.0} wide)");
            Check(ledge.Depth > shaved.Depth * 1.6f, $"cut: in a steep bank it leaves a ledge ({ledge.Depth:0.00} deep, {inward:0.0} in)");
        }

        // Place; how deep a cut, a blow, a blast, water and lightning go, metres. Water only washes the turf off: no one wants a pit where a wave has been.
        var table = new (int bed, float[] deep)[]
        {
            (Beds.Meadow, new[] { 0.64f, 0.26f, 0.92f, 0.08f, 0.69f }), (Beds.Forest, new[] { 0.64f, 0.26f, 1.12f, 0.08f, 0.70f }), (Beds.Bank, new[] { 0.27f, 0.26f, 1.25f, 0.08f, 0.69f }),
            (Beds.Flood, new[] { 0.50f, 0.26f, 1.02f, 0.08f, 0.65f }), (Beds.Marsh, new[] { 0.78f, 0.26f, 1.30f, 0.08f, 0.79f }), (Beds.Slope, new[] { 0.29f, 0.26f, 0.55f, 0.08f, 0.40f }),
            (Beds.Scree, new[] { 0.21f, 0.26f, 0.82f, 0.08f, 0.42f }),
        };
        var kinds = new[] { ImpactKind.Cut, ImpactKind.Blow, ImpactKind.Blast, ImpactKind.Water, ImpactKind.Lightning };
        var far = "";

        foreach (var (number, deep) in table)
        {
            for (var k = 0; k < kinds.Length; k++)
            {
                var soil = new Soil(-1000, (x, z) => number);
                var got = soil.Strike(Of(kinds[k])).Depth;

                // The layers lie a quarter deeper or shallower than in the table: so may the pit.
                if (got < deep[k] * 0.72f - 0.03f || got > deep[k] * 1.28f + 0.03f)
                {
                    far += $" {Beds.All[number].Name}/{kinds[k]} {got:0.00} for {deep[k]:0.00};";
                }
            }
        }

        Check(far == "", "beds: the pits are as deep as in the design's table" + far);

        // Sand runs down into a funnel, clay stands in walls.
        float Steepest(int number)
        {
            var soil = new Soil(-1000, (x, z) => number);
            soil.Strike(new Impact(ImpactKind.Blast, 14, new V3(0, 0, 0), Down, 6));
            var most = 0f;

            for (var x = -6f; x < 6; x += Soil.Step)
            {
                most = Math.Max(most, Math.Abs(soil.Height(x + Soil.Step, 0) - soil.Height(x, 0)) / Soil.Step);
            }

            return most;
        }

        float sand = Steepest(Beds.Flood), meadow = Steepest(Beds.Meadow);
        Check(sand < meadow && sand < 1.3f, $"beds: a pit in sand is flatter than one in a meadow ({sand:0.00} < {meadow:0.00})");
        var place = new Soil(-1000, (x, z) => x < 0 ? Beds.Meadow : Beds.Marsh);
        Check(place.MatterAt(-20, 0) == Matter.Turf && place.MatterAt(20, 0) == Matter.Peat && place.MatterAt(-20, 0, 0.4f) == Matter.Soil && place.MatterAt(20, 0, 1.9f) == Matter.Silt, "beds: a meadow here, a marsh there");
    }

    /// <summary>Bare rock cracks, then breaks inward by flat faces, and no light comes through the break.</summary>
    static void RockRules()
    {
        // A wall of some 70 degrees that looks to the west.
        var wall = new Meadow { Shape = (x, z) => 500 + 2.7f * x + 0.2f * (float)Math.Sin(z * 0.9f), Under = (x, z) => x > -60 ? Beds.RockDark : Beds.RockLight };
        var world = new LivingWorld(wall, 1000);
        V3 On(float x, float z) => new V3(x, wall.Land(x, z), z);
        world.Strike(new Impact(ImpactKind.Blow, 1, On(0, 0), new V3(1, 0, 0), 0.5f));
        var first = world.Rocks.All[0];
        Check(world.Rocks.All.Count == 1 && !first.Broken && first.Crack(first.At) > 0.3f && world.Happenings.Any(h => h.Kind == Happening.What.RockCracked), "rock: a man's blow only cracks it");
        world.Strike(new Impact(ImpactKind.Blow, 1, On(0, 0.05f), new V3(1, 0, 0), 0.5f));
        Check(world.Rocks.All.Count == 1 && first.Broken && world.Happenings.Any(h => h.Kind == Happening.What.RockBroke), $"rock: the second breaks a piece off ({first.Radius * 200:0} cm wide, {first.Depth * 100:0} deep)");
        world.Strike(new Impact(ImpactKind.Blast, 18, On(-5, 20), new V3(1, 0, 0), 5));
        var dark = world.Rocks.All.Last();
        world.Strike(new Impact(ImpactKind.Blast, 18, On(-80, 20), new V3(1, 0, 0), 5));
        var pale = world.Rocks.All.Last();
        Check(dark.Depth > 0.2f && dark.Depth < 0.45f && pale.Depth > dark.Depth && dark.Out.X < -0.8f, $"rock: a blast breaks {dark.Depth:0.00} m into dark rock, {pale.Depth:0.00} into pale, out of the wall's side");
        world.Strike(new Impact(ImpactKind.Cut, 14, On(-5, 60), new V3(1, 0, 0), 1.2f) { Edge = new V3(0, 0.3f, 1) });
        var slit = world.Rocks.All.Last();
        Check(slit.Broken && slit.Long > slit.Radius * 8 && slit.Depth > 0.04f && slit.Depth < 0.2f && Math.Abs(slit.Along.Z) > 0.8f, $"rock: a blade leaves a slit {slit.Long * 2:0.0} m long, {slit.Depth * 100:0} cm deep");
        Check(world.Soil.Height(-5, 20) == 0 && world.Soil.Squares.Count > 0, "rock: it is not dug, but its squares are opened");

        // The face of the wall, a net of triangles as the game has it, with three breaks that overlap.
        world.Strike(new Impact(ImpactKind.Blast, 30, On(-5.3f, 21.1f), new V3(1, 0, 0), 5));
        world.Strike(new Impact(ImpactKind.Lightning, 12, On(-4.7f, 19.6f), new V3(1, 0, 0), 3));
        List<FacePiece> pieces = null;
        var origin = new V3(-9, 480, 16);
        const float step = Soil.Step;
        FaceCorner Node(int i, int j) => new FaceCorner { At = On(origin.X + i * step, origin.Z + j * step) - origin, Lies = new V3(-0.93f, 0.35f, 0) };

        var ms = 0.0;

        // The first time the code itself is still being read in.
        for (var again = 0; again < 3; again++)
        {
            pieces = new List<FacePiece>();

            for (var j = 0; j < 36; j++)
            {
                for (var i = 0; i < 32; i++)
                {
                    pieces.Add(new FacePiece { Ring = new List<FaceCorner> { Node(i, j), Node(i, j + 1), Node(i + 1, j + 1) } });
                    pieces.Add(new FacePiece { Ring = new List<FaceCorner> { Node(i, j), Node(i + 1, j + 1), Node(i + 1, j) } });
                }
            }

            var watch = Stopwatch.StartNew();

            foreach (var chip in world.Rocks.Over(origin.X, origin.Z, 9))
            {
                if (chip.Broken)
                {
                    FaceCut.Break(pieces, chip, origin);
                }
            }

            FaceCut.Mend(pieces);
            ms = watch.Elapsed.TotalMilliseconds;
        }

        var deepest = pieces.Where(p => p.Fresh).SelectMany(p => p.Ring).Max(c => c.Deep);
        // Every side is met by its opposite, but for the net's own border.
        var sides = new Dictionary<(int, int), int>();
        var welded = new Dictionary<(int, int, int), List<int>>();
        var points = new List<V3>();

        // One point with any other nearer than half a millimetre.
        int Id(V3 p)
        {
            int a = (int)Math.Floor(p.X * 500), b = (int)Math.Floor(p.Y * 500), c = (int)Math.Floor(p.Z * 500);

            for (var k = 0; k < 27; k++)
            {
                if (welded.TryGetValue((a + k % 3 - 1, b + k / 3 % 3 - 1, c + k / 9 - 1), out var there))
                {
                    foreach (var i in there)
                    {
                        if ((points[i] - p).Length < 5e-4f)
                        {
                            return i;
                        }
                    }
                }
            }

            points.Add(p);

            if (!welded.TryGetValue((a, b, c), out var list))
            {
                welded[(a, b, c)] = list = new List<int>();
            }

            list.Add(points.Count - 1);

            return points.Count - 1;
        }

        foreach (var ring in pieces.Select(p => p.Ring))
        {
            for (var k = 0; k < ring.Count; k++)
            {
                var side = (Id(ring[k].At), Id(ring[(k + 1) % ring.Count].At));

                if (side.Item1 != side.Item2)
                {
                    sides[side] = sides.TryGetValue(side, out var n) ? n + 1 : 1;
                }
            }
        }

        // The net's own border does not count.
        bool Border(V3 p) => p.X < 1e-3f || p.Z < 1e-3f || p.X > 32 * step - 1e-3f || p.Z > 36 * step - 1e-3f;
        var lone = sides.Keys.Where(s => !sides.ContainsKey((s.Item2, s.Item1)) && !(Border(points[s.Item1]) && Border(points[s.Item2]))).ToList();
        var open = lone.Count;

        foreach (var (p, q) in lone.Take(6))
        {
            notes.Add($"  open: {points[p].X:0.0000} {points[p].Y:0.0000} {points[p].Z:0.0000} to {points[q].X:0.0000} {points[q].Y:0.0000} {points[q].Z:0.0000}, {(points[p] - points[q]).Length * 1000:0.0} mm");
        }

        Check(pieces.Count(p => p.Fresh) > 12 && deepest > 0.3f && deepest < 1.2f, $"rock: the break has {pieces.Count(p => p.Fresh)} flat faces and is {deepest:0.00} m deep ({pieces.Count - 2304} pieces more, {ms:0} ms)");
        Check(open <= 6, $"rock: no gaps between its faces ({open} sides without a neighbour)");
        notes.Add($"living: three breaks that overlap are cut into the wall in {ms:0.0} ms, {pieces.Count(p => p.Fresh)} faces, {open} open sides");

        // And none where a break runs over the border of two squares, each of which cuts only the cells the break touches.
        var gaps = 0;

        for (var t = 0; t < 30; t++)
        {
            gaps += Apart(t);
        }

        Check(gaps == 0, $"rock: nor over the border of two squares ({gaps} sides open in thirty breaks)");

        // On level rock the ground is lower there.
        var flat = new Meadow { Under = (x, z) => Beds.RockLight };
        var level = new LivingWorld(flat, 1000);
        level.Strike(new Impact(ImpactKind.Blast, 18, new V3(10, 100, 10), Down, 5));
        var hollow = level.Rocks.All[0];
        Check(Math.Abs(level.Ground(10, 10) - (100 - hollow.Depth)) < 0.15f && level.Ground(20, 10) == 100, $"rock: on level rock one stands lower in the break ({level.Ground(10, 10):0.00})");

        var read = new LivingWorld(wall, 1000);
        read.Load(world.Save());
        Check(read.Rocks.All.Count == world.Rocks.All.Count && Math.Abs(read.Rocks.All[1].Depth - world.Rocks.All[1].Depth) < 0.002f && read.Soil.Squares.Count > 0, "rock: the save brings the breaks back");
        world.Day = 90;
        world.Forget((x, z) => false);

        for (var d = 0; d < 60; d++)
        {
            world.Live(1, 24, 0, 0, 0, 0);
        }

        Check(world.Rocks.All.Count == 0 && world.Soil.Squares.Count == 0, $"rock: in two months it has weathered ({world.Soil.Squares.Count} squares left)");
    }

    /// <summary>Breaks over the border of two opened squares of a rough wall, as the game cuts them; how many sides of their faces have no neighbour.</summary>
    static int Apart(int trial)
    {
        const float step = Soil.Step;
        var random = new Random(trial);
        float R(float from, float to) => from + (to - from) * (float)random.NextDouble();
        float a = R(-2.4f, 2.4f), b = R(-2.4f, 2.4f), w = R(0, 6);
        float Land(float x, float z) => 500 + a * x + b * z + (trial % 4) * 0.35f * (float)Math.Sin(x * 0.7f + w) * (float)Math.Cos(z * 0.9f);
        var rocks = new Rocks();
        var out_ = new V3(-a, 1, -b).Normalized;

        for (var k = 0; k < 1 + trial % 5; k++)
        {
            float x = R(-1.2f, 1.2f), z = R(2, 6);
            var cut = trial % 3 != 0;
            var at = new V3(x, Land(x, z), z);
            rocks.Strike(new Impact(cut ? ImpactKind.Cut : ImpactKind.Blast, cut ? 14 : 18, at, new V3(R(-1, 1), R(-0.3f, 0), R(-1, 1)), cut ? 1.2f : 3), at, out_, trial % 2 == 0 ? Matter.RockDark : Matter.RockLight, 1);
        }

        var sides = new List<(V3 p, V3 q)>();

        for (var s = 0; s < 2; s++)
        {
            var origin = new V3(s == 0 ? -Soil.Side : 0, 0, 0);
            FaceCorner Node(int i, int j) => new FaceCorner { At = new V3(i * step, Land(origin.X + i * step, j * step), j * step), Lies = out_ };
            List<FacePiece> cut = new List<FacePiece>(), whole = new List<FacePiece>();
            var over = rocks.Over(origin.X, 0, Soil.Side).Where(c => c.Broken).ToList();

            for (var j = 0; j < 32; j++)
            {
                for (var i = 0; i < 32; i++)
                {
                    var to = over.Exists(c => c.Touches(origin, Node(i, j).At, Node(i + 1, j).At, Node(i, j + 1).At, Node(i + 1, j + 1).At)) ? cut : whole;
                    to.Add(new FacePiece { Ring = new List<FaceCorner> { Node(i, j), Node(i, j + 1), Node(i + 1, j + 1) } });
                    to.Add(new FacePiece { Ring = new List<FaceCorner> { Node(i, j), Node(i + 1, j + 1), Node(i + 1, j) } });
                }
            }

            over.ForEach(c => FaceCut.Break(cut, c, origin));
            FaceCut.Mend(cut);

            foreach (var piece in cut.Concat(whole))
            {
                for (var k = 0; k < piece.Ring.Count; k++)
                {
                    sides.Add((piece.Ring[k].At + origin, piece.Ring[(k + 1) % piece.Ring.Count].At + origin));
                }
            }
        }

        // By the cells they are in: a side longer than two centimetres, away from the border of the two squares, has one that runs the other way over it.
        var cells = new Dictionary<(int, int), List<(V3 p, V3 q)>>();

        foreach (var side in sides)
        {
            for (var x = (int)Math.Floor(Math.Min(side.p.X, side.q.X) * 4 - 0.02f); x <= (int)Math.Floor(Math.Max(side.p.X, side.q.X) * 4 + 0.02f); x++)
            {
                for (var z = (int)Math.Floor(Math.Min(side.p.Z, side.q.Z) * 4 - 0.02f); z <= (int)Math.Floor(Math.Max(side.p.Z, side.q.Z) * 4 + 0.02f); z++)
                {
                    if (!cells.TryGetValue((x, z), out var list))
                    {
                        cells[(x, z)] = list = new List<(V3 p, V3 q)>();
                    }

                    list.Add(side);
                }
            }
        }

        bool Met(V3 p, V3 q)
        {
            var m = (p + q) * 0.5f;
            var d = (q - p).Normalized;

            return cells[((int)Math.Floor(m.X * 4), (int)Math.Floor(m.Z * 4))].Exists(f =>
            {
                var g = f.q - f.p;
                var t = Math.Max(0, Math.Min(1, V3.Dot(m - f.p, g) / Math.Max(1e-9f, V3.Dot(g, g))));

                return V3.Dot(g.Normalized, d) < -0.98f && (m - f.p - g * t).Length < 3e-3f;
            });
        }

        bool Within(V3 p) => Math.Abs(p.X) < 7.6f && p.Z > 0.2f && p.Z < 7.6f;

        return sides.Count(s => (s.p - s.q).Length > 0.02f && Within(s.p) && Within(s.q) && !Met(s.p, s.q));
    }

    static void TimberRules()
    {
        int Blows(string kind, float radius, Impact force, float height = 1.2f)
        {
            var tree = new TreeWounds { Height = radius * 60, Radius = radius, Wood = Timber.MatterOf(kind, radius, false) };

            for (var n = 1; n <= 500; n++)
            {
                if (Timber.Strike(tree, force, height, radius * 0.95f).Falls)
                {
                    return n;
                }
            }

            return 999;
        }

        var level = Moon(new V3(0, 0, 0), new V3(1, 0, 0));
        int sapling = Blows("Pine", 0.06f, level), pine = Blows("Pine", 0.28f, level), maple = Blows("Maple", 0.35f, level), giant = Blows("Giant", 1.5f, level);
        Check(sapling == 1 && pine >= 2 && pine <= 4 && maple > pine && giant > 60, $"timber: moon blades of the first rank to fell a sapling {sapling}, a pine {pine}, a maple {maple}, a giant {giant}");
        Check(Blows("Giant", 1.5f, Moon(new V3(0, 0, 0), new V3(1, 0, 0), 400)) == 1, "timber: a master fells a giant at a stroke");
        Check(Blows("Pine", 0.28f, new Impact(ImpactKind.Blow, 1, new V3(0, 0, 0), new V3(1, 0, 0), 0.5f)) > 15, "timber: fists do not fell pines");

        // The way it goes: with the blow, and down an oblique cut.
        var one = new TreeWounds { Height = 12, Radius = 0.1f, Wood = Matter.Pine };
        var went = Timber.Strike(one, Moon(new V3(0, 0, 0), new V3(0, 0, 1), 5), 1.2f, 0.1f);
        Check(went.Falls && went.Fell.Z > 0.95f && Math.Abs(went.Fell.Length - 1) < 1e-3f, "timber: it goes the way it was struck");
        var slant = Moon(new V3(0, 0, 0), new V3(0, 0, 1), 5);
        slant.Edge = new V3(0.7f, 0.7f, 0);
        var two = new TreeWounds { Height = 12, Radius = 0.1f, Wood = Matter.Pine };
        var slid = Timber.Strike(two, slant, 1.2f, 0.1f);
        Check(slid.Falls && Math.Abs(slid.Fell.X) > 0.4f && two.Plane.Y > 0.5f && two.Plane.Y < 0.9f, $"timber: an oblique cut lets it slide aside ({slid.Fell.X:0.0}, {slid.Fell.Z:0.0})");
        Check(two.Stump == 1.2f && !two.Torn, "timber: the stump is as high as the cut");

        // What a storm has broken off high up can be cut lower; above the break there is nothing to strike.
        var broken = new TreeWounds { Height = 29, Radius = 0.3f, Wood = Matter.Pine };
        Timber.Strike(broken, Moon(new V3(0, 0, 0), new V3(1, 0, 0), 400), 23, 0.1f);
        var over = Timber.Strike(broken, Moon(new V3(0, 0, 0), new V3(1, 0, 0), 400), 25, 0.1f);
        var lower = Timber.Strike(broken, Moon(new V3(0, 0, 0), new V3(0, 0, 1), 400), 1.6f, 0.29f);
        Check(!over.Falls && over.Left == 400 && lower.Falls && broken.Down && broken.Stump == 1.6f && lower.Fell.Z > 0.95f, $"timber: a broken tree is felled again below the break (stump {broken.Stump:0.0} m)");

        // Cuts at different heights do not add up; at one height they do.
        var tall = new TreeWounds { Height = 24, Radius = 0.42f, Wood = Matter.Pine };
        Timber.Strike(tall, level, 0.5f, 0.42f);
        Timber.Strike(tall, level, 1.6f, 0.41f);
        Timber.Strike(tall, level, 0.55f, 0.42f);
        Check(tall.Notches.Count == 2 && tall.Notches[0].Share > tall.Notches[1].Share * 1.5f, "timber: each notch counts by itself");

        // Frozen wood breaks sooner, a limb holds a hero or not by its thickness.
        var cold = new TreeWounds { Height = 17, Radius = 0.28f, Wood = Matter.Pine };
        cold.State.Frozen = 1;
        Check(Timber.Strike(cold, level, 1.2f, 0.27f).Notched > Timber.Strike(new TreeWounds { Height = 17, Radius = 0.28f, Wood = Matter.Pine }, level, 1.2f, 0.27f).Notched, "timber: frozen wood gives sooner");
        Check(Timber.Bears(Matter.Pine, 0.05f, 75, 1.5f, default) && !Timber.Bears(Matter.Pine, 0.022f, 75, 1.5f, default) && !Timber.Bears(Matter.DeadWood, 0.045f, 110, 3, default), "timber: a limb of 5 cm bears the hero, one of 2 cm or a dry one does not");
    }

    static void FallRules()
    {
        float Run(float length, float rest, float dt, out float top)
        {
            var fall = new TreeFall(length, length * 0.25f, rest);
            var t = 0f;
            top = 0;

            while (!fall.Done && t < 60)
            {
                fall.Step(dt);
                t += dt;
                top = Math.Max(top, fall.Struck);
            }

            return fall.Done && Math.Abs(fall.Angle - rest) < 0.03f ? t : 999;
        }

        var quarter = (float)Math.PI / 2;
        float a = Run(12, quarter, 1 / 60f, out var v), b = Run(12, quarter, 1 / 20f, out var w), big = Run(28, quarter, 1 / 60f, out _), small = Run(3, quarter, 1 / 60f, out _);
        Check(a > 2 && a < 7 && big > a && small < a && big < 12, $"fall: 3 m lie in {small:0.0} s, 12 m in {a:0.0}, 28 m in {big:0.0}");
        Check(Math.Abs(a - b) < 0.35f && Math.Abs(v - w) < v * 0.1f, "fall: the same at any frame rate");
        Check(v > 5 && v < 20, $"fall: its top strikes at {v:0.0} m/s");
        float Rest(Func<float, float> g) => TreeFall.RestOver(g, 0.8f, 12, 0.2f, 3) * 57.3f;
        float flat = Rest(s => 0), up = Rest(s => s * 0.4f), down = Rest(s => -s * 0.4f), wall = Rest(s => s > 4 ? 5 : 0), cliff = Rest(s => -30);
        Check(flat > 80 && flat < 96 && up < flat - 10 && down > flat + 10 && wall < 60 && cliff > 115, $"fall: on the flat it lies at {flat:0}°, uphill {up:0}°, downhill {down:0}°, leaning on a wall {wall:0}°");
    }

    /// <summary>Whether every edge of these parts is met by its opposite (a closed skin), the points welded.</summary>
    static int Holes(CutMesh mesh, params int[] parts)
    {
        var ids = new Dictionary<(int, int, int), int>();
        var edges = new Dictionary<(int, int), int>();

        int Id(int v)
        {
            var p = mesh.At[v];
            var key = ((int)Math.Round(p.X * 1000), (int)Math.Round(p.Y * 1000), (int)Math.Round(p.Z * 1000));

            if (!ids.TryGetValue(key, out var id))
            {
                ids[key] = id = ids.Count;
            }

            return id;
        }

        foreach (var part in parts)
        {
            var t = mesh.Parts[part];

            for (var i = 0; i < t.Count; i += 3)
            {
                for (var k = 0; k < 3; k++)
                {
                    int x = Id(t[i + k]), y = Id(t[i + (k + 1) % 3]);

                    if (x == y)
                    {
                        continue;
                    }

                    edges.TryGetValue((x, y), out var n);
                    edges[(x, y)] = n + 1;
                }
            }
        }

        return edges.Count(e => !edges.ContainsKey((e.Key.Item2, e.Key.Item1)));
    }

    /// <summary>An upright log, closed at both ends, with cards of leaves in a second part.</summary>
    static CutMesh Log(float height, Func<float, float, float> radius, int sides, int rings)
    {
        var mesh = new CutMesh(2);

        for (var j = 0; j <= rings; j++)
        {
            for (var i = 0; i < sides; i++)
            {
                var a = i * 2 * (float)Math.PI / sides;
                var y = height * j / rings;
                var r = radius(a, y);
                mesh.Add(new V3(r * (float)Math.Cos(a), y, r * (float)Math.Sin(a)), new V3((float)Math.Cos(a), 0, (float)Math.Sin(a)), new Vec2(i / (float)sides, y), 0, 1, 0, 0);
            }
        }

        for (var j = 0; j < rings; j++)
        {
            for (var i = 0; i < sides; i++)
            {
                int p = j * sides + i, q = j * sides + (i + 1) % sides;
                mesh.Parts[0].AddRange(new[] { p, p + sides, q, q, p + sides, q + sides });
            }
        }

        int low = mesh.Add(new V3(0, 0, 0), Down, new Vec2(0, 0), 0, 1, 0, 0), high = mesh.Add(new V3(0, height, 0), V3.Up, new Vec2(0, 0), 0, 1, 0, 0);

        for (var i = 0; i < sides; i++)
        {
            mesh.Parts[0].AddRange(new[] { low, i, (i + 1) % sides });
            mesh.Parts[0].AddRange(new[] { high, rings * sides + (i + 1) % sides, rings * sides + i });
        }

        for (var k = 0; k < 10; k++)
        {
            var y = 0.3f + k * 0.35f;
            int c = mesh.Add(new V3(0.5f, y, 0), V3.Up, new Vec2(0, 0), 0, 1, 0, 0), d = mesh.Add(new V3(0.9f, y, 0), V3.Up, new Vec2(1, 0), 0, 1, 0, 0), e = mesh.Add(new V3(0.9f, y + 0.4f, 0), V3.Up, new Vec2(1, 1), 0, 1, 0, 0), f = mesh.Add(new V3(0.5f, y + 0.4f, 0), V3.Up, new Vec2(0, 1), 0, 1, 0, 0);
            mesh.Parts[1].AddRange(new[] { c, d, e, c, e, f });
        }

        return mesh;
    }

    static void CutRules()
    {
        var cards = new[] { false, true };

        foreach (var (name, plane) in new[] { ("level", new V3(0, 1, 0)), ("oblique", new V3(0.6f, 0.8f, 0.1f)), ("steep", new V3(0.85f, 0.5f, 0.2f)) })
        {
            // A trunk with buttresses, so that the wound is no plain circle.
            var log = Log(4, (a, y) => 0.3f * (1 + 0.25f * (float)Math.Sin(a * 5) * Math.Max(0, 1 - y / 2)) * (1 - y * 0.12f), 14, 8);
            var whole = log.Volume(0);
            var (below, above, radius) = MeshCut.Cut(log, new V3(0, 1.3f, 0), plane, cards);
            float lower = below.Volume(0, 2), upper = above.Volume(0, 2);
            Check(Math.Abs(lower + upper - whole) < whole * 0.004f, $"cut: {name}: the two pieces are the whole ({lower:0.000} + {upper:0.000} = {whole:0.000} m³)");
            Check(Holes(below, 0, 2) == 0 && Holes(above, 0, 2) == 0, $"cut: {name}: both are closed (open edges {Holes(below, 0, 2)}, {Holes(above, 0, 2)})");
            Check(radius > 0.2f && radius < 0.6f, $"cut: {name}: the wound is {radius * 200:0} cm across");
            Check(below.Parts[1].Count + above.Parts[1].Count == 60 && below.Parts[1].Count % 6 == 0, $"cut: {name}: no leaf is torn");
            Check(below.Parts[2].All(v => below.Uv[v].X > -0.6f && below.Uv[v].X < 1.6f) && below.Parts[2].Count > 20, $"cut: {name}: its rings are laid on the wound");
        }

        // The game's own trees, cut at three heights and slants.
        var worst = 0.0;
        var most = 0;
        var cuts = 0;
        var bad = new List<string>();

        foreach (var species in GuWorld.Core.Gen.Flora.Trees.All)
        {
            var tree = TreeGen.Grow(species, 7, new TreeParams { Height = (species.MinHeight + species.MaxHeight) / 2 });
            var lod = tree.Lods[0];
            var mesh = new CutMesh(lod.Parts.Count);
            var leaf = new bool[lod.Parts.Count];

            for (var p = 0; p < lod.Parts.Count; p++)
            {
                var m = lod.Parts[p].Mesh;
                leaf[p] = !lod.Parts[p].Material.StartsWith("bark", StringComparison.OrdinalIgnoreCase);
                var first = mesh.At.Count;

                for (var i = 0; i < m.VertexCount; i++)
                {
                    mesh.Add(new V3(m.Positions[i * 3], m.Positions[i * 3 + 1], m.Positions[i * 3 + 2]), new V3(m.Normals[i * 3], m.Normals[i * 3 + 1], m.Normals[i * 3 + 2]), new Vec2(m.Uvs[i * 2], m.Uvs[i * 2 + 1]), m.Colours[i * 4], m.Colours[i * 4 + 1], m.Colours[i * 4 + 2], m.Colours[i * 4 + 3]);
                }

                foreach (var t in m.Triangles)
                {
                    mesh.Parts[p].Add(first + t);
                }
            }

            most = Math.Max(most, mesh.Triangles);

            foreach (var h in new[] { 0.6f, 1.3f, tree.Height * 0.3f })
            {
                var watch = Stopwatch.StartNew();
                var (below, above, radius) = MeshCut.Cut(mesh, new V3(0, h, 0), h == 1.3f ? new V3(0.5f, 0.8f, 0) : V3.Up, leaf);
                worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
                cuts++;
                var cap = below.Parts[lod.Parts.Count].Count / 3;

                if (radius < tree.TrunkRadius * 0.25f || cap < 3 || Math.Abs(above.Parts[lod.Parts.Count].Count / 3 - cap) > 0 || below.Triangles < 10 || above.Triangles < 100)
                {
                    bad.Add($"{species.Id} at {h:0.0} m: wound {radius:0.00} m of {tree.TrunkRadius:0.00}, faces {cap}");
                }
            }
        }

        Check(bad.Count == 0, $"cut: the game's own trees, {cuts} cuts, close with a wound of the trunk's width{(bad.Count > 0 ? ": " + string.Join("; ", bad.Take(6)) : "")}");
        notes.Add($"living: cutting a tree of up to {most} triangles takes {worst:0} ms at worst");
    }

    static void StoneRules()
    {
        var random = new Random(4);

        foreach (var size in new[] { 0.6f, 1.6f, 4f })
        {
            // A lumpy stone.
            var bumps = Enumerable.Range(0, 5).Select(_ => (float)random.NextDouble()).ToArray();
            var stone = Log(size * 0.8f, (a, y) => size * 0.5f * (float)Math.Sqrt(Math.Max(0.02, 1 - Math.Pow(y / (size * 0.4f) - 1, 2) * 0.9)) * (1 + 0.15f * (float)Math.Sin(a * 2 + bumps[0] * 6) + 0.1f * (float)Math.Sin(a * 3 + bumps[1] * 6)), 16, 8);
            stone.Parts[1].Clear();
            var whole = stone.Volume(0);
            var want = Stones.Pieces(size, 1);
            var watch = Stopwatch.StartNew();
            var pieces = MeshCut.Break(stone, new V3(size * 0.4f, size * 0.5f, 0), new V3(-1, 0, 0), want, 11);
            var ms = watch.Elapsed.TotalMilliseconds;
            var sum = pieces.Sum(p => p.Volume(0, 1));
            Check(pieces.Count >= Math.Min(want, 4) && pieces.Count <= 15, $"stones: one of {size} m falls into {pieces.Count} pieces (asked {want})");
            Check(Math.Abs(sum - whole) < whole * 0.01f, $"stones: the pieces of one of {size} m are the whole ({sum / whole * 100:0.0} %)");
            Check(pieces.All(p => Holes(p, 0, 1) == 0), $"stones: the pieces of one of {size} m are closed ({string.Join(",", pieces.Select(p => Holes(p, 0, 1)))})");
            Check(ms < 120, $"stones: broken in {ms:0} ms");
        }

        StoneAnswer Hit(float size, ImpactKind kind, float power, out StoneWounds wounds)
        {
            wounds = new StoneWounds { Size = size };

            return Stones.Strike(wounds, new Impact(kind, power, new V3(0, 0, 0), new V3(1, 0, 0), 1));
        }

        var pebble = Hit(0.06f, ImpactKind.Blow, 1, out _);
        var boulder = Hit(0.9f, ImpactKind.Blow, 12, out _);
        var crag = Hit(6, ImpactKind.Blow, 3, out var crags);
        Check(pebble.Moves && pebble.Leaves.Length > 10, $"stones: a pebble flies ({pebble.Leaves.Length:0} m/s)");
        Check(boulder.Moves && boulder.Leaves.Length < 3, $"stones: a boulder of 90 cm rolls ({boulder.Leaves.Length:0.0} m/s)");
        Check(!crag.Moves && !crag.Splits && crags.Cracked < 0.1f, "stones: a crag stands");
        Check(Hit(1.2f, ImpactKind.Blast, 30, out _).Splits && Hit(6, ImpactKind.Blast, 700, out _).Splits, "stones: a strong blast splits a boulder, a master's a crag");
        var icy = new StoneWounds { Size = 1.2f };
        icy.State.Frozen = 1;
        Stones.Strike(icy, new Impact(ImpactKind.Fire, 6, new V3(0, 0, 0), new V3(1, 0, 0), 1));
        Check(icy.Cracked > 0.3f, "stones: fire on frozen stone cracks it");
    }

    static void BushRules()
    {
        var meadow = new Meadow();
        var world = new LivingWorld(meadow, 1000);
        var n = 0;

        // Each bush on its own ground, ten metres from the last.
        (BushWounds bush, List<Happening> told) Hit(string kind, float width, float height, Func<V3, Impact> force, int times = 1)
        {
            var near = meadow.Bush(kind, 10 * ++n, 10, height, width);
            var told = new List<Happening>();

            for (var k = 0; k < times; k++)
            {
                world.Strike(force(near.Foot));
                told.AddRange(world.Happenings);
                world.Happenings.Clear();
            }

            world.Bushes.TryGetValue(near.Key, out var bush);

            return (bush, told);
        }

        var side = new V3(1, -0.25f, 0);
        var (cut, said) = Hit("Shrub_Tall", 2.77f, 1.97f, at => new Impact(ImpactKind.Cut, 14, at + new V3(-1.3f, 0.8f, 0), new V3(1, 0, 0), 1.2f));
        Check(cut != null && cut.Form == BushForm.Stump && Math.Abs(cut.Cut - 0.8f) < 0.15f && said.Any(h => h.Kind == Happening.What.BushStruck && h.Bush.Cut), $"bush: a blade cuts it off clean at the height it flies ({cut?.Cut:0.00} m)");
        var (split, _) = Hit("Shrub_Round", 1.93f, 1.16f, at => new Impact(ImpactKind.Cut, 14, at + new V3(0, 1, 0), new V3(0, -1, 0), 1.2f));
        Check(split != null && split.Split && split.Form == BushForm.Stump, "bush: a chop from above splits it in two");
        var (blown, blownTold) = Hit("Shrub_Tall", 2.77f, 1.97f, at => new Impact(ImpactKind.Blow, 40, at + new V3(0, 0.8f, 0), side, 1.2f));
        Check(blown.Form == BushForm.Stump && !blown.Flat && blown.Way.X > 0.9f && blownTold.First(h => h.Kind == Happening.What.BushStruck).Bush.Sprigs >= 4, $"bush: a heavy blow breaks its stems ({blown.Form})");
        var (light, _) = Hit("Shrub_Tall", 2.77f, 1.97f, at => new Impact(ImpactKind.Blow, 12, at + new V3(0, 0.8f, 0), side, 1.2f));
        var (weak, _) = Hit("Shrub_Tall", 2.77f, 1.97f, at => new Impact(ImpactKind.Blow, 2, at + new V3(0, 0.8f, 0), side, 1.2f));
        Check(light.Form == BushForm.Broken && weak.Form == BushForm.Whole, $"bush: a lighter one only breaks one side of it, a man's kick bows it ({light.Form}, {weak.Form})");
        var (again, _) = Hit("Shrub_Tall", 2.77f, 1.97f, at => new Impact(ImpactKind.Blow, 2, at + new V3(0, 0.8f, 0), side, 1.2f), 6);
        Check(again.Form == BushForm.Broken, "bush: six kicks do what one blow does");
        var (flat, _) = Hit("Azalea", 1.91f, 1.2f, at => new Impact(ImpactKind.Blow, 40, at + new V3(0, 0.6f, 0), Down, 1.2f));
        Check(flat.Form == BushForm.Stump && flat.Flat, "bush: from above it is pressed into a rosette");
        var (out_, outTold) = Hit("Azalea", 1.91f, 1.2f, at => new Impact(ImpactKind.Blast, 18, at, Down, 3));
        Check(out_.Form == BushForm.Uprooted && (out_.Lies - new V3(10 * n, 100, 10)).Length > 1.5f, $"bush: a blast under it throws it out with its roots, {(out_.Lies - new V3(10 * n, 100, 10)).Length:0.0} m away");
        Check(outTold.Any(h => h.Kind == Happening.What.Dug), "bush: and the ground is dug there");
        var (edge, _) = Hit("Azalea", 1.91f, 1.2f, at => new Impact(ImpactKind.Blast, 18, at + new V3(3.1f, 0, 0), Down, 3));
        Check(edge.Form == BushForm.Broken || edge.Form == BushForm.Stump || edge.Leans > 0, $"bush: at the blast's edge it is only broken ({edge.Form}, leans {edge.Leans:0.00})");
        var (cold, _) = Hit("Azalea", 1.91f, 1.2f, at => new Impact(ImpactKind.Cold, 12, at + new V3(0, 0.3f, 0), Down, 4));
        Check(cold.Form == BushForm.Whole && cold.State.Frozen > 0.8f && cold.Leaves < 0.8f, "bush: cold whitens it and some of the leaves fall");
        var (wet, wetTold) = Hit("Azalea", 1.91f, 1.2f, at => new Impact(ImpactKind.Water, 8, at + new V3(0, 0.5f, 0), side, 2.6f));
        Check(wet.Form == BushForm.Whole && wet.State.Wet > 0.5f && wetTold.First(h => h.Kind == Happening.What.BushStruck).Bush.Bows > 0.9f, "bush: a jet of water lays it down, it stands up again");
        var (gale, _) = Hit("Azalea", 1.91f, 1.2f, at => new Impact(ImpactKind.Wind, 14, at + new V3(0, 0.5f, 0), new V3(1, 0, 0), 9), 3);
        Check(gale.Form == BushForm.Broken && gale.Leaves < 0.9f, $"bush: a gale breaks it at the third gust ({gale.Form}, hurt {gale.Hurt:0.0})");

        // The pit under the roots.
        var pit = meadow.Bush("Wild_Rose", 10 * ++n, 10, 1.1f, 2.47f);

        for (var k = 0; k < 6 && !(world.Bushes.TryGetValue(pit.Key, out var p) && p.Form == BushForm.Uprooted); k++)
        {
            // A spade's work beside it: the blow itself does not reach the bush.
            world.Soil.Strike(new Impact(ImpactKind.Blast, 5, pit.Foot + new V3(0.5f, 0, 0), Down, 1.3f));
            world.Strike(new Impact(ImpactKind.Blast, 2, pit.Foot + new V3(1.9f, 0, 0), Down, 0.8f));
            world.Happenings.Clear();
        }

        Check(world.Bushes.TryGetValue(pit.Key, out var hung) && (hung.Form == BushForm.Uprooted || hung.Leans > 0.4f), $"bush: it does not hang over a pit ({hung?.Form}, leans {hung?.Leans:0.00})");

        // Fire.
        var near1 = meadow.Bush("Shrub_Round", 0, 300, 1.16f, 1.93f);
        var beside = meadow.Bush("Shrub_Round", 2.4f, 300, 1.16f, 1.93f);
        meadow.Grass = (x, z) => default;
        world.Strike(new Impact(ImpactKind.Fire, 6, near1.Foot + new V3(0, 0.4f, 0), Down, 0.8f));
        Check(world.BushesAlight.Count >= 1, "bush: fire sets it alight");
        var both = false;

        for (var s = 0; s < 40 * 20; s++)
        {
            world.Live(0.05f, 0.0008f, 1.5f, 0, 0, 0);
            both |= world.BushesAlight.Count == 2;
        }

        Check(world.Bushes[near1.Key].Form == BushForm.Burnt && world.BushesAlight.Count == 0 && world.Happenings.Any(h => h.Kind == Happening.What.BushBurnt), "bush: it burns out and stands black");
        Check(both && world.Bushes[beside.Key].Form == BushForm.Burnt, "bush: the one beside it caught from it");
        world.Happenings.Clear();
        meadow.Grass = (x, z) => new Fuel { Matter = Matter.Grass, Much = 0.8f, Y = 100 };

        // The save and the days.
        var read = new LivingWorld(meadow, 1000);
        read.Load(world.Save());
        Check(read.Bushes.Count == world.Bushes.Count && read.Bushes[cut.Key].Form == BushForm.Stump && Math.Abs(read.Bushes[cut.Key].Cut - cut.Cut) < 0.01f && (read.Bushes[out_.Key].Lies - out_.Lies).Length < 0.01f, "bush: the save brings them back");
        world.Day = 30;

        for (var d = 0; d < 29; d++)
        {
            world.Live(1, 24, 0, 0, 0, 0);
        }

        world.Forget((x, z) => false);
        Check(!world.Bushes.ContainsKey(light.Key) && !world.Bushes.ContainsKey(cut.Key) && world.Bushes.ContainsKey(out_.Key), "bush: broken in ten days, a stump in twenty it is whole again; torn out it is not yet");
    }

    static void FireRules()
    {
        Fire Field(Func<float, float, Fuel> fuel, float wind, float rain, float seconds, out int most, out int burnt, out float head)
        {
            var fire = new Fire(fuel);
            var gone = new List<Fire.Cell>();
            fire.BurntOut += gone.Add;
            fire.Kindle(new V3(0, 100, 0), 1.2f, 6);
            most = 0;

            for (var t = 0f; t < seconds; t += 0.05f)
            {
                fire.Step(0.05f, wind, 0, rain);
                most = Math.Max(most, fire.Burning);
            }

            burnt = gone.Count;
            head = gone.Count > 0 ? gone.Max(c => c.X + 0.5f) : 0;

            return fire;
        }

        Fuel Dry(float x, float z) => new Fuel { Matter = Matter.Grass, Much = 0.8f, Y = 100 };
        Field(Dry, 0, 0, 25, out _, out var calm, out var near);
        Field(Dry, 5, 0, 25, out var windMost, out var windy, out var east);
        Field(Dry, 0, 0.9f, 25, out _, out var rained, out _);
        Field((x, z) => new Fuel { Matter = Matter.Grass, Much = 0.8f, Y = 100, State = new Matters.State { Wet = 1 } }, 0, 0, 25, out _, out var soaked, out _);
        Check(calm > 20 && windy > 20 && near > 3 && near < 12 && east > near * 1.6f, $"fire: it runs over dry grass, and faster down the wind (in 25 s {near:0.0} m in calm, {east:0.0} m in wind)");
        Check(rained < calm / 3 && soaked < calm / 3, $"fire: rain puts it out ({rained}), soaked grass hardly burns ({soaked})");
        Check(windMost <= Fire.MostCells, $"fire: never more than {Fire.MostCells} cells alight ({windMost})");
        Field((x, z) => Math.Abs(x) > 4 ? default : Dry(x, z), 3, 0, 60, out _, out var held, out _);
        Check(held > 10 && held <= 9 * 130, $"fire: bare ground stops it ({held} m²)");
        var f = Field(Dry, 0, 0, 6, out _, out _, out _);
        Check(f.Burning > 0 && f.Quench(new V3(0, 100, 0), 40) > 0 && f.Burning == 0, "fire: water puts it out");

        // The same as the one who walks the mountain throws it: on a meadow in the breeze of a clear day.
        var meadow = new LivingWorld(new Meadow { Grass = (x, z) => new Fuel { Matter = Matter.Grass, Much = 0.95f, Y = 100 } }, 10000);
        meadow.Strike(new Impact(ImpactKind.Fire, 6, new V3(0, 100, 0), Down, 1.7f));
        var story = new List<string>();
        var first = meadow.Fire.Burning;

        // By the game's own frames, sixty a second.
        for (var frame = 0; frame <= 3600; frame++)
        {
            if (frame % 600 == 0)
            {
                story.Add($"{frame / 60} s {meadow.Fire.Burning}+{meadow.Bare.Count}");
            }

            meadow.Live(1 / 60f, 0, 1.8f, 0, 0, 0);
        }

        // And until it dies of itself, in calm, in the breeze, in a strong wind, up a slope.
        string Whole(float wind, float slope, out int metres, out float seconds, out float with)
        {
            var place = new Meadow { Shape = (x, z) => 100 + x * slope };
            place.Grass = (x, z) => new Fuel { Matter = Matter.Grass, Much = 0.95f, Y = place.Shape(x, z) };
            var world = new LivingWorld(place, 10000);
            world.Strike(new Impact(ImpactKind.Fire, 6, new V3(0, 100, 0), Down, 1.7f));
            var most = 0;

            for (seconds = 0; seconds < 400 && world.Fire.Burning > 0; seconds += 0.05f)
            {
                world.Live(0.05f, 0, wind, 0, 0, 0);
                most = Math.Max(most, world.Fire.Burning);
            }

            var gone = world.Bare.Keys.Select(key => ((float)(int)(key >> 32), (float)(int)(uint)key)).ToList();
            metres = gone.Count;
            with = gone.Max(p => p.Item1);
            var back = gone.Min(p => p.Item1);
            var side = gone.Max(p => Math.Abs(p.Item2));
            // Green metres with burnt ones on all four sides.
            var has = new HashSet<(float, float)>(gone);
            var isles = 0;

            for (var z = -side; z <= side; z++)
            {
                for (var x = back; x <= with; x++)
                {
                    isles += !has.Contains((x, z)) && has.Any(p => p.Item2 == z && p.Item1 < x) && has.Any(p => p.Item2 == z && p.Item1 > x) && has.Any(p => p.Item1 == x && p.Item2 < z) && has.Any(p => p.Item1 == x && p.Item2 > z) ? 1 : 0;
                }
            }

            return $"{metres} m² in {seconds:0} s, {with:0} m ahead, {-back:0} back, {side:0} aside, {100f * isles / (metres + isles):0} % left green, {most} alight at most";
        }

        notes.Add($"fire on a meadow, metres alight + burnt out: {string.Join("; ", story)}");
        notes.Add($"fire dies of itself: calm {Whole(0, 0, out var still, out var long_, out var far0)}");
        notes.Add($"fire dies of itself: breeze {Whole(1.8f, 0, out var breeze, out _, out _)}");
        notes.Add($"fire dies of itself: wind 5 m/s {Whole(5, 0, out var blown, out _, out var far5)}");
        notes.Add($"fire dies of itself: up a slope of 27° {Whole(0, 0.5f, out var uphill, out _, out var farUp)}");
        Check(first >= 6, $"fire: thrown on a meadow it catches at once ({first} m²)");
        Check(meadow.Bare.Count > 60, $"fire: and runs on over the grass ({meadow.Bare.Count} m² in a minute)");
        Check(still > 150 && still < 2500 && long_ < 300, $"fire: on green grass it dies of itself ({still} m² in {long_:0} s)");
        Check(far5 > far0 * 1.3f && farUp > far0 * 1.1f, $"fire: it goes farther down the wind and up the slope ({far0:0}, {far5:0}, {farUp:0} m)");
    }

    /// <summary>So many seconds go by, in the engine's own steps and by its clock (a minute is an hour), without wind.</summary>
    static void For(LivingWorld world, float seconds, float rain = 0)
    {
        for (var t = 0f; t < seconds; t += 0.05f)
        {
            world.Live(0.05f, 0.05f / 60, 0, 0, rain, 0);
        }
    }

    static void ChainRules()
    {
        var place = new Meadow();
        var world = new LivingWorld(place, 10000);

        // A moon blade through three stems of bamboo and into the fourth.
        for (var i = 0; i < 6; i++)
        {
            place.Plant("Bamboo", 2 + i * 0.7f, 0, 9, 0.035f);
        }

        world.Strike(new Impact(ImpactKind.Cut, 0.16f, new V3(2, 101.2f, 0), new V3(1, 0, 0), 4), false);
        var felled = world.Trees.Values.Count(t => t.Down);
        Check(felled >= 2 && felled < 6, $"chain: a blade spends itself stem by stem ({felled} of 6 bamboos)");
        Check(world.Happenings.Count(h => h.Kind == Happening.What.TreeFell) == felled, "chain: every fall is told to the engine");
        Check(world.Soil.Squares.Count == 0, "chain: a blade at chest height leaves the ground alone");

        // The tree strikes the ground.
        world.Happenings.Clear();
        world.Landed(new V3(200, 100, 200), new V3(1, 0, 0), 14, 0.35f, 14, Matter.Pine);
        Check(world.Soil.Height(212, 200) < -0.02f && world.Soil.Height(212, 200) > -1, $"chain: a fallen pine dents the ground ({world.Soil.Height(212, 200):0.00} m)");
        Check(!world.Grows(212.5f, 200.5f) || !world.Grows(211.5f, 200.5f), "chain: and the grass under it is gone");

        // Lightning into a pine: the tree is alight, the grass catches, rain puts it out.
        place.Plant("Pine", 300, 300, 14, 0.3f);
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Lightning, 8, new V3(300.2f, 100.5f, 300), Down, 2));
        Check(world.Happenings.Any(h => h.Kind == Happening.What.TreeLit) && world.Fire.Burning > 0, "chain: lightning lights a pine and the grass at its foot");

        for (var t = 0f; t < 8; t += 0.05f)
        {
            world.Live(0.05f, 0, 2, 0, 0, 0);
        }

        var ran = world.Fire.Burning;
        Check(ran > 8 && !world.Grows(300.5f, 300.5f), $"chain: the fire runs through the grass ({ran} m² alight)");

        for (var t = 0f; t < 30; t += 0.05f)
        {
            world.Live(0.05f, 0.002f, 2, 0, 1, 0);
        }

        Check(world.Fire.Burning == 0, $"chain: rain puts it out ({world.Fire.Burning} left)");
        Check(world.Soil.StateAt(300.5f, 301.5f, out _).Burnt > 0.2f, "chain: the ground is black there");

        // A crater by the brook keeps its bank; dug through, the brook runs into it; cold freezes it, the ice bears a man and not a bear, fire opens it.
        world.Strike(new Impact(ImpactKind.Blast, 12, new V3(50, 100, 36.6f), Down, 4));
        For(world, 6);
        Check(world.Flow.DeepAt(50, 36.6f) == 0, $"chain: a crater behind a whole bank stays dry ({world.Soil.Height(50, 36.6f):0.00} m deep, its rim {world.Soil.Height(50, 38.6f):0.00})");

        for (var z = 37.2f; z < 39.6f; z += 0.4f)
        {
            world.Soil.Pit(new V3(50, 100, z), 0.7f, 0.9f, 0);
            world.Flow.Again(50, z, 1);
        }

        For(world, 60);
        var deep = world.Flow.DeepAt(50, 36.6f);
        var face = world.Flow.FaceAt(50, 36.6f) ?? 0;
        Check(deep > 0.3f && face < 99.92f && face > 99.7f, $"chain: dug through to the brook it fills, to the brook's own height ({deep:0.00} m of water, its face at {face:0.00} of 99.90)");
        Check(world.Soil.StateAt(50, 36.6f, out _).Wet > 0.8f, "chain: the ground under the water is wet");
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Cold, 4, new V3(50, face, 36.6f), Down, 3));
        var skin = world.Ice.At(50, 36.6f);
        Check(skin > 0.045f && skin < 0.075f && world.Ice.Holds(50, 36.6f, 80) && !world.Ice.Holds(50, 36.6f, 900) && world.Happenings.Any(h => h.Kind == Happening.What.WaterFroze), $"chain: cold skins it with ice ({skin * 100:0.0} cm): it bears a man, not a bear");
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Blow, 1, new V3(50, face, 36.6f), Down, 0.4f));
        Check(world.Ice.At(50, 36.6f) > 0 && world.Ice.CrackAt(50, 36.6f) > 0.2f && world.Happenings.Any(h => h.Kind == Happening.What.IceCracked) && !world.Happenings.Any(h => h.Kind == Happening.What.Splash), "chain: a light blow only cracks it, and the water under it is not touched");
        world.Strike(new Impact(ImpactKind.Fire, 9, new V3(50, face, 36.6f), Down, 3));
        Check(world.Ice.At(50, 36.6f) == 0 && world.Happenings.Any(h => h.Kind == Happening.What.Steam), "chain: fire melts it in steam");

        // By the bank a blast throws the brook's own bed up; it is wet as far as the water climbs in it, and round the place lies what was splashed.
        world.Eye = new V3(480, 102, 44);

        for (var i = 0; i < 3; i++)
        {
            world.Strike(new Impact(ImpactKind.Blast, 14, new V3(480, world.Ground(480, 42.2f), 42.2f), Down, 3));
            For(world, 1);
        }

        For(world, 8);
        int turned = 0, dry = 0;

        for (var z = 39.1f; z < 40.9f; z += Soil.Step)
        {
            for (var x = 474f; x < 486; x += Soil.Step)
            {
                var high = world.Soil.Height(x, z);

                if (high > 0.03f && world.Ground(x, z) < 99.9f + 0.12f)
                {
                    turned++;
                    dry += world.Soil.StateAt(x, z, out _).Wet < 0.4f ? 1 : 0;
                }
            }
        }

        Check(turned > 40 && dry < turned * 0.05f, $"chain: the brook's bed thrown up by a blast is wet as far as its water climbs: {dry} nodes of {turned} are dry");
        world.Eye = new V3(50, 102, 40);

        // Blown out of its pit the water comes back; far from the brook the rain fills a pit, and the sun empties it.
        var before = world.Flow.Litres(50, 36.6f, 2.5f);
        world.Strike(new Impact(ImpactKind.Blast, 6, new V3(50, face, 36.6f), Down, 2));
        var after = world.Flow.Litres(50, 36.6f, 2.5f);
        For(world, 30);
        Check(after < before * 0.8f && world.Flow.Litres(50, 36.6f, 2.5f) > before * 0.9f, $"chain: a blast throws the water out of the pit ({before:0} → {after:0} litres), and it runs in again ({world.Flow.Litres(50, 36.6f, 2.5f):0})");
        world.Strike(new Impact(ImpactKind.Blast, 12, new V3(150, 100, 150), Down, 4));

        world.Eye = new V3(140, 102, 150);
        For(world, 75, 1);
        var rained = world.Flow.DeepAt(150, 150);
        Check(rained > 0.15f && rained < 0.9f, $"chain: far from the brook the rain fills one ({rained:0.00} m in an hour and a quarter)");

        // Water poured on the ground: a pool where it falls, and it is told of.
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Water, 8, new V3(250, 100, 100), new V3(1, -0.4f, 0), 2.6f));
        For(world, 1.5f);
        var poured = world.Flow.Litres(250, 100, 9);
        Check(poured > 75 && poured < 125, $"chain: water of the hand is there on the ground after it ({poured:0} litres of 120)");

        // A boulder in the way of a blast.
        place.Rocks.Add(new StoneNear { Key = LivingWorld.KeyOf(400, 400), At = new V3(400, 100.5f, 400), Size = 1.2f });
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Blast, 30, new V3(399, 100, 400), Down, 5));
        var split = world.Happenings.FirstOrDefault(h => h.Kind == Happening.What.StoneSplit);
        Check(split.Key == LivingWorld.KeyOf(400, 400) && split.Count >= 5 && split.Dir.X > 0.5f, $"chain: a blast splits the boulder beside it into {split.Count}, away from itself");

        // Dig it out from under a stone and it rolls in; one that stands beside the pit stays.
        place.Rocks.Clear();
        place.Rocks.Add(new StoneNear { Key = LivingWorld.KeyOf(430, 400), At = new V3(430, 100.3f, 400), Size = 1.1f, Low = 99.9f });
        place.Rocks.Add(new StoneNear { Key = LivingWorld.KeyOf(434.5f, 400), At = new V3(434.5f, 100.3f, 400), Size = 1.1f, Low = 99.9f });
        world.Happenings.Clear();

        world.Soil.Pit(new V3(428.2f, 100, 400), 1.6f, 0.3f);
        world.Undermined(new V3(428.2f, 100, 400), 2);
        var stands = world.Happenings.All(h => h.Kind != Happening.What.StoneMoved);
        world.Soil.Pit(new V3(429.3f, 100, 400), 1.6f, 0.5f);
        world.Undermined(new V3(429.3f, 100, 400), 2);
        var rolls = world.Happenings.Where(h => h.Kind == Happening.What.StoneMoved).ToArray();
        Check(stands && rolls.Length == 1 && rolls.All(h => h.Key == LivingWorld.KeyOf(430, 400)) && rolls[0].Dir.X <= 0.01f, $"chain: a stone whose bed is dug away rolls into the pit ({rolls.Length} times told, towards {(rolls.Length > 0 ? rolls[0].Dir.X : 0):0.0}), the one beside it stays");

        // Fire in the grass climbs the dry trees and leaves the green giant; rain puts them out; what burnt through falls.
        place.Grove.Clear();
        place.Plant("deadwood", 700, 700, 9, 0.2f, true);
        place.Plant("camphor", 703, 700, 40, 1.3f);
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Fire, 6, new V3(698, 100, 700), new V3(1, 0, 0), 3));

        for (var i = 0; i < 600; i++)
        {
            world.Live(0.1f, 0, 1.5f, 0, 0, 0);
        }

        var dead = world.Trees.TryGetValue(LivingWorld.KeyOf(700, 700), out var burnt) ? burnt : null;
        var giant = world.Trees.TryGetValue(LivingWorld.KeyOf(703, 700), out var green) ? green : null;
        Check(dead != null && dead.State.Burnt > 0.75f && dead.Leaves <= 0.01f && dead.Down && dead.Fell.X > 0.9f, $"chain: fire in the grass takes the dry tree, it burns through and falls with the wind (burnt {dead?.State.Burnt:0.00}, down {dead?.Down})");
        Check(giant == null || giant.State.Burnt == 0, "chain: a green giant stands through a grass fire");
        place.Plant("pine", 760, 700, 22, 0.35f);
        world.Strike(new Impact(ImpactKind.Lightning, 7, new V3(760, 101, 700), Down, 2));
        var lit = world.Alight.Count;
        world.Live(4, 0, 0, 0, 0, 0);
        var early = world.Trees[LivingWorld.KeyOf(760, 700)].State.Burnt;
        world.Strike(new Impact(ImpactKind.Water, 6, new V3(760, 101, 700), Down, 4));
        Check(lit == 1 && early > 0.03f && early < 0.3f && world.Alight.Count == 0, $"chain: lightning sets a pine alight, water puts it out ({early:0.00} burnt)");

        // Cold on the brook makes ice that bears a man; fire breaks it; the bed is never dug.
        world.Happenings.Clear();
        world.Strike(new Impact(ImpactKind.Cold, 5, new V3(800, 100, 40), Down, 3));
        var floe = world.Ice.At(800, 40);
        var edge = world.Ice.At(802.6f, 40);
        Check(world.Ice.Holds(800, 40, 80) && !world.Ice.Holds(800, 40, 1500) && edge < floe * 0.6f, $"chain: cold lays ice on the brook ({floe * 100:0.0} cm in the middle, {edge * 100:0.0} near the edge): it bears a man, not a cart");
        world.Strike(new Impact(ImpactKind.Cold, 5, new V3(804, 100, 40), Down, 3));
        Check(world.Ice.At(802, 40) > edge && world.Ice.At(804, 40) > 0.04f, "chain: two blows of cold side by side make one field of ice");
        world.Strike(new Impact(ImpactKind.Fire, 9, new V3(800, 100, 40), Down, 3));
        Check(world.Ice.At(800, 40) == 0 && world.Happenings.Any(h => h.Kind == Happening.What.Steam), "chain: fire melts it");

        // A man walks out on thick ice; where it is thin it breaks under him, and what broke off goes down the brook.
        world.Strike(new Impact(ImpactKind.Cold, 12, new V3(860, 100, 40), Down, 4));
        var firm = world.Trod(new V3(860, 99.9f, 40), 80 * 1.2f);
        var out_ = 860f;

        while (world.Ice.At(out_, 40) > 0.03f)
        {
            out_ += 0.1f;
        }

        world.Happenings.Clear();
        var broke = world.Trod(new V3(out_, 99.9f, 40), 80 * 1.2f);
        var pieces = world.Ice.Floes.Count;
        var from = pieces > 0 ? world.Ice.Floes[0].At.X : 0;
        Check(firm == Ice.Tread.Firm && broke == Ice.Tread.Breaks && pieces >= 3 && world.Ice.At(out_, 40) < 0.02f && world.Happenings.Any(h => h.Kind == Happening.What.IceBroke && h.Count == pieces), $"chain: the ice bears a man in the middle and breaks under him {out_ - 860:0.0} m out, into {pieces} pieces");
        For(world, 8);
        Check(world.Ice.Floes.Count == pieces && world.Ice.Floes.Any(f => f.At.X > from + 1.5f), $"chain: a floe has gone {world.Ice.Floes.Max(f => f.At.X) - from:0.0} m down the brook in eight seconds");

        // From the bank the cold reaches the water by it, and lays no ice where there is none.
        world.Strike(new Impact(ImpactKind.Cold, 12, new V3(700, 100, 43), Down, 4));
        Check(world.Ice.At(700, 40.5f) > 0.03f && world.Ice.At(700, 43.5f) == 0, $"chain: cold on the bank skins the brook beside it ({world.Ice.At(700, 40.5f) * 100:0} cm), not the ground");
        var sheets = world.Ice.Sheets.Count;
        world.Strike(new Impact(ImpactKind.Cold, 12, new V3(700, 100, 300), Down, 4));
        Check(world.Ice.At(700, 300) == 0 && world.Ice.Sheets.Count == sheets, "chain: far from any water cold makes no ice");
        world.Strike(new Impact(ImpactKind.Blast, 20, new V3(800, 100, 40), Down, 4));
        Check(world.Soil.Height(800, 40) == 0 && world.Happenings.Any(h => h.Kind == Happening.What.Splash), "chain: a blast on the brook throws water, not its bed");

        // A blade that goes through a sapling has strength left for the next.
        place.Plant("bamboo", 900, 900, 12, 0.05f);
        var on = world.Strike(new Impact(ImpactKind.Cut, 3, new V3(900, 101.2f, 900), new V3(1, 0, 0), 0.8f), false);
        Check(on > 0.5f && on < 3 && world.Trees[LivingWorld.KeyOf(900, 900)].Down, $"chain: the blade flies on through a bamboo stem with {on:0.0} of 3 left");

        // The save, and a spoilt one.
        world.Day = 9;
        var saved = world.Save();
        var read = new LivingWorld(place, 10000) { Day = 9 };
        read.Load(saved);
        Check(read.Trees.Count == world.Trees.Count && read.Trees.Values.Count(t => t.Down) == world.Trees.Values.Count(t => t.Down) && read.Stones.Count == world.Stones.Count && Math.Abs(read.Flow.Whole() - world.Flow.Whole()) < 20 + world.Flow.Whole() * 0.03
            && read.Grows(300.5f, 300.5f) == world.Grows(300.5f, 300.5f) && Math.Abs(read.Soil.Height(50, 37.5f) - world.Soil.Height(50, 37.5f)) < 0.02f, "chain: the save brings all of it back");
        var (kx, kz) = LivingWorld.PlaceOf(LivingWorld.KeyOf(-9876.5f, 1234.4f));
        Check(Math.Abs(kx + 9876.5f) < 0.01f && Math.Abs(kz - 1234.4f) < 0.01f, $"chain: a tree's name tells where it stands ({kx:0.0}, {kz:0.0})");
        read.Day = 60;
        Check(read.Forget((x, z) => true) == 0 && read.Trees.Count > 0 && read.Forget((x, z) => false) > 0 && read.Trees.Count == 0, "chain: old wounds of the woods close where nobody looks");
        read.Load(saved.Substring(0, saved.Length / 2));
        read.Load(saved.Replace(";", ","));
        read.Load(null);
        Check(read.Trees.Count == 0 && read.Soil.Squares.Count == 0, "chain: a spoilt save leaves the world whole");
        notes.Add($"living: the test meadow's save is {saved.Length / 1024} KB");

        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 200; i++)
        {
            world.Strike(new Impact((ImpactKind)(i % 9), 5, new V3(600 + i * 3, 100, 600), new V3(1, -1, 0), 3));
        }

        Check(watch.ElapsedMilliseconds < 600, $"chain: two hundred strikes in {watch.ElapsedMilliseconds} ms");
        notes.Add($"living: two hundred strikes take {watch.ElapsedMilliseconds} ms");
    }
}
