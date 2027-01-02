// What stands over the water's level where something struck it (Scripts/World/Living/Swell): a net over the square, lifted by the square's
// picture, so that a crest hides what is behind it and is seen against the sky. The hollows are the river's own shader's business
// (GuSwell in Rings.hlsl). Thin water lets the sun through, torn water is white and full of holes. Found by name (GuWorld/Crest).
Shader "GuWorld/Crest"
{
    Properties
    {
        _DeepHue("The water's colour where it is deep", Color) = (0.012, 0.050, 0.060, 1)
        _ThinHue("And where the sun comes through it", Color) = (0.10, 0.30, 0.28, 1)
        _FoamHue("Its white", Color) = (0.84, 0.90, 0.92, 1)
        _Level("Its level at the square's middle (x), how it leans by x and z (y, z)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+12" }

        Pass
        {
            Name "Crest"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepHue;
                half4 _ThinHue;
                half4 _FoamHue;
                float4 _Level;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"
            #include "Rings.hlsl"

            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fog : TEXCOORD1;
            };

            Varyings Vertex(float4 positionOS : POSITION)
            {
                Varyings output;
                float2 p = _GuSwellAt.xy + positionOS.xz / _GuSwellAt.z, off = (positionOS.xz - 0.5) / _GuSwellAt.z;
                float lift = max(-0.05, GuSwellOn(p).r), now = _Time.y;
                // Thrown up high it is no bell of glass: it stands in lumps and tongues, no two alike, and they boil while it rises and falls.
                float torn = smoothstep(0.20, 0.80, lift);
                float lumps = GuNoise(float3(p.x * 2.3, now * 1.9, p.y * 2.3)) * 0.62 + GuNoise(float3(p.x * 4.6 + 31, now * 3.3, p.y * 4.6)) * 0.38;
                lift *= lerp(1, 0.25 + 1.55 * lumps, torn);
                p += (float2(GuNoise(float3(p.x * 3.1 + 7, now * 1.3, p.y * 3.1)), GuNoise(float3(p.x * 3.1, now * 1.3, p.y * 3.1 + 53))) - 0.5) * (0.55 * torn);
                output.positionWS = float3(p.x, _Level.x + dot(off, _Level.yz) + lift, p.y);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 world = input.positionWS;
                float2 p = world.xz;
                const float d = 0.16;
                float4 here = GuSwellOn(p);
                clip(here.r - 0.012);
                float2 slope = float2(GuSwellOn(p + float2(d, 0)).r - GuSwellOn(p - float2(d, 0)).r, GuSwellOn(p + float2(0, d)).r - GuSwellOn(p - float2(0, d)).r) / (2 * d);
                float3 view = GetWorldSpaceNormalizeViewDir(world);
                // High up it is torn to rags and drops: holes that widen toward the top, and run up with it.
                float rag = GuNoise(float3(p.x * 6.5, world.y * 3.1 - here.g * 0.35, p.y * 6.5)) * 0.62 + GuNoise(float3(p.x * 17, world.y * 8 - here.g * 0.7, p.y * 17)) * 0.38;
                half high = smoothstep(0.16, 0.95, here.r);
                clip(rag - high * 0.62);

                // Fine ripples on it, drawn out downward where it is steep.
                float2 fine = (GuPatchLean(p * 2.9 + float2(0.3, -0.2) * _Time.y).yz * 0.30 + GuPatchLean(p * 7.3 + world.y * 2).yz * 0.20) * (1 + 1.5 * min(3, length(slope)));
                float3 normal = normalize(float3(-slope.x - fine.x, 1, -slope.y - fine.y));
                // Its lumps are the net's own: how they stand is read off the picture itself.
                float3 side = cross(ddy(world), ddx(world));
                side *= (side.y < 0 ? -1 : 1) / max(1e-9, length(side));
                normal = normalize(lerp(normal, side, 0.55 * high));
                normal = dot(normal, view) < 0 ? reflect(normal, view) : normal;
                half faces = saturate(dot(normal, view));

                Light sun = GetMainLight();
                half lit = GuSunAt(world);
                half3 around = SampleSH(half3(0, 1, 0)), light = sun.color * lit * 0.7 + around;
                // The thinner the more of the light comes through; most of it when the sun stands behind.
                half thin = saturate(here.r * 0.9 + 0.25 * length(slope));
                half through = 0.35 + 0.65 * pow(saturate(dot(-view, sun.direction) * 0.5 + 0.5), 3);
                half3 colour = lerp(_DeepHue.rgb, _ThinHue.rgb, thin * through) * light;
                // Full of air it is milky.
                half airy = smoothstep(0.12, 0.42, here.r);
                colour = lerp(colour, _FoamHue.rgb * light * (0.38 + 0.44 * rag), airy * 0.85);

                half mirror = 0.02 + 0.90 * pow(1 - faces, 5);
                float3 back = reflect(-view, normal);
                back.y = abs(back.y);
                half3 top = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 low = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                half3 sky = GuMirrored(lerp(low, top, saturate(back.y * 1.6)), back, world, sun.color, 0.02);
                colour = lerp(colour, sky, mirror * 0.85);
                colour += sun.color * lit * pow(saturate(dot(normal, normalize(sun.direction + view))), 260) * 1.4;

                // White where it is stirred, where it flies, and along the edges of its holes.
                half stirred = saturate(here.b + 0.55 * smoothstep(1.2, 4.5, abs(here.g)) * smoothstep(0.08, 0.4, here.r) + high * 0.9);
                half bright = 1;
                half white = GuFoam(p + world.y * float2(0.71, 0.53), stirred, bright);
                white = max(white, high * smoothstep(0.20, 0.02, rag - high * 0.62));
                colour = lerp(colour, _FoamHue.rgb * light * (0.66 + 0.34 * bright), white * 0.92);

                // It grows out of the river's own face without a seam.
                half alpha = smoothstep(0.012, 0.085, here.r) * lerp(0.86, 0.97, max(white, mirror));

                return half4(GuMisted(colour, input.fog), alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
