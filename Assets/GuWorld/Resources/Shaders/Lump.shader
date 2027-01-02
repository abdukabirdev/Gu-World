// GU World's water in the air (Scripts/World/Living: a thrown ball of it, a wall of it that runs over the land). Water one looks through
// turns what is behind it about: the sky stands below in it, the ground above; its edge mirrors, the sun burns in it and gathers on its far
// side. Where it is torn it is white. The vertex colour's red: how white; its alpha: how whole. Found by name (GuWorld/Lump).
Shader "GuWorld/Lump"
{
    Properties
    {
        _Depth("The colour it has where it is thick", Color) = (0.030, 0.115, 0.120, 1)
        _Through("The colour the sun gives it where it is thin", Color) = (0.20, 0.52, 0.46, 1)
        _Ripples("How fine its ripples are", Float) = 3
        _Runs("How fast they run over it", Float) = 1.5
        _Clear("How much one sees through it", Float) = 0.42
        _Lace("Metres to one of its picture's places; 0: its white runs in strands", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+20" }

        Pass
        {
            Name "Lump"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Depth;
                half4 _Through;
                float _Ripples;
                float _Runs;
                float _Clear;
                float4 _Lace;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"
            #include "Rings.hlsl"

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
                float3 own : TEXCOORD2;
                half4 colour : TEXCOORD3;
                half fog : TEXCOORD4;
                float2 uv : TEXCOORD5;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.own = input.positionOS.xyz;
                output.colour = input.colour;
                output.uv = input.uv;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 at = input.own * _Ripples;
                at.y += _Time.y * _Runs;
                half3 shiver = half3(GuNoise(at), GuNoise(at + 17), GuNoise(at + 41)) - 0.5;
                shiver += (half3(GuNoise(at * 2.7 + 5), GuNoise(at * 2.7 + 23), GuNoise(at * 2.7 + 59)) - 0.5) * 0.5;

                [branch] if (_Lace.x > 0)
                {
                    // A great wall of water has small ripples too: without them it was glass.
                    shiver += (half3(GuNoise(at * 7.1 + 11), GuNoise(at * 7.1 + 37), GuNoise(at * 7.1 + 71)) - 0.5) * 0.45;
                }

                half3 normal = normalize(normalize(input.normalWS) + shiver * 0.55);
                half faces = saturate(dot(normal, view));

                Light sun = GetMainLight();
                half lit = GuSunAt(input.positionWS);
                half3 around = SampleSH(half3(0, 1, 0));
                half3 light = sun.color * lit * 0.8 + around;
                half3 top = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 low = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                half3 earth = half3(0.060, 0.080, 0.032) * light;
                // What is seen through it, upside down.
                half3 bent = refract(-view, normal, 0.72);
                half3 behind = -normal * 0.9 + bent;
                half3 beyond = lerp(earth, lerp(low, top, saturate(behind.y * 1.2)), smoothstep(-0.16, 0.22, behind.y));
                half3 colour = lerp(_Depth.rgb * light * 1.5, beyond, _Clear + 0.30 * (1 - faces));
                // The sun comes through and gathers on the side away from it.
                half gathers = pow(saturate(dot(-normal, sun.direction) * 0.5 + 0.5), 5) + pow(saturate(dot(-view, sun.direction)), 6) * (1 - faces);
                colour += _Through.rgb * sun.color * lit * gathers * 0.55;
                // Its edge is a mirror.
                half mirror = 0.03 + 0.85 * pow(1 - faces, 4);
                half3 back = reflect(-view, normal);
                colour = lerp(colour, back.y > 0 ? lerp(low, top, saturate(back.y * 1.3)) : lerp(low, earth, saturate(-back.y * 3)), mirror);
                // (On a great wall of it the sun breaks into sparks: in one piece it was spilt milk.)
                half sparks = _Lace.x > 0 ? 1.1 * smoothstep(0.56, 0.74, GuNoise(at * 15 + 3)) : 5;
                colour += sun.color * lit * pow(saturate(dot(normal, normalize(sun.direction + view))), _Lace.x > 0 ? 260 : 180) * sparks;
                // Where it is torn: white, in strands that run down it.
                half strands = GuNoise(float3(input.uv.x * 9, input.uv.y * 3.1 - _Time.y * 4, 3)) * 0.55 + GuNoise(float3(input.uv.x * 23, input.uv.y * 7.3 - _Time.y * 6, 9)) * 0.45;
                half white = smoothstep(1.04 - input.colour.r * 1.15, 1.32 - input.colour.r * 1.05, strands + 0.24);

                [branch] if (_Lace.x > 0)
                {
                    half bright;
                    // Foam rides over it: lace on its back, thick and torn at its crest and where it ploughs the ground.
                    white = GuFoam(input.uv * _Lace.xy + float2(0, _Time.y * _Runs * 0.35), saturate(input.colour.r + (strands - 0.5) * 0.35), bright);
                    strands = lerp(0.35, 1, bright);
                }

                colour = lerp(colour, half3(0.84, 0.90, 0.92) * light * (0.62 + 0.4 * strands), white);
                half alpha = lerp(_Lace.x > 0 ? 0.93 : 0.80 + 0.18 * mirror, 0.97, white);
                half whole = input.colour.a;
                alpha *= smoothstep(0, 0.35, whole + (strands - 0.6) * 1.4 * (1 - whole)) * saturate(whole * 6);

                return half4(GuMisted(colour, input.fog), saturate(alpha));
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
