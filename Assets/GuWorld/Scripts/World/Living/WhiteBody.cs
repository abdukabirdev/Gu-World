using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Core.Gen;
using GuWorld.Core.Mannequin;
using UnityEngine;
using UnityEngine.Rendering;
using Frame = GuWorld.Core.Mannequin.Frame;

namespace GuWorld.World
{
    /// <summary>
    /// The white man's body as the engine has it: one skin over its bones, and thirteen solids that stand where his limbs are. They bear what
    /// strikes him; when he falls they fall, each by the other, and the skin goes with them.
    /// </summary>
    public sealed class WhiteBody
    {
        // ------------------------------------------------------------------ The skin

        sealed class Cut
        {
            public Vector3[] At, Out;
            public Vector4[] Seams;
            public int[] Faces;
            public BoneWeight[] Weights;
        }

        static Task<Cut> cutting;
        static Mesh skin;

        /// <summary>The skin is cut out beside the game; it takes about a second.</summary>
        public static void Begin() => cutting ??= Task.Run(() =>
        {
            var flesh = Flesh.Make();
            var n = flesh.At.Count;
            var made = new Cut { At = new Vector3[n], Out = new Vector3[n], Seams = new Vector4[n], Faces = flesh.Faces.ToArray(), Weights = new BoneWeight[n] };

            for (var i = 0; i < n; i++)
            {
                made.At[i] = To(flesh.At[i]);
                made.Out[i] = To(flesh.Out[i]);
                var (mid, root, ring, open) = flesh.Seams[i];
                made.Seams[i] = new Vector4(mid, root, ring, open);
                made.Weights[i] = new BoneWeight
                {
                    boneIndex0 = flesh.Bones[i * 4], boneIndex1 = flesh.Bones[i * 4 + 1], boneIndex2 = flesh.Bones[i * 4 + 2], boneIndex3 = flesh.Bones[i * 4 + 3],
                    weight0 = flesh.Weights[i * 4], weight1 = flesh.Weights[i * 4 + 1], weight2 = flesh.Weights[i * 4 + 2], weight3 = flesh.Weights[i * 4 + 3],
                };
            }

            return made;
        });

        public static bool Ready
        {
            get
            {
                Begin();

                if (cutting.IsFaulted)
                {
                    Debug.LogError("GU World: the white man could not be made: " + cutting.Exception);
                    cutting = Task.FromResult<Cut>(null);
                }

                return cutting.IsCompleted && cutting.Result != null;
            }
        }

        static Mesh Skin()
        {
            if (skin != null)
            {
                return skin;
            }

            var cut = cutting.Result;
            skin = new Mesh { name = "White man" };
            skin.SetVertices(cut.At);
            skin.SetNormals(cut.Out);
            skin.SetUVs(0, cut.Seams);
            // As it stands at rest: what stains him goes with his skin.
            skin.SetUVs(1, cut.At);
            skin.SetTriangles(cut.Faces, 0);
            skin.boneWeights = cut.Weights;
            var back = new Matrix4x4[Frame.Count];

            for (var i = 0; i < back.Length; i++)
            {
                back[i] = Matrix4x4.Translate(-To(Frame.Rest[i]));
            }

            skin.bindposes = back;
            skin.RecalculateBounds();
            skin.UploadMeshData(true);

            return skin;
        }

        public static Vector3 To(V3 v) => new Vector3(v.X, v.Y, v.Z);
        public static V3 Of(Vector3 v) => new V3(v.x, v.y, v.z);
        public static Quaternion To(Turn t) => new Quaternion(t.X, t.Y, t.Z, t.W);
        public static Turn Of(Quaternion q) => new Turn(q.x, q.y, q.z, q.w);

        // ------------------------------------------------------------------ The solids

        sealed class Limb
        {
            public Bone Bone;
            public Rigidbody Body;
            public ConfigurableJoint Joint;
            /// <summary>The joint's own axes, as turned from the limb's.</summary>
            public Quaternion Axes;
            /// <summary>How strongly it holds itself while he falls; how it is bent then.</summary>
            public float Strength;
            public Quaternion Guards;
            public Collider Shape;
            public Vector3 Was, Goes;
            /// <summary>It lets everything through while he goes about by himself: what lies about is not kicked away by his shins.</summary>
            public bool Light;
        }

