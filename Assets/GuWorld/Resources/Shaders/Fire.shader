// GU World's fire (Scripts/World/Living/Blaze.cs): every speck of it is alive. Two layers of noise climb through it, the
// finer twice as fast as the other; they pull it aside, tear it and eat it away from the tip down as it ends, so no two
// flames are alike and none is a candle. Two shapes: a tongue that stands on what burns (_Puff 0; one broader than it is high
// is a low rim of many licks, one as high as a tree's crown is torn into licks no larger than a man), and a puff for a fire that
// flies (_Puff 1), which cools as it lives: white, yellow, orange, red in its folds, and what is left is soot.
// The heart hides what is behind it, the edge only adds its light. Found by name (GuWorld/Fire).
// The particle gives: its colour (alpha: how strong it is), the place in the picture, its age (0-1), a number of its own, its breadth and height.
Shader "GuWorld/Fire"
{
    Properties
    {
        _Torn("Two noises, each running on into itself", 2D) = "gray" {}
        _Puff("A puff that flies, not a tongue that stands", Float) = 0
        _Hot("How hot a puff begins: the less, the more orange and red stands between its bright hearts", Float) = 0.35
        _Cools("How fast a puff cools over its life", Float) = 1.75
        _Bright("How bright", Float) = 1
        _Day("How light it is (what is soot is seen by that)", Float) = 1
        _Soft("Fades so many metres before what it runs into (0 not)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Fire"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_Torn);
            SAMPLER(sampler_Torn);

            CBUFFER_START(UnityPerMaterial)
                float4 _Torn_ST;
                float _Puff;
                float _Hot;
                float _Cools;
                float _Bright;
                float _Day;
                float _Soft;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 colour : COLOR;
                // The place in the picture; the age, 0-1; a number of its own, 0-1.
                float4 uv : TEXCOORD0;
                // Its breadth (less than nought: seen in a mirror) and its height, metres.
                float2 size : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 colour : COLOR;
                float4 uv : TEXCOORD0;
                // How many times broader it is than high; its height, metres.
                float2 longer : TEXCOORD1;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.colour = input.colour;
                output.uv = input.uv;
                output.longer = float2(abs(input.size.x) / max(0.01, abs(input.size.y)), abs(input.size.y));

                return output;
            }

            half3 Hue(half heat)
            {
                half3 c = lerp(half3(0.60, 0.060, 0.005), half3(1.60, 0.34, 0.025), saturate(heat * 2.8));
                c = lerp(c, half3(2.30, 0.95, 0.14), saturate(heat * 2.2 - 0.75));

                return lerp(c, half3(2.70, 1.80, 0.62), saturate(heat * 2.2 - 1.35));
            }

            half4 Tongue(float2 uv, float age, float own, half strong, float tall)
            {
                // A great flame is not a small one seen near: its licks are as large as the small one's, there are more of them, and they stand close.
                float many = clamp(tall / 2.6, 1, 3.2), great = saturate(many - 1);
                float2 to = uv * float2(many, many * lerp(1, 0.66, great));
                float2 a = SAMPLE_TEXTURE2D(_Torn, sampler_Torn, float2(to.x * 0.42 + own * 7.3, to.y * 0.55 - _Time.y * 0.95 + own * 3.1)).rg;
                float2 b = SAMPLE_TEXTURE2D(_Torn, sampler_Torn, float2(to.x * 1.05 + own * 1.7, to.y * 1.15 - _Time.y * 1.90 + own * 5.9)).rg;
                float v = uv.y;
                float aside = uv.x * 2 - 1;
                // Pulled aside the more the higher.
                float x = aside + ((a.r - 0.5) * 1.5 + (b.g - 0.5) * 0.55) * v / sqrt(many);
                float wide = lerp(0.62, 0.80, great) * sqrt(saturate(v * 6 + 0.10)) * pow(saturate(1 - v), 0.75);
                float body = 1 - abs(x) / max(0.04, wide);
                float torn = a.g * 0.55 + b.r * 0.45;
                body = body * lerp(0.9, 0.7, great) + (torn - 0.52) * (0.9 + 1.6 * v + 0.9 * great) - smoothstep(0.35, 1, age) * (0.25 + 0.9 * v);
                // It thins to nothing at its foot, its tip and its sides: no picture ends in a line. At the foot by licks as well, now higher, now lower, and it is
                // darker there than a little above: a round bright foot made a drop of every flame that stood on a bough.
                float foot = 0.02 + 0.22 * b.g;
                half stands = smoothstep(foot - 0.02, foot + 0.26, v);
                half rim = stands * smoothstep(0, 0.22, 1 - v) * smoothstep(0, 0.25, 1 - abs(aside));
                half heat = saturate(body * 1.05 + 0.04 - v * 0.30 - 0.30 * (1 - stands));
                // Dying it grows thin, not dark: it still glows, but hides nothing any more. Brown strokes stood in the sky where it had been.
                half dying = smoothstep(0.40, 0.85, age);
                half cover = smoothstep(0, 0.55, body) * rim * strong * (1 - 0.75 * smoothstep(0.5, 0.95, age));

                return half4(Hue(heat) * (cover * _Bright), cover * lerp(0.30 - 0.28 * dying, 0.90 - 0.60 * dying, heat));
            }

            // A low fire along the ground: as many licks side by side as it is long for its height.
            half4 Rim(float2 uv, float age, float own, half strong, float longer)
            {
                float x = uv.x * longer;
                float v = uv.y;
                float2 a = SAMPLE_TEXTURE2D(_Torn, sampler_Torn, float2(x * 0.30 + own * 7.3, v * 0.30 - _Time.y * 0.75 + own * 3.1)).rg;
                float2 b = SAMPLE_TEXTURE2D(_Torn, sampler_Torn, float2(x * 0.72 + own * 1.7, v * 0.80 - _Time.y * 1.55 + own * 5.9)).rg;
                // How high it licks here. Its foot is no line: it is rooted nearer in the middle than at its ends, and lick by lick now nearer, now farther; straight
                // below, every flame seen from above was a pale tile of two metres.
                float aside = uv.x * 2 - 1;
                float sway = ((a.r - 0.5) * 0.9 + (b.g - 0.5) * 0.35) * v;
                float tip = 0.22 + 0.78 * smoothstep(0.28, 0.74, SAMPLE_TEXTURE2D_LOD(_Torn, sampler_Torn, float2((x + sway) * 0.46 + own * 4.1, own * 2.3 - _Time.y * 0.32), 0).g);
                float foot = 0.22 * aside * aside + 0.30 * SAMPLE_TEXTURE2D_LOD(_Torn, sampler_Torn, float2(x * 0.63 + own * 9.7, own * 5.1), 0).r;
                float ends = smoothstep(0, 0.35, 1 - abs(aside));
                float torn = a.g * 0.55 + b.r * 0.45;
                float body = (1 - v / max(0.05, tip * (0.35 + 0.65 * ends))) * 0.95 + (torn - 0.52) * (0.7 + 1.5 * v) - smoothstep(0.35, 1, age) * (0.25 + 0.9 * v);
                half stands = smoothstep(foot, foot + 0.24, v);
                half rim = stands * smoothstep(0, 0.15, 1 - v) * ends;
                half heat = saturate(body * 1.05 + 0.06 - v * 0.25 - 0.26 * (1 - stands));
                half cover = smoothstep(0, 0.5, body) * rim * strong;

                return half4(Hue(heat) * (cover * _Bright), cover * lerp(0.30, 0.90, heat));
            }

            half4 Puff(float2 uv, float age, float own, half strong)
            {
                float2 to = uv * 2 - 1;
                float far = length(to);
                float a = SAMPLE_TEXTURE2D(_Torn, sampler_Torn, float2(uv.x * 0.55 + own * 7.3, uv.y * 0.55 + own * 3.1 - age * 0.30)).r;
                float b = SAMPLE_TEXTURE2D(_Torn, sampler_Torn, float2(uv.x * 1.2 + own * 1.7 + age * 0.2, uv.y * 1.2 + own * 5.9 - age * 0.55)).g;
                float torn = a * 0.6 + b * 0.4;
                float body = 1 - far * 1.05 + (torn - 0.5) * 1.5;
                half heat = saturate(body * 1.1 + _Hot - age * _Cools + (torn - 0.5) * 0.5);
                half cover = smoothstep(0.05, 0.65, body) * smoothstep(0, 0.35, 1 - far) * strong;
                half soot = saturate(1 - heat * 3.2);
                half solid = cover * lerp(0.36, 0.85, heat);
                half3 colour = lerp(Hue(heat) * _Bright, half3(0.085, 0.075, 0.066) * _Day, soot * soot);

                // Smoke takes the place of what is behind it, fire gives more than it takes.
                return half4(colour * lerp(cover, solid, soot), solid);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 colour;

                [branch] if (_Puff > 0.5)
                {
                    colour = Puff(input.uv.xy, input.uv.z, input.uv.w, input.colour.a);
                }
                else if (input.longer.x > 1.25)
                {
                    colour = Rim(input.uv.xy, input.uv.z, input.uv.w, input.colour.a, input.longer.x);
                }
                else
                {
                    colour = Tongue(input.uv.xy, input.uv.z, input.uv.w, input.colour.a, input.longer.y);
                }

                colour.rgb *= input.colour.rgb;

                [branch] if (_Soft > 0)
                {
                    float raw = SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                    // Without a depth picture it reads as nothing or as all.
                    colour *= raw <= 0.000001 || raw >= 0.999999 ? 1 : saturate((LinearEyeDepth(raw, _ZBufferParams) - input.positionCS.w) / _Soft);
                }

                return colour;
            }
            ENDHLSL
        }
    }
}
