// The bare mountain beyond the terrain's tiles, and the land and ranges round its square (MountainScene): the picture of
// the whole mountain with the light of its 8 m heights (Mountain.hlsl), or the ring's own colours by its corners
// (GU_RING). GU_HOLE: cut away where the ground's own tiles are up (_GuTilesUp, by the Streamer).
Shader "GuWorld/MountainFar"
{
    Properties
    {
        [Toggle(GU_RING)] _Ring("Colours by the corners", Float) = 0
        [Toggle(GU_HOLE)] _Hole("Cut away round the walker", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+455" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Ring;
            float _Hole;
        CBUFFER_END

        // Which of the ground's tiles are up (the Streamer's sheet), the sheet's corner (x, z) and one over its side.
        TEXTURE2D(_GuTilesUp);
        SAMPLER(gu_hole_point_clamp_sampler);
        float4 _GuTilesAt;

        void FarHole(float3 positionWS)
        {
            #ifdef GU_HOLE
            float2 over = (positionWS.xz - _GuTilesAt.xy) * _GuTilesAt.z;
            float up = all(abs(over - 0.5) < 0.5) ? SAMPLE_TEXTURE2D_LOD(_GuTilesUp, gu_hole_point_clamp_sampler, over, 0).r : 0;
            clip(0.5 - up * _GuTilesAt.w);
            #endif
        }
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
            #pragma multi_compile_local _ GU_RING
            #pragma multi_compile_local_fragment _ GU_HOLE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Mountain.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                #ifdef GU_RING
                float3 normalOS : NORMAL;
                half4 colour : COLOR;
                #endif
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                #ifdef GU_RING
                half3 normalWS : TEXCOORD1;
                half4 colour : COLOR;
                #endif
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                #ifdef GU_RING
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.colour = input.colour;
                #endif

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                FarHole(input.positionWS);
                float3 at = input.positionWS;
                half3 albedo;
                half3 normal;
                half smooth = 0;

                #ifdef GU_RING
                normal = normalize(input.normalWS);
                half3 hue = input.colour.rgb;

                // The year goes over them as over the mountain's own slopes; nobody has counted their trees: woods and meadows by large patches.
                [branch] if (_GuYear.w > 0.5)
                {
                    half woods = GuPatch(at.xz * 0.0031);
                    hue = GuHueOfYear(hue, half3(0.46 - 0.34 * woods, 0.22 + 0.40 * woods, 0.02 + 0.07 * GuPatch(at.xz * 0.0013 + 2.7)) * (1 - GuStony(hue)), at.y);
                }

                // Those hills are wooded: duller than meadows, grained by their crowns.
                albedo = lerp(dot(hue, half3(0.3, 0.59, 0.11)), hue, 0.72) * (0.80 + 0.36 * GuPatch(at.xz * 0.012)) * (0.66 + 0.62 * GuPatch(at.xz * 0.045));
                #else
                albedo = GuAfar(at, normal);
                #endif

                // Under deep snow the far rock has no ribs.
                normal = normalize(lerp(normal, half3(0, 1, 0), 0.35 * GuWeather(at, normal, 0, 0, albedo, smooth)));
                Light sun = GetMainLight();
                half lit = saturate(dot(normal, sun.direction)) * GuSunAt(at);
                half3 colour = albedo * (sun.color * lit + max(0, SampleSH(normal)));

                return half4(GuAir(colour, at), 1);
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
            #pragma multi_compile_local_fragment _ GU_HOLE

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vertex(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                FarHole(input.positionWS);

                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_local_fragment _ GU_HOLE

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vertex(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                FarHole(input.positionWS);

                return half4(0, 1, 0, 0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
