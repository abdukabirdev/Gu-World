// The bare mountain's terrain near the walker: all its layers in one pass (the engine's own Terrain Lit draws the ground
// once for every four), rock from the side it faces, and from some 200 m on the very picture the far land wears
// (Mountain.hlsl), so there is no edge between them. The weights are the tile's own alphamaps (Scripts/World/Streamer).
Shader "GuWorld/MountainGround"
{
    Properties
    {
        [NoScaleOffset] _Weights0("Grass, floor, rock, scree", 2D) = "red" {}
        [NoScaleOffset] _Weights1("Moss, soil, mud", 2D) = "black" {}
        [HideInInspector] _TerrainHolesTexture("Holes", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+445" "TerrainCompatible" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Weights0_TexelSize;
        CBUFFER_END

        TEXTURE2D(_Weights0); SAMPLER(sampler_Weights0);
        TEXTURE2D(_Weights1);
        TEXTURE2D(_TerrainHolesTexture); SAMPLER(sampler_TerrainHolesTexture);

        void Holes(float2 uv)
        {
            #ifdef _ALPHATEST_ON
            clip(SAMPLE_TEXTURE2D(_TerrainHolesTexture, sampler_TerrainHolesTexture, uv).r == 0 ? -1 : 1);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #pragma multi_compile_fog
            // The shine is told outright (surface.specular), 0.04 as any ground has it.
            #define _SPECULAR_SETUP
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
                // From the eye: see Rock.shader.
                float3 away : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.away = positionWS - _WorldSpaceCameraPos;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                Holes(input.uv);
                float3 at = input.away + _WorldSpaceCameraPos;
                // Deep under the pool the bed is not seen through the water: nothing is painted there.
                half sunk = _GuPool.z > 0 && distance(at.xz, _GuPool.xy) < 62 ? smoothstep(3.4, 5.2, _GuPool.z - at.y) : 0;
                const half4 dark = half4(0.006, 0.020, 0.021, 1);

                [branch] if (sunk > 0.995)
                {
                    return dark;
                }

                half3 up = normalize(input.normalWS);
                float d = length(input.away);
                float afar = smoothstep(85, 230, d);
                half3 albedo = 0;
                half3 normal = up;
                half smooth = 0;
                half gleam = 1;

                [branch] if (afar < 0.995)
                {
                    float2 over = (input.uv * (_Weights0_TexelSize.zw - 1) + 0.5) * _Weights0_TexelSize.xy;
                    half4 a = SAMPLE_TEXTURE2D_LOD(_Weights0, sampler_Weights0, over, 0);
                    half4 b = SAMPLE_TEXTURE2D_LOD(_Weights1, sampler_Weights0, over, 0);
                    GuFace face = GuNear(at, input.away, up, a, b);
                    albedo = face.albedo;
                    smooth = face.smooth;
                    gleam = face.gleam;
                    normal = normalize(half3(up.x + face.lie.x, up.y, up.z + face.lie.y));
                }

                [branch] if (afar > 0.005)
                {
                    half3 lies;
                    half3 picture = GuAfar(at, lies);
                    albedo = lerp(albedo, picture, afar);
                    normal = normalize(lerp(normal, lies, afar));
                    smooth *= 1 - afar;
                    gleam = lerp(gleam, 1 - 0.7 * GuBog(at), afar);
                }

                GuWeather(at, up, albedo, smooth);
                InputData inputData = (InputData)0;
                inputData.positionWS = at;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normal;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(at);
                inputData.shadowCoord = TransformWorldToShadowCoord(at);
                inputData.bakedGI = SampleSH(normal);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);
                SurfaceData surface = (SurfaceData)0;
                // The clouds' and the mountain's own shadow take the sun away, not the sky.
                half sun = GuSunAt(at);
                surface.albedo = albedo;
                surface.smoothness = smooth;
                // Rain makes all of it shine.
                surface.specular = 0.04 * lerp(gleam, 1, saturate(_GuCover.z));
                surface.occlusion = 1;
                surface.alpha = 1;
                half4 colour = UniversalFragmentPBR(inputData, surface);
                half3 sky = inputData.bakedGI * albedo;
                colour.rgb = lerp(min(sky, colour.rgb), colour.rgb, sun);

                return lerp(half4(GuAir(colour.rgb, at), 1), dark, sunk);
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

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vertex(float4 positionOS : POSITION, float3 normalOS : NORMAL, float2 uv : TEXCOORD0)
            {
                float3 positionWS = TransformObjectToWorld(positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toLight = normalize(_LightPosition - positionWS);
                #else
                float3 toLight = _LightDirection;
                #endif

                Varyings output;
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, toLight)));
                output.uv = uv;

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                Holes(input.uv);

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

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vertex(float4 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(positionOS.xyz));
                output.uv = uv;

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                Holes(input.uv);

                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
            };

            Varyings Vertex(float4 positionOS : POSITION, float3 normalOS : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(positionOS.xyz));
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                output.uv = uv;

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                Holes(input.uv);

                return half4(normalize(input.normalWS), 0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
