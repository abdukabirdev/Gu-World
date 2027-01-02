using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// Stones that were struck. A small one flies and a middling one rolls (a real body, asleep again when it
    /// lies still); one that is cracked shows its cracks (it is already in pieces, drawn a hair apart); one that is
    /// split falls into those pieces along the blow. The pieces are cut from the stone's own mesh
    /// (Core/Living/MeshCut.Break, on a worker thread) and may be struck, moved and split again. Small crumbs sink
    /// away after half a minute, big pieces stay while the hero is about; the save remembers only which stones
    /// are cracked and split, and lays the same pieces down again.
    /// </summary>
    public sealed class Splitting
    {
        const float Around = 140;
        /// <summary>Pieces smaller than this are crumbs: gone after a while, never struck on their own.</summary>
        const float Crumb = 0.34f;
        const float CrumbLives = 26;
        const int MostBodies = 60;

        /// <summary>A stone or a piece that is no longer the forest's own.</summary>
        sealed class Loose
        {
            public long Key;
            public GameObject Object;
            public Rigidbody Body;
            public MeshCollider Solid;
            public Mesh Mesh, Hull;
            public CutMesh Source;
            public float Size, Scale, Quiet, Lives;
            /// <summary>The stone it came from; its own key for a whole one.</summary>
            public long From;
            public bool Whole, Cracked;
        }

        sealed class Work
        {
            public long Key;
            public Task<List<CutMesh>> Task;
            public List<V3> Centres;
            public Vector3 At, Dir;
            public Quaternion Turn;
            public Vector3 Place;
            public float Scale, Speed;
            public Mode Then;
            public Loose Of;
        }

        enum Mode { Crack, Split, Lie }

        readonly LivingField field;
        readonly Transform root;
        readonly Dictionary<long, Loose> loose = new Dictionary<long, Loose>();
        readonly List<Work> works = new List<Work>();
        readonly HashSet<long> laid = new HashSet<long>();
        Material outside, inside;
        long next = long.MinValue / 2;
        float look;

        public Splitting(LivingField field, Transform parent)
        {
            this.field = field;
            root = new GameObject("Struck stones").transform;
            root.SetParent(parent, false);
        }

        /// <summary>Whether a stone is somewhere else now, or in pieces: its place in the woods stays empty.</summary>
        public bool Holds(long key) => loose.ContainsKey(key) || laid.Contains(key);

        /// <summary>The loose stones and big pieces round a point, for the rules.</summary>
        public void Near(Vector3 at, float radius, List<StoneNear> into)
        {
            foreach (var one in loose.Values)
            {
                if (one.Object != null && one.Size >= Crumb && (Middle(one) - at).sqrMagnitude < (radius + one.Size) * (radius + one.Size))
                {
                    into.Add(new StoneNear { Key = one.Key, At = LivingField.To(Middle(one)), Size = one.Size, Low = one.Object.GetComponent<MeshRenderer>().bounds.min.y });
                }
            }
        }

        static Vector3 Middle(Loose one) => one.Object.transform.TransformPoint(one.Mesh.bounds.center);

        // ------------------------------------------------------------------ What happened

        public void Show(in Happening h)
        {
            var at = LivingField.From(h.At);
            var dir = LivingField.From(h.Dir);

            switch (h.Kind)
            {
                case Happening.What.StoneMoved:
                    // One that only settles in its pit is heard once.
                    if (h.By.Kind != ImpactKind.Weight || !loose.ContainsKey(h.Key))
                    {
                        Sound.AudioDirector.Play("hit_stone", at, Mathf.Clamp01(0.3f + h.Amount * 0.1f), 0.15f);
                    }

                    var moved = Freed(h.Key);

                    if (moved != null)
                    {
                        Throw(moved, dir, 1);
                    }

                    break;

                case Happening.What.StoneCracked:
                    Sound.AudioDirector.Play("hit_stone", at, 1, 0.1f);
                    field.Fx.Shards(at, dir, 10, 0.05f);
                    Begin(h.Key, at, dir, Mode.Crack, 0, 0);
                    break;

                case Happening.What.StoneSplit:
                    Sound.AudioDirector.Play("hit_stone", at, 1, 0.1f);
                    Sound.AudioDirector.Play("slam", at, Mathf.Clamp01(h.Radius * 0.25f), 0.1f);
                    field.Fx.Shards(at, dir, 14 + (int)(h.Radius * 8), 0.05f + 0.02f * h.Radius);
                    field.Fx.Dust(at, 0.6f + h.Radius * 0.7f);
                    Begin(h.Key, at, dir.normalized, Mode.Split, Mathf.Clamp(dir.magnitude, 1.5f, 11), h.Count);
                    break;
            }
        }

        // ------------------------------------------------------------------ Whole stones that move

        Material Outside => outside != null ? outside : outside = Forest.StoneMaterial(false) ?? Models.VertexLit(Color.white, 0);

        /// <summary>A break: paler than the weathered face, a little rough.</summary>
        Material Inside => inside != null ? inside : inside = Forest.StoneMaterial(true) ?? Models.VertexLit(Models.Rgb(0x8A8780), 0);

        /// <summary>Takes a stone out of the woods as a thing of its own.</summary>
        Loose Freed(long key)
        {
            if (loose.TryGetValue(key, out var one))
            {
                return one;
            }

            if (Forest.Gone.Contains(key) || !Forest.Find(key, false, out var stand))
            {
                return null;
            }

            one = new Loose { Key = key, From = key, Whole = true, Mesh = stand.Stone, Hull = stand.Stone, Size = stand.Radius, Scale = stand.Scale };
            one.Object = new GameObject("Loose stone");
            one.Object.transform.SetParent(root, false);
            one.Object.transform.SetPositionAndRotation(stand.At, stand.Turn);
            one.Object.transform.localScale = Vector3.one * stand.Scale;
            one.Object.AddComponent<MeshFilter>().sharedMesh = stand.Stone;
            one.Object.AddComponent<MeshRenderer>().sharedMaterials = Many(stand.Stone.subMeshCount);
            loose[key] = one;
            Forest.Hidden.Add(key);
            Forest.Gone.Add(key);
            Forest.Again();

            return one;
        }

        Material[] Many(int parts)
        {
            var all = new Material[parts];

            for (var i = 0; i < parts; i++)
            {
                all[i] = i == 0 ? Outside : Inside;
            }

            return all;
        }

        void Throw(Loose one, Vector3 speed, float spin)
        {
            if (one.Solid == null)
            {
                one.Solid = one.Object.AddComponent<MeshCollider>();
                one.Solid.convex = true;
                one.Solid.sharedMesh = one.Hull;
            }

            if (one.Body == null)
            {
                if (Bodies() >= MostBodies)
                {
                    return;
                }

                one.Body = one.Object.AddComponent<Rigidbody>();
                one.Body.mass = Mathf.Max(0.5f, Stones.Weight(one.Size));
                one.Body.angularDamping = 0.6f;
                // It was sunk in the ground a little: out of it softly, not with a leap.
                one.Body.maxDepenetrationVelocity = 1.2f;
                one.Body.maxAngularVelocity = 14;
                one.Body.collisionDetectionMode = one.Size < 0.5f ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete;
                var falls = one.Object.GetComponent<LooseStone>();
                falls = falls != null ? falls : one.Object.AddComponent<LooseStone>();
                falls.Weight = one.Body.mass;
                falls.Size = one.Size;
                falls.Key = one.Key;
            }

            one.Quiet = 0;
            one.Body.linearVelocity += speed;
            // It turns the way it goes.
            one.Body.angularVelocity += Vector3.Cross(Vector3.up, speed) / Mathf.Max(0.25f, one.Size * 0.5f) * 0.7f * spin + Random.insideUnitSphere * Mathf.Min(6, speed.magnitude) * 0.4f;
        }

        int Bodies()
        {
            var n = 0;

            foreach (var one in loose.Values)
            {
                n += one.Body != null ? 1 : 0;
            }

            return n;
        }

        readonly List<Loose> dust = new List<Loose>();

        /// <summary>A force on the crumbs that the rules do not know of: it throws them about, and what strikes one hard leaves only grit and dust of it.</summary>
        public void Push(in Impact force)
        {
            if (loose.Count == 0 || force.Kind == ImpactKind.Weight || force.Kind == ImpactKind.Cold || force.Kind == ImpactKind.Lightning || force.Kind == ImpactKind.Fire)
            {
                return;
            }

            var hard = force.Kind == ImpactKind.Cut || force.Kind == ImpactKind.Blow || force.Kind == ImpactKind.Blast;
            dust.Clear();

            foreach (var one in loose.Values)
            {
                if (one.Size >= Crumb || one.Object == null)
                {
                    continue;
                }

                var middle = LivingField.To(Middle(one));

                if (!force.Passes(middle))
                {
                    continue;
                }

                var to = Middle(one) - LivingField.From(force.Edged(middle));
                var share = force.Flies > 0 ? (to.magnitude < one.Size * 0.6f ? 1 : 0) : force.Fades(Mathf.Max(0, to.magnitude - one.Size * 0.5f));

                if (share <= 0.05f)
                {
                    continue;
                }

                if (hard && force.Power * share * Matters.Works(Matter.Stone, force.Kind, default) > Stones.Holds(one.Size) * 1.4f && (force.Kind != ImpactKind.Blast || share > 0.45f))
                {
                    dust.Add(one);
                    continue;
                }

                var way = force.Kind == ImpactKind.Blast ? to.normalized : LivingField.From(force.Dir);
                Throw(one, (way + Vector3.up * 0.35f).normalized * Mathf.Min(13, force.Power * share * 2.2f), 1);
            }

            for (var i = 0; i < dust.Count; i++)
            {
                var one = dust[i];
                var at = Middle(one);

                if (i < 12)
                {
                    field.Fx.Shards(at, LivingField.From(force.Dir), 6 + (int)(one.Size * 30), 0.03f + one.Size * 0.06f);
                    field.Fx.Dust(at, 0.25f + one.Size);
                }

                Remove(one);
            }

            if (dust.Count > 0)
            {
                Sound.AudioDirector.Play("hit_stone", LivingField.From(force.At), 0.7f, 0.25f);
            }
        }

        /// <summary>A stone that was not there before is thrown; from then on it is like any other: it rolls, splits, is struck.</summary>
        public void Hurl(Vector3 at, Vector3 speed, float size)
        {
            var shape = Forest.AnyStone(at);

            if (shape == null)
            {
                return;
            }

            var box = shape.bounds.size;
            var one = new Loose { Key = next++, Mesh = Object.Instantiate(shape), Size = size, Scale = size / Mathf.Max(0.05f, (box.x + box.y + box.z) / 3) };
            one.From = one.Key;
            one.Hull = one.Mesh;
            one.Object = new GameObject("Stone that was thrown");
            one.Object.transform.SetParent(root, false);
            one.Object.transform.SetPositionAndRotation(at, Random.rotationUniform);
            one.Object.transform.localScale = Vector3.one * one.Scale;
            one.Object.AddComponent<MeshFilter>().sharedMesh = one.Mesh;
            one.Object.AddComponent<MeshRenderer>().sharedMaterials = Many(one.Mesh.subMeshCount);
            loose[one.Key] = one;
            Throw(one, speed, 0.4f);
        }

        // ------------------------------------------------------------------ Breaking

        void Begin(long key, Vector3 at, Vector3 dir, Mode then, float speed, int count)
        {
            foreach (var other in works)
            {
                if (other.Key == key)
                {
                    // It was only cracking when the next blow came.
                    if (other.Then == Mode.Crack && then == Mode.Split)
                    {
                        other.Then = then;
                        other.Speed = speed;
                        other.Dir = dir;
                    }

                    return;
                }
            }

            var work = new Work { Key = key, At = at, Dir = dir, Then = then, Speed = speed };
            CutMesh source;
            float size;

            if (loose.TryGetValue(key, out var one))
            {
                if (one.Cracked && then == Mode.Crack)
                {
                    return;
                }

                source = one.Source ?? Felling.Read(one.Mesh);
                work.Of = one;
                work.Place = one.Object.transform.position;
                work.Turn = one.Object.transform.rotation;
                work.Scale = one.Scale;
                size = one.Size;
            }
            else if (Forest.Find(key, false, out var stand) && (then != Mode.Lie || !laid.Contains(key)))
            {
                source = Felling.Read(stand.Stone);
                work.Place = stand.At;
                work.Turn = stand.Turn;
                work.Scale = stand.Scale;
                size = stand.Radius;
            }
            else
            {
                return;
            }

            var pieces = count > 0 ? count : Stones.Pieces(size, 1);

            // The same stone always falls into the same pieces when it is laid down from a save.
            var seed = (int)(key ^ (key >> 32));
            var local = LivingField.To(Quaternion.Inverse(work.Turn) * (at - work.Place) / Mathf.Max(0.01f, work.Scale));
            var way = LivingField.To(Quaternion.Inverse(work.Turn) * dir);
            work.Centres = new List<V3>();
            var gap = then == Mode.Crack;
            work.Task = Task.Run(() =>
            {
                var made = MeshCut.Break(source, local, way, pieces, seed);

                foreach (var piece in made)
                {
                    var (low, high) = MeshCut.Box(piece);
                    var centre = (low + high) * 0.5f;
                    work.Centres.Add(centre);

                    for (var i = 0; i < piece.At.Count; i++)
                    {
                        // A cracked stone keeps its place, its pieces a hair smaller; a split one's stand on their own middles.
                        piece.At[i] = gap ? centre + (piece.At[i] - centre) * 0.975f : piece.At[i] - centre;
                    }
                }

                return made;
            });
            works.Add(work);
        }

        void Built(Work work)
        {
            List<CutMesh> pieces;

            try
            {
                pieces = work.Task.Result;
            }
            catch (System.Exception error)
            {
                Debug.LogError("GU World: breaking a stone failed: " + error);

                return;
            }

            if (work.Then == Mode.Crack)
            {
                Cracked(work, pieces);

                return;
            }

            // A crack that became a split while it was made: its pieces stand where they were, each on its own middle now.
            var centred = pieces.Count > 0 && Centred(pieces[0]);

            for (var i = 0; i < pieces.Count; i++)
            {
                if (!centred)
                {
                    for (var v = 0; v < pieces[i].At.Count; v++)
                    {
                        pieces[i].At[v] -= work.Centres[i];
                    }
                }
            }

            if (work.Of != null)
            {
                Remove(work.Of);
            }

            Forest.Hidden.Add(work.Key);
            Forest.Gone.Add(work.Key);
            Forest.Again();
            laid.Add(work.Key);

            for (var i = 0; i < pieces.Count; i++)
            {
                Piece(work, pieces[i], work.Centres[i]);
            }
        }

        static bool Centred(CutMesh piece)
        {
            var (low, high) = MeshCut.Box(piece);

            return ((low + high) * 0.5f).Length < 0.02f * (high - low).Length + 1e-4f;
        }

        void Cracked(Work work, List<CutMesh> pieces)
        {
            var all = new CutMesh(2);

            foreach (var piece in pieces)
            {
                var first = all.At.Count;

                for (var v = 0; v < piece.At.Count; v++)
                {
                    all.Copy(piece, v);
                }

                for (var p = 0; p < piece.Parts.Length; p++)
                {
                    foreach (var index in piece.Parts[p])
                    {
                        all.Parts[Mathf.Min(1, p)].Add(first + index);
                    }
                }
            }

            var one = work.Of ?? Freed(work.Key);

            if (one == null || one.Object == null)
            {
                return;
            }

            one.Cracked = true;
            one.Source = one.Source ?? Felling.Read(one.Mesh);
            one.Mesh = Felling.Make(all, "Cracked stone");
            one.Object.GetComponent<MeshFilter>().sharedMesh = one.Mesh;
            one.Object.GetComponent<MeshRenderer>().sharedMaterials = Many(2);
            Stands(one);
        }

        /// <summary>A stone that does not move is solid all the same.</summary>
        static void Stands(Loose one)
        {
            if (one.Solid == null)
            {
                one.Solid = one.Object.AddComponent<MeshCollider>();
                one.Solid.sharedMesh = one.Hull;
            }
        }

        void Piece(Work work, CutMesh cut, V3 centre)
        {
            var (low, high) = MeshCut.Box(cut);
            var extent = high - low;
            var size = (extent.X + extent.Y + extent.Z) / 3 * work.Scale;
            var one = new Loose { Key = next++, From = work.Key, Source = cut, Size = size, Scale = work.Scale, Mesh = Felling.Make(cut, "Stone piece") };
            one.Hull = one.Mesh;
            one.Object = new GameObject("Stone piece");
            one.Object.transform.SetParent(root, false);
            var offset = work.Turn * LivingField.From(centre) * work.Scale;
            one.Object.transform.SetPositionAndRotation(work.Place + offset, work.Turn);
            one.Object.transform.localScale = Vector3.one * work.Scale;
            one.Object.AddComponent<MeshFilter>().sharedMesh = one.Mesh;
            one.Object.AddComponent<MeshRenderer>().sharedMaterials = Many(one.Mesh.subMeshCount);
            one.Lives = size < Crumb && work.Then != Mode.Lie ? CrumbLives * Random.Range(0.7f, 1.2f) : 0;
            loose[one.Key] = one;

            if (work.Then == Mode.Lie)
            {
                if (size < Crumb * 0.7f)
                {
                    Remove(one);

                    return;
                }

                // Laid round the place it stood in, each on the ground.
                var away = new Vector3(offset.x, 0, offset.z);
                var at = work.Place + away * 1.35f;
                one.Object.transform.rotation = Quaternion.AngleAxis((one.Key & 63) * 6 - 180, (away + Vector3.up).normalized) * work.Turn;
                at.y = field.Rules.Ground(at.x, at.z);
                one.Object.transform.position = at;
                var lowest = float.MaxValue;

                foreach (var p in cut.At)
                {
                    lowest = Mathf.Min(lowest, one.Object.transform.TransformPoint(LivingField.From(p)).y);
                }

                one.Object.transform.position += Vector3.up * (at.y - lowest - size * 0.08f);
                Stands(one);

                return;
            }

            // Away from the blow, and apart from one another.
            var apart = (work.Place + offset - work.At).normalized;
            var speed = (work.Dir * 0.75f + apart * 0.8f + Vector3.up * 0.25f).normalized * work.Speed * Mathf.Clamp(0.55f / Mathf.Max(0.2f, size), 0.35f, 1.5f);
            Throw(one, speed, 0.6f);
        }

        void Remove(Loose one)
        {
            loose.Remove(one.Key);

            if (one.Object != null)
            {
                Object.Destroy(one.Object);
            }

            // The forest's own meshes are not ours to throw away.
            if (one.Mesh != null && (!one.Whole || one.Cracked))
            {
                Object.Destroy(one.Mesh);
            }
        }

        // ------------------------------------------------------------------ Every frame

        readonly List<Loose> done = new List<Loose>();

        public void Update(Vector3 hero, float dt)
        {
            for (var i = 0; i < works.Count; i++)
            {
                if (works[i].Task.IsCompleted)
                {
                    var work = works[i];
                    works.RemoveAt(i);
                    Built(work);
                    break;
                }
            }

            done.Clear();

            foreach (var one in loose.Values)
            {
                if (one.Body != null)
                {
                    one.Quiet = one.Body.IsSleeping() || one.Body.linearVelocity.sqrMagnitude < 0.02f ? one.Quiet + dt : 0;

                    if (one.Quiet > 1.6f || one.Object.transform.position.y < field.Rules.Ground(one.Object.transform.position.x, one.Object.transform.position.z) - 30)
                    {
                        // It lies: a plain solid again.
                        Object.Destroy(one.Body);
                        one.Body = null;
                    }
                }

                if (one.Lives > 0)
                {
                    one.Lives -= dt;

                    if (one.Lives < 2)
                    {
                        one.Object.transform.localScale = Vector3.one * one.Scale * Mathf.Clamp01(one.Lives / 2);
                    }

                    if (one.Lives <= 0)
                    {
                        done.Add(one);
                    }
                }
            }

            foreach (var one in done)
            {
                Remove(one);
            }

            look -= Time.unscaledDeltaTime;

            if (look > 0)
            {
                return;
            }

            look = 1.1f;
            Remains(hero);
        }

        void Remains(Vector3 hero)
        {
            // Far ones are put away: a moved stone goes back to its place, the pieces are laid again when the hero returns.
            done.Clear();

            foreach (var one in loose.Values)
            {
                if (one.Object != null && (one.Object.transform.position - hero).sqrMagnitude > (Around + 50) * (Around + 50))
                {
                    done.Add(one);
                }
            }

            foreach (var one in done)
            {
                var own = one.Whole && !(field.Rules.Stones.TryGetValue(one.Key, out var stone) && stone.Broken);
                Remove(one);

                if (own)
                {
                    Forest.Whole(one.Key);
                }
                else
                {
                    laid.Remove(one.From);
                }
            }

            foreach (var stone in field.Rules.Stones.Values)
            {
                var (x, z) = LivingWorld.PlaceOf(stone.Key);

                if ((x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) > Around * Around)
                {
                    continue;
                }

                if (stone.Broken && !laid.Contains(stone.Key))
                {
                    Begin(stone.Key, new Vector3(x, field.Rules.Ground(x, z) + stone.Size * 0.4f, z), Vector3.forward, Mode.Lie, 0, 0);
                }
                else if (!stone.Broken && stone.Cracked >= 0.3f && !loose.ContainsKey(stone.Key))
                {
                    Begin(stone.Key, new Vector3(x, field.Rules.Ground(x, z) + stone.Size * 0.4f, z), Vector3.forward, Mode.Crack, 0, 0);
                }

                if (works.Count > 3)
                {
                    break;
                }
            }
        }
    }

    /// <summary>A stone in the air or rolling: it dents the ground it falls on and strikes whoever is in its way.</summary>
    public sealed class LooseStone : MonoBehaviour
    {
        public float Weight, Size;
        public long Key;
        float wait;
        Vector3 before;
        Rigidbody body;

        void FixedUpdate()
        {
            body = body != null ? body : GetComponent<Rigidbody>();

            if (body == null)
            {
                return;
            }

            before = body.linearVelocity;
            Swims();
        }

        /// <summary>In water it sinks, slower than it fell; where it goes in it throws the water up.</summary>
        void Swims()
        {
            var at = transform.position;
            var rules = LivingField.Instance != null ? LivingField.Instance.Rules : null;

            if (rules == null || before.sqrMagnitude < 0.05f || !(rules.Water(at.x, at.z) is float face) || face - rules.Ground(at.x, at.z) < 0.15f)
            {
                wet = false;

                return;
            }

            var deep = face - at.y;

            if (!wet && deep > -Size * 0.3f && deep < Size * 2 && before.y < -1.5f)
            {
                wet = true;
                rules.Spared = Key;
                LivingField.Strike(new Impact(ImpactKind.Blow, Mathf.Clamp(Weight * before.magnitude / 260, 4, 46), new V3(at.x, face, at.z), new V3(0, -1, 0), Mathf.Clamp(Size * 0.9f, 0.5f, 2)));
                rules.Spared = 0;
            }

            if (deep > 0)
            {
                body.AddForce(-before * (2.2f * Mathf.Clamp01(deep / Size)) + Vector3.up * 3.8f * Mathf.Clamp01(deep / Size), ForceMode.Acceleration);
            }
        }

        bool wet;

        void OnCollisionEnter(Collision hit)
        {
            var speed = hit.relativeVelocity.magnitude;

            if (speed < 2.2f || Time.time < wait)
            {
                return;
            }

            wait = Time.time + 0.35f;
            var at = hit.contactCount > 0 ? hit.GetContact(0).point : transform.position;
            var actor = hit.collider.GetComponentInParent<Actor>();

            if (actor != null && actor.Alive)
            {
                // By its momentum (decided for the game: a head-sized stone at full flight is worth a palm's blow).
                var harm = Mathf.Clamp(Weight * speed * 0.03f, 1, 60);

                if (actor is Hero hero)
                {
                    hero.TakeHit(Mathf.Min(harm, Game.Session.Stats.MaxHealth * 0.3f), at);
                }
                else if (actor is Enemy enemy)
                {
                    enemy.TakeHit(harm, false, at, 0.4f);
                }

                return;
            }

            Sound.AudioDirector.Play("hit_stone", at, Mathf.Clamp01(Size * 0.5f + speed * 0.04f), 0.2f);

            if (speed > 4 && Weight > 40 && (hit.collider.GetComponent<TreeSolid>() != null || hit.collider.GetComponentInParent<LogBody>() != null) && LivingField.Instance != null)
            {
                // What it runs into feels all of its weight; if that gives way, the stone goes on.
                var way = before.sqrMagnitude > 1 ? before.normalized : -hit.relativeVelocity.normalized;
                LivingField.Instance.Rules.Spared = Key;
                LivingField.Strike(new Impact(ImpactKind.Blow, Mathf.Min(140, Weight * speed / 90), LivingField.To(at + way * 0.1f), LivingField.To(way), 0.3f), false);
                LivingField.Instance.Rules.Spared = 0;

                if (body != null)
                {
                    body.linearVelocity = Vector3.Lerp(body.linearVelocity, before, 0.55f);
                }

                return;
            }

            if (Weight * speed > 700)
            {
                LivingField.Strike(new Impact(ImpactKind.Weight, Weight * speed / 1100, LivingField.To(at), new V3(0, -1, 0), Size * 0.45f));
                LivingField.Instance?.Fx.Dust(at, Size * 0.6f);
            }
        }
    }
}
