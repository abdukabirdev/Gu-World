// Lines in the world for whoever tries things out (Scripts/World/Mountain/Lens): each is a band of so many dots of the screen, drawn full where
// it is seen and faintly where something stands before it. A corner's own place is one end, TEXCOORD0 the other (xyz) and which side (w).
// Found by name (GuWorld/Lens).
Shader "GuWorld/Lens"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+400" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #pragma target 3.0
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        struct Attributes { float4 positionOS : POSITION; float4 other : TEXCOORD0; half4 colour : COLOR; };
        struct Varyings { float4 positionCS : SV_POSITION; half4 colour : TEXCOORD0; half aside : TEXCOORD1; };

        Varyings Vertex(Attributes input)
        {
            Varyings output;
            float4 own = TransformWorldToHClip(input.positionOS.xyz), other = TransformWorldToHClip(input.other.xyz);
            const float near = 0.05;

            // An end behind the eye is brought to just before it.
            if (own.w < near)
            {
                own = lerp(own, other, saturate((near - own.w) / max(1e-4, other.w - own.w)));
            }

            float4 far = other.w < near ? lerp(other, own, saturate((near - other.w) / max(1e-4, own.w - other.w))) : other;
            float2 way = (far.xy / max(near, far.w) - own.xy / max(near, own.w)) * _ScreenParams.xy;
            way = normalize(way + 1e-5);
            own.xy += float2(-way.y, way.x) * input.other.w * 2.6 / _ScreenParams.xy * own.w;
            output.positionCS = own;
            output.colour = input.colour;
            output.aside = input.other.w;

            return output;
        }

        half4 Line(Varyings input, half much) { return half4(input.colour.rgb, input.colour.a * much * smoothstep(1, 0.45, abs(input.aside))); }
        ENDHLSL

        Pass
        {
            Name "Hidden"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest Greater

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            half4 Fragment(Varyings input) : SV_Target { return Line(input, 0.16); }
            ENDHLSL
        }

        Pass
        {
            Name "Seen"
            Tags { "LightMode" = "UniversalForward" }
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            half4 Fragment(Varyings input) : SV_Target { return Line(input, 1); }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
