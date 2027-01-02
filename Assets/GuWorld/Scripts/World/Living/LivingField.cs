using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// The living world on the engine's side. It carries every force of the game to the rules
    /// (<see cref="LivingWorld"/>, Core/Living), tells them what stands and grows round a point, and shows what
    /// they decided: the ground opened (<see cref="SoilPatches"/>), trees cut, falling and burning
    /// (<see cref="Felling"/>), stones rolling and split (<see cref="Splitting"/>), running water (<see cref="FlowSheets"/>)
    /// and ice (<see cref="IceSheets"/>), flames, leaves and dust (<see cref="LivingFx"/>), the small life (<see cref="Wildlife"/>). It works round the hero
    /// only; what lies far keeps its wounds in the save and is not drawn.
    ///
    /// A new skill needs nothing here: <see cref="Cast"/> makes its force out of its path, shape and numbers.
    /// </summary>
    public class LivingField : MonoBehaviour, ILivingPlace
    {
        public static LivingField Instance { get; private set; }

        /// <summary>Forces farther than this from the hero are not felt.</summary>
        const float Reach = 220;

        public LivingWorld Rules { get; private set; }
        public LivingFx Fx { get; private set; }
        public Wildlife Life { get; private set; }

        WorldPlan plan;
        SoilPatches soil;
        Felling felling;
        Thickets thickets;
        Crumbs crumbs;
        Splitting splitting;
        FlowSheets waters;
        IceSheets ice;
        readonly GroundMap ground = new GroundMap();
        static readonly int RainId = Shader.PropertyToID("_GuRain");
        Elapsed clock;
        float scorch;
        readonly float[] weights = new float[Surface.Layers];
        readonly List<Forest.Stand> stands = new List<Forest.Stand>();

        public static LivingField Make(Transform parent, WorldPlan plan)
        {
            var root = new GameObject("Living world");
            root.transform.SetParent(parent, false);
            var field = root.AddComponent<LivingField>();
            field.plan = plan;
            EarthLook.Tell();
            field.Rules = new LivingWorld(field, Regions.Edge);

            if (Massif.On)
            {
                field.Rules.Warmth = Seasons.Warmth;
            }

            field.Fx = LivingFx.Make(root.transform);
            field.soil = new SoilPatches(field, root.transform);
            field.felling = new Felling(field, root.transform);
            field.thickets = new Thickets(field, field.felling);
            field.crumbs = new Crumbs(field, field.Fx.Lumps);
            field.splitting = new Splitting(field, root.transform);
            field.waters = new FlowSheets(field, root.transform);
            field.Rules.Reach = 120;
            field.ice = new IceSheets(field, root.transform);
            field.Life = Wildlife.Make(root.transform, plan);
            Instance = field;

            if (Game.Session != null)
            {
                field.Rules.Day = Game.Session.State.Day;
                field.Rules.Load(Game.Session.State.Living);
                Game.Session.Dawn += field.Dawn;
            }

            field.Restore();

            return field;
        }

        void OnDestroy()
        {
            if (Game.Session != null)
            {
                Game.Session.Dawn -= Dawn;
            }

            soil?.Close();
            waters?.Close();
            Horizon.Close();
            ground.Close();
            Thaws.Close();

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Everything that was done to the land is undone: this field goes with all that lies about, and another is made.</summary>
        public static void Renew()
        {
            var was = Instance;

            if (was == null)
            {
                return;
            }

            var (parent, plan) = (was.transform.parent, was.plan);

            foreach (var terrain in was.soil.Holed)
            {
                Streamer.Tell(terrain);
            }

            foreach (var key in new List<long>(Forest.Gone))
            {
                Forest.Whole(key);
            }

            Forest.Hidden.Clear();
            Flights.End();
            Phenomena.End();
            Shots.End();
            DestroyImmediate(was.gameObject);
            Make(parent, plan);
            Forest.Again();
            GrassField.Again();
        }

        /// <summary>After a load: what was felled and split is left out of the woods until its own remains are made near the hero.</summary>
        void Restore()
        {
            foreach (var tree in Rules.Trees.Values)
            {
                if (tree.Down)
                {
                    Forest.Hidden.Add(tree.Key);
                    Forest.Gone.Add(tree.Key);
                }
            }

            foreach (var stone in Rules.Stones.Values)
            {
                if (stone.Broken)
                {
                    Forest.Hidden.Add(stone.Key);
                    Forest.Gone.Add(stone.Key);
                }
            }

            foreach (var bush in Rules.Bushes.Values)
            {
                if (bush.Form != BushForm.Whole)
                {
                    Forest.Hidden.Add(bush.Key);
                }
            }

            Forest.Again();
        }

        void Dawn(int day)
        {
            Rules.Day = day;
            var hero = Game.Focus;
            var before = new List<long>(Forest.Gone);
            var hidden = new List<long>(Forest.Hidden);

            if (Rules.Forget((x, z) => (x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) < Reach * Reach) > 0)
            {
                foreach (var key in before.Count >= hidden.Count ? before : hidden)
                {
                    if (!Rules.Trees.ContainsKey(key) && !Rules.Stones.ContainsKey(key) && !Rules.Bushes.ContainsKey(key) && !splitting.Holds(key))
                    {
                        Forest.Whole(key);
                    }
                }
            }

            GrassField.Again();
        }

        /// <summary>For the save: everything that changed, as text.</summary>
        public static string Saved(string before) => Instance != null ? Instance.Rules.Save() : before ?? "";

        // ------------------------------------------------------------------ Forces in

        public static V3 To(Vector3 v) => new V3(v.x, v.y, v.z);
        public static Vector3 From(V3 v) => new Vector3(v.X, v.Y, v.Z);

        /// <summary>Any force upon the world. Returns what is left of it after the trees and stones in its way.</summary>
        /// <param name="ground">Whether it touches the ground (a blade flying at chest height does not).</param>
        public static float Strike(Impact force, bool ground = true)
        {
            var field = Instance;

            if (field == null || force.Power <= 0 || Rooms.Inside || Aperture.Inside)
            {
                return force.Power;
            }

            if (Game.Someone && (Game.Focus - From(force.At)).sqrMagnitude > Reach * Reach)
            {
                return force.Power;
            }

            // A cave's rock answers for itself; cold let go deep in the water makes a block of ice there, not a crust far over it.
            var left = Hollows.Struck(force) || force.Kind == ImpactKind.Cold && field.Rules.Water(force.At.X, force.At.Z) is float face && face - force.At.Y > 1.3f && Phenomena.Floes(From(force.At), force.Power, force.Radius, face) ? 0 : field.Rules.Strike(force, ground);

            if (Thaws.Feel(force) && force.Kind == ImpactKind.Fire)
            {
                // The snow it melts is water there.
                field.Rules.Soil.Splashed(force.At, force.Radius * 0.9f);
            }

            field.Fx.Shock(force);
            field.splitting.Push(force);
            field.felling.Logs.Strike(force);
            field.Fx.Loose.Strike(force, field);
            Felt?.Invoke(force);

            return left;
        }

        /// <summary>Told of every force, after the world has answered it: what stays in the world a while answers too (<see cref="Phenomena"/>).</summary>
        public static event System.Action<Impact> Felt;

        /// <summary>A blade comes by, for so many metres of its flight: the grass, trees, bushes, stones and all that lies loose there are cut. Returns the strength it has left.</summary>
        public static float Fly(Impact blade)
        {
            var field = Instance;

            if (field == null || blade.Power <= 0 || blade.Flies <= 0)
            {
                return blade.Power;
            }

            field.Rules.Sweep(blade.At, blade.At + blade.Dir * blade.Flies, blade.Edge, blade.Radius, blade);
            var left = field.Rules.Strike(blade, false);
            field.splitting.Push(blade);
            field.felling.Logs.Strike(blade);
            field.Fx.Loose.Strike(blade, field);
            Felt?.Invoke(blade);

            return left;
        }

        /// <summary>A blade has come to the ground, the rock or the water.</summary>
        public static void Scar(Impact blade)
        {
            var field = Instance;

            if (field == null || blade.Power <= 0)
            {
                return;
            }

            blade.Flies = 0;

            if (!Hollows.Struck(blade))
            {
                field.Rules.Scar(blade);
            }

            field.Fx.Shock(blade);
            field.felling.Logs.Wake(From(blade.At), blade.Radius + 2, 0.3f);
        }

        /// <summary>A stone is thrown that was not there before.</summary>
        public static void Hurl(Vector3 at, Vector3 speed, float size) => Instance?.splitting.Hurl(at, speed, size);

        /// <summary>A Gu's skill as it reaches the world: its force comes from its own path, shape and numbers.</summary>
        public static float Cast(Cast cast, Vector3 at, Vector3 way, bool ground = true, float share = 1)
        {
            if (cast == null || Instance == null)
            {
                return 0;
            }

            var force = Carried(cast, at, way, share);

            if (force.Kind != ImpactKind.Cut || Mathf.Abs(way.normalized.y) < 0.75f)
            {
                return Strike(force, ground);
            }

            if (cast.Skill.Shape != SkillShape.Nova && cast.Skill.Shape != SkillShape.Blink)
            {
                // A blade from above comes down aslant.
                var to = Quaternion.Euler(0, Random.Range(0, 360), 0) * Vector3.forward;

                return Strike(Carried(cast, at, to * 0.8f + Vector3.down * 0.6f, share), ground);
            }

            // A ring of blades: eight of them, outward.
            var reach = Mathf.Max(1, cast.Skill.Radius);

            for (var i = 0; i < 8; i++)
            {
                var to = Quaternion.Euler(0, i * 45, 0) * Vector3.forward;
                var one = Carried(cast, at + to * reach * 0.5f + Vector3.up * 0.7f, to, share * 0.5f);
                one.Radius = reach * 0.4f;
                Strike(one, false);
            }

            return 0;
        }

        /// <summary>A breath or a wave before the hero (<see cref="SkillShape.Cone"/>): three forces, wider the farther they go.</summary>
        public static void Breath(Cast cast, Vector3 from, Vector3 aim)
        {
            for (var i = 0; i < 3; i++)
            {
                var far = cast.Range * (0.25f + 0.3f * i);
                var at = from + aim * far;
                at.y = Game.Ground(at).y + 0.5f;
                var one = Carried(cast, at, aim, 0.6f);
                one.Radius = Mathf.Max(0.8f, far * Mathf.Tan(Mathf.Min(60, cast.Skill.Radius) * Mathf.Deg2Rad) * 0.8f);
                Strike(one);
            }
        }

        /// <summary>A skill's force, to be carried by a flying thing (<see cref="Projectile.Carry"/>).</summary>
        public static Impact Carried(Cast cast, Vector3 at, Vector3 way, float share = 1)
        {
            var force = Impact.Of(cast.Skill, cast.Def.Path, cast.Power * share, To(at), To(way));

            if (force.Kind == ImpactKind.Cut)
            {
                // Some blades fly level, some aslant: the cut on the trunk follows.
                var slant = Quaternion.AngleAxis(Random.Range(-32f, 32f), way.sqrMagnitude > 0.001f ? way : Vector3.forward) * From(force.Edge);
                force.Edge = To(slant);
            }

            return force;
        }

        // ------------------------------------------------------------------ What the rules ask of the place

        public float Land(float x, float z) => Streamer.Instance != null ? Streamer.Instance.Base(new Vector3(x, 0, z)) : plan.Land.Height(x, z);

        /// <summary>How much lower (or higher) the ground is than the land's own height; 0 almost everywhere.</summary>
        public static float Dug(float x, float z) => Instance != null && Instance.Rules != null && Instance.Rules.Soil.Squares.Count > 0 ? Instance.Rules.Dug(x, z, Instance.Rules.Rocks.All.Count > 0 ? Instance.Land(x, z) : 0) : 0;

        /// <summary>What lies under a place, from the top down.</summary>
        public int Bed(float x, float z)
        {
            if (!Massif.On)
            {
                return Beds.Old;
            }

            return Beds.At(plan.Waters, x, z, plan.Land.Height(x, z), Mathf.Atan(plan.Land.Slope(x, z)) * Mathf.Rad2Deg);
        }

        public void TreesNear(V3 at, float radius, List<TreeNear> into)
        {
            stands.Clear();
            Forest.Near(From(at), radius, true, stands);

            foreach (var s in stands)
            {
                into.Add(NearOf(s));
            }
        }

        /// <summary>A tree as the rules take it: where it stands, how thick it is, its limbs.</summary>
        public static TreeNear NearOf(in Forest.Stand s)
        {
            var lean = s.Thing.Lean / 60;
            var kind = Core.Gen.Flora.Trees.All[s.Thing.Species].Id;

            return new TreeNear
            {
                Key = s.Key,
                Kind = kind,
                Foot = To(s.At),
                Height = s.Height,
                Radius = Mathf.Max(0.03f, s.Radius),
                Dead = kind is "deadwood" or "snag",
                Lean = new V3(Mathf.Cos(s.Thing.LeanTo * Mathf.Deg2Rad) * lean, 0, Mathf.Sin(s.Thing.LeanTo * Mathf.Deg2Rad) * lean),
                Shape = TreeShape.Of(s.Tree?.Model),
                East = To(s.Turn * Vector3.right),
                Up = To(s.Turn * Vector3.up),
                North = To(s.Turn * Vector3.forward),
                Scale = Mathf.Max(0.01f, s.Scale),
            };
        }

        /// <summary>The tree a place belongs to (<see cref="Felling.TreeAt"/>).</summary>
        public static bool TreeAt(Vector3 at, out Forest.Stand found)
        {
            found = default;

            return Instance != null && Instance.felling.TreeAt(at, out found);
        }

        /// <summary>The trunk a force as wide as this meets beside the look, nearer than `far` (<see cref="Felling.TrunkOn"/>).</summary>
        public static bool TrunkOn(Vector3 eye, Vector3 way, float wide, ref float far, out Vector3 at)
        {
            at = eye;

            return Instance != null && Instance.felling.TrunkOn(eye, way, wide, ref far, out at);
        }

        /// <summary>The bough a look falls on, nearer than `far` (<see cref="Felling.LimbOn"/>).</summary>
        public static bool LimbOn(Vector3 eye, Vector3 way, ref float far, out Vector3 at)
        {
            at = eye;

            return Instance != null && Instance.felling.LimbOn(eye, way, ref far, out at);
        }

        public void StonesNear(V3 at, float radius, List<StoneNear> into)
        {
            stands.Clear();
            Forest.Near(From(at), radius, false, stands);

            foreach (var s in stands)
            {
                if (!Forest.Gone.Contains(s.Key))
                {
                    into.Add(new StoneNear { Key = s.Key, At = To(s.At + Vector3.up * s.Height * 0.4f), Size = s.Radius, Low = s.At.y });
                }
            }

            splitting.Near(From(at), radius, into);
        }

        readonly List<Forest.Shrub> shrubs = new List<Forest.Shrub>();

        public void BushesNear(V3 at, float radius, List<BushNear> into)
        {
            shrubs.Clear();
            Forest.Shrubs(From(at), radius, shrubs);

            foreach (var s in shrubs)
            {
                // Its foot is set a little into the ground.
                var bush = new BushNear { Key = s.Key, Kind = s.Kind, Foot = To(s.At + Vector3.up * 0.05f), Height = s.Height, Width = s.Width };

                if (Shrubs.Gap(bush, at) <= radius)
                {
                    into.Add(bush);
                }
            }
        }

        /// <summary>Whether there is still something of a hurt bush where it grew.</summary>
        public bool Bushes(long key) => !Rules.Bushes.TryGetValue(key, out var bush) || bush.Form != BushForm.Gone && bush.Form != BushForm.Uprooted;

        /// <summary>A bush with leaves or twigs to burn over a metre of the ground.</summary>
        bool Bushy(float x, float z)
        {
            shrubs.Clear();
            Forest.Shrubs(new Vector3(x, 0, z), 0.1f, shrubs);

            foreach (var s in shrubs)
            {
                if (Shrubs.Woody(s.Kind) && (!Rules.Bushes.TryGetValue(s.Key, out var bush) || bush.Stands))
                {
                    return true;
                }
            }

            return false;
        }

        public Fuel Growth(float x, float z)
        {
            var p = new Vec2(x, z);
            var fuel = new Fuel { Y = Rules.Ground(x, z) };

            if (plan.Waters.Wet(p, out _) || (plan.Roads.Nearest(p, out var road, out _, out var half, out _) && road < half + 0.4f))
            {
                return fuel;
            }

            if (Bushy(x, z))
            {
                fuel.Matter = Matter.Bush;
                fuel.Much = 0.95f;

                return fuel;
            }

            // What lies under the snow does not burn.
            var clear = Massif.On ? 1 - Mathf.Clamp01(Seasons.Deep(new Vector3(x, fuel.Y, z)) / 0.04f) : 1;

            if (clear <= 0)
            {
                return fuel;
            }

            plan.Surface.Paint(p, plan.Land.Height(x, z), plan.Land.Slope(x, z), weights);
            var grass = weights[Surface.Grass];
            var floor = weights[Surface.ForestFloor] + weights[Surface.Moss] * 0.4f;

            if (plan.Waters.Nearest(p, out var water, out _, out var width, out _) && water < width * 0.5f + 3)
            {
                fuel.Matter = Matter.Reeds;
                fuel.Much = 0.55f * clear;
            }
            else if (grass >= floor)
            {
                fuel.Matter = Matter.Grass;
                fuel.Much = Mathf.Clamp01(grass * 0.95f) * clear;
            }
            else
            {
                // Fallen leaves, needles, ferns: they burn low and slow.
                fuel.Matter = Matter.Leaves;
                fuel.Much = Mathf.Clamp01(floor * 0.45f) * clear;
            }

            return fuel;
        }

        /// <summary>The great fall's edge: past it there is no river in the air (ice used to hang there in plates).</summary>
        public static Cataract Over;

        public float? Stream(float x, float z, float reach)
        {
            var p = new Vec2(x, z);
            var edge = Over;

            foreach (var pool in plan.Waters.Pools)
            {
                // (Its land eases up so slowly that it comes out of the water nine metres past its radius.)
                if (Vec2.Distance(p, pool.At) < pool.Radius + (reach > 1 ? Mathf.Max(reach, Waters.Pool.Rim) : reach))
                {
                    return pool.Level + Seasons.Brook;
                }
            }

            if (plan.Waters.Nearest(p, out var distance, out var level, out var width, out var which))
            {
                // By the time of the year it stands higher or lower, and where it is higher it is wider.
                var rise = !Massif.On ? 0 : plan.Waters.Rivers[which].Def.Id == Massif.Great ? Seasons.River : Seasons.Brook;

                if (distance < width * 0.5f + reach + Mathf.Max(0, rise) * 5)
                {
                    return edge != null && edge.Over(x, z) ? (float?)null : level + rise;
                }
            }

            return Marshy(x, z) ? Massif.MarshLevel : (float?)null;
        }

        public float Silt(float x, float z, float reach)
        {
            return Massif.On && plan.Waters.Nearest(new Vec2(x, z), out var far, out _, out var wide, out var which) && far < wide * 0.5f + reach && plan.Waters.Rivers[which].Def.Id == Massif.Great ? 1 : 0;
        }

        /// <summary>Within the hollow of the black marsh: wherever the land there is lower than its water, it is under it.</summary>
        static bool Marshy(float x, float z) => Massif.On && Massif.InMarsh(x, z);

        public (float east, float north, float chill) Current(float x, float z)
        {
            var p = new Vec2(x, z);

            foreach (var pool in plan.Waters.Pools)
            {
                if (Vec2.Distance(p, pool.At) < pool.Radius)
                {
                    // Where the fall comes down into it, it never comes to rest.
                    foreach (var fall in plan.Waters.Falls)
                    {
                        if (Vec2.Distance(p, fall.Foot) < 14 + fall.Width * 0.5f)
                        {
                            return (0, 0, 0.3f);
                        }
                    }

                    return (0, 0, 1);
                }
            }

            if (!plan.Waters.Nearest(p, out var distance, out _, out var width, out _) || distance > width * 0.5f)
            {
                return (0, 0, 1);
            }

            var way = plan.Waters.Way(p, out var falls);
            // By its bank it runs at a third of what it does in the middle.
            var fast = (0.5f + Mathf.Sqrt(Mathf.Clamp(falls, 0, 0.3f)) * 3.2f) * Mathf.Lerp(1, 0.33f, distance / Mathf.Max(1, width * 0.5f));

            return (way.X * fast, way.Z * fast, width > 12 ? 0.6f : falls > 0.5f ? 0.3f : 0.8f);
        }

        /// <summary>Somebody of this weight sets a foot at a place. Returns how the ice takes it: none there, firm, creaking, or through it.</summary>
        /// <param name="adds">What the step adds to the weight: 1.2 at a walk, 1.6 at a run, 3 in landing.</param>
        public static Ice.Tread Tread(Vector3 at, float kilograms, float adds)
        {
            if (Hollows.In(at + Vector3.up * 0.3f))
            {
                return default;
            }

            var field = Instance;

            if (field == null || field.Rules == null || field.Rules.Ice.Sheets.Count == 0)
            {
                return Ice.Tread.None;
            }

            return field.Rules.Trod(To(at), kilograms * adds);
        }

        /// <summary>How loud the water that runs in ditches and over brims is at a place, 0–1.</summary>
        public static float Murmur(Vector3 at)
        {
            var flow = Instance != null && Instance.Rules != null ? Instance.Rules.Flow : null;

            if (flow == null || flow.Running == 0)
            {
                return 0;
            }

            var loud = 0f;

            foreach (var sheet in flow.Sheets.Values)
            {
                if (!sheet.Runs || sheet.Fast < 0.15f)
                {
                    continue;
                }

                float x = flow.CornerOf(sheet.X) + Flow.Side / 2 - at.x, z = flow.CornerOf(sheet.Z) + Flow.Side / 2 - at.z;
                loud = Mathf.Max(loud, Mathf.Clamp01(1 - Mathf.Sqrt(x * x + z * z) / 28) * Mathf.Clamp01(sheet.Fast * 0.6f) * 0.55f);
            }

            return loud;
        }

        /// <summary>How high the river, the brook, the pool or the marsh stands at a place; not a number where there is none.</summary>
        public static float Stands(float x, float z) => Instance != null && Instance.plan != null && Instance.Stream(x, z, 2.4f) is float level ? level : float.NaN;

        /// <summary>What one sees of the earth at a place: the face of the water where that stands over the ground, else the ground.</summary>
        public static float Top(float x, float z)
        {
            var ground = Ground.SampleHeight(new Vector3(x, 0, z));

            return Instance != null && Instance.Rules != null && Instance.Rules.Water(x, z) is float face ? Mathf.Max(ground, face) : ground;
        }

        /// <summary>Where a look meets open water before anything else: its face, not the bed under it. `far` is brought nearer.</summary>
        public static bool WaterOn(Vector3 eye, Vector3 way, ref float far)
        {
            var rules = Instance != null ? Instance.Rules : null;

            if (rules == null || way.y > -0.01f)
            {
                return false;
            }

            for (var t = 0.4f; t < far + 0.4f; t += 0.4f)
            {
                var at = eye + way * Mathf.Min(t, far);

                if (!(rules.Water(at.x, at.z) is float face) || at.y > face)
                {
                    continue;
                }

                // Back to where it went in; over a hand of water it is the ground that is struck.
                var to = Mathf.Max(0.3f, Mathf.Min(t, far) - (face - at.y) / -way.y);
                at = eye + way * to;

                if (face - Ground.SampleHeight(at) < 0.1f)
                {
                    continue;
                }

                far = to;

                return true;
            }

            return false;
        }

        /// <summary>How deep the water stands at a place that ran there (a river's own is not told of), metres.</summary>
        public static float Deep(float x, float z) => Instance != null && Instance.Rules != null ? Instance.Rules.Flow.DeepAt(x, z) : 0;

        /// <summary>How high the grass stands at a point (1 whole, 0 none), and how much lower the ground is.</summary>
        public static float Growth01(float x, float z, out float down)
        {
            down = 0;
            var field = Instance;

            if (field == null || field.Rules == null)
            {
                return 1;
            }

            down = Dug(x, z);

            // In a pit nothing grows; through the spoil every third tuft.
            if (down < -0.05f || down > 0.16f || down > 0.03f && Mathf.Repeat(x * 7.13f + z * 3.71f, 1) > 0.33f)
            {
                return 0;
            }

            if (field.Rules.Bare.Count == 0 || field.Rules.Grows(x, z))
            {
                return 1;
            }

            // Mown: stubble. Burnt: what is left of the stems, black (the grass's shader singes it). Buried: nothing.
            var state = field.Rules.Soil.StateAt(x, z, out _);

            return Mathf.Abs(down) > 0.04f ? 0 : state.Burnt > 0.25f ? 0.17f : 0.22f;
        }

        // ------------------------------------------------------------------ Every frame

        /// <summary>The wind now, metres a second: it turns with the hours and rises with the sky.</summary>
        public static Vector2 Wind
        {
            get
            {
                // A storm over the mountain is a blizzard where it is cold: it blows there all the same.
                var sky = Massif.On ? Atmosphere.Whole : Atmosphere.Sky;
                var speed = sky == Sky.Storm ? 10f : sky == Sky.Rain ? 4.5f : sky == Sky.Fog ? 0.4f : sky == Sky.Cloudy ? 3f : sky == Sky.Snow ? 3.5f : 1.8f;
                var day = Game.Session != null ? Game.Session.State.Day : 1;
                var way = day * 2.4f + Atmosphere.Hour * 0.21f + Mathf.Sin(Time.time * 0.05f) * 0.5f;

                return new Vector2(Mathf.Cos(way), Mathf.Sin(way)) * speed * (0.8f + 0.2f * Mathf.Sin(Time.time * 0.37f));
            }
        }

        public static float RainNow => Atmosphere.Sky == Sky.Storm ? Mathf.Clamp01(Atmosphere.Gloom * 1.2f) : Atmosphere.Sky == Sky.Rain ? Mathf.Clamp01(Atmosphere.Gloom) * 0.65f : 0;

        void Update()
        {
            if (!Game.Playing || Game.Session == null)
            {
                return;
            }

            var hero = Game.Focus;
            var hours = Mathf.Clamp(clock.Next(Game.Session.State.Day, Atmosphere.Hour), 0, 240);
            var wind = Wind;
            float frost;

            if (Massif.On)
            {
                var warmth = Seasons.Warmth(hero.y);
                var dry = Seasons.Dry(hero);
                frost = Mathf.Clamp01((1 - warmth) / 8) * 0.7f;
                Rules.FireStrong = Climate.Fire(warmth);
                Rules.FireLasts = Rules.Fire.Lasts = Climate.Lasts(warmth);
                Rules.Fire.Runs = Climate.Runs(warmth, dry);
                Rules.FireClimbs = Climate.Climbs(warmth, dry);
            }
            else
            {
                frost = Atmosphere.Sky == Sky.Snow ? 0.7f : hero.y > Weather.SnowLine + 120 ? 0.35f : 0;
            }

            var dt = Time.deltaTime;
            var eye = Game.Rig != null ? Game.Rig.transform.position : hero;
            Rules.Eye = To(eye);
            Rules.Live(dt, hours, wind.x, wind.y, RainNow, frost);

            if (Rules.Happenings.Count > 0)
            {
                Show();
            }

            // The river has risen or gone down by a finger since: what was dug beside it finds its level anew.
            if (Mathf.Abs(Seasons.River - stood) > 0.015f)
            {
                stood = Seasons.River;
                Rules.Flow.Relevel();
            }

            soil.Update(hero);
            ground.Update(Rules.Soil, hero);
            Remains.Update();
            Shader.SetGlobalFloat(RainId, RainNow);
            felling.Update(hero, dt);
            thickets.Update(hero, dt);
            splitting.Update(hero, dt);
            Horizon.Update(eye);
            waters.Update(Rules.Flow, eye);
            ice.Update(hero);
            Fx.Fire(Rules, felling, hero, wind, RainNow, dt);
            Fx.Smoulder(Rules, hero, wind, RainNow, dt);
            crumbs.Update(eye);
            Warms(dt);
            Thaws.Update(hero, hours);
            Scorch(dt);
            Thunder(hero, dt);
        }

        float warms;

        /// <summary>What burns melts the snow round it.</summary>
        void Warms(float dt)
        {
            warms -= dt;

            if (warms > 0)
            {
                return;
            }

            warms = 0.5f;

            foreach (var cell in Rules.Fire.Cells)
            {
                if (cell.Lit)
                {
                    Thaws.Melt(new Vector3(cell.X + 0.5f, cell.Y, cell.Z + 0.5f), 2.2f, 0.03f);
                }
            }
        }

        float stood;
        float thunder = 9;

        /// <summary>In a storm lightning finds the tallest tree somewhere near by: it splits, or stands burning until the rain has put it out.</summary>
        void Thunder(Vector3 hero, float dt)
        {
            // The empty map's storm has bolts of its own (EmptyMap.Storm).
            if (WorldMode.Empty || Atmosphere.Sky != Sky.Storm || Atmosphere.Gloom < 0.5f || Rooms.Inside || Aperture.Inside)
            {
                return;
            }

            thunder -= dt;

            if (thunder > 0)
            {
                return;
            }

            thunder = Random.Range(12f, 32f);
            var way = Quaternion.Euler(0, Random.Range(0, 360), 0) * Vector3.forward;
            var at = hero + way * Random.Range(35f, 110f);
            stands.Clear();
            Forest.Near(at, 14, true, stands);
            var top = Game.Ground(at);
            var tallest = 0f;

            foreach (var s in stands)
            {
                if (s.Height > tallest && !Forest.Gone.Contains(s.Key))
                {
                    tallest = s.Height;
                    top = s.At + Vector3.up * s.Height * 0.8f;
                }
            }

            GuWorld.Fx.Effects.Bolt(top + Vector3.up * 70 + way * 8, top, new Color(0.85f, 0.8f, 1f), 0.25f);
            Sound.AudioDirector.Play("thunder", top, 1, 0.1f);
            Strike(new Impact(ImpactKind.Lightning, 7, To(top), new V3(0, -1, 0), 2));
        }

        readonly List<Happening> told = new List<Happening>();

        void Show()
        {
            told.Clear();
            told.AddRange(Rules.Happenings);
            Rules.Happenings.Clear();

            foreach (var h in told)
            {
                switch (h.Kind)
                {
                    case Happening.What.TreeFell:
                    case Happening.What.TreeNotched:
                    case Happening.What.TreeShook:
                    case Happening.What.TreeLit:
                    case Happening.What.TreeLimbs:
                    case Happening.What.TreeSplit:
                    case Happening.What.TreeLeans:
                        felling.Show(h);
                        break;
                    case Happening.What.BushStruck:
                    case Happening.What.BushLit:
                    case Happening.What.BushBurnt:
                    case Happening.What.BushSlid:
                        thickets.Show(h);
                        break;
                    case Happening.What.StoneMoved:
                    case Happening.What.StoneCracked:
                    case Happening.What.StoneSplit:
                        splitting.Show(h);
                        break;
                    case Happening.What.GrassGone:
                        GrassField.Touched(From(h.At), h.Radius + 1);
                        Fx.Clippings(h);
                        break;
                    case Happening.What.Dug:
                    case Happening.What.Cut:
                        GrassField.Touched(From(h.At), h.Radius + 1.5f);
                        Fx.Earth(h);
                        break;
                    case Happening.What.RockBroke:
                    case Happening.What.RockCracked:
                        GrassField.Touched(From(h.At), h.Radius + 1);
                        Fx.Rock(h);
                        break;
                    case Happening.What.Splash:
                    case Happening.What.Steam:
                    case Happening.What.WaterFroze:
                    case Happening.What.Quenched:
                        Fx.Water(h);
                        break;
                    case Happening.What.IceBroke:
                    case Happening.What.IceCracked:
                        Fx.Ice(h);
                        break;
                }
            }
        }

        /// <summary>Those who stand in a fire burn (decided for the game: a tenth of a palm's blow, twice a second).</summary>
        void Scorch(float dt)
        {
            scorch -= dt;

            if (scorch > 0 || Rules.Fire.Burning == 0)
            {
                return;
            }

            scorch = 0.5f;

            foreach (var actor in new List<Actor>(Actor.All))
            {
                var at = actor.transform.position;

                if (!actor.Alive || !Rules.Fire.Lit(at.x, at.z) || at.y > Rules.Ground(at.x, at.z) + 1.4f)
                {
                    continue;
                }

                if (actor is Hero hero)
                {
                    hero.TakeHit(Game.Session.Stats.MaxHealth * 0.012f, at);
                }
                else if (actor is Enemy enemy)
                {
                    enemy.TakeHit(3, false, at, 0, StatusKind.Burn, 2, 2);
                }
            }
        }
    }
}
