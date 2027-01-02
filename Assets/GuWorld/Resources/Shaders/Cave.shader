// The walls, the floor and the outcrop of a cave. The rock is laid on from three sides as on the stones; the light is the cave's own
// (Cave.hlsl), with the day at the mouth and the lamp one carries. Wet stone gives back the light before it. The vertices say how wet a
// place is (red), how open (green), how level and trodden (blue).
Shader "GuWorld/Cave"
{
    Properties
    {
        _BaseMap("Rock", 2D) = "gray" {}
        _HeightMap("Rock height", 2D) = "gray" {}
        _CaveLight("Light", 3D) = "black" {}
        _CaveFrom("The box of light: its corner", Vector) = (0, 0, 0, 0)
        _CaveSize("One over its sides", Vector) = (1, 1, 1, 0)
        _Hue("What the stone is tinted with", Color) = (1, 1, 1, 1)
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
            float4 _CaveFrom;
            float4 _CaveSize;
            half4 _Hue;
            half _Cutoff;
        CBUFFER_END

        #include "Living.hlsl"

        TEXTURE2D(_HeightMap);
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
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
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
                // From the eye: see Rock.shader.
                float3 away : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                // From the corner of the box of light: small numbers, so the pattern does not shake.
                float3 own : TEXCOORD2;
                half2 fog : TEXCOORD3;
                half4 colour : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.away = positionWS - _WorldSpaceCameraPos;
                output.own = positionWS - _CaveFrom.xyz;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.fog = half2(GuFar(positionWS, output.positionCS.z), GuSunAt(positionWS));
                output.colour = input.colour;

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = input.away + _WorldSpaceCameraPos;
                float3 normal = normalize(input.normalWS);
                // (A side to which the facet stands edge on is left out: its picture would only run along it in smears.)
                float3 facet = cross(ddy(input.own), ddx(input.own));
                facet = abs(facet) / max(1e-12, length(facet));
                float3 share = pow(abs(normal), 5) * smoothstep(0.08, 0.38, facet) + 0.01 * facet;
                share /= share.x + share.y + share.z;
                float3 at = input.own / 2.9;
                // A second, broader laying breaks the tile's repeat on the great walls.
                float3 wide = input.own / 11.3 + 0.37;
                half3 rock = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, at.zy).rgb * share.x + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, at.xz).rgb * share.y + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, at.xy).rgb * share.z;
                half3 great = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, wide.zy).rgb * share.x + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, wide.xz).rgb * share.y + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, wide.xy).rgb * share.z;
                half height = SAMPLE_TEXTURE2D(_HeightMap, sampler_BaseMap, at.zy).r * share.x + SAMPLE_TEXTURE2D(_HeightMap, sampler_BaseMap, at.xz).r * share.y + SAMPLE_TEXTURE2D(_HeightMap, sampler_BaseMap, at.xy).r * share.z;
                float broad = GuNoise(input.own * 0.31), fine = GuNoise(input.own * 2.7);
                // What stands out of doors is the mountain's own stone: it has the hue of the land about it, not of the glow within.
                half outdoors = input.colour.a;
                half3 albedo = rock * (0.55 + 0.9 * dot(great, half3(0.33, 0.34, 0.33)) * 2) * (0.72 + 0.56 * broad) * lerp(_Hue.rgb, half3(1, 1, 1), outdoors);

                [branch] if (outdoors > 0.01)
                {
                    half3 land = SAMPLE_TEXTURE2D_LOD(_GuLand, sampler_GuLand, positionWS.xz / (GU_HALF * 2) + 0.5, 2).rgb;
                    half stony = GuStony(land), grey = dot(albedo, half3(0.33, 0.34, 0.33));
                    albedo = lerp(albedo, grey * lerp(half3(1.08, 1.03, 0.94), land / max(0.02, dot(land, half3(0.33, 0.34, 0.33))), stony * 0.8) * (1.25 + 0.55 * stony), outdoors * 0.75);
                    // Moss where it lies level and the rain stays.
                    half moss = smoothstep(0.55, 0.9, normal.y) * smoothstep(0.42, 0.66, broad * 0.6 + fine * 0.4) * outdoors * (1 - stony) * 0.8;
                    albedo = lerp(albedo, half3(0.085, 0.115, 0.035) * (0.7 + 0.6 * fine), moss);
                }

                // Bands of the rock's layers, aslant.
                half band = saturate(abs(frac(input.own.y * 0.31 + input.own.x * 0.045 + broad * 0.5) - 0.5) * 7 - 2.6);
                albedo *= lerp(0.80, 1.06, band);
                // What is walked on lies under sand and dust that has come down from the roof.
                half floor = input.colour.b * saturate(0.82 + 0.45 * (fine - 0.5) - (height - 0.5) * 0.55);
                // (It takes on the rock's hue: pale, it lay on every ledge of a green wall like a smear.)
                albedo = lerp(albedo, half3(0.185, 0.166, 0.140) * lerp(half3(1, 1, 1), _Hue.rgb, 0.6) * (0.80 + 0.28 * fine + 0.20 * broad), floor * 0.74);
                half wet = saturate(input.colour.r * 1.5 - 0.35 + (broad - 0.5) * 0.9);
                albedo *= 1 - 0.45 * wet;

                // The relief: the normal turned by the height's slopes across the screen.
                float3 dpx = ddx(input.away), dpy = ddy(input.away);
                float3 r1 = cross(dpy, normal), r2 = cross(normal, dpx);
                float det = dot(dpx, r1);
                float raised = (height * 0.055 + fine * 0.03 * (1 - input.colour.b)) * saturate(1.4 - input.positionCS.w / 40);
                float3 slope = sign(det) * (ddx(raised) * r1 + ddy(raised) * r2);
                normal = normalize((abs(det) + 1e-12) * normal - slope);

                half4 lit = GuCave(positionWS + normal * 0.55, _CaveFrom.xyz, _CaveSize.xyz);
                lit.a = max(lit.a, outdoors);
                // Where the light comes from is known by how it grows a step aside.
                half3 beside = GuCave(positionWS + normal * 1.9, _CaveFrom.xyz, _CaveSize.xyz).rgb;
                half open = input.colour.g;
                half3 light = lit.rgb * (0.55 + 0.45 * saturate(dot(beside, 1) / max(1e-3, dot(lit.rgb, 1)))) * (0.35 + 0.65 * open);
                light += _GuCaveSky.rgb * (lit.a * lerp(0.45, 1, normal.y * 0.5 + 0.5) * (0.4 + 0.6 * open));
                // However deep it is, one sees where one goes: a breath of the cave's own glow is everywhere.
                light += (half3(0.040, 0.045, 0.054) + 0.040 * _Hue.rgb) * (0.35 + 0.65 * open) * (0.75 + 0.25 * normal.y);

                [branch] if (lit.a > 0.45)
                {
                    Light main = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, half4(1, 1, 1, 1));
                    light += main.color * (main.distanceAttenuation * input.fog.y * saturate((dot(normal, main.direction) + 0.2) / 1.2) * main.shadowAttenuation * smoothstep(0.45, 0.85, lit.a));
                }

                float3 look = normalize(-input.away);
                half shine = 0;

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light extra = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
                    light += extra.color * extra.distanceAttenuation * saturate(dot(normal, extra.direction) * 0.6 + 0.4);
                    shine += dot(extra.color, 0.33) * extra.distanceAttenuation * pow(saturate(dot(normal, normalize(extra.direction + look))), 48);
                LIGHT_LOOP_END
                #endif

                half3 colour = albedo * light;
                // Wet stone is a dull mirror of the glow before it.
                float3 mirrored = reflect(-look, normal);
                half rim = 0.05 + 0.75 * pow(1 - saturate(dot(normal, look)), 4);
                half3 before = GuCave(positionWS + mirrored * 3.5, _CaveFrom.xyz, _CaveSize.xyz).rgb;
                colour += (before * rim * 0.55 + shine * 0.35) * (wet * (0.5 + 0.5 * open));

                return half4(GuCaveAir(colour, lit, length(input.away), input.fog.x), 1);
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
            #define _BaseColor _Hue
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
            #define _BaseColor _Hue
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
