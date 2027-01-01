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
    /// Trees that were hurt. One that is cut through is cut for real: its mesh is split along the blade's plane at
    /// the height it was hit (Core/Living/MeshCut, on a worker thread: up to a tenth of a second for a giant), the
    /// stump stays, the rest comes down the way the rules say, strikes the ground along its length and lies there
    /// — solid, to be walked on. A charred, frosted or bared tree is drawn by itself with its own state; a cut
    /// that did not go through shows as a wound in the bark. Remains are made only near the hero.
    /// </summary>
    public sealed class Felling
    {
        /// <summary>Remains nearer than this are there; farther ones are put away (their wounds stay in the rules).</summary>
        const float Near = 150;

        /// <summary>A tree's pieces while they are cut, then as they stand and lie.</summary>
        sealed class Felled
        {
            public long Key;
            public Forest.Stand Stand;
            public TreeWounds Wounds;
            public Task<Cutting> Work;
            public GameObject Stump, Trunk;
            public TreeFall Fall;
            public Vector3 Hinge, Rests, Way;
            public float Length, Thick, Crown;
            /// <summary>How high it was cut through (its wounds may be cut lower since), and where its top was broken off before (0: it was whole).</summary>
            public float Cut, Top;
            /// <summary>What stood of it until now, taken away when this cut is made.</summary>
            public GameObject Was;
            public bool Falling;
            /// <summary>It was cut lower while this cut was still being made.</summary>
            public bool Again;
            /// <summary>Cut out of the tree's plainer mesh: it was far off then.</summary>
            public bool Plain;
            /// <summary>The state and the fire it is painted with.</summary>
            public Vector4 State, Fire;
            /// <summary>The trunk's own solid, given to it when it lies.</summary>
            public Mesh Solid;
        }

        sealed class Cutting
        {
            public CutMesh Stump, Trunk, StumpSolid, TrunkSolid;
            public Material[] Materials;
        }

        /// <summary>A standing tree drawn by itself: charred, frosted, bared.</summary>
        sealed class Dressed
        {
            public Forest.Stand Stand;
            public GameObject Object;
            public MeshRenderer Renderer;
            public int Lod = -1;
            public Vector4 State, Fire;
        }

        readonly LivingField field;
        readonly Transform root;
        readonly Dictionary<long, Felled> felled = new Dictionary<long, Felled>();
        /// <summary>Tops of trees that were cut again, lower: only what lies or still falls of them.</summary>
        readonly List<Felled> tops = new List<Felled>();
        readonly Dictionary<long, Dressed> dressed = new Dictionary<long, Dressed>();
        readonly Dictionary<long, GameObject> notches = new Dictionary<long, GameObject>();
        readonly Dictionary<Matter, Material> faces = new Dictionary<Matter, Material>();
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int StateId = Shader.PropertyToID("_State"), FireId = Shader.PropertyToID("_Fire");
        /// <summary>How much each of the burnt ones still glows: 1 while it burns, dying down when the fire is out.</summary>
        readonly Dictionary<long, float> hot = new Dictionary<long, float>();
        readonly List<long> glowing = new List<long>();
        float look;

        public Felling(LivingField field, Transform parent)
        {
            this.field = field;
            root = new GameObject("Hurt trees").transform;
            root.SetParent(parent, false);
        }

        // ------------------------------------------------------------------ What happened

        public void Show(in Happening h)
        {
            var at = LivingField.From(h.At);
            field.Rules.Trees.TryGetValue(h.Key, out var wounds);
            var wood = wounds != null ? wounds.Wood : Matter.Hardwood;

            switch (h.Kind)
            {
                case Happening.What.TreeShook:
                    field.Fx.Leaves(at + Vector3.up * 3, h.Amount, wood);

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
                    Sound.AudioDirector.Play("hit_wood", at, 1, 0.1f);
                    Notched(h.Key);
                    break;

                case Happening.What.TreeLit:
                    Sound.AudioDirector.Play("crack", at, 0.6f, 0.15f);
                    break;

                case Happening.What.TreeFell:
                    if (h.By.Kind == ImpactKind.Lightning)
                    {
                        hot[h.Key] = 1;
                    }

                    field.Fx.Chips(at, LivingField.From(h.Dir), 26, wood);
                    Sound.AudioDirector.Play(wounds != null && wounds.Torn ? "crack" : "hit_wood", at, 1, 0.1f);
                    Sound.AudioDirector.Play("creak", at, 1, 0.1f);
                    Start(h.Key, true);
                    break;
            }
        }

        // ------------------------------------------------------------------ Cutting

        void Start(long key, bool falling)
        {
            if (!field.Rules.Trees.TryGetValue(key, out var wounds) || !Forest.Find(key, true, out var stand))
            {
                return;
            }

            if (felled.TryGetValue(key, out var old))
            {
                if (falling && wounds.Stump < old.Cut - 0.05f)
                {
                    // Its turn comes when the first cut is made.
                    old.Again = old.Work != null;

                    if (old.Work == null && old.Stump != null)
                    {
                        Lower(old);
                    }
                }

                return;
            }

            var one = new Felled { Key = key, Stand = stand, Wounds = wounds, Falling = falling, Cut = wounds.Stump };
            felled[key] = one;

            // The finest mesh close by only; from afar the next one, and the finest when the walker comes up to it (Finer).
            var camera = Game.Rig != null ? Game.Rig.transform.position : stand.At;
            one.Plain = (camera - stand.At).sqrMagnitude > Fine * Fine;
            var lod = one.Plain ? 1 : 0;
            var tree = stand.Tree;
            Cut(one, tree.Lods[lod], tree.Solid, tree.Materials[lod]);
        }

        /// <summary>Nearer than this a tree is cut out of its finest mesh.</summary>
        static float Fine => Quality.Level >= 1 ? 45 : 16;

        /// <summary>A tree that lies and was cut out of its plainer mesh is cut again, the same way, out of the finest; until that is made the plain one lies there.</summary>
        void Finer(Felled one)
        {
            one.Was = new GameObject("Plain pieces");
            one.Was.transform.SetParent(root, false);
            one.Stump.transform.SetParent(one.Was.transform, true);
            one.Trunk.transform.SetParent(one.Was.transform, true);

            if (one.Solid != null && one.Trunk.GetComponentInChildren<MeshCollider>() == null)
            {
                Object.Destroy(one.Solid);
            }

            one.Stump = one.Trunk = null;
            one.Solid = null;
            one.Plain = false;
            var tree = one.Stand.Tree;
            Cut(one, tree.Lods[0], tree.Solid, tree.Materials[0]);
        }

        /// <summary>What was left standing of a broken tree is cut once more, lower: its stump comes down as a log, and what fell before lies where it lay.</summary>
        void Lower(Felled old)
        {
            var one = new Felled { Key = old.Key, Stand = old.Stand, Wounds = old.Wounds, Falling = true, Cut = old.Wounds.Stump, Top = old.Cut, Was = old.Stump };
            var solid = old.Stump.GetComponent<MeshCollider>();
            old.Stump = null;
            old.Again = false;
            tops.Add(old);
            felled[one.Key] = one;
            Cut(one, one.Was.GetComponent<MeshFilter>().sharedMesh, solid != null ? solid.sharedMesh : null, one.Was.GetComponent<MeshRenderer>().sharedMaterials);
        }

        /// <summary>Splits a mesh (and its solid) along the blade's plane, on a worker.</summary>
        void Cut(Felled one, Mesh whole, Mesh whole_, Material[] materials)
        {
            var stand = one.Stand;
            var mesh = Read(whole);
            var solid = whole_ != null ? Read(whole_) : null;
            var cards = new bool[materials.Length];

            for (var i = 0; i < cards.Length; i++)
            {
                cards[i] = Leaves(materials[i]);
            }

            // The blade's plane in the tree's own space.
            var normal = LivingField.To(Quaternion.Inverse(stand.Turn) * LivingField.From(one.Wounds.Plane));
            var height = new V3(0, one.Cut / Mathf.Max(0.01f, stand.Scale), 0);
            one.Work = Task.Run(() =>
            {
                var done = new Cutting { Materials = materials };
                (done.Stump, done.Trunk, _) = MeshCut.Cut(mesh, height, normal, cards);

                if (solid != null)
                {
                    (done.StumpSolid, done.TrunkSolid, _) = MeshCut.Cut(solid, height, normal);
                }

                return done;
            });
        }

        static bool Leaves(Material material) => material != null && material.name.StartsWith("Foliage");

        /// <summary>A mesh's arrays as the cutter takes them (the main thread's part of the work: a copy).</summary>
        public static CutMesh Read(Mesh mesh)
        {
            var parts = mesh.subMeshCount;
            // The boughs painted on cards bring two more sets of numbers (see Forest.MeshOf): without them their corners fly apart.
            var stemmed = mesh.HasVertexAttribute(VertexAttribute.TexCoord1) && mesh.HasVertexAttribute(VertexAttribute.TexCoord2);
            var cut = new CutMesh(parts, stemmed);
            var at = mesh.vertices;
            var normals = mesh.normals;
            var uv = mesh.uv;
            var colours = mesh.colors32;
            var stems = new List<Vector4>();
            var ways = new List<Vector4>();
            float[] stem = new float[4], way = new float[4];

            if (stemmed)
            {
                mesh.GetUVs(1, stems);
                mesh.GetUVs(2, ways);
            }

            for (var i = 0; i < at.Length; i++)
            {
                var n = i < normals.Length ? normals[i] : Vector3.up;
                var t = i < uv.Length ? uv[i] : Vector2.zero;
                var c = i < colours.Length ? colours[i] : new Color32(255, 255, 255, 255);
                cut.Add(LivingField.To(at[i]), LivingField.To(n), new Vec2(t.x, t.y), c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);

                if (stemmed && i < stems.Count && i < ways.Count)
                {
                    for (var k = 0; k < 4; k++)
                    {
                        stem[k] = stems[i][k];
                        way[k] = ways[i][k];
                    }

                    cut.Stems(i, stem, way);
                }
            }

            for (var p = 0; p < parts; p++)
            {
                cut.Parts[p].AddRange(mesh.GetTriangles(p));
            }

            return cut;
        }

        public static Mesh Make(CutMesh cut, string name)
        {
            var count = cut.At.Count;
            var at = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            var colours = new Color32[count];

            for (var i = 0; i < count; i++)
            {
                at[i] = LivingField.From(cut.At[i]);
                normals[i] = LivingField.From(cut.Normal[i]);
                uv[i] = new Vector2(cut.Uv[i].X, cut.Uv[i].Z);
                colours[i] = new Color(cut.Colour[i * 4], cut.Colour[i * 4 + 1], cut.Colour[i * 4 + 2], cut.Colour[i * 4 + 3]);
            }

            var mesh = new Mesh { name = name, indexFormat = count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = at;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.colors32 = colours;

            if (cut.Stemmed)
            {
                var stems = new Vector4[count];
                var ways = new Vector4[count];

                for (var i = 0; i < count; i++)
                {
                    stems[i] = new Vector4(cut.Stem[i * 4], cut.Stem[i * 4 + 1], cut.Stem[i * 4 + 2], cut.Stem[i * 4 + 3]);
                    ways[i] = new Vector4(cut.Way[i * 4], cut.Way[i * 4 + 1], cut.Way[i * 4 + 2], cut.Way[i * 4 + 3]);
                }

                mesh.SetUVs(1, stems);
                mesh.SetUVs(2, ways);
            }

            mesh.subMeshCount = cut.Parts.Length;

            for (var p = 0; p < cut.Parts.Length; p++)
            {
                mesh.SetTriangles(cut.Parts[p], p, false);
            }

            mesh.RecalculateBounds();

            if (cut.Stemmed)
            {
                // The cards turn to the eye: they reach out of the box of their corners.
                var box = mesh.bounds;
                box.Expand(2);
                mesh.bounds = box;
            }

            return mesh;
        }

        /// <summary>The face of a cut through this wood: rings of its own colour; bamboo is hollow.</summary>
        Material FaceOf(Matter wood, bool torn)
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
                material.SetColor("_BaseColor", sap);
                material.SetColor("_Heart", heart);
                material.SetFloat("_Years", wood == Matter.OldWood ? 46 : wood == Matter.Bamboo ? 5 : 20);
                material.SetFloat("_Hollow", wood == Matter.Bamboo ? 0.72f : 0);
                material.SetFloat("_Torn", torn ? 1 : 0);
            }

            faces[key] = material;

            return material;
        }

        void Built(Felled one)
        {
            Cutting cut;

            try
            {
                cut = one.Work.Result;
            }
            catch (System.Exception error)
            {
                Debug.LogError($"GU World: cutting {one.Stand.Tree.Model?.Species.Id} failed: {error}");
                one.Work = null;
                one.Falling = false;
                Drop(one.Was);
                Forest.Hidden.Add(one.Key);
                Forest.Gone.Add(one.Key);
                Forest.Again();

                return;
            }

            one.Work = null;
            Undress(one.Key);
            Drop(one.Was);
            one.Was = null;
            Forest.Hidden.Add(one.Key);
            Forest.Gone.Add(one.Key);
            Forest.Again();
            var stand = one.Stand;
            var materials = new Material[cut.Materials.Length + 1];
            cut.Materials.CopyTo(materials, 0);
            materials[materials.Length - 1] = FaceOf(one.Wounds.Wood, one.Wounds.Torn);
            one.Stump = Piece("Stump", cut.Stump, materials);
            one.Stump.transform.SetPositionAndRotation(stand.At, stand.Turn);
            one.Stump.transform.localScale = Vector3.one * stand.Scale;

            if (cut.StumpSolid != null && one.Stand.Radius > 0.07f)
            {
                one.Stump.AddComponent<MeshCollider>().sharedMesh = Make(cut.StumpSolid, "Stump solid");
            }

            // The rest turns about the hinge: the cut's middle.
            one.Hinge = stand.At + Vector3.up * one.Cut;
            one.Way = LivingField.From(one.Wounds.Fell);
            one.Way = one.Way.sqrMagnitude > 0.01f ? one.Way.normalized : Vector3.right;
            one.Length = Mathf.Max(0.5f, (one.Top > 0 ? one.Top : stand.Height) - one.Cut);
            one.Thick = Mathf.Max(0.04f, stand.Radius);
            one.Crown = Mathf.Min(6, stand.Height * (one.Wounds.Wood == Matter.Bamboo ? 0.06f : 0.16f));

            if (one.Top > 0)
            {
                // A log without its top has the fewer limbs to lie on, the lower it was broken.
                one.Crown *= Mathf.Clamp01((one.Top / Mathf.Max(1, stand.Height) - 0.3f) * 1.4f);
            }

            one.Trunk = new GameObject("Felled trunk");
            one.Trunk.transform.SetParent(root, false);
            var body = Piece("Body", cut.Trunk, materials);
            body.transform.SetParent(one.Trunk.transform, false);
            body.transform.localPosition = stand.At - one.Hinge;
            body.transform.localRotation = stand.Turn;
            body.transform.localScale = Vector3.one * stand.Scale;
            one.Trunk.transform.position = one.Hinge;
            one.Solid = cut.TrunkSolid != null ? Make(cut.TrunkSolid, "Trunk solid") : null;
            Tint(one);
            Notched(one.Key);

            // Where its butt comes to: off the stump and onto the ground if it was cut clean, still caught on it if it was torn.
            var off = one.Wounds.Torn ? Vector3.zero : one.Way * (one.Thick * 1.6f + 0.2f);
            one.Rests = one.Hinge + off;

            if (!one.Wounds.Torn)
            {
                one.Rests.y = field.Rules.Ground(one.Rests.x, one.Rests.z) + one.Thick * 0.85f;
            }

            var foot = field.Rules.Ground(one.Rests.x, one.Rests.z);
            var rest = TreeFall.RestOver(s => field.Rules.Ground(one.Rests.x + one.Way.x * s, one.Rests.z + one.Way.z * s) - foot, one.Rests.y - foot, one.Length, one.Thick, one.Crown);
            one.Fall = new TreeFall(one.Length, one.Crown, rest);

            if (!one.Falling)
            {
                Pose(one, one.Wounds.Lies > 0.1f ? one.Wounds.Lies : rest, 1);
                Lies(one);
            }
        }

        GameObject Piece(string name, CutMesh cut, Material[] materials)
        {
            var made = new GameObject(name);
            made.transform.SetParent(root, false);
            made.AddComponent<MeshFilter>().sharedMesh = Make(cut, name);
            var renderer = made.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = Quality.Level >= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;

            return made;
        }

        /// <summary>Its stump and its trunk show what fire, water and frost have done to it.</summary>
        void Tint(Felled one)
        {
            if (one.Work != null)
            {
                return;
            }

            var state = new Vector4(one.Wounds.State.Burnt, one.Wounds.State.Wet, one.Wounds.State.Frozen, 1 - one.Wounds.Leaves);
            var fire = FireOf(one.Wounds, one.Stand);

            if ((state - one.State).sqrMagnitude < 1e-5f && (fire - one.Fire).sqrMagnitude < 1e-5f && one.State != Vector4.zero)
            {
                return;
            }

            one.State = state;
            one.Fire = fire;

            foreach (var made in new[] { one.Stump, one.Trunk })
            {
                if (made == null)
                {
                    continue;
                }

                foreach (var renderer in made.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.GetPropertyBlock(block);
                    block.SetVector(StateId, state);
                    block.SetVector(FireId, fire);
                    renderer.SetPropertyBlock(block);
                }
            }
        }

        /// <summary>A tree's fire as its shaders take it: how it glows, then from what height to what height it has burnt (its own space; nothing told: all of it).</summary>
        Vector4 FireOf(TreeWounds tree, in Forest.Stand stand) => new Vector4(hot.TryGetValue(tree.Key, out var glow) ? glow : 0, 0, 0, 0);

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

                if (dressed.TryGetValue(key, out var one))
                {
                    Paint(one, tree);
                }
                else if (felled.TryGetValue(key, out var broken))
                {
                    Tint(broken);
                }
            }
        }

        // ------------------------------------------------------------------ Falling

        void Pose(Felled one, float angle, float slid)
        {
            var axis = Vector3.Cross(Vector3.up, one.Way);
            one.Trunk.transform.SetPositionAndRotation(Vector3.Lerp(one.Hinge, one.Rests, slid), Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis));
        }

        void Fall(Felled one, float dt)
        {
            one.Fall.Step(dt);
            // It slides off its stump in the first half of the fall.
            var t = Mathf.Clamp01(one.Fall.Angle / (one.Fall.Rest * 0.55f));
            Pose(one, one.Fall.Angle, t * t * (3 - 2 * t));

            if (one.Fall.Struck > 0)
            {
                Struck(one, one.Fall.Struck);
            }

            if (one.Fall.Done)
            {
                one.Falling = false;
                Lies(one);

                if (felled.TryGetValue(one.Key, out var last) && last == one)
                {
                    one.Wounds.Lies = one.Fall.Angle;
                }
            }
        }

        void Struck(Felled one, float speed)
        {
            var foot = one.Rests;
            var mass = Matters.Of(one.Wounds.Wood).Density * Mathf.PI * one.Thick * one.Thick * one.Length * 0.4f;
            field.Rules.Landed(LivingField.To(foot), LivingField.To(one.Way), one.Length, one.Thick, speed, one.Wounds.Wood);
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
                field.Fx.Leaves(at + Vector3.up, 0.5f * one.Wounds.Leaves, one.Wounds.Wood);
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

        /// <summary>It lies: solid now, a path for the hero.</summary>
        void Lies(Felled one)
        {
            if (one.Solid == null || one.Trunk == null || one.Trunk.transform.childCount == 0 || one.Stand.Radius < 0.07f)
            {
                return;
            }

            var body = one.Trunk.transform.GetChild(0).gameObject;

            if (body.GetComponent<MeshCollider>() == null)
            {
                body.AddComponent<MeshCollider>().sharedMesh = one.Solid;
            }
        }

        // ------------------------------------------------------------------ Every frame

        public void Update(Vector3 hero, float dt)
        {
            look -= Time.unscaledDeltaTime;

            foreach (var one in felled.Values)
            {
                if (one.Work != null)
                {
                    if (one.Work.IsCompleted)
                    {
                        Built(one);

                        if (one.Again && one.Stump != null)
                        {
                            Lower(one);
                        }

                        // One a frame: a mesh of a hundred thousand triangles takes its time to hand over.
                        break;
                    }
                }
                else if (one.Falling && one.Trunk != null)
                {
                    Fall(one, dt);
                }
            }

            foreach (var one in tops)
            {
                if (one.Falling && one.Trunk != null)
                {
                    Fall(one, dt);
                }
            }

            Glow(dt);

            if (look > 0)
            {
                return;
            }

            look = 0.7f;
            Remains(hero);
            Dress(hero);
        }

        /// <summary>The remains of what was felled before, made as the hero comes near and put away as they go.</summary>
        void Remains(Vector3 hero)
        {
            var finer = false;

            foreach (var key in new List<long>(felled.Keys))
            {
                var one = felled[key];
                var far = (one.Stand.At - hero).magnitude > Near + 40;

                if (one.Work == null && !one.Falling && (far || !field.Rules.Trees.ContainsKey(key)))
                {
                    Clear(one);
                    felled.Remove(key);
                    Unnotch(key);
                }
                else
                {
                    Tint(one);

                    // One at a time: the finest mesh of a great tree is large.
                    if (one.Plain && !one.Falling && one.Work == null && one.Stump != null && one.Trunk != null && !finer && (one.Stand.At - hero).sqrMagnitude < Fine * Fine * 0.7f)
                    {
                        finer = true;
                        Finer(one);
                    }
                }
            }

            for (var i = tops.Count - 1; i >= 0; i--)
            {
                var one = tops[i];

                if (!one.Falling && ((one.Stand.At - hero).magnitude > Near + 40 || !field.Rules.Trees.ContainsKey(one.Key)))
                {
                    Clear(one);
                    tops.RemoveAt(i);
                }
            }

            var started = 0;

            foreach (var tree in field.Rules.Trees.Values)
            {
                if (!tree.Down || felled.ContainsKey(tree.Key))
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
        }

        static void Clear(Felled one)
        {
            Drop(one.Stump);
            Drop(one.Trunk);
            Drop(one.Was);

            if (one.Solid != null)
            {
                Object.Destroy(one.Solid);
            }
        }

        /// <summary>Takes a piece away with the meshes that were made for it.</summary>
        static void Drop(GameObject made)
        {
            if (made == null)
            {
                return;
            }

            foreach (var filter in made.GetComponentsInChildren<MeshFilter>())
            {
                Object.Destroy(filter.sharedMesh);
            }

            foreach (var solid in made.GetComponentsInChildren<MeshCollider>())
            {
                Object.Destroy(solid.sharedMesh);
            }

            Object.Destroy(made);
        }

        // ------------------------------------------------------------------ Trees that still stand

        static Vector4 StateOf(TreeWounds tree) => new Vector4(tree.State.Burnt, tree.State.Wet * 0.6f, tree.State.Frozen, 1 - tree.Leaves);

        bool Shows(TreeWounds tree) => !tree.Down && (tree.Alight > 0 || hot.ContainsKey(tree.Key) || tree.State.Burnt > 0.04f || tree.State.Frozen > 0.15f || tree.Leaves < 0.9f);

        void Dress(Vector3 hero)
        {
            foreach (var tree in field.Rules.Trees.Values)
            {
                if (!Shows(tree) || dressed.ContainsKey(tree.Key) || felled.ContainsKey(tree.Key))
                {
                    continue;
                }

                var (x, z) = LivingWorld.PlaceOf(tree.Key);

                if ((x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) > Near * Near || !Forest.Find(tree.Key, true, out var stand))
                {
                    continue;
                }

                var made = new GameObject("Hurt tree");
                made.transform.SetParent(root, false);
                made.transform.SetPositionAndRotation(stand.At, stand.Turn);
                made.transform.localScale = Vector3.one * stand.Scale;
                made.AddComponent<MeshFilter>();
                dressed[tree.Key] = new Dressed { Stand = stand, Object = made, Renderer = made.AddComponent<MeshRenderer>() };
                Forest.Hidden.Add(tree.Key);
                Forest.Again();
            }

            foreach (var key in new List<long>(dressed.Keys))
            {
                var one = dressed[key];
                var away = (one.Stand.At - hero).magnitude;

                if (!field.Rules.Trees.TryGetValue(key, out var tree) || !Shows(tree) || away > Near + 40)
                {
                    Undress(key);

                    if (tree == null || !tree.Down)
                    {
                        Forest.Hidden.Remove(key);
                        Forest.Again();
                    }

                    continue;
                }

                var lod = away < (Quality.Level >= 1 ? 45 : 25) ? 0 : away < 110 ? 1 : 2;

                if (lod != one.Lod)
                {
                    one.Lod = lod;
                    one.Object.GetComponent<MeshFilter>().sharedMesh = one.Stand.Tree.Lods[lod];
                    one.Renderer.sharedMaterials = one.Stand.Tree.Materials[lod];
                    one.State = new Vector4(-1, 0, 0, 0);
                }

                Paint(one, tree);
            }
        }

        void Paint(Dressed one, TreeWounds tree)
        {
            var state = StateOf(tree);
            var fire = FireOf(tree, one.Stand);

            if ((state - one.State).sqrMagnitude < 1e-5f && (fire - one.Fire).sqrMagnitude < 1e-5f)
            {
                return;
            }

            one.State = state;
            one.Fire = fire;
            block.Clear();
            block.SetVector(StateId, state);
            block.SetVector(FireId, fire);
            one.Renderer.SetPropertyBlock(block);
        }

        void Undress(long key)
        {
            if (dressed.TryGetValue(key, out var one))
            {
                Object.Destroy(one.Object);
                dressed.Remove(key);
            }
        }

        // ------------------------------------------------------------------ Cuts that did not go through

        /// <summary>The wounds in the bark: for each cut a pale lens round the side it was hit from, dark along its middle, laid on the bark as it is there (the flare of the foot, the lean of the trunk).</summary>
        void Notched(long key)
        {
            Unnotch(key);

            if (!field.Rules.Trees.TryGetValue(key, out var tree) || tree.Notches.Count == 0 || !Forest.Find(key, true, out var stand))
            {
                return;
            }

            var mesh = stand.Tree.Lods[0];
            var materials = stand.Tree.Materials[0];

            if (tree.Down)
            {
                // Only the stump is left to bear them.
                if (!felled.TryGetValue(key, out var one) || one.Stump == null)
                {
                    return;
                }

                mesh = one.Stump.GetComponent<MeshFilter>().sharedMesh;
                materials = one.Stump.GetComponent<MeshRenderer>().sharedMaterials;
            }

            var made = new GameObject("Wounds");
            made.transform.SetParent(root, false);
            made.transform.SetPositionAndRotation(stand.At, stand.Turn);
            made.transform.localScale = Vector3.one * stand.Scale;

            foreach (var notch in tree.Notches)
            {
                if (tree.Down && notch.Height > tree.Stump)
                {
                    continue;
                }

                var shape = Wound(mesh, materials, stand, notch);

                if (shape != null)
                {
                    var mark = new GameObject("Wound");
                    mark.transform.SetParent(made.transform, false);
                    mark.AddComponent<MeshFilter>().sharedMesh = shape;
                    mark.AddComponent<MeshRenderer>().sharedMaterial = Models.VertexLit(Color.white, 0);
                }
            }

            notches[key] = made;
        }

        void Unnotch(long key)
        {
            if (notches.TryGetValue(key, out var made))
            {
                Drop(made);
                notches.Remove(key);
            }
        }

        /// <summary>The trunk's middle at a height of the tree's own space.</summary>
        static Vector2 Middle(TreeModel model, float y)
        {
            if (model != null)
            {
                foreach (var limb in model.Climb)
                {
                    for (var i = 1; limb.Depth == 0 && i < limb.Points.Length; i++)
                    {
                        var (a, b) = (limb.Points[i - 1], limb.Points[i]);

                        if (y <= b.Y && b.Y > a.Y)
                        {
                            var t = Mathf.Clamp01((y - a.Y) / (b.Y - a.Y));

                            return new Vector2(Mathf.Lerp(a.X, b.X, t), Mathf.Lerp(a.Z, b.Z, t));
                        }
                    }
                }
            }

            return Vector2.zero;
        }

        /// <summary>The bark's triangles (three points each) between two heights, not farther than this from the trunk's middle.</summary>
        static List<Vector3> Band(Mesh mesh, Material[] materials, Vector2 middle, float reach, float low, float high)
        {
            var band = new List<Vector3>();
            var at = mesh.vertices;

            for (var part = 0; part < mesh.subMeshCount; part++)
            {
                var material = part < materials.Length ? materials[part] : null;

                if (Leaves(material) || material != null && material.name.StartsWith("Cut "))
                {
                    continue;
                }

                var corners = mesh.GetTriangles(part);

                for (var i = 0; i < corners.Length; i += 3)
                {
                    var (a, b, c) = (at[corners[i]], at[corners[i + 1]], at[corners[i + 2]]);

                    if (a.y < low && b.y < low && c.y < low || a.y > high && b.y > high && c.y > high)
                    {
                        continue;
                    }

                    if (Mathf.Abs(a.x - middle.x) < reach && Mathf.Abs(a.z - middle.y) < reach)
                    {
                        band.Add(a);
                        band.Add(b);
                        band.Add(c);
                    }
                }
            }

            return band;
        }

        /// <summary>How far the bark is from the trunk's middle, that way, at that height (0: there is none).</summary>
        static float Skin(List<Vector3> band, Vector2 middle, Vector2 way, float y)
        {
            float near = float.MaxValue, far = 0;

            for (var pass = 0; pass < 2; pass++)
            {
                for (var i = 0; i < band.Count; i += 3)
                {
                    var (a, b, c) = (band[i], band[i + 1], band[i + 2]);
                    bool ua = a.y > y, ub = b.y > y, uc = c.y > y;

                    if (ua == ub && ub == uc)
                    {
                        continue;
                    }

                    // The corner that is alone on its side of the level comes first.
                    if (ua == ub)
                    {
                        (a, c) = (c, a);
                    }
                    else if (ua == uc)
                    {
                        (a, b) = (b, a);
                    }

                    var p = Vector3.Lerp(a, b, (y - a.y) / (b.y - a.y));
                    var d = Vector3.Lerp(a, c, (y - a.y) / (c.y - a.y)) - p;
                    var cross = way.x * d.z - way.y * d.x;

                    if (Mathf.Abs(cross) < 1e-9f)
                    {
                        continue;
                    }

                    var ex = p.x - middle.x;
                    var ez = p.z - middle.y;
                    var along = (ex * d.z - ez * d.x) / cross;
                    var over = (ex * way.y - ez * way.x) / cross;

                    if (along <= 0 || over < -0.001f || over > 1.001f)
                    {
                        continue;
                    }

                    if (pass == 0)
                    {
                        near = Mathf.Min(near, along);
                    }
                    else if (along < near * 1.4f)
                    {
                        // Over the furrows, not in them.
                        far = Mathf.Max(far, along);
                    }
                }

                if (near == float.MaxValue)
                {
                    return 0;
                }
            }

            return far;
        }

        /// <summary>One wound, in the tree's own space: fresh wood above and below, the cut's shadow between.</summary>
        static Mesh Wound(Mesh tree, Material[] materials, Forest.Stand stand, Notch notch)
        {
            const int steps = 16;
            var scale = Mathf.Max(0.01f, stand.Scale);
            var y = notch.Height / scale;
            var middle = Middle(stand.Tree.Model, y);
            var from = Quaternion.Inverse(stand.Turn) * -new Vector3(notch.Dir.X, 0, notch.Dir.Z);
            from.y = 0;
            from = from.sqrMagnitude > 0.01f ? from.normalized : Vector3.forward;
            var beside = new Vector3(from.z, 0, -from.x);
            var plane = Quaternion.Inverse(stand.Turn) * LivingField.From(notch.Plane);
            plane = Mathf.Abs(plane.y) > 0.35f ? plane / plane.y : Vector3.up;
            var thick = stand.Radius / scale;
            // How far round it goes and how wide it gapes, by how much of the trunk is cut.
            var round = 0.5f + 0.85f * notch.Share;
            var gape = Mathf.Min(0.32f / scale, thick) * (0.28f + notch.Share * 0.8f);
            var tilt = Mathf.Sqrt(plane.x * plane.x + plane.z * plane.z) * thick * 1.6f;
            var band = Band(tree, materials, middle, thick * 3 + 0.5f / scale, y - gape - tilt - 0.05f, y + gape + tilt + 0.05f);

            if (band.Count == 0)
            {
                return null;
            }

            var at = new List<Vector3>();
            var normals = new List<Vector3>();
            var colours = new List<Color>();
            var triangles = new List<int>();
            var pale = Models.Rgb(0xD2AC74);
            var dark = Models.Rgb(0x2A1A10);
            var last = thick;

            for (var i = 0; i <= steps; i++)
            {
                var t = i / (float)steps * 2 - 1;
                var open = Mathf.Sqrt(Mathf.Max(0, 1 - t * t));
                var out_ = from * Mathf.Cos(t * round) + beside * Mathf.Sin(t * round);
                var way = new Vector2(out_.x, out_.z);

                for (var k = 0; k < 5; k++)
                {
                    // Edge, wood, the dark of the cut, wood, edge.
                    var up = (k == 0 ? 1 : k == 1 ? 0.24f : k == 2 ? 0 : k == 3 ? -0.24f : -1) * open * gape;
                    var here = y + up - (plane.x * out_.x + plane.z * out_.z) * last;
                    var r = Skin(band, middle, way, here);
                    last = r > 0 ? r : last;
                    at.Add(new Vector3(middle.x, here, middle.y) + out_ * (last + (k == 0 || k == 4 ? 0.008f : 0.022f) / scale));
                    normals.Add((out_ + Vector3.up * (k < 2 ? -0.5f : k > 2 ? 0.6f : 0)).normalized);
                    colours.Add(k == 2 ? dark : k == 1 || k == 3 ? Color.Lerp(pale, dark, 0.4f) : pale);
                }

                if (i == 0)
                {
                    continue;
                }

                for (var k = 0; k < 4; k++)
                {
                    var a = (i - 1) * 5 + k;
                    triangles.AddRange(new[] { a, a + 1, a + 5, a + 1, a + 6, a + 5 });
                }
            }

            var shape = new Mesh { name = "Wound" };
            shape.SetVertices(at);
            shape.SetNormals(normals);
            shape.SetColors(colours);
            shape.SetTriangles(triangles, 0);
            shape.RecalculateBounds();

            return shape;
        }
    }
}
