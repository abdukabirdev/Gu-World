// What grows in a cave and gives light: orchids, crystals, mushrooms. The vertices carry their colour and how much of it is light of its own
// (alpha); they breathe slowly, each in its own time.
Shader "GuWorld/Glimmer"
{
    Properties
    {
        _CaveLight("Light", 3D) = "black" {}
        _CaveFrom("The box of light: its corner", Vector) = (0, 0, 0, 0)
        _CaveSize("One over its sides", Vector) = (1, 1, 1, 0)
        _Hue("The glow", Color) = (1, 1, 1, 1)
        _Sways("How far it sways, metres", Float) = 0
        _Clear("How glassy", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CaveFrom;
                float4 _CaveSize;
                half4 _Hue;
                float _Sways;
                half _Clear;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"
            #include "Cave.hlsl"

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
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half2 fog : TEXCOORD2;
                half4 colour : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 foot = TransformObjectToWorld(float3(0, 0, 0));
                float own = frac(dot(foot, float3(0.371, 0.137, 0.529)));
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS.xz += sin(_Time.y * (0.7 + own * 0.5) + own * 40 + float2(0, 1.7)) * (_Sways * input.positionOS.y * input.positionOS.y);
                output.positionWS = positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(positionWS);
                // One breathes in while another breathes out.
                output.fog = half2(GuFar(positionWS, output.positionCS.z), 0.82 + 0.18 * sin(_Time.y * (0.5 + own) + own * 50));
                output.colour = input.colour;

                return output;
            }

            half4 Fragment(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 normal = normalize(input.normalWS) * (front ? 1 : -1);
                float3 look = normalize(_WorldSpaceCameraPos - input.positionWS);
                half4 lit = GuCave(input.positionWS + normal * 0.2, _CaveFrom.xyz, _CaveSize.xyz);
                half3 light = lit.rgb * 0.7 + _GuCaveSky.rgb * lit.a + 0.004;

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light extra = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
                    light += extra.color * extra.distanceAttenuation * saturate(dot(normal, extra.direction) * 0.5 + 0.5);
                LIGHT_LOOP_END
                #endif

                half facing = saturate(dot(normal, look));
                half own = input.colour.a * input.fog.y;
                // A crystal is lit from within: brighter where one looks through more of it, with a sharp rim.
                half within = lerp(1, 0.45 + 0.8 * facing * facing + 0.9 * pow(1 - facing, 5), _Clear);
                half3 colour = input.colour.rgb * light + input.colour.rgb * _Hue.rgb * (own * within * 1.15);
                colour += _Clear * lit.rgb * 0.30 * pow(1 - facing, 3);

                return half4(GuCaveAir(colour, lit, distance(_WorldSpaceCameraPos, input.positionWS), input.fog.x), 1);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
