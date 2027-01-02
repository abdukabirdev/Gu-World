using GuWorld.Actors;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GuWorld.World
{
    /// <summary>
    /// The camera behind the hero's shoulder: the mouse turns it, the wheel moves it in and
    /// out, walls and hills push it in, a held target pulls it round, blows shake it.
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        Camera view;
        Hero hero;
        float yaw, pitch = 14, distance = 5.2f, shown = 5.2f;
        float shake;
        Vector3 focus;

        /// <summary>Where the camera is (F5 turns through them, ROADMAP 12.2): behind the right shoulder, the hero's own eyes, behind the left shoulder.</summary>
        public enum View { Behind, FirstPerson, OtherShoulder }

        Vector3 lastHeroAt;
        float heroSpeed, bobPhase, bobWeight, lookIdle;
        bool distanceSet;

        public View Mode { get; private set; } = View.Behind;
        /// <summary>The eyes' view is in use now (it gives way to the shoulder in talks and when the hero is down).</summary>
        bool firstNow;

        /// <summary>Seen through the hero's own eyes now (the hero's body shows only its shadow).</summary>
        public bool Eyes => firstNow;
        Volume volume;
        public Camera Camera => view;
        /// <summary>A fixed viewpoint for the autotest's tour (position, rotation); null: follow the hero.</summary>
        public static (Vector3 at, Quaternion turn)? Photo;

        public static CameraRig Make()
        {
            var root = new GameObject("Camera") { tag = "MainCamera" };
            var rig = root.AddComponent<CameraRig>();
            rig.view = root.AddComponent<Camera>();
            rig.view.nearClipPlane = 0.15f;
            // On the bare mountain one sees the ranges thirty-six kilometres away.
            rig.view.farClipPlane = WorldMode.Empty ? 46000 : 3200;
            rig.view.fieldOfView = 58;
            rig.view.clearFlags = CameraClearFlags.SolidColor;
            root.AddComponent<AudioListener>();
            root.transform.position = new Vector3(0, 60, -120);
            root.transform.rotation = Quaternion.Euler(18, 0, 0);
            rig.Dress();

            return rig;
        }

        /// <summary>Post-processing for the quality chosen: bloom makes the Gu's light glow.</summary>
        public void Dress()
        {
            var data = view.GetUniversalAdditionalCameraData();

            if (data != null)
            {
                data.renderPostProcessing = Quality.Level >= 1;
                // The water sees how deep it is through the scene's depth (the light quality goes without: the water then thins by its banks).
                data.requiresDepthTexture = Quality.Level >= 1;
                data.antialiasing = Quality.Now.Smaa ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
            }

            if (volume == null)
            {
                volume = gameObject.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 10;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var bloom = profile.Add<Bloom>(true);
                bloom.threshold.Override(0.95f);
                bloom.intensity.Override(0.9f);
                bloom.scatter.Override(0.6f);
                var vignette = profile.Add<Vignette>(true);
                vignette.intensity.Override(0.28f);
                vignette.smoothness.Override(0.4f);
                var colours = profile.Add<ColorAdjustments>(true);
                colours.contrast.Override(8);
                colours.saturation.Override(6);

                if (WorldMode.Empty)
                {
                    // Snow and pale rock in the full sun keep their shape instead of burning out.
                    var tones = profile.Add<Tonemapping>(true);
                    tones.mode.Override(TonemappingMode.Neutral);
                    colours.contrast.Override(12);
                    vignette.intensity.Override(0.2f);
                }

                volume.profile = profile;
            }

            volume.enabled = Quality.Level >= 1;
            view.fieldOfView = firstNow ? Prefs.FovFirst : Prefs.Fov;

            // The glow of the Gu's light, as the settings set it (0: none).
            if (volume.profile != null && volume.profile.TryGet<Bloom>(out var glow))
            {
                glow.intensity.Override(0.9f * Mathf.Clamp(Prefs.Bloom, 0, 1.5f));
            }

            // Brightness: the exposure, as the settings set it (the post-processing runs from the medium preset up).
            if (volume.profile != null && volume.profile.TryGet<ColorAdjustments>(out var adjust))
            {
                adjust.postExposure.Override(Mathf.Log(Mathf.Clamp(Prefs.Brightness, 0.5f, 2f), 2) + dazzled);
            }
        }

        float dazzled;

        /// <summary>How much brighter than it is the eyes see it for the moment, in stops: dazzled as one comes out of the dark, blind as one goes into it.</summary>
        public void Dazzle(float stops)
        {
            if (Mathf.Abs(stops - dazzled) > 0.01f || stops == 0 && dazzled != 0)
            {
                dazzled = stops;

                if (volume != null && volume.profile != null && volume.profile.TryGet<ColorAdjustments>(out var adjust))
                {
                    adjust.postExposure.value = Mathf.Log(Mathf.Clamp(Prefs.Brightness, 0.5f, 2f), 2) + dazzled;
                }
            }
        }

        public void Follow(Hero whom, float facing)
        {
            hero = whom;
            yaw = facing;
            pitch = 14;
            focus = whom.transform.position + Vector3.up * 1.5f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void Shake(float amount) => shake = Mathf.Max(shake, amount * Prefs.CameraShake);

        void LateUpdate()
        {
            if (Photo.HasValue && WorldMode.Empty)
            {
                transform.position = Photo.Value.at;
                transform.rotation = Photo.Value.turn;

                return;
            }

            if (Wanderer.Instance != null)
            {
                // The empty map: whoever walks it carries the camera (World/Mountain/Wanderer); the pointer is free in the menu only.
                var walks = Game.Playing && !Game.Frozen && (!Game.Busy || Wanderer.Instance.Turning);
                Cursor.lockState = walks ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible = !walks;

                return;
            }

            if (hero == null)
            {
                if (WorldMode.Empty)
                {
                    return;
                }

                // The title: a slow turn over where the village will be.
                transform.rotation = Quaternion.Euler(16, Time.unscaledTime * 2.5f, 0);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            if (Photo.HasValue)
            {
                transform.position = Photo.Value.at;
                transform.rotation = Photo.Value.turn;
                return;
            }

            var free = !Game.Busy && !Game.Frozen;
            Cursor.lockState = free ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !free;
            var dt = Time.unscaledDeltaTime;

            if (free)
            {
                var look = Keys.Look;
                yaw += look.x * 0.12f * Prefs.SensitivityX;
                pitch = Mathf.Clamp(pitch - look.y * 0.1f * Prefs.SensitivityY * (Prefs.InvertY ? -1 : 1), Mode == View.FirstPerson ? -75 : -28, Mode == View.FirstPerson ? 75 : 68);

                if (Keys.Down(UnityEngine.InputSystem.Key.F5))
                {
                    Mode = (View)(((int)Mode + 1) % 3);
                    Game.Say(Mode == View.FirstPerson ? "Вид: глазами героя (F5)" : Mode == View.OtherShoulder ? "Вид: из-за левого плеча (F5)" : "Вид: из-за правого плеча (F5)");
                }
                // Nearer and farther: the wheel's notches by default, rebindable (Settings → Управление).
                if (Actors.Bindings.Down("zoom_in"))
                {
                    distance = Mathf.Clamp(distance - 0.7f, 2.4f, 11);
                }

                if (Actors.Bindings.Down("zoom_out"))
                {
                    distance = Mathf.Clamp(distance + 0.7f, 2.4f, 11);
                }

                // The settings' default distance, until the wheel moves it (ROADMAP 2.7.2).
                if (!distanceSet)
                {
                    distanceSet = true;
                    distance = shown = Mathf.Clamp(Prefs.CameraDistance, 2.4f, 11);
                }

                // Recentring (a setting): walking without touching the mouse for a while, the view drifts round behind the hero.
                lookIdle = look.sqrMagnitude > 0.01f ? 0 : lookIdle + dt;

                if (Prefs.CameraRecenter && hero.Target == null && Mode != View.FirstPerson && lookIdle > 1.2f && heroSpeed > 1.5f)
                {
                    var facing = hero.transform.eulerAngles.y;
                    yaw = Mathf.MoveTowardsAngle(yaw, facing, Mathf.Abs(Mathf.DeltaAngle(yaw, facing)) * 1.2f * dt);
                }

                // A held target draws the camera round behind the hero.
                if (hero.Target != null)
                {
                    var to = hero.Target.transform.position - hero.transform.position;
                    to.y = 0;

                    if (to.sqrMagnitude > 1)
                    {
                        var want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                        yaw = Mathf.MoveTowardsAngle(yaw, want, Mathf.Abs(Mathf.DeltaAngle(yaw, want)) * 3 * dt);
                    }
                }
            }

            // The hero's height (the look chosen) moves the eyes and the point the camera follows.
            // Crouched or crawling, the eyes go down with the body (ROADMAP 12.3).
            var head = hero.transform.position + Vector3.up * (hero.Sitting ? 1.0f : 1.55f * hero.EyeFactor) * hero.Stature;
            // How closely the view follows (a setting: tight … soft).
            focus = Vector3.Lerp(focus, head, 1 - Mathf.Exp(-Mathf.Lerp(30, 6, Mathf.Clamp01(Prefs.CameraSmooth)) * dt));

            // The hero's own eyes: the camera at the head, the body seen only by its shadow; back to the shoulder in talks and when down.
            var eyes = Mode == View.FirstPerson && free && hero.Alive && !hero.Sitting;

            if (eyes != firstNow)
            {
                firstNow = eyes;
                hero.ShowBody(!eyes);
                view.fieldOfView = eyes ? Mathf.Clamp(Prefs.FovFirst, 50, 110) : Prefs.Fov;
            }

            // How fast the hero goes over the ground (for the bob of the steps).
            var flat = hero.transform.position - lastHeroAt;
            flat.y = 0;
            heroSpeed = Mathf.Lerp(heroSpeed, dt > 0 ? flat.magnitude / dt : 0, 1 - Mathf.Exp(-10 * dt));
            lastHeroAt = hero.transform.position;

            if (eyes)
            {
                var look = Quaternion.Euler(pitch, yaw, 0);
                var at1 = hero.transform.position + Vector3.up * 1.62f * hero.EyeFactor * hero.Stature + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 0.12f;

                // The steps bob the view (ROADMAP 12.2): up and down twice a stride, side to side once; as much as the settings allow.
                var stepping = hero.Grounded && heroSpeed > 0.6f && heroSpeed < 20;
                bobWeight = Mathf.Lerp(bobWeight, stepping ? Mathf.Clamp01(heroSpeed / 6) : 0, 1 - Mathf.Exp(-8 * dt));
                bobPhase += dt * Mathf.Lerp(6.5f, 10.5f, Mathf.Clamp01((heroSpeed - 2) / 5));
                var bob = Prefs.HeadBob * bobWeight;

                if (bob > 0.001f)
                {
                    at1 += Vector3.up * (Mathf.Sin(bobPhase * 2) * 0.04f * bob) + Quaternion.Euler(0, yaw, 0) * Vector3.right * (Mathf.Sin(bobPhase) * 0.025f * bob);
                }

                if (shake > 0.001f)
                {
                    at1 += Random.insideUnitSphere * shake * 0.12f;
                    shake = Mathf.Lerp(shake, 0, 1 - Mathf.Exp(-9 * dt));
                }

                transform.position = at1;
                transform.rotation = look;

                return;
            }

            var side = Mode == View.OtherShoulder ? -0.45f : 0.45f;
            var turn = Quaternion.Euler(pitch, yaw, 0);
            var back = turn * Vector3.back;
            var want2 = distance;

            // Walls and hills between the hero and the camera push it in.
            if (Physics.SphereCast(focus, 0.25f, back, out var hit, distance, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<Actor>() == null)
            {
                want2 = Mathf.Max(0.8f, hit.distance - 0.1f);
            }

            shown = want2 < shown ? want2 : Mathf.Lerp(shown, want2, 1 - Mathf.Exp(-6 * dt));
            var at = focus + back * shown + turn * Vector3.right * side;
            var floor = Ground.SampleHeight(at) + 0.3f;

            if (at.y < floor)
            {
                at.y = floor;
            }

            if (shake > 0.001f)
            {
                at += Random.insideUnitSphere * shake * 0.35f;
                shake = Mathf.Lerp(shake, 0, 1 - Mathf.Exp(-9 * dt));
            }

            transform.position = at;
            transform.rotation = Quaternion.LookRotation(focus + turn * Vector3.right * side - at + Vector3.up * 0.1f);
        }
    }
}
