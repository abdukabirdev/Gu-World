// Ice that is a thing of its own: floes broken out of a sheet, shards, needles of frost, icicles (models of the kind `ice:`).
// Clear where it is thin, blue-green in its body, white at its broken edges, with the cracks and bubbles of the sheet it came from.
// The corners' alpha says how thick it is there. Drawn by instances; found by name (GuWorld/Floe).
Shader "GuWorld/Floe"
{
    Properties
    {
        [NoScaleOffset] _Grain("Cracks, crazing, bubbles, rime", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-4" }

        Pass
        {
            Name "Floe"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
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

            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 colour : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                // From the eye, so that it is exact far from the map's middle.
                float3 away : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 own : TEXCOORD2;
                half2 thick : TEXCOORD3;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 at = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(at);
                output.away = at - _WorldSpaceCameraPos;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                // Where each seat of the picture lies goes with the thing, and is another for each.
                float3 seat = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                float wide = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20)), tall = length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21));
                output.own = input.positionOS.xyz * float3(wide, tall, wide);
                output.thick = half2(input.colour.a, GuFar(at, output.positionCS.z));

                return output;
            }

            half4 Grain(float2 at) { return SAMPLE_TEXTURE2D(_Grain, sampler_Grain, at * 0.25); }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 at = input.away + _WorldSpaceCameraPos;
                half3 view = normalize(-input.away);
                half3 normal = normalize(input.normalWS);
                // Broken ice has flat faces: the finer bumps of them by the picture.
                half4 top = Grain(input.own.xz * 2.2 + input.own.y * 1.3);
                normal = normalize(normal + half3(top.b - 0.2, 0, top.g - 0.2) * 0.22);

                Light sun = GetMainLight(TransformWorldToShadowCoord(at));
                half open = sun.shadowAttenuation * GuSunAt(at);
                half3 sky = max(0, SampleSH(half3(0, 1, 0)));
                // Light goes through it: the far side is lit too.
                half through = 0.35 + 0.65 * saturate(dot(normal, sun.direction) * 0.5 + 0.5);
                half3 light = sun.color * through * open + sky;

                half body = input.thick.x;
                half3 tint = lerp(half3(0.55, 0.68, 0.72), half3(0.24, 0.50, 0.57), body);
                half hidden = 0.30 + 0.45 * body;
                half lines = saturate(top.r * 0.8 + top.g * 0.5 + top.b * 0.35);
                // The thin edge is white with small breaks.
                half rim = smoothstep(0.35, 0.05, body) * 0.45;
                half3 colour = tint * light * hidden;
                colour = lerp(colour, half3(0.70, 0.82, 0.88) * light, lines * 0.6);
                hidden = lerp(hidden, 1, lines * 0.6);
                colour = lerp(colour, half3(0.78, 0.87, 0.92) * light, rim);
                hidden = lerp(hidden, 1, rim);

                half fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(normal, view)), 5);
                float3 mirrored = reflect(-view, normal);
                half3 above = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 horizon = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                colour = lerp(colour, lerp(horizon, above, saturate(mirrored.y * 1.6)) * lerp(0.45, 1, GuSunAt(at)), fresnel * 0.8);
                hidden = lerp(hidden, 1, fresnel * 0.8);
                colour += sun.color * pow(saturate(dot(normal, normalize(sun.direction + view))), 400) * 1.6 * open;
                colour = _GuCover.x == 0 ? colour : lerp(colour, unity_FogColor.rgb * hidden, input.thick.y);

                return half4(colour, hidden);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
