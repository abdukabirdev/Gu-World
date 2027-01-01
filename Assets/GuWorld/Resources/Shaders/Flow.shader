// GU World's running water: what has come down a ditch, filled a pit, been poured out on a slope
// (Core/Living/Flow.cs, drawn by FlowSheets). Every corner knows how deep the water is there, which way
// and how fast it runs, what it carries and whether it is broken white; so the face moves with its own
// current, the brown comes and settles, and at the edge it thins out over the ground without a line.
// Where a river takes over, it fades into the river's own face (GuWorld/Water). Found by name (GuWorld/Flow).
Shader "GuWorld/Flow"
{
    Properties
    {
        _Clear("Clear water, deep", Color) = (0.028, 0.069, 0.065, 1)
        _Foam("Foam", Color) = (0.86, 0.91, 0.93, 1)
        _Sun("Sun glitter", Range(0, 8)) = 3
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-15" }

        Pass
        {
            Name "Flow"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Clear;
                half4 _Foam;
                half _Sun;
            CBUFFER_END

            #include "Living.hlsl"
            #include "Mountain.hlsl"
            #include "Rings.hlsl"

            // The sky's colours, set by the game's atmosphere every frame.
            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;
            // How hard it rains now, 0-1.
            float _GuRain;

            struct Attributes
            {
                float4 positionOS : POSITION;
                // How deep it is here (below none: how high the bank stands over it), how white, how muddy, whether it is drawn here and not the river.
                float4 water : TEXCOORD0;
                // Which way it runs, metres a second along x and z; how its face slopes.
                float4 run : TEXCOORD1;
                // What it is the colour of when it is muddy (the root of it); how far one sees into it then, in two metres.
                half4 murk : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 water : TEXCOORD1;
                float4 run : TEXCOORD2;
                half4 murk : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.water = input.water;
                output.run = input.run;
                output.murk = input.murk;
                output.fog = GuFar(output.positionWS, output.positionCS.z);

                return output;
            }

            float Chance(float2 p)
            {
                return GuHash(float3(p.x, 0.37, p.y));
            }

            // Value noise with its slope.
            float3 NoiseGrad(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3 - 2 * f);
                float2 du = 6 * f * (1 - f);
                float a = Chance(i), b = Chance(i + float2(1, 0)), c = Chance(i + float2(0, 1)), d = Chance(i + float2(1, 1));

                return float3(a + (b - a) * u.x + (c - a) * u.y + (a - b - c + d) * u.x * u.y, du * (float2(b - a, c - a) + (a - b - c + d) * u.yx));
            }

            // The ripples of its face: three sizes turned against each other.
            float2 Ripples(float2 p)
            {
                float2 slope = NoiseGrad(p).yz;
                p = mul(float2x2(0.8, -0.6, 0.6, 0.8), p) * 2.17 + 17.1;
                slope += NoiseGrad(p).yz * 0.55;
                p = mul(float2x2(0.8, -0.6, 0.6, 0.8), p) * 2.31 + 5.3;

                return slope + NoiseGrad(p).yz * 0.30;
            }

            // The slope of the rings that the drops of rain leave, one drop at a time in each cell.
            float2 Rings(float2 p)
            {
                float2 slope = 0;

                for (int k = 0; k < 3; k++)
                {
                    float2 q = p * (2.3 + k * 0.9) + k * 7.31;
                    float2 cell = floor(q);
                    float clock = _Time.y * (1.1 + 0.25 * k) + Chance(cell + k * 31) * 5;
                    float turn = floor(clock);
                    float t = clock - turn;
                    float2 seat = float2(Chance(cell + turn * 3.1), Chance(cell + turn * 5.7 + 11)) * 0.5 + 0.25;
                    float2 off = q - cell - seat;
                    float far = length(off);
                    float ring = (far - t * 0.45) * 16;
                    slope += off / max(0.02, far) * sin(ring * 2) * exp(-ring * ring) * (1 - t) * step(Chance(cell + turn * 1.7 + 5), _GuRain * 1.1);
                }

                return slope;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 at = input.positionWS;
                float deep = input.water.x;
                clip(min(deep, input.water.w - 0.01));
                float2 run = input.run.xy;
                float fast = length(run);
                float3 view = GetWorldSpaceNormalizeViewDir(at);

                // Two pictures of the ripples, each carried along for a second and a half and let go while the other is seen.
                const float turn = 0.65;
                float a = frac(_Time.y * turn), b = frac(_Time.y * turn + 0.5);
                float share = 1 - abs(1 - 2 * a);
                float2 pa = at.xz - run * (a - 0.5) / turn, pb = at.xz - run * (b - 0.5) / turn + 3.7;
                // Still water breathes with the wind; what runs is wrinkled, the more the faster, and less where it is a mere film.
                float rough = (0.012 + 0.16 * saturate(fast * 0.55)) * saturate(deep * 14 + 0.15);
                float2 slope = (Ripples(pa * 2.6) * share + Ripples(pb * 2.6) * (1 - share)) * rough;
                slope += Ripples(at.xz * 1.7 + _Time.y * float2(0.23, -0.17)) * 0.010;
                slope += Rings(at.xz) * 0.5 * saturate(deep * 30);
                float3 struck = GuRings(at.xz);
                slope += struck.xy * saturate(deep * 20);
                float3 normal = normalize(float3(-input.run.z - slope.x, 1, -input.run.w - slope.y));

                // How much of what lies under it is hidden: clear water by little, brown water soon.
                half mud = input.water.z;
                half clear = lerp(0.9, max(0.05, input.murk.a * 2), mud);
                half hides = 1 - exp(-deep / max(0.3, view.y) / clear);
                // Mud hangs in it in clouds, and the clouds go with the water.
                half cloud = GuPatch(pa * 0.9) * share + GuPatch(pb * 0.9) * (1 - share);
                half3 own = lerp(_Clear.rgb, input.murk.rgb * input.murk.rgb * (0.70 + 0.60 * cloud), mud);

                Light sun = GetMainLight(TransformWorldToShadowCoord(at));
                half open = sun.shadowAttenuation * GuSunAt(at);
                half3 sky0 = SampleSH(half3(0, 1, 0));
                half3 body = own * (sun.color * saturate(sun.direction.y) * lerp(0.25, 1, open) + sky0);

                // The sky on it, and the mountain where that stands before the sun.
                half fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(normal, view)), 5);
                float3 mirrored = reflect(-view, normal);
                half3 top = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 horizon = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                float fine = max(length(ddx(at.xz)), length(ddy(at.xz)));
                half3 sky = GuMirrored(lerp(horizon, top, saturate(mirrored.y * 1.6)) * (_GuCover.x == 0 ? 1 : lerp(0.55, 1, GuSunAt(at))), mirrored, at, sun.color, fine);
                // Sparks, each ripple its own, not one white blot (as in GuWorld/Water).
                half glitter = 0;

                [branch] if (open > 0.01)
                {
                    glitter = min(2.5, GuGlitter(at.xz, normal, view, sun.direction, 0.04 + 0.6 * rough, fine) * _Sun * 0.33) * open * saturate(deep * 40);
                }

                // White where it breaks: in flecks that go with the current, and a thin line of it along a bank it runs by.
                float fleck = NoiseGrad(pa * 5.1).x * 0.5 + NoiseGrad(pa * 13).x * 0.5, other = NoiseGrad(pb * 5.1).x * 0.5 + NoiseGrad(pb * 13).x * 0.5;
                float froth = 0.5 + ((fleck - 0.5) * share + (other - 0.5) * (1 - share)) / sqrt(max(0.3, share * share + (1 - share) * (1 - share)));
                // A thin film over the grass has not enough in it to froth up, and froth is lace: full of holes.
                half white = max(input.water.y * (0.45 + 0.55 * saturate(deep * 28)), struck.z * 0.9);
                half lace = smoothstep(0.22, 0.68, NoiseGrad(pa * 34).x * share + NoiseGrad(pb * 34).x * (1 - share));
                half foam = smoothstep(0.78 - 0.50 * white, 0.96 - 0.40 * white, froth) * saturate(white * 2.2) * lerp(0.40, 1, lace);
                foam = max(foam, smoothstep(0.035, 0.008, deep) * smoothstep(0.15, 0.5, fast) * smoothstep(0.42, 0.66, froth) * 0.5);

                half alpha = saturate(hides * (1 - fresnel) + fresnel);
                half3 colour = lerp(body * hides, sky, fresnel) / max(0.05, alpha) + sun.color * glitter;
                alpha = saturate(alpha + glitter);
                colour = lerp(colour, _Foam.rgb * lerp(1, 0.75 + 0.5 * own, mud) * (sun.color * (0.25 + 0.5 * open) + sky0) * 0.52, foam);
                alpha = lerp(alpha, 0.88, foam);
                // It ends in nothing, over the last centimetre.
                alpha *= smoothstep(0, 0.012, deep) * saturate(input.water.w);

                return half4(GuMisted(colour, input.fog), alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
