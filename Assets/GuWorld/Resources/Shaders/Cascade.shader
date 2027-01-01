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
            #include "Mountain.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Water;
                half4 _White;
                float _Height;
                float _Much;
            CBUFFER_END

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
                // Whole at the lip, torn at the foot and at the edges.
                float torn = 0.12 + 0.30 * smoothstep(0.05, 0.9, t) + 0.26 * (1 - _Much);
                float edge = input.colour.a + 0.30 * (1 - _Much);
                float alpha = smoothstep(torn - 0.16, torn + 0.22, n + 0.22 * (1 - t)) * (1 - smoothstep(0.38, 1, edge + (0.5 - streak) * 0.5));
                // It thins a little at its foot, in its own mist.
                alpha *= smoothstep(0, 0.015, t) * (1 - 0.65 * smoothstep(0.93, 1, t));
                half white = saturate(0.16 + 0.50 * t + (n - 0.5) * 2.1);
                half3 albedo = lerp(_Water.rgb * (0.30 + 0.6 * streak), _White.rgb * 0.92, white);
                Light sun = GetMainLight();
                half3 light = sun.color * (0.42 + 0.28 * saturate(sun.direction.y)) * GuSunAt(input.positionWS) + SampleSH(half3(0, 1, 0));
                half3 colour = albedo * light;

                return half4(GuAir(colour, input.positionWS), saturate(alpha * 0.94));
            }
            ENDHLSL
        }
    }
}
