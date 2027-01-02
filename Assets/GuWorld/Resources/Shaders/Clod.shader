// GU World's lumps: what a blow throws out of the ground and breaks off rock (Scripts/World/Living/Clods). Every one shows the
// earth it was torn from (Earth.hlsl), laid on from three sides in its own space. Drawn many at once: `_Lump` tells each its
// earth's number, how wet and how frozen it is, and a number of its own, by which no two show the same spot of the picture.
Shader "GuWorld/Clod"
{
    Properties
    {
        // For what is not drawn by Clods (a hummock in the marsh): the same for all of them.
        _Lump ("Earth, wet (less than nothing: dried), frozen, number", Vector) = (2, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Living.hlsl"

        UNITY_INSTANCING_BUFFER_START(Lumps)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Lump)
        UNITY_INSTANCING_BUFFER_END(Lumps)
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Mountain.hlsl"
            #include "Earth.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // Red: the side of a sod the grass grows on.
                half4 colour : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 away : TEXCOORD0;
                float3 own : TEXCOORD1;
                half3 normalOS : TEXCOORD2;
                half3 fog : TEXCOORD3;
                // The hue of what grows where it was torn out.
                half3 land : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float3 Sizes()
            {
                float4x4 m = UNITY_MATRIX_M;

                return float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22));
            }

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 size = Sizes();
                output.away = positionWS - _WorldSpaceCameraPos;
                output.own = input.positionOS.xyz * size;
                output.normalOS = normalize(input.normalOS / size);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.fog = half3(GuFar(positionWS, output.positionCS.z), GuSunAt(positionWS), input.colour.r);
                output.land = _GuCover.x == 0 ? half3(0.122, 0.184, 0.045) : (_GuYear.w > 0.5 ? _GuEarthHue.rgb : half3(1, 1, 1)) * SAMPLE_TEXTURE2D_LOD(_GuLand, sampler_GuLand, UNITY_MATRIX_M._m03_m23 / (GU_HALF * 2) + 0.5, 1).rgb;

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 lump = UNITY_ACCESS_INSTANCED_PROP(Lumps, _Lump);
                float3 positionWS = input.away + _WorldSpaceCameraPos;
                float3 own = input.own + lump.w * float3(7.31, 3.77, 5.13);
                half3 normal = normalize(input.normalOS);
                int n = (int)(lump.x + 0.5);
                // Torn out damp and dark, it dries where it lies.
                GuEarth earth = GuEarthAt(min(n, 11), own, ddx(input.own), ddy(input.own), normal, n == 10 || n == 11 ? 1 : 0.60 + 0.40 * saturate(-lump.y), half3(0, saturate(lump.y), lump.z));
                half3 albedo = earth.albedo * (0.62 + 0.5 * earth.high);

                // A coal, black with a bloom of ash on its upper side; a heap of ash with crumbs of coal in it.
                [branch] if (n > 12)
                {
                    half up = normalize(mul((float3x3)UNITY_MATRIX_M, normal)).y;
                    half fine = GuNoise(own * 75) * 0.6 + GuNoise(own * 190) * 0.4;
                    half grey = n > 13 ? smoothstep(0.30, 0.52, fine) : saturate(up * 1.4 - 0.35) * smoothstep(0.35, 0.75, fine) * 0.5;
                    // A heap of ash thins out to its rim: there the burnt ground shows through, and no edge is seen.
                    grey *= n > 13 ? smoothstep(0.004, 0.030, input.own.y / max(0.01, Sizes().y) + (fine - 0.5) * 0.02) : 1;
                    albedo = lerp(half3(0.0150, 0.0112, 0.0085) * (0.6 + fine), half3(0.205, 0.194, 0.172) * (0.45 + 0.6 * fine), grey);
                    earth.bump = 0;
                    earth.smooth = 0.15 * (1 - grey);
                }

                // The grass of a sod, bent and dusty.
                half grass = n < 2 ? smoothstep(0.45, 0.62, input.fog.z + (GuNoise(own * 40) - 0.5) * 0.5) : 0;
                albedo = lerp(albedo, input.land * (0.45 + 0.9 * GuNoise(own * float3(90, 30, 90))), grass);
                normal = normalize(normal + earth.bump * (1 - 0.6 * grass));
                float4x4 m = UNITY_MATRIX_M;
                float3 size = Sizes();
                half3 normalWS = normalize(normal.x * m._m00_m10_m20 / size.x + normal.y * m._m01_m11_m21 / size.y + normal.z * m._m02_m12_m22 / size.z);
                albedo *= 1 - 0.34 * GuDamp(positionWS);

                Light main = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, half4(1, 1, 1, 1));
                half lambert = saturate((dot(normalWS, main.direction) + 0.18) / 1.18);
                half3 light = main.color * input.fog.y * lambert * lerp(0.25, 1, main.shadowAttenuation);
                half3 ambient = max(half3(0, 0, 0), SampleSH(normalWS)) * 1.1;
                half shine = pow(saturate(dot(normalWS, normalize(main.direction - normalize(input.away)))), 24) * earth.smooth * earth.smooth;

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light extra = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
                    light += extra.color * extra.distanceAttenuation * saturate(dot(normalWS, extra.direction) * 0.5 + 0.5);
                LIGHT_LOOP_END
                #endif

                half3 colour = albedo * (light + ambient) + light * shine * 0.35;

                return half4(GuMisted(colour, input.fog.x), 1);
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
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vertex(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toLight = normalize(_LightPosition - positionWS);
                #else
                float3 toLight = _LightDirection;
                #endif

                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, TransformObjectToWorldNormal(input.normalOS), toLight)));
            }

            half4 Fragment() : SV_Target
            {
                return 0;
            }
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
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vertex(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);

                return TransformObjectToHClip(input.positionOS.xyz);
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
