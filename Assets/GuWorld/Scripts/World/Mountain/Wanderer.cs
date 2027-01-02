using GuWorld.Actors;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GuWorld.World
{
    /// <summary>
    /// Whoever looks at the empty map: no body is shown, only the eyes of someone 1.8 m tall. They walk, run, jump and
    /// slide off what is too steep to stand on, wade, swim and dive, and fly when asked to, through the water as well.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class Wanderer : MonoBehaviour
    {
        public const float Tall = 1.8f, Eyes = 1.7f;
        const float Walk = 2.6f, Run = 7.2f, Leap = 6.6f, Weight = 21f, Fastest = 95, Steepest = 48, Kilograms = 80;

        public static Wanderer Instance { get; private set; }

        CharacterController body;
        float yaw, pitch, fall, stride, bob, flight = 30, swayed;
        Vector3 pace, under = Vector3.up;
        bool grounded;

        public bool Flying { get; private set; }
        /// <summary>How fast they fly, metres a second.</summary>
        public float Flight => flight;
        /// <summary>They swim with the head out.</summary>
        public bool Afloat { get; private set; }
        /// <summary>With the sheet open beside the world they look round while the right button is held.</summary>
        public bool Turning { get; private set; }
        /// <summary>They swim under the water's face.</summary>
        public bool Diving { get; private set; }
        /// <summary>They stand still and do not fall while the ground is made under them.</summary>
        public bool Held { get; set; }
        /// <summary>Led by the self-driving look instead of by the keys: which way (right, ahead), running, leaping now.</summary>
        public (Vector2 way, bool run, bool leap)? Led { get; set; }
        public bool Grounded => grounded;
        /// <summary>Oneself is seen from aside: the camera goes behind the body, which is the white man's (<see cref="WhiteMan"/>).</summary>
        public static bool Aside { get; set; }
        /// <summary>One does not go by oneself now: thrown down, or busy with a feat, one is where this says.</summary>
        public Vector3? Carried { get; set; }
        float behind = 3.4f;
        public Vector3 Eye => transform.position + Vector3.up * Eyes;
        public Quaternion View => Quaternion.Euler(pitch, yaw, 0);

        public static Wanderer Make(Transform parent)
        {
            var made = new GameObject("Wanderer");
            made.transform.SetParent(parent, false);
            var wanderer = made.AddComponent<Wanderer>();
            wanderer.body = made.AddComponent<CharacterController>();
            wanderer.body.height = Tall;
            wanderer.body.radius = 0.28f;
            wanderer.body.center = Vector3.up * Tall / 2;
            wanderer.body.slopeLimit = Steepest;
            wanderer.body.stepOffset = 0.42f;
            wanderer.body.skinWidth = 0.03f;
            Instance = wanderer;

            return wanderer;
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Stands them somewhere, looking that way (degrees from north; up is less than nothing).</summary>
        public void Stand(Vector3 at, float turn, float up)
        {
            body.enabled = false;
            transform.position = at;
            body.enabled = true;
            yaw = turn;
            pitch = up;
            fall = 0;
            pace = Vector3.zero;
            Diving = false;
            Carried = null;
        }

        /// <summary>Stands them somewhere without turning their eyes.</summary>
        public void Put(Vector3 at) => Stand(at, yaw, pitch);

        public void Fly(bool on)
        {
            Flying = on;
            Diving = false;
            fall = 0;
        }

        void Update()
        {
            var beside = Game.Ui != null && Game.Ui.Beside;

            if (!Game.Playing || Game.Frozen || Game.Busy && !beside || CameraRig.Photo.HasValue)
            {
                Turning = false;

                return;
            }

            // The world may go slowly (Ui.Tempo); whoever looks at it goes as ever.
            var dt = Mathf.Min(Time.timeScale < 1 ? Time.unscaledDeltaTime : Time.deltaTime, 0.05f);
            Turning = beside && (Turning ? Keys.RightHeld : Keys.RightDown && !UI.Ui.Pointed);
            var look = beside && !Turning ? Vector2.zero : Keys.Look;
            yaw += look.x * 0.12f * Prefs.SensitivityX;
            pitch = Mathf.Clamp(pitch - look.y * 0.1f * Prefs.SensitivityY * (Prefs.InvertY ? -1 : 1), -88, 88);

            if (Held)
            {
                return;
            }

            if (Carried is Vector3 borne)
            {
                body.enabled = false;
                transform.position = borne;
                body.enabled = true;
                pace = Vector3.zero;
                fall = swayed = 0;
                grounded = Afloat = Diving = Flying = false;

                return;
            }

            if (Keys.Down(Key.F))
            {
                Fly(!Flying);
                UI.Face.Used("F");
                Game.Say(Flying ? "Полёт" : "Пешком");
            }

            var asked = Led?.way ?? Keys.Move;

            if (Flying)
            {
                Afloat = false;
                flight = beside ? flight : Mathf.Clamp(flight * (1 + Mathf.Clamp(Keys.Scroll, -1, 1) * 0.22f), 3, 700);
                Soar(asked, dt);
            }
            else
            {
                Go(asked, dt);
            }

            Fence();
        }

        void Soar(Vector2 asked, float dt)
        {
            var way = View * new Vector3(asked.x, 0, asked.y) + Vector3.up * ((Keys.Held(Key.Space) ? 1 : 0) - (Keys.Held(Key.LeftCtrl) ? 1 : 0));
            // The water holds back whoever flies through it.
            var fast = Depths.Under ? Mathf.Min(flight * 0.3f, 9) * (Keys.Shift ? 2.2f : 1) : flight * (Keys.Shift ? 5 : 1);
            pace = Vector3.Lerp(pace, Vector3.ClampMagnitude(way, 1) * fast, 1 - Mathf.Exp(-(Depths.Under ? 4 : 7) * dt));

            if (Hollows.Inside != null)
            {
                // Between walls one flies with one's whole body: through the rock there is no way.
                body.Move(Vector3.ClampMagnitude(pace, 22) * dt);
                grounded = false;

                return;
            }

            var at = transform.position + pace * dt;
            // Not under the ground.
            at.y = Mathf.Max(at.y, Ground.SampleHeight(at) + 0.1f);
            body.enabled = false;
            transform.position = at;
            body.enabled = true;
            grounded = false;
        }

        void Go(Vector2 asked, float dt)
        {
            var at = transform.position;
            var stands = LivingField.Stands(at.x, at.z);
            var wet = Mathf.Max(float.IsNaN(stands) ? 0 : stands - at.y, LivingField.Deep(at.x, at.z));
            var swims = wet > 1.35f;
            Afloat = swims;

            if (swims && Dives(asked, at, wet, dt))
            {
                return;
            }

            Diving = false;
            var speed = swims ? 1.6f : (Led?.run ?? Keys.Shift ? Run : Walk) * Mathf.Lerp(1, 0.45f, Mathf.Clamp01(wet / 1.2f));
            var way = Quaternion.Euler(0, yaw, 0) * new Vector3(asked.x, 0, asked.y);
            pace = Vector3.Lerp(pace, Vector3.ClampMagnitude(way, 1) * speed, 1 - Mathf.Exp(-(grounded ? 12 : 3) * dt));

            if (swims)
            {
                // The water bears them up to the shoulders.
                fall = Mathf.Lerp(fall, (wet - 1.38f) * 2.4f, 1 - Mathf.Exp(-5 * dt));
                grounded = false;
            }
            else if (grounded && (Led?.leap ?? Keys.Down(Key.Space)))
            {
                fall = Leap;
                grounded = false;
            }
            else
            {
                fall = grounded && fall < 0 ? -2.5f : Mathf.Max(-Fastest, fall - Weight * dt);
            }

            var move = pace;

            // Too steep to stand: down it goes.
            if (grounded && Vector3.Angle(under, Vector3.up) > Steepest)
            {
                move += Vector3.ProjectOnPlane(Vector3.down, under).normalized * 5.5f;
            }

            under = Vector3.up;
            var hit = body.Move((move + Vector3.up * fall) * dt);
            var landed = (hit & CollisionFlags.Below) != 0;

            if (landed && !grounded && fall < -4)
            {
                Sound.AudioDirector.Play(Ground.StepSound(transform.position), transform.position, Mathf.Clamp01(-fall / 12), 0.1f);
                LivingField.Tread(transform.position, Kilograms, 3);
            }

            grounded = landed;

            if ((hit & CollisionFlags.Above) != 0 && fall > 0)
            {
                fall = 0;
            }

            // Steps: heard and a little felt.
            var over = new Vector2(body.velocity.x, body.velocity.z).magnitude;
            swayed = Mathf.Lerp(swayed, grounded && over > 0.5f ? Mathf.Clamp01(over / 5) : 0, 1 - Mathf.Exp(-8 * dt));

            if (grounded && over > 0.5f)
            {
                var stretch = over > 4 ? 1.35f : 0.78f;
                stride += over * dt;
                bob += over * dt / stretch * Mathf.PI;

                if (stride > stretch)
                {
                    stride = 0;
                    Sound.AudioDirector.Play(Ground.StepSound(transform.position), transform.position, over > 4 ? 0.55f : 0.32f, 0.12f);
                    LivingField.Tread(transform.position, Kilograms, over > 4 ? 1.6f : 1.2f);
                }
            }
        }

        /// <summary>
        /// Under water one goes where one looks, up with the space bar and down with Ctrl; whoever does nothing is borne up slowly. From the
        /// face one goes under with Ctrl, or swimming with the eyes well down. False: they swim with the head out.
        /// </summary>
        bool Dives(Vector2 asked, Vector3 at, float wet, float dt)
        {
            var down = Keys.Held(Key.LeftCtrl) || Led == null && asked.y > 0.1f && pitch > 32;
            var up = Keys.Held(Key.Space);
            var over = wet - Eyes;

            if (!Diving)
            {
                // Falling from high up one goes deep.
                if (!down && fall > -6)
                {
                    return false;
                }

                Diving = true;
                pace = new Vector3(pace.x, Mathf.Min(fall * 0.6f, -1.2f), pace.z);
            }

            if (over < 0.02f && !down && pace.y > -0.5f)
            {
                Diving = false;
                fall = 0.4f;

                return false;
            }

            var way = View * new Vector3(asked.x, 0, asked.y) + Vector3.up * ((up ? 1 : 0) - (Keys.Held(Key.LeftCtrl) ? 1 : 0));
            var want = Vector3.ClampMagnitude(way, 1) * (Keys.Shift ? 5.2f : 2.6f) + Vector3.up * 0.28f;
            pace = Vector3.Lerp(pace, want, 1 - Mathf.Exp(-2.6f * dt));
            body.Move(pace * dt);
            fall = 0;
            grounded = false;
            swayed = 0;

            return true;
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > 0.05f && hit.point.y < transform.position.y + 0.4f)
            {
                under = hit.normal;
            }
        }

        /// <summary>Inside the map, never under its ground.</summary>
        void Fence()
        {
            var at = transform.position;
            var limit = Ground.Half - 60;
            var inside = new Vector3(Mathf.Clamp(at.x, -limit, limit), at.y, Mathf.Clamp(at.z, -limit, limit));
            var ground = Ground.SampleHeight(inside);

            if (inside.y < ground - 2.5f)
            {
                inside.y = ground + 0.1f;
                fall = 0;
            }

            if (inside != at)
            {
                body.enabled = false;
                transform.position = inside;
                body.enabled = true;
            }
        }

        void LateUpdate()
        {
            if (Game.Rig == null || CameraRig.Photo.HasValue)
            {
                return;
            }

            if (Aside)
            {
                Game.Rig.transform.SetPositionAndRotation(Behind(), View);

                return;
            }

            var felt = Prefs.HeadBob * swayed;
            var eye = Eye + Vector3.up * (Mathf.Sin(bob * 2) * 0.03f * felt) + Quaternion.Euler(0, yaw, 0) * Vector3.right * (Mathf.Sin(bob) * 0.02f * felt);
            Game.Rig.transform.SetPositionAndRotation(eye, View);
        }

        static readonly RaycastHit[] hits = new RaycastHit[12];

        /// <summary>Over the right shoulder, as far back as there is room.</summary>
        Vector3 Behind()
        {
            var head = transform.position + Vector3.up * 1.52f;
            var back = View * new Vector3(0.46f, 0.16f, -3.3f - Mathf.Clamp01(pace.magnitude / 120) * 2.2f * (Flying ? 1 : 0));
            var far = back.magnitude;
            var way = back / far;
            var n = Physics.SphereCastNonAlloc(head, 0.2f, way, hits, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var free = far;

            for (var i = 0; i < n; i++)
            {
                if (hits[i].distance > 0 && !(hits[i].collider is CharacterController))
                {
                    free = Mathf.Min(free, hits[i].distance);
                }
            }

            behind = free < behind ? free : Mathf.Lerp(behind, free, 1 - Mathf.Exp(-5 * Time.unscaledDeltaTime));
            var eye = head + way * behind;

            if (Hollows.Inside == null)
            {
                eye.y = Mathf.Max(eye.y, Ground.SampleHeight(eye) + 0.22f);
                var face = LivingField.Stands(eye.x, eye.z);

                // Swimming with the head out one is not seen from under the water.
                if (!Diving && !float.IsNaN(face))
                {
                    eye.y = Mathf.Max(eye.y, face + 0.3f);
                }
            }

            return eye;
        }
    }
}
