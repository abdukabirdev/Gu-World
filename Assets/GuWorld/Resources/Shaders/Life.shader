// GU World's small life: butterflies, bees, crickets that glow, fish, birds, and the leaves, petals and
// pollen that drift. One small model drawn many times at once; every one flies, beats its wings, swims or
// falls by itself, here, from the time and its own number (made of its size), so the engine moves nothing.
// The vertices: colour (as painted; alpha: how much of a clear wing is there), U: how much of a wing it is, V: how
// much it glows. X to the side, Y up, Z ahead.
Shader "GuWorld/Life"
{
    Properties
    {
        _Range("How far round its home (m)", Float) = 1
        _Rise("How far up and down (m)", Float) = 0.3
        _Speed("How fast it goes its way", Float) = 1
        _Flap("Wing beats a second", Float) = 7
        _Swing("Wing swing (rad)", Float) = 1
        _Lift("Wings held up (rad)", Float) = 0.3
        _Wag("Tail's wag (m)", Float) = 0
        _Drop("Falls (m a second)", Float) = 0
        _Depth("Falls this far (m)", Float) = 6
        _Spin("Turns over (rad a second)", Float) = 0
        _Drift("Carried by the wind as it falls", Float) = 0
        _Steady("Keeps the heading it is given", Range(0, 1)) = 0
        _Glow("Glow", Float) = 0
        _Least("Never smaller than this share of its distance", Float) = 0
        _Far("Seen to (m)", Float) = 60
        _Awake("The share that is up", Range(0, 1)) = 1
        _Grows("Its range goes by its size", Range(0, 1)) = 0
        _Nod("How far its head goes down as it fishes (m)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            // Drawn many at once they have no light probes of their own: with the arrays asked for, the sky's light came as nothing.
            #pragma instancing_options nolightprobe nolightmap

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Mountain.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Range, _Rise, _Speed, _Flap, _Swing, _Lift, _Wag, _Drop, _Depth, _Spin, _Drift, _Steady, _Glow, _Least, _Far, _Awake, _Grows, _Nod;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                half4 colour : COLOR;
                half2 fogGlow : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float3 Way(float t, float3 own)
            {
                float x = sin(t + own.x) + 0.45 * sin(t * 2.7 + own.y);
                float z = sin(t + own.x + 1.571) + 0.45 * sin(t * 2.3 + own.z);
                float y = sin(t * 1.7 + own.y) + 0.5 * sin(t * 3.9 + own.z);

                return float3(x * _Range, y * _Rise, z * _Range);
            }

            float3 Turned(float3 p, float2 round)
            {
                float s = sin(round.x), c = cos(round.x);
                p.yz = float2(c * p.y - s * p.z, s * p.y + c * p.z);
                s = sin(round.y);
                c = cos(round.y);
                p.xy = float2(c * p.x - s * p.y, s * p.x + c * p.y);

                return p;
            }

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float4x4 place = GetObjectToWorldMatrix();
                float size = length(float3(place._m00, place._m10, place._m20));
                float3 home = float3(place._m03, place._m13, place._m23);
                float number = frac(size * 97.31);
                float3 own = number * float3(6.283, 57.3, 141.1);
                float now = _Time.y;

                // Its way round its home; it looks where it goes.
                float t = now * _Speed;
                float wide = lerp(1, size, _Grows);
                float3 at = Way(t, own) * wide;
                float3 ahead = Way(t + 0.04, own) * wide - at;
                float3 given = float3(place._m02, 0, place._m22) / max(size, 0.0001);
                float2 heading = lerp(ahead.xz / max(length(ahead.xz), 0.00001), given.xz, _Steady);
                heading /= max(length(heading), 0.00001);
                float climb = atan2(ahead.y, max(length(ahead.xz), 0.0001)) * 0.5 * (1 - _Steady);

                // Its wings, each half up and down round the body; a fish's tail from side to side.
                float3 p = input.positionOS.xyz;
                float beat = sin(now * 6.283 * _Flap * (0.85 + 0.3 * number) + own.z);
                float angle = input.uv.x * (beat * _Swing + _Lift);
                float side = abs(p.x);
                p.x = sign(p.x) * side * cos(angle);
                p.y += side * sin(angle);
                p.x += _Wag * sin(p.z * 9 + own.y + now * 6.283 * _Flap) * max(0.16 - p.z, 0);

                // A wading bird stands still, turns its head a little, and now and then bows to the water.
                float head = saturate((p.y - 0.5) * 2.2);
                head *= head * _Nod;
                float bows = pow(saturate(sin(now * (0.21 + 0.16 * number) + own.y)), 7);
                p.x += head * 0.22 * sin(now * 0.43 + own.z);
                p.z += head * (0.14 * sin(now * 0.31 + own.y) + bows);
                p.y -= head * 1.3 * bows;

                float3 normal = input.normalOS;
                normal.y += 0.6 * input.uv.x;

                // What drifts turns over and over.
                float2 round = _Spin > 0.001 ? float2(now * _Spin + own.y, now * _Spin * 0.7 + own.z) : float2(climb * -1, 0);
                p = Turned(p, round);
                normal = Turned(normal, round);
                p = float3(p.x * heading.y + p.z * heading.x, p.y, p.z * heading.y - p.x * heading.x);
                normal = float3(normal.x * heading.y + normal.z * heading.x, normal.y, normal.z * heading.y - normal.x * heading.x);

                // It falls its depth, and begins again.
                float fallen = _Depth > 0.01 ? fmod(now * _Drop * (0.75 + 0.5 * number) + number * _Depth, _Depth) : 0;
                float blown = _Drop > 0.01 ? fallen / _Drop * _Drift : 0;
                at += float3(blown, -fallen, blown * 0.35);

                float3 centre = home + at;
                float distance = length(centre - _WorldSpaceCameraPos);

                // Asleep, or too far: it shrinks away, never blinks out.
                float up = saturate((_Awake * 1.06 - number) * 18) * saturate((_Far - distance) / (_Far * 0.2));
                float grown = max(size, _Least * distance / 0.03);
                float3 positionWS = centre + p * grown * up;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = normalize(normal);
                output.colour = half4(pow(max(input.colour.rgb, 0), 2.2), input.colour.a);
                // White feathers and scales in the sun glowed as lamps do: what is pale is painted darker, and keeps its shaded side.
                output.colour.rgb *= 1 - 0.48 * smoothstep(0.30, 0.85, min(output.colour.r, min(output.colour.g, output.colour.b)));
                float pulse = 0.72 + 0.28 * sin(now * 2.4 + number * 40);
                output.fogGlow = half2(GuFar(positionWS, output.positionCS.z), input.uv.y * _Glow * pulse);

                return output;
            }

            half4 Fragment(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // A clear wing is there in every second or third dot only, in an even weave: at random it looked like snow on a screen.
                static const half weave[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                uint2 dot4 = uint2(input.positionCS.xy) & 3;
                clip(input.colour.a - (weave[dot4.y * 4 + dot4.x] + 0.5) / 16 * step(input.colour.a, 0.985));
                half3 normal = normalize(input.normalWS) * (front ? 1 : -1);
                Light main = GetMainLight();
                half lambert = dot(normal, main.direction);
                half3 light = main.color * (saturate((lambert + 0.4) / 1.4) + 0.35 * saturate(-lambert)) + max(half3(0, 0, 0), SampleSH(normal));
                half3 colour = input.colour.rgb * (light + input.fogGlow.y);

                return half4(GuMisted(colour, input.fogGlow.x), 1);
            }
            ENDHLSL
        }
    }
}
