// GU World's shapes made in code (boulders, shrubs, reeds, bridges, the far land): lit, their
// colour from their vertices times an optional texture and colour, soft half-Lambert light with
// the main light's shadows, ambient from the sky, fog. Instancing on, for the far woods drawn in
// batches. Found by name (GuWorld/VertexLit), so it lives in Resources and the build keeps it.
Shader "GuWorld/VertexLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Colour", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha cut-off", Range(0, 1)) = 0.5
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha clip", Float) = 0
        _Wrap("Light wrap (half-Lambert share)", Range(0, 1)) = 0.35
        _Ambient("Ambient share", Range(0, 2)) = 0.9
        _Sway("Sway in the wind (by height)", Range(0, 0.2)) = 0
        [Toggle] _Seen("Vertex colours as the eye sees them (from Blender)", Float) = 0
        _Through("How much of the light comes through it (a leaf)", Range(0, 1)) = 0
        _Blooms("Petals: from which day of the year to which they are out (x, y); the fruits after them (z, w); nought: always", Vector) = (0, 0, 0, 0)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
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
            half _Cutoff;
            half _Wrap;
            half _Ambient;
            half _Sway;
            half _Seen;
            half _Through;
            float4 _Blooms;
        CBUFFER_END

        #include "Living.hlsl"

        // Plants lean with the wind: more at the top, a slow wave across the world.
        float3 Swayed(float3 positionOS, float3 positionWS)
        {
            float wave = sin(_Time.y * 1.3 + positionWS.x * 0.11 + positionWS.z * 0.07) + 0.4 * sin(_Time.y * 2.9 + positionWS.z * 0.23);
            positionWS.x += wave * _Sway * max(0, positionOS.y);
            positionWS.z += wave * _Sway * 0.6 * max(0, positionOS.y);

            // Only what sways gives way to a blow (grass, reeds, shrubs; not boulders and bridges).
            if (_Sway > 0.001)
            {
                float3 foot = TransformObjectToWorld(float3(0, 0, 0));
                positionWS += GuShock(foot, positionWS.y - foot.y, 0);
            }

            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            // Drawn many at once they have no light probes of their own: with the arrays asked for, the sky's light came as nothing.
            #pragma instancing_options nolightprobe nolightmap

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Mountain.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                // The fog's share; the sun that comes past the clouds and the mountain.
                half2 fog : TEXCOORD3;
                half4 colour : COLOR;
                // Where it is on its bush; how many of the petals (or fruits) are out.
                float4 own : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // A share of them between two days, a day to come and a day to go.
            half Out(float2 days, float d)
            {
                return days.y > days.x ? saturate((d - days.x + 0.5) * 0.8) * saturate((days.y + 0.5 - d) * 0.8) : 0;
            }

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS = Swayed(input.positionOS.xyz, positionWS);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fog = half2(GuFar(positionWS, output.positionCS.z), GuSunAt(positionWS));
                output.colour = half4(lerp(input.colour.rgb, input.colour.rgb * (input.colour.rgb * (input.colour.rgb * 0.305306011 + 0.682171111) + 0.012522878), _Seen), input.colour.a);
                output.own = float4(input.positionOS.xyz, 1);

                [branch] if (_Blooms.y + _Blooms.w > 0.01 && _GuYear.w > 0.5)
                {
                    // Spring climbs the slopes, autumn comes down them, a day for every 300 m.
                    float high = (TransformObjectToWorld(float3(0, 0, 0)).y - 770) / 300;
                    half petals = Out(_Blooms.xy, _GuYear.x - high), fruits = Out(_Blooms.zw, _GuYear.x + high);
                    output.own.w = max(petals, fruits);
                    // Where the rose had its petals there are hips.
                    output.colour.rgb = _Blooms.y > 0.01 && fruits > petals ? half3(0.42, 0.028, 0.012) * (0.55 + dot(output.colour.rgb, half3(0.3, 0.5, 0.2))) : output.colour.rgb;
                    // None of them: nothing is drawn.
                    output.positionCS = output.own.w < 0.01 ? float4(2, 2, 2, 1) : output.positionCS;
                }

                return output;
            }

            half4 Fragment(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 texel = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap)) * _BaseColor;
                Alpha(texel.a, half4(1, 1, 1, 1), _Cutoff);

                [branch] if (input.own.w < 0.99)
                {
                    clip(input.own.w - GuHash(floor(input.own.xyz * 11) + 0.37));
                }

                half3 albedo = texel.rgb * input.colour.rgb;
                half3 normal = normalize(input.normalWS) * IS_FRONT_VFACE(face, 1, -1);
                albedo = GuCovered(albedo, input.positionWS, normal.y, 0.25);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light main = GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1));
                half lambert = dot(normal, main.direction);
                half wrapped = saturate((lambert + _Wrap) / (1 + _Wrap));
                half3 light = main.color * main.distanceAttenuation * input.fog.y * wrapped * lerp(0.35, 1, main.shadowAttenuation);
                half3 ambient = max(half3(0, 0, 0), SampleSH(normal)) * _Ambient;

                // A leaf in the air against the sky: the sun shines through it in its own colour. Lit from its near side alone it was a black speck.
                [branch] if (_Through > 0.01)
                {
                    light += main.color * main.distanceAttenuation * input.fog.y * lerp(0.35, 1, main.shadowAttenuation) * (_Through * saturate(0.25 - lambert));
                    ambient = max(ambient, _Through * max(half3(0, 0, 0), SampleSH(-normal)) * _Ambient);
                }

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

                half3 colour = albedo * (light + ambient);
                colour = GuMisted(colour, input.fog.x);

                return half4(colour, 1);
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile_instancing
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
