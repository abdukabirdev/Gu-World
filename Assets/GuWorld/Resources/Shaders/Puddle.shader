// GU World's puddles: rain water standing in a hollow. Brown and murky by its depth, the ground seen
// through it at the rim, the sky lying on it at a low angle, rings of the raindrops, the sun's
// glitter. The mesh is a disc of radius one (uv from its middle). Found by name (GuWorld/Puddle).
Shader "GuWorld/Puddle"
{
    Properties
    {
        _Murk("Colour of the deep water", Color) = (0.075, 0.060, 0.040, 1)
        _Clarity("Clarity (metres seen into)", Range(0.02, 2)) = 0.16
        _Sun("Sun glitter", Range(0, 8)) = 2.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" }

        Pass
        {
            Name "Puddle"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Murk;
                half _Clarity;
                half _Sun;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"

            // The sky's colours, set by the game's atmosphere every frame.
            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;
            // How hard it rains now, 0-1.
            float _GuRain;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screen : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.screen = ComputeScreenPos(output.positionCS);
                output.uv = input.uv * 2 - 1;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            float Chance(float2 p)
            {
                return GuHash(float3(p.x, 0.37, p.y));
            }

            // The slope of the rings that the drops of rain leave, one drop at a time in each cell.
            float2 Rings(float2 p)
            {
                float2 slope = 0;

                for (int k = 0; k < 3; k++)
                {
                    float2 q = p * (2.3 + k * 0.9) + k * 7.31;
                    float2 cell = floor(q);
                    float clock = _Time.y * (1.1 + 0.25 * k) + Chance(cell + k * 31) * 5;
                    float turn = floor(clock);
                    float t = clock - turn;
                    float2 seat = float2(Chance(cell + turn * 3.1), Chance(cell + turn * 5.7 + 11)) * 0.5 + 0.25;
                    float2 off = q - cell - seat;
                    float far = length(off);
                    float ring = (far - t * 0.45) * 16;
                    slope += off / max(0.02, far) * sin(ring * 2) * exp(-ring * ring) * (1 - t) * step(Chance(cell + turn * 1.7 + 5), _GuRain * 1.1);
                }

                return slope;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 at = input.positionWS;
                float3 view = GetWorldSpaceNormalizeViewDir(at);
                // Breath of the wind, then the rain.
                float2 slope = (float2(GuNoise(float3(at.x * 3.1 + _Time.y * 0.4, 1.7, at.z * 3.1)), GuNoise(float3(at.x * 3.1, 9.2, at.z * 3.1 - _Time.y * 0.35))) - 0.5) * 0.05;
                slope += Rings(at.xz) * 0.55;
                float3 normal = normalize(float3(-slope.x, 1, -slope.y));

                // How much water lies under this point: by the scene's depth, else by how far the rim is.
                float2 screen = input.screen.xy / input.screen.w;
                float raw = SampleSceneDepth(screen);
                float across = LinearEyeDepth(raw, _ZBufferParams) - input.screen.w;
                float rim = saturate(1 - dot(input.uv, input.uv));
                float depth = raw <= 0.000001 || raw >= 0.999999 ? rim * 0.35 : max(0, across) * max(0.15, view.y);
                half murk = 1 - exp(-depth / _Clarity);

                Light sun = GetMainLight(TransformWorldToShadowCoord(at));
                half shadow = sun.shadowAttenuation;
                half3 water = _Murk.rgb * (sun.color * saturate(sun.direction.y) * lerp(0.4, 1, shadow) + SampleSH(float3(0, 1, 0)));

                half fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(normal, view)), 5);
                float3 mirrored = reflect(-view, normal);
                half3 top = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 horizon = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                half3 sky = lerp(horizon, top, saturate(mirrored.y * 1.6));
                half glitter = pow(saturate(dot(normal, normalize(sun.direction + view))), 220) * _Sun * shadow;

                // Seen through where it is shallow; the mirror covers what is under it.
                half alpha = saturate(murk * (1 - fresnel) + fresnel);
                half3 colour = lerp(water * murk, sky, fresnel) / max(0.05, alpha);
                colour = lerp(water, colour, saturate(alpha * 2)) + sun.color * glitter;
                alpha = saturate(alpha + glitter) * saturate(depth * 60);
                colour = GuMisted(colour, input.fog);

                return half4(colour, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
