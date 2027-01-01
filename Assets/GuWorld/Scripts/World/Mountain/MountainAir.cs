using GuWorld.Core;
using GuWorld.Core.Living;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// The light and the air of the bare mountain, used by <see cref="Atmosphere"/> in place of the old valley's: the ways of
    /// the sun and the moon, the sky's colours by the sun's height, clouds with their shadows on the slopes, how far one
    /// sees, how wet the ground is and where the snow lies. The colours and the times are the game's own decision.
    /// </summary>
    public sealed class MountainAir
    {
        /// <summary>The sun comes up and goes down at these hours.</summary>
        public const float Rise = 5.75f, Set = 19f;

        /// <summary>What a weather asks of the air.</summary>
        struct Weathered
        {
            /// <summary>How much of the sky is cloud; how dark they are; how much sun comes through; metres to where the haze has most of it.</summary>
            public float Cover, Dark, Sun, Reach;
            /// <summary>The shadows of single clouds on the ground: how deep, how much of the ground they fill.</summary>
            public float Shade, Fill;
            /// <summary>Wet ground; snow in the air.</summary>
            public float Wet, Snow;
        }

        static Weathered Of(Sky sky)
        {
            switch (sky)
            {
                case Sky.Cloudy: return new Weathered { Cover = 0.74f, Dark = 0.25f, Sun = 0.62f, Reach = 9000, Shade = 0.45f, Fill = 0.62f };
                case Sky.Rain: return new Weathered { Cover = 1, Dark = 0.62f, Sun = 0.16f, Reach = 2300, Wet = 1 };
                case Sky.Storm: return new Weathered { Cover = 1, Dark = 1, Sun = 0.09f, Reach = 1800, Wet = 1 };
                case Sky.Fog: return new Weathered { Cover = 0.85f, Dark = 0.05f, Sun = 0.34f, Reach = 210, Wet = 0.3f };
                case Sky.Snow: return new Weathered { Cover = 1, Dark = 0.1f, Sun = 0.17f, Reach = 1500, Snow = 1 };
                default: return new Weathered { Cover = 0.34f, Dark = 0, Sun = 1, Reach = 13000, Shade = 0.42f, Fill = 0.34f };
            }
        }

        struct Hue
        {
            /// <summary>The sun's height, degrees.</summary>
            public float High;
            public Color Top, Low, Above, Beside, Under;
        }

        static Color C(int rgb) => Actors.Models.Rgb(rgb);

        static readonly Hue[] hues =
        {
            new Hue { High = -14, Top = C(0x070C1C), Low = C(0x1A2740), Above = C(0x35486C), Beside = C(0x283752), Under = C(0x161D28) },
            new Hue { High = -5, Top = C(0x1B2B52), Low = C(0x86687A), Above = C(0x4C5C84), Beside = C(0x54506A), Under = C(0x24242C) },
            new Hue { High = 1, Top = C(0x35568E), Low = C(0xE39C72), Above = C(0x6E80A6), Beside = C(0x8C7870), Under = C(0x38342F) },
            new Hue { High = 12, Top = C(0x3B73BA), Low = C(0xD9D0C4), Above = C(0x86A0C6), Beside = C(0x98989C), Under = C(0x4C4A42) },
            new Hue { High = 34, Top = C(0x2C69BA), Low = C(0xBAD5EA), Above = C(0x96B2D6), Beside = C(0x9CABB8), Under = C(0x5A594C) },
            new Hue { High = 90, Top = C(0x2562B6), Low = C(0xB6D4EC), Above = C(0x9AB8DC), Beside = C(0xA0AFBC), Under = C(0x5E5D50) },
        };

        static readonly (float high, Color colour, float strong)[] suns =
        {
            (0, C(0xFF6A2C), 0), (3, C(0xFF8A48), 0.75f), (9, C(0xFFB47C), 1.7f), (20, C(0xFFDCB4), 2.5f), (40, C(0xFFF1DE), 3.0f), (90, C(0xFFF7EC), 3.2f),
        };

        static readonly int BoltId = Shader.PropertyToID("_GuBolt"), TopId = Shader.PropertyToID("_GuSkyTop"), LowId = Shader.PropertyToID("_GuSkyLow"), SunId = Shader.PropertyToID("_GuSunWay"), MoonId = Shader.PropertyToID("_GuMoonWay"),
            TintId = Shader.PropertyToID("_GuSunTint"), CloudsId = Shader.PropertyToID("_GuSkyClouds"), CoverId = Shader.PropertyToID("_GuCover"), DriftId = Shader.PropertyToID("_GuDrift"),
            WaterTopId = Shader.PropertyToID("_GW_SkyTop"), WaterLowId = Shader.PropertyToID("_GW_SkyHorizon");

        Weathered now = Of(Sky.Clear);
        Vector2 drift;

        /// <summary>How wet the ground is about the walker, and how white it is with snow, 0–1.</summary>
        public float Wet => now.Wet;
        public float Snow => lies;

        /// <summary>The share of the ground at the eye's height that is under the snow.</summary>
        float lies;

        public MountainAir()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fogMode = FogMode.Linear;
        }

        /// <summary>The weather is all here at once (when the map opens, and for pictures).</summary>
        public void Settle(Sky sky)
        {
            now = Of(sky);
            lies = Lies();
        }

        static float Lies() => Mathf.Clamp01(Seasons.Deep(Game.Focus) / 0.08f);

        /// <summary>From the sun to the ground, by the share of its way over the sky (0 rises in the east, 1 goes down in the west, by the south).</summary>
        static Vector3 Way(float share)
        {
            var round = share * Mathf.PI;
            const float most = 66 * Mathf.Deg2Rad;

            return new Vector3(Mathf.Cos(round), Mathf.Sin(round) * Mathf.Sin(most), -Mathf.Sin(round) * Mathf.Cos(most));
        }

        /// <summary>How much of the sun's way over the sky is behind at an hour: 0–1 by day, 1–2 under the ground.</summary>
        static float ShareAt(float hour)
        {
            const float dark = 24 - Set + Rise;

            return hour > Set ? 1 + (hour - Set) / dark : hour < Rise ? 1 + (hour + 24 - Set) / dark : (hour - Rise) / (Set - Rise);
        }

        /// <summary>Where the light comes from at an hour: the sun, or the moon at night (any thread).</summary>
        public static Vector3 LightAt(float hour)
        {
            var share = ShareAt(hour);

            return Way(share > 1 ? share - 1 : share);
        }

        static float Toward(float from, float to, float seconds, float dt) => Mathf.Lerp(from, to, 1 - Mathf.Exp(-dt / Mathf.Max(0.01f, seconds)));

        /// <summary>Turns the lamp and sets everything of the air for this moment; gives the horizon's colour back.</summary>
        public Color Apply(Light lamp, float hour, Sky sky, float dt, float flash)
        {
            var want = Of(sky);
            now.Cover = Toward(now.Cover, want.Cover, 7, dt);
            now.Dark = Toward(now.Dark, want.Dark, 7, dt);
            now.Sun = Toward(now.Sun, want.Sun, 6, dt);
            // The air thickens by shares, not by metres.
            now.Reach = Mathf.Exp(Toward(Mathf.Log(now.Reach), Mathf.Log(want.Reach), 7, dt));
            now.Shade = Toward(now.Shade, want.Shade, 6, dt);
            now.Fill = Toward(now.Fill, want.Fill, 8, dt);
            // It gets wet in half a minute; in the heat it dries in two, in the cold in four.
            now.Wet = Toward(now.Wet, want.Wet, want.Wet > now.Wet ? 14 : 150 / Climate.DriesPuddles(Seasons.Warmth(Game.Focus.y)), dt);
            now.Snow = Toward(now.Snow, want.Snow, want.Snow > now.Snow ? 16 : 20, dt);
            lies = Toward(lies, Lies(), 1, dt);

            var share = ShareAt(hour);
            var sun = Way(share);
            var moon = Way(share > 1 ? share - 1 : share + 1);
            var high = Mathf.Asin(Mathf.Clamp(sun.y, -1, 1)) * Mathf.Rad2Deg;
            var day = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-7, 5, high));

            // The lamp is the sun while it is up, the moon after.
            Color colour;
            float strong;
            Vector3 from;

            if (high > 0)
            {
                (colour, strong) = SunAt(high);
                strong *= now.Sun;
                from = sun;
            }
            else
            {
                colour = C(0xA4BEF2);
                strong = 0.62f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.02f, 0.25f, moon.y)) * Mathf.Lerp(0.25f, 1, now.Sun);
                from = moon;
            }

            var stands = Vector4.zero;

            if (Lightning.Lights(out var bolt, out var bright) && !Prefs.NoFlashes && bright * 2.6f > strong)
            {
                // The mountain's shade and the clouds' are the sun's, not the bolt's: its own light goes some eighty metres, a far one's over all there is to see.
                stands = bolt;
                stands.w = Mathf.Max(90, 2.2f * Vector3.Distance(bolt, Game.Rig != null ? Game.Rig.transform.position : Game.Focus));
                // Where there is no sun the bolt is one, for the few frames it stands: everything round it has a hard shadow.
                from = bolt - Game.Focus;
                from = from.sqrMagnitude > 1 ? from.normalized : Vector3.up;
                from.y = Mathf.Max(from.y, 0.3f);
                colour = C(0xCFE0FF);
                strong = bright * 2.6f;
            }

            Shader.SetGlobalVector(BoltId, stands);
            // No lower than eight degrees: beyond that the shadows have no end.
            from.y = Mathf.Max(from.y, 0.14f);
            lamp.transform.rotation = Quaternion.LookRotation(-from.normalized);
            lamp.color = colour;
            lamp.intensity = strong + flash * 1.8f;
            lamp.shadowStrength = Mathf.Lerp(0.5f, 0.92f, now.Sun);

            var hue = HueAt(high);
            // Under a cloudy sky all is one grey, darker the darker the clouds.
            var veil = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.4f, 1, now.Cover));
            var dim = 1 - 0.52f * now.Dark;
            hue.Low = Veiled(hue.Low, hue.Low * 0.62f + hue.Top * 0.22f, veil, dim);
            hue.Top = Veiled(hue.Top, hue.Low * 0.80f + hue.Top * 0.2f, veil * 0.9f, 1);
            hue.Above = Veiled(hue.Above, (hue.Above + hue.Beside) * 0.52f, veil, Mathf.Lerp(1, dim, 0.55f));
            hue.Beside = Veiled(hue.Beside, (hue.Above + hue.Beside) * 0.46f, veil, Mathf.Lerp(1, dim, 0.55f));
            hue.Under = Veiled(hue.Under, hue.Under, veil, dim);

            // While it snows the whole sky is pale: what lies on the ground is no brighter than it.
            var pale = now.Snow * veil * day * 0.85f;
            var noon = Mathf.Lerp(0.45f, 1, Mathf.InverseLerp(0, 24, high));
            hue.Low = Color.Lerp(hue.Low, new Color(0.74f, 0.775f, 0.81f) * noon, pale);
            hue.Top = Color.Lerp(hue.Top, new Color(0.61f, 0.66f, 0.71f) * noon, pale);

            // Snow throws the light back up.
            hue.Under = Color.Lerp(hue.Under, hue.Beside * 0.9f, lies * 0.7f);
            var glare = new Color(0.55f, 0.6f, 0.75f) * flash;
            RenderSettings.ambientSkyColor = hue.Above + glare * 0.5f;
            RenderSettings.ambientEquatorColor = hue.Beside + glare * 0.4f;
            RenderSettings.ambientGroundColor = hue.Under;

            var low = hue.Low + glare * 0.35f;
            RenderSettings.fogColor = low;
            RenderSettings.fogStartDistance = 0;
            RenderSettings.fogEndDistance = now.Reach;

            var wind = LivingField.Wind;
            drift += new Vector2(wind.x, wind.y) * (dt * 1.6f / 5200);
            Shader.SetGlobalVector(TopId, hue.Top.linear);
            Shader.SetGlobalVector(LowId, low.linear);
            Shader.SetGlobalVector(SunId, new Vector4(sun.x, sun.y, sun.z, day));
            Shader.SetGlobalVector(MoonId, moon);
            Shader.SetGlobalVector(TintId, SunAt(Mathf.Max(high, 1)).colour.linear);
            Shader.SetGlobalVector(CloudsId, new Vector4(now.Cover, now.Dark, flash, 0));
            Shader.SetGlobalVector(CoverId, new Vector4(1, Seasons.Snowy ? 1 : 0, now.Wet, now.Shade * Mathf.Clamp01(high / 8)));
            Shader.SetGlobalVector(DriftId, new Vector4(drift.x, drift.y, 1f / 5200, now.Fill));
            // The water mirrors it.
            Shader.SetGlobalColor(WaterTopId, hue.Top);
            Shader.SetGlobalColor(WaterLowId, low);

            return low;
        }

        static Color Veiled(Color own, Color grey, float veil, float dim)
        {
            var c = Color.Lerp(own, Color.Lerp(grey, new Color(0.95f, 1, 1.04f) * grey.grayscale, 0.75f), veil) * dim;
            c.a = 1;

            return c;
        }

        static (Color colour, float strong) SunAt(float high)
        {
            for (var i = 1; i < suns.Length; i++)
            {
                if (high <= suns[i].high)
                {
                    var k = Mathf.InverseLerp(suns[i - 1].high, suns[i].high, high);

                    return (Color.Lerp(suns[i - 1].colour, suns[i].colour, k), Mathf.Lerp(suns[i - 1].strong, suns[i].strong, k));
                }
            }

            return (suns[suns.Length - 1].colour, suns[suns.Length - 1].strong);
        }

        static Hue HueAt(float high)
        {
            for (var i = 1; i < hues.Length; i++)
            {
                if (high <= hues[i].High)
                {
                    var a = hues[i - 1];
                    var b = hues[i];
                    var k = Mathf.InverseLerp(a.High, b.High, high);

                    return new Hue { Top = Color.Lerp(a.Top, b.Top, k), Low = Color.Lerp(a.Low, b.Low, k), Above = Color.Lerp(a.Above, b.Above, k), Beside = Color.Lerp(a.Beside, b.Beside, k), Under = Color.Lerp(a.Under, b.Under, k) };
                }
            }

            return hues[hues.Length - 1];
        }
    }
}
