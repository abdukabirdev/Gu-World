// GU World's small growth: grass, flowers, ferns, reeds, mushrooms, fallen leaves. Colour from the
// vertices (as the eye sees it, so it is made linear here), an optional sheet of leaves cut out by
// its alpha; drawn from both sides and lit as the ground it grows on, with a little of the sun
// coming through. It bows with the wind by the vertices' alpha (0 at the root), lies down under the
// hero's feet, gives way to a blow (Living.hlsl) and sinks into the ground where the grass ends.
// No depth pass: nothing asks for the depth of a blade. Instancing on.
Shader "GuWorld/Grass"
{
    Properties
    {
        [MainTexture] _BaseMap("Leaves (ferns, fallen leaves)", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha cut-off", Range(0, 1)) = 0.35
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha clip", Float) = 0
        _Wrap("Light wrap (half-Lambert share)", Range(0, 1)) = 0.45
        _Ambient("Ambient share", Range(0, 2)) = 1
        _Through("Light through the blades", Range(0, 1)) = 0.4
        _Upward("Lit as the ground is", Range(0, 1)) = 0.6
        _Sway("Sway in the wind", Range(0, 1)) = 0.2
        _Sinks("Sinks where the grass ends", Range(0, 1)) = 1
        _Grows("Its year: grass 0, flowers 1, ferns 2, reeds 3, this autumn's leaves 4, old ones 5, needles and twigs 6, mushrooms 7", Float) = 6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+20" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Mountain.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Cutoff;
                half _Wrap;
                half _Ambient;
                half _Through;
                half _Upward;
                half _Sway;
                half _Sinks;
                half _Grows;
            CBUFFER_END

            #include "Living.hlsl"

            // The hero's feet and how far round them the grass lies down (0: nobody walks).
            float4 _GuFeet;
            // The middle of the grass (x, z), where it ends, over how many metres it sinks.
            float4 _GuGrassEnd;
            // The wind now, metres a second (x, z), and how far it has blown so far (x, z): the gusts go with it.
            float4 _GuWind;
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
                half4 normalWS : TEXCOORD2;
                // The sky's light; the sun that comes past the clouds and the mountain.
                half4 ambient : TEXCOORD3;
                half3 colour : COLOR;
                #if defined(_ALPHATEST_ON)
                // What lies over the leaves of a sheet: soot, rime, snow (its colour by its share; its share). The sheet's own green would eat it.
                half4 over : TEXCOORD4;
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // One more layer over the plant: black, white, whatever grows under it.
            void Lay(inout half3 colour, inout half4 over, half3 with, half much)
            {
                #if defined(_ALPHATEST_ON)
                over = half4(lerp(over.rgb, with, much), over.a + (1 - over.a) * much);
                #else
                colour = lerp(colour, with, much);
                #endif
            }

            // Where a point of the tuft is now: `foot` is its root, `free` how far the wind takes it.
            float3 Bowed(float3 at, float3 foot, half free, half trodden)
            {
                float high = max(0, at.y - foot.y);
                float ends = saturate((_GuGrassEnd.z - distance(foot.xz, _GuGrassEnd.xy)) / max(0.01, _GuGrassEnd.w));
                at = lerp(foot - float3(0, 0.04, 0), at, lerp(1, ends, _Sinks));

                // Gusts run over the field with the wind; each tuft shivers by itself. What leans comes down a little.
                float strong = min(1.6, length(_GuWind.xy) * 0.16);
                float2 run = foot.xz - _GuWind.zw * 1.3;
                float gust = 0.55 + 0.28 * sin(dot(run, float2(0.21, 0.12))) + 0.17 * sin(dot(run, float2(-0.15, 0.33)) + 1.7);
                float shiver = sin(_Time.y * 3.1 + foot.x * 1.7 + foot.z * 2.3) + 0.4 * sin(_Time.y * 7.3 + at.x * 3.1 + at.z * 2.7);
                float2 lean = _GuWind.xy / max(0.1, length(_GuWind.xy)) * strong * gust + shiver * 0.10 * (0.4 + strong) * float2(0.8, 0.6);
                lean *= free * _Sway * 2.5;
                // Bent over it is as long as it was: a storm drew the reeds' plumes out into long threads.
                float upright = rsqrt(1 + dot(lean, lean));
                at.xz += lean * high * upright;
                at.y -= high * (1 - upright);

                // Under the hero's feet it lies down, away from them.
                float2 off = foot.xz - _GuFeet.xz;
                float far = length(off);
                float under = saturate(1 - far / max(0.01, _GuFeet.w)) * step(0.02, _GuFeet.w) * saturate(1.5 - abs(_GuFeet.y - foot.y));
                under = under * (2 - under);
                at.xz += off / max(0.08, far) * under * high * 0.8;
                at.y -= under * high * 0.62;
                at += GuShock(foot, high, 0);

                // Where many feet have passed it stays down.
                at.xz += float2(sin(foot.x * 9.1), cos(foot.z * 7.3)) * trodden * high * 0.5;
                at.y -= trodden * high * 0.5;

                return at;
            }

            // What the time of the year makes of a plant: how many of them are out (x), how high it stands (y), how much its green turns with the grass's (z).
            half3 Time()
            {
                half3 of = half3(1, 1, 0);

                [branch] if (_GuYear.w > 0.5)
                {
                    of = _Grows < 0.5 ? half3(1, _GuYear.y, 1) : _Grows < 1.5 ? half3(_GuGrassHue.w, lerp(1, _GuYear.y, 0.5), 1) : _Grows < 2.5 ? half3(0.35 + 0.65 * smoothstep(0.22, 0.60, _GuEarthHue.w), _GuEarthHue.w, 2) : _Grows < 3.5 ? half3(1, 1, 1)
                        : _Grows < 4.5 ? half3(_GuYear.z, 1, 0) : _Grows < 5.5 ? half3(0.35 + 0.65 * _GuYear.z, 1, 0) : _Grows < 6.5 ? half3(1, 1, 0) : half3(_GuFloorHue.w, 1, 0);
                }

                return of;
            }

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 foot = TransformObjectToWorld(float3(0, 0, 0));
                half4 ground = GuGroundAt(foot.xz);
                float3 stands = TransformObjectToWorld(input.positionOS.xyz);
                half3 time = Time();
                float own = frac(sin(dot(foot.xz, float2(12.9898, 78.233))) * 43758.5453);
                // A fern is last year's, brown and laid low, or this year's, and each has its own day to rise and to wither.
                half fern = _GuYear.w > 0.5 && _Grows > 1.5 && _Grows < 2.5 ? 1 : 0;
                half fresh = fern * step(own, smoothstep(0.26, 0.80, _GuEarthHue.w));
                time.y = fern < 0.5 ? time.y : fresh > 0.5 ? max(0.5, _GuEarthHue.w) : 0.28;
                // The snow stands round them as deep as it lies: of low growth nothing is seen, tall grass looks out of it.
                half buried, lain = GuSnowLand(foot, 1, buried);
                // Of the fallen leaves most are under it, and a few on it, blown there since.
                half litter = _Grows > 3.5 && _Grows < 5.5 ? 1 : 0;
                time.x *= 1 - 0.75 * litter * lain;
                // They come and go one by one.
                stands = own < time.x ? stands : foot - float3(0, 0.1, 0);
                stands.y = foot.y + (stands.y - foot.y) * time.y;
                stands.y -= lain > 0.01 ? GuSnowAt(foot.y + GuSnowEdge(foot.xz)).x * GuThawed(foot.xz) * lain : 0;
                // The nearer the fire came, the less of a stem is left.
                stands.y = foot.y + (stands.y - foot.y) * lerp(1, 0.38, smoothstep(0.35, 0.75, ground.r));
                output.positionWS = Bowed(stands, foot, input.colour.a * (1 - 0.8 * ground.b), ground.a);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                half3 normal = normalize(TransformObjectToWorldDir(input.normalOS) * (1 - _Upward) + half3(0, _Upward, 0));
                output.normalWS = half4(normal, GuFar(foot, output.positionCS.z));
                output.ambient = half4(max(half3(0, 0, 0), SampleSH(normal)) * _Ambient, GuSunAt(foot));
                output.uv = input.uv;
                // The vertices keep the colour as the eye sees it.
                half3 colour = input.colour.rgb * input.colour.rgb * _BaseColor.rgb;

                // On the bare mountain the green blades take a share of the hue of the ground they grow from.
                if (_GuCover.x != 0)
                {
                    half3 land = SAMPLE_TEXTURE2D_LOD(_GuLand, sampler_GuLand, foot.xz / (GU_HALF * 2) + 0.5, 0).rgb;
                    half green = saturate((colour.g - max(colour.r, colour.b)) * 5 / max(0.02, colour.g));
                    // The more glaring the green, the more of it.
                    half most = max(colour.r, max(colour.g, colour.b));
                    half rich = saturate(((most - min(colour.r, min(colour.g, colour.b))) / max(0.02, most) - 0.62) * 3.5);
                    colour = lerp(colour, land * (dot(colour, half3(0.3, 0.59, 0.11)) / max(0.01, dot(land, half3(0.3, 0.59, 0.11)))), (0.45 + 0.30 * rich) * green);
                    // A fern's green is that of its sheet.
                    colour *= lerp(half3(1, 1, 1), _GuGrassHue.rgb, time.z > 1.5 ? 1 : time.z * green);
                    // What is dry is straw, whatever green it was: of the bluish green of the reeds the autumn's hue made a pink.
                    half dry = saturate((_GuGrassHue.r / max(0.01, _GuGrassHue.g) - 1) * 1.4) * saturate(time.z) * green;
                    colour = lerp(colour, min(colour, colour.g * half3(1.27, 1, 0.56)), dry);
                }

                half4 over = 0;

                // What fell in autumn lies through the winter and is brown by spring; a fern withers where it stands, until its new fronds are up.
                [branch] if (_GuYear.w > 0.5)
                {
                    half old = litter > 0.5 ? (_GuYear.x > 20 ? saturate((_GuYear.x - 29) / 5) * 0.95 : 0.95) : fern * (1 - fresh) * 0.9;
                    // New fronds are lighter than the summer's.
                    colour *= lerp(half3(1, 1, 1), half3(1.25, 1.35, 0.80), fresh * saturate((11 - _GuYear.x) / 4));
                    Lay(colour, over, _Grows < 2.5 ? half3(0.104, 0.070, 0.040) : half3(0.096, 0.058, 0.034), old);
                }

                // Singed to rust, black from the tips down; soaked, white with rime.
                colour = lerp(colour, half3(0.200, 0.130, 0.055) * (0.5 + 2.2 * dot(colour, half3(0.3, 0.59, 0.11))), saturate(ground.r * 4));
                Lay(colour, over, half3(0.0130, 0.0108, 0.0092), saturate(ground.r * 2.4 - 0.75 + 0.5 * input.colour.a));
                colour *= 1 - 0.25 * ground.g;
                Lay(colour, over, half3(0.56, 0.64, 0.73), max(saturate(ground.b * 1.3), 0.75 * GuRimed(foot)) * (0.3 + 0.55 * input.colour.a));
                colour *= 1 - 0.22 * _GuCover.z;
                Lay(colour, over, GuSnowy(0.86), lain * (0.35 + 0.6 * input.colour.a) * (1 - 0.85 * litter));
                output.colour = colour;
                #if defined(_ALPHATEST_ON)
                output.over = over;
                #endif

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 albedo = input.colour;

                #if defined(_ALPHATEST_ON)
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(texel.a - _Cutoff);
                albedo *= texel.rgb;
                // The mountain's ferns and fallen leaves are duller than their sheets.
                albedo = _GuCover.x == 0 ? albedo : lerp(dot(albedo, half3(0.3, 0.59, 0.11)), albedo, 0.62) * half3(1.03, 0.90, 0.72);
                // The veins of the leaves still show in it.
                albedo = albedo * (1 - input.over.a) + input.over.rgb * (0.72 + 1.6 * dot(texel.rgb, half3(0.3, 0.59, 0.11)));
                #endif

                half3 normal = normalize(input.normalWS.xyz);
                Light main = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1, 1, 1, 1));
                half lambert = dot(normal, main.direction);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                // Looked at against the sun, the blades glow.
                half through = pow(saturate(dot(-view, main.direction)), 3) * _Through;
                half3 light = main.color * main.distanceAttenuation * input.ambient.w * (saturate((lambert + _Wrap) / (1 + _Wrap)) + through) * lerp(0.35, 1, main.shadowAttenuation);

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

                half3 colour = GuMisted(albedo * (light + input.ambient.rgb), input.normalWS.w);

                return half4(colour, 1);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
