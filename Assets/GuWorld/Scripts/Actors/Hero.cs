using System.Collections;
using System.Collections.Generic;
using GuWorld.Core;
using GuWorld.Fx;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GuWorld.Actors
{
    /// <summary>
    /// The hero in the world: walks where the keys say (relative to the camera), strikes with
    /// the palm in a combo of three, rolls out of blows, and casts the Gu in the slots. What a
    /// blow or a cast is worth is the Session's business; here it is given a shape.
    /// </summary>
    public partial class Hero : Actor
    {
        public const float RunSpeed = 5.4f;
        public const float SprintSpeed = 7.8f;

        enum Mode { Free, Striking, Casting, Rolling, Dashing, Hurt, Dead, Sitting, Climbing, Hanging, Mantling, WallRunning, Finishing, Kicking }

        Mode mode;
        float modeTime;
        int combo;
        bool comboQueued, struck;
        float sinceStrike = 9;
        Vector3 rollDirection;
        float invulnerable;
        float absorbWait;
        float noteWait;
        string place;
        float placeWait;
        public Enemy Target { get; private set; }
        Session Session => Game.Session;

        public override bool Alive => mode != Mode.Dead;
        /// <summary>The hero is moving under their own legs (the rules: a wound bleeds more).</summary>
        public bool Moving { get; private set; }
        public bool Rolling => mode == Mode.Rolling;
        public bool Airborne => !Grounded && transform.position.y - Game.Ground(transform.position).y > 0.45f;
        public bool Sprinting { get; private set; }
        public bool Sitting => mode == Mode.Sitting;
        /// <summary>On a tree's bark, hand over hand.</summary>
        public bool Climbing => mode == Mode.Climbing;
        /// <summary>What last hurt the hero (a beast's name, a fall), for the page when they fall; null if not known.</summary>
        public string Bane { get; private set; }
        /// <summary>Seconds since the hero last struck or was struck (the HUD and the camera ease after a fight).</summary>
        public float SinceFight { get; private set; } = 99;

        public static Hero Spawn(Vector3 at, float yaw)
        {
            var root = new GameObject("Hero");
            root.transform.position = Game.Ground(at) + Vector3.up * 0.1f;
            root.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var hero = root.AddComponent<Hero>();
            hero.IsHero = true;
            hero.MakeBody(0.32f, 1.74f);
            hero.MakeModel();

            return hero;
        }

        /// <summary>The body seen, or only its shadow (the first-person view: no head in the eyes, no clothes through the lens).</summary>
        public void ShowBody(bool seen)
        {
            if (model == null)
            {
                return;
            }

            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = seen ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
        }

        /// <summary>The hero's height against a middling one's (the look chosen at a new game): the model's scale, the camera's eyes.</summary>
        public float Stature => Appearances.Stature(Session?.State.Appearance?.Height ?? 1);

        /// <summary>Which model the hero wears now: the full one (626 000 triangles) or the game's (70 000).</summary>
        public bool FullModel { get; private set; }

        /// <summary>The model for the quality chosen (the full 626 000-triangle one on high), in the hero's look. Again when the settings change it.</summary>
        public void MakeModel()
        {
            if (model != null)
            {
                Destroy(model.gameObject);
            }

            FullModel = Quality.FullHero;
            model = Models.Human(transform, "hero", true, FullModel, out rig).transform;
            // Still at rest: the look's skin, robe and hair go on before the first pose.
            HeroLook.Apply(model, Session?.State.Appearance, rig != null && rig.Mirrored);
            model.localScale = Vector3.one * Appearances.ModelScale * Stature;
            rig?.Play("idle", 0);
            springs = Quality.Level >= 1 ? new SpringBones(model) : null;

            // Made again while seen through the hero's own eyes: only its shadow.
            if (Game.Rig != null && Game.Rig.Eyes)
            {
                ShowBody(false);
            }
        }

        void SetMode(Mode next)
        {
            // Off a ledge or out of a move over an edge some other way (a blow, death): the body back in the world, clear of the wall.
            if ((mode == Mode.Hanging || mode == Mode.Mantling) && next != Mode.Hanging && next != Mode.Mantling && body != null && !body.enabled)
            {
                if (mode == Mode.Hanging)
                {
                    transform.position += hangOut * Mathf.Max(0, Radius + 0.06f - Movement.HangOff);
                }

                body.enabled = true;
            }

            mode = next;
            modeTime = 0;
        }

        // ------------------------------------------------------------------ Every frame

        Vector3 lastSafe;
        bool hasSafe;
        float safeWait;

        void Update()
        {
            if (Game.Frozen || Session == null)
            {
                return;
            }

            var dt = Time.deltaTime;
            modeTime += dt;
            sinceStrike += dt;
            SinceFight += dt;
            invulnerable -= dt;
            noteWait -= dt;
            Sprinting = false;

            if (mode == Mode.Dead)
            {
                Walk(Vector3.zero, dt);
                return;
            }

            // A net under the world and the rooms: lost through a hole, the hero is put back where they last stood firm.
            safeWait -= dt;

            if (safeWait <= 0)
            {
                safeWait = 0.5f;

                if (Physics.Raycast(transform.position + Vector3.up * 0.4f, Vector3.down, 0.9f, ~0, QueryTriggerInteraction.Ignore))
                {
                    lastSafe = transform.position;
                    hasSafe = true;
                }
                else if (hasSafe && transform.position.y < lastSafe.y - 100)
                {
                    Teleport(lastSafe + Vector3.up * 0.3f);
                    fallSpeed = 0;
                    Game.Say("Земля вернула тебя на место");
                }
            }

            // On the big world, the ground under the hero may not be there yet: they wait for it, without falling.
            if (!World.Ground.Ready(transform.position))
            {
                fallSpeed = 0;
                Session.Tick(dt);
                return;
            }

            if (Target != null && (!Target.Alive || FlatDistance(Target.transform.position) > 34))
            {
                Target = null;
            }

            var free = !Game.Busy;

            if (free)
            {
                WatchPlace(dt);
            }

            // Stunned or frozen: the hero stands where they are.
            if (Session.Held && mode != Mode.Dead)
            {
                Walk(Vector3.zero, dt);
                Animate("hit", 0.1f);
                Session.Tick(dt);
                Moving = false;
                return;
            }

            Aura(dt);
            Session.Meditating = mode == Mode.Sitting;

            switch (mode)
            {
                case Mode.Sitting:
                    Walk(Vector3.zero, dt);
                    Animate("sit", 0.35f);

                    // Meditation ends with its key or a step.
                    if (free && (Bindings.Down("meditate") || Keys.Move.sqrMagnitude > 0.1f))
                    {
                        Sit(false);
                    }

                    break;
                case Mode.Free:
                    Free(dt, free);
                    break;
                case Mode.Climbing:
                    Climb(dt, free);
                    break;
                case Mode.Hanging:
                    Hang(dt, free);
                    break;
                case Mode.Mantling:
                    Mantle();
                    break;
                case Mode.WallRunning:
                    WallRun(dt, free);
                    break;
                case Mode.Finishing:
                    Finishing(dt);
                    break;
                case Mode.Kicking:
                    Kicking(dt);
                    break;
                case Mode.Striking:
                    Striking(dt, free);
                    break;
                case Mode.Casting:
                    Walk(Vector3.zero, dt);

                    if (modeTime > 0.42f)
                    {
                        SetMode(Mode.Free);
                    }

                    break;
                case Mode.Rolling:
                    var speed = Mathf.Lerp(10.5f, 4.5f, modeTime / 0.55f);
                    Walk(rollDirection * speed, dt);
                    Face(rollDirection, 1400, dt);

                    if (modeTime > 0.55f)
                    {
                        SetMode(Mode.Free);
                    }

                    break;
                case Mode.Dashing:
                    Walk(Vector3.zero, dt);
                    break;
                case Mode.Hurt:
                    Walk(Vector3.zero, dt);

                    if (modeTime > 0.26f)
                    {
                        SetMode(Mode.Free);
                    }

                    break;
            }

            TrackFall();
            Underfoot(dt);
            EyeFactor = Mathf.MoveTowards(EyeFactor, Movement.Eyes(Posture), 2.5f * dt);
            OutOfReach = treeHere != null && mode != Mode.Dead && transform.position.y - Game.Ground(transform.position).y >= Movement.OutOfReach;
            Session.Tick(dt, Sprinting);
        }

        float auraWait;
        float stepWait;

        /// <summary>A footstep now and then while running, by what is underfoot.</summary>
        void Steps(float dt)
        {
            if (!Grounded)
            {
                return;
            }

            stepWait -= dt * (Sprinting ? 1.35f : 1) * Session.SpeedFactor;

            if (stepWait > 0)
            {
                return;
            }

            // Crouched and crawling: slower steps, and quieter (ROADMAP 12.3).
            stepWait = Posture == Posture.Stand ? 0.36f : Posture == Posture.Crouch ? 0.46f : 0.6f;
            Sound.AudioDirector.Play(World.Ground.StepSound(transform.position), transform.position, (Sprinting ? 0.55f : 0.4f) * Movement.Steps(Posture), 0.1f);
        }

        /// <summary>A burning (or freezing) aura harms everything close, twice a second.</summary>
        void Aura(float dt)
        {
            if (!Session.AuraActive)
            {
                return;
            }

            auraWait -= dt;

            if (auraWait > 0)
            {
                return;
            }

            auraWait = 0.5f;
            var colour = Session.AuraStatus == StatusKind.Chill ? new Color(0.7f, 0.92f, 1f) : new Color(1f, 0.55f, 0.25f);
            Effects.Wave(transform.position, colour, Session.AuraRadius, 0.4f);

            foreach (var enemy in new System.Collections.Generic.List<Enemy>(Enemy.Living))
            {
                if (enemy.Alive && !enemy.Peaceful && FlatDistance(enemy.transform.position) <= Session.AuraRadius + enemy.Radius)
                {
                    enemy.TakeHit(Session.AuraDamage * 0.5f * Session.Stats.Power, false, transform.position, 0, Session.AuraStatus, Session.AuraStatusPower, 2);
                }
            }
        }

        SpringBones springs;

        void LateUpdate()
        {
            if (rig != null && !Game.Frozen)
            {
                rig.Tick(Time.deltaTime);
                springs?.Tick(Time.deltaTime, SpringBones.Wind);
            }
        }

        void Animate(string clip, float fade = 0.15f, float speed = 1, bool restart = false, float startAt = 0) => rig?.Play(clip, fade, restart, speed, startAt);

        /// <summary>A clip's length in seconds (or the given one if the rig has no such clip).</summary>
        float ClipLength(string clip, float otherwise) => rig != null && rig.Has(clip) ? rig.LengthOf(clip) : otherwise;

        Vector3 MoveWish()
        {
            var keys = Keys.Move;
            var camera = Game.Rig != null ? Game.Rig.transform : transform;
            var forward = camera.forward;
            forward.y = 0;
            forward.Normalize();
            var right = new Vector3(forward.z, 0, -forward.x);

            return forward * keys.y + right * keys.x;
        }

        /// <summary>Where blows and casts go: at the target if one is held, else where the camera looks.</summary>
        public Vector3 AimDirection()
        {
            if (Target != null)
            {
                var to = Target.transform.position - transform.position;
                to.y = 0;

                if (to.sqrMagnitude > 0.01f)
                {
                    return to.normalized;
                }
            }

            var forward = Game.Rig != null ? Game.Rig.transform.forward : transform.forward;
            forward.y = 0;

            return forward.sqrMagnitude > 0.001f ? forward.normalized : transform.forward;
        }

        void Free(float dt, bool free)
        {
            if (free)
            {
                Postures();
            }

            var wish = free ? MoveWish() : Vector3.zero;
            var moving = wish.sqrMagnitude > 0.01f;
            Moving = moving;
            // The guard (Ctrl held): slower, no sprint, a parry in its first instant. Crouched, its key stands the hero up first.
            var guardHeld = free && Grounded && Bindings.Held("guard");

            if (guardHeld && Posture != Posture.Stand && Bindings.Down("guard"))
            {
                Rise();
            }

            var guarding = guardHeld && Posture == Posture.Stand;
            guardSince = guarding ? (Guarding ? guardSince + dt : 0) : 0;
            Guarding = guarding;
            // Running hard stands a crouched hero up, if there is room.
            var hard = moving && free && !guarding && SprintWanted(moving);

            if (hard && Posture != Posture.Stand)
            {
                Rise(true);
            }

            Sprinting = hard && Posture == Posture.Stand && Session.Stamina > 1 && Grounded;
            // Cold and slowness drag, wind hastens; crouched and crawling, slower.
            var speed = (Sprinting ? SprintSpeed : RunSpeed) * Session.SpeedFactor * (guarding ? 0.45f : 1) * Movement.Speed(Posture);
            Walk(wish * speed, dt);
            var pace = moving ? speed * Mathf.Min(1, wish.magnitude) : 0;

            if (moving)
            {
                Face(wish, Posture == Posture.Crawl ? 360 : 720, dt);
                Steps(dt);
            }
            else if (Target != null && sinceStrike < 2)
            {
                Face(Target.transform.position - transform.position, 540, dt);
            }

            // In the air, a ledge within the hands' reach before the hero is caught (ROADMAP 12.3).
            if (free && !Grounded && Airborne && TryGrab(moving ? wish : transform.forward))
            {
                return;
            }

            if (!Grounded && Airborne)
            {
                Animate(fallSpeed > 0 ? "jump" : "fall", 0.12f);
            }
            else if (guarding)
            {
                Animate("guard", 0.08f, moving ? 1.6f : 1f);
            }
            else if (Posture == Posture.Crawl)
            {
                // Played as fast as the body goes over the ground; held still when it stops.
                Animate("crawl", 0.25f, pace / Movement.CrawlClipSpeed);
            }
            else if (Posture == Posture.Crouch)
            {
                if (moving)
                {
                    Animate("crouch_walk", 0.2f, pace / Movement.CrouchClipSpeed);
                }
                else
                {
                    Animate("crouch", 0.25f);
                }
            }
            else if (moving)
            {
                Animate("run", 0.15f, Sprinting ? 1.35f : 1f);
            }
            else
            {
                Animate(sinceStrike < 2.5f ? "guard" : "idle", 0.25f);
            }

            if (!free)
            {
                return;
            }

            // Jump: crouched, it stands the hero up; at a tree's bark, they take hold and climb; at a wall's edge, over
            // it or up onto it; running at a high wall, up it (ROADMAP 12.3, 12.6); else a jump.
            if (Bindings.Down("jump"))
            {
                if (Posture != Posture.Stand)
                {
                    Rise();
                    return;
                }

                var ahead = moving ? wish.normalized : transform.forward;

                if (TryClimb(ahead))
                {
                    return;
                }

                if (Grounded && TryLedge(ahead))
                {
                    return;
                }

                if (Grounded)
                {
                    fallSpeed = 7.2f;
                    Animate("jump", 0.08f, 1, true);
                }
            }

            if (Bindings.Down("roll") && Grounded)
            {
                TryRoll(wish);
                return;
            }

            if (Bindings.Down("strike") && Grounded && !guarding)
            {
                // A blow is struck standing: at a beast left open, the finishing blow; running, a kick in a leap (ROADMAP 13).
                if (Rise())
                {
                    var open = OpenFoe();

                    if (open != null)
                    {
                        BeginFinisher(open);
                    }
                    else if (!(Sprinting && moving && TryKick(wish)))
                    {
                        BeginStrike(0);
                    }
                }

                return;
            }

            if (Prefs.TargetHold)
            {
                // Held: a target while the key is down, none when it is let go.
                var held = Bindings.Held("target");

                if (held && Target == null)
                {
                    PickTarget();
                }
                else if (!held && Target != null)
                {
                    Target = null;
                }
            }
            else if (Bindings.Down("target"))
            {
                PickTarget();
            }

            if (Bindings.Down("slot1")) { TryCast(0); }
            else if (Bindings.Down("slot2")) { TryCast(1); }
            else if (Bindings.Down("slot3")) { TryCast(2); }
            else if (Bindings.Down("slot4")) { TryCast(3); }
            // The fourth and fifth ranks open two more slots.
            else if (Bindings.Down("slot5")) { TryCast(4); }
            else if (Bindings.Down("slot6")) { TryCast(5); }
            // A killer move of the Gu slotted together.
            else if (Bindings.Down("move")) { TryKillerMove(); }
            // The next killer move ready.
            else if (Bindings.Down("next_move")) { NextKillerMove(); }

            if (Bindings.Down("meditate"))
            {
                if (Game.Fighting)
                {
                    Note("Не время садиться: враг рядом");
                }
                else
                {
                    Sit(true);
                    Note("Медитация: эссенция течёт вчетверо быстрее, раны заживают вдвое быстрее");
                }
            }

            if (Bindings.Down("heal"))
            {
                if (Session.UseConsumable("heal_pill"))
                {
                    Effects.Aura(transform, new Color(0.95f, 0.55f, 0.45f), 0.8f);
                }
                else
                {
                    Note(Session.Count("heal_pill") > 0 ? "Здоровье полное" : "Пилюль заживления нет");
                }
            }

            absorbWait -= dt;

            if (Bindings.Held("absorb") && absorbWait <= 0)
            {
                absorbWait = 0.45f;

                if (Session.AbsorbStone())
                {
                    Effects.Aura(transform, new Color(0.5f, 0.88f, 0.78f), 0.5f, 1.6f);
                }
                else if (Bindings.Down("absorb"))
                {
                    Note(Session.State.Stones > 0 ? "Апертура полна" : "Первобытных камней нет");
                }
            }

            if (Bindings.Down("use"))
            {
                Game.Interact();
            }
        }

        // ------------------------------------------------------------------ Climbing

        Vector3 climbNormal;

        /// <summary>The bark of a tree along a ray (a tree's solid: trunk, roots, limbs), if it is within reach.</summary>
        static bool Bark(Vector3 from, Vector3 direction, float reach, out RaycastHit hit)
        {
            return Physics.Raycast(from, direction, out hit, reach, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<World.TreeSolid>() != null;
        }

        /// <summary>Takes hold of a tree's bark in front of the hero, if there is any steep enough to need climbing.</summary>
        bool TryClimb(Vector3 toward)
        {
            toward.y = 0;

            if (toward.sqrMagnitude < 0.001f)
            {
                return false;
            }

            toward.Normalize();
            var chest = transform.position + Vector3.up * 1.0f;

            if (!Bark(chest, toward, Radius + 0.9f, out var hit) || hit.normal.y > 0.7f)
            {
                return false;
            }

            climbNormal = hit.normal;
            fallSpeed = 0;
            SetMode(Mode.Climbing);
            Moving = false;
            Guarding = false;
            treeHere = hit.collider.GetComponentInParent<World.TreeSolid>();
            Session.SetFlag("climbed");

            return true;
        }

        /// <summary>
        /// Climbing: the hero keeps to the bark before them — up and down by forward and back, round
        /// the trunk by left and right — until they come over onto something to stand on (a limb's
        /// back, the top of a root), step down to the ground, or jump off.
        /// </summary>
        void Climb(float dt, bool free)
        {
            var keys = free ? Keys.Move : Vector2.zero;
            var chest = transform.position + Vector3.up * 1.0f;

            if (!Bark(chest + climbNormal * 0.5f, -climbNormal, 1.7f, out var hit))
            {
                // Nothing before the chest: over the edge of a limb or the top of a stump. Up onto it, if it is there.
                var over = chest - climbNormal * 0.7f + Vector3.up * 1.2f;

                if (Bark(over, Vector3.down, 2.6f, out var top) && top.normal.y > 0.5f)
                {
                    // No room for the pull up's path (another limb in the way): onto it as before.
                    if (!ClimbOnto(top.point))
                    {
                        Teleport(top.point + Vector3.up * 0.06f);
                        SetMode(Mode.Free);
                    }

                    return;
                }

                SetMode(Mode.Free);

                return;
            }

            climbNormal = Vector3.Slerp(climbNormal, hit.normal, Mathf.Min(1, 12 * dt)).normalized;
            treeHere = hit.collider.GetComponentInParent<World.TreeSolid>();

            // The bark has turned underfoot into something to stand on.
            if (hit.normal.y > 0.74f)
            {
                if (!ClimbOnto(hit.point))
                {
                    Teleport(hit.point + Vector3.up * 0.06f);
                    SetMode(Mode.Free);
                }

                return;
            }

            var up = Vector3.up - climbNormal * Vector3.Dot(Vector3.up, climbNormal);
            up = up.sqrMagnitude < 0.01f ? transform.forward : up.normalized;
            var right = Vector3.Cross(Vector3.up, -climbNormal);
            right = right.sqrMagnitude < 0.01f ? transform.right : right.normalized;
            var fast = SprintWanted(keys.sqrMagnitude > 0.01f) && Session.Stamina > 1;
            Sprinting = false;
            var speed = (fast ? Movement.ScrambleSpeed : Movement.ClimbSpeed) * Session.SpeedFactor;

            // The arms tire (ROADMAP 12.6): the stamina goes by the second, and when it is spent the hands let go.
            if (!Session.Climb(dt, keys.sqrMagnitude > 0.01f, fast))
            {
                Note("Руки разжались");
                letGo = Time.time;
                SetMode(Mode.Free);

                return;
            }
            var move = (up * keys.y + right * keys.x) * speed;
            // Held a hand's breadth off the bark.
            var hold = hit.point + climbNormal * (Radius + 0.1f) - chest;
            fallSpeed = 0;

            if (body != null && body.enabled)
            {
                body.Move(move * dt + hold * Mathf.Min(1, 10 * dt));
            }

            Face(-climbNormal, 540, dt);
            Moving = keys.sqrMagnitude > 0.01f;
            Animate("climb", 0.15f, Moving ? (fast ? 1.6f : 1.1f) : 0f);

            // Down to the ground: let go.
            if (keys.y < -0.1f && transform.position.y - Game.Ground(transform.position).y < 0.3f)
            {
                SetMode(Mode.Free);

                return;
            }

            // A jump pushes off the bark.
            if (free && Bindings.Down("jump") && modeTime > 0.25f)
            {
                if (body != null && body.enabled)
                {
                    body.Move(climbNormal * 0.7f);
                }

                fallSpeed = 6.5f;
                Face(climbNormal, 100000, 1);
                Animate("jump", 0.08f, 1, true);
                SetMode(Mode.Free);
            }
        }

        void Note(string line)
        {
            if (noteWait <= 0)
            {
                noteWait = 1.2f;
                Game.Say(line);
            }
        }

        void TryRoll(Vector3 wish)
        {
            if (!Session.Roll())
            {
                Note("Нет сил на перекат");
                return;
            }

            rollDirection = wish.sqrMagnitude > 0.01f ? wish.normalized : transform.forward;
            invulnerable = 0.36f;
            SetMode(Mode.Rolling);
            Animate("roll", 0.06f, 1.1f, true);
            Sound.AudioDirector.Play("roll", transform.position, 0.6f);
        }

        // ------------------------------------------------------------------ The palm

        static readonly float[] StrikeLength = { 0.42f, 0.42f, 0.62f };
        static readonly float[] StrikeAt = { 0.4f, 0.4f, 0.46f };

        void BeginStrike(int step)
        {
            combo = step;
            comboQueued = false;
            struck = false;
            SetMode(Mode.Striking);
            Animate("attack" + (step + 1), 0.07f, 1, true);

            // A strike turns to its mark: the held target, or the nearest enemy roughly ahead.
            var mark = Target != null ? Target : Nearest(4.5f, 100);

            if (mark != null)
            {
                var to = mark.transform.position - transform.position;
                to.y = 0;
                transform.rotation = Quaternion.LookRotation(to.sqrMagnitude > 0.01f ? to : transform.forward);
            }
            else
            {
                transform.rotation = Quaternion.LookRotation(AimDirection());
            }
        }

        void Striking(float dt, bool free)
        {
            var length = StrikeLength[combo];
            var t = modeTime / length;

            // A short step into the blow, stopping at arm's length from whoever is ahead.
            var ahead = Nearest(1.5f, 60);
            Walk(t > 0.15f && t < StrikeAt[combo] + 0.1f && ahead == null ? transform.forward * (combo == 2 ? 4.2f : 2.6f) : Vector3.zero, dt);

            if (free && Bindings.Down("strike"))
            {
                comboQueued = true;
            }

            if (free && Bindings.Down("roll") && t > StrikeAt[combo])
            {
                TryRoll(MoveWish());
                return;
            }

            if (!struck && t >= StrikeAt[combo])
            {
                struck = true;
                sinceStrike = 0;
                Land();
            }

            if (t >= 0.72f && comboQueued && combo < 2)
            {
                BeginStrike(combo + 1);
                return;
            }

            if (t >= 1)
            {
                SetMode(Mode.Free);
            }
        }

        void Land()
        {
            var reach = combo == 2 ? 2.9f : 2.3f;
            var arc = combo == 2 ? 80 : 62;
            var hit = false;
            var origin = transform.position;

            foreach (var enemy in new List<Enemy>(Enemy.Living))
            {
                var to = enemy.transform.position - origin;
                to.y = 0;

                if (to.magnitude > reach + enemy.Radius || (to.magnitude > 0.6f && Vector3.Angle(transform.forward, to) > arc))
                {
                    continue;
                }

                var blow = Session.MeleeHit(combo, enemy.Def);
                var zone = ZoneOn(enemy);
                enemy.TakeHit(blow.Damage * HitZones.Damage(zone), blow.Critical || HitZones.Critical(zone), origin, combo == 2 ? 1.1f : 0.35f);
                Landed(enemy, zone);
                Effects.Burst(enemy.Centre - to.normalized * enemy.Radius, new Color(1f, 0.95f, 0.8f), combo == 2 ? 1.8f : 1.1f, 0.18f);
                hit = true;
            }

            // No beast in reach: a trunk, a rock or a wall before the palm answers to it by what it is made of.
            if (!hit && Physics.Raycast(origin + Vector3.up * 1.1f, transform.forward, out var solid, reach * 0.75f, ~0, QueryTriggerInteraction.Ignore) && solid.collider.GetComponentInParent<Actor>() == null && solid.normal.y < 0.6f)
            {
                var name = solid.collider.gameObject.name.ToLowerInvariant();
                var stone = solid.collider.GetComponentInParent<World.TreeSolid>() == null && (name.Contains("boulder") || name.Contains("rock") || name.Contains("stone") || name.Contains("wall") || name.Contains("cliff"));
                Sound.AudioDirector.Play(stone ? "hit_stone" : "hit_wood", solid.point, combo == 2 ? 1 : 0.75f, 0.1f);
                Effects.Burst(solid.point + solid.normal * 0.05f, stone ? new Color(0.75f, 0.72f, 0.66f, 0.6f) : new Color(0.55f, 0.42f, 0.28f, 0.6f), combo == 2 ? 0.9f : 0.6f, 0.2f);
                Game.Shake(combo == 2 ? 0.1f : 0.05f);
                Game.HitStop(0.03f);
                // The trunk or the stone takes the blow itself: bark splits, a stone rolls, cracks (the living world).
                World.LivingField.Strike(new Core.Living.Impact(Core.Living.ImpactKind.Blow, Session.Stats.Melee * HeroStats.ComboDamage[Mathf.Clamp(combo, 0, 2)] / Core.Living.Impact.DamagePerPower,
                    World.LivingField.To(solid.point), World.LivingField.To(transform.forward), 0.35f), false);
            }
            else
            {
                Sound.AudioDirector.Play(hit ? (combo == 2 ? "palm_heavy" : "palm") : "whoosh", transform.position + transform.forward, hit ? 1 : 0.5f);
            }

            if (hit)
            {
                SinceFight = 0;
                Game.Shake(combo == 2 ? 0.22f : 0.08f);
                // A blink of stillness: longer for the third, heavy blow.
                Game.HitStop(combo == 2 ? 0.065f : 0.04f);
            }

            if (combo == 2)
            {
                Effects.Wave(origin + transform.forward * 1.2f, new Color(1f, 0.95f, 0.8f, 0.6f), 2.2f, 0.3f);
            }
        }

        Enemy Nearest(float within, float arc)
        {
            Enemy best = null;
            var bestDistance = within;

            foreach (var enemy in Enemy.Living)
            {
                if (enemy.Peaceful)
                {
                    continue;
                }

                var to = enemy.transform.position - transform.position;
                to.y = 0;
                var distance = to.magnitude - enemy.Radius;

                if (distance < bestDistance && (distance < 0.5f || Vector3.Angle(transform.forward, to) <= arc))
                {
                    best = enemy;
                    bestDistance = distance;
                }
            }

            return best;
        }

        void PickTarget()
        {
            if (Target != null)
            {
                Target = null;
                return;
            }

            var look = Game.Rig != null ? Game.Rig.transform.forward : transform.forward;
            look.y = 0;
            Enemy best = null;
            var bestScore = float.MaxValue;

            foreach (var enemy in Enemy.Living)
            {
                if (enemy.Def.Mind == EnemyMind.Still || enemy.Peaceful)
                {
                    continue;
                }

                var to = enemy.transform.position - transform.position;
                to.y = 0;
                var angle = Vector3.Angle(look, to);

                if (to.magnitude < 28 && angle < 70)
                {
                    var score = to.magnitude + angle * 0.25f;

                    if (score < bestScore)
                    {
                        best = enemy;
                        bestScore = score;
                    }
                }
            }

            Target = best;
        }

        // ------------------------------------------------------------------ The Gu

        void TryCast(int slot)
        {
            // Gu are cast standing, if there is room for it (crawling under a log, they are cast as the hero lies).
            Rise(true);
            var why = Session.WhyNot(slot);

            if (why != null)
            {
                if (slot < Session.Stats.ActiveSlots)
                {
                    Note(why);
                }

                return;
            }

            var cast = Session.CastSlot(slot);

            if (cast != null)
            {
                Perform(cast);
            }
        }

        void NextKillerMove()
        {
            var next = Session.NextMove();
            Note(next != null ? $"Приём: {next.Name}" : "Нет готовых приёмов: постигайте их в окне приёмов (U)");
        }

        /// <summary>
        /// The killer move on V (X: the next one ready). Cast like a Gu's skill, but louder and
        /// brighter: the core Gu's sound and a gong over it, a ring of the move's colour, its name shown.
        /// </summary>
        void TryKillerMove()
        {
            Rise(true);
            var move = Session.SelectedMove();
            var why = Session.WhyNoMove(move);

            if (why != null)
            {
                Note(move == null && Session.State.Moves.Count == 0 ? "Вы не знаете убийственных приёмов" : why);

                return;
            }

            var cast = Session.CastMove(move);

            if (cast == null)
            {
                return;
            }

            Sound.AudioDirector.Play("killer_move", transform.position, 0.8f);
            Effects.Wave(transform.position, Models.Rgb(move.Colour), 4.5f, 0.5f);
            Note(move.Name);
            Perform(cast);
        }

        /// <summary>What a cast does in the world: the sound, the animation, the shape of its skill.</summary>
        void Perform(Cast cast)
        {
            Sound.AudioDirector.Play(cast.Skill.Shape == SkillShape.Heal ? "heal" : cast.Skill.Shape == SkillShape.Buff ? "buff" : Core.Audio.Sounds.CastOf(cast.Def.Path), transform.position, 0.9f);

            sinceStrike = 0;
            SinceFight = 0;
            var aim = AimDirection();
            var colour = Models.Rgb(cast.Move != null ? cast.Move.Colour : cast.Def.Colour);
            var shape = cast.Skill.Shape;

            if (shape != SkillShape.Buff && shape != SkillShape.Heal && shape != SkillShape.Nova)
            {
                transform.rotation = Quaternion.LookRotation(aim);
            }

            switch (shape)
            {
                case SkillShape.Buff:
                case SkillShape.Heal:
                    Animate("channel", 0.08f, 1.5f, true);
                    Effects.Aura(transform, colour, shape == SkillShape.Heal ? cast.Skill.Duration : Mathf.Max(1, cast.Skill.Duration), 2.4f);
                    Effects.Wave(transform.position, colour, 2.5f, 0.4f);
                    SetMode(Mode.Casting);
                    modeTime = 0.2f;
                    break;
                case SkillShape.Dash:
                    StartCoroutine(DashThrough(cast, aim, colour));
                    break;
                case SkillShape.Blink:
                    StartCoroutine(BlinkTo(cast, aim, colour));
                    break;
                default:
                    Animate(shape == SkillShape.Nova ? "slam" : "cast", 0.06f, shape == SkillShape.Nova ? 2.2f : 1.3f, true);
                    SetMode(Mode.Casting);
                    StartCoroutine(Release(cast, aim, colour, shape == SkillShape.Nova ? 0.22f : 0.2f));
                    break;
            }
        }

        void Strike(Cast cast, Enemy enemy, float push = 0.4f)
        {
            if (enemy == null || !enemy.Alive)
            {
                return;
            }

            var blow = Session.SkillHit(cast, enemy.Def);
            var zone = ZoneOn(enemy);
            enemy.TakeHit(blow.Damage * HitZones.Damage(zone), blow.Critical || HitZones.Critical(zone), transform.position, push, cast.Skill.Status, cast.Skill.StatusPower, cast.Skill.StatusTime, blow.Affinity);
            Landed(enemy, zone);
            SinceFight = 0;
        }

        /// <summary>
        /// Where on a man the blow lands (ROADMAP 12.4): the height at which the camera's middle passes by them —
        /// aim the view at the head for a head blow. Beasts, bugs and blows not aimed at this one land on the body.
        /// </summary>
        HitZone ZoneOn(Enemy enemy)
        {
            var camera = Game.Rig != null ? Game.Rig.Camera : null;

            if (enemy == null || camera == null || !HitZones.Applies(enemy.Def.Body) || enemy.Height <= 0.1f)
            {
                return HitZone.Body;
            }

            var from = camera.transform.position;
            var way = camera.transform.forward;
            var flat = new Vector2(way.x, way.z);
            var to = new Vector2(enemy.transform.position.x - from.x, enemy.transform.position.z - from.z);

            if (flat.sqrMagnitude < 1e-4f)
            {
                return HitZone.Body;
            }

            // Along the view to the point nearest the man's upright line, and how far it passes from it.
            var t = Vector2.Dot(to, flat) / flat.sqrMagnitude;

            if (t <= 0)
            {
                return HitZone.Body;
            }

            var miss = (Flat2(from) + flat * t - Flat2(enemy.transform.position)).magnitude;

            if (miss > enemy.Radius * 1.6f + 0.3f)
            {
                return HitZone.Body;
            }

            var height = from.y + way.y * t - enemy.transform.position.y;

            return HitZones.Of(height / enemy.Height);
        }

        static Vector2 Flat2(Vector3 v) => new Vector2(v.x, v.z);

        /// <summary>What a head or a leg blow adds: the word over them, the legs slowed.</summary>
        void Landed(Enemy enemy, HitZone zone)
        {
            if (zone == HitZone.Head)
            {
                Game.Ui?.FloatWord(enemy.transform.position + Vector3.up * (enemy.Height + 0.7f), "В голову", UI.UiKit.GoldLit);
            }
            else if (zone == HitZone.Legs)
            {
                enemy.Hobble(HitZones.LegSlow, HitZones.LegSlowSeconds);
                Game.Ui?.FloatWord(enemy.transform.position + Vector3.up * (enemy.Height + 0.7f), "По ногам", UI.UiKit.Essence);
            }
        }

        Vector3 Hand => transform.position + Vector3.up * 1.25f + transform.forward * 0.7f;

        /// <summary>The spot a cast at a distance lands on: the held target, or as far as the skill reaches where the hero looks.</summary>
        Vector3 Spot(Cast cast, Vector3 aim)
        {
            if (Target != null && FlatDistance(Target.transform.position) <= cast.Range + 2)
            {
                return Target.transform.position;
            }

            var near = Nearest(cast.Range, 30);

            return near != null ? near.transform.position : Game.Ground(transform.position + aim * cast.Range * 0.7f);
        }

        IEnumerator Release(Cast cast, Vector3 aim, Color colour, float after)
        {
            yield return new WaitForSeconds(after);

            if (!Alive)
            {
                yield break;
            }

            var skill = cast.Skill;
            var moon = cast.Def.Path == GuPath.Moon || cast.Def.Path == GuPath.Blood;

            switch (skill.Shape)
            {
                case SkillShape.Projectile:
                    PathTrail.Next = cast.Def.Path;
                    Projectile.Launch(true, Hand, Lead(aim), skill.Speed, cast.Range, skill.Radius, colour, skill.Pierce, moon, actor => Strike(cast, actor as Enemy)).Carry(World.LivingField.Carried(cast, Hand, Lead(aim)));
                    Effects.Burst(Hand, colour, 1.2f, 0.15f);
                    break;

                case SkillShape.Fan:
                    for (var i = 0; i < skill.Count; i++)
                    {
                        var spread = (i - (skill.Count - 1) * 0.5f) * 11;
                        PathTrail.Next = cast.Def.Path;
                        var way = Quaternion.Euler(0, spread, 0) * Lead(aim);
                        Projectile.Launch(true, Hand, way, skill.Speed, cast.Range, skill.Radius, colour, skill.Pierce, moon, actor => Strike(cast, actor as Enemy)).Carry(World.LivingField.Carried(cast, Hand, way));
                    }

                    Effects.Burst(Hand, colour, 1.8f, 0.18f);
                    break;

                case SkillShape.Cone:
                    Effects.Wave(transform.position + aim * cast.Range * 0.5f, colour, cast.Range * 0.6f, 0.4f);
                    Effects.Burst(Hand + aim * 2, colour, 5, 0.35f);
                    World.LivingField.Breath(cast, transform.position, aim);

                    foreach (var enemy in new List<Enemy>(Enemy.Living))
                    {
                        var to = enemy.transform.position - transform.position;
                        to.y = 0;

                        if (to.magnitude <= cast.Range + enemy.Radius && Vector3.Angle(aim, to) <= skill.Radius)
                        {
                            Strike(cast, enemy);
                        }
                    }

                    break;

                case SkillShape.Nova:
                    Effects.Wave(transform.position, colour, skill.Radius, 0.4f);
                    Game.Shake(0.3f);
                    World.LivingField.Cast(cast, transform.position + Vector3.up * 0.2f, Vector3.down);

                    foreach (var enemy in new List<Enemy>(Enemy.Living))
                    {
                        if (FlatDistance(enemy.transform.position) <= skill.Radius + enemy.Radius)
                        {
                            Strike(cast, enemy, 1f);
                        }
                    }

                    break;

                case SkillShape.Chain:
                    Chain(cast, aim, colour);
                    break;

                case SkillShape.Pull:
                    Game.Run(Whirl(cast, Spot(cast, aim), colour));
                    break;

                case SkillShape.Storm:
                    Game.Run(Storm(cast, Spot(cast, aim), colour));
                    break;
            }
        }

        /// <summary>A bolt leaves level with the ground unless a target stands higher or lower.</summary>
        Vector3 Lead(Vector3 aim)
        {
            if (Target != null)
            {
                var to = Target.Centre - Hand;

                return to.sqrMagnitude > 0.01f ? to.normalized : aim;
            }

            return aim;
        }

        void Chain(Cast cast, Vector3 aim, Color colour)
        {
            var from = Hand;
            var struckSoFar = new List<Enemy>();
            var current = Target != null && FlatDistance(Target.transform.position) <= cast.Range ? Target : Nearest(cast.Range, 40);

            if (current == null)
            {
                Effects.Bolt(from, from + aim * cast.Range * 0.6f, colour);
                World.LivingField.Cast(cast, from + aim * cast.Range * 0.6f, aim, true, 0.6f);
                return;
            }

            for (var i = 0; i < cast.Skill.Count && current != null; i++)
            {
                Effects.Bolt(from, current.Centre, colour);
                World.LivingField.Cast(cast, current.transform.position + Vector3.up * 0.3f, current.Centre - from, true, 0.4f);
                Strike(cast, current);
                struckSoFar.Add(current);
                from = current.Centre;
                Enemy next = null;
                var best = cast.Skill.Radius;

                foreach (var enemy in Enemy.Living)
                {
                    var distance = (enemy.transform.position - current.transform.position).magnitude;

                    if (!struckSoFar.Contains(enemy) && distance < best)
                    {
                        next = enemy;
                        best = distance;
                    }
                }

                current = next;
            }
        }

        IEnumerator Whirl(Cast cast, Vector3 centre, Color colour)
        {
            var skill = cast.Skill;
            Effects.Wave(centre, colour, skill.Radius, 0.5f);
            World.LivingField.Cast(cast, Game.Ground(centre) + Vector3.up * 0.4f, Vector3.up, true, 0.6f);
            var mark = Models.GroundGlow("Whirl", null, new Color(colour.r, colour.g, colour.b, 0.5f), skill.Radius * 2, true);
            mark.transform.position = Game.Ground(centre) + Vector3.up * 0.1f;
            mark.AddComponent<Fx.Hover>().Spin = 300;
            var hit = false;

            for (var t = 0f; t < skill.Duration; t += Time.deltaTime)
            {
                foreach (var enemy in new List<Enemy>(Enemy.Living))
                {
                    if ((enemy.transform.position - centre).magnitude <= skill.Radius + enemy.Radius)
                    {
                        enemy.Drag(centre, 9, Time.deltaTime);

                        if (!hit)
                        {
                            Strike(cast, enemy, 0);
                        }
                    }
                }

                hit = true;
                yield return null;
            }

            Destroy(mark);
        }

        IEnumerator Storm(Cast cast, Vector3 centre, Color colour)
        {
            var skill = cast.Skill;
            var mark = Models.GroundGlow("Storm", null, new Color(colour.r, colour.g, colour.b, 0.6f), skill.Radius * 2, true);
            mark.transform.position = Game.Ground(centre) + Vector3.up * 0.1f;
            var gap = skill.Duration / Mathf.Max(1, skill.Count);

            for (var i = 0; i < skill.Count; i++)
            {
                var around = Random.insideUnitCircle * skill.Radius * 0.7f;
                var at = centre + new Vector3(around.x, 0, around.y);
                Enemy inside = null;

                foreach (var enemy in new List<Enemy>(Enemy.Living))
                {
                    if ((enemy.transform.position - centre).magnitude <= skill.Radius + enemy.Radius)
                    {
                        inside = inside ?? enemy;
                        Strike(cast, enemy, 0);
                    }
                }

                var falls = inside != null && i % 2 == 0 ? inside.transform.position : at;
                Effects.Pillar(falls, colour, 1.6f, 16, 0.3f);
                World.LivingField.Cast(cast, Game.Ground(falls) + Vector3.up * 0.1f, Vector3.down, true, 1.6f / Mathf.Sqrt(Mathf.Max(1, skill.Count)));
                Game.Shake(0.1f);
                yield return new WaitForSeconds(gap);
            }

            Destroy(mark);
        }

        IEnumerator DashThrough(Cast cast, Vector3 aim, Color colour)
        {
            SetMode(Mode.Dashing);
            invulnerable = 0.3f;
            Animate("run", 0.05f, 2.4f, true);
            var from = transform.position;
            var struckSoFar = new HashSet<Enemy>();
            var felt = from;
            const float seconds = 0.16f;

            for (var t = 0f; t < seconds; t += Time.deltaTime)
            {
                body.Move(aim * (cast.Range / seconds) * Time.deltaTime + Vector3.down * 0.05f);
                Effects.Burst(Centre, new Color(colour.r, colour.g, colour.b, 0.5f), 1.4f, 0.2f);

                if ((transform.position - felt).sqrMagnitude > 1.8f * 1.8f)
                {
                    felt = transform.position;
                    World.LivingField.Cast(cast, Centre + aim * 0.6f, aim, false, 0.5f);
                }

                foreach (var enemy in new List<Enemy>(Enemy.Living))
                {
                    if (!struckSoFar.Contains(enemy) && FlatDistance(enemy.transform.position) <= cast.Skill.Radius + enemy.Radius)
                    {
                        struckSoFar.Add(enemy);
                        Strike(cast, enemy);
                    }
                }

                yield return null;
            }

            Effects.Wave(from, colour, 2, 0.3f);
            SetMode(Mode.Free);
        }

        IEnumerator BlinkTo(Cast cast, Vector3 aim, Color colour)
        {
            SetMode(Mode.Dashing);
            invulnerable = 0.35f;
            var from = transform.position;
            Burst(cast, from, colour);
            var to = Target != null && FlatDistance(Target.transform.position) <= cast.Range + 3
                ? Target.transform.position - aim * (Target.Radius + 1.2f)
                : from + aim * cast.Range;

            // Not up a cliff or through a wall: the leap stops where the ground turns too steep or something solid stands.
            var path = to - from;
            path.y = 0;
            var reach = path.magnitude;

            if (Physics.SphereCast(from + Vector3.up, 0.3f, path.normalized, out var wall, reach, ~0, QueryTriggerInteraction.Ignore) && wall.collider.GetComponentInParent<Actor>() == null)
            {
                reach = Mathf.Max(0, wall.distance - 0.4f);
            }

            var last = Game.Ground(from).y;

            for (var gone = 1f; gone <= reach; gone += 1)
            {
                var here = Game.Ground(from + path.normalized * gone).y;

                if (Mathf.Abs(here - last) > 1.3f)
                {
                    reach = gone - 1;
                    break;
                }

                last = here;
            }

            to = from + path.normalized * reach;
            yield return new WaitForSeconds(0.08f);
            Teleport(Game.Ground(to) + Vector3.up * 0.1f);
            Effects.Bolt(from + Vector3.up, transform.position + Vector3.up, colour, 0.25f);
            Burst(cast, transform.position, colour);
            Game.Shake(0.25f);
            SetMode(Mode.Free);
        }

        void Burst(Cast cast, Vector3 at, Color colour)
        {
            Effects.Pillar(at, colour, 1.4f, 12, 0.3f);
            Effects.Wave(at, colour, cast.Skill.Radius, 0.35f);
            World.LivingField.Cast(cast, at + Vector3.up * 0.2f, Vector3.down, true, 0.6f);

            foreach (var enemy in new List<Enemy>(Enemy.Living))
            {
                if ((enemy.transform.position - at).magnitude <= cast.Skill.Radius + enemy.Radius)
                {
                    Strike(cast, enemy);
                }
            }
        }

        // ------------------------------------------------------------------ Being hit, dying, coming back

        /// <summary>A blow on the hero: what of it landed (0 if it was dodged, swallowed by the ward, or the hero is out of reach of blows).</summary>
        float dodgeShown = -9;

        /// <summary>The guard is up (Ctrl held).</summary>
        public bool Guarding { get; private set; }
        float guardSince;

        public float TakeHit(float raw, Vector3 from, Enemy attacker = null)
        {
            if (mode == Mode.Dead || invulnerable > 0 || Game.Busy)
            {
                // A blow that met a roll is shown, so the dodge is felt (ROADMAP 4: «неуязвимость видна»).
                if (invulnerable > 0 && mode == Mode.Rolling && Time.time - dodgeShown > 0.5f)
                {
                    dodgeShown = Time.time;
                    Game.Ui?.FloatWord(transform.position + Vector3.up * 2.1f, "Уклон", UI.UiKit.Moon);
                    Effects.Burst(Centre, new Color(0.7f, 0.85f, 1f, 0.6f), 1.6f, 0.25f);
                    Sound.AudioDirector.Play("whoosh", transform.position, 0.5f, 0.1f);
                }

                return 0;
            }

            // A raised guard: parried in its first instant, blocked after, broken from behind or when spent.
            if (Guarding)
            {
                var toward = from - transform.position;
                toward.y = 0;
                var facing = toward.sqrMagnitude < 0.01f || Vector3.Angle(transform.forward, toward) < 75;
                var guard = Session.Guard(raw, guardSince, facing);

                if (guard.Parried)
                {
                    Session.SetFlag("parried");
                    Sound.AudioDirector.Play("ward", transform.position, 0.9f);
                    Effects.Burst(Centre + transform.forward * 0.5f, new Color(1f, 0.95f, 0.7f), 1.2f, 0.25f);
                    Game.Ui?.Toast("Парировано");
                    attacker?.Parried();

                    return 0;
                }

                if (guard.Broken)
                {
                    Guarding = false;
                    Game.Ui?.Toast("Блок пробит");
                }
                else if (guard.Share < 1)
                {
                    Sound.AudioDirector.Play("block", transform.position, 0.8f);
                    Effects.Burst(Centre + transform.forward * 0.4f, new Color(0.85f, 0.9f, 1f), 0.8f, 0.15f);
                }

                raw *= guard.Share;
            }

            var damage = Session.TakeDamage(raw);
            SinceFight = 0;

            if (damage > 0)
            {
                // Who struck last (the «Вы пали» page names them).
                Bane = attacker != null ? attacker.Def.Name : null;
            }

            if (damage <= 0)
            {
                Effects.Aura(transform, Color.white, 0.4f, 2.6f);
                Sound.AudioDirector.Play("ward", transform.position, 0.8f);
                return 0;
            }

            Sound.AudioDirector.Play("hurt", transform.position, Mathf.Clamp(0.5f + damage / Session.Stats.MaxHealth * 3, 0.5f, 1));

            Game.Ui?.DamageNumber(transform.position + Vector3.up * 2, damage, false, true);
            Game.Ui?.Hurt();
            Game.Shake(Mathf.Clamp(damage / Session.Stats.MaxHealth * 2.5f, 0.1f, 0.6f));
            Effects.Burst(Centre, new Color(1, 0.3f, 0.25f), 1.4f, 0.2f);

            if (Session.Dead)
            {
                Die();
                return damage;
            }

            // A heavy blow breaks what the hero was doing; a light one does not, so a pack cannot lock them down.
            if (!Session.Unstoppable && damage > Session.Stats.MaxHealth * 0.1f && (mode == Mode.Free || mode == Mode.Striking || mode == Mode.Sitting))
            {
                SetMode(Mode.Hurt);
                Animate("hit", 0.05f, 1, true);
                var away = transform.position - from;
                away.y = 0;
                body.Move(away.normalized * 0.4f);
            }

            return damage;
        }

        void Die()
        {
            StopAllCoroutines();
            SetMode(Mode.Dead);
            Target = null;
            Animate("death", 0.1f, 1, true);
            Sound.AudioDirector.Play("death", null, 1, 0);
            Game.HeroDied();
        }

        public void Revive(Vector3 at)
        {
            StopAllCoroutines();
            Teleport(Game.Ground(at) + Vector3.up * 0.1f);
            SetMode(Mode.Free);
            Stand();
            invulnerable = 2;
            Animate("idle", 0, 1, true);
        }

        bool sprintOn;

        /// <summary>Whether the hero wants to run hard: the key held, or (the toggle setting) turned on until they stop or tire.</summary>
        bool SprintWanted(bool moving)
        {
            if (!Prefs.SprintToggle)
            {
                return Bindings.Held("sprint");
            }

            if (Bindings.Down("sprint"))
            {
                sprintOn = !sprintOn;
            }

            if (!moving || Session.Stamina <= 1)
            {
                sprintOn = false;
            }

            return sprintOn;
        }

        public void Sit(bool down)
        {
            if (mode == Mode.Dead)
            {
                return;
            }

            SetMode(down ? Mode.Sitting : Mode.Free);
        }

        void WatchPlace(float dt)
        {
            placeWait -= dt;

            if (placeWait > 0)
            {
                return;
            }

            placeWait = 0.5f;
            var point = new MapPoint(transform.position.x, transform.position.z);
            // What the hero sees of the land goes on their map for good (farther from high ground).
            Session.Explore(point.X, point.Z, Session.Sight * (1 + Mathf.Clamp01((transform.position.y - 200) / 800)));
            var settlement = Atlas.SettlementAt(point);
            var here = Atlas.PlaceAt(point);
            var id = settlement != null ? settlement.Id : here?.Id;

            if (id != place)
            {
                place = id;

                if (settlement != null || here != null)
                {
                    Game.Ui?.Place(settlement != null ? settlement.Name : here.Name);
                }
            }

            // Every place the hero stands in counts as reached (a small one inside a large one too), and opens its page of the codex.
            foreach (var one in Atlas.Places)
            {
                if ((Atlas.Big || Atlas.InValleyPlace(one)) && one.At.DistanceTo(point) <= one.Radius)
                {
                    Session.Entered(one.Id);
                }
            }

            if (settlement != null)
            {
                Session.Entered(settlement.Id);
            }
        }
    }
}
