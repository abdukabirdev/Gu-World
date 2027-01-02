// The great fall of the bare mountain: the sheets of water brought from Blender (MountainScene). Along them lie metres of
// the way down and across; the water gathers speed as it falls, tears into streaks and white mist toward the foot and at the edges.
Shader "GuWorld/Cascade"
{
    Properties
    {
        _Water("Water", Color) = (0.62, 0.74, 0.80, 1)
        _White("White water", Color) = (0.95, 0.98, 1, 1)
        _Height("Its height (m)", Float) = 140
        _Much("How much of it comes down (1: in full summer)", Range(0, 2)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Mountain.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Water;
                half4 _White;
                float _Height;
                float _Much;
            CBUFFER_END

            // What was done to it (World/Mountain/Cataracts): a place and its reach; there: how much is ice, how much torn open, how dry it is below, metres to the right of the middle.
            float4 _GuFallAt[8];
            float4 _GuFallHow[8];
            float _GuFallNow;
            // Cut off over the edge somewhere (x: 1); half its breadth (y).
            float4 _GuFallCut;
            // For each of its columns: metres down to which its last water has gone, or (y: 1) to which it has come again; what is left of it.
            float4 _GuFallColumn[28];
            // The lip's middle (x, z), the way to its right.
            float4 _GuFallLip;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half4 colour : COLOR;
            };

            Varyings Vertex(float4 positionOS : POSITION, float2 uv : TEXCOORD0, half4 colour : COLOR)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                // From afar the wall is drawn in cells of sixteen metres and more, and swallows what hangs before it: the water's depth is taken as if it stood nearer.
                float3 to = _WorldSpaceCameraPos - output.positionWS;
                float far = length(to);
                float4 before = TransformWorldToHClip(output.positionWS + to / max(1, far) * min(far * 0.4, 0.3 + 34 * saturate((far - 130) / 700)));
                output.positionCS.z = before.z / max(0.001, before.w) * output.positionCS.w;
                output.uv = uv;
                output.colour = colour;

                return output;
            }

            // How much of a column's water is there, so far down.
            float Comes(float4 column, float down)
            {
                float gone = column.y > 0.5 ? smoothstep(column.x - 7, column.x, down) : 1 - smoothstep(column.x - 7, column.x, down);

                return lerp(1, column.z, gone);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float down = max(0, input.uv.x);
                float t = input.colour.r;
                float own = input.colour.g;
                // Seconds since it left the lip: so the streaks stretch as the water gains speed.
                float since = sqrt(2 * (down + 1.5) / 9.8);
                float run = (since - _Time.y) * 1.9 + own * 31;
                float across = input.uv.y;
                float broad = GuPatch(float2(across * 0.55 + own * 17, run * 0.9));
                float streak = GuPatch(float2(across * 2.6 + own * 53, run * 1.7));
                float fine = GuPatch(float2(across * 9.5 + own * 91, run * 3.4));
                float n = broad * 0.45 + streak * 0.35 + fine * 0.20;
                float ice = 0, open = 0, dry = 0, ribs = 0;

                [branch] if (_GuFallNow > 0.5)
                {
                    float side = dot(input.positionWS.xz - _GuFallLip.xy, _GuFallLip.zw);
                    float ragged = (GuPatch(float2(side * 0.9 + 3, input.positionWS.y * 0.33)) - 0.5) * 0.7;

                    [loop] for (int k = 0; k < 8; k++)
                    {
                        if (k >= _GuFallNow)
                        {
                            break;
                        }

                        float4 at = _GuFallAt[k], how = _GuFallHow[k];
                        float3 to = input.positionWS - at.xyz;
                        // Ice grows downward, in tongues.
                        float off = length(float3(to.x, to.y > 0 ? to.y : to.y * 0.6, to.z)) / at.w + ragged;
                        float near = smoothstep(1, 0.78, off);
                        ice = max(ice, near * how.x);
                        open = max(open, smoothstep(1, 0.45, length(to) / at.w + ragged * 0.6) * how.y);
                        dry = max(dry, how.z * smoothstep(1.1, 0.75, abs(side - how.w) / at.w + ragged * 0.5) * smoothstep(0, -1.5, to.y));
                    }

                    // Bound, it stands in ribs and pipes.
                    ribs = GuPatch(float2(side * 2.3 + own * 7, input.positionWS.y * 0.07)) * 0.55 + GuPatch(float2(side * 7.1 + own * 19, input.positionWS.y * 0.23)) * 0.45;
                    n = lerp(n, 0.35 + 0.5 * ribs, ice);
                }
                // Whole at the lip, torn at the foot and at the edges.
                float torn = 0.12 + 0.30 * smoothstep(0.05, 0.9, t) + 0.26 * (1 - _Much);
                float edge = input.colour.a + 0.30 * (1 - _Much);
                float alpha = smoothstep(torn - 0.16, torn + 0.22, n + 0.22 * (1 - t)) * (1 - smoothstep(0.38, 1, edge + (0.5 - streak) * 0.5));
                // It thins a little at its foot, in its own mist.
                alpha *= smoothstep(0, 0.015, t) * (1 - 0.65 * smoothstep(0.93, 1, t));
                // Ice fills what the water left open; where it was torn, and under ice, there is none.
                alpha = lerp(alpha, smoothstep(0.98, 0.55, edge) * (0.82 + 0.16 * ribs), ice);
                alpha *= (1 - open) * (1 - 0.94 * dry * (1 - ice));

                [branch] if (_GuFallCut.x > 0.5)
                {
                    float side = dot(input.positionWS.xz - _GuFallLip.xy, _GuFallLip.zw) + (GuPatch(float2(input.positionWS.y * 0.11, 3.7)) - 0.5) * 1.6;
                    float column = clamp((side / _GuFallCut.y + 1) * 13, 0, 25.99);
                    int c = (int)column;
                    alpha *= lerp(lerp(Comes(_GuFallColumn[c], down), Comes(_GuFallColumn[c + 1], down), frac(column)), 1, ice);
                }

                // Where the rock comes through it, it thins out: cut off by the rock's own corners it ended in shards.
                float eye = input.positionCS.w;
                float nearer = min(eye * 0.4, 0.3 + 34 * saturate((eye - 130) / 700));
                float behind = LinearEyeDepth(SampleSceneDepth(input.positionCS.xy / _ScaledScreenParams.xy), _ZBufferParams) - eye + nearer;
                alpha *= saturate(behind / (1.1 + nearer));
                half white = saturate(0.16 + 0.50 * t + (n - 0.5) * 2.1);
                half3 albedo = lerp(_Water.rgb * (0.30 + 0.6 * streak), _White.rgb * 0.92, white);
                albedo = lerp(albedo, lerp(half3(0.33, 0.55, 0.66), half3(0.86, 0.94, 0.98), saturate(ribs * 1.5 - 0.2)), ice);
                Light sun = GetMainLight();
                half3 light = sun.color * (0.42 + 0.28 * saturate(sun.direction.y)) * GuSunAt(input.positionWS) + SampleSH(half3(0, 1, 0));
                half3 colour = albedo * light;

                return half4(GuAir(colour, input.positionWS), saturate(alpha * 0.94));
            }
            ENDHLSL
        }
    }
}
