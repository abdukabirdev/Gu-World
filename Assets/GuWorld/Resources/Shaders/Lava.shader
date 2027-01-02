// GU World's molten rock (Scripts/World/Living/Phenomena, rules in Core/Living/Lava): a dark skin in plates that drifts with the
// flow, torn open to the glow under it; the colder, the fewer the cracks, and in the end it is rough black rock.
// Vertex colour: how hot (r), how deep (g). uv0: its place (x, z) and how it creeps, metres a second (x, z). Found by name (GuWorld/Lava).
Shader "GuWorld/Lava"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+5" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Living.hlsl"
            #include "Mountain.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 uv : TEXCOORD0;
                half4 colour : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 flow : TEXCOORD2;
                half2 state : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.flow = input.uv;
                output.state = input.colour.rg;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            // Its skin at a place: how high the plate is there (x), how near a crack (y), how the plate leans (z, w).
            float4 Skin(float2 p)
            {
                float2 bent = p + 0.35 * float2(GuPatch(p * 1.7 + 3), GuPatch(p * 1.7 + 11));
                float3 broad = GuPatchLean(bent * 2.3), fine = GuPatchLean(bent * 6.9 + 5), grain = GuPatchLean(p * 31);
                float seam = abs(broad.x * 2 - 1), small = abs(fine.x * 2 - 1);
                float crack = max(1 - smoothstep(0, 0.20, seam), 0.6 * (1 - smoothstep(0, 0.16, small)));

                return float4(0.45 * broad.x + 0.3 * fine.x + 0.25 * grain.x, crack, broad.yz * 0.55 + fine.yz * 0.5 + grain.yz * 0.35);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half hot = saturate(input.state.x);
                // The skin is carried along: two pictures of it in turn, each fades before it is drawn out.
                float2 goes = input.flow.zw;
                float t = _Time.y * 0.22;
                float a = frac(t), b = frac(t + 0.5);
                float4 skin = lerp(Skin(input.flow.xy - goes * a * 4.5), Skin(input.flow.xy - goes * b * 4.5 + 0.37), abs(a * 2 - 1));
                half3 normal = normalize(normalize(input.normalWS) - half3(skin.z, 0, skin.w) * 0.55);

                // Whether the glow comes through: everywhere at first, then in the cracks alone, then nowhere.
                half glow = saturate(hot * 1.55 - 0.42 - 0.75 * skin.x * (1.25 - hot));
                glow = max(glow, skin.y * smoothstep(0.10, 0.62, hot) * 0.95);
                glow *= 0.90 + 0.10 * sin(_Time.y * 2.3 + input.flow.x * 1.7 + input.flow.y * 2.1);

                half3 rock = half3(0.040, 0.037, 0.036) * (0.55 + 0.9 * skin.x);
                rock = lerp(rock, half3(0.085, 0.078, 0.072) * (0.5 + skin.x), smoothstep(0.35, 0.0, hot) * 0.6);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 light = sun.color * (saturate(dot(normal, sun.direction)) * sun.shadowAttenuation * GuSunAt(input.positionWS)) + SampleSH(normal);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                // A skin just set shines like glass.
                half shine = pow(saturate(dot(normal, normalize(sun.direction + view))), 40) * 0.30 * smoothstep(0.02, 0.4, hot) * sun.shadowAttenuation;
                half3 colour = rock * light + sun.color * shine * 0.35;

                half3 ember = lerp(half3(0, 0, 0), half3(0.62, 0.035, 0.004), smoothstep(0, 0.30, glow));
                ember = lerp(ember, half3(2.3, 0.40, 0.035), smoothstep(0.25, 0.65, glow));
                ember = lerp(ember, half3(4.6, 1.75, 0.34), smoothstep(0.62, 1, glow));

                return half4(GuMisted(colour * (1 - 0.7 * glow) + ember, input.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 Vertex(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 Fragment() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
