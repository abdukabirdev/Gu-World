// The sky over the bare mountain: from the horizon's haze up to the deep of it, the sun with its glow, the moon and the
// stars at night, and clouds that drift with the wind and fill the sky as the weather asks (World/Atmosphere sets it all).
Shader "GuWorld/MountainSky"
{
    SubShader
    {
        Tags { "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+490" }

        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Mountain.hlsl"

            half4 _GuSkyTop;
            half4 _GuSkyLow;
            // Where the sun and the moon stand; the sun's w: how much of the day it is.
            float4 _GuSunWay;
            float4 _GuMoonWay;
            half4 _GuSunTint;
            // How much of the sky is cloud, how dark they are, the lightning's flash.
            float4 _GuSkyClouds;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 way : TEXCOORD0;
            };

            Varyings Vertex(float4 positionOS : POSITION)
            {
                Varyings output;
                float3 at = TransformObjectToWorld(positionOS.xyz);
                output.way = at - _WorldSpaceCameraPos;
                output.positionCS = TransformWorldToHClip(at);

                return output;
            }

            float Cloud(float2 p)
            {
                float broad = SAMPLE_TEXTURE2D_LOD(_GuClouds, sampler_GuClouds, p * 0.55, 0).r;
                float fine = SAMPLE_TEXTURE2D_LOD(_GuClouds, sampler_GuClouds, p * 2.3 + 0.37 + _GuDrift.xy * 0.6, 0).r;

                return broad * 0.74 + fine * 0.26;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 way = normalize(input.way);
                float up = saturate(way.y);
                float day = _GuSunWay.w;
                // Level at the horizon itself: a bare root rises there without end, and from the summit a straight line stood along the sky.
                float rise = up * up * up / (up * up + 0.0025);
                half3 sky = lerp(_GuSkyLow.rgb, _GuSkyTop.rgb, pow(rise, 0.48));

                // The sun: its disc, a tight glow, a wide one low over the horizon.
                float toSun = saturate(dot(way, _GuSunWay.xyz));
                float veil = 1 - 0.85 * _GuSkyClouds.x;
                sky += _GuSunTint.rgb * day * veil * (pow(toSun, 900) * 5 + pow(toSun, 60) * 0.35 + pow(toSun, 7) * 0.16);
                float night = 1 - day;

                if (night > 0.01)
                {
                    // Stars by cells of the sky, each twinkling in its own time.
                    float3 s = way * 190;
                    float3 c = floor(s);
                    float h = GuCell(c.xy + c.z * 17.3);
                    float star = smoothstep(0.9965, 1, h) * smoothstep(0.75, 0.15, length(frac(s) - 0.5) * 1.3);
                    sky += star * night * saturate(up * 5) * veil * (0.7 + 0.3 * sin(_Time.y * 2 + h * 900)) * half3(0.85, 0.92, 1.1);
                    float toMoon = saturate(dot(way, _GuMoonWay.xyz));
                    float disc = smoothstep(0.99985, 0.99991, toMoon);
                    float seas = GuPatch(way.xy * 260) * 0.5 + GuPatch(way.zy * 130) * 0.5;
                    sky += night * veil * (disc * half3(1.0, 1.02, 1.05) * (0.75 + 0.5 * seas) + pow(toMoon, 700) * half3(0.22, 0.28, 0.42) + pow(toMoon, 30) * half3(0.04, 0.055, 0.09));
                }

                // The clouds lie on a level high over the peaks.
                [branch] if (way.y > 0.012 && _GuSkyClouds.x > 0.01)
                {
                    float2 p = way.xz / (way.y + 0.16) * 0.42 + _GuDrift.xy * 1.4;
                    float cover = _GuSkyClouds.x;
                    // A closed sky has no holes.
                    float over = smoothstep(0.80, 1, cover);
                    float low = 0.78 - cover * 0.62 - over * 0.34;
                    float n = Cloud(p);
                    float thick = smoothstep(low, low + 0.26, n);

                    if (thick > 0.003)
                    {
                        // Lit on the side toward the sun, dark where they are deep.
                        float2 toward = _GuSunWay.xz * 0.035;
                        float before = smoothstep(low, low + 0.26, Cloud(p + toward));
                        half lit = saturate(1.05 - before * 0.75) * (0.55 + 0.45 * day);
                        // Under a closed one the sun is nowhere: where the clouds are deep they are dark, where thin the light comes through.
                        lit = lerp(lit, (1 - 0.95 * smoothstep(0.24, 0.74, n)) * (0.55 + 0.45 * day), over);
                        half3 bright = lerp(_GuSkyLow.rgb * 1.05 + 0.02, _GuSunTint.rgb * day * 0.95 + _GuSkyLow.rgb * 0.35, 0.62 * (1 - 0.88 * over));
                        half3 dark = lerp(_GuSkyTop.rgb, _GuSkyLow.rgb, 0.65) * (0.78 - 0.45 * _GuSkyClouds.y);
                        half3 cloud = lerp(dark, bright, lit) + pow(toSun, 9) * _GuSunTint.rgb * day * 0.35 * (1 - thick);
                        float seen = thick * smoothstep(0.012, 0.16, way.y);
                        sky = lerp(sky, cloud, seen * (0.90 + 0.10 * cover));
                    }
                }

                sky += _GuSkyClouds.z * half3(0.55, 0.6, 0.75) * (0.35 + 0.65 * GuPatch(way.xz * 3));

                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
}
