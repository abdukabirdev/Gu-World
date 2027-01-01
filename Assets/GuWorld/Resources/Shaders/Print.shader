// What lies on the bare mountain's ground without standing up from it (Scripts/World/Mountain/DenScene): the prints of
// paws. It makes what is under it darker or lighter: the picture's red says how much (0.5 as it
// is, 0 black, 1 twice as light), the corner's alpha how much of the picture there is. Gone in the haze and far off.
Shader "GuWorld/Print"
{
    Properties
    {
        [MainTexture] _BaseMap("How dark (red)", 2D) = "black" {}
        _Far("Seen to (m)", Float) = 60
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-70" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor SrcColor
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Mountain.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float _Far;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half share : TEXCOORD1;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float3 at = TransformObjectToWorld(input.positionOS.xyz);
                float3 to = _WorldSpaceCameraPos - at;
                float far = length(to);
                // Drawn a little nearer than it lies, or the ground's small bumps would cut holes in it.
                output.positionCS = TransformWorldToHClip(at + to / max(0.01, far) * min(far * 0.2, 0.05 + far * 0.008));
                output.uv = input.uv;
                output.share = input.colour.a * saturate((_Far - far) / (_Far * 0.3)) * (1 - GuHaze(at)) * (1 - 0.8 * GuSnow(at, 1));

                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half dark = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).r;

                return half4(lerp(0.5, dark, input.share).xxx, 1);
            }
            ENDHLSL
        }
    }
}