        public readonly Transform Root;
        public readonly SkinnedMeshRenderer Look;
        readonly Transform[] bones = new Transform[Frame.Count];
        readonly List<Limb> limbs = new List<Limb>();
        readonly Transform solids;
        readonly Material material;
        static readonly int SootId = Shader.PropertyToID("_Soot"), FrostId = Shader.PropertyToID("_Frost"), WetId = Shader.PropertyToID("_Wet"), IndoorsId = Shader.PropertyToID("_Indoors");

        /// <summary>The solids bear him, not he them.</summary>
        public bool Fallen { get; private set; }

        public WhiteBody(Transform root, Action<Collision, Rigidbody> struck)
        {
            Root = root;
            material = new Material(Resources.Load<Shader>("Shaders/Mannequin")) { name = "White man" };

            for (var i = 0; i < bones.Length; i++)
            {
                bones[i] = new GameObject(((Bone)i).ToString()).transform;
                bones[i].SetParent(root, false);
                bones[i].localPosition = To(Frame.Rest[i]);
            }

            var drawn = new GameObject("Skin");
            drawn.transform.SetParent(root, false);
            Look = drawn.AddComponent<SkinnedMeshRenderer>();
            Look.sharedMesh = Skin();
            Look.sharedMaterial = material;
            Look.bones = bones;
            Look.rootBone = bones[0];
            Look.quality = SkinQuality.Bone4;
            Look.localBounds = new Bounds(Vector3.zero, Vector3.one * 2.6f);
            Look.lightProbeUsage = LightProbeUsage.Off;
            Look.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Look.skinnedMotionVectors = false;

            solids = new GameObject("White man's solids").transform;
            solids.SetParent(root.parent, false);
            var hide = new PhysicsMaterial("White man") { dynamicFriction = 0.55f, staticFriction = 0.6f, bounciness = 0.05f };

            Limb Add(Bone bone, Limb over, Bone hinge, float mass, Vector3 axis, float low, float high, float aside, float strength, Vector3 guards, Action<GameObject> shape, bool light = false)
            {
                var made = new GameObject("White " + bone) { layer = 2 };
                made.transform.SetParent(solids, false);
                made.transform.position = To(Frame.Rest[(int)bone]);
                shape(made);
                var limb = new Limb { Bone = bone, Body = made.AddComponent<Rigidbody>(), Strength = strength, Guards = Quaternion.Euler(guards), Shape = made.GetComponentInChildren<Collider>(), Light = light };
                limb.Shape.sharedMaterial = hide;
                limb.Shape.isTrigger = light;
                limb.Body.mass = mass;
                limb.Body.isKinematic = true;
                limb.Body.solverIterations = 14;
                limb.Body.solverVelocityIterations = 4;
                limb.Body.maxAngularVelocity = 18;
                limb.Body.maxDepenetrationVelocity = 4;
                limb.Body.angularDamping = 0.6f;
                limb.Body.linearDamping = 0.05f;
                made.AddComponent<WhiteSolid>().Struck = hit => struck(hit, limb.Body);
                limbs.Add(limb);

                if (over == null)
                {
                    return limb;
                }

                var joint = limb.Joint = made.AddComponent<ConfigurableJoint>();
                joint.connectedBody = over.Body;
                joint.autoConfigureConnectedAnchor = false;
                joint.anchor = To(Frame.Rest[(int)hinge] - Frame.Rest[(int)bone]);
                joint.connectedAnchor = To(Frame.Rest[(int)hinge] - Frame.Rest[(int)over.Bone]);
                joint.axis = axis;
                var second = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
                joint.secondaryAxis = second;
                limb.Axes = Quaternion.LookRotation(Vector3.Cross(axis, second), second);
                joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
                // The engine counts a turn about the axis the other way.
                joint.lowAngularXLimit = new SoftJointLimit { limit = -high };
                joint.highAngularXLimit = new SoftJointLimit { limit = -low };
                joint.angularYLimit = joint.angularZLimit = new SoftJointLimit { limit = aside };
                joint.rotationDriveMode = RotationDriveMode.Slerp;
                joint.enablePreprocessing = false;
                joint.projectionMode = JointProjectionMode.PositionAndRotation;
                joint.projectionDistance = 0.03f;
                joint.projectionAngle = 12;

                return limb;
            }

            void Rod(GameObject on, Vector3 from, Vector3 to, float thick)
            {
                var child = new GameObject(on.name) { layer = 2 };
                child.transform.SetParent(on.transform, false);
                child.transform.localPosition = (from + to) / 2;
                child.transform.localRotation = Quaternion.FromToRotation(Vector3.up, to - from);
                var rod = child.AddComponent<CapsuleCollider>();
                rod.radius = thick;
                rod.height = (to - from).magnitude + thick * 2;
            }

            var hips = Add(Bone.Hips, null, Bone.Hips, 12, Vector3.right, 0, 0, 0, 0, Vector3.zero, on => Rod(on, new Vector3(-0.06f, 0, 0), new Vector3(0.06f, 0, 0), 0.115f));
            var chest = Add(Bone.Chest, hips, Bone.Waist, 22, Vector3.right, -25, 50, 26, 170, new Vector3(16, 0, 0), on => Rod(on, new Vector3(0, -0.06f, 0), new Vector3(0, 0.12f, 0), 0.132f));
            Add(Bone.Head, chest, Bone.Neck, 5, Vector3.right, -45, 45, 42, 24, new Vector3(20, 0, 0), on => Rod(on, new Vector3(0, 0.06f, 0.005f), new Vector3(0, 0.11f, 0.015f), 0.092f));

            for (var side = -1; side <= 1; side += 2)
            {
                var along = To(Frame.Along(side));
                Bone arm = (Bone)Frame.Arm(Bone.ArmL, side), fore = (Bone)Frame.Arm(Bone.ForearmL, side), thigh = (Bone)Frame.Leg(Bone.ThighL, side), shin = (Bone)Frame.Leg(Bone.ShinL, side), foot = (Bone)Frame.Leg(Bone.FootL, side);
                var upper = Add(arm, chest, arm, 2.3f, along, -75, 75, 95, 26, new Vector3(-48, 18 * side, 0), on => Rod(on, along * 0.02f, along * (Frame.Upper - 0.02f), 0.046f));
                // The elbow's hinge: bending, the hand comes forward and up.
                Quaternion.FromToRotation(along, Vector3.forward).ToAngleAxis(out _, out var hinge);
                Add(fore, upper, fore, 1.8f, hinge, 0, 142, 8, 16, (Quaternion.AngleAxis(58, hinge)).eulerAngles, on => Rod(on, along * 0.02f, along * (Frame.Fore + 0.10f), 0.038f), true);
                var leg = Add(thigh, hips, thigh, 8, Vector3.right, -112, 24, 34, 90, new Vector3(-42, 0, 4 * side), on => Rod(on, To(Frame.Rest[(int)shin] - Frame.Rest[(int)thigh]) * 0.10f, To(Frame.Rest[(int)shin] - Frame.Rest[(int)thigh]) * 0.96f, 0.068f));
                var calf = Add(shin, leg, shin, 3.6f, Vector3.right, 0, 142, 5, 46, new Vector3(60, 0, 0), on => Rod(on, Vector3.zero, To(Frame.Rest[(int)foot] - Frame.Rest[(int)shin]) * 0.94f, 0.050f), true);
                Add(foot, calf, foot, 1.2f, Vector3.right, -24, 46, 14, 10, new Vector3(12, 0, 0), on =>
                {
                    var box = on.AddComponent<BoxCollider>();
                    box.center = new Vector3(0, -0.046f, 0.052f);
                    box.size = new Vector3(0.086f, 0.076f, 0.245f);
                }, true);
            }

            // His limbs go through each other, but for the arms before the breast and one shin over the other.
            for (var i = 0; i < limbs.Count; i++)
            {
                for (var k = i + 1; k < limbs.Count; k++)
                {
                    string a = limbs[i].Bone.ToString(), b = limbs[k].Bone.ToString();
                    var meet = b.StartsWith("Forearm") && (a == "Chest" || a == "Head") || a.StartsWith("Shin") && b.StartsWith("Shin");

                    if (!meet)
                    {
                        Physics.IgnoreCollision(limbs[i].Shape, limbs[k].Shape);
                    }
                }
            }
        }

