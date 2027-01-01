// GU World's trees: the bark. A tiling bark texture with its height map, moss laid over it by a
// weight in the vertices' red (and the moss's own height, so it creeps in from the hollows), shaded
// by the vertices' green (the damp dark between buttresses, the dim inside of the crown). The
// relief is lit from the height maps themselves — bumped by their screen-space slopes, so the
// mesh needs no tangents. Half-Lambert light with the main light's shadows, ambient from the sky,
// additional lights, fog. Instancing on: the woods are drawn in batches.
Shader "GuWorld/TreeBark"
{
    Properties
    {
        [MainTexture] _BaseMap("Bark", 2D) = "gray" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _HeightMap("Bark height", 2D) = "gray" {}
        _MossMap("Moss", 2D) = "gray" {}
        _MossHeight("Moss height", 2D) = "gray" {}
        _MossTile("Moss tiles per bark tile", Range(0.5, 4)) = 1.7
        _Bump("Relief depth (m)", Range(0, 0.2)) = 0.06
        _Cutoff("Alpha cut-off", Range(0, 1)) = 0.5
        _Wrap("Light wrap (half-Lambert share)", Range(0, 1)) = 0.3
        _Ambient("Ambient share", Range(0, 2)) = 0.9
        _State("Burnt, wet, frozen (the living world)", Vector) = (0, 0, 0, 0)
        _Fire("How it glows; from what height to what height it has burnt", Vector) = (0, 0, 0, 0)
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
            half _MossTile;
            half _Bump;
            half4 _State;
            float4 _Fire;
        CBUFFER_END

        #include "Living.hlsl"

        TEXTURE2D(_HeightMap);
        TEXTURE2D(_MossMap);
        TEXTURE2D(_MossHeight);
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
                // From the eye: see Rock.shader.
                float3 away : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                // The fog's share; the sun that comes past the clouds and the mountain.
                half2 fog : TEXCOORD3;
                half4 colour : COLOR;
                float3 own : TEXCOORD4;
                // What became of the ground at its foot, and how high over the foot this is.
                half4 ground : TEXCOORD5;
                half high : TEXCOORD6;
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
                float3 foot = TransformObjectToWorld(float3(0, 0, 0));
                positionWS += GuShock(foot, positionWS.y - foot.y, 1);
                output.away = positionWS - _WorldSpaceCameraPos;
                output.own = input.positionOS.xyz;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.fog = half2(GuFar(positionWS, output.positionCS.z), GuSunAt(positionWS));
                output.colour = input.colour;
                output.high = positionWS.y - foot.y;
                output.ground = output.high < 3 ? GuGroundAt(positionWS.xz) : 0;

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 positionWS = input.away + _WorldSpaceCameraPos;
                // Whole times round the trunk, whatever its picture: no seam.
                float2 uv = input.uv * _BaseMap_ST.xy;
                float2 mossUV = input.uv * _MossTile;
                half3 bark = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * _BaseColor.rgb;
                half barkHeight = SAMPLE_TEXTURE2D(_HeightMap, sampler_BaseMap, uv).r;
                half3 moss = SAMPLE_TEXTURE2D(_MossMap, sampler_BaseMap, mossUV).rgb;
                // The mountain's moss is no brighter than its meadows.
                moss = _GuCover.x == 0 ? moss : lerp(dot(moss, half3(0.3, 0.59, 0.11)), moss, 0.58) * 0.82;
                half mossHeight = SAMPLE_TEXTURE2D(_MossHeight, sampler_BaseMap, mossUV).r;

                // Moss where the vertices call for it, creeping up out of the bark's hollows first.
                half cover = saturate((input.colour.r * 2 - 1 + (mossHeight - 0.5) * 0.9 + (0.5 - barkHeight) * 0.5) * 3 + 0.5);
                half4 state = GuBeside(GuClimbed(_State, _Fire, input.own), input.ground, input.normalWS.y, input.high);
                half3 albedo = GuTouched(lerp(bark, moss, cover * saturate(1 - state.x * 2)) * input.colour.g, state, input.own);
                // The relief is read a step coarser than the picture: between two dots its finest grain is only noise, and the sun made black specks of it.
                half barkLies = SAMPLE_TEXTURE2D_BIAS(_HeightMap, sampler_BaseMap, uv, 1.6).r;
                half mossLies = SAMPLE_TEXTURE2D_BIAS(_MossHeight, sampler_BaseMap, mossUV, 1.6).r;
                half coverLies = saturate((input.colour.r * 2 - 1 + (mossLies - 0.5) * 0.9 + (0.5 - barkLies) * 0.5) * 3 + 0.5);
                float height = lerp(barkLies, 0.55 + mossLies * 0.45, coverLies) * _Bump;

                // Up against the trunk one dot of the picture covers many of the screen's, and its steps showed as a grid:
                // there the relief gives way to a finer grain.
                uint wide, tall;
                _HeightMap.GetDimensions(wide, tall);
                half close = 1 - saturate(1.25 * min(length(float2(ddx(uv.x), ddy(uv.x))) * wide, length(float2(ddx(uv.y), ddy(uv.y))) * tall));
                half grain = SAMPLE_TEXTURE2D_BIAS(_MossHeight, sampler_BaseMap, mossUV * 2.7, 0.7).r;
                height = lerp(height, grain * _Bump * 0.2, close);
                albedo *= 1 + (grain - 0.5) * 0.6 * close;

                // The relief: the normal turned by the height's slopes across the screen (no tangents needed).
                float3 normal = normalize(input.normalWS);
                float3 dpx = ddx(input.away);
                float3 dpy = ddy(input.away);
                float3 r1 = cross(dpy, normal);
                float3 r2 = cross(normal, dpx);
                float det = dot(dpx, r1);
                half2 steps = half2(ddx(height), ddy(height));
                float2 dx = ddx(uv), dy = ddy(uv);
                float2 mx = ddx(mossUV), my = ddy(mossUV);

                // Near by every dot of the screen asks for its own slope.
                [branch] if (input.positionCS.w < 15)
                {
                    uint mossWide, mossTall;
                    _MossHeight.GetDimensions(mossWide, mossTall);
                    half2 own = 0;

                    [branch] if (coverLies < 0.98)
                    {
                        own += GuSteps(TEXTURE2D_ARGS(_HeightMap, sampler_BaseMap), uv, dx, dy, wide, 3) * (1 - coverLies);
                    }

                    [branch] if (coverLies > 0.02)
                    {
                        own += GuSteps(TEXTURE2D_ARGS(_MossHeight, sampler_BaseMap), mossUV, mx, my, mossWide, 3) * (0.45 * coverLies);
                    }

                    own *= 1 - close;

                    [branch] if (close > 0.02)
                    {
                        own += GuSteps(TEXTURE2D_ARGS(_MossHeight, sampler_BaseMap), mossUV * 2.7, mx * 2.7, my * 2.7, mossWide, 1.6) * (0.2 * close);
                    }

                    steps = lerp(own * _Bump, steps, smoothstep(11, 15, input.positionCS.w));
                }

                // Metres to a tile of the picture: on a thin bough it is small, and relief as deep as the trunk's stood on it in black and white stripes.
                float tile = sqrt(length(cross(dpx, dpy)) / max(1e-9, abs(dx.x * dy.y - dx.y * dy.x)));
                steps *= saturate(tile / 1.2);
                float3 slope = sign(det) * (steps.x * r1 + steps.y * r2) / max(1e-9, abs(det));
                // No steeper than bark is.
                slope *= min(1, 1.3 / max(1e-4, length(slope)));
                normal = normalize(normal - slope);

                albedo = GuAshen(albedo, state, normal.y, input.own);
                albedo = GuCoveredBough(albedo, positionWS, normal.y, 0.35);
                float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
                Light main = GetMainLight(shadowCoord, positionWS, half4(1, 1, 1, 1));
                half lambert = dot(normal, main.direction);
                half wrapped = saturate((lambert + _Wrap) / (1 + _Wrap));
                half3 light = main.color * main.distanceAttenuation * input.fog.y * wrapped * lerp(0.3, 1, main.shadowAttenuation);
                half3 ambient = max(half3(0, 0, 0), SampleSH(normal)) * _Ambient;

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

                half3 colour = albedo * (light + ambient) + GuEmbers(state, _Fire, input.own, smoothstep(0.30, 0.10, barkHeight));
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
