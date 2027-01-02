// What a force leaves on a cave's wall: laid over the wall's own faces once more (Scripts/World/Mountain/Hollows). uv: where a place lies in
// the mark, −1 to 1, and since when it is there, how long it lasts (0: for good). Colour: which mark (red), its own chance (green), how
// strong (blue), how open the place is (alpha).
Shader "GuWorld/Scar"
{
    Properties
    {
        _CaveLight("Light", 3D) = "black" {}
        _CaveFrom("The box of light: its corner", Vector) = (0, 0, 0, 0)
        _CaveSize("One over its sides", Vector) = (1, 1, 1, 0)
        _Hue("The glow", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CaveFrom;
                float4 _CaveSize;
                half4 _Hue;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"
            #include "Cave.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; half4 colour : COLOR; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 uv : TEXCOORD2;
                nointerpolation half4 kind : TEXCOORD3;
                half2 more : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.kind = input.colour;
                output.more = half2(GuFar(output.positionWS, output.positionCS.z), input.colour.a);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 p = input.uv.xy;
                float own = input.kind.g * 97;
                int kind = (int)(input.kind.r * 5.1 + 0.5);
                half strong = input.kind.b;
                float3 at = input.positionWS;
                float rough = GuNoise(at * 7.3 + own) - 0.5, fine = GuNoise(at * 23 + own) - 0.5;
                half3 normal = normalize(input.normalWS);
                half3 albedo = 0;
                half alpha = 0, gloss = 0;
                float far = length(p);

                if (kind == 0)
                {
                    // A blade's: a dark slit with pale crushed lips, thinning out to its ends.
                    float wide = (1 - p.x * p.x) * (0.75 + 0.6 * rough);
                    float off = abs(p.y + 0.35 * (GuNoise(float3(p.x * 5 + own, 1, 1)) - 0.5));
                    half slit = smoothstep(0.34 * wide, 0.16 * wide, off) * step(0.02, wide);
                    half lips = smoothstep(wide, 0.35 * wide, off + 0.22 * fine);
                    albedo = lerp(half3(0.285, 0.275, 0.258) * (0.8 + 0.7 * fine), half3(0.010, 0.010, 0.011), slit);
                    alpha = max(slit, lips * 0.72);
                }
                else if (kind == 1)
                {
                    // A blow's: a bowl of crushed stone, cracks running out of it like a star.
                    float angle = atan2(p.y, p.x);
                    float ray = abs(frac(angle * 1.27 + own + 0.35 * sin(far * 5 + own)) - 0.5) * 2;
                    float rim = 0.40 + 0.28 * strong + 0.24 * rough;
                    half bowl = smoothstep(rim, rim - 0.16, far);
                    half cracks = smoothstep(0.90 + 0.07 * far, 0.985, ray + 0.09 * fine) * smoothstep(1, 0.45, far + 0.5 * rough);
                    half shade = smoothstep(rim, rim * 0.35, far);
                    albedo = lerp(half3(0.270, 0.260, 0.243) * (0.66 + 0.95 * fine + 0.5 * rough), half3(0.11, 0.105, 0.10), shade * 0.55);
                    albedo = lerp(albedo, half3(0.012, 0.012, 0.012), cracks * (1 - bowl * 0.5));
                    alpha = max(bowl * 0.88, cracks * 0.95);
                }
                else if (kind == 2)
                {
                    half soot = smoothstep(1, 0.25, far + 0.55 * rough + 0.2 * fine);
                    albedo = half3(0.012, 0.011, 0.010) * (1 + fine);
                    alpha = soot * (0.55 + 0.4 * strong);
                }
                else if (kind == 3)
                {
                    half frost = smoothstep(1, 0.35, far + 0.5 * rough);
                    half needles = smoothstep(0.25, 0.9, abs(frac(GuNoise(at * 3.1 + own) * 9) - 0.5) * 2 + fine * 0.8);
                    albedo = half3(0.74, 0.85, 0.92) * (0.75 + 0.35 * needles + 0.3 * fine);
                    alpha = frost * (0.45 + 0.5 * needles) * (0.5 + 0.5 * strong);
                    gloss = needles * 0.6;
                }
                else
                {
                    half wet = smoothstep(1, 0.5, far + 0.45 * rough);
                    albedo = half3(0.030, 0.032, 0.034);
                    alpha = wet * 0.55;
                    gloss = wet;
                }

                // Frost goes, and so does the wet.
                alpha *= input.uv.w > 0 ? saturate((input.uv.w - (_Time.y - input.uv.z)) / (input.uv.w * 0.4)) : 1;
                clip(alpha - 0.004);

                half4 lit = GuCave(at + normal * 0.55, _CaveFrom.xyz, _CaveSize.xyz);
                half3 light = lit.rgb * (0.35 + 0.65 * input.more.y) + _GuCaveSky.rgb * lit.a * 0.8 + half3(0.0045, 0.0055, 0.0075);
                half3 look = normalize(_WorldSpaceCameraPos - at);
                half shine = 0;

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = at;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light extra = GetAdditionalLight(lightIndex, at, half4(1, 1, 1, 1));
                    light += extra.color * extra.distanceAttenuation * saturate(dot(normal, extra.direction) * 0.6 + 0.4);
                    shine += dot(extra.color, 0.33) * extra.distanceAttenuation * pow(saturate(dot(normal, normalize(extra.direction + look))), 60);
                LIGHT_LOOP_END
                #endif

                half3 colour = albedo * light + gloss * (shine * 0.5 + lit.rgb * 0.05);

                return half4(GuCaveAir(colour, lit, distance(_WorldSpaceCameraPos, at), input.more.x), alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
