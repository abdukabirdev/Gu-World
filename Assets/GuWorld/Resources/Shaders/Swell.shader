// One step of the water's face where something struck it (World/Living/Swell). Red: how high it stands over its level, metres; green: how fast
// it rises; blue: froth. A plain wave: every dot is drawn to the mean of its neighbours; it loses a little at each step and comes to rest.
// What struck it is told as lines: a trench held open for a moment, a bowl, a boiling place, a clap upward. Found by name (Hidden/GuWorld/Swell).
Shader "Hidden/GuWorld/Swell"
{
    Properties { _MainTex("The step before", 2D) = "black" {} }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            // The square's corner (x, z), its side in metres, the step in seconds.
            float4 _Place;
            // Moved by so much since the last step (in parts of the picture); z: 1 if it starts from nothing.
            float4 _Moved;
            // From (xz) to (zw).
            float4 _Stroke[8];
            // How wide, how deep now, what it is (1 held open, 2 boils, 3 thrown up, 4 pushed down at once), its froth.
            float4 _StrokeHow[8];
            float _Strokes;

            float Off(float2 p, float4 to)
            {
                float2 along = to.zw - to.xy, from = p - to.xy;
                float t = saturate(dot(from, along) / max(1e-5, dot(along, along)));

                return length(from - along * t);
            }

            float4 Before(float2 uv)
            {
                uv += _Moved.xy;
                float2 in_ = step(0, uv) * step(uv, 1);

                return tex2Dlod(_MainTex, float4(uv, 0, 0)) * in_.x * in_.y * (1 - _Moved.z);
            }

            float4 Fragment(v2f_img input) : SV_Target
            {
                float2 uv = input.uv, d = _MainTex_TexelSize.xy, p = _Place.xy + uv * _Place.z;
                float dt = _Place.w, dot_ = _Place.z * d.x;
                float4 here = Before(uv);
                float4 w = Before(uv - float2(d.x, 0)), e = Before(uv + float2(d.x, 0)), s = Before(uv - float2(0, d.y)), n = Before(uv + float2(0, d.y));
                float4 a = Before(uv - d), b = Before(uv + d), c = Before(uv + float2(d.x, -d.y)), f = Before(uv + float2(-d.x, d.y));
                // The corners weigh half: else the rings come out square.
                float bend = ((w.r + e.r + s.r + n.r) * 4 + a.r + b.r + c.r + f.r - 20 * here.r) / (6 * dot_ * dot_);
                float high = here.r, up = here.g, froth = here.b;
                up += (5.3 * bend - 0.35 * high) * dt;
                // What is steep and short dies first, as real water has it.
                up = lerp(up, (w.g + e.g + s.g + n.g) * 0.25, 0.035);
                up *= 1 - 0.55 * dt;
                high += up * dt;
                high *= 1 - 0.10 * dt;
                froth = lerp(froth, (w.b + e.b + s.b + n.b) * 0.25, 0.03) - dt * (0.28 + 0.5 * froth);
                froth += saturate(abs(up) - 3) * dt * 1.2;

                for (int k = 0; k < 8; k++)
                {
                    if (k >= _Strokes)
                    {
                        break;
                    }

                    float4 how = _StrokeHow[k];
                    float off = Off(p, _Stroke[k]) / max(0.05, how.x);
                    float in_ = saturate(1 - off);

                    if (how.z < 1.5)
                    {
                        // Held open: steep walls, a round bottom, a low lip of what was pushed out.
                        float bed = -how.y * (1 - pow(saturate(off), 2.2));
                        float lip = how.y * 0.22 * exp(-pow((off - 1.45) / 0.35, 2));

                        if (off < 1)
                        {
                            up = high > bed ? 0 : up;
                            high = min(high, bed);
                        }
                        else
                        {
                            high = max(high, lip * saturate(1.5 - abs(up)));
                        }

                        froth = max(froth, how.w * smoothstep(0.55, 0.95, off) * smoothstep(1.5, 1.05, off));
                    }
                    else if (how.z < 2.5)
                    {
                        float2 cell = floor(p * 5) + floor(_Time.y * 14) * 7.13;
                        float chance = frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453) - 0.5;
                        up += chance * how.y * in_ * 26 * dt - how.y * in_ * 1.6 * dt;
                        froth = max(froth, how.w * smoothstep(0, 0.7, in_));
                    }
                    else if (how.z < 3.5)
                    {
                        // Where the walls meet it leaps up torn, in tongues and drops, here high and there hardly at all: one even crest was a wall of glass.
                        float2 rag = floor(p * 3.1) + 0.5, fine = floor(p * 9.7) + 0.5;
                        float much = 0.25 + 0.95 * frac(sin(dot(rag, float2(12.9898, 78.233))) * 43758.5453) + 0.55 * (frac(sin(dot(fine, float2(39.346, 11.135))) * 43758.5453) - 0.5);
                        up += how.y * in_ * in_ * max(0, much);
                        // White only where it is torn highest.
                        froth = max(froth, how.w * smoothstep(0.1, 0.7, in_) * saturate(much * 1.5 - 0.55));
                    }
                    else
                    {
                        high -= how.y * in_ * in_ * (3 - 2 * in_);
                        froth = max(froth, how.w * in_);
                    }
                }

                // Nothing comes back from the edge of the square.
                float2 edge = min(uv, 1 - uv);
                float still = smoothstep(0, 0.06, min(edge.x, edge.y));

                return float4(clamp(high, -6, 3) * still, clamp(up, -14, 14) * still, saturate(froth) * still, 1);
            }
            ENDCG
        }
    }

    Fallback Off
}
