// Ice on the water (IceSheets, the rules in Core/Living/Ice): clear and bluish, the water and its bed seen through it, cracks that go down
// into it, bubbles caught in it, white only where rime or snow lies on top. Thin at its edge, where it breaks off raggedly.
// The mesh's first uv: metres of ice, rime, cracks (0-1), how much of it there is at all (fades its sheet in).
// _Grain is made by IceGrain once, a tile of four metres: red the great cracks, green the small ones, blue the bubbles, alpha the rime's feathers.
Shader "GuWorld/Ice"
{
    Properties
    {
        [NoScaleOffset] _Grain("Cracks, crazing, bubbles, rime", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-5" }

        Pass
        {
            Name "Ice"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Grain);
            SAMPLER(sampler_Grain);

            CBUFFER_START(UnityPerMaterial)
                float4 _Grain_TexelSize;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"

            // The sky's colours, set by the game's atmosphere every frame.
            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 ice : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 ice : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.ice = input.ice;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            half4 Grain(float2 at)
            {
                return SAMPLE_TEXTURE2D(_Grain, sampler_Grain, at * 0.25);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 at = input.positionWS;
                float2 p = at.xz;
                float3 view = GetWorldSpaceNormalizeViewDir(at);
                half4 top = Grain(p);
                // Its edge is broken, not drawn with a compass.
                float torn = GuPatch(p * 3.7) * 0.55 + GuPatch(p * 11) * 0.45;
                float thick = input.ice.x - 0.016 * torn * saturate(1.4 - input.ice.x * 12);
                clip(thick - 0.002);
                half rime = input.ice.y, cracked = input.ice.z;

                // What is seen in the ice lies deeper than its face: sideways by so much for each metre down.
                float down = max(0.30, sqrt(1 - (1 - view.y * view.y) / 1.716));
                float2 slide = -view.xz / 1.31 / down;

                // A crack is a wall standing in the ice: seen aslant it is as broad as the ice is thick.
                float deep = min(thick, 0.35);
                half wall = 0;

                for (int k = 1; k < 4; k++)
                {
                    wall = max(wall, Grain(p + slide * deep * (k * 0.33)).r * (1 - 0.26 * k));
                }

                // Where they run is told by a slow noise: here many, there none.
                half where = saturate(GuPatch(p * 0.35 + 9) * 1.9 - 0.45 + cracked);
                half cracks = saturate((top.r * 0.85 + wall * 0.42) * where + top.g * saturate(cracked * 1.25 - 0.1 + 0.25 * where));
                cracks *= saturate(thick * 30);
                half bubbles = saturate(Grain(p * 1.13 + slide * deep * 0.45 + 1.7).b * 0.8 + Grain(p * 0.87 + slide * deep * 0.8 + 3.1).b * 0.5) * saturate(thick * 14 - 0.5);

                // The body: clear when thin, bluer and milkier the thicker it is, never a wall before the water.
                half body = 0.05 + 0.60 * (1 - exp(-thick * 5.5)) + 0.10 * GuPatch(p * 1.1 + 4) * saturate(thick * 8);
                half3 tint = lerp(half3(0.16, 0.27, 0.31), half3(0.22, 0.47, 0.58), saturate(thick * 4.5));

                // Rime in feathers, thicker toward where the cold struck; the snow that falls lies over all.
                half white = smoothstep(0.62, 0.95, top.a * 0.62 + rime * 0.55 + 0.20 * GuPatch(p * 2.3)) * saturate(rime * 3) * 0.75;
                white = saturate(white + GuSnow(at, 1) * 0.95);

                Light sun = GetMainLight(TransformWorldToShadowCoord(at));
                half open = sun.shadowAttenuation * GuSunAt(at);
                half3 sky = max(0, SampleSH(half3(0, 1, 0)));
                half3 light = sun.color * (0.25 + 0.75 * saturate(sun.direction.y)) * open + sky;

                // Smooth, with the swell it froze in; dull where it is white.
                float2 swell = (float2(GuPatch(p * 1.9), GuPatch(p * 1.9 + 17)) - 0.5) * 0.045 + (float2(GuPatch(p * 7), GuPatch(p * 7 + 31)) - 0.5) * 0.02;
                half3 normal = normalize(half3(swell.x, 1, swell.y));
                half fresnel = (0.02 + 0.98 * pow(1 - saturate(dot(normal, view)), 5)) * (1 - 0.85 * white);
                float3 mirrored = reflect(-view, normal);
                half3 above = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 horizon = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                half3 mirror = lerp(horizon, above, saturate(mirrored.y * 1.6)) * lerp(0.45, 1, GuSunAt(at));
                half glint = pow(saturate(dot(normal, normalize(sun.direction + view))), 260) * 5 * open * (1 - white);

                // Laid one over another, from the bottom up; each hides what is under it by its own share.
                half3 colour = tint * light * body;
                half hidden = body;
                half lines = saturate(cracks * 0.72 + bubbles * 0.55);
                colour = lerp(colour, half3(0.62, 0.76, 0.84) * light, lines);
                hidden = lerp(hidden, 1, lines);
                // A broken edge catches the light.
                half rim = smoothstep(0.016, 0.004, thick) * 0.38;
                colour = lerp(colour, half3(0.66, 0.80, 0.88) * light, rim);
                hidden = lerp(hidden, 1, rim);
                colour = lerp(colour, half3(0.76, 0.83, 0.90) * light, white);
                hidden = lerp(hidden, 1, white);
                colour = lerp(colour, mirror, fresnel);
                hidden = lerp(hidden, 1, fresnel);
                colour += sun.color * glint;
                // The thinnest of it is seen through altogether.
                half there = saturate(thick * 90) * input.ice.w;
                colour = _GuCover.x == 0 ? colour : lerp(colour, unity_FogColor.rgb * hidden, input.fog);

                return half4(colour * there, hidden * there);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
