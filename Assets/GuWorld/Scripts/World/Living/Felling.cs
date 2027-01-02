using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using GuWorld.Core.Gen.Flora;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// Trees that were hurt. One that is cut through is cut for real: its mesh is split along the blade's plane at the height it
    /// was hit (TreeWork, on a worker thread), the stump stays, the rest comes down the way the rules say, strikes the ground
    /// along its length, breaks the limbs it falls on and lies there — solid, to be walked on. Limbs come off whole, with their
    /// twigs and leaves, and lie where they fell; lightning opens a trunk from the top, far enough and it falls apart in two; a
    /// blow from below throws it out with its roots. A charred, frosted or bared tree is drawn by itself with its own state; a
    /// cut that did not go through shows as a wound in the bark. Remains are made only near the hero.
    /// </summary>
    public sealed class Felling
    {
        /// <summary>Remains nearer than this are there; farther ones are put away (their wounds stay in the rules).</summary>
        const float Near = 150;

        /// <summary>What of a hurt tree stands: the whole of it, charred or frosted; without some of its limbs; its stump.</summary>
        sealed class Standing
        {
            public long Key;
            public Forest.Stand Stand;
            public GameObject Object, End;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public MeshCollider Collider;
            /// <summary>Its own meshes, near and middle, and the looks they were made for (<see cref="Look"/>; 0: as it grew, the woods' own mesh serves).</summary>
            public readonly Mesh[] Made = new Mesh[2];
            public readonly Material[][] Wears = new Material[2][];
            public readonly int[] As = new int[2];
            public int SolidAs, Lod = -1;
            public Vector4 State, Fire;
            /// <summary>How far it leans now, radians.</summary>
            public float Leans;
            public Tinder Tinder;
        }

        /// <summary>What came down of a tree: it turns about its hinge, strikes, settles, lies.</summary>
        sealed class Fallen
        {
            public long Key;
            public Forest.Stand Stand;
            public TreeWounds Wounds;
            /// <summary>The limbs that were off it when it fell, and from which of them on they break as it strikes.</summary>
            public BoughGone[] Gone;
            public int Crushed;
            /// <summary>How high it was cut through and along what plane, and where its top was broken off before (0: it was whole).</summary>
            public float Cut, Top;
            public V3 Plane, TopPlane;
            public bool Uprooted, Halves, Torn, TopTorn;
            /// <summary>How far down it was riven when it fell, and which way.</summary>
            public float SplitFrom;
            public V3 SplitWay;
            /// <summary>What brought it down; its mesh as the cutter has it, and which of its parts are leaves.</summary>
            public Impact By;
            public CutMesh Whole;
            public bool[] Cards;
            /// <summary>Of a tree split in two: 1 the half that falls the way of the split, -1 the other.</summary>
            public int Side = 1;
            public GameObject Trunk, Body;
            public TreeFall Fall;
            public Vector3 Hinge, Rests, Way;
            public float Length, Thick, Crown;
            public bool Falling;
            /// <summary>Cut out of the tree's plainer mesh: it was far off then.</summary>
            public bool Plain;
            /// <summary>The angle it leans at.</summary>
            public float Angle;
            /// <summary>How high it was thrown, and how long it has flown.</summary>
            public float Hop, Air;
            public readonly List<(GameObject made, int limb)> Breaks = new List<(GameObject, int)>();
            public Vector4 State, Fire;
            public Tinder Tinder;
        }

        /// <summary>Where a piece of a tree can carry a flame: some places on its leaves and on its wood, from the lowest to the highest (its own space; w: how thick the trunk is there, 0 on a bough).</summary>
        sealed class Tinder
        {
            public Mesh Of;
            public Vector4[] Leaves, Wood;
        }

        /// <summary>Pieces being made on a worker.</summary>
        sealed class Job
        {
            public Task<TreeWork.Cutting> Work;
            public Forest.Stand Stand;
            public TreeWounds Wounds;
            public BoughGone[] Gone;
            public Material[] Wears;
            public bool[] Cards;
            public int Lod, As;
            /// <summary>What stands of it is wanted; the piece that falls; the same piece in a finer mesh.</summary>
            public bool Stands, Finer;
            public Fallen Falls;
            /// <summary>The limbs that fly off now: from the first up to the last but one.</summary>
            public int First, Until;
            public Thrown By;
        }

        /// <summary>Limbs the rules have just taken off: from which number on, how fast they fly, by what.</summary>
        sealed class Thrown
        {
            public int First;
            public float Fast;
            public Impact By;
        }

        /// <summary>A model of the library (a torn end, a ball of roots) to be set on something as soon as it is read.</summary>
        sealed class Waiting
        {
            public Transform On;
            public string Name;
            public Vector3 At, Size;
            public Quaternion Turn;
            public int Lod;
        }

        readonly LivingField field;
        readonly Transform root;
        readonly Dictionary<long, Standing> standing = new Dictionary<long, Standing>();
        readonly List<Fallen> fallen = new List<Fallen>();
        readonly List<Job> jobs = new List<Job>();
        readonly Dictionary<long, Thrown> thrown = new Dictionary<long, Thrown>();
        readonly List<Waiting> waiting = new List<Waiting>();
        readonly Dictionary<Matter, Material> faces = new Dictionary<Matter, Material>();
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly HashSet<string> breeds = new HashSet<string>();
        readonly List<Forest.Stand> round = new List<Forest.Stand>();
        static readonly int StateId = Shader.PropertyToID("_State"), FireId = Shader.PropertyToID("_Fire");
        /// <summary>How much each of the burnt ones still glows: 1 while it burns, dying down when the fire is out.</summary>
        readonly Dictionary<long, float> hot = new Dictionary<long, float>();
        readonly List<long> glowing = new List<long>();
        /// <summary>Trees whose fallen part is a body by itself now (<see cref="Logs"/>), or was: only what stands of them is looked after here.</summary>
        readonly HashSet<long> lain = new HashSet<long>();
        float look;

        /// <summary>What came down and lies, rolls, floats.</summary>
        public readonly Logs Logs;

        public Felling(LivingField field, Transform parent)
        {
            this.field = field;
            root = new GameObject("Hurt trees").transform;
            root.SetParent(parent, false);
            Logs = new Logs(field, this, parent);
        }

        // ------------------------------------------------------------------ What happened

        public void Show(in Happening h)
        {
            var at = LivingField.From(h.At);
            field.Rules.Trees.TryGetValue(h.Key, out var wounds);
            var wood = wounds != null ? wounds.Wood : Matter.Hardwood;
            var breed = Breed(wounds?.Kind);

            switch (h.Kind)
            {
                case Happening.What.TreeShook:
                    var known = Forest.Find(h.Key, true, out var shaken);
                    field.Fx.Leaves(at + Vector3.up * 3, h.Amount, wood, wounds?.Kind ?? (known ? shaken.Tree.Model.Name : null), known ? shaken.Scale : 1);

                    if (h.Amount > 0.25f)
                    {
                        Sound.AudioDirector.Play("hit_wood", at, Mathf.Clamp01(h.Amount), 0.15f);
                    }

                    break;

                case Happening.What.TreeNotched:
                    if (h.By.Kind == ImpactKind.Lightning)
                    {
                        hot[h.Key] = 1;
                    }

                    field.Fx.Chips(at, LivingField.From(h.Dir), 6 + (int)(h.Amount * 14), wood);
                    Scraps(breed, at, h.By, h.Radius, h.By.Kind == ImpactKind.Cut ? 1 : 3, h.By.Kind == ImpactKind.Cut ? 0 : 2);
                    Sound.AudioDirector.Play("hit_wood", at, 1, 0.1f);
                    look = 0;
                    break;

                case Happening.What.TreeLit:
                    Sound.AudioDirector.Play("crack", at, 0.6f, 0.15f);
                    break;

                case Happening.What.TreeLimbs:
                    // They come off with whatever else the blow did: see Update.
                    if (!thrown.TryGetValue(h.Key, out var off))
                    {
                        thrown[h.Key] = off = new Thrown { First = h.Count };
                    }

                    off.Fast = h.Amount;
                    off.By = h.By;
                    Sound.AudioDirector.Play("crack", at, 0.8f, 0.2f);
                    break;

                case Happening.What.TreeSplit:
                    hot[h.Key] = h.By.Kind == ImpactKind.Lightning ? 1 : 0;
                    Scraps(breed, at + Vector3.up * 2, h.By, h.Radius, 7, 5);
                    Sound.AudioDirector.Play("crack", at, 1, 0.1f);

                    if (!thrown.ContainsKey(h.Key) && wounds != null)
                    {
                        thrown[h.Key] = new Thrown { First = wounds.LimbsGone.Count, By = h.By };
                    }

                    break;

                case Happening.What.TreeLeans:
                    Sound.AudioDirector.Play("creak", at, 1, 0.1f);
                    field.Fx.Dust(at + Vector3.up * 0.2f, 0.8f + h.Radius * 3);
                    look = 0;
                    break;

                case Happening.What.TreeFell:
                    if (h.By.Kind == ImpactKind.Lightning)
                    {
                        hot[h.Key] = 1;
                    }

                    field.Fx.Chips(at, LivingField.From(h.Dir), 26, wood);

                    if (wounds != null && wounds.Torn)
                    {
                        Scraps(breed, at, h.By, h.Radius, h.By.Kind == ImpactKind.Blast ? 12 : 8, h.By.Kind == ImpactKind.Lightning ? 7 : 4);
                    }

                    Sound.AudioDirector.Play(wounds != null && wounds.Torn ? "crack" : "hit_wood", at, 1, 0.1f);
                    Sound.AudioDirector.Play("creak", at, 1, 0.1f);
                    Start(h.Key, true, h.By);
                    break;
            }
        }

        /// <summary>The name its broken parts go by in Resources/Flora.</summary>
        public static string Breed(string kind)
        {
            kind = (kind ?? "").ToLowerInvariant();

            return kind.Contains("pine") ? "Pine" : kind.Contains("fir") ? "Fir" : kind.Contains("maple") ? "Maple" : kind.Contains("willow") ? "Willow" : kind.Contains("plum") ? "Plum"
                : kind.Contains("bamboo") ? "Bamboo" : kind.Contains("great") || kind.Contains("ancient") ? "Giant" : kind.Contains("snag") || kind.Contains("dead") ? "Dead" : "Broad";
        }

        /// <summary>The broken parts of a kind of tree are read before they are wanted.</summary>
        void Ready(string breed)
        {
            if (!breeds.Add(breed))
            {
                return;
            }

            foreach (var (name, count) in new[] { ("Torn_Stub", 3), ("Torn_Butt", 3), ("Splinter", 4), ("Bark", 4), ("Snag", 5) })
            {
                for (var i = 1; i <= count; i++)
                {
                    World.Remains.Has($"{breed}_{name}_{i}");
                }
            }

            World.Remains.Has(breed + "_Root");
        }

        /// <summary>Splinters and strips of bark fly from a broken place.</summary>
        public void Scraps(string breed, Vector3 at, in Impact by, float radius, int splinters, int barks)
        {
            var way = LivingField.From(by.Dir);
            var size = Mathf.Clamp(radius / 0.3f, 0.5f, 1.7f);
            var fast = by.Kind == ImpactKind.Blast || by.Kind == ImpactKind.Lightning ? 7f : 3.5f;
            var share = Quality.Level >= 2 ? 1 : Quality.Level == 1 ? 0.75f : 0.4f;

            for (var i = 0; i < (splinters + barks) * share; i++)
            {
                var bark = i >= splinters * share;
                var speed = (Random.insideUnitSphere + Vector3.up * 0.5f + way * 0.35f) * fast * Random.Range(0.4f, 1);
                var piece = field.Fx.Loose.Throw($"{breed}_{(bark ? "Bark" : "Splinter")}_{Random.Range(1, 5)}", at + Random.insideUnitSphere * radius, Random.rotation, size * Random.Range(0.7f, 1.2f), speed, Random.Range(3, 14), bark ? 0.03f : 0.015f);

                if (piece != null)
                {
                    piece.Drag = bark ? 1.2f : 0.3f;
                    piece.Rests = Random.Range(60, 140);
                    piece.Glow = by.Kind == ImpactKind.Lightning && Random.value < 0.4f ? 0.9f : 0;
                }
            }
        }

        // ------------------------------------------------------------------ Orders for the worker

        /// <summary>What a tree looks like by what it has lost: another number, another mesh. 0: as it grew.</summary>
        static int Look(TreeWounds tree)
        {
            if (tree.LimbsGone.Count == 0 && tree.Split <= 0 && !tree.Down && tree.Notches.Count == 0)
            {
                return 0;
            }

            var look = tree.LimbsGone.Count * 8 + 1;
            look = look * 397 ^ (int)(tree.Split * 16);

            foreach (var notch in tree.Notches)
            {
                look = look * 397 ^ (int)(notch.Height * 64) * 41 + (int)(notch.Share * 64);
            }

            return tree.Down ? look * 397 ^ ((int)(tree.Stump * 64) + 7) | 1 : look | 1;
        }

        /// <summary>Of a trunk hacked all over only so many cuts are cut out of its mesh, the deepest.</summary>
        const int MostNotches = 6;

        /// <summary>Nearer than this a tree is cut out of its finest mesh.</summary>
        static float Fine => Quality.Level >= 1 ? 45 : 16;

        static Vector3 Eye(Vector3 otherwise) => Game.Rig != null ? Game.Rig.transform.position : otherwise;

        TreeShape ShapeOf(in Forest.Stand stand) => TreeShape.Of(stand.Tree.Model);

        /// <summary>Asks for the pieces of a tree as its wounds are now.</summary>
        Job Ask(in Forest.Stand stand, TreeWounds wounds, BoughGone[] gone, int wanted, int lod, bool solid, Fallen piece)
        {
            var back = Quaternion.Inverse(stand.Turn);
            var own = 1 / Mathf.Max(0.01f, stand.Scale);
            V3 Own(V3 way) => LivingField.To(back * LivingField.From(way));
            var materials = stand.Tree.Materials[lod];
            var order = new TreeWork.Order
            {
                Whole = TreeWork.Taken(stand.Tree.Lods[lod]), Solid = solid && stand.Tree.Solid != null ? TreeWork.Taken(stand.Tree.Solid) : null, Cards = new bool[materials.Length], Shape = ShapeOf(stand),
                Gone = gone, Wanted = wanted, SplitFrom = wounds.Split > 0 ? wounds.SplitFrom * own : 0, SplitWay = Own(wounds.SplitWay), Seared = wounds.Seared, Seed = (int)(wounds.Key % 9973),
                Down = wounds.Down, Uprooted = wounds.Uprooted, Halves = wounds.Halves, Cut = wounds.Stump * own, Plane = Own(wounds.Plane), Gape = 0.55f * own,
            };
            var deepest = new List<Notch>(wounds.Notches);
            deepest.RemoveAll(n => wounds.Down && !wounds.Uprooted && n.Height > wounds.Stump - 0.05f);
            deepest.Sort((a, b) => b.Share.CompareTo(a.Share));
            order.Notches = new Wedge[Mathf.Min(MostNotches, deepest.Count)];

            for (var i = 0; i < order.Notches.Length; i++)
            {
                order.Notches[i] = new Wedge { Height = deepest[i].Height * own, Share = deepest[i].Share, Way = Own(deepest[i].Dir), Plane = Own(deepest[i].Plane), Torn = deepest[i].Torn, Seed = (int)(wounds.Key % 9973) + (int)(deepest[i].Height * 31) };
            }

            if (piece != null)
            {
                (order.Uprooted, order.Halves, order.Cut, order.Plane, order.Top, order.TopPlane) = (piece.Uprooted, piece.Halves, piece.Cut * own, Own(piece.Plane), piece.Top * own, Own(piece.TopPlane));
                (order.SplitFrom, order.SplitWay) = (piece.SplitFrom * own, Own(piece.SplitWay));
                order.Down = true;
            }

            for (var i = 0; i < order.Cards.Length; i++)
            {
                order.Cards[i] = Leaves(materials[i]);
            }

            var job = new Job { Stand = stand, Wounds = wounds, Gone = gone, Wears = materials, Cards = order.Cards, Lod = lod, As = Look(wounds), Falls = piece, First = wanted, Until = gone.Length };
            job.Work = Task.Run(() => TreeWork.Do(order));
            jobs.Add(job);

            return job;
        }

        /// <summary>A tree comes down (or lies as it fell, when the hero comes back to it).</summary>
        void Start(long key, bool falling, Impact by = default)
        {
            thrown.TryGetValue(key, out var off);
            thrown.Remove(key);

            if (!field.Rules.Trees.TryGetValue(key, out var wounds) || !Forest.Find(key, true, out var stand))
            {
                return;
            }

            var far = (Eye(stand.At) - stand.At).sqrMagnitude > Fine * Fine;
            var piece = new Fallen { Key = key, Stand = stand, Wounds = wounds, Cut = wounds.Stump, Plane = wounds.Plane, Uprooted = wounds.Uprooted, Halves = wounds.Halves, Torn = wounds.Torn, Falling = falling, Plain = far, Hop = falling ? wounds.Hop : 0 };
            // What stood of a broken tree comes down by itself: what fell before lies where it lies.
            (piece.Top, piece.TopPlane, piece.TopTorn, piece.By) = (wounds.Top, wounds.TopPlane, wounds.TopTorn, by);
            (piece.SplitFrom, piece.SplitWay) = (wounds.Split > 0 ? wounds.SplitFrom : 0, wounds.SplitWay);
            var first = wounds.LimbsGone.Count;

            if (falling)
            {
                first = off != null ? Mathf.Min(off.First, first) : first;
                // The limbs that will break under it are known beforehand: they are pieces of their own from the start.
                piece.Crushed = wounds.LimbsGone.Count;
                var length = Mathf.Max(0.5f, (piece.Top > 0 ? piece.Top : stand.Height) - piece.Cut);
                Timber.Crush(wounds, LivingField.NearOf(stand), Timber.SpinAt(length, Mathf.Min(6, stand.Height * 0.16f), 1.5f));
            }
            else
            {
                piece.Crushed = first;
            }

            piece.Gone = wounds.LimbsGone.ToArray();
            fallen.Add(piece);
            var job = Ask(stand, wounds, piece.Gone, first, far ? 1 : 0, true, piece);
            job.Stands = true;
            job.Until = piece.Crushed;
            job.By = off;
        }

        /// <summary>A tree that stands lost some limbs, or its top was riven: it is made anew, and they fly.</summary>
        void Restand(long key, Thrown off)
        {
            if (!field.Rules.Trees.TryGetValue(key, out var wounds) || wounds.Uprooted || !Forest.Find(key, true, out var stand))
            {
                return;
            }

            var one = Stands(stand, wounds);
            var far = (Eye(stand.At) - stand.At).sqrMagnitude > Fine * Fine;
            var job = Ask(stand, wounds, wounds.LimbsGone.ToArray(), Mathf.Min(off.First, wounds.LimbsGone.Count), far ? 1 : 0, true, null);
            job.Stands = true;
            job.By = off;
            one.Lod = one.Lod < 0 ? 0 : one.Lod;
        }

        /// <summary>The object of a tree that stands by itself.</summary>
        Standing Stands(in Forest.Stand stand, TreeWounds wounds)
        {
            if (standing.TryGetValue(stand.Key, out var one))
            {
                return one;
            }

            var made = new GameObject("Hurt tree");
            made.transform.SetParent(root, false);
            made.transform.SetPositionAndRotation(stand.At, stand.Turn);
            made.transform.localScale = Vector3.one * stand.Scale;
            one = new Standing { Key = stand.Key, Stand = stand, Object = made, Filter = made.AddComponent<MeshFilter>(), Renderer = made.AddComponent<MeshRenderer>() };
            one.Renderer.shadowCastingMode = Quality.Level >= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            standing[stand.Key] = one;

            if (!wounds.Down)
            {
                // Until its own mesh is there it stands as the woods draw it.
                var lod = (Eye(stand.At) - stand.At).sqrMagnitude < Fine * Fine ? 0 : 1;
                one.Filter.sharedMesh = stand.Tree.Lods[lod];
                one.Renderer.sharedMaterials = stand.Tree.Materials[lod];
                Hide(stand.Key, false);
            }

            return one;
        }

        static void Hide(long key, bool solid)
        {
            var changed = Forest.Hidden.Add(key);

            if (solid)
            {
                changed |= Forest.Gone.Add(key);
            }

            if (changed)
            {
                Forest.Again();
            }
        }

        public static bool Leaves(Material material) => material != null && material.name.StartsWith("Foliage");

        public static CutMesh Read(Mesh mesh) => TreeWork.Read(mesh);

        public static Mesh Make(CutMesh cut, string name) => TreeWork.Make(cut, name);

        /// <summary>The face of a cut through this wood: rings of its own colour; bamboo is hollow.</summary>
        public Material FaceOf(Matter wood, bool torn)
        {
            var key = (Matter)((int)wood + (torn ? 100 : 0));

            if (faces.TryGetValue(key, out var material))
            {
                return material;
            }

            var shader = Resources.Load<Shader>("Shaders/WoodCut");
            material = shader != null ? new Material(shader) { name = "Cut " + wood } : Models.Lit(new Color(0.72f, 0.56f, 0.36f));

            if (shader != null)
            {
                var sap = wood == Matter.Bamboo ? Models.Rgb(0xC9BE7E) : wood == Matter.Pine ? Models.Rgb(0xD9B27A) : wood == Matter.OldWood ? Models.Rgb(0xB58A58) : wood == Matter.DeadWood ? Models.Rgb(0x9A8E7C) : Models.Rgb(0xCFA873);
                var heart = wood == Matter.Bamboo ? Models.Rgb(0xA89C58) : wood == Matter.Pine ? Models.Rgb(0xA8683A) : wood == Matter.OldWood ? Models.Rgb(0x6B3F22) : wood == Matter.DeadWood ? Models.Rgb(0x5C5044) : Models.Rgb(0x8A5732);
                // As light as the split side is (Forest.MaterialFor): in the sun it is not to shine.
                material.SetColor("_BaseColor", sap * 0.84f);
                material.SetColor("_Heart", heart * 0.84f);
                material.SetFloat("_Years", wood == Matter.OldWood ? 46 : wood == Matter.Bamboo ? 5 : 20);
                material.SetFloat("_Hollow", wood == Matter.Bamboo ? 0.72f : 0);
                material.SetFloat("_Torn", torn ? 1 : 0);
            }

            faces[key] = material;

            return material;
        }

        static Material grain;

        /// <summary>Wood opened along its fibres.</summary>
        public static Material Grain => grain != null ? grain : grain = Forest.MaterialFor(Trees.WildPlum, "bark:qm_wood_split");

        Material[] Worn(Job job, int parts, TreeWork.Cutting cut)
        {
            var worn = new Material[parts];
            job.Wears.CopyTo(worn, 0);

            for (var p = job.Wears.Length; p < parts; p++)
            {
                worn[p] = cut.Grain.Contains(p) ? Grain : FaceOf(job.Wounds.Wood, job.Falls != null ? job.Falls.Torn : job.Wounds.Torn);
            }

            return worn;
        }

        // ------------------------------------------------------------------ The pieces are there

        void Built(Job job)
        {
            TreeWork.Cutting cut;
            var key = job.Stand.Key;

            try
            {
                cut = job.Work.Result;
            }
            catch (System.Exception error)
            {
                Debug.LogError($"GU World: cutting {job.Stand.Tree.Model?.Name ?? job.Stand.Tree.Model?.Species.Id} failed: {error}");

                if (job.Falls != null && !job.Finer)
                {
                    fallen.Remove(job.Falls);
                    lain.Add(key);
                    Hide(key, true);
                }

                return;
            }

            if (job.Finer)
            {
                Refine(job, cut);

                return;
            }

            if (job.Stands)
            {
                Restood(job, cut);
            }

            if (job.Falls != null)
            {
                Hide(key, true);

                if (job.Falls.Trunk == null)
                {
                    Fell(job, cut, job.Falls, cut.Falls, cut.Fell);
                    Fallen other = null;

                    if (cut.Other != null)
                    {
                        other = new Fallen
                        {
                            Key = key, Stand = job.Stand, Wounds = job.Wounds, Gone = job.Falls.Gone, Crushed = job.Falls.Gone.Length, Cut = job.Falls.Cut, Plane = job.Falls.Plane, Halves = true, Torn = true, Side = -1,
                            Falling = job.Falls.Falling, Plain = job.Falls.Plain, SplitFrom = job.Falls.SplitFrom, SplitWay = job.Falls.SplitWay, By = job.Falls.By,
                        };
                        fallen.Add(other);
                        Fell(job, cut, other, cut.Other, cut.FellToo);
                        Share(job.Falls, other);
                    }

                    foreach (var one in new[] { job.Falls, other })
                    {
                        if (one != null && one.Trunk != null)
                        {
                            Launch(one);
                        }
                    }
                }
            }

            if (job.By != null && cut.Limbs != null)
            {
                Fly(job, cut);
            }
        }

        /// <summary>Of a tree that falls apart each half keeps its own limbs to break.</summary>
        void Share(Fallen one, Fallen other)
        {
            var shape = ShapeOf(one.Stand);
            var way = Quaternion.Inverse(one.Stand.Turn) * LivingField.From(one.Wounds.SplitWay);

            for (var i = one.Breaks.Count - 1; i >= 0; i--)
            {
                var (made, number) = one.Breaks[i];
                var limb = shape.Limbs[shape.Bough(one.Gone[number].Number)];

                if (Vector3.Dot(LivingField.From(limb.Tip - limb.Start), way) < 0 && other.Body != null)
                {
                    made.transform.SetParent(other.Body.transform, false);
                    other.Breaks.Add((made, number));
                    one.Breaks.RemoveAt(i);
                }
            }
        }

        /// <summary>What stands gets the mesh that was made for it.</summary>
        void Restood(Job job, TreeWork.Cutting cut)
        {
            var key = job.Stand.Key;

            foreach (var later in jobs)
            {
                // One that knows more of it is on its way.
                if (later != job && later.Stand.Key == key && later.Stands && later.Lod == job.Lod)
                {
                    return;
                }
            }

            if (cut.Stands == null || cut.Stands.Parts.Length == 0)
            {
                Away(key);

                return;
            }

            var one = Stands(job.Stand, job.Wounds);

            if (one.Made[job.Lod] != null)
            {
                Object.Destroy(one.Made[job.Lod]);
            }

            one.Made[job.Lod] = TreeWork.Make(cut.Stands, "Hurt tree");
            one.Wears[job.Lod] = Worn(job, cut.Stands.Parts.Length, cut);
            one.As[job.Lod] = job.As;
            // At once, whatever its distance is: the next look round sets it right.
            Wear(one, job.Lod, job.Wounds);

            if (cut.StandsSolid != null && one.Stand.Radius > 0.07f && one.SolidAs != job.As)
            {
                one.SolidAs = job.As;
                var solid = one.Collider != null ? one.Collider.sharedMesh : null;
                one.Collider = one.Collider != null ? one.Collider : one.Object.AddComponent<MeshCollider>();
                one.Collider.sharedMesh = TreeWork.Make(cut.StandsSolid, "Hurt tree solid");

                if (solid != null)
                {
                    Object.Destroy(solid);
                }

                Hide(key, true);
            }

            // A torn stump ends in splinters.
            Drop(one.End);
            one.End = null;

            if (job.Wounds.Down && job.Wounds.Torn)
            {
                one.End = new GameObject("End");
                one.End.transform.SetParent(one.Object.transform, false);
                Ends(one.End.transform, job, cut, "Torn_Stub", job.Lod);
            }
        }

        void Wear(Standing one, int lod, TreeWounds tree)
        {
            var of = lod > 1 ? 1 : lod;
            var own = Look(tree) != 0;

            if (own && one.Made[of] == null)
            {
                // The mesh for this distance is not made yet: the other serves. The whole tree as it grew never does, or what had long fallen stood there again for a moment.
                of = 1 - of;

                if (one.Made[of] == null)
                {
                    Paint(one, tree);

                    return;
                }
            }

            one.Lod = lod;
            one.Filter.sharedMesh = own ? one.Made[of] : one.Stand.Tree.Lods[lod];
            one.Renderer.sharedMaterials = own ? one.Wears[of] : one.Stand.Tree.Materials[lod];
            one.State = new Vector4(-1, 0, 0, 0);
            Paint(one, tree);
        }

        /// <summary>The torn end of a trunk where it was broken, in the tree's own space.</summary>
        void Ends(Transform on, Job job, TreeWork.Cutting cut, string name, int lod)
        {
            var shape = ShapeOf(job.Stand);
            var above = TreeCut.Foot(shape, cut.Middle.Y + 0.6f / Mathf.Max(0.01f, job.Stand.Scale));
            var along = LivingField.From(above - cut.Middle);
            along = along.sqrMagnitude > 1e-4f ? along.normalized : Vector3.up;
            var turn = Quaternion.FromToRotation(Vector3.up, along) * Quaternion.Euler(0, job.Stand.Key % 360, 0);
            waiting.Add(new Waiting { On = on, Name = $"{Breed(job.Wounds.Kind)}_{name}_{1 + (job.Stand.Key & 0xffff) % 3}", At = LivingField.From(cut.Middle), Turn = turn, Size = Vector3.one * cut.Radius, Lod = lod });
        }

        /// <summary>A torn end for a piece of a trunk, at a height of its own space: what stood under the break, or (`butt`) what was over it.</summary>
        public void TornEnd(Transform on, in Forest.Stand stand, string kind, float height, float radius, bool butt)
        {
            var shape = ShapeOf(stand);
            var step = 0.6f / Mathf.Max(0.01f, stand.Scale);
            var along = LivingField.From(TreeCut.Foot(shape, height + step * 0.5f) - TreeCut.Foot(shape, height - step * 0.5f));
            along = along.sqrMagnitude > 1e-4f ? along.normalized : Vector3.up;
            waiting.Add(new Waiting
            {
                On = on, Name = $"{Breed(kind)}_{(butt ? "Torn_Butt" : "Torn_Stub")}_{Random.Range(1, 4)}", At = LivingField.From(TreeCut.Foot(shape, height)),
                Turn = Quaternion.FromToRotation(Vector3.up, along) * Quaternion.Euler(0, Random.Range(0, 360), 0), Size = Vector3.one * radius, Lod = 0,
            });
        }

        /// <summary>Sets what was waited for where it belongs.</summary>
        void Fit()
        {
            for (var i = waiting.Count - 1; i >= 0; i--)
            {
                var one = waiting[i];

                if (one.On == null || !World.Remains.Has(one.Name))
                {
                    waiting.RemoveAt(i);
                    continue;
                }

                var shape = World.Remains.Get(one.Name);

                if (shape == null)
                {
                    continue;
                }

                waiting.RemoveAt(i);
                var made = new GameObject(Kit);
                made.transform.SetParent(one.On, false);
                made.transform.localPosition = one.At;
                made.transform.localRotation = one.Turn;
                made.transform.localScale = one.Size;
                made.AddComponent<MeshFilter>().sharedMesh = shape.Lods[one.Lod];
                var renderer = made.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = shape.Materials[one.Lod];
                renderer.shadowCastingMode = Quality.Level >= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        /// <summary>The name of what wears the library's own mesh: that is not destroyed with it.</summary>
        public const string Kit = "Kit";

        /// <summary>A limb that came off: a mesh of its own on its way, from its broken end to its tip.</summary>
        public void Loose(Mesh mesh, Material[] worn, Matrix4x4 stood, Limb limb, float from, in Forest.Stand stand, TreeWounds tree, Vector3 speed, Vector3 spin)
        {
            var scale = stand.Scale;
            var start = stood.MultiplyPoint3x4(LivingField.From(limb.At(from, out var thick, out _)));
            var tip = stood.MultiplyPoint3x4(LivingField.From(limb.Tip));
            var leafy = tree.Leaves > 0.25f && tree.Wood != Matter.DeadWood;
            var piece = field.Fx.Loose.Loose(mesh, worn, stood, start, tip, scale, speed, spin, Mathf.Max(0.02f, thick * scale), leafy ? 0.05f + limb.Long * scale * 0.09f : 0.05f);
            piece.State = StateOf(tree);
            var fire = FireOf(tree, stand);
            piece.Glow = fire.x;

            if (fire.z > fire.y)
            {
                // Only the boughs the fire has been at are black, and only so far; the rest came down green.
                float low = float.MaxValue, high = float.MinValue;

                foreach (var point in limb.Points)
                {
                    low = Mathf.Min(low, point.Y);
                    high = Mathf.Max(high, point.Y);
                }

                if (low < fire.z && high > fire.y)
                {
                    piece.Burnt = fire;
                }
                else
                {
                    piece.State.x = tree.State.Burnt;
                    piece.Glow = 0;
                }
            }

            (piece.Breed, piece.Kind, piece.Wood, piece.Leafy) = (Breed(tree.Kind), tree.Kind, tree.Wood, leafy);
            piece.Drag = leafy ? 1.1f : 0.35f;
            piece.Rests = 150 + limb.Long * 30;
        }

        /// <summary>The limbs a blow has torn off fly, the great ones each by itself; of the small there are only leaves in the air.</summary>
        void Fly(Job job, TreeWork.Cutting cut)
        {
            var shape = ShapeOf(job.Stand);
            var most = Quality.Level >= 2 ? 18 : Quality.Level == 1 ? 12 : 6;
            var order = new List<int>();

            for (var i = job.First; i < job.Until && i < cut.Limbs.Length; i++)
            {
                if (cut.Limbs[i] != null)
                {
                    order.Add(i);
                }
            }

            float Size(int i) => shape.Limbs[job.Gone[i].Number].Long * (0.03f + shape.Limbs[job.Gone[i].Number].Radius);
            order.Sort((a, b) => Size(b).CompareTo(Size(a)));
            var stood = job.Stand.Matrix;
            var by = job.By.By;
            var wood = job.Wounds.Wood;

            for (var k = 0; k < order.Count; k++)
            {
                var limb = shape.Limbs[job.Gone[order[k]].Number];
                var middle = stood.MultiplyPoint3x4(LivingField.From(limb.At(0.5f, out _, out _)));

                if (k < 8)
                {
                    field.Fx.Leaves(middle, 0.25f * job.Wounds.Leaves, wood, job.Wounds.Kind, job.Stand.Scale);
                }

                if (k >= most)
                {
                    break;
                }

                var away = by.Kind == ImpactKind.Blast || by.Kind == ImpactKind.Lightning || by.Round ? middle - LivingField.From(by.At) : LivingField.From(by.Dir);
                away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.up;
                var fast = job.By.Fast * Random.Range(0.5f, 1.05f) / (1 + limb.Radius * job.Stand.Scale * 8);
                var speed = away * fast + Vector3.up * fast * 0.25f + Random.insideUnitSphere * 0.3f;
                var arrays = cut.Limbs[order[k]];
                Loose(TreeWork.Make(arrays, "Limb"), Worn(job, arrays.Parts.Length, cut), stood, limb, job.Gone[order[k]].From, job.Stand, job.Wounds, speed, Random.insideUnitSphere * (0.4f + fast * 0.35f));
            }
        }

        // ------------------------------------------------------------------ Coming down

        void Fell(Job job, TreeWork.Cutting cut, Fallen one, TreeWork.Arrays mesh, CutMesh whole)
        {
            if (mesh == null || whole == null || whole.Triangles < 4)
            {
                // Nothing was between the two cuts.
                fallen.Remove(one);
                lain.Add(one.Key);

                return;
            }

            (one.Whole, one.Cards) = (whole, job.Cards);

            var stand = job.Stand;
            var tree = job.Wounds;
            one.Hinge = one.Uprooted ? stand.At : stand.Matrix.MultiplyPoint3x4(LivingField.From(cut.Middle));
            one.Way = LivingField.From(one.Halves ? tree.SplitWay : tree.Fell) * one.Side;
            one.Way = Vector3.ProjectOnPlane(one.Way, Vector3.up);
            one.Way = one.Way.sqrMagnitude > 0.01f ? one.Way.normalized : Vector3.right;
            one.Length = Mathf.Max(0.5f, (one.Top > 0 ? one.Top : stand.Height) - one.Cut);
            one.Thick = Mathf.Max(0.04f, stand.Radius * (one.Halves ? 0.6f : 1));
            one.Crown = Mathf.Min(6, stand.Height * (tree.Wood == Matter.Bamboo ? 0.06f : 0.16f)) * (one.Halves ? 0.7f : 1);

            if (one.Top > 0)
            {
                // A log without its top has the fewer limbs to lie on, the lower it was broken.
                one.Crown *= Mathf.Clamp01((one.Top / Mathf.Max(1, stand.Height) - 0.3f) * 1.4f);
            }

            one.Trunk = new GameObject("Felled trunk");
            one.Trunk.transform.SetParent(root, false);
            Dress(job, cut, one, mesh);
            one.Trunk.transform.position = one.Hinge;

            if (one.Crushed < one.Gone.Length && cut.Limbs != null)
            {
                for (var i = one.Crushed; i < one.Gone.Length; i++)
                {
                    if (cut.Limbs[i] == null)
                    {
                        continue;
                    }

                    var limb = new GameObject("Limb to break");
                    limb.transform.SetParent(one.Body.transform, false);
                    limb.AddComponent<MeshFilter>().sharedMesh = TreeWork.Make(cut.Limbs[i], "Limb");
                    var renderer = limb.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = Worn(job, cut.Limbs[i].Parts.Length, cut);
                    renderer.shadowCastingMode = Quality.Level >= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    one.Breaks.Add((limb, i));
                }
            }

            one.State = Vector4.zero;
            Tint(one);

            // Where its butt comes to: off the stump and onto the ground if it was cut clean, still caught on it if it was torn.
            one.Rests = one.Hinge;

            if (one.Uprooted)
            {
                // It lies on its roots: they hold the butt up.
                var (wide, _) = Timber.Ball(tree.Kind, stand.Radius);
                one.Rests += one.Way * wide * 0.45f;
                one.Rests.y = field.Rules.Ground(one.Rests.x, one.Rests.z) + Mathf.Max(one.Thick, wide * 0.42f);
            }
            else if (!one.Torn)
            {
                one.Rests += one.Way * (one.Thick * 1.6f + 0.2f);
                one.Rests.y = field.Rules.Ground(one.Rests.x, one.Rests.z) + one.Thick * 0.85f;
            }

            var foot = field.Rules.Ground(one.Rests.x, one.Rests.z);
            float Over(float crown) => TreeFall.RestOver(s => field.Rules.Ground(one.Rests.x + one.Way.x * s, one.Rests.z + one.Way.z * s) - foot, one.Rests.y - foot, one.Length, one.Thick, crown);
            var rest = Over(one.Crown);
            one.Fall = new TreeFall(one.Length, one.Crown, rest, one.Halves ? 0.5f : 0.12f, Mathf.Max(tree.Tilt, one.Halves ? 0.05f : 0));

            if (!one.Falling)
            {
                // With the limbs under it broken it has come to lie lower.
                one.Angle = one.Side > 0 && tree.Lies > 0.1f ? tree.Lies : Mathf.Max(rest, Over(one.Crown * 0.5f));
                Pose(one, one.Angle, 1, 0);
            }
        }

        /// <summary>
        /// A tree that is cut at its foot goes over its stump as on a hinge, by the rules, until it strikes. All else is a body from the first moment: a log, a
        /// half, a top that was cut off high up, whatever a blast has thrown. And so is what lay there before one came.
        /// </summary>
        void Launch(Fallen one)
        {
            if (!one.Falling)
            {
                Free(one, Vector3.zero, Vector3.zero, true, true);

                return;
            }

            var blown = one.By.Kind == ImpactKind.Blast && !one.Uprooted;

            if (!blown && !one.Halves && one.Top <= 0 && one.Length > 3.5f && one.Cut < 2.6f)
            {
                return;
            }

            var log = Free(one, Vector3.zero, Vector3.zero, false, false);
            var over = Vector3.Cross(Vector3.up, one.Way);
            var hard = Mathf.Clamp(one.By.Power, 2, 60);
            var turns = one.Halves ? 0.45f : Mathf.Clamp(0.45f + hard * 0.012f, 0.5f, 1.1f) / Mathf.Sqrt(Mathf.Max(1, one.Length / 3));
            var speed = one.Way * (turns * one.Length * 0.5f);

            if (blown)
            {
                // By what it weighs: a pole is thrown over the clearing, a grown tree jumps off its stump.
                var kick = Mathf.Clamp(hard * 75 / Mathf.Max(20, log.Mass), 0.6f, 7.5f);
                speed += one.Way * (kick * 0.55f) + Vector3.up * (1 + kick * 0.6f);
                turns = Mathf.Clamp(turns + kick * 0.9f / Mathf.Max(1, one.Length * 0.5f), 0.3f, 3.5f);
            }

            log.Rigid.linearVelocity = speed;
            log.Rigid.angularVelocity = over * turns + Vector3.up * Random.Range(-0.3f, 0.3f);
        }

        /// <summary>From here on it is a body of its own (<see cref="Logs"/>).</summary>
        /// <param name="laid">It lies already: what of its limbs is in the ground holds nothing up.</param>
        Logs.Log Free(Fallen one, Vector3 speed, Vector3 spin, bool asleep, bool laid)
        {
            fallen.Remove(one);
            lain.Add(one.Key);
            var shape = ShapeOf(one.Stand);
            var own = 1 / Mathf.Max(0.01f, one.Stand.Scale);
            float low = one.Uprooted ? 0 : one.Cut * own, high = one.Top > 0 ? one.Top * own : shape.Trunk.Tip.Y;
            var way = Vector3.ProjectOnPlane(Quaternion.Inverse(one.Stand.Turn) * LivingField.From(one.SplitWay), Vector3.up).normalized;
            var limbs = new List<int>();

            for (var i = 0; i < shape.Limbs.Count; i++)
            {
                var bough = shape.Limbs[shape.Bough(i)];

                if (!one.Uprooted && bough.Start.Y < low || one.Top > 0 && bough.Start.Y >= high || Timber.Lost(one.Wounds, shape, i) || one.Halves && Vector3.Dot(LivingField.From(bough.Tip - bough.Start), way) > 0 != one.Side > 0)
                {
                    continue;
                }

                limbs.Add(i);
            }

            var log = Logs.Take(one.Trunk, one.Body, one.Whole, one.Cards, one.Stand, one.Wounds, low, high, limbs, new Logs.Make { Speed = speed, Spin = spin, Asleep = asleep, Laid = laid, Rooted = one.Uprooted, Half = one.Halves ? way * one.Side : Vector3.zero });
            log.Owner = one.Halves || !one.Plain ? null : one;

            if (one.Wounds.Alight > 0)
            {
                log.Alight = Mathf.Max(8, Mathf.Min(one.Wounds.Alight, 160));
                log.Burns = log.Alight;
            }

            if (!asleep)
            {
                log.Lands = fast => Landed(one, log, fast);
                log.Sheds = () => Break(one);
            }

            return log;
        }

        /// <summary>It has struck the ground with its length: its limbs break under it, and all about feels it.</summary>
        void Landed(Fallen one, Logs.Log log, float speed)
        {
            Vector3 low = log.At(log.Low), high = log.At(log.High);
            var way = Vector3.ProjectOnPlane(high - low, Vector3.up);
            one.Way = way.sqrMagnitude > 0.04f ? way.normalized : one.Way;
            one.Rests = new Vector3(low.x, field.Rules.Ground(low.x, low.z), low.z);
            one.Length = log.Long;
            Struck(one, Mathf.Clamp(speed * 1.3f, 2, 16));
        }

        /// <summary>The trunk's mesh, its torn ends or its roots.</summary>
        void Dress(Job job, TreeWork.Cutting cut, Fallen one, TreeWork.Arrays mesh)
        {
            one.Body = new GameObject("Body");
            one.Body.transform.SetParent(one.Trunk.transform, false);
            one.Body.transform.localPosition = job.Stand.At - one.Hinge;
            one.Body.transform.localRotation = job.Stand.Turn;
            one.Body.transform.localScale = Vector3.one * job.Stand.Scale;
            one.Body.AddComponent<MeshFilter>().sharedMesh = TreeWork.Make(mesh, "Felled trunk");
            var renderer = one.Body.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = Worn(job, mesh.Parts.Length, cut);
            renderer.shadowCastingMode = Quality.Level >= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;

            if (one.Top > 0 && one.TopTorn)
            {
                var high = one.Top / Mathf.Max(0.01f, job.Stand.Scale);
                TornEnd(one.Body.transform, job.Stand, job.Wounds.Kind, high, ShapeOf(job.Stand).Trunk.ThickOn(Mathf.Clamp01(high / Mathf.Max(0.1f, ShapeOf(job.Stand).Trunk.Tip.Y))), false);
            }

            if (one.Uprooted)
            {
                var r = job.Stand.Radius / Mathf.Max(0.01f, job.Stand.Scale);
                waiting.Add(new Waiting { On = one.Body.transform, Name = Breed(job.Wounds.Kind) + "_Root", At = Vector3.up * r * 0.2f, Turn = Quaternion.Euler(0, one.Key % 360, 0), Size = Vector3.one * r, Lod = job.Lod });
            }
            else if (one.Torn && !one.Halves)
            {
                Ends(one.Body.transform, job, cut, "Torn_Butt", job.Lod);
            }
        }

        void Pose(Fallen one, float angle, float slid, float lift)
        {
            var axis = Vector3.Cross(Vector3.up, one.Way);
            var from = one.Hinge;

            if (!one.Uprooted && !one.Halves && !one.Torn)
            {
                // It turns over the edge of the stump, as on a hinge.
                from += one.Way * (one.Thick * (1 - Mathf.Cos(angle))) + Vector3.up * (one.Thick * Mathf.Sin(angle));
            }

            one.Trunk.transform.SetPositionAndRotation(Vector3.Lerp(from, one.Rests, slid) + Vector3.up * lift, Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis));
        }

        void Fall(Fallen one, float dt)
        {
            var lift = 0f;

            if (one.Hop > 0)
            {
                // Thrown up with its roots; in the air it only begins to lean.
                one.Air += dt;
                lift = Mathf.Sqrt(2 * 9.81f * one.Hop) * one.Air - 4.905f * one.Air * one.Air;

                if (lift <= 0)
                {
                    lift = 0;
                    one.Hop = 0;
                    Thud(one.Hinge, 0.9f, 1 + one.Thick * 4);
                }

                dt *= 0.45f;
            }

            one.Fall.Step(dt);
            one.Angle = one.Fall.Angle;
            // The last fibres hold it until it leans by some fifty degrees; then it slides off its stump.
            var holds = one.Uprooted || one.Halves ? 0 : Mathf.Min(0.92f, one.Fall.Rest * 0.55f);
            var t = Mathf.Clamp01((one.Fall.Angle - holds) / Mathf.Max(0.05f, (one.Fall.Rest - holds) * (holds > 0 ? 0.9f : 0.55f)));
            Pose(one, one.Angle, t * t * (3 - 2 * t), lift);

            if (one.Fall.Struck > 0 || one.Fall.Done)
            {
                one.Wounds.Lies = one.Angle;
                Struck(one, Mathf.Max(1, one.Fall.Struck));
                // The blow is spent in the ground; it springs a little, settles on its limbs, and goes where the slope takes it.
                var back = Mathf.Min(0.35f, one.Fall.Struck / Mathf.Max(1, one.Length) * 0.14f);
                Free(one, Vector3.up * 0.25f, Vector3.Cross(Vector3.up, one.Way) * -back, false, true).Lands = null;
            }
        }

        void Thud(Vector3 at, float loud, float size)
        {
            Sound.AudioDirector.Play("slam", at, loud, 0.12f);
            field.Fx.Dust(at + Vector3.up * 0.2f, size);
            Game.Shake(0.25f * loud / (1 + Vector3.Distance(Eye(at), at) * 0.03f));
        }

        /// <summary>The limbs under it break off and lie about it.</summary>
        void Break(Fallen one)
        {
            var shape = ShapeOf(one.Stand);

            foreach (var (made, number) in one.Breaks)
            {
                if (made == null)
                {
                    continue;
                }

                var limb = shape.Limbs[one.Gone[number].Number];
                var filter = made.GetComponent<MeshFilter>();
                var worn = made.GetComponent<MeshRenderer>().sharedMaterials;
                var beside = Vector3.Cross(Vector3.up, one.Way) * (Random.value < 0.5f ? -1 : 1);
                var speed = beside * Random.Range(0.3f, 2.2f) + Vector3.up * Random.Range(0.4f, 1.8f) + one.Way * Random.Range(-0.4f, 1.2f);
                Loose(filter.sharedMesh, worn, made.transform.localToWorldMatrix, limb, one.Gone[number].From, one.Stand, one.Wounds, speed, Random.insideUnitSphere * 1.6f);
                Object.Destroy(made);
            }

            if (one.Breaks.Count > 0)
            {
                Sound.AudioDirector.Play("crack", one.Rests + one.Way * one.Length * 0.7f, Mathf.Clamp01(0.5f + one.Breaks.Count * 0.06f), 0.15f);
            }

            one.Breaks.Clear();
        }

        void Struck(Fallen one, float speed)
        {
            var foot = one.Rests;
            var mass = Matters.Of(one.Wounds.Wood).Density * Mathf.PI * one.Thick * one.Thick * one.Length * 0.4f;
            Break(one);
            field.Rules.Landed(LivingField.To(foot), LivingField.To(one.Way), one.Length, one.Thick, speed, one.Wounds.Wood, one.Key);
            var middle = foot + one.Way * one.Length * 0.6f;
            middle.y = field.Rules.Ground(middle.x, middle.z);
            var weight = Mathf.Clamp01(mass / 2500) * Mathf.Clamp01(speed / 14);
            Sound.AudioDirector.Play("slam", middle, Mathf.Clamp01(0.25f + weight), 0.12f);
            Game.Shake(Mathf.Clamp(weight * 0.9f, 0.02f, 0.8f) / (1 + (Game.Rig != null ? Vector3.Distance(Game.Rig.transform.position, middle) * 0.03f : 0)));

            for (var s = 0.25f; s < 1.01f; s += 0.15f)
            {
                var at = foot + one.Way * one.Length * s;
                at.y = field.Rules.Ground(at.x, at.z) + 0.3f;
                field.Fx.Dust(at, 0.8f + one.Thick * 3 + one.Crown * s * 0.5f);
                field.Fx.Leaves(at + Vector3.up, 0.5f * one.Wounds.Leaves, one.Wounds.Wood, one.Wounds.Kind, one.Stand.Scale);
            }

            // Whoever stood under it (decided for the game: by its weight and speed, no more than three palms' worth for a giant).
            foreach (var actor in new List<Actor>(Actor.All))
            {
                if (!actor.Alive)
                {
                    continue;
                }

                var to = actor.transform.position - foot;
                var along = Vector3.Dot(new Vector3(to.x, 0, to.z), one.Way);
                var beside = (new Vector3(to.x, 0, to.z) - one.Way * along).magnitude;

                if (along < 0.5f || along > one.Length || beside > one.Thick + actor.Radius + 0.15f || to.y > 3)
                {
                    continue;
                }

                var harm = Mathf.Clamp(mass * speed * 0.004f * along / one.Length, 2, 90);

                if (actor is Hero hero)
                {
                    hero.TakeHit(Mathf.Min(harm, Game.Session.Stats.MaxHealth * 0.45f), foot);
                }
                else if (actor is Enemy enemy)
                {
                    enemy.TakeHit(harm, false, foot, 1.2f);
                }
            }
        }

        /// <summary>A tree that lies and was cut out of its plainer mesh is cut again, the same way, out of the finest; until that is made the plain one lies there.</summary>
        void Refine(Job job, TreeWork.Cutting cut)
        {
            foreach (var log in Logs.All)
            {
                if (log.Owner != job.Falls)
                {
                    continue;
                }

                job.Falls.Plain = false;
                log.Owner = null;

                if (cut.Falls != null && cut.Fell != null)
                {
                    Logs.Finer(log, cut.Fell, TreeWork.Make(cut.Falls, "Felled trunk"), Worn(job, cut.Falls.Parts.Length, cut));
                }

                return;
            }
        }

        // ------------------------------------------------------------------ Every frame

        public void Update(Vector3 hero, float dt)
        {
            look -= Time.unscaledDeltaTime;

            if (thrown.Count > 0)
            {
                foreach (var pair in new List<KeyValuePair<long, Thrown>>(thrown))
                {
                    Restand(pair.Key, pair.Value);
                }

                thrown.Clear();
            }

            for (var i = 0; i < jobs.Count; i++)
            {
                if (!jobs[i].Work.IsCompleted)
                {
                    continue;
                }

                var job = jobs[i];
                jobs.RemoveAt(i);
                Built(job);

                // One a frame: a mesh of a hundred thousand triangles takes its time to hand over.
                break;
            }

            for (var i = fallen.Count - 1; i >= 0; i--)
            {
                if (fallen[i].Falling && fallen[i].Trunk != null)
                {
                    Fall(fallen[i], dt);
                }
            }

            Logs.Update(hero, LivingField.Wind, dt);
            Fit();
            Lean(dt);
            Glow(dt);

            if (look > 0)
            {
                return;
            }

            look = 0.7f;
            Around(hero);
            Upright(hero);
        }

        /// <summary>The remains of what was felled before, made as the hero comes near and put away as they go.</summary>
        void Around(Vector3 hero)
        {
            var finer = jobs.Exists(job => job.Finer);

            for (var i = fallen.Count - 1; i >= 0; i--)
            {
                var one = fallen[i];

                if (one.Trunk == null)
                {
                    continue;
                }

                Tint(one);
            }

            foreach (var log in Logs.All)
            {
                // One at a time: the finest mesh of a great tree is large.
                if (!finer && log.Owner is Fallen one && one.Plain && log.Cuts.Count == 0 && !log.Parting && (log.Middle - hero).sqrMagnitude < Fine * Fine * 0.7f)
                {
                    finer = true;
                    Ask(one.Stand, one.Wounds, one.Gone, one.Gone.Length, 0, false, one).Finer = true;
                }
            }

            // What the rules have forgotten has grown again: what lay there of it is gone.
            unknown.Clear();

            foreach (var key in lain)
            {
                if (!field.Rules.Trees.ContainsKey(key))
                {
                    unknown.Add(key);
                }
            }

            foreach (var key in unknown)
            {
                lain.Remove(key);
                Logs.Forget(key);
                Away(key);
                Forest.Hidden.Remove(key);
                Forest.Gone.Remove(key);
                Forest.Again();
            }

            var started = 0;

            foreach (var tree in field.Rules.Trees.Values)
            {
                if (!tree.Down || lain.Contains(tree.Key) || fallen.Exists(one => one.Key == tree.Key))
                {
                    continue;
                }

                var (x, z) = LivingWorld.PlaceOf(tree.Key);

                if ((x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) < Near * Near)
                {
                    Start(tree.Key, false);

                    if (++started >= 3)
                    {
                        break;
                    }
                }
            }

            // What may be broken soon is read beforehand.
            round.Clear();
            Forest.Near(hero, 30, true, round);

            foreach (var stand in round)
            {
                Ready(Breed(Trees.All[stand.Thing.Species].Id));
            }
        }

        readonly List<long> unknown = new List<long>();

        /// <summary>Takes a piece away with the meshes that were made for it.</summary>
        public static void Drop(GameObject made)
        {
            if (made == null)
            {
                return;
            }

            foreach (var filter in made.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.gameObject.name != Kit)
                {
                    Object.Destroy(filter.sharedMesh);
                }
            }

            foreach (var solid in made.GetComponentsInChildren<MeshCollider>())
            {
                Object.Destroy(solid.sharedMesh);
            }

            Object.Destroy(made);
        }

        // ------------------------------------------------------------------ Their state

        /// <summary>A burnt tree is black where the fire has been, from the moment it was there; its leaves are gone there, and elsewhere as they were.</summary>
        public static Vector4 StateOf(TreeWounds tree)
        {
            var burns = tree.FireHigh > 0.01f;

            return new Vector4(burns ? Mathf.Max(tree.State.Burnt, 0.85f) : tree.State.Burnt, tree.State.Wet * 0.6f, tree.State.Frozen, 1 - (burns ? Mathf.Max(tree.Before, tree.Leaves) : tree.Leaves));
        }

        /// <summary>A tree's fire as its shaders take it: how it glows, then from what height to what height it has burnt (its own space; nothing told: all of it), and whether the leaves are gone there.</summary>
        public Vector4 FireOf(TreeWounds tree, in Forest.Stand stand)
        {
            var glow = hot.TryGetValue(tree.Key, out var h) ? h : 0;

            if (tree.FireHigh <= 0.01f)
            {
                return new Vector4(glow, 0, 0, 0);
            }

            // What is charred is a hand behind the flames.
            var own = 1 / Mathf.Max(0.01f, stand.Scale);
            var low = tree.FireLow < 0.1f ? -3 : tree.FireLow * own;

            return new Vector4(glow, low, Mathf.Max(low + 0.02f, tree.FireHigh >= tree.Height - 0.05f ? tree.FireHigh * own + 3 : (tree.FireHigh - 0.4f) * own), tree.Leaves < 0.97f || tree.Alight > 0 ? 1 : 0);
        }

        public void Paint(GameObject made, in Vector4 state, in Vector4 fire)
        {
            foreach (var renderer in made.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.GetPropertyBlock(block);
                block.SetVector(StateId, state);
                // The library's pieces have a space of their own: what their place is, they are all through.
                block.SetVector(FireId, renderer.gameObject.name == Kit ? new Vector4(fire.x, 0, 0, 0) : fire);
                renderer.SetPropertyBlock(block);
            }
        }

        /// <summary>A trunk that came down shows what fire, water and frost have done to it.</summary>
        void Tint(Fallen one)
        {
            if (one.Trunk == null)
            {
                return;
            }

            var state = StateOf(one.Wounds);
            var fire = FireOf(one.Wounds, one.Stand);

            if ((state - one.State).sqrMagnitude < 1e-5f && (fire - one.Fire).sqrMagnitude < 1e-5f && one.State != Vector4.zero)
            {
                return;
            }

            one.State = state;
            one.Fire = fire;
            Paint(one.Trunk, state, fire);
        }

        void Paint(Standing one, TreeWounds tree)
        {
            var state = StateOf(tree);
            var fire = FireOf(tree, one.Stand);

            if ((state - one.State).sqrMagnitude < 1e-5f && (fire - one.Fire).sqrMagnitude < 1e-5f)
            {
                return;
            }

            one.State = state;
            one.Fire = fire;
            Paint(one.Object, state, fire);
        }

        /// <summary>What burns glows, and what has burnt out dies down: in half a minute, in the rain at once.</summary>
        void Glow(float dt)
        {
            foreach (var key in field.Rules.Alight)
            {
                if (!hot.ContainsKey(key))
                {
                    hot[key] = 0;
                }
            }

            if (hot.Count == 0)
            {
                return;
            }

            glowing.Clear();
            glowing.AddRange(hot.Keys);

            foreach (var key in glowing)
            {
                var known = field.Rules.Trees.TryGetValue(key, out var tree);
                var burns = known && tree.Alight > 0;
                var now = Mathf.MoveTowards(hot[key], burns ? 1 : 0, dt * (burns ? 0.8f : 0.035f + LivingField.RainNow * 0.5f));
                hot[key] = now;

                if (now <= 0 && !burns)
                {
                    hot.Remove(key);
                }

                if (!known)
                {
                    continue;
                }

                if (standing.TryGetValue(key, out var one))
                {
                    Paint(one, tree);
                }

                foreach (var piece in fallen)
                {
                    if (piece.Key == key)
                    {
                        Tint(piece);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Trees that still stand

        bool Shows(TreeWounds tree) => tree.Down ? !tree.Uprooted : tree.Alight > 0 || hot.ContainsKey(tree.Key) || tree.State.Burnt > 0.04f || tree.State.Frozen > 0.15f || tree.Leaves < 0.9f || tree.LimbsGone.Count > 0 || tree.Split > 0 || tree.Tilt > 0.005f || tree.Notches.Count > 0;

        /// <summary>Nothing but a notch in its bark: from afar it is not seen, and the tree stays with the woods.</summary>
        bool Slight(TreeWounds tree) => !tree.Down && tree.Notches.Count > 0 && tree.Alight <= 0 && !hot.ContainsKey(tree.Key) && tree.State.Burnt <= 0.04f && tree.State.Frozen <= 0.15f && tree.Leaves >= 0.9f && tree.LimbsGone.Count == 0 && tree.Split <= 0 && tree.Tilt <= 0.005f;

        void Upright(Vector3 hero)
        {
            foreach (var tree in field.Rules.Trees.Values)
            {
                // A stump comes with its trunk (Start), unless that lies somewhere by itself.
                if (tree.Down && !lain.Contains(tree.Key) || !Shows(tree) || standing.ContainsKey(tree.Key))
                {
                    continue;
                }

                var (x, z) = LivingWorld.PlaceOf(tree.Key);

                var near = Slight(tree) ? 55 : Near;

                if ((x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) > near * near || !Forest.Find(tree.Key, true, out var stand))
                {
                    continue;
                }

                Stands(stand, tree).Leans = tree.Tilt > 0 && tree.Day == field.Rules.Day ? 0 : tree.Tilt;
            }

            foreach (var key in new List<long>(standing.Keys))
            {
                var one = standing[key];
                var away = (one.Stand.At - hero).magnitude;

                // It is being cut just now: it stands as it is until its pieces are there.
                if (jobs.Exists(job => job.Falls != null && !job.Finer && job.Stand.Key == key))
                {
                    continue;
                }

                if (!field.Rules.Trees.TryGetValue(key, out var tree) || !Shows(tree) || away > (Slight(tree) ? 75 : Near + 40))
                {
                    Away(key);

                    if (tree == null || !tree.Down)
                    {
                        Forest.Hidden.Remove(key);
                        Forest.Gone.Remove(key);
                        Forest.Again();
                    }

                    continue;
                }

                var now = Look(tree);
                var lod = away < (Quality.Level >= 1 ? 45 : 25) ? 0 : away < 110 || now != 0 ? 1 : 2;

                if (now != 0 && one.As[lod] != now)
                {
                    // Its mesh for this distance is not made yet: what there is serves until then.
                    if (!jobs.Exists(job => job.Stand.Key == key && job.Stands && job.Lod == lod))
                    {
                        Ask(one.Stand, tree, tree.LimbsGone.ToArray(), tree.LimbsGone.Count, lod, one.SolidAs != now, null).Stands = true;
                    }

                    if (one.As[1 - lod] == now && one.Lod != 1 - lod)
                    {
                        Wear(one, 1 - lod, tree);
                    }
                }
                else if (lod != one.Lod)
                {
                    Wear(one, lod, tree);
                }

                Paint(one, tree);
            }
        }

        /// <summary>A tree whose roots gave leans over, slowly, and sinks a little.</summary>
        void Lean(float dt)
        {
            foreach (var one in standing.Values)
            {
                if (!field.Rules.Trees.TryGetValue(one.Key, out var tree) || tree.Down || tree.Tilt <= 0 && one.Leans <= 0)
                {
                    continue;
                }

                var now = Mathf.MoveTowards(one.Leans, tree.Tilt, dt * 0.10f);

                if (now == one.Leans && one.Object.transform.hasChanged == false)
                {
                    continue;
                }

                one.Leans = now;
                var way = LivingField.From(tree.Fell);
                way.y = 0;
                var axis = Vector3.Cross(Vector3.up, way.sqrMagnitude > 0.01f ? way.normalized : Vector3.right);
                one.Object.transform.SetPositionAndRotation(one.Stand.At + Vector3.down * now * 1.2f, Quaternion.AngleAxis(now * Mathf.Rad2Deg, axis) * one.Stand.Turn);
                one.Object.transform.hasChanged = false;
            }
        }

        void Away(long key)
        {
            if (!standing.TryGetValue(key, out var one))
            {
                return;
            }

            foreach (var mesh in one.Made)
            {
                if (mesh != null)
                {
                    Object.Destroy(mesh);
                }
            }

            if (one.Collider != null && one.Collider.sharedMesh != null)
            {
                Object.Destroy(one.Collider.sharedMesh);
            }

            Object.Destroy(one.Object);
            standing.Remove(key);
        }

        // ------------------------------------------------------------------ Where its flames are

        /// <summary>What holds the part of a hurt tree at a height: the piece that fell with it, or what stands.</summary>
        bool Holder(TreeWounds tree, float high, out Matrix4x4 to, out Forest.Stand stand)
        {
            Fallen found = null;

            foreach (var piece in fallen)
            {
                if (piece.Key == tree.Key && piece.Body != null && high >= piece.Cut - 0.05f && (piece.Top <= 0 || high < piece.Top) && (found == null || Random.value < 0.5f))
                {
                    found = piece;
                }
            }

            if (found != null)
            {
                to = found.Body.transform.localToWorldMatrix;
                stand = found.Stand;

                return true;
            }

            if (tree.Down && high > tree.Stump + 0.5f)
            {
                // That part of it lies somewhere and burns by itself.
                to = default;
                stand = default;

                return false;
            }

            if (standing.TryGetValue(tree.Key, out var one))
            {
                to = one.Object.transform.localToWorldMatrix;
                stand = one.Stand;

                return true;
            }

            var there = Forest.Find(tree.Key, true, out stand);
            to = there ? stand.Matrix : Matrix4x4.identity;

            return there;
        }

        /// <summary>How far out from its trunk a tree's crown reaches at a height: a fir's is a cone, the others' are round.</summary>
        static float Around(TreeWounds tree, Forest.Stand stand, float up)
        {
            var share = Mathf.Clamp01((up - tree.CrownBase) / Mathf.Max(0.5f, tree.Height - tree.CrownBase));

            return stand.Tree.Model.CrownRadius * stand.Scale * ((tree.Kind ?? "").ToLowerInvariant().Contains("fir") ? 0.05f + 0.95f * (1 - share) : Mathf.Sqrt(Mathf.Max(0.08f, 1 - (2 * share - 0.8f) * (2 * share - 0.8f))));
        }

        /// <summary>
        /// A place on a burning tree where a flame stands now, wherever the piece lies: on a leaf or on the bark of what is really there (told by
        /// its trunk's line and its crown's breadth alone, half of them hung in the air about a tree that had fallen apart). Where its leaves
        /// burn, some metres under the front of the fire, the whole crown is a torch: great sheets as broad as itself and tongues before them.
        /// Below that only the wood burns on: small ones on the bark, out along the boughs the fire has passed.
        /// </summary>
        /// <param name="sheet">A great one is asked for: there is none when no leaf burns.</param>
        public bool Flame(TreeWounds tree, bool sheet, out Vector3 at, out float size)
        {
            at = default;
            size = 0;

            // It dies down at the end.
            if (tree.Alight < 6 && Random.value > tree.Alight / 6)
            {
                return false;
            }

            var high = Mathf.Max(0.4f, tree.FireHigh);
            var low = Mathf.Min(tree.FireLow, high - 0.3f);
            var leafy = tree.Leaves > 0.05f && tree.Wood != Matter.DeadWood && high > tree.CrownBase + 0.3f;

            if (sheet && !leafy)
            {
                return false;
            }

            if (sheet || leafy && Random.value < 0.75f)
            {
                var deep = Mathf.Clamp((tree.Height - tree.CrownBase) * 0.36f, 1.2f, 7.5f);
                var under = Mathf.Pow(Random.value, sheet ? 1.1f : 1.2f);
                var foot = Mathf.Max(low, tree.CrownBase * 0.8f, high - deep * (under + (sheet ? 0.15f : 0)));

                if (!On(tree, true, foot, out at, out _, out var whose, out var half, sheet ? 0.6f : 1))
                {
                    return false;
                }

                var wide = Around(tree, whose, foot) * (half ? 0.65f : 1);
                size = sheet ? Mathf.Clamp(wide * 2, 0.9f, 6) * (1 - 0.35f * under) : Mathf.Clamp(0.5f + wide * 0.35f, 0.4f, 2.1f) * (1 - 0.45f * under);

                return true;
            }

            var up = !leafy && Random.value < 0.5f ? Mathf.Max(low, high - Random.value * 2.5f) : Random.Range(low, high);

            if (!On(tree, false, up, out at, out var thick, out var stand, out _, 1))
            {
                return false;
            }

            size = thick > 0 ? 0.3f + thick * stand.Scale * 1.9f : Random.Range(0.35f, 0.55f);

            return true;
        }

        /// <summary>A place on what there is of a tree at a height: on its leaves or on its wood, of all its pieces those the sooner that have the more of it there.</summary>
        /// <param name="out_">How far out from its trunk's line: 1 on the very leaf, 0 on the line.</param>
        bool On(TreeWounds tree, bool leaves, float high, out Vector3 at, out float thick, out Forest.Stand stand, out bool half, float out_)
        {
            var most = 0;
            Vector4 found = default;
            var to = Matrix4x4.identity;
            var lies = false;
            stand = default;
            half = false;

            foreach (var piece in fallen)
            {
                if (piece.Key != tree.Key || piece.Body == null)
                {
                    continue;
                }

                var mesh = piece.Body.GetComponent<MeshFilter>().sharedMesh;

                if (piece.Tinder == null || piece.Tinder.Of != mesh)
                {
                    piece.Tinder = Gather(mesh, piece.Body.GetComponent<MeshRenderer>().sharedMaterials, ShapeOf(piece.Stand));
                }

                if (Some(leaves ? piece.Tinder.Leaves : piece.Tinder.Wood, high / piece.Stand.Scale, ref most, ref found))
                {
                    (to, stand, half, lies) = (piece.Body.transform.localToWorldMatrix, piece.Stand, piece.Halves, true);
                }
            }

            if (standing.TryGetValue(tree.Key, out var one))
            {
                if (one.Tinder == null || one.Tinder.Of != one.Filter.sharedMesh)
                {
                    one.Tinder = Gather(one.Filter.sharedMesh, one.Renderer.sharedMaterials, ShapeOf(one.Stand));
                }

                if (Some(leaves ? one.Tinder.Leaves : one.Tinder.Wood, high / one.Stand.Scale, ref most, ref found))
                {
                    (to, stand, half, lies) = (one.Object.transform.localToWorldMatrix, one.Stand, false, false);
                }
            }
            else if (most == 0 && !Forest.Hidden.Contains(tree.Key) && Forest.Find(tree.Key, true, out var whole))
            {
                // One the woods draw: all trees of its look have the same places.
                var mesh = whole.Tree.Lods[1];

                if (!kinds.TryGetValue(mesh, out var tinder))
                {
                    kinds[mesh] = tinder = Gather(mesh, whole.Tree.Materials[1], ShapeOf(whole));
                }

                if (Some(leaves ? tinder.Leaves : tinder.Wood, high / whole.Scale, ref most, ref found))
                {
                    (to, stand) = (whole.Matrix, whole);
                }
            }

            thick = found.w;
            at = default;

            if (most == 0)
            {
                return false;
            }

            Vector3 own = found;

            if (out_ < 1)
            {
                var trunk = ShapeOf(stand).Trunk;
                own = Vector3.Lerp(LivingField.From(trunk.At(Mathf.Clamp01(own.y / Mathf.Max(0.1f, trunk.Tip.Y)), out _, out _)), own, out_);
            }

            at = to.MultiplyPoint3x4(own);

            if (lies)
            {
                // What is pressed into the ground burns along it.
                at.y = Mathf.Max(at.y, field.Rules.Ground(at.x, at.z) + 0.04f);
            }

            return true;
        }

        readonly Dictionary<Mesh, Tinder> kinds = new Dictionary<Mesh, Tinder>();
        static readonly List<Vector3> corners = new List<Vector3>();
        static readonly List<int> threes = new List<int>();

        /// <summary>One of the places that lie about a height, if there are any: the more of them, the sooner it is taken instead of one found before.</summary>
        static bool Some(Vector4[] places, float high, ref int most, ref Vector4 found)
        {
            for (var wide = 0.35f; wide < 1.5f; wide *= 3)
            {
                int from = Below(places, high - wide), n = Below(places, high + wide) - from;

                if (n > 0)
                {
                    most += n;

                    if (Random.Range(0, most) >= n)
                    {
                        return false;
                    }

                    found = places[from + Random.Range(0, n)];

                    return true;
                }
            }

            return false;
        }

        /// <summary>How many of the places lie lower.</summary>
        static int Below(Vector4[] places, float high)
        {
            int a = 0, b = places.Length;

            while (a < b)
            {
                var middle = (a + b) / 2;
                (a, b) = places[middle].y < high ? (middle + 1, b) : (a, middle);
            }

            return a;
        }

        /// <summary>Some hundreds of places of a mesh, spread evenly over its leaves and over its wood.</summary>
        static Tinder Gather(Mesh mesh, Material[] worn, TreeShape shape)
        {
            mesh.GetVertices(corners);
            var tinder = new Tinder { Of = mesh, Leaves = Places(mesh, worn, true, 240, shape), Wood = Places(mesh, worn, false, 160, shape) };
            corners.Clear();
            threes.Clear();

            return tinder;
        }

        static Vector4[] Places(Mesh mesh, Material[] worn, bool leaves, int many, TreeShape shape)
        {
            long all = 0;

            for (var p = 0; p < mesh.subMeshCount && p < worn.Length; p++)
            {
                all += Leaves(worn[p]) == leaves ? mesh.GetIndexCount(p) / 3 : 0;
            }

            var places = new Vector4[Mathf.Min(many, (int)all)];
            var n = 0;
            long before = 0;

            for (var p = 0; p < mesh.subMeshCount && p < worn.Length && n < places.Length; p++)
            {
                if (Leaves(worn[p]) != leaves)
                {
                    continue;
                }

                mesh.GetIndices(threes, p);
                long here = threes.Count / 3;

                for (; n < places.Length && (long)n * all / places.Length < before + here; n++)
                {
                    var three = (int)((long)n * all / places.Length - before) * 3;
                    var at = (corners[threes[three]] + corners[threes[three + 1]] + corners[threes[three + 2]]) / 3;
                    places[n] = at;

                    if (!leaves)
                    {
                        var trunk = shape.Trunk.At(Mathf.Clamp01(at.y / Mathf.Max(0.1f, shape.Trunk.Tip.Y)), out var thick, out _);
                        places[n].w = new Vector2(at.x - trunk.X, at.z - trunk.Z).magnitude < thick * 1.6f ? thick : 0;
                    }
                }

                before += here;
            }

            System.Array.Sort(places, (a, b) => a.y.CompareTo(b.y));

            return places;
        }

        /// <summary>The middle of a tree's fire, for the light it gives.</summary>
        public bool Heart(TreeWounds tree, out Vector3 at)
        {
            var up = (tree.FireLow + Mathf.Max(0.5f, tree.FireHigh)) * 0.5f;
            at = default;

            if (!Holder(tree, up, out var to, out var stand))
            {
                return false;
            }

            var trunk = ShapeOf(stand).Trunk;
            at = to.MultiplyPoint3x4(LivingField.From(trunk.At(Mathf.Clamp01(up / Mathf.Max(0.1f, trunk.Tip.Y * stand.Scale)), out _, out _)));

            return true;
        }

        // ------------------------------------------------------------------ What a look falls on

        /// <summary>The tree a place belongs to: its trunk is there, or one of its boughs.</summary>
        public bool TreeAt(Vector3 at, out Forest.Stand found)
        {
            round.Clear();
            Forest.Near(at, 9, true, round);
            var least = 0.7f;
            found = default;

            foreach (var stand in round)
            {
                if (stand.Tree.Model == null || Forest.Gone.Contains(stand.Key) && field.Rules.Trees.TryGetValue(stand.Key, out var tree) && tree.Down)
                {
                    continue;
                }

                var near = LivingField.NearOf(stand);
                var gap = near.Gap(LivingField.To(at), out _, out _);

                for (var i = 0; i < near.Shape.Limbs.Count && gap > 0.2f; i++)
                {
                    gap = Mathf.Min(gap, near.LimbGap(i, LivingField.To(at), out _));
                }

                if (gap < least)
                {
                    least = gap;
                    found = stand;
                }
            }

            return least < 0.7f;
        }

        /// <summary>The trunk a wide force meets on its way though the look itself goes by: no farther aside than `wide`, nearer than `far`.</summary>
        public bool TrunkOn(Vector3 eye, Vector3 way, float wide, ref float far, out Vector3 at)
        {
            var seen = new HashSet<long>();
            var found = false;
            at = eye;

            for (var s = 0f; s < far + 3; s += 6)
            {
                round.Clear();
                Forest.Near(eye + way * s, 6, true, round);

                foreach (var stand in round)
                {
                    if (!seen.Add(stand.Key) || stand.Tree.Model == null || field.Rules.Trees.TryGetValue(stand.Key, out var tree) && tree.Down)
                    {
                        continue;
                    }

                    var near = LivingField.NearOf(stand);
                    var line = near.Shape.Trunk;
                    // A clump of bamboo is as wide as its stems stand apart.
                    var thick = near.Radius + (near.Kind != null && near.Kind.Contains("bamboo") ? 0.75f * near.Size : 0);

                    for (var k = 1; k < line.Points.Length; k++)
                    {
                        Vector3 a = LivingField.From(near.World(line.Points[k - 1])), b = LivingField.From(near.World(line.Points[k]));

                        // What the look itself hits is nearer than the trunk's middle by half its thickness.
                        if (!Meets(eye, way, a, b, thick + wide, out var on) || on < 0.6f || on > far - 0.1f)
                        {
                            continue;
                        }

                        far = on;
                        found = true;
                        var here = eye + way * on;
                        var share = Mathf.Clamp01(Vector3.Dot(here - a, b - a) / Mathf.Max(1e-4f, (b - a).sqrMagnitude));
                        var middle = Vector3.Lerp(a, b, share);
                        at = middle + Vector3.ClampMagnitude(here - middle, near.Radius);
                    }
                }
            }

            return found;
        }

        /// <summary>The bough a look falls on first, nearer than `far`: one may strike at the crown, not only at what is solid.</summary>
        public bool LimbOn(Vector3 eye, Vector3 way, ref float far, out Vector3 at)
        {
            var seen = new HashSet<long>();
            var found = false;
            at = eye;

            for (var s = 0f; s < far + 4; s += 7)
            {
                round.Clear();
                Forest.Near(eye + way * s, 9, true, round);

                foreach (var stand in round)
                {
                    if (!seen.Add(stand.Key) || stand.Tree.Model == null)
                    {
                        continue;
                    }

                    var near = LivingField.NearOf(stand);

                    if (!field.Rules.Trees.TryGetValue(stand.Key, out var tree))
                    {
                        tree = null;
                    }

                    for (var i = 0; i < near.Shape.Limbs.Count; i++)
                    {
                        var limb = near.Shape.Limbs[i];

                        if (tree != null && !Timber.Has(tree, near, i))
                        {
                            continue;
                        }

                        var leafy = tree == null || tree.Leaves > 0.3f ? Mathf.Min(0.4f, 0.06f + limb.Long * near.Size * 0.05f) : 0.04f;

                        for (var k = 1; k < limb.Points.Length; k++)
                        {
                            var a = LivingField.From(near.World(limb.Points[k - 1]));
                            var b = LivingField.From(near.World(limb.Points[k]));

                            if (Meets(eye, way, a, b, limb.Radii[k] * near.Size + leafy, out var on) && on > 0.5f && on < far)
                            {
                                far = on;
                                at = eye + way * on;
                                found = true;
                            }
                        }
                    }
                }
            }

            return found;
        }

        /// <summary>Whether a ray comes within a distance of a segment, and how far along the ray that is.</summary>
        static bool Meets(Vector3 eye, Vector3 way, Vector3 a, Vector3 b, float thick, out float on)
        {
            var along = b - a;
            var from = eye - a;
            float d = Vector3.Dot(way, along), e = Vector3.Dot(along, along), f = Vector3.Dot(way, from), g = Vector3.Dot(along, from);
            var flat = e - d * d;
            var t = flat > 1e-6f ? Mathf.Clamp01((g - d * f) / flat) : 0;
            on = Vector3.Dot(a + along * t - eye, way);

            return on > 0 && (eye + way * on - a - along * t).sqrMagnitude < thick * thick;
        }
    }
}
