// Sparks that rise from a spring and wander through its hall: every four corners of the mesh are one of them, all in the same place, and are
// drawn apart toward the eye here. uv: the corner; the normal: how fast it rises, its time, its size.
Shader "GuWorld/Motes"
{
    Properties
    {
        _Hue("The glow", Color) = (0.5, 0.8, 1, 1)
        _High("How high they go, metres", Float) = 8
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Hue;
                float _High;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 own : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half much : TEXCOORD1; };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                float gone = frac(_Time.y * input.own.x / _High + input.own.y);
                float3 at = TransformObjectToWorld(input.positionOS.xyz);
                float t = _Time.y * 0.35 + input.own.y * 60;
                at += float3(sin(t) + 0.5 * sin(t * 2.3 + 1), 0, cos(t * 0.83) + 0.5 * sin(t * 1.9)) * (0.25 + 1.3 * gone);
                at.y += gone * _High;
                float3 away = at - _WorldSpaceCameraPos;
                float3 right = normalize(cross(float3(0, 1, 0), away)), up = normalize(cross(away, right));
                // Never less than a dot of the screen: fainter instead.
                float far = length(away), size = max(input.own.z, far * 0.0016);
                at += (right * (input.uv.x - 0.5) + up * (input.uv.y - 0.5)) * size * 2;
                output.positionCS = TransformWorldToHClip(at);
                output.uv = input.uv * 2 - 1;
                output.much = smoothstep(0, 0.08, gone) * smoothstep(1, 0.55, gone) * (0.55 + 0.45 * sin(t * 7)) * (input.own.z * input.own.z) / (size * size) * exp(-far * 0.02);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half far = dot(input.uv, input.uv);
                half core = exp(-far * 9) * 1.5 + exp(-far * 3) * 0.28;

                return half4((_Hue.rgb * 0.8 + 0.25 * core) * (core * input.much * saturate(1 - far)), 0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