        public void Ignore(Collider other)
        {
            foreach (var limb in limbs)
            {
                Physics.IgnoreCollision(limb.Shape, other);
            }
        }

        public void Close()
        {
            UnityEngine.Object.Destroy(solids.gameObject);
            UnityEngine.Object.Destroy(material);
        }

        public void Shown(bool on)
        {
            Look.enabled = on;
            solids.gameObject.SetActive(true);

            foreach (var limb in limbs)
            {
                limb.Body.detectCollisions = on;
            }
        }

        /// <summary>Whether what flies about strikes him: not while he is oneself and one throws from within him.</summary>
        public void Solid(bool on)
        {
            foreach (var limb in limbs)
            {
                limb.Body.detectCollisions = on;
            }
        }

        public void Stained(float soot, float frost, float wet, float indoors)
        {
            material.SetFloat(SootId, soot);
            material.SetFloat(FrostId, frost);
            material.SetFloat(WetId, wet);
            material.SetFloat(IndoorsId, indoors);
        }

        // ------------------------------------------------------------------ Drawn

        /// <summary>The skin and, while he stands by himself, the solids go where the figure is.</summary>
        public void Show(Figure figure, Vector3 at, float yaw, float dt)
        {
            var turn = Quaternion.Euler(0, yaw, 0);
            Root.SetPositionAndRotation(at, turn);

            for (var i = 0; i < bones.Length; i++)
            {
                bones[i].SetLocalPositionAndRotation(To(figure.At[i]), To(figure.All[i]));
            }

            if (Fallen)
            {
                return;
            }

            foreach (var limb in limbs)
            {
                var to = at + turn * To(figure.At[(int)limb.Bone]);
                limb.Goes = dt > 0 ? Vector3.Lerp(limb.Goes, Vector3.ClampMagnitude((to - limb.Was) / dt, 30), 0.5f) : limb.Goes;
                limb.Was = to;
                limb.Body.transform.SetPositionAndRotation(to, turn * To(figure.All[(int)limb.Bone]));
            }
        }

