// The shade of a tree that stands beyond the reach of the shadow map (Scripts/World/Forest.Mountain): a soft dark patch
// on the ground from its foot to where the shadow of its crown falls, laid along the slope. It comes in where the
// engine's own shadows go out, and goes out where the far land's picture has the woods painted on it.
Shader "GuWorld/Shade"
{
    Properties
    {
        _Deep("How dark", Range(0, 1)) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Mountain.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Deep;
            CBUFFER_END

            // Where it comes in (from, to) and where it goes out (from, to), metres from the eye.
            float4 _GuShadeReach;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half share : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 at = TransformObjectToWorld(input.positionOS.xyz);
                float3 to = _WorldSpaceCameraPos - at;
                float far = length(to);
                float middle = distance(TransformObjectToWorld(float3(0, 0, 0)), _WorldSpaceCameraPos);
                output.positionWS = at;
                // Drawn a little nearer than it lies, or the ground's small bumps would cut holes in it.
                output.positionCS = TransformWorldToHClip(at + to / max(1, far) * min(far * 0.4, 0.5 + far * 0.012));
                output.uv = input.positionOS.xz;
                output.share = smoothstep(_GuShadeReach.x, _GuShadeReach.y, middle) * (1 - smoothstep(_GuShadeReach.z, _GuShadeReach.w, middle)) * (1 - GuHaze(at));

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half ragged = GuPatch(input.positionWS.xz * 0.85) - 0.5;
                half inside = smoothstep(0, 0.55, 1 - length(input.uv) + ragged * 0.55 * saturate(3 - 3 * length(input.uv)));

                return half4(lerp(half3(1, 1, 1), half3(0.26, 0.31, 0.40), inside * input.share * _Deep), 1);
            }
            ENDHLSL
        }
    }
}
