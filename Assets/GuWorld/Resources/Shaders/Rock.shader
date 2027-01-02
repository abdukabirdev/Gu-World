// GU World's stones: the mountain's own rock laid on from three sides in the stone's own space, so
// any shape wears it without texture coordinates and a piece broken off keeps its pattern. The
// vertices say where moss grows (red), how dark a hollow is (green) and which edges are worn pale
// (blue). The relief comes from the height map's slopes across the screen. Half-Lambert light with
// shadows, ambient from the sky, additional lights, fog. Instancing on.
Shader "GuWorld/Rock"
{
    Properties
    {
        [MainTexture] _BaseMap("Rock", 2D) = "gray" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _HeightMap("Rock height", 2D) = "gray" {}
        _MossMap("Moss", 2D) = "gray" {}
        _Tile("Metres a tile covers", Float) = 2.4
        _Moss("Moss where the vertices call for it", Range(0, 1)) = 1
        _Bump("Relief depth (m)", Range(0, 0.2)) = 0.05
        _Cutoff("Alpha cut-off", Range(0, 1)) = 0.5
        _Wrap("Light wrap (half-Lambert share)", Range(0, 1)) = 0.3
        _Ambient("Ambient share", Range(0, 2)) = 0.9
        _State("Burnt, wet, frozen (the living world)", Vector) = (0, 0, 0, 0)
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
            half _Moss;
            half _Tile;
            half _Bump;
            half4 _State;
        CBUFFER_END

        #include "Living.hlsl"

        TEXTURE2D(_HeightMap);
        TEXTURE2D(_MossMap);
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
            #pragma multi_compile_instancing
            // Drawn many at once they have no light probes of their own: with the arrays asked for, the sky's light came as nothing.
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap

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
                // From the eye, not from the middle of the map: five kilometres out a place is told no finer than half a millimetre,
                // and what two neighbouring dots of a near face differ by was lost (black dots on the rock a step away).
                float3 away : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                // The fog's share; the sun that comes past the clouds and the mountain.
                half2 fog : TEXCOORD3;
                half4 colour : COLOR;
                float3 own : TEXCOORD4;
                half3 normalOS : TEXCOORD5;
                // What became of the ground it lies on.
                half4 ground : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.away = positionWS - _WorldSpaceCameraPos;
                // The pattern keeps its size whatever the stone's scale.
                output.own = input.positionOS.xyz * length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                output.normalOS = input.normalOS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.fog = half2(GuFar(positionWS, output.positionCS.z), GuSunAt(positionWS));
                output.colour = input.colour;
                output.ground = GuGroundAt(positionWS.xz);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 positionWS = input.away + _WorldSpaceCameraPos;
                half4 state = GuBeside(_State, input.ground, input.normalWS.y, 0);
                float3 at = input.own / _Tile;
                // Where a facet stands edge on to a side, that side is left out: near a stone's upper edge its rounded normal looks up while the face itself
                // falls sheer, and the picture laid from above ran down it in long smears.
                float3 facet = cross(ddy(input.own), ddx(input.own));
                facet = abs(facet) / max(1e-12, length(facet));
                float3 share = pow(abs(normalize(input.normalOS)), 5) * smoothstep(0.10, 0.42, facet) + 0.01 * facet;
                share /= share.x + share.y + share.z;
                half3 rock = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, at.zy).rgb * share.x + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, at.xz).rgb * share.y + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, at.xy).rgb * share.z;
                half height0 = SAMPLE_TEXTURE2D(_HeightMap, sampler_BaseMap, at.zy).r * share.x + SAMPLE_TEXTURE2D(_HeightMap, sampler_BaseMap, at.xz).r * share.y + SAMPLE_TEXTURE2D(_HeightMap, sampler_BaseMap, at.xy).r * share.z;
                float broad = GuNoise(input.own * 0.9);
                rock *= _BaseColor.rgb * (0.78 + 0.44 * broad) * GuRockKind(positionWS).rgb * 2;
                rock *= 1 + 0.75 * saturate((input.colour.b - 0.53) * 4.5) * _Moss;

                // Moss on the backs and in the hollows, creeping out of the cracks.
                half cover = _Moss * saturate((input.colour.r * 2 - 0.9 + (0.5 - height0) * 0.6 + (GuNoise(input.own * 4.3) - 0.5) * 0.9) * 3);
                half3 moss = 0;
                float3 lx = ddx(input.own) * 0.8, ly = ddy(input.own) * 0.8;

                // From three sides too: from above alone it hung down the walls in long green threads.
                [branch] if (cover > 0.004)
                {
                    float3 q = input.own * 0.8;
                    half3 by = saturate(share - 0.08);
                    by /= by.x + by.y + by.z;

                    [branch] if (by.x > 0)
                    {
                        moss += SAMPLE_TEXTURE2D_GRAD(_MossMap, sampler_BaseMap, q.zy, lx.zy, ly.zy).rgb * by.x;
                    }

                    [branch] if (by.y > 0)
                    {
                        moss += SAMPLE_TEXTURE2D_GRAD(_MossMap, sampler_BaseMap, q.xz, lx.xz, ly.xz).rgb * by.y;
                    }

                    [branch] if (by.z > 0)
                    {
                        moss += SAMPLE_TEXTURE2D_GRAD(_MossMap, sampler_BaseMap, q.xy, lx.xy, ly.xy).rgb * by.z;
                    }
                }

                // The mountain's moss is no brighter than its meadows.
                moss = _GuCover.x == 0 ? moss : lerp(dot(moss, half3(0.3, 0.59, 0.11)), moss, 0.58) * 0.82;
                half shade = lerp(1, 0.2 + 0.8 * input.colour.g, _Moss);
                half3 albedo = GuTouched(lerp(rock, moss, cover * saturate(1 - state.x * 2)) * shade, state, input.own);
                float height = lerp(height0, 0.75, cover * 0.7) * _Bump;

                // The relief: the normal turned by the height's slopes across the screen (no tangents needed).
                float3 normal = normalize(input.normalWS);
                float3 dpx = ddx(input.away);
                float3 dpy = ddy(input.away);
                float3 r1 = cross(dpy, normal);
                float3 r2 = cross(normal, dpx);
                float det = dot(dpx, r1);
                half2 steps = half2(ddx(height), ddy(height));
                float3 dx = ddx(at), dy = ddy(at);

                // Near by every dot of the screen asks for its own slope.
                [branch] if (input.positionCS.w < 12)
                {
                    uint wide, tall;
                    _HeightMap.GetDimensions(wide, tall);
                    half2 own = 0;

                    [branch] if (share.x > 0.05)
                    {
                        own += GuSteps(TEXTURE2D_ARGS(_HeightMap, sampler_BaseMap), at.zy, dx.zy, dy.zy, wide, 1.5) * share.x;
                    }

                    [branch] if (share.y > 0.05)
                    {
                        own += GuSteps(TEXTURE2D_ARGS(_HeightMap, sampler_BaseMap), at.xz, dx.xz, dy.xz, wide, 1.5) * share.y;
                    }

                    [branch] if (share.z > 0.05)
                    {
                        own += GuSteps(TEXTURE2D_ARGS(_HeightMap, sampler_BaseMap), at.xy, dx.xy, dy.xy, wide, 1.5) * share.z;
                    }

                    steps = lerp(own * ((1 - cover * 0.7) * _Bump), steps, smoothstep(9, 12, input.positionCS.w));
                }

                float3 slope = sign(det) * (steps.x * r1 + steps.y * r2);
                normal = normalize((abs(det) + 1e-12) * normal - slope);

                albedo = GuCovered(albedo, positionWS, normal.y, 0.38);
                float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
                Light main = GetMainLight(shadowCoord, positionWS, half4(1, 1, 1, 1));
                half lambert = dot(normal, main.direction);
                half wrapped = saturate((lambert + _Wrap) / (1 + _Wrap));
                half3 light = main.color * main.distanceAttenuation * input.fog.y * wrapped * lerp(0.3, 1, main.shadowAttenuation);
                // The light the mountain's own ground gives back comes to its stones too: their shaded side is not black.
                half3 ambient = max(half3(0, 0, 0), SampleSH(normal)) * (_GuCover.x == 0 ? _Ambient : _Ambient * 1.3);

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light extra = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
