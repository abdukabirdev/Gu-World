// GU World's opened ground: the fine squares laid over the land where a force dug, cut, burnt, soaked or
// froze it, or broke a piece out of bare rock (Scripts/World/Living/SoilPatches). Its unbroken face is the terrain's own
// layers, by the same weights, tiles and light, so no seam shows. Where the ground was opened it shows what lies there, by
// the bed of the place (Earth.hlsl, Core/Living/Beds): turf and blue-black soil over clay in a meadow, sand and pebbles by
// the water, peat in the marsh, the fresh break of rock on a wall.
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
            #include "Earth.hlsl"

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

            #if !defined(GU_MOUNTAIN)
            SAMPLER(sampler_Splat0);
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // How far down its bed one sees here (metres; a heap is of what lay under the turf), burnt, wet, frozen.
                float4 state : TEXCOORD1;
                // Trodden, how far the ground is opened, one of the patch's edge, how cracked the rock is.
                float4 more : TEXCOORD2;
                // The two beds of this square, and how much of the second it is here.
                float3 beds : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                // From the eye: see Rock.shader.
                float3 away : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 state : TEXCOORD2;
                float4 more : TEXCOORD3;
                nointerpolation half2 beds : TEXCOORD5;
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
                output.more = float4(input.more.xy, input.more.w, input.beds.z);
                output.beds = input.beds.xy;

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

            #define GU_SLITS 16
            // Blades' cuts in bare rock (SoilPatches.Slits): the middle, half the groove's width; along it, one over half its length; out of the rock, how much is chipped off its lips.
            float4 _GuSlitAt[GU_SLITS];
            float4 _GuSlitAlong[GU_SLITS];
            float4 _GuSlitOut[GU_SLITS];
            float _GuSlits;

            // A groove a finger wide, dark at the bottom, its lips chipped pale; it runs over the stone as the blade went, whatever the stone's relief.
            void Slits(float3 at, float3 px, float3 py, inout half3 albedo, inout half3 risen, inout half smooth)
            {
                int many = (int)_GuSlits;

                for (int i = 0; i < many; i++)
                {
                    float3 to = at - _GuSlitAt[i].xyz;
                    float3 side = cross(_GuSlitAlong[i].xyz, _GuSlitOut[i].xyz);
                    float run = dot(to, _GuSlitAlong[i].xyz) * _GuSlitAlong[i].w;
                    float aside = dot(to, side);

                    [branch] if (abs(run) < 1 && abs(aside) < 0.25 && abs(dot(to, _GuSlitOut[i].xyz)) < 1.5)
                    {
                        aside += (GuNoise(at * 2.1) - 0.5) * 0.030 + (GuNoise(at * 14) - 0.5) * 0.008;
                        float off = abs(aside);
                        // It thins out to its ends.
                        float thin = sqrt(1 - run * run);
                        float wide = max(0.0012, max(abs(dot(px, side)), abs(dot(py, side))));
                        float groove = _GuSlitAt[i].w * thin;
                        half dark = saturate((groove - off) / wide + 0.5) * saturate(2 * groove / wide);
                        // Chips of a finger's or a palm's breadth have come off along it.
                        half chips = GuNoise(at * 7 + 5) * 0.6 + GuNoise(at * 19) * 0.4;
                        float lip = groove + (0.010 + 0.085 * saturate(chips * 1.9 - 0.55)) * thin * _GuSlitOut[i].w;
                        half pale = saturate((lip - off) / max(0.004, wide) + 0.5) * saturate(2 * lip / wide) * (1 - dark);
                        albedo = lerp(albedo, albedo * 1.30 + 0.045, pale * 0.9);
                        albedo *= 1 - dark * lerp(0.60, 0.92, saturate(1 - off / max(1e-4, groove)));
                        risen = normalize(risen - side * (sign(aside) * (1.2 * dark + 0.45 * pale)));
                        smooth *= 1 - 0.7 * max(dark, pale);
                    }
                }
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 at = input.away + _WorldSpaceCameraPos;
                float2 flat = at.xz - _Tile.xy;
                float3 px = ddx(input.away), py = ddy(input.away);
                half3 normal = normalize(input.normalWS);
                half4 state = half4(input.state.yzw, 0);

                // The edges of what is opened are torn; the spoil thins out in lumps with grass between them; a break in rock is sharp (there it is 1 to the very edge).
                float rough = 0.5;
                half4 marks = 0.5;
                half bare = 0;

                // (Most of an opened square is ground nobody has touched: it costs no more than the ground round it.)
                [branch] if (input.more.y > 0.001 || max(state.x, max(state.y, state.z)) > 0.002)
                {
                    rough = GuNoise(at * 3.3) * 0.55 + GuNoise(at * 11) * 0.45;
                    marks = SAMPLE_TEXTURE2D_GRAD(_GuMarks, sampler_GuEarths, at.xz * 0.5, px.xz * 0.5, py.xz * 0.5);
                    bare = smoothstep(marks.r - 0.09, marks.r + 0.09, input.more.y * 1.2) * step(0.001, input.more.y);
                }

                half3 albedo = 0;
                half smooth = 0;
                half gleam = 1;
                half3 risen = normal;
                half sunk = 0;

                #if defined(GU_MOUNTAIN)
                // The bare mountain's ground (MountainGround.shader), to the last dot. In the middle of a pit nothing of it is left, and it is not asked for
                // (it is the dearest thing here); where rock lies bare the break is coloured after the rock round it.
                sunk = GuSunk(at);
                GuFace own = (GuFace)0;
                own.gleam = 1;
                int first = (int)(_GuBedOf[input.more.w > 0.5 ? input.beds.y : input.beds.x].x + 0.5);
                bool stony = first == 10 || first == 11;

                [branch] if (bare < 0.996 || stony)
                {
                    own = GuLandFace(at, input.away, normal, _Control0, _Control1, sampler_Control0, (flat / _Tile.z * (_Control0_TexelSize.zw - 1) + 0.5) * _Control0_TexelSize.xy, risen);
                }

                albedo = own.albedo;
                smooth = own.smooth;
                gleam = lerp(own.gleam, 1, saturate(_GuCover.z));
                #else
                half4 face = Face(flat, px.xz, py.xz);
                albedo = face.rgb;
                smooth = face.a;
                #endif

                // Its own face: trodden, burnt, soaked, frosted.
                albedo *= 1 - 0.28 * input.more.x;
                // Wet grass and wet earth are dark and dull: the film of water lies over their relief. With all of it and a gleam besides every facet caught the sun,
                // and a wet meadow was brighter than a dry one, like crumpled foil. Where water truly stands, it has a face of its own (Flow).
                half stands = saturate(normal.y * 4 - 2.9);
                half film = saturate(state.y * 1.5 - rough * 0.7);
                smooth = lerp(smooth, 0.22 + 0.04 * stands, film);
                smooth = lerp(smooth, 0.45, saturate(state.z * 1.4 - rough * 0.5));
                albedo *= 1 - 0.44 * state.y;
                risen = normalize(lerp(risen, normal, 0.55 * film));

                // Hoarfrost: the grass and the stones show through it, and it ends in patches, not in a line.
                [branch] if (state.z > 0.01)
                {
                    half rime = saturate((state.z * 1.8 - 0.30 - GuNoise(at * 0.55 + 9) * 0.75 - GuNoise(at * 2.1 + 3) * 0.55) * 2.2);
                    albedo = lerp(albedo, half3(0.50, 0.58, 0.66) * (0.75 + 0.5 * GuNoise(at * 71)), rime * (0.20 + 0.46 * GuNoise(at * 27)));
                }

                float deep = input.state.x;
                half hollow = 0;
                half burnt = 0;
                half ash = 0;

                [branch] if (state.x > 0.004)
                {
                    int top, under;
                    half past;
                    GuLayers(input.more.w + (rough - 0.5) * 0.7 > 0.5 ? input.beds.y : input.beds.x, 0, rough, top, under, past);

                    top = past < 0.5 ? top : under;

                    // What lies bare here is rock: fire leaves only soot on it. It is licked up the wall and torn at its edge (even all round, it was read as a hole), darker in the cracks.
                    [branch] if (top == 10 || top == 11)
                    {
                        half torn = state.x + saturate(state.x * 5) * ((GuNoise(at * float3(1.3, 0.55, 1.3) + 5) - 0.5) * 0.60 + (GuNoise(at * 4.7) - 0.5) * 0.30 + (0.5 - rough) * 0.25);
                        burnt = smoothstep(0.10, 0.95, torn);
                        albedo *= lerp(half3(1, 1, 1), half3(0.34, 0.325, 0.315), burnt);
                        smooth = lerp(smooth, 0.05, burnt);
                        gleam = lerp(gleam, 0.4, burnt);
                    }
                    // Coal in the middle with ash in drifts, scorched earth with stubble round it, its edge in tongues, and last the grass singed to rust.
                    else
                    {
                        half heat = state.x * 1.30;
                        burnt = smoothstep(marks.r - 0.10, marks.r + 0.06, heat);
                        half scorched = smoothstep(marks.r * 0.72 - 0.16, marks.r * 0.72 + 0.08, heat);
                        half singed = smoothstep(marks.r * 0.50 - 0.25, marks.r * 0.50 + 0.18, heat);
                        albedo = lerp(albedo, half3(0.150, 0.098, 0.043) * (0.5 + 3.5 * dot(albedo, half3(0.3, 0.59, 0.11))), singed * 0.8);
                        albedo = lerp(albedo, half3(0.046, 0.031, 0.019) * (0.55 + 0.9 * rough), scorched * 0.9);
                        albedo = lerp(albedo, half3(0.0125, 0.0108, 0.0096) * (0.5 + 0.9 * rough), burnt);
                        // Ash lies thin as a veil, drifted by the wind, thicker here and there by degrees: wherever it had an edge it looked like peeling paint
                        // or like spots of sunlight. The rain washes it away.
                        half lies = GuNoise(float3(at.x, 3, at.z) * 0.55) * 0.5 + GuNoise(float3(at.x + at.z * 0.35, 11, at.z) * 1.6) * 0.3 + GuNoise(float3(at.x + at.z * 0.5, 19, at.z * 0.6) * 5.3) * 0.2;
                        half dusty = 0.72 + 0.56 * GuNoise(float3(at.x, 5, at.z) * 34);
                        ash = smoothstep(0.40, 0.86, lies) * smoothstep(0.55, 0.95, state.x) * (1 - 0.8 * state.y) * 0.62 * dusty;
                        albedo = lerp(albedo, half3(0.205, 0.185, 0.166) * (0.72 + 0.35 * lies), saturate(ash));
                        smooth = lerp(smooth, 0.06, max(burnt, ash));
                        gleam = lerp(gleam, 0.4, burnt);
                    }
                }

                [branch] if (bare > 0.004)
                {
                    int bed = input.more.w + (rough - 0.5) * 0.7 > 0.5 ? input.beds.y : input.beds.x;
                    bool rock;
                    // The pictures are laid from the side the ground truly faces: by its smoothed normal they ran down the walls of a pit in streaks.
                    half3 wall = normalize(cross(py, px));
                    wall = normalize(normal * 0.35 + wall * (dot(wall, normal) < 0 ? -1 : 1));
                    // Fresh earth is damp, a fresh break of rock dry.
                    GuEarth earth = GuBedAt(bed, deep, rough, at, px, py, wall, 1, half3(burnt, state.y, state.z), rock);
                    earth.bump *= 1 - 0.5 * state.y;
                    earth.albedo *= 1 - 0.15 * state.y;

                    #if defined(GU_MOUNTAIN)
                    // A fresh break is the same rock as round it, a little lighter: the weather has not been at it.
                    [branch] if (rock && stony)
                    {
                        earth.albedo = lerp(earth.albedo, own.albedo * 1.15 * (0.70 + 0.55 * earth.high), 0.65 * (1 - burnt));
                    }
                    #endif

                    // Near by one sees its grain and the small steps it broke by: the wall's own picture is a blur there.
                    half near = rock ? saturate(1.5 - length(input.away) / 12) : 0;

                    [branch] if (near > 0.01)
                    {
                        GuEarth grain = GuEarthAt(10, at * 5.7 + 3.1, px * 5.7, py * 5.7, wall, 0, 0);
                        earth.albedo *= lerp(1, 0.62 + 0.76 * grain.high, near);
                        earth.bump += grain.bump * (0.9 * near);
                        earth.high = lerp(earth.high, grain.high, 0.5 * near);
                    }

                    // Its edge is no line: in tongues and crumbs a few fingers wide the old weathered face runs over it.
                    [branch] if (rock)
                    {
                        float torn = GuNoise(at * 6.5 + 2) * 0.55 + GuNoise(at * 17 + 8) * 0.45;
                        bare *= smoothstep(-0.010, 0.012, deep - 0.085 * saturate(torn * 1.7 - 0.45));
                    }

                    earth.albedo = lerp(earth.albedo, half3(0.205, 0.185, 0.166) * 0.9, saturate(ash) * 0.9);
                    // No cut is one flat colour: lumps stand out of it, damp and dry by turns, darker the farther down.
                    earth.albedo *= rock ? 0.80 + 0.35 * earth.high : (0.58 + 0.75 * earth.high) * (0.80 + 0.40 * GuNoise(at * 1.9 + 7)) * (1 - 0.30 * saturate(deep * 0.6) * saturate(1.3 - normal.y));
                    earth.albedo *= 1 - 0.22 * input.more.x;
                    albedo = lerp(albedo, earth.albedo, bare);
                    // What is charred is dull: wet earth shines, soot does not.
                    smooth = lerp(smooth, lerp(min(earth.smooth, lerp(0.36 + 0.24 * stands, 0.20 + 0.14 * saturate(1.4 - 2 * earth.high), film)), 0.05, burnt), bare);
                    gleam = lerp(gleam, 1 - 0.7 * burnt, bare);
                    risen = normalize(lerp(risen, normalize(normal + earth.bump), bare));
                    hollow = bare * (1 - 0.35 * earth.high);

                    // Rime on what is frozen hard.
                    [branch] if (state.z > 0.42)
                    {
                        // Needles and crumbs of it, in patches as wide as a hand; from six metres on they are smaller than a dot.
                        half grown = GuNoise(at * 2.3 + 9) * 0.55 + GuNoise(at * 7.1) * 0.45, crumbs = 0.375;
                        half near = saturate((7 - distance(at, _WorldSpaceCameraPos)) / 2);

                        [branch] if (near > 0)
                        {
                            crumbs = lerp(crumbs, GuNoise(at * 61) * 0.40 + GuNoise(at * 143) * 0.35, near);
                        }

                        albedo = lerp(albedo, half3(0.60, 0.69, 0.78), bare * saturate(state.z * 1.3 - 0.55) * smoothstep(0.30, 0.75, crumbs + earth.high * 0.25 + (grown - 0.5) * 0.9) * 0.85 * saturate(normal.y));
                    }
                }

                [branch] if (input.more.z > 0.01)
                {
                    half crack = GuCracks(at, px, py, normal, input.more.z);
                    albedo *= 1 - 0.74 * crack;
                    smooth *= 1 - crack;
                }

                [branch] if (_GuSlits > 0.5)
                {
                    Slits(at, px, py, albedo, risen, smooth);
                }

                half3 facing = normal;
                normal = risen;

                #if defined(GU_MOUNTAIN)
                half snow = GuWeather(at, facing, bare, own.roof, albedo, smooth);
                normal = GuDrifts(normalize(lerp(normal, facing, 0.85 * snow)), at, snow);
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
                // Relief finer than a dot of the picture would sparkle: as much of it as the dot holds makes it duller instead.
                float3 rx = ddx(inputData.normalWS), ry = ddy(inputData.normalWS);
                float spread = min(0.18, 0.5 * (dot(rx, rx) + dot(ry, ry))), r2 = (1 - smooth) * (1 - smooth);
                surface.smoothness = 1 - sqrt(sqrt(saturate(r2 * r2 + spread)));
                surface.specular = 0.04 * lerp(gleam, 0.5, film);
                surface.occlusion = 1 - 0.55 * saturate(deep * 0.8) * hollow;
                surface.alpha = 1;
                half4 colour = UniversalFragmentPBR(inputData, surface);

                #if defined(GU_MOUNTAIN)
                half3 sky = inputData.bakedGI * albedo;
                colour.rgb = GuAir(lerp(min(sky, colour.rgb), colour.rgb, GuSunAt(at)), at);
                colour.rgb = lerp(colour.rgb, half3(0.006, 0.020, 0.021), sunk);
                #else
                colour.rgb = MixFog(colour.rgb, ComputeFogFactor(input.positionCS.z * input.positionCS.w));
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