        public Vector3 Place(Bone bone) => bones[(int)bone].position;

        // ------------------------------------------------------------------ Falling

        /// <summary>He falls from where he is, going on as he went.</summary>
        public void Falls()
        {
            if (Fallen)
            {
                return;
            }

            Fallen = true;

            foreach (var limb in limbs)
            {
                limb.Body.position = limb.Body.transform.position;
                limb.Body.rotation = limb.Body.transform.rotation;
                limb.Shape.isTrigger = false;
                limb.Body.detectCollisions = true;
                limb.Body.isKinematic = false;
                limb.Body.interpolation = RigidbodyInterpolation.Interpolate;
                limb.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                limb.Body.linearVelocity = limb.Goes;
                limb.Body.angularVelocity = Vector3.zero;
            }

            Tense(1);
        }

        public void Stands()
        {
            Fallen = false;

            foreach (var limb in limbs)
            {
                limb.Body.interpolation = RigidbodyInterpolation.None;
                limb.Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                limb.Body.isKinematic = true;
                limb.Shape.isTrigger = limb.Light;
                limb.Goes = Vector3.zero;
                limb.Was = limb.Body.transform.position;
            }
        }

        /// <summary>How much he holds himself as he falls: 1 curled up, arms before him; 0 he lies as he came down.</summary>
        public void Tense(float much)
        {
            foreach (var limb in limbs)
            {
                if (limb.Joint == null)
                {
                    continue;
                }

                var hold = limb.Strength * (0.05f + 0.95f * much);
                limb.Joint.slerpDrive = new JointDrive { positionSpring = hold, positionDamper = limb.Strength * 0.07f + 0.25f, maximumForce = 4000 };
                limb.Joint.targetRotation = Quaternion.Inverse(limb.Axes) * Quaternion.Inverse(Quaternion.Slerp(Quaternion.identity, limb.Guards, 0.15f + 0.85f * much)) * limb.Axes;
            }
        }

