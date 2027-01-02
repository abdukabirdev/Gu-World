using System;
using System.Collections;
using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using GuWorld.Core.Mannequin;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GuWorld.World
{
    /// <summary>
    /// The white man: a body to try things on. He walks after whoever calls him, looks at them, swims, falls, does all that <see cref="Feats"/>
    /// knows; he is thrown down by blows and gets up, burns, freezes and gets wet. Seen from aside he is oneself (<see cref="Self"/>).
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class WhiteMan : MonoBehaviour
    {
        enum Does { Goes, Falls, Swims, Soars, Feat, Lies }

        public static WhiteMan Instance { get; private set; }
        /// <summary>He goes after whoever looks at him.</summary>
        public static bool Follows = true;
        /// <summary>He does all he can, one thing after another.</summary>
        public static bool Shows;
        /// <summary>How fast he does it.</summary>
        public static float Pace = 1;
        /// <summary>One sees oneself from aside: he is oneself.</summary>
        public static bool Self { get; private set; }
        public static bool Beside => Instance != null && Instance.here && !Self;
        /// <summary>The middle of him, wherever he is.</summary>
        public Vector3 Middle => body != null && body.Fallen ? body.Middle : at + Vector3.up * 0.95f;
        public string Told => $"{does}{(feat != null ? " " + feat.Name : "")} at {at.x:0.0} {at.y:0.0} {at.z:0.0} turned {yaw:0}, wet {wet:0.0}, soot {soot:0.0}, frost {frost:0.0}, alight {alight:0.0}";
        /// <summary>What he is doing now of <see cref="Feats.All"/>; null: nothing of it.</summary>
        public static Feat Now => Instance != null && Instance.does == Does.Feat ? Instance.feat : null;

        const float Tall = 1.78f, Weight = 20, Floats = 1.38f, Lost = 60;

        WhiteBody body;
        CharacterController mover;
        readonly Stride stride = new Stride();
        readonly Figure now = new Figure(), shown = new Figure();
        readonly Yielding yielding = new Yielding();
        Does does = Does.Goes;
        Feat feat, asked;
        bool here, going, ready, splashes;
        float yaw, turning, time, fall, air, swims, lies, quiet, stuck, pause = 2, yields, still, gesture = 12;
        float soot, frost, wet, alight, stiff, flame, drips, lookYaw, lookPitch, castFor, castYaw, since = 9;
        Vector3 at, last, goes, push;
        int next;
        Light glow;

        public static WhiteMan Make(Transform parent)
        {
            var made = new GameObject("White man") { layer = 2 };
            made.transform.SetParent(parent, false);
            Instance = made.AddComponent<WhiteMan>();
            WhiteBody.Begin();

            return Instance;
        }

        void OnDestroy()
        {
            LivingField.Felt -= Feel;
            body?.Close();

            if (Instance == this)
            {
                Instance = null;
                Self = false;
                Wanderer.Aside = false;
            }
        }

        void Build()
        {
            if (ready)
            {
                return;
            }

            ready = true;
            mover = gameObject.AddComponent<CharacterController>();
            mover.height = Tall;
            mover.radius = 0.25f;
            mover.center = Vector3.up * Tall / 2;
            mover.slopeLimit = 50;
            mover.stepOffset = 0.4f;
            mover.skinWidth = 0.03f;
            body = new WhiteBody(transform, Struck);
            body.Ignore(mover);
            stride.Trod = (where, hard) =>
            {
                var foot = WhiteBody.To(where);
                LivingField.Tread(foot, 72, 1 + hard * 0.5f);

                if (!Self)
                {
                    Sound.AudioDirector.Play(Ground.StepSound(foot), foot, 0.10f + 0.34f * hard, 0.14f);
                }
            };
            var lamp = new GameObject("His flames");
            lamp.transform.SetParent(transform, false);
            lamp.transform.localPosition = Vector3.up * 1.1f;
            glow = lamp.AddComponent<Light>();
            glow.color = new Color(1, 0.55f, 0.22f);
            glow.range = 9;
            glow.enabled = false;
            LivingField.Felt += Feel;
        }

        // ------------------------------------------------------------------ Called

        /// <summary>He comes, or goes away.</summary>
        public static void Call(bool on)
        {
            if (Instance == null)
            {
                return;
            }

            if (Self)
            {
                Become(false);
            }

            Instance.StopAllCoroutines();

            if (on)
            {
                Instance.StartCoroutine(Instance.Comes(null));
            }
            else
            {
                Instance.Hide();
            }
        }

        /// <summary>One becomes him and sees oneself from aside; or looks out of one's own eyes again.</summary>
        public static void Become(bool on)
        {
            if (Instance == null || Self == on)
            {
                return;
            }

            Instance.StopAllCoroutines();
            Instance.Hide();

            if (on)
            {
                Instance.StartCoroutine(Instance.Comes(null, true));
            }
            else
            {
                Self = false;
                Wanderer.Aside = false;

                if (Wanderer.Instance != null)
                {
                    Wanderer.Instance.Carried = null;
                }
            }
        }

        void Hide()
        {
            here = false;
            alight = 0;

            if (body != null)
            {
                if (body.Fallen)
                {
                    body.Stands();
                }

                body.Shown(false);
                glow.enabled = false;
                mover.enabled = false;
            }
        }

        /// <summary>Stands him somewhere (the self-driving look): where, looking which way.</summary>
        public IEnumerator Comes((Vector3 at, float yaw)? where, bool self = false)
        {
            while (!WhiteBody.Ready)
            {
                yield return null;
            }

            Build();
            var walker = Wanderer.Instance;
            Self = self;
            Wanderer.Aside = self;

            if (self)
            {
                Place(walker.transform.position, walker.View.eulerAngles.y);
                mover.enabled = false;
            }
            else if (where.HasValue)
            {
                Place(where.Value.at, where.Value.yaw);
            }
            else
            {
                Before();
            }

            here = true;
            body.Shown(true);
            body.Solid(!self);
            LateUpdate();
        }

        /// <summary>Three metres before whoever looks, turned to them.</summary>
        void Before()
        {
            var eye = Game.Rig.transform;
            var ahead = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            ahead = ahead.sqrMagnitude < 0.1f ? Vector3.forward : ahead;
            var from = Wanderer.Instance != null ? Wanderer.Instance.transform.position : eye.position;

            for (var i = 0; i < 12; i++)
            {
                var way = Quaternion.Euler(0, (i % 2 == 0 ? 1 : -1) * (i + 1) / 2 * 22, 0) * ahead;
                var spot = from + way * 3.2f;
                spot.y = Under(spot + Vector3.up * 1.4f, 5);

                if (Mathf.Abs(spot.y - from.y) < 1.8f && !Physics.CheckCapsule(spot + Vector3.up * 0.7f, spot + Vector3.up * 1.5f, 0.24f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || i == 11)
                {
                    Place(spot, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg);

                    return;
                }
            }
        }

        void Place(Vector3 where, float turn)
        {
            if (body.Fallen)
            {
                body.Stands();
            }

            mover.enabled = false;
            at = last = transform.position = where;
            yaw = turn;
            mover.enabled = true;
            does = Does.Goes;
            (fall, air, turning, yields, goes, push, going, stuck, feat, asked) = (0, 0, 0, 0, Vector3.zero, Vector3.zero, false, 0, null, null);
            stride.Stand(WhiteBody.Of(at), yaw, Land);
        }

        /// <summary>He is asked to do something; while he is in the air or in the water he does it as soon as he stands.</summary>
        public static void Ask(Feat one)
        {
            if (Instance != null && Instance.here)
            {
                Shows = false;
                Instance.asked = one;
            }
        }

        /// <summary>He lets himself fall.</summary>
        public static void Drop()
        {
            if (Instance != null && Instance.here)
            {
                Instance.Thrown(Quaternion.Euler(0, Random.value * 360, 0) * Vector3.forward * 1.6f, Instance.at + Vector3.up * 1.6f, 1, 1.5f);
            }
        }

        public static void Clean()
        {
            if (Instance != null)
            {
                (Instance.soot, Instance.frost, Instance.wet, Instance.alight, Instance.stiff) = (0, 0, 0, 0, 0);
            }
        }

        public static void Nearer()
        {
            if (Beside)
            {
                Instance.Before();
                Instance.shown.Take(Instance.now);
            }
        }

        // ------------------------------------------------------------------ The ground under him

        static readonly RaycastHit[] hits = new RaycastHit[12];

        /// <summary>What one would stand on under a place: the land, a stone, a log, the ice, a cave's floor.</summary>
        static float Under(Vector3 from, float deep)
        {
            var n = Physics.RaycastNonAlloc(from, Vector3.down, hits, deep, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var best = float.NegativeInfinity;

            for (var i = 0; i < n; i++)
            {
                if (!(hits[i].collider is CharacterController) && hits[i].point.y > best)
                {
                    best = hits[i].point.y;
                }
            }

            return float.IsNegativeInfinity(best) ? Hollows.Inside != null ? from.y - deep : Ground.SampleHeight(from) : best;
        }

        /// <summary>For his feet: no step goes higher or deeper than a leg can.</summary>
        float Land(float x, float z) => Mathf.Clamp(Under(new Vector3(x, at.y + 0.85f, z), 2.2f), at.y - 0.55f, at.y + 0.50f);

        /// <summary>For his feats, in his own space.</summary>
        float Floor(float x, float z, out V3 up)
        {
            var turn = Quaternion.Euler(0, yaw, 0);
            var on = at + turn * new Vector3(x, 0, z);
            var high = Land(on.x, on.z);
            const float step = 0.12f;
            var slope = new Vector3(high - Land(on.x + step, on.z), step, high - Land(on.x, on.z + step));
            up = WhiteBody.Of(Quaternion.Inverse(turn) * Vector3.Slerp(Vector3.up, slope.normalized, 0.9f));

            return high - at.y;
        }

        float Wet()
        {
            var face = LivingField.Stands(at.x, at.z);

            return Mathf.Max(float.IsNaN(face) ? 0 : face - at.y, LivingField.Deep(at.x, at.z));
        }

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            if (!here || !Game.Playing || Game.Frozen || body == null)
            {
                return;
            }

            var dt = Mathf.Min(Self && Time.timeScale < 1 ? Time.unscaledDeltaTime : Time.deltaTime, 0.05f);

            if (dt <= 0)
            {
                return;
            }

            since += dt;
            castFor -= dt;
            Weathers(dt);

            if (stiff > 0)
            {
                // Frozen through: he stands as he was, till it cracks.
                stiff -= dt;

                if (stiff > 0)
                {
                    return;
                }

                Cracks();
            }

            switch (does)
            {
                case Does.Lies: Lie(dt); break;
                case Does.Feat: Do(dt); break;
                default:
                    if (Self)
                    {
                        Oneself(dt);
                    }
                    else
                    {
                        Alone(dt);
                    }

                    break;
            }

            if (yields > 0)
            {
                yielding.Begin(shown, now, yields);
                yields = 0;
            }

            yielding.Over(now, dt);
            shown.Take(now);
            body.Show(shown, at, yaw, dt);
        }

        void LateUpdate()
        {
            if (here && body != null)
            {
                body.Stained(soot, frost, wet, Hollows.In(at + Vector3.up) ? 1 : 0);
            }
        }

        /// <summary>From one way of moving to another, in so many seconds.</summary>
        void Into(Does what, float seconds)
        {
            if (what == Does.Goes && does != Does.Goes)
            {
                stride.Stand(WhiteBody.Of(at), yaw, Land);
            }

            does = what;
            time = 0;
            yields = seconds;
        }

        /// <summary>He is told from another place and turn; what is seen does not move.</summary>
        void Rebase(Vector3 to, float turn)
        {
            var was = Quaternion.Euler(0, yaw, 0);
            var back = Quaternion.Inverse(Quaternion.Euler(0, turn, 0));
            shown.Hips = WhiteBody.Of(back * (at + was * WhiteBody.To(shown.Hips) - to));
            shown.Own[0] = WhiteBody.Of(back * was * WhiteBody.To(shown.Own[0]));
            shown.Stood();
            at = to;
            yaw = turn;
        }

        // ------------------------------------------------------------------ By himself

        void Alone(float dt)
        {
            var eye = Wanderer.Instance != null && !CameraRig.Photo.HasValue ? Wanderer.Instance.transform.position : Game.Rig.transform.position - Vector3.up * 1.6f;
            var off = eye - at;
            var high = off.y;
            off.y = 0;
            var far = off.magnitude;
            var follows = Follows && !CameraRig.Photo.HasValue && Led == null;

            if (follows && (far > Lost || Mathf.Abs(high) > 30) && Wanderer.Instance.Grounded)
            {
                Before();
                shown.Take(now);

                return;
            }

            // Where to and how fast.
            var way = far > 0.01f ? off / far : Vector3.forward;
            going = follows && asked == null && !Shows && (going ? far > 2.7f : far > 4.4f);
            var speed = !going ? 0 : far > 16 ? 7.4f : far > 8 ? 4.8f : Mathf.Clamp((far - 2.1f) * 1.05f, 0.9f, 2.5f);

            if (Led is (Vector3 to, float fast))
            {
                var on = to - at;
                on.y = 0;
                speed = on.magnitude > 0.3f ? fast : 0;
                way = on.magnitude > 0.01f ? on.normalized : way;
            }

            var wades = Wet();
            var deep = wades > (does == Does.Swims ? 1.15f : 1.34f);
            speed = deep ? Mathf.Min(speed, 1.7f) : speed * Mathf.Lerp(1, 0.45f, Mathf.Clamp01(wades / 1.2f));
            var want = way * speed + push;
            push = Vector3.Lerp(push, Vector3.zero, 1 - Mathf.Exp(-3 * dt));
            goes = Vector3.Lerp(goes, want, 1 - Mathf.Exp(-(mover.isGrounded ? 7 : 2) * dt));

            // Turned the way he goes; standing, to whoever looks at him, if they are well aside.
            var toward = speed > 0.1f ? Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg : yaw;

            if (speed <= 0.1f && (Follows || Shows) && Led == null)
            {
                var aside = Mathf.DeltaAngle(yaw, Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg);
                still = Mathf.Abs(aside) > 62 ? 1 : Mathf.Abs(aside) < 6 ? 0 : still;
                toward = still > 0 && far > 0.5f ? yaw + aside : yaw;
            }

            yaw = Mathf.SmoothDampAngle(yaw, toward, ref turning, speed > 0.1f ? 0.16f : 0.34f, 420, dt);

            if (deep)
            {
                fall = Mathf.Lerp(fall, (wades - Floats) * 2.4f, 1 - Mathf.Exp(-5 * dt));
            }
            else
            {
                fall = mover.isGrounded && fall < 0 ? -2.5f : Mathf.Max(-60, fall - Weight * dt);
            }

            // Something stands in his way: he leaps over it.
            stuck = going && mover.isGrounded && new Vector2(at.x - last.x, at.z - last.z).magnitude < speed * dt * 0.3f ? stuck + dt : Mathf.Max(0, stuck - dt * 2);

            if (stuck > 0.45f && !deep)
            {
                fall = 6.2f;
                stuck = 0;
            }

            last = at;
            var down = fall;
            mover.Move((goes + Vector3.up * fall) * dt);
            at = transform.position;
            var moved = (at - last) / dt;
            air = mover.isGrounded || deep ? 0 : air + dt;

            if (mover.isGrounded && down < -4 && does == Does.Falls)
            {
                Lands(-down);

                if (does == Does.Lies)
                {
                    return;
                }
            }

            Moves(new Vector3(moved.x, 0, moved.z), fall, deep, false, air > 0.16f && !deep, 0, dt);

            if (does != Does.Goes || speed > 0.1f || new Vector2(moved.x, moved.z).magnitude > 0.3f)
            {
                pause = Mathf.Max(pause, 0.8f);
                gesture = Mathf.Max(gesture, 6);

                return;
            }

            // He stands: now he does what he is asked, or what comes to his own mind.
            pause -= dt;
            gesture -= dt;

            if (asked != null)
            {
                var one = asked;
                asked = null;
                Starts(one);
            }
            else if (Shows && pause < 0)
            {
                var one = Feats.All[next++ % Feats.All.Count];
                Starts(one);
                Game.Say(one.Name);
            }
            else if (Follows && !Shows && gesture < 0 && Led == null)
            {
                gesture = Random.Range(16f, 34f);
                Starts(Feats.All[Random.value < 0.5f ? 0 : Random.value < 0.5f ? 1 : 4]);
            }
        }

        /// <summary>Led by the self-driving look: where to and how fast.</summary>
        public (Vector3 to, float fast)? Led { get; set; }

        // ------------------------------------------------------------------ Oneself

        void Oneself(float dt)
        {
            var walker = Wanderer.Instance;
            last = at;
            at = walker.transform.position;
            var moved = (at - last) / dt;

            if (moved.magnitude > 900)
            {
                // Carried to another part of the map.
                moved = Vector3.zero;
                stride.Stand(WhiteBody.Of(at), yaw, Land);
            }

            goes = Vector3.Lerp(goes, moved, 1 - Mathf.Exp(-18 * dt));
            var over = new Vector3(goes.x, 0, goes.z);
            var eye = walker.View.eulerAngles;
            // Turned the way one goes; casting and standing long, the way one looks.
            var toward = castFor > 0 ? castYaw : over.magnitude > 0.5f ? Mathf.Atan2(over.x, over.z) * Mathf.Rad2Deg : Mathf.Abs(Mathf.DeltaAngle(yaw, eye.y)) > 75 ? eye.y : yaw + turning * 0.02f;
            yaw = Mathf.SmoothDampAngle(yaw, toward, ref turning, castFor > 0 ? 0.07f : 0.11f, 900, dt);
            transform.position = at;
            var grounded = walker.Grounded;
            air = grounded || walker.Afloat || walker.Diving || walker.Flying ? 0 : air + dt;

            if (grounded && does == Does.Falls && fall < -4)
            {
                Lands(-fall);

                if (does == Does.Lies)
                {
                    return;
                }
            }

            fall = goes.y;
            Moves(over, goes.y, walker.Afloat, walker.Diving, air > 0.14f, walker.Flying ? 1 : 0, dt);

            if (asked != null && does == Does.Goes && over.magnitude < 0.4f)
            {
                var one = asked;
                asked = null;
                Starts(one);
            }
        }

        /// <summary>The camera looks over his shoulder; what one throws goes from him to what the camera looks at.</summary>
        public (Vector3 eye, Vector3 way) Aims(Vector3 eye, Vector3 way)
        {
            var head = at + Vector3.up * 1.5f;
            var past = Mathf.Max(0, Vector3.Dot(head - eye, way)) + 0.5f;
            var met = Casting.Meet(eye + way * past, way, 260, 0, true, true);
            var to = met.Any ? met.At : eye + way * (past + 70);

            return (head, (to - head).normalized);
        }

        /// <summary>He throws a force: the arm goes out, and he turns that way.</summary>
        public static void Casts(Vector3 way)
        {
            if (Instance == null || !Self || !Instance.here)
            {
                return;
            }

            Instance.castFor = 0.9f;
            Instance.castYaw = new Vector2(way.x, way.z).sqrMagnitude > 0.01f ? Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg : Instance.yaw;
            Instance.since = 0;
        }

        // ------------------------------------------------------------------ How he moves

        /// <summary>The stance for how he goes now: on his feet, through the air, in the water, flying.</summary>
        void Moves(Vector3 over, float up, bool afloat, bool dives, bool falls, float flies, float dt)
        {
            time += dt;
            swims += dt;
            var turn = Quaternion.Euler(0, yaw, 0);
            var own = Quaternion.Inverse(turn) * over;
            var what = flies > 0 ? Does.Soars : afloat || dives ? Does.Swims : falls ? Does.Falls : Does.Goes;

            if (what != does)
            {
                var fell = does == Does.Falls;
                Into(what, what == Does.Falls ? 0.18f : fell ? 0.16f : 0.42f);

                if (what == Does.Swims && up < -3.5f)
                {
                    // (The splash is his own: felt by himself as well, it threw him down in the water, and there he hung.)
                    splashes = true;
                    LivingField.Strike(new Impact(ImpactKind.Weight, Mathf.Min(5, -up * 0.35f), WhiteBody.Of(at + Vector3.up * 1.2f), new V3(0, -1, 0), 0.6f), false);
                    splashes = false;
                }
            }

            Stance stance;

            switch (what)
            {
                case Does.Soars:
                    stance = Stride.Soar(WhiteBody.Of(new Vector3(own.x, up, own.z)), time);
                    break;
                case Does.Swims:
                {
                    var fast = dives ? new Vector3(own.x, up, own.z).magnitude : own.magnitude;
                    stance = Stride.Swim(fast, swims, dives);
                    // Under water he lies along his way.
                    stance.Row[Stance.Lean] += dives && fast > 0.5f ? Mathf.Clamp(-Mathf.Atan2(up, own.magnitude) * Mathf.Rad2Deg, -75, 75) : 0;
                    break;
                }
                case Does.Falls:
                    stance = Stride.Air(up, own.z, time);
                    break;
                default:
                    stance = stride.Go(WhiteBody.Of(at), yaw, WhiteBody.Of(over), 0, Land, dt);
                    break;
            }

            Glances(stance, dt);
            Throws(stance);
            stance.Solve(now);
        }

        /// <summary>He looks at whoever looks at him; being oneself, where one looks.</summary>
        void Glances(Stance stance, float dt)
        {
            Vector3 way;

            if (Self)
            {
                way = Wanderer.Instance.View * Vector3.forward;
            }
            else
            {
                way = Game.Rig.transform.position - (at + Vector3.up * 1.6f);

                if (way.magnitude > 30)
                {
                    way = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                }
            }

            way = Quaternion.Inverse(Quaternion.Euler(0, yaw, 0)) * way.normalized;
            var side = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            // What is behind him he does not look at.
            side = Mathf.Abs(side) > 112 ? 0 : Mathf.Clamp(side, -68, 68);
            var over = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(way.y, -1, 1)) * Mathf.Rad2Deg, -38, 34);
            lookYaw = Mathf.Lerp(lookYaw, side, 1 - Mathf.Exp(-5 * dt));
            lookPitch = Mathf.Lerp(lookPitch, over, 1 - Mathf.Exp(-5 * dt));
            var much = does == Does.Swims ? 0.35f : does == Does.Soars ? 0.5f : 1;
            stance.Row[Stance.Chest + 1] += lookYaw * 0.12f * much;
            stance.Row[Stance.Neck + 1] += lookYaw * 0.33f * much;
            stance.Row[Stance.Neck] += lookPitch * 0.35f * much;
            stance.Row[Stance.Head + 1] += lookYaw * 0.50f * much;
            stance.Row[Stance.Head] += lookPitch * 0.60f * much;
        }

        /// <summary>The right arm goes out with what he throws, over whatever else he does.</summary>
        void Throws(Stance stance)
        {
            if (since > Feats.Throw.Long)
            {
                return;
            }

            var thrown = Feats.Throw.At(Mathf.Max(0, since + 0.16f));
            var share = Mathf.Clamp01(since / 0.06f) * Mathf.Clamp01((Feats.Throw.Long - since) / 0.35f);
            var arm = Stance.At(1, 0);

            for (var i = Stance.Waist; i < Stance.Head; i++)
            {
                stance.Row[i] = Mathf.Lerp(stance.Row[i], thrown.Row[i], share * 0.8f);
            }

            for (var i = 0; i < Stance.PerLimb; i++)
            {
                stance.Row[arm + i] = Mathf.Lerp(stance.Row[arm + i], thrown.Row[arm + i], share);
            }
        }

        /// <summary>He comes down from a height: a little one his knees take, a great one throws him.</summary>
        void Lands(float speed)
        {
            if (speed > 13)
            {
                Thrown(new Vector3(goes.x, 1.5f, goes.z), at, 2, 2);

                return;
            }

            Into(Does.Goes, 0.12f);
            stride.Land_(speed);
            Sound.AudioDirector.Play(Ground.StepSound(at), at, Mathf.Clamp01(speed / 12), 0.1f);
        }

        // ------------------------------------------------------------------ Feats

        void Starts(Feat one)
        {
            feat = one;
            Into(Does.Feat, 0.28f);
        }

        void Do(float dt)
        {
            time += dt * Pace;

            if (Self)
            {
                var walker = Wanderer.Instance;

                if (Keys.Move.sqrMagnitude > 0.1f && feat.Up < 0 && !Rises)
                {
                    // Whoever wants to go leaves off.
                    walker.Carried = null;
                    Into(Does.Goes, 0.3f);
                    Oneself(dt);

                    return;
                }

                walker.Carried = at;
            }

            if (time >= feat.Long)
            {
                var turn = Quaternion.Euler(0, yaw, 0);
                var to = at + turn * new Vector3(feat.Aside, 0, feat.Ahead);
                to.y = Mathf.Abs(feat.Aside) + Mathf.Abs(feat.Ahead) > 0.01f ? Under(to + Vector3.up * 1.1f, 4) : at.y;
                Rebase(to, yaw + feat.Turned);
                Moved(to);
                pause = Random.Range(0.5f, 1.1f);
                Into(Does.Goes, 0.22f);
                time = 0;

                if (Self)
                {
                    Oneself(dt);
                }
                else
                {
                    goes = Vector3.zero;
                    stride.Go(WhiteBody.Of(at), yaw, new V3(0, 0, 0), 0, Land, dt).Solve(now);
                }

                return;
            }

            feat.At(time).Solve(now, Floor);
        }

        bool Rises => feat == Feats.FromBack || feat == Feats.FromFront;

        /// <summary>What walks stands now where he is.</summary>
        void Moved(Vector3 to)
        {
            if (Self)
            {
                var walker = Wanderer.Instance;
                walker.Carried = null;
                walker.Put(to);
            }
            else
            {
                mover.enabled = false;
                transform.position = to;
                mover.enabled = true;
            }

            last = to;
            fall = 0;
        }

        // ------------------------------------------------------------------ Thrown down

        /// <summary>He loses his feet: a push of so many metres a second, from a place, over so many metres of him.</summary>
        void Thrown(Vector3 speed, Vector3 from, float wide, float spin)
        {
            if (!here || stiff > 0)
            {
                return;
            }

            if (!body.Fallen)
            {
                mover.enabled = false;
                body.Falls();
                does = Does.Lies;
                lies = quiet = 0;
                feat = null;
            }

            lies = Mathf.Min(lies, 0.6f);
            body.Push(speed, from, wide, spin);
        }

        void Lie(float dt)
        {
            lies += dt;
            var middle = body.Middle;
            at = new Vector3(middle.x, middle.y - 0.2f, middle.z);
            body.Tense(lies < 0.5f || body.Fastest > 5 ? 1 : Mathf.Lerp(0.5f, 0.05f, lies - 0.5f));
            body.Read(now, at, yaw, 1 - Mathf.Exp(-5 * dt));

            if (Self)
            {
                Wanderer.Instance.Carried = middle - Vector3.up * 0.9f;
            }

            quiet = body.Fastest < 0.5f ? quiet + dt : 0;
            var face = LivingField.Stands(middle.x, middle.z);
            var bed = Under(middle + Vector3.up * 0.6f, 6);
            var drowns = !float.IsNaN(face) && face - bed > 1.3f && middle.y < face + 0.1f;

            if (drowns && lies > 1.1f)
            {
                // In the water he comes to himself and swims.
                Rebased(new Vector3(middle.x, face - Floats, middle.z), yaw);
                Into(Does.Swims, 0.9f);
                Stand();

                return;
            }

            if (!(quiet > 0.45f && lies > 1.0f) && lies < 9 || alight > 0.6f && lies < 4)
            {
                return;
            }

            // On his back or on his face, and where his feet are: so he gets up.
            var (breast, head) = body.Lies;
            var back = breast.y > 0;
            head.y = 0;
            var turn = head.sqrMagnitude > 0.01f ? Mathf.Atan2(back ? -head.x : head.x, back ? -head.z : head.z) * Mathf.Rad2Deg : yaw;
            feat = back ? Feats.FromBack : Feats.FromFront;
            var first = WhiteBody.To(feat.At(0).Get(Stance.HipsAt));
            var to = middle - Quaternion.Euler(0, turn, 0) * new Vector3(first.x, 0, first.z);
            to.y = Under(new Vector3(to.x, middle.y + 0.7f, to.z), 4);
            Rebased(to, turn);
            Into(Does.Feat, 0.6f);
            Stand();
        }

        /// <summary>The solids are told from a new place: nothing of him moves, only the place he is told from.</summary>
        void Rebased(Vector3 to, float turn)
        {
            at = to;
            yaw = turn;
            body.Read(shown, at, yaw, 0);
            now.Take(shown);
        }

        void Stand()
        {
            body.Stands();
            body.Solid(!Self);
            Moved(at);

            if (Self)
            {
                Wanderer.Instance.Carried = does == Does.Feat ? at : (Vector3?)null;
            }

            goes = push = Vector3.zero;
        }

        void FixedUpdate()
        {
            if (!here || body == null || !body.Fallen)
            {
                return;
            }

            var middle = body.Middle;
            var face = LivingField.Stands(middle.x, middle.z);

            if (float.IsNaN(face))
            {
                return;
            }

            if (middle.y < face && wet < 1)
            {
                wet = 1;
                soot *= 0.4f;
                alight = 0;
            }

            // The water bears him and holds him back.
            var step = Time.fixedDeltaTime;
            body.Each((where, speed) =>
            {
                var under = Mathf.Clamp01((face - where.y) / 0.16f);

                return under <= 0 ? Vector3.zero : Vector3.up * (-Physics.gravity.y * 1.06f * under * step) - speed * Mathf.Min(0.5f, 3.2f * under * step);
            });
        }

        // ------------------------------------------------------------------ What is done to him

        /// <summary>Something that flies or falls has struck one of his limbs.</summary>
        void Struck(Collision hit, Rigidbody limb)
        {
            if (!here || hit.rigidbody == null)
            {
                return;
            }

            var speed = hit.relativeVelocity;
            var heavy = hit.rigidbody.mass * speed.magnitude;

            if (body.Fallen || Self && since < 0.5f || speed.magnitude < 2.4f || heavy < 60)
            {
                return;
            }

            // Its weight against his.
            var share = hit.rigidbody.mass / (hit.rigidbody.mass + 70);
            Thrown(Vector3.ClampMagnitude(speed * share * 1.2f, 14), limb.position, 1, 3);
        }

        void Feel(Impact force)
        {
            if (!here || splashes || force.Power <= 0)
            {
                return;
            }

            // The place of him that is nearest to where it strikes.
            var from = LivingField.From(force.At);
            var mine = body.Fallen ? body.Middle : new Vector3(at.x, Mathf.Clamp(from.y, at.y + 0.1f, at.y + 1.7f), at.z);
            var way = LivingField.From(force.Dir);

            if (force.Flies > 0)
            {
                if (!force.Passes(LivingField.To(mine)))
                {
                    return;
                }

                from = LivingField.From(force.Edged(LivingField.To(mine)));
            }

            var off = mine - from;
            var far = Mathf.Max(0, off.magnitude - 0.26f);
            var strong = Mathf.Sqrt(force.Power);
            var away = Vector3.ProjectOnPlane(off, Vector3.up);
            away = away.sqrMagnitude > 0.01f ? away.normalized : -(Quaternion.Euler(0, yaw, 0) * Vector3.forward);

            // What one throws oneself goes out from one's own hand.
            if (Self && since < 0.7f && force.Kind != ImpactKind.Blast && force.Kind != ImpactKind.Lightning && Vector3.Dot(off, way) < 0.8f)
            {
                return;
            }

            switch (force.Kind)
            {
                case ImpactKind.Blow:
                case ImpactKind.Cut:
                case ImpactKind.Weight:
                    if (far < force.Radius + 0.15f)
                    {
                        var speed = Mathf.Clamp(strong * (force.Kind == ImpactKind.Cut ? 1.1f : 2.4f), 1.2f, 15);
                        Thrown((way.y < -0.6f ? away * 0.6f : way) * speed + Vector3.up * speed * 0.22f, from, 1.2f, 3);
                    }

                    break;
                case ImpactKind.Blast:
                {
                    var reach = force.Radius * 2.4f + 1;

                    if (far < reach)
                    {
                        var near = 1 - far / reach;
                        var speed = Mathf.Clamp(strong * 3.4f * near, 0, 21);
                        soot = Mathf.Clamp01(soot + near * 0.55f);

                        if (speed > 1.6f)
                        {
                            Thrown((away + Vector3.up * 0.75f).normalized * speed, from, 2.4f, 6);
                        }
                    }

                    break;
                }
                case ImpactKind.Lightning:
                    if (far < force.Radius + 1.2f)
                    {
                        soot = Mathf.Clamp01(soot + 0.6f);
                        Thrown(away * 4 + Vector3.up * 3.5f, from, 1, 14);
                        Shots.Burst(mine, 26, 7, new Color(0.8f, 0.9f, 1));
                    }

                    break;
                case ImpactKind.Fire:
                    if (far < force.Radius + 0.2f && wet < 0.75f)
                    {
                        alight = Mathf.Max(alight, 2.2f + Mathf.Min(3, strong));
                        frost = Mathf.Max(0, frost - 0.5f);
                    }
                    else if (far < force.Radius + 0.2f)
                    {
                        wet = Mathf.Max(0, wet - 0.35f);
                    }

                    break;
                case ImpactKind.Cold:
                    if (far < force.Radius * 1.15f + 0.2f)
                    {
                        alight = 0;
                        frost = Mathf.Clamp01(frost + 0.28f * strong + 0.3f * wet);

                        if (frost > 0.97f && !body.Fallen && stiff <= 0 && does != Does.Feat)
                        {
                            stiff = 3.2f;
                        }
                        else if (stiff <= 0 && !body.Fallen && asked == null && does == Does.Goes && !Self)
                        {
                            asked = Feats.Cold;
                        }
                    }

                    break;
                case ImpactKind.Water:
                    if (far < force.Radius + 0.5f)
                    {
                        Drenched();
                        var speed = strong * 1.7f;

                        if (speed > 3.4f && way.y > -0.8f)
                        {
                            Thrown(way * speed + Vector3.up * 0.8f, from, 1.6f, 2);
                        }
                        else
                        {
                            push += Vector3.ProjectOnPlane(way, Vector3.up) * speed * 0.6f;
                        }
                    }

                    break;
                case ImpactKind.Wind:
                {
                    var along = Vector3.Dot(off, way);
                    var aside = (off - way * along).magnitude;

                    if (aside < force.Radius * 1.25f + 0.3f && along > -force.Radius - 1 && along < force.Radius * 5 + 4)
                    {
                        var speed = strong * 2.1f * Mathf.Lerp(1, 0.5f, aside / (force.Radius * 1.25f + 0.3f));
                        alight = speed > 3 ? 0 : alight;

                        if (speed > 5 || body.Fallen)
                        {
                            Thrown(way * speed + Vector3.up * speed * 0.3f, mine - way, 2, 3);
                        }
                        else
                        {
                            push += Vector3.ProjectOnPlane(way, Vector3.up) * speed;
                        }
                    }

                    break;
                }
            }
        }

        void Drenched()
        {
            wet = 1;
            soot *= 0.35f;
            alight = 0;
            frost = Mathf.Max(0, frost - 0.25f);
        }

        void Cracks()
        {
            frost = 0.55f;
            Sound.AudioDirector.Play("ice_crack", at, 0.6f, 0.15f);

            for (var i = 0; i < 40; i++)
            {
                var from = body.Place((Bone)Random.Range(0, Frame_)) + Random.insideUnitSphere * 0.10f;
                Shots.Bit(from, Random.insideUnitSphere * 1.8f + Vector3.up * 0.8f, Random.Range(0.02f, 0.06f), Random.Range(0.7f, 1.4f), new Color(0.86f, 0.94f, 1));
            }

            asked = Self ? asked : Feats.Cold;
        }

        const int Frame_ = Core.Mannequin.Frame.Count;

        /// <summary>He dries, thaws, burns out; rain wets him, snow lies on him, flames climb over him.</summary>
        void Weathers(float dt)
        {
            var roof = Hollows.In(at + Vector3.up);
            var sky = Atmosphere.Sky;
            var rains = !roof && (sky == Core.Sky.Rain || sky == Core.Sky.Storm);
            var snows = !roof && sky == Core.Sky.Snow;
            var (warmth, _) = Seasons.At(Seasons.SpotAt(at));

            if (does == Does.Swims)
            {
                Drenched();
            }

            wet = rains ? Mathf.MoveTowards(wet, 0.8f, dt / 9) : Mathf.MoveTowards(wet, 0, dt / (warmth > 18 ? 28 : 55));
            frost = snows ? Mathf.MoveTowards(frost, 0.42f, dt / 40) : stiff > 0 ? frost : Mathf.MoveTowards(frost, 0, dt / (warmth > 3 ? 16 : 120));
            soot = Mathf.MoveTowards(soot, 0, dt / (rains ? 14 : 110));
            // Wet, he drips.
            drips -= dt;

            if (wet > 0.35f && drips < 0 && does != Does.Swims && !Depths.Under)
            {
                drips = Random.Range(0.04f, 0.16f) / wet;
                var from = body.Place((Bone)Random.Range(0, Frame_));
                Shots.Droplet(from, Vector3.down * 0.6f + goes * 0.5f, Random.Range(0.010f, 0.020f), 0.7f);
            }

            if (alight <= 0)
            {
                glow.enabled = false;

                return;
            }

            // He rolls it out on the ground, and the wind of his running fans it.
            alight -= dt * (body.Fallen ? 1.6f : 1) * (rains ? 2.5f : 1);
            soot = Mathf.Min(1, soot + dt * 0.30f);
            frost = 0;
            glow.enabled = true;
            glow.intensity = (2.1f + 0.7f * Mathf.PerlinNoise(Time.time * 9, 3)) * Mathf.Clamp01(alight);
            glow.transform.position = body.Fallen ? body.Middle + Vector3.up * 0.5f : at + Vector3.up * 1.2f;
            flame -= dt;

            while (flame < 0)
            {
                flame += 0.022f;
                var bone = (Bone)Random.Range(0, Frame_);
                var from = body.Place(bone) + Random.insideUnitSphere * 0.09f;
                Shots.Tongue(from, Vector3.up * Random.Range(0.5f, 1.3f) + goes * 0.7f, Random.Range(0.16f, 0.36f) * Mathf.Clamp01(alight + 0.3f), Random.Range(0.28f, 0.50f));
            }

            if (!Self && !body.Fallen && does == Does.Goes && asked == null && feat != Feats.Fire)
            {
                asked = Feats.Fire;
            }
        }
    }
}
