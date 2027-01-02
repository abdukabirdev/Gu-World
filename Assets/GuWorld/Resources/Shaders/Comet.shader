// GU World's ball of fire (Scripts/World/Living/Flights): a round body whose heart is white with heat, wrapped in flame that is torn
// off backward into a tail. The mesh is a plain ball; here it is drawn out behind. Found by name (GuWorld/Comet).
Shader "GuWorld/Comet"
{
    Properties
    {
        _Tail("How long the tail is, in its own radii", Float) = 3.2
        _Seed("Its own", Float) = 0
        _Glow("How bright", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+30" }

        Pass
        {
            Name "Comet"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Tail;
                float _Seed;
                float _Glow;
            CBUFFER_END

            #include "Living.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 own : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half behind : TEXCOORD3;
            };

            Varyings Vertex(float4 positionOS : POSITION)
            {
                Varyings output;
                float3 p = positionOS.xyz;
                // The fore half stays round; behind it runs out, narrower and narrower, and sways.
                float behind = saturate(-p.z);
                float flows = _Time.y * 9 + _Seed;
                float lumps = GuNoise(float3(p.xy * 2.3, p.z * 1.7 + flows * 0.9)) - 0.5;
                output.behind = behind;
                p.xy *= (1 - 0.72 * behind * behind) * (1 + lumps * (0.25 + 0.9 * behind));
                p.z = p.z < 0 ? p.z * (1 + _Tail * behind) : p.z * 0.92;
                p.xy += behind * behind * 0.45 * float2(sin(flows * 1.3 + p.z * 1.9), cos(flows * 1.1 + p.z * 2.3));
                output.own = positionOS.xyz;
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(positionOS.xyz);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half faces = saturate(dot(normalize(input.normalWS), view));
                float flows = _Time.y * 5.5 + _Seed;
                float3 at = float3(input.own.xy * 2.1, input.own.z * 1.3 + flows);
                half flame = GuNoise(at) * 0.55 + GuNoise(at * 2.3 + 11) * 0.30 + GuNoise(at * 4.9 + 5) * 0.15;
                // Whole in its heart, in tongues at its edge and behind.
                half heat = faces * (1.25 - 0.55 * input.behind) + (flame - 0.5) * (0.9 + 0.9 * input.behind) - input.behind * 0.38;
                half body = smoothstep(0.10, 0.42, heat);
                half3 colour = lerp(half3(0.55, 0.055, 0.008), half3(1.0, 0.27, 0.035), smoothstep(0.10, 0.46, heat));
                colour = lerp(colour, half3(1.0, 0.68, 0.20), smoothstep(0.42, 0.82, heat));
                colour = lerp(colour, half3(1.0, 0.94, 0.74), smoothstep(0.80, 1.25, heat));
                half bright = lerp(1.2, 4.2, smoothstep(0.15, 1.1, heat)) * _Glow;

                return half4(colour * bright * body, body * 0.85);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
