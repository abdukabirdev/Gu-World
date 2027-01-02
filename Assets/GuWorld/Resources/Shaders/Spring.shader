// Water on a cave's floor. Still, it is a dark mirror of what glows round it; a spring's is full of light: it wells up in the middle and runs
// out in rings, with threads of brightness drifting through it. On a disc of radius one.
Shader "GuWorld/Spring"
{
    Properties
    {
        _CaveLight("Light", 3D) = "black" {}
        _CaveFrom("The box of light: its corner", Vector) = (0, 0, 0, 0)
        _CaveSize("One over its sides", Vector) = (1, 1, 1, 0)
        _Hue("The glow", Color) = (0.5, 0.8, 1, 1)
        _Wells("A spring (1) or still water (0)", Float) = 1
        _Wide("Its radii, metres", Vector) = (5, 5, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CaveFrom;
                float4 _CaveSize;
                half4 _Hue;
                float4 _Wide;
                half _Wells;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"
            #include "Cave.hlsl"

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 at : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.at = input.positionOS.xz * _Wide.xy;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            // The face's height: small waves, and a spring's rings running out from where it wells up.
            float Face(float2 p, float t)
            {
                float still = GuNoise(float3(p * 1.1, t * 0.35)) + 0.5 * GuNoise(float3(p * 2.9 + 7, t * 0.6));
                float far = length(p);
                float rings = sin(far * 5.2 - t * 3.1) * exp(-far * 0.55) * 0.9 + 1.6 * exp(-far * far * 3) * (0.7 + 0.3 * sin(t * 5.3));

                return still * 0.35 + rings * _Wells;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float2 p = input.at;
                float3 look = _WorldSpaceCameraPos - input.positionWS;
                float away = length(look);
                look /= away;
                float e = 0.06 + away * 0.006;
                float here = Face(p, t);
                float3 normal = normalize(float3(here - Face(p + float2(e, 0), t), e / (0.045 + 0.05 * _Wells), here - Face(p + float2(0, e), t)));
                half4 lit = GuCave(input.positionWS + float3(0, 0.6, 0), _CaveFrom.xyz, _CaveSize.xyz);
                float3 mirrored = reflect(-look, normal);
                mirrored.y = abs(mirrored.y) + 0.05;
                half3 before = GuCave(input.positionWS + mirrored * 5, _CaveFrom.xyz, _CaveSize.xyz).rgb + GuCave(input.positionWS + mirrored * 11, _CaveFrom.xyz, _CaveSize.xyz).rgb;
                half rim = 0.03 + 0.97 * pow(1 - saturate(dot(normal, look)), 5);
                half3 mirror = before * 0.34 * rim;

                // The light within: threads that wind about each other, drawn aside by the eye's own place as if they hung deeper.
                float2 deep = p - look.xz / max(0.25, look.y) * 0.7;
                float warp = GuNoise(float3(deep * 0.7, t * 0.12)) * 2.4;
                float threads = pow(1 - abs(GuNoise(float3(deep * 1.25 + warp, t * 0.21)) * 2 - 1), 5);
                threads += 0.6 * pow(1 - abs(GuNoise(float3(deep * 2.6 - warp + 9, t * 0.33)) * 2 - 1), 7);
                float far = length(p / _Wide.xy);
                half middle = exp(-dot(p, p) * 0.32);
                half3 within = _Hue.rgb * (0.16 + 0.55 * threads + 1.25 * middle) + half3(1, 1, 1) * (0.5 * middle * middle + 0.22 * threads * threads);
                half3 still = half3(0.010, 0.020, 0.022) + lit.rgb * half3(0.05, 0.09, 0.09) * (0.6 + 0.6 * threads);
                half3 colour = lerp(still, within * 1.25, _Wells) + mirror;
                half thick = lerp(0.55 + 0.4 * rim, 0.72 + 0.28 * saturate(threads + middle), _Wells);

                return half4(GuCaveAir(colour, lit, away, input.fog), thick * smoothstep(1.0, 0.88, far));
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