        /// <summary>A push of so many metres a second; what is nearer to where it came from takes more of it.</summary>
        public void Push(Vector3 speed, Vector3 from, float wide, float spin)
        {
            foreach (var limb in limbs)
            {
                var near = Mathf.Lerp(1.25f, 0.65f, Mathf.Clamp01((limb.Body.worldCenterOfMass - from).magnitude / Mathf.Max(0.5f, wide)));
                limb.Body.linearVelocity = Vector3.ClampMagnitude(limb.Body.linearVelocity + speed * near, 32);
                limb.Body.angularVelocity += UnityEngine.Random.insideUnitSphere * spin;
            }
        }

        /// <summary>Each of his limbs is asked once a step of the physics: where it is, how it goes; what is given back is added to its speed.</summary>
        public void Each(Func<Vector3, Vector3, Vector3> adds)
        {
            foreach (var limb in limbs)
            {
                limb.Body.AddForce(adds(limb.Body.worldCenterOfMass, limb.Body.linearVelocity), ForceMode.VelocityChange);
            }
        }

        public Vector3 Middle => limbs[0].Body.position;
        public Vector3 Goes => limbs[0].Body.linearVelocity;
        /// <summary>How fast the fastest of the heavy limbs still goes.</summary>
        public float Fastest => Mathf.Max(limbs[0].Body.linearVelocity.magnitude, Mathf.Max(limbs[1].Body.linearVelocity.magnitude, limbs[2].Body.linearVelocity.magnitude * 0.7f));
        /// <summary>Where his breast looks and where his head lies from his hips.</summary>
        public (Vector3 breast, Vector3 head) Lies => (limbs[1].Body.rotation * Vector3.forward, limbs[2].Body.position - limbs[0].Body.position);

        /// <summary>The figure as the solids lie, told from a place and a turn.</summary>
        public void Read(Figure into, Vector3 at, float yaw, float relax)
        {
            var back = Quaternion.Inverse(Quaternion.Euler(0, yaw, 0));

            foreach (var limb in limbs)
            {
                into.All[(int)limb.Bone] = Of(back * limb.Body.transform.rotation);
            }

            into.Hips = Of(back * (limbs[0].Body.transform.position - at));
            into.All[(int)Bone.Waist] = Turn.Mix(into.All[(int)Bone.Hips], into.All[(int)Bone.Chest], 0.5f);
            into.All[(int)Bone.Neck] = Turn.Mix(into.All[(int)Bone.Chest], into.All[(int)Bone.Head], 0.5f);

            // What has no solid of its own goes loose on what it hangs from.
            void Loose(Bone bone, Turn rests)
            {
                var i = (int)bone;
                into.Own[i] = Turn.Mix(into.Own[i], rests, relax);
                into.All[i] = into.All[Frame.Parent[i]] * into.Own[i];
            }

            for (var side = -1; side <= 1; side += 2)
            {
                var curls = Turn.About(new V3(0, 0, 1), 0);
                Loose((Bone)Frame.Arm(Bone.ShoulderL, side), Turn.None);
                Loose((Bone)Frame.Arm(Bone.WristL, side), Turn.None);
                Loose((Bone)Frame.Arm(Bone.HandL, side), Turn.None);
                Loose((Bone)Frame.Arm(Bone.FingersL, side), curls);
                Loose((Bone)Frame.Arm(Bone.TipsL, side), curls);
                Loose((Bone)Frame.Arm(Bone.ThumbL, side), Turn.None);
                Loose((Bone)Frame.Leg(Bone.ToesL, side), Turn.None);
            }

            into.Owned();
            into.Stood();
        }
    }

    /// <summary>Tells the white man what has struck one of his solids.</summary>
    public sealed class WhiteSolid : MonoBehaviour
    {
        public Action<Collision> Struck;

        void OnCollisionEnter(Collision hit) => Struck?.Invoke(hit);
    }
}
