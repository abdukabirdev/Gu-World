// GU World's trees: the foliage. Sprays of leaves, needles or blossom painted with alpha, on
// cards: cut out by the alpha, drawn from both sides, tinted and shaded by the vertices' colour,
// swaying in the wind by the vertices' alpha (0 at the twig, 1 at the tips). The normals are the
// generator's soft ones (out from the crown), so a whole tree lights as one mass; a little of the
// light comes through from behind. Instancing on. On the bare mountain they have a year (Leaves.hlsl): they open, turn, fall
// one by one, each whole (_Bare has the number of every leaf on the sheet and the twigs behind them), and leave the bare wood; the
// far crowns (GU_FAR) are one picture for every season and one for the snow, and each tree stands between two of them. What is
// gone here throws no shadow either.
Shader "GuWorld/TreeLeaf"
{
    Properties
    {
        [MainTexture] _BaseMap("Foliage", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha cut-off", Range(0, 1)) = 0.4
        _Wrap("Light wrap (half-Lambert share)", Range(0, 1)) = 0.5
        _Ambient("Ambient share", Range(0, 2)) = 1
        _Through("Light through the leaves", Range(0, 1)) = 0.35
        _Sway("Sway in the wind (m)", Range(0, 1)) = 0.18
        _State("Burnt, wet, frozen, leaves gone (the living world)", Vector) = (0, 0, 0, 0)
        _Fire("How it glows; from what height to what height it has burnt; how many of the leaves are gone there", Vector) = (0, 0, 0, 0)
        _Boughs("Its cards are whole boughs and turn to the eye", Float) = 0
        _Leafy("Its way through the year (Climate.Leafy; -1: none)", Float) = -1
        [NoScaleOffset] _Bare("Each leaf's own number (R; nought: wood), the twigs behind the leaves (G)", 2D) = "black" {}
        _Year("The far crowns in spring, in summer, in autumn, in winter, in snow", 2DArray) = "" {}
        _Told("A far tree's kind and number: its corners' alpha and its size (0), its normals' fourth and its corners' alpha (1)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half _Wrap;
            half _Ambient;
            half _Through;
            half _Sway;
            half4 _State;
            float4 _Fire;
            half _Boughs;
            half _Leafy;
            half _Told;
        CBUFFER_END

        #include "Living.hlsl"
        #include "Leaves.hlsl"

        #if defined(GU_FAR)
        TEXTURE2D_ARRAY(_Year);
        SAMPLER(sampler_Year);

        // A far crown between two seasons (x, y: which, z: how far from the first to the second), and how much of it is under snow (w).
        half4 FarCrown(float2 uv, half4 phase)
        {
            float2 dx = ddx(uv), dy = ddy(uv);
            half4 texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Year, sampler_Year, uv, phase.x, dx, dy);

            [branch] if (phase.z > 0.01)
            {
                texel = lerp(texel, SAMPLE_TEXTURE2D_ARRAY_GRAD(_Year, sampler_Year, uv, phase.y, dx, dy), phase.z);
            }

            [branch] if (phase.w > 0.01)
            {
                texel = lerp(texel, SAMPLE_TEXTURE2D_ARRAY_GRAD(_Year, sampler_Year, uv, 4, dx, dy), phase.w);
            }

            return texel;
        }

        // The far plum is in flower on its spring picture already: by this it has the near blossom's own hue.
        #define GU_BLOSSOMS half3(0.90, 0.94, 1.12)

        // Which two of its pictures a far tree is between, and what they are multiplied by. `kind` -1: it is dead and has no leaves.
        half4 FarPhase(int kind, float number, float3 at, float bough, out half3 hue)
        {
            half4 phase = half4(1, 1, 0, 0);
            hue = half3(1, 1, 1);

            [branch] if (_GuYear.w > 0.5)
            {
                half snowy = smoothstep(0.010, 0.040, bough);
                phase.w = snowy;

                [branch] if (kind >= 0)
                {
                    GuLeafing of = GuLeaves(kind, at.y, number);
                    bool evergreen = _GuLeafFalls[kind].z >= 1;

                    if (evergreen)
                    {
                        hue = GuEvergreen(kind);
                    }
                    else
                    {
                        half went = smoothstep(0.10, 0.40, of.turned);
                        phase.xyz = of.fresh > 0.001 ? (of.leaves < 0.99 ? half3(3, 0, of.leaves) : half3(0, 1, 1 - of.fresh)) : (of.leaves < 0.99 ? half3(2, 3, 1 - of.leaves) : half3(1, 2, went));
                        // What of it is the summer's picture, what the autumn's.
                        half summer = (phase.x == 1 ? 1 - phase.z : 0) + (phase.y == 1 ? phase.z : 0);
                        half autumn = (phase.x == 2 ? 1 - phase.z : 0) + (phase.y == 2 ? phase.z : 0);
                        half3 tone = half3(1, 1, 1);

                        if (kind == GU_MAPLE)
                        {
                            // One crown redder than another; its picture is an orange one.
                            tone = GuAutumn(kind, number, of.turned) / half3(2.46, 0.86, 0.075);
                        }
                        else if (kind == GU_BROAD)
                        {
                            tone = GuAutumn(kind, number, of.turned) / half3(3.53, 2.25, 0.34);
                        }

                        hue = lerp(half3(1, 1, 1), _GuLeafHue.rgb, summer) * lerp(half3(1, 1, 1), tone, autumn);

                        [branch] if (kind == GU_PLUM)
                        {
                            // In blossom, with the bare wood behind it; and when that is over its young leaves, which no picture shows: the summer's, lighter.
                            half blossom = GuLeaves(GU_BLOSSOM, at.y, number).leaves;

                            if (blossom > of.leaves)
                            {
                                phase.xyz = half3(3, 0, blossom);
                                hue = lerp(half3(1, 1, 1), GU_BLOSSOMS, blossom);
                                of.leaves = blossom;
                            }
                            else if (of.fresh > 0.001)
                            {
                                phase.xyz = half3(3, 1, of.leaves);
                                hue = lerp(_GuLeafHue.rgb, half3(1.60, 1.60, 0.87), of.fresh);
                            }
                        }

                        // The painted bare crowns are paler than the near ones are.
                        half bare = (phase.x == 3 ? 1 - phase.z : 0) + (phase.y == 3 ? phase.z : 0);
                        hue *= lerp(half3(1, 1, 1), half3(0.71, 0.755, 0.747), bare);
                        // The picture of the snow is of bare crowns: those still in leaf take the snow as the near ones do.
                        phase.w *= saturate(1.4 - of.leaves * 2);
                    }
                }
            }

            return phase;
        }

        // The kind and the number of a far tree, by whoever put it there: Forest, one by one, or the squares of the far woods.
        void FarTold(half4 colour, float4 normal, out int kind, out float number)
        {
            bool square = _Told > 0.5;
            kind = (int)round(square ? normal.w * 127 : colour.a * 16) - 1;
            number = square ? colour.a : GuTreeNumber();
        }
        #endif

        TEXTURE2D(_Bare);
        SAMPLER(gu_bare_point_clamp_sampler);

        // Which leaves of a spray have gone: below nought there. Each goes whole, by its own number and its bough's (uv.z), in no order.
        // `twig`: how much of the bare wood is at this dot.
        half Hangs(float3 uv, half gone, out half twig)
        {
            half2 bare = SAMPLE_TEXTURE2D(_Bare, gu_bare_point_clamp_sampler, uv.xy).rg;
            bool wood = bare.r < 0.003;
            twig = wood ? 1 : bare.g;

            return wood ? 1 : frac(bare.r + uv.z) - gone;
        }

        // One bough has lost other leaves than the next, one tree others than its neighbour: by where the bough sits (the same for all four corners of its card) and by the tree's number.
        float BoughOwn(float3 stem, float number)
        {
            return frac(number * 7.31 + dot(stem, float3(3.17, 5.71, 4.33)));
        }

        // The wind: a slow wave across the world and a quick flutter, by how free the vertex is.
        float3 Swayed(float3 positionWS, half free)
        {
            float wave = sin(_Time.y * 1.3 + positionWS.x * 0.11 + positionWS.z * 0.07) + 0.4 * sin(_Time.y * 2.9 + positionWS.z * 0.23);
            float flutter = sin(_Time.y * 6.1 + positionWS.x * 2.7 + positionWS.y * 1.9 + positionWS.z * 2.3);
            positionWS.x += (wave + 0.25 * flutter) * _Sway * free;
            positionWS.z += (wave * 0.6 - 0.25 * flutter) * _Sway * free;
            positionWS.y += 0.35 * flutter * _Sway * free;
            return positionWS;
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

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            // No soft shadows on the leaves: they are drawn over each other many times, and nobody sees the edge of a shadow among them.
            #pragma multi_compile_fog
            #pragma multi_compile_local _ GU_FAR
            #pragma multi_compile_instancing
            // Drawn many at once they have no light probes of their own: with the arrays asked for, the sky's light came as nothing.
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Mountain.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
                // Of a bough's card: the middle of its stem and half the card's width at this corner; its way, and how far along it the corner is.
                float4 stem : TEXCOORD1;
                float4 way : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                // On the sheet; the bough's own number (BoughOwn).
                float3 uv : TEXCOORD0;
                // From the eye: see Rock.shader.
                float3 away : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                // The fog's share; the sun that comes past the clouds and the mountain; the snow that lies on boughs there.
                half3 fog : TEXCOORD3;
                // Its own shade; the share of its leaves that have fallen.
                half4 colour : COLOR;
                // What the year makes of its leaves' colour (GuLeafHueOf); of a far crown only what its picture is multiplied by.
                half4 hue : TEXCOORD6;
                #if defined(GU_FAR)
                nointerpolation half4 phase : TEXCOORD7;
                #endif
                float3 own : TEXCOORD4;
                // Where it stands in the shadow map: the cards that throw the shadows do not turn.
                float3 still : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // A whole bough painted on one card turns about its own stem until it faces the eye: from the side it would be a blade hanging in the air.
            float3 Faced(float4 stem, float4 way, inout half3 normal)
            {
                float3 at = TransformObjectToWorld(stem.xyz);
                float3 goes = mul((float3x3)GetObjectToWorldMatrix(), way.xyz);
                float size = length(goes);
                goes /= max(0.0001, size);
                float3 look = normalize(_WorldSpaceCameraPos - at);
                // One that points at the eye is laid over to its side.
                goes = normalize(goes - look * dot(goes, look) * 0.75);
                float3 across = normalize(cross(look, goes));
                // It stands out round: one side of it to the sun, the other away.
                normal = normalize(normal + across * (sign(stem.w) * 0.45) + goes * (way.w > 0 ? 0.30 : -0.30));

                return at + (goes * way.w + across * stem.w) * (size * 0.92);
            }

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 grown = TransformObjectToWorld(input.positionOS.xyz);
                float3 positionWS = grown;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS.xyz);

                [branch] if (_Boughs > 0.5 && dot(input.way.xyz, input.way.xyz) > 0.5)
                {
                    positionWS = Faced(input.stem, input.way, output.normalWS);
                }

                float3 before = positionWS;
                positionWS = Swayed(positionWS, input.colour.a);
                float3 foot = TransformObjectToWorld(float3(0, 0, 0));
                positionWS += GuShock(foot, positionWS.y - foot.y, 1) * (1 + 0.5 * input.colour.a);
                output.own = input.positionOS.xyz;
                output.away = positionWS - _WorldSpaceCameraPos;
                output.still = grown + positionWS - before;
                output.positionCS = TransformWorldToHClip(positionWS);
                float2 sheet = input.uv;
                float card = GuCard(sheet);
                output.uv = float3(sheet, 0);
                output.fog = half3(GuFar(positionWS, output.positionCS.z), GuSunAt(positionWS), GuSnowBoughs(positionWS));
                output.colour = half4(input.colour.rgb, 0);
                output.hue = half4(1, 1, 1, 0);

                #if defined(GU_FAR)
                int kind;
                float number;
                half3 hue;
                FarTold(input.colour, input.normalOS, kind, number);
                output.phase = FarPhase(kind, number, positionWS, output.fog.z * 0.04, hue);
                output.hue.rgb = hue;
                #else
                [branch] if (_Leafy > -0.5 && _GuYear.w > 0.5)
                {
                    int kind = (int)_Leafy;
                    float number = GuTreeNumber();
                    GuLeafing of = GuLeaves(kind, foot.y, number);
                    // One bough has turned farther than another.
                    of.turned = of.turned > 0.004 ? saturate(of.turned + (GuNoise(input.positionOS.xyz * 0.55) - 0.5) * 0.5 * saturate(of.turned * 3)) : 0;
                    output.hue = GuLeafHueOf(kind, number, of);
                    output.colour.a = 1 - of.leaves;
                    output.uv.z = BoughOwn(input.stem.xyz * _Boughs, number);

                    if (GuThinned(card, _Boughs, output.colour.a))
                    {
                        output.positionCS = float4(0, 0, -2, 1);
                    }
                }
                #endif

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                #if defined(GU_FAR)
                half4 texel = FarCrown(input.uv.xy, input.phase);
                #else
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy);
                #endif

                clip(texel.a - _Cutoff);

                #if !defined(GU_FAR)
                // How much of this dot is bare wood, and how dark it is there.
                half wood = 0;
                half relief = 1;

                [branch] if (input.colour.a > 0.004)
                {
                    half twig;
                    bool fell = Hangs(input.uv, input.colour.a, twig) < 0;
                    clip(fell ? twig - (_Boughs > 0.5 ? GU_TWIG_BOUGHS : GU_TWIG_SPRAYS) : 1);
                    wood = fell ? 1 : step(0.999, twig) * input.colour.a;
                    relief = 0.62 + 0.5 * twig;
                }
                #endif

                // On the bare mountain: the sprays near by (the far cards have no sway, their colours are painted as they shall be).
                bool spray = _GuCover.x != 0 && _Sway > 0.001;
                float3 positionWS = input.away + _WorldSpaceCameraPos;
                float far = length(input.away);

                [branch] if (spray)
                {
                    // Seen from its edge a card is a blade hanging in the air: it thins out as it turns.
                    float3 flat = cross(ddx(input.away), ddy(input.away));
                    half face = abs(dot(flat, input.away)) * rsqrt(max(1e-20, dot(flat, flat))) / max(0.01, far);
                    // (Right before the eye sooner: there even a card turned half away is a bundle of long stripes.)
                    clip(texel.a - _Cutoff - saturate(lerp(0.50, 0.30, saturate((far - 1.8) / 1.2)) - face) * 2.2);
                }

                // Leaves blown off, burnt off, frozen off: whole sprays go, each by its own number. Where the fire climbs, they go as it comes to them.
                half4 state = GuClimbed(_State, _Fire, input.own);
                half gone = max(_State.w, _Fire.w * saturate((_Fire.z - input.own.y) * 0.5) * saturate((input.own.y - _Fire.y) * 0.5));
                half left = 1;

                [branch] if (gone > 0.01)
                {
                    // By sprays with torn edges, the palest leaves of each last: by its number alone each went along the sides of a cube.
                    float torn = GuNoise(input.own * 9);
                    left = 0.5 * GuHash(floor(input.own * 1.7 + (torn - 0.5) * 0.9) + 0.37) + 0.5 * torn + (texel.g - 0.3) * 0.4 - lerp(-0.12, 1.30, gone);
                    clip(left);
                }

                #if defined(GU_FAR)
                texel.rgb *= input.hue.rgb;
                #else
                half3 leaf = lerp(texel.rgb, dot(texel.rgb, half3(0.3, 0.59, 0.11)), input.hue.a) * input.hue.rgb;
                texel.rgb = wood > 0.004 ? lerp(leaf, GuTwigs((int)_Leafy) * relief, wood) : leaf;
                #endif

                half3 albedo = GuTouched(texel.rgb * _BaseColor.rgb * input.colour.rgb, state, input.own);
                half3 normal = normalize(input.normalWS);

                [branch] if (spray)
                {
                    // Leaves are duller than their pictures; the snow lies on them by handfuls, not as a sheet.
                    albedo = lerp(dot(albedo, half3(0.3, 0.59, 0.11)), albedo, 0.84) * 0.88;
                    albedo *= 1 - 0.22 * _GuCover.z;
                    half snow = input.fog.z * smoothstep(0.15, 0.60, normal.y);

                    [branch] if (snow > 0.01)
                    {
                        albedo = lerp(albedo, GuSnowy(0.90), snow * 0.94 * smoothstep(0.42, 0.68, GuNoise(input.own * 2.4) * 0.72 + texel.g * 0.55 + 0.10 * normal.y));
                    }
                }
                else
                {
                    albedo *= 1 - 0.22 * _GuCover.z;
                    half snow = input.fog.z * smoothstep(0.15, 0.60, normal.y);

                    #if defined(GU_FAR)
                    // The rest of it is in the picture.
                    snow *= 1 - input.phase.w;
                    #endif

                    [branch] if (snow > 0.01)
                    {
                        // By handfuls on a painted crown too, on what of it is light; where they are smaller than a dot of the picture, evenly.
                        half n = lerp(GuNoise(input.own * 1.3), 0.5, saturate(far / 1100));
                        albedo = lerp(albedo, GuSnowy(0.86), snow * 0.9 * smoothstep(0.50, 0.80, n * 0.55 + sqrt(texel.g) * 0.9 + 0.06 * normal.y));
                    }
                }

                float4 shadowCoord = TransformWorldToShadowCoord(input.still);
                Light main = GetMainLight(shadowCoord, positionWS, half4(1, 1, 1, 1));
                half lambert = dot(normal, main.direction);
                half wrapped = saturate((lambert + _Wrap) / (1 + _Wrap));
                // Light from behind glows through the leaves.
                half through = saturate(-lambert) * _Through;
                // Not times the lamp's own attenuation: with the clustered lights and drawn many at once it is nought there, and the leaves stood without any sun.
                half3 light = main.color * input.fog.y * (wrapped + through) * lerp(0.35, 1, main.shadowAttenuation);
                half3 ambient = max(half3(0, 0, 0), SampleSH(normal)) * _Ambient;

                // On the bare mountain: beyond the shadow map nothing in a crown shades the rest of it, so it is as dark there as its shaded half makes it, and darker below.
                if (_GuCover.x != 0)
                {
                    half beyond = smoothstep(36, 62, far);
                    // The last of them pass into the far woods' cards.
                    half last = spray ? 1 - 0.20 * smoothstep(60, 200, far) : 1;
                    light *= lerp(0.86, 0.60 * (0.74 + 0.34 * normal.y), beyond) * last;
                    ambient *= lerp(1, 0.86 + 0.18 * normal.y, beyond) * last;
                }

                half3 colour = albedo * (light + ambient);

                // Only the sprays the fire is at now glow, and those along their edges, as paper does; from afar nothing of it is seen.
                [branch] if (_Fire.x > 0.01)
                {
                    half rim = saturate(1 - (texel.a - _Cutoff) * 4) * saturate(1 - left * 9) * saturate(1.3 - far / 30);
                    colour *= 1 - 0.75 * saturate(1 - left * 5);

                    [branch] if (rim > 0.01)
                    {
                        colour += GuEmbers(half4(1, 0, 0, 0), _Fire, input.own, rim);
                    }
                }

                colour = GuMisted(colour, input.fog.x);

                return half4(colour, 1);
            }
            ENDHLSL
        }

        // The shapes alone: what falls into the shadow map, what the depth picture has. A leaf that has fallen, or was burnt off or torn off, is in neither.
        HLSLINCLUDE
        struct FlatIn
        {
            float4 positionOS : POSITION;
            float4 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            half4 colour : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct FlatOut
        {
            float4 positionCS : SV_POSITION;
            float3 uv : TEXCOORD0;
            // Where on its tree it is; the share of its leaves that have fallen.
            float4 own : TEXCOORD1;
            #if defined(GU_FAR)
            nointerpolation half4 phase : TEXCOORD2;
            #endif
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // `thinned`: this card of a bare crown is left out (GuThinned).
        FlatOut Flatly(FlatIn input, out bool thinned)
        {
            FlatOut output = (FlatOut)0;
            float2 sheet = input.uv;
            float card = GuCard(sheet);
            thinned = false;
            output.uv = float3(sheet, 0);
            output.own = float4(input.positionOS.xyz, 0);

            #if defined(GU_FAR)
            int kind;
            float number;
            half3 hue;
            FarTold(input.colour, input.normalOS, kind, number);
            output.phase = FarPhase(kind, number, TransformObjectToWorld(input.positionOS.xyz), 0, hue);
            #else
            [branch] if (_Leafy > -0.5 && _GuYear.w > 0.5)
            {
                float number = GuTreeNumber();
                output.own.w = 1 - GuLeaves((int)_Leafy, TransformObjectToWorld(float3(0, 0, 0)).y, number).leaves;
                output.uv.z = BoughOwn(0, number);
                thinned = GuThinned(card, _Boughs, output.own.w);
            }
            #endif

            return output;
        }

        half4 FlatFragment(FlatOut input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);

            #if defined(GU_FAR)
            half4 texel = FarCrown(input.uv.xy, input.phase);
            #else
            half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy);
            #endif

            clip(texel.a - _Cutoff);
            half gone = max(_State.w, _Fire.w * saturate((_Fire.z - input.own.y) * 0.5) * saturate((input.own.y - _Fire.y) * 0.5));

            [branch] if (gone > 0.01)
            {
                // The same leaves as in the picture (the pass before this one).
                float torn = GuNoise(input.own.xyz * 9);
                clip(0.5 * GuHash(floor(input.own.xyz * 1.7 + (torn - 0.5) * 0.9) + 0.37) + 0.5 * torn + (texel.g - 0.3) * 0.4 - lerp(-0.12, 1.30, gone));
            }

            #if !defined(GU_FAR)
            [branch] if (input.own.w > 0.004)
            {
                half twig;
                half hangs = Hangs(input.uv, input.own.w, twig);
                clip(hangs < 0 ? twig - (_Boughs > 0.5 ? GU_TWIG_BOUGHS : GU_TWIG_SPRAYS) : 1);
            }
            #endif

            return 0;
        }
        ENDHLSL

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
            #pragma vertex ShadowVertex
            #pragma fragment FlatFragment
            #pragma multi_compile_local _ GU_FAR
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            FlatOut ShadowVertex(FlatIn input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                bool thinned;
                FlatOut output = Flatly(input, thinned);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 way = normalize(_LightPosition - positionWS);
                #else
                float3 way = _LightDirection;
                #endif

                output.positionCS = thinned ? float4(0, 0, -2, 1) : ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, TransformObjectToWorldNormal(input.normalOS.xyz), way)));

                return output;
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
            #pragma vertex DepthVertex
            #pragma fragment FlatFragment
            #pragma multi_compile_local _ GU_FAR
            #pragma multi_compile_instancing

            FlatOut DepthVertex(FlatIn input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                bool thinned;
                FlatOut output = Flatly(input, thinned);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = thinned ? float4(0, 0, -2, 1) : TransformObjectToHClip(input.positionOS.xyz);

                return output;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
