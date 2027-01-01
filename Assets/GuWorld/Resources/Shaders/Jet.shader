// GU World's jet of water: a tube that flies from the hand to what it strikes (Scripts/World/Living/Shots.cs).
// Fast water is not glass: it is full of air, white in long strands along its flight with darker clear ones between
// them, and has no edge to see, it thins out into spray toward its sides and its ends. uv: round it (0-1) and metres along it; the vertex colour's alpha: how whole it
// is there, its red how far from the hand (0-1). Found by name (GuWorld/Jet).
Shader "GuWorld/Jet"
{
    Properties
    {
        _Clear("The water", Color) = (0.10, 0.20, 0.22, 1)
        _White("What is torn white", Color) = (0.86, 0.91, 0.94, 1)
        _Speed("Metres a second", Float) = 16
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+20" }

        Pass
        {
            Name "Jet"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Clear;
                half4 _White;
                float _Speed;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"

            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;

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
                half4 colour : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.colour = input.colour;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                // Round it without a seam: the angle is taken as a place on a ring.
                float2 ring = float2(cos(input.uv.x * 6.2831853), sin(input.uv.x * 6.2831853));
                float along = input.uv.y - _Time.y * _Speed;
                float strands = GuNoise(float3(ring * 3.1, along * 0.55)) * 0.45 + GuNoise(float3(ring * 7.3, along * 1.1 + 7)) * 0.35 + GuNoise(float3(ring * 15, along * 2.6 + 3)) * 0.2;
                half far = input.colour.r;
                half white = smoothstep(0.42 - 0.22 * far, 0.66 - 0.16 * far, strands);
                // How much of it one looks through: most in the middle, none at its side.
                half thick = smoothstep(0.02, 0.62, saturate(dot(normal, view)));
                normal = normalize(normal + (half3(GuNoise(float3(ring * 6, along * 3)), GuNoise(float3(ring * 6 + 4, along * 3)), GuNoise(float3(ring * 6 + 9, along * 3))) - 0.5) * 0.7);

                Light sun = GetMainLight();
                half3 light = sun.color * (0.35 + 0.65 * saturate(dot(normal, sun.direction) * 0.5 + 0.5)) * GuSunAt(input.positionWS) + SampleSH(half3(0, 1, 0));
                half3 top = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 horizon = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                half3 mirrored = reflect(-view, normal);
                half3 sky = lerp(horizon, top, saturate(mirrored.y * 1.4));
                half glint = pow(saturate(dot(normal, normalize(sun.direction + view))), 60) * 1.2;

                half3 colour = lerp(_Clear.rgb * light, sky, 0.30);
                colour = lerp(colour, _White.rgb * light * (0.55 + 0.35 * strands), 0.25 + 0.75 * white);
                colour += sun.color * glint * (1 - 0.6 * white);
                half alpha = lerp(0.60, 0.96, white) * thick * (0.72 + 0.5 * strands);
                // It is torn to rags toward its ends, and where it has come far.
                half whole = input.colour.a * (1 - 0.35 * far);
                alpha *= smoothstep(0, 0.45, whole + (strands - 0.55) * 1.6 * (1 - whole)) * saturate(whole * 5);

                return half4(GuMisted(colour, input.fog), saturate(alpha));
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
