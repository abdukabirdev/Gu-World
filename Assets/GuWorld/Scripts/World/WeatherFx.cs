using GuWorld.Actors;
using GuWorld.Core;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The weather where the camera is: rain as falling streaks, snow as drifting flakes, mist that
    /// hangs in fog, and in a storm on the heights lightning that looks for whoever stands in the open
    /// (a red ring warns where it will strike — step out of it).
    /// </summary>
    public class WeatherFx : MonoBehaviour
    {
        ParticleSystem rain, snow, mist, splash;
        // On the bare mountain the drops are as bright as the day is.
        Material drops;
        static readonly int TintId = Shader.PropertyToID("_BaseColor");
        float strikeWait = 8;

        public static WeatherFx Make(Transform parent)
        {
            var root = new GameObject("Weather");
            root.transform.SetParent(parent, false);
            var weather = root.AddComponent<WeatherFx>();
            weather.drops = WorldMode.Empty ? new Material(Models.Glow(Color.white, false)) { name = "Rain and snow" } : Models.Glow(Color.white, false);

            if (WorldMode.Empty)
            {
                // One right before the eye is not drawn: it would be a pale band over half of the picture.
                weather.drops.SetFloat("_Near", 2.2f);
            }

            weather.rain = weather.Fall("Rain", new Color(0.75f, 0.82f, 0.9f, WorldMode.Empty ? 0.5f : 0.35f), 18, WorldMode.Empty ? 0.032f : 0.05f, 0.9f, true);
            weather.snow = weather.Fall("Snow", new Color(1, 1, 1, 0.8f), 2.2f, WorldMode.Empty ? 0.075f : 0.12f, 0.12f, false);
            weather.mist = weather.Mist();

            if (WorldMode.Empty)
            {
                weather.splash = weather.Splashes();
            }

            return weather;
        }

        ParticleSystem Fall(string name, Color colour, float speed, float size, float length, bool streaks)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(transform, false);
            var particles = holder.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = true;
            main.startLifetime = 26 / speed;
            main.startSpeed = speed;
            main.startSize = WorldMode.Empty && !streaks ? new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.35f) : new ParticleSystem.MinMaxCurve(size);
            main.startColor = colour;
            main.maxParticles = (Quality.Level >= 2 ? 3000 : Quality.Level == 1 ? 1600 : 700) * (WorldMode.Empty && !streaks ? 3 : 1);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0;
            // A looping system out of sight is stopped, and before its first drop it is always out of sight: it never began.
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = particles.emission;
            emission.rateOverTime = 0;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            // Turned to pour downward: its third side is the depth of the cloud, the first two lie over the ground.
            shape.scale = WorldMode.Empty ? new Vector3(30, 30, streaks ? 4 : 14) : new Vector3(44, 44, 1);
            holder.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var velocity = particles.velocityOverLifetime;
            velocity.enabled = !streaks;

            if (!streaks)
            {
                // Snow drifts.
                velocity.space = ParticleSystemSimulationSpace.World;
                velocity.x = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
                velocity.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
                velocity.y = new ParticleSystem.MinMaxCurve(0, 0);
            }

            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = drops;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            if (streaks)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = length * 0.05f;
                renderer.lengthScale = 1;
            }

            return particles;
        }

        ParticleSystem Mist()
        {
            var holder = new GameObject("Mist");
            holder.transform.SetParent(transform, false);
            var particles = holder.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8, 14);
            main.startSpeed = 0.3f;
            main.startSize = new ParticleSystem.MinMaxCurve(10, 22);
            main.startColor = new Color(0.8f, 0.85f, 0.9f, 0.08f);
            main.maxParticles = Quality.Level >= 1 ? 90 : 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.rateOverTime = 0;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(70, 4, 70);
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Models.Glow(Color.white, false);
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            return particles;
        }

        /// <summary>Where the drops strike the ground about the walker: they are put there one by one (Update).</summary>
        ParticleSystem Splashes()
        {
            var holder = new GameObject("Splashes");
            holder.transform.SetParent(transform, false);
            var particles = holder.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = true;
            main.startLifetime = 0.16f;
            main.startSpeed = 0;
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = particles.emission;
            emission.rateOverTime = 0;
            var grows = particles.sizeOverLifetime;
            grows.enabled = true;
            grows.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.35f, 1, 1));
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = drops;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            particles.Play();

            return particles;
        }

        float owed;

        void Splash(Vector3 at, float rate)
        {
            owed = Mathf.Min(owed + rate * Time.deltaTime, 12);

            while (owed >= 1)
            {
                owed--;
                var round = Random.insideUnitCircle * 13;
                var spot = new Vector3(at.x + round.x, 0, at.z + round.y);
                spot.y = Ground.SampleHeight(spot) + 0.04f;
                splash.Emit(new ParticleSystem.EmitParams { position = spot, startSize = Random.Range(0.05f, 0.13f), startColor = new Color(0.86f, 0.90f, 0.95f, 0.45f), velocity = Vector3.up * 0.5f }, 1);
            }
        }

        static void Rate(ParticleSystem particles, float rate)
        {
            var emission = particles.emission;
            emission.rateOverTime = rate;

            if (rate > 0 && !particles.isPlaying)
            {
                particles.Play();
            }
            else if (rate <= 0 && particles.isPlaying)
            {
                particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        void Update()
        {
            var camera = Game.Rig != null ? Game.Rig.Camera : null;

            if (camera == null || !Game.Playing || Depths.Under || Hollows.Dark > 0.45f)
            {
                Rate(rain, 0);
                Rate(snow, 0);
                Rate(mist, 0);
                return;
            }

            var at = camera.transform.position;
            var hero = Game.Hero;
            var inCave = hero != null && (Atlas.PlaceAt(new MapPoint(hero.transform.position.x, hero.transform.position.z))?.Cave ?? false);
            var sky = inCave ? Sky.Clear : Atmosphere.Sky;
            var strength = Mathf.Clamp01(Atmosphere.Gloom * 1.4f);
            var scale = Quality.Level >= 2 ? 1f : Quality.Level == 1 ? 0.6f : 0.3f;
            rain.transform.position = at + Vector3.up * 16 + camera.transform.forward * 8;
            snow.transform.position = at + Vector3.up * 12 + camera.transform.forward * 6;
            mist.transform.position = new Vector3(at.x, Mathf.Max(Game.Ground(at).y + 2, at.y - 12), at.z);
            // On the bare mountain the warmth tells what comes down: rain, snow, or both at once.
            var snowy = !WorldMode.Empty ? sky == Sky.Snow ? 1 : 0 : Atmosphere.Forced == Sky.Snow ? 1 : Climate.Snowy(Seasons.Warmth(at.y));
            var pours = sky == Sky.Rain || sky == Sky.Storm || WorldMode.Empty && sky == Sky.Snow;
            Rate(rain, pours ? (sky == Sky.Storm ? 1400 : WorldMode.Empty ? 1300 : 800) * strength * scale * (1 - snowy) : 0);

            if (splash != null)
            {
                var lamp = RenderSettings.sun;
                var lit = RenderSettings.ambientSkyColor * 1.15f + (lamp != null ? lamp.color * (lamp.intensity * 0.16f) : Color.black);
                drops.SetColor(TintId, new Color(Mathf.Min(1, lit.r), Mathf.Min(1, lit.g), Mathf.Min(1, lit.b), 1));
                // The wind takes them along: the rain slants.
                var wind = LivingField.Wind;
                var carried = rain.velocityOverLifetime;
                carried.enabled = true;
                carried.space = ParticleSystemSimulationSpace.World;
                carried.x = new ParticleSystem.MinMaxCurve(wind.x * 0.45f);
                carried.y = new ParticleSystem.MinMaxCurve(0);
                carried.z = new ParticleSystem.MinMaxCurve(wind.y * 0.45f);

                if (pours && snowy < 1)
                {
                    Splash(at, (sky == Sky.Storm ? 260 : 170) * strength * scale * (1 - snowy));
                }
            }

            Rate(snow, WorldMode.Empty ? pours ? (Atmosphere.Whole == Sky.Storm ? 1500 : 900) * strength * scale * snowy : 0 : sky == Sky.Snow ? 420 * strength * scale : 0);
            Rate(mist, sky == Sky.Fog || sky == Sky.Rain ? 6 * strength : 0);

            if (hero != null && hero.Alive && !Game.Frozen && !Game.Busy && Weather.LightningWeather(sky, hero.transform.position.y))
            {
                strikeWait -= Time.deltaTime;

                if (strikeWait <= 0)
                {
                    strikeWait = Random.Range(14f, 30f);
                    StartCoroutine(Strike(hero));
                }
            }
        }

        /// <summary>Lightning looking for the hero: a ring on the ground, a moment, the strike.</summary>
        System.Collections.IEnumerator Strike(Hero hero)
        {
            var spot = hero.transform.position + new Vector3(Random.Range(-1.5f, 1.5f), 0, Random.Range(-1.5f, 1.5f));
            Telegraph.Circle(spot, 3, 1.3f, new Color(0.75f, 0.7f, 1f, 1));
            yield return new WaitForSeconds(1.3f);
            Effects.Bolt(spot + Vector3.up * 40, spot, new Color(0.85f, 0.8f, 1f), 0.25f);
            Effects.Wave(spot, new Color(0.75f, 0.7f, 1f), 3, 0.4f);
            Game.Shake(0.5f);
            LivingField.Strike(new Core.Living.Impact(Core.Living.ImpactKind.Lightning, 8, LivingField.To(spot), LivingField.To(Vector3.down), 2.4f));

            if (hero != null && hero.Alive && (hero.transform.position - spot).magnitude < 3 + hero.Radius && !hero.Airborne)
            {
                hero.TakeHit(Game.Session.Stats.MaxHealth * 0.18f, spot);
                Game.Session.Afflict(StatusKind.Stun, 0, 0.6f);
                Game.Say("Молния!");
            }
        }
    }
}
