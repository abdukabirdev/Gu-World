// The white man (Scripts/World/Living/WhiteMan): smooth white shells with thin dark joints between them. What was done to him is seen on
// him: soot, frost, water. Its second picture place holds the corner as it stands at rest, so that the stains go with the skin.
Shader "GuWorld/Mannequin"
{
    Properties
    {
        _BaseColor("His shell", Color) = (0.74, 0.74, 0.73, 1)
        _Soot("Soot on him", Range(0, 1)) = 0
        _Frost("Frost on him", Range(0, 1)) = 0
        _Wet("How wet he is", Range(0, 1)) = 0
        _Indoors("How much of the day is shut out", Range(0, 1)) = 0
        _BaseMap("Not used", 2D) = "white" {}
        _Cutoff("Alpha cut-off", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Soot;
            half _Frost;
            half _Wet;
            half _Indoors;
            half _Cutoff;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Living.hlsl"
            #include "Mountain.hlsl"

            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 seams : TEXCOORD0;
                float3 own : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 seams : TEXCOORD2;
                float4 own : TEXCOORD3;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.seams = input.seams;
                output.own = float4(input.own, GuFar(output.positionWS, output.positionCS.z));

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 at = input.positionWS;
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(at);

                // The joints: a thin gap, and the shells' edges that turn into it.
                float3 cuts = abs(input.seams.xyz);
                float cut = min(cuts.x, min(cuts.y, cuts.z));
                float thin = max(0.0030, fwidth(cut) * 0.8);
                half joint = 1 - smoothstep(thin * 0.5, thin, cut);
                half turned = 1 - smoothstep(0.002, 0.015, cut);

                half grain = GuNoise(input.own.xyz * 11) * 0.62 + GuNoise(input.own.xyz * 37) * 0.38;
                half soot = saturate((_Soot * 1.55 - 0.15 - grain * 0.8) * 2.2);
                half frost = saturate((_Frost * 1.9 - 0.35 - (1 - grain) * 0.9 + normal.y * 0.3 * _Frost) * 1.8);
                // Water runs down him in strands.
                half runs = GuNoise(float3(input.own.x * 26, input.own.y * 3.4 + _Time.y * 0.35, input.own.z * 26));
                half wet = _Wet * (0.55 + 0.45 * smoothstep(0.35, 0.65, runs)) * (1 - frost);

                half3 albedo = _BaseColor.rgb * (1 - 0.22 * wet);
                albedo = lerp(albedo, half3(0.026, 0.023, 0.021) * (0.7 + 0.8 * grain), soot * 0.93);
                albedo = lerp(albedo, half3(0.72, 0.80, 0.86), frost);
                albedo *= (1 - 0.34 * turned) * (1 - 0.93 * joint);
                half smooth = lerp(lerp(0.50, 0.12, soot), 0.92, wet);
                smooth = lerp(smooth, 0.30, frost) * (1 - 0.9 * joint);
                normal = normalize(normal + (half3(GuNoise(input.own.xyz * 70), GuNoise(input.own.xyz * 70 + 19), GuNoise(input.own.xyz * 70 + 43)) - 0.5) * (0.30 * frost + 0.16 * wet));

                half open = (0.52 + 0.48 * saturate(input.seams.w)) * (1 - 0.6 * joint);
                half day = 1 - _Indoors;
                Light main = GetMainLight(TransformWorldToShadowCoord(at), at, half4(1, 1, 1, 1));
                half3 sun = main.color * main.distanceAttenuation * GuSunAt(at) * day;
                half falls = dot(normal, main.direction);
                half shade = lerp(0.10, 1, main.shadowAttenuation);
                half3 light = sun * saturate((falls + 0.16) / 1.16) * shade;
                half3 around = max(half3(0, 0, 0), SampleSH(normal)) * (_GuCover.x == 0 ? 1 : 1.25) * open;
                // What the ground gives back to him from below.
                around += sun * half3(0.090, 0.088, 0.062) * saturate(0.45 - normal.y * 0.55) * open;

                half tight = exp2(9 * smooth + 2);
                half3 shines = sun * shade * pow(saturate(dot(normal, normalize(main.direction + view))), tight) * (tight * 0.040 + 0.32) * 0.055 * saturate(falls * 6);

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = at;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light extra = GetAdditionalLight(lightIndex, at, half4(1, 1, 1, 1));
                    light += extra.color * extra.distanceAttenuation * saturate(dot(normal, extra.direction) * 0.6 + 0.4) * open;
                LIGHT_LOOP_END
                #endif

                // Smooth things take a little of the sky at their edge.
                half3 top = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 low = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                half3 back = reflect(-view, normal);
                half edge = 0.03 + 0.75 * pow(1 - saturate(dot(normal, view)), 5);
                half3 mirrors = lerp(low * saturate(1 + back.y * 2.5), top, saturate(back.y * 1.3)) * edge * smooth * open * day;

                half3 colour = albedo * (light + around) + shines + mirrors;

                return half4(GuMisted(colour, input.own.w), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
