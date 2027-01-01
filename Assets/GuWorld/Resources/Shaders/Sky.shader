// GU World's sky things — stars, the moon, clouds, valley mist, rain: unlit,
// see-through, drawn on both sides, coloured by a texture, a colour and the
// mesh's vertex colours (a star's brightness, a cloud layer fading out towards
// the horizon). Untouched by the scene's fog: they are far beyond it, or fade
// out by themselves. The blend is a material setting: alpha (clouds, mist,
// rain) or additive (stars, the moon's glow).
Shader "GuWorld/Sky"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Colour", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend", Float) = 10
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Drawn where it is (4: nearer than what is there, 5: behind it)", Float) = 4
        _Near ("Gone this near to the eye (metres, 0 never)", Float) = 0
        _Soft ("Fades so many metres before what it runs into (0 not)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        ZTest [_ZTest]
        Cull Off

        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _SrcBlend;
                float _DstBlend;
                float _ZTest;
                float _Near;
                float _Soft;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half4 colour = texel * _BaseColor * input.color;

                [branch] if (_Near > 0)
                {
                    // A drop a hand's breadth away would lie over half of the picture.
                    colour.a *= saturate((input.positionCS.w - 0.4 * _Near) / _Near);
                }

                [branch] if (_Soft > 0)
                {
                    float raw = SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                    // Without a depth picture it reads as nothing or as all.
                    colour.a *= raw <= 0.000001 || raw >= 0.999999 ? 1 : saturate((LinearEyeDepth(raw, _ZBufferParams) - input.positionCS.w) / _Soft);
                }

                return colour;
            }
            ENDHLSL
        }
    }
}
