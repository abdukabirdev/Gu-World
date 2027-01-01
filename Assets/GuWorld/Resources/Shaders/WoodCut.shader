// GU World's cut wood: the face a blade or a break leaves on a trunk. The cut's mesh lays its middle at
// (0.5, 0.5) and its bark at the rim (Core/Living/MeshCut), so the rings are drawn from there: uneven
// years, darker heartwood, sap under a rim of bark, cracks toward the middle. A bamboo stem is hollow.
Shader "GuWorld/WoodCut"
{
    Properties
    {
        [MainColor] _BaseColor("Sapwood", Color) = (0.78, 0.62, 0.40, 1)
        _Heart("Heartwood", Color) = (0.50, 0.30, 0.17, 1)
        _Bark("Bark", Color) = (0.13, 0.10, 0.08, 1)
        _Years("Rings across the radius", Range(4, 60)) = 22
        _Hollow("Hollow share of the radius", Range(0, 0.95)) = 0
        _Torn("Torn, not cut", Range(0, 1)) = 0
        _State("Burnt, wet, frozen", Vector) = (0, 0, 0, 0)
        _Fire("How it glows; from what height to what height it has burnt", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _Heart;
            half4 _Bark;
            half4 _State;
            float4 _Fire;
            half _Years;
            half _Hollow;
            half _Torn;
        CBUFFER_END

        #include "Living.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Mountain.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                float3 own : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.own = input.positionOS.xyz;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 to = (input.uv - 0.5) * 2;
                float around = atan2(to.y, to.x);
                float wobble = GuNoise(float3(to * 3.1, 1)) * 0.09 + GuNoise(float3(to * 9.0, 4)) * 0.03;
                float r = length(to) * (1.05 + wobble);

                // A bamboo's wall is all there is of it.
                float inside = smoothstep(_Hollow - 0.05, _Hollow, r) + step(_Hollow, 0.01);
                float year = r * _Years + GuNoise(float3(r * 7, 0, 0)) * 1.4;
                float ring = smoothstep(0.55, 0.95, frac(year)) * (0.5 + 0.5 * GuNoise(float3(floor(year), 3, 0)));
                half3 albedo = lerp(_Heart.rgb, _BaseColor.rgb, smoothstep(0.30, 0.72, r));
                albedo *= 1 - 0.36 * ring;

                // Cracks run in from the bark; a torn end is all splinters along the grain.
                float crack = smoothstep(0.93, 0.99, GuNoise(float3(around * 3.5, r * 1.2, 9)) + 0.25 * r - 0.12);
                albedo *= 1 - 0.7 * crack;
                float fibres = GuNoise(float3(input.uv * float2(46, 9), 2));
                albedo = lerp(albedo, albedo * (0.55 + 0.75 * fibres), 0.25 + 0.75 * _Torn);
                albedo = lerp(albedo, _Bark.rgb, smoothstep(0.93, 0.97, r));
                albedo = lerp(half3(0.02, 0.016, 0.012), albedo, saturate(inside));
                half4 state = GuClimbed(_State, _Fire, input.own);
                albedo = GuTouched(albedo, state, input.own);

                half3 normal = normalize(input.normalWS);
                normal = dot(normal, GetWorldSpaceNormalizeViewDir(input.positionWS)) < 0 ? -normal : normal;
                Light main = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1, 1, 1, 1));
                half lambert = saturate((dot(normal, main.direction) + 0.3) / 1.3);
                half3 light = main.color * lambert * lerp(0.3, 1, main.shadowAttenuation) + max(half3(0, 0, 0), SampleSH(normal)) * 0.9;
                half3 colour = GuMisted(albedo * light + GuEmbers(state, _Fire, input.own, saturate(crack + smoothstep(0.86, 0.97, r) * 0.8)), input.fog);

                return half4(colour, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            float4 Vertex(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 Fragment() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
