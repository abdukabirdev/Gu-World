// GU World's water from below (Scripts/World/Mountain/Depths): overhead a round window, through which the whole sky is seen drawn
// together, bright and trembling; about it, where one looks along under the face, a mirror of the dark water. Found by name (GuWorld/Under).
Shader "GuWorld/Under"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-30" }

        Pass
        {
            Name "Under"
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
            #include "Living.hlsl"
            #include "Mountain.hlsl"

            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vertex(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 to = input.positionWS - _WorldSpaceCameraPos;
                float far = length(to);
                float3 look = to / max(far, 0.01);
                float2 p = input.positionWS.xz;
                float t = _Time.y;
                // The waves above, as they lean: long ones, short ones, a shiver.
                float2 lean = (GuPatchLean(p * 0.55 + float2(t * 0.31, -t * 0.22)).yz - 0) * 0.16
                    + GuPatchLean(float2(0.8 * p.x - 0.6 * p.y, 0.6 * p.x + 0.8 * p.y) * 1.7 + float2(-t * 0.5, t * 0.41)).yz * 0.15
                    + GuPatchLean(p * 5.1 + float2(t * 0.9, t * 0.7)).yz * 0.07;
                lean *= saturate(1.2 - far / 40);
                float3 normal = normalize(float3(lean.x, -1, lean.y));
                float3 out_ = refract(look, normal, 1.333);
                float flat_ = saturate(-dot(look, normal));
                // Beyond forty-eight degrees from straight up nothing of the light from above comes in.
                half window = dot(out_, out_) < 0.01 ? 0 : smoothstep(0.655, 0.78, flat_);

                Light sun = GetMainLight();
                half3 top = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 low = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                half3 sky = lerp(low, top, saturate(out_.y * 1.15)) * 1.15;
                half shines = saturate(dot(normalize(out_ + 1e-4), sun.direction));
                sky += sun.color * (pow(shines, 220) * 5 + pow(shines, 14) * 0.35);
                // The mirror: the water's own colour, a little lighter where a wave turns to the eye.
                half3 mirror = unity_FogColor.rgb * (0.85 + 1.5 * saturate(lean.x * look.x + lean.y * look.z + 0.1));
                half3 colour = lerp(mirror, sky * lerp(half3(1, 1, 1), saturate(unity_FogColor.rgb * 4 + 0.35), 0.5), window);
                half alpha = lerp(0.97, 0.66, window * saturate(1.1 - far / 30));
                half hidden = saturate(1 - (far * unity_FogParams.z + unity_FogParams.w));
                colour = lerp(colour, unity_FogColor.rgb, hidden);
                alpha = lerp(alpha, 1, hidden);

                return half4(colour * alpha, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
