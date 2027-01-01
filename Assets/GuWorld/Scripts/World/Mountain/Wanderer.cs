using GuWorld.Actors;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GuWorld.World
{
    /// <summary>
    /// Whoever looks at the empty map: no body is shown, only the eyes of someone 1.8 m tall. They walk, run, jump and
    /// slide off what is too steep to stand on, wade and swim, and fly when asked to.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class Wanderer : MonoBehaviour
    {
        public const float Tall = 1.8f, Eyes = 1.7f;
        const float Walk = 2.6f, Run = 7.2f, Leap = 5.2f, Weight = 13f, Steepest = 48, Kilograms = 80;

        public static Wanderer Instance { get; private set; }

        CharacterController body;
        float yaw, pitch, fall, stride, bob, flight = 16, swayed;
        Vector3 pace, under = Vector3.up;
        bool grounded;

        public bool Flying { get; private set; }
        /// <summary>They stand still and do not fall while the ground is made under them.</summary>
        public bool Held { get; set; }
        /// <summary>Led by the self-driving look instead of by the keys: which way (right, ahead), running, leaping now.</summary>
        public (Vector2 way, bool run, bool leap)? Led { get; set; }
        public bool Grounded => grounded;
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
        }

        public void Fly(bool on)
        {
            Flying = on;
            fall = 0;
        }

        void Update()
        {
            if (!Game.Playing || Game.Frozen || Game.Busy || CameraRig.Photo.HasValue)
            {
                return;
            }

            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            var look = Keys.Look;
            yaw += look.x * 0.12f * Prefs.SensitivityX;
            pitch = Mathf.Clamp(pitch - look.y * 0.1f * Prefs.SensitivityY * (Prefs.InvertY ? -1 : 1), -88, 88);

            if (Held)
            {
                return;
            }

            if (Keys.Down(Key.F))
            {
                Fly(!Flying);
                Game.Say(Flying ? "Полёт: пробел выше, Ctrl ниже, колесо — скорость" : "Пешком");
            }

            var asked = Led?.way ?? Keys.Move;

            if (Flying)
            {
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
            flight = Mathf.Clamp(flight * (1 + Mathf.Clamp(Keys.Scroll, -1, 1) * 0.18f), 3, 400);
            var way = View * new Vector3(asked.x, 0, asked.y) + Vector3.up * ((Keys.Held(Key.Space) ? 1 : 0) - (Keys.Held(Key.LeftCtrl) ? 1 : 0));
            pace = Vector3.Lerp(pace, Vector3.ClampMagnitude(way, 1) * flight * (Keys.Shift ? 5 : 1), 1 - Mathf.Exp(-6 * dt));
            var at = transform.position + pace * dt;
            // Not under the ground, and the eyes not under water: nothing is made to be seen from there.
            at.y = Mathf.Max(at.y, Ground.HeightAt(at.x, at.z) + 0.1f, LivingField.Top(at.x, at.z) + 0.32f - Eyes);
            body.enabled = false;
            transform.position = at;
            body.enabled = true;
            grounded = false;
        }

        void Go(Vector2 asked, float dt)
        {
            var at = transform.position;
            var wet = Ground.Plan != null && Ground.Plan.Waters.Wet(new Core.Gen.Vec2(at.x, at.z), out var level) ? level - at.y : 0;
            wet = Mathf.Max(wet, LivingField.Deep(at.x, at.z));
            var swims = wet > 1.35f;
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
                fall = grounded && fall < 0 ? -2.5f : Mathf.Max(-55, fall - Weight * dt);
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

            var felt = Prefs.HeadBob * swayed;
            var eye = Eye + Vector3.up * (Mathf.Sin(bob * 2) * 0.03f * felt) + Quaternion.Euler(0, yaw, 0) * Vector3.right * (Mathf.Sin(bob) * 0.02f * felt);
            Game.Rig.transform.SetPositionAndRotation(eye, View);
        }
    }
}
