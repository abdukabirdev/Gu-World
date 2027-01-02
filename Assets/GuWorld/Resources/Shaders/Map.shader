// The mountain as a map draws it (Scripts/World/Mountain/MapPicture): the land's own colours made light, the slopes shaded from the north-west,
// thin lines of height, water with sharp banks. One picture for the round one in the corner and for the great one: only the window differs.
Shader "GuWorld/Map"
{
    Properties
    {
        [PerRendererData] _MainTex("Unused", 2D) = "white" {}
        _Window("Middle (x, z), half its height, metres; how many times as wide", Vector) = (0, 0, 16000, 1)
        _Corner("How round its corners are: 1 is a circle", Range(0, 1)) = 0.04
        _Edge("A white ring at its edge, as a share of half a side", Float) = 0
        _StencilComp("Stencil Comparison", Float) = 8
        _Stencil("Stencil ID", Float) = 0
        _StencilOp("Stencil Operation", Float) = 0
        _StencilWriteMask("Stencil Write Mask", Float) = 255
        _StencilReadMask("Stencil Read Mask", Float) = 255
        _ColorMask("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }

        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            #define HALF 16000.0
            sampler2D _GuLand, _GuMapHigh, _GuMapWet;
            // One over the dots of a side.
            float4 _GuMapIs;
            float4 _Window;
            float _Corner, _Edge;

            struct Attributes { float4 at : POSITION; float4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 at : SV_POSITION; fixed4 colour : COLOR; float2 uv : TEXCOORD0; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.at = UnityObjectToClipPos(input.at);
                output.colour = input.colour;
                output.uv = input.uv;

                return output;
            }

            float High(float2 m) { return tex2Dlod(_GuMapHigh, float4(m, 0, 0)).r; }

            // A line wherever a height of so many metres is crossed.
            float Lines(float high, float every, float slope)
            {
                float t = high / every;
                float off = abs(frac(t + 0.5) - 0.5) * every;

                return 1 - smoothstep(0.5, 1.5, off / max(1e-4, slope));
            }

            fixed4 Fragment(Varyings input) : SV_Target
            {
                float2 own = input.uv * 2 - 1;
                float2 p = _Window.xy + own * float2(_Window.w, 1) * _Window.z;
                float2 m = p / (HALF * 2) + 0.5;
                // Metres to a dot of the screen.
                float dot_ = max(length(ddx(p)), 0.01);

                float3 land = tex2D(_GuLand, m).rgb;
                float d = max(_GuMapIs.x, dot_ * 1.2 / (HALF * 2));
                float high = High(m), east = High(m + float2(d, 0)) - High(m - float2(d, 0)), north = High(m + float2(0, d)) - High(m - float2(0, d));
                float2 rise = float2(east, north) / (2 * d * HALF * 2);
                float3 out_ = normalize(float3(-rise.x * 1.5, 1, -rise.y * 1.5));
                float lit = saturate(dot(out_, normalize(float3(-0.55, 0.75, 0.55))));

                // Light as on paper: the colour of the woods stays, their darkness goes.
                float grey = dot(land, float3(0.3, 0.59, 0.11));
                float3 paper = lerp(float3(0.56, 0.63, 0.50), float3(0.86, 0.87, 0.84), saturate((high - 200) / 1900));
                float3 colour = lerp(land / max(0.06, grey) * 0.42, paper, 0.52);
                colour *= 0.34 + 0.90 * lit;

                // The land's thin lines: every fifty metres from afar, every ten from near.
                float slope = length(rise) * dot_;
                float few = _Window.z > 5200 ? 200 : _Window.z > 1700 ? 100 : _Window.z > 620 ? 50 : 20;
                colour *= 1 - 0.22 * Lines(high, few, slope) * saturate(few / max(1e-3, slope) / 5 - 0.5);
                colour *= 1 - 0.16 * Lines(high, few * 5, slope) * saturate(few * 5 / max(1e-3, slope) / 5 - 0.5);

                // Water, by its distance to the bank; seen from high up a brook is at least a thin line.
                float2 wet = tex2D(_GuMapWet, m).rg;
                float bank = (wet.r - 0.5) * 256;
                float least = dot_ * 0.75;
                float water = smoothstep(least + dot_, least - dot_, bank);
                float deep = saturate(-bank / 14);
                colour = lerp(colour, lerp(float3(0.20, 0.47, 0.58), float3(0.10, 0.33, 0.47), deep), water * 0.94);
                // A marsh: water in strokes.
                float strokes = step(0.5, frac(p.y / max(9, dot_ * 7))) * step(0.3, frac(p.x / max(40, dot_ * 30) + floor(p.y / max(9, dot_ * 7)) * 0.5));
                colour = lerp(colour, float3(0.20, 0.36, 0.34), wet.g * (0.30 + 0.35 * strokes));

                // Beyond the map there is paper.
                float2 past = abs(p) - (HALF - 20);
                float on = 1 - smoothstep(-30, 30, max(past.x, past.y));
                colour = lerp(float3(0.90, 0.93, 0.92), colour, on);

                // Its own shape: a circle, or a square with round corners.
                float2 q = abs(own) - (1 - _Corner);
                float off = length(max(q, 0)) + min(max(q.x, q.y), 0) - _Corner;
                float fine = max(1e-5, length(ddx(own)));
                float alpha = smoothstep(fine, -fine, off + fine);
                float ring = _Edge > 0 ? smoothstep(-_Edge - fine, -_Edge + fine, off) : 0;
                colour = lerp(colour, float3(0.96, 0.98, 0.97), ring);

                return fixed4(colour, alpha) * input.colour;
            }
            ENDCG
        }
    }
}
