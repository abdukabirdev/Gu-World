// GU World's whirlwind: a pillar of air that turns and shows by what it carries (Scripts/World/Living/Phenomena). Strands of it
// climb in a slant round it; where one looks along its side it thins out, so that it has no edge. uv: round it (0-1) and metres up.
// _Turn: how far it has turned. _Fire: how much of it burns. Found by name (GuWorld/Funnel).
Shader "GuWorld/Funnel"
{
    Properties
    {
        _Colour("What it carries", Color) = (0.46, 0.42, 0.36, 1)
        _Fire("How much of it burns", Range(0, 1)) = 0
        _Turn("How far it has turned", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" }

        Pass
        {
            Name "Funnel"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Colour;
                half _Fire;
                float _Turn;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half whole : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.whole = input.colour.a;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float high = input.uv.y;
                // It turns faster below, where it is narrow; its strands lean with the turn.
                float a = input.uv.x * 6.2831853 + _Turn * (0.7 + 0.5 * exp(-high * 0.12)) + high * 0.23;
                float2 ring = float2(cos(a), sin(a));
                float climbs = high * 0.16 - _Time.y * 0.55;
                float strands = GuNoise(float3(ring * 2.1, climbs)) * 0.5 + GuNoise(float3(ring * 5.3, climbs * 2.3 + 5)) * 0.32 + GuNoise(float3(ring * 12.1, climbs * 4.1 + 9)) * 0.18;
                half thick = smoothstep(0.02, 0.55, abs(dot(normal, view)));
                half alpha = saturate(smoothstep(0.30, 0.72, strands) * 0.62 + 0.10) * thick * input.whole;

                Light sun = GetMainLight();
                half3 light = sun.color * (0.35 + 0.65 * saturate(dot(normal, sun.direction) * 0.5 + 0.5)) * GuSunAt(input.positionWS) + SampleSH(half3(0, 1, 0));
                half3 colour = _Colour.rgb * light * (0.62 + 0.55 * strands);

                // Flames in it: dark red between the strands, yellow in the thick of them, soot toward its top.
                half burns = _Fire * saturate(1.25 - high / 30);
                half hot = saturate(strands * 1.9 - 0.45);
                half3 flame = lerp(half3(0.55, 0.05, 0.01), half3(2.6, 0.72, 0.12), hot);
                flame = lerp(flame, half3(4.2, 2.5, 0.9), saturate(hot * 2.2 - 1.35));
                colour = lerp(colour, colour * 0.35, _Fire) + flame * burns * 0.9;
                alpha = saturate(alpha * (1 + 0.45 * burns));

                return half4(GuMisted(colour, input.fog) * alpha, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
