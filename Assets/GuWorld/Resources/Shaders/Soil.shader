// GU World's opened ground: the fine squares laid over the land where a force dug, cut, burnt, soaked or
// froze it (Scripts/World/Living/SoilPatches). Its unbroken face is the terrain's own ten layers, by the
// same weights, tiles and light as URP's Terrain Lit gives them (its layers are all rough and unmetalled),
// so no seam shows. Where the ground was opened it shows what lies there: turf, then the blue-black
// soil of Qing Mao, then clay with roots, then rock.
Shader "GuWorld/Soil"
{
    Properties
    {
        [NoScaleOffset] _Control0("Weights 0-3", 2D) = "red" {}
        [NoScaleOffset] _Control1("Weights 4-7", 2D) = "black" {}
        [NoScaleOffset] _Control2("Weights 8-11", 2D) = "black" {}
        [NoScaleOffset] _Splat0("Layer 0", 2D) = "gray" {}
        [NoScaleOffset] _Splat1("Layer 1", 2D) = "gray" {}
        [NoScaleOffset] _Splat2("Layer 2", 2D) = "gray" {}
        [NoScaleOffset] _Splat3("Layer 3", 2D) = "gray" {}
        [NoScaleOffset] _Splat4("Layer 4 (rock)", 2D) = "gray" {}
        [NoScaleOffset] _Splat5("Layer 5 (gravel)", 2D) = "gray" {}
        [NoScaleOffset] _Splat6("Layer 6", 2D) = "gray" {}
        [NoScaleOffset] _Splat7("Layer 7 (earth)", 2D) = "gray" {}
        [NoScaleOffset] _Splat8("Layer 8 (mud)", 2D) = "gray" {}
        [NoScaleOffset] _Splat9("Layer 9 (dirt)", 2D) = "gray" {}
        _Sizes0("Tile sizes 0-3 (m)", Vector) = (5, 5, 5, 5)
        _Sizes1("Tile sizes 4-7 (m)", Vector) = (5, 5, 5, 5)
        _Sizes2("Tile sizes 8-9 (m)", Vector) = (5, 5, 5, 5)
        _Tile("The terrain's corner (x, z), its side", Vector) = (0, 0, 500, 0)
        _SoilTint("Soil", Color) = (0.115, 0.125, 0.165, 1)
        _ClayTint("Clay", Color) = (0.33, 0.25, 0.19, 1)
        _RootTint("Roots", Color) = (0.42, 0.31, 0.20, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Sizes0;
            float4 _Sizes1;
            float4 _Sizes2;
            float4 _Tile;
            float4 _Control0_TexelSize;
            half4 _SoilTint;
            half4 _ClayTint;
            half4 _RootTint;
        CBUFFER_END

        #include "Living.hlsl"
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
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_local_fragment _ GU_MOUNTAIN
            #pragma multi_compile_fog
            // The shine is told outright (surface.specular), 0.04 as any ground has it.
            #define _SPECULAR_SETUP
            // No sky stands behind the reflections: the engine gave the opened squares a steady gleam of its own, and by dusk they were seen as paler squares.
            #define _ENVIRONMENTREFLECTIONS_OFF
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Mountain.hlsl"

            TEXTURE2D(_Control0);
            TEXTURE2D(_Control1);
            TEXTURE2D(_Control2);
            SAMPLER(sampler_Control0);
            TEXTURE2D(_Splat0);
            TEXTURE2D(_Splat1);
            TEXTURE2D(_Splat2);
            TEXTURE2D(_Splat3);
            TEXTURE2D(_Splat4);
            TEXTURE2D(_Splat5);
            TEXTURE2D(_Splat6);
            TEXTURE2D(_Splat7);
            TEXTURE2D(_Splat8);
            TEXTURE2D(_Splat9);

            // On the bare mountain the first layer's picture is not read, and a sampler lives only with its picture.
            #if defined(GU_MOUNTAIN)
            #define sampler_Under sampler_GuM0
            #else
            SAMPLER(sampler_Splat0);
            #define sampler_Under sampler_Splat0
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // How deep below the land's own face (metres; above it: negative), burnt, wet, frozen.
                float4 state : TEXCOORD1;
                // Trodden, how steep the opened ground is, one of the patch's edge.
                float3 more : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                // From the eye: see Rock.shader.
                float3 away : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 state : TEXCOORD2;
                float2 more : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                // The edge stands a hair above the land it was cut out of (more, the farther the coarser the land is): no light comes through the seam.
                positionWS.y += input.more.z * (0.004 + 0.0009 * distance(positionWS, _WorldSpaceCameraPos));
                output.away = positionWS - _WorldSpaceCameraPos;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.state = input.state;
                output.more = input.more.xy;
                output.fog = ComputeFogFactor(output.positionCS.z);

                return output;
            }

            #if !defined(GU_MOUNTAIN)
            #define LAYER(sum, share, map, size) if (share > 0.004) { sum += share * SAMPLE_TEXTURE2D_GRAD(map, sampler_Splat0, flat / size, dx / size, dy / size); }

            // The land's own face: its colour, and (in w) how it shines.
            half4 Face(float2 flat, float2 dx, float2 dy)
            {
                // The weights lie as Terrain Lit reads them: the first texel's middle on one edge, the last one's on the other.
                float2 over = (flat / _Tile.z * (_Control0_TexelSize.zw - 1) + 0.5) * _Control0_TexelSize.xy;
                half4 w0 = SAMPLE_TEXTURE2D_LOD(_Control0, sampler_Control0, over, 0);
                half4 w1 = SAMPLE_TEXTURE2D_LOD(_Control1, sampler_Control0, over, 0);
                half4 w2 = SAMPLE_TEXTURE2D_LOD(_Control2, sampler_Control0, over, 0);
                half4 sum = 0;
                [branch] LAYER(sum, w0.x, _Splat0, _Sizes0.x)
                [branch] LAYER(sum, w0.y, _Splat1, _Sizes0.y)
                [branch] LAYER(sum, w0.z, _Splat2, _Sizes0.z)
                [branch] LAYER(sum, w0.w, _Splat3, _Sizes0.w)
                [branch] LAYER(sum, w1.x, _Splat4, _Sizes1.x)
                [branch] LAYER(sum, w1.y, _Splat5, _Sizes1.y)
                [branch] LAYER(sum, w1.z, _Splat6, _Sizes1.z)
                [branch] LAYER(sum, w1.w, _Splat7, _Sizes1.w)
                [branch] LAYER(sum, w2.x, _Splat8, _Sizes2.x)
                [branch] LAYER(sum, w2.y, _Splat9, _Sizes2.y)

                return sum / max(0.001, dot(w0, 1) + dot(w1, 1) + w2.x + w2.y);
            }
            #endif

            // A texture from three sides, for walls the flat tiles would smear on.
            half3 Sides(TEXTURE2D_PARAM(map, take), float3 at, half3 normal, float size)
            {
                half3 w = pow(abs(normal), 4);
                w /= w.x + w.y + w.z;

                return SAMPLE_TEXTURE2D(map, take, at.zy / size).rgb * w.x + SAMPLE_TEXTURE2D(map, take, at.xz / size).rgb * w.y + SAMPLE_TEXTURE2D(map, take, at.xy / size).rgb * w.z;
            }

            half Grey(half3 c)
            {
                return dot(c, half3(0.3, 0.59, 0.11));
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 at = input.away + _WorldSpaceCameraPos;
                float2 flat = at.xz - _Tile.xy;
                half3 normal = normalize(input.normalWS);

                #if defined(GU_MOUNTAIN)
                // The bare mountain's ground (MountainGround.shader), to the last dot.
                half sunk = GuSunk(at);
                half3 risen;
                GuFace own = GuLandFace(at, input.away, normal, _Control0, _Control1, sampler_Control0, (flat / _Tile.z * (_Control0_TexelSize.zw - 1) + 0.5) * _Control0_TexelSize.xy, risen);
                half3 albedo = own.albedo;
                half smooth = own.smooth;
                half gleam = lerp(own.gleam, 1, saturate(_GuCover.z));
                #else
                half4 face = Face(flat, ddx(input.away.xz), ddy(input.away.xz));
                half3 albedo = face.rgb;
                half smooth = face.a;
                half gleam = 1;
                half3 risen = normal;
                #endif

                // The layers' edges wander, and roots hang into the soil from the turf.
                float rough = GuNoise(at * 3.3) * 0.6 + GuNoise(at * 11) * 0.4;
                float deep = input.state.x;
                // Between the rim and the pit the ground passes the height it had before: it is told for opened by how steep it was made too, or a ring of grass stayed there.
                float opened = max(max(deep, -deep * 0.8), 0.14 * smoothstep(0.16, 0.50, input.more.y));
                float bare = smoothstep(0.03, 0.10, opened + (rough - 0.5) * 0.07);

                if (bare > 0.004)
                {
                    half earth = Grey(Sides(TEXTURE2D_ARGS(_Splat7, sampler_Under), at, normal, _Sizes1.w * 0.55));
                    half dirt = Grey(Sides(TEXTURE2D_ARGS(_Splat9, sampler_Under), at, normal, _Sizes2.y * 0.6));
                    half3 rock = Sides(TEXTURE2D_ARGS(_Splat4, sampler_Under), at, normal, _Sizes1.x * 0.6);
                    half3 soil = _SoilTint.rgb * (0.45 + 2.1 * earth);
                    half3 clay = _ClayTint.rgb * (0.5 + 1.7 * dirt);

                    // Roots: thin lines where a stretched noise crosses its middle, thinning with depth.
                    float2 along = float2(at.x + at.z, at.y);
                    float root = abs(GuNoise(float3(along.x * 5.1, along.y * 2.2, at.x * 0.7)) - 0.5);
                    float fine = abs(GuNoise(float3(along.x * 13, along.y * 6, at.z * 2.1)) - 0.5);
                    float roots = (1 - smoothstep(0.012, 0.035, root)) + 0.6 * (1 - smoothstep(0.01, 0.03, fine));
                    float wall = saturate(input.more.y * 1.4);
                    float wander = (rough - 0.5) * 0.35;
                    half3 under = lerp(soil, _RootTint.rgb * 0.75, saturate(roots) * wall * (1 - smoothstep(0.35, 0.75, deep)) * 0.7);
                    under = lerp(under, lerp(clay, _RootTint.rgb, saturate(roots) * wall * 0.75), smoothstep(0.60, 0.80, deep + wander));
                    under = lerp(under, rock, smoothstep(1.95, 2.25, deep + wander));

                    // Pebbles in the soil.
                    float pebble = smoothstep(0.80, 0.86, GuNoise(at * 7.7 + 31));
                    under = lerp(under, half3(0.34, 0.35, 0.37) * (0.6 + earth), pebble * 0.6);

                    // A torn fringe of turf at the lip.
                    float lip = smoothstep(0.02, 0.05, opened) * (1 - smoothstep(0.08, 0.16, opened));
                    under *= 1 - 0.3 * lip;
                    albedo = lerp(albedo, under, bare);
                    smooth *= 1 - bare;
                }

                half trodden = input.more.x;
                albedo = lerp(albedo, albedo * 0.72, trodden);
                half4 state = half4(input.state.yzw, 0);

                // Soaked ground shines in its hollows.
                smooth = lerp(smooth, 0.62, saturate(state.y * 1.5 - rough * 0.7));
                smooth = lerp(smooth, 0.45, saturate(state.z * 1.4 - rough * 0.5));
                albedo = GuTouched(albedo, state, at);
                half3 facing = normal;
                normal = normalize(lerp(risen, normal, bare));

                #if defined(GU_MOUNTAIN)
                half snow = GuWeather(at, facing, bare, albedo, smooth);
                normal = normalize(lerp(normal, facing, 0.85 * snow));
                #endif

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
                surface.albedo = albedo;
                surface.smoothness = smooth;
                surface.specular = 0.04 * lerp(gleam, 1, saturate(state.y * 1.5));
                surface.occlusion = 1 - 0.45 * saturate(deep * 0.7) * bare;
                surface.alpha = 1;
                half4 colour = UniversalFragmentPBR(inputData, surface);

                #if defined(GU_MOUNTAIN)
                half3 sky = inputData.bakedGI * albedo;
                colour.rgb = GuAir(lerp(min(sky, colour.rgb), colour.rgb, GuSunAt(at)), at);
                colour.rgb = lerp(colour.rgb, half3(0.006, 0.020, 0.021), sunk);
                #else
                colour.rgb = MixFog(colour.rgb, input.fog);
                #endif

                return half4(colour.rgb, 1);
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
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            float4 Vertex(float4 positionOS : POSITION, float3 normalOS : NORMAL) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toLight = normalize(_LightPosition - positionWS);
                #else
                float3 toLight = _LightDirection;
                #endif

                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, toLight)));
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

            float4 Vertex(float4 positionOS : POSITION, float3 more : TEXCOORD2) : SV_POSITION
            {
                float3 at = TransformObjectToWorld(positionOS.xyz);
                at.y += more.z * (0.004 + 0.0009 * distance(at, _WorldSpaceCameraPos));

                return TransformWorldToHClip(at);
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
