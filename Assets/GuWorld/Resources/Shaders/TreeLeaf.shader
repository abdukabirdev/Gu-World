// GU World's trees: the foliage. Sprays of leaves, needles or blossom painted with alpha, on
// cards: cut out by the alpha, drawn from both sides, tinted and shaded by the vertices' colour,
// swaying in the wind by the vertices' alpha (0 at the twig, 1 at the tips). The normals are the
// generator's soft ones (out from the crown), so a whole tree lights as one mass; a little of the
// light comes through from behind. Instancing on.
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
        _Turn("The share of the trees turned by the autumn (maples)", Range(0, 1)) = 0
        _TurnBy("Told by: the tree's size (0), the size where the corner's alpha is 1 (1), the alpha itself (2)", Float) = 0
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
            half _Turn;
            half _TurnBy;
        CBUFFER_END

        #include "Living.hlsl"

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
                // Of a bough's card: the middle of its stem and half the card's width at this corner; its way, and how far along it the corner is.
                float4 stem : TEXCOORD1;
                float4 way : TEXCOORD2;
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

            // How far the autumn has turned this tree, 0 green to 1 red: by its size's own number, as Core's Autumn.Of has it.
            half Turns(half told)
            {
                if (_TurnBy > 1.5)
                {
                    return told;
                }

                float4x4 place = GetObjectToWorldMatrix();
                float number = frac(length(float3(place._m00, place._m10, place._m20)) * 97.31);
                float still = 1 - _Turn;
                float turned = number < still ? 0.3 * number / still : 0.45 + 0.55 * (number - still) / _Turn;

                return _TurnBy > 0.5 ? turned * step(0.99, told) : turned;
            }

            // A green leaf's colour when it has turned so far: gold, orange, red, as light as it was (Core's Autumn.Paint is the same).
            half3 GuTurned(half3 leaf, half turned)
            {
                half3 to = lerp(half3(2.30, 1.28, 0.09), half3(2.46, 0.86, 0.075), smoothstep(0.30, 0.62, turned));
                to = lerp(to, half3(2.20, 0.24, 0.05), smoothstep(0.62, 1.0, turned));

                return lerp(leaf, to * dot(leaf, half3(0.3, 0.59, 0.11)), smoothstep(0.10, 0.40, turned));
            }

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 grown = TransformObjectToWorld(input.positionOS.xyz);
                float3 positionWS = grown;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);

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
                output.uv = input.uv;
                output.fog = half2(GuFar(positionWS, output.positionCS.z), GuSunAt(positionWS));
                // One bough has turned farther than another.
                half turned = _Turn > 0 ? Turns(input.colour.a) : 0;
                output.colour = half4(input.colour.rgb, turned > 0.004 ? saturate(turned + (GuNoise(input.positionOS.xyz * 0.55) - 0.5) * 0.5) : 0);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(texel.a - _Cutoff);
                // On the bare mountain: the sprays near by (the far cards have no sway, their colours are painted as they shall be).
                bool spray = _GuCover.x != 0 && _Sway > 0.001;
                float3 positionWS = input.away + _WorldSpaceCameraPos;
                float far = length(input.away);

                [branch] if (spray)
                {
                    // Seen from its edge a card is a blade hanging in the air: it thins out as it turns.
                    float3 flat = cross(ddx(input.away), ddy(input.away));
                    half face = abs(dot(flat, input.away)) * rsqrt(max(1e-20, dot(flat, flat))) / max(0.01, far);
                    clip(texel.a - _Cutoff - saturate(0.30 - face) * 2.2);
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

                [branch] if (input.colour.a > 0.004)
                {
                    texel.rgb = GuTurned(texel.rgb, input.colour.a);
                }

                half3 albedo = GuTouched(texel.rgb * _BaseColor.rgb * input.colour.rgb, state, input.own);
                half3 normal = normalize(input.normalWS);

                [branch] if (spray)
                {
                    // Leaves are duller than their pictures; the snow lies on them by handfuls, not as a sheet.
                    albedo = lerp(dot(albedo, half3(0.3, 0.59, 0.11)), albedo, 0.84) * 0.88;
                    albedo *= 1 - 0.22 * _GuCover.z;
                    half snow = GuSnow(positionWS, normal.y);

                    [branch] if (snow > 0.01)
                    {
                        albedo = lerp(albedo, half3(0.78, 0.83, 0.90), snow * 0.94 * smoothstep(0.42, 0.68, GuNoise(input.own * 2.4) * 0.72 + texel.g * 0.55 + 0.10 * normal.y));
                    }
                }
                else
                {
                    albedo *= 1 - 0.22 * _GuCover.z;
                    half snow = GuSnow(positionWS, normal.y);

                    [branch] if (snow > 0.01)
                    {
                        // By handfuls on a painted crown too, on what of it is light; where they are smaller than a dot of the picture, evenly.
                        half n = lerp(GuNoise(input.own * 1.3), 0.5, saturate(far / 1100));
                        albedo = lerp(albedo, half3(0.74, 0.79, 0.87), snow * 0.9 * smoothstep(0.50, 0.80, n * 0.55 + sqrt(texel.g) * 0.9 + 0.06 * normal.y));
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
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #define _ALPHATEST_ON 1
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
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #define _ALPHATEST_ON 1
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
