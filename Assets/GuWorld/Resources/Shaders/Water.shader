// GU World's water: rivers, pools and lakes. Its surface is moved by waves that run with the
// current (a two-phase flow map, so the waves never stretch), fine ripples over them, the sky
// reflected by Fresnel (much at a low angle, little looking straight down), the sun's glitter, the
// colour of depth (clear and green at the shallows, dark teal in the deep, seen through by the
// scene's depth), foam where the water meets the bank and where it runs fast, and the fog.
// The mesh's vertex colour carries the flow: rg = the way it runs (x, z) * 0.5 + 0.5, b = how far
// from the bank (0 at the edge, 1 in the middle), a = how fast; its uv the metres across and along,
// its normal how the stream falls. Found by name (GuWorld/Water).
Shader "GuWorld/Water"
{
    Properties
    {
        _Deep("Deep colour", Color) = (0.02, 0.09, 0.11, 1)
        _Shallow("Shallow colour", Color) = (0.10, 0.27, 0.25, 1)
        _Foam("Foam colour", Color) = (0.88, 0.93, 0.95, 1)
        _Clarity("Clarity (metres seen into)", Range(0.2, 8)) = 2.2
        _WaveScale("Wave size (1 / metres)", Range(0.05, 1)) = 0.32
        _WaveStrength("Wave strength", Range(0, 2)) = 0.55
        _Ripples("Fine ripples", Range(0, 1)) = 0.35
        _FlowSpeed("Flow speed", Range(0, 4)) = 1.4
        _Sun("Sun glitter", Range(0, 8)) = 3.5
        _FoamShore("Foam at the bank (metres)", Range(0, 2)) = 0.6
        _FoamRapids("Foam in rapids", Range(0, 2)) = 1
        _Opacity("Least opacity", Range(0, 1)) = 0.55
        [NoScaleOffset] _Rim("How high the land stands round it, by the ways from its middle", 2D) = "black" {}
        _PoolAt("Its middle (x, z), its radius, 1 if there is a rim (2: a stream that comes out of it)", Vector) = (0, 0, 1, 0)
        _FallWay("Where a fall comes down: its way, half its width, how high; the pool's own level", Vector) = (0, 0, 0, 0)
        _Mirror("How much of the sky it mirrors", Range(0, 1)) = 1
        _MirrorTint("What colour it mirrors in", Color) = (1, 1, 1, 1)
        _Film("A film that lies on it in patches", Color) = (0, 0, 0, 0)
        _Weed("Duckweed along its edges", Range(0, 1)) = 0
        _WeedTint("The duckweed from afar", Color) = (0.2, 0.26, 0.12, 1)
        _Sparks("How far the sun's sparks are spread", Range(0.02, 0.3)) = 0.098
        _Muddy("Full of soil: it has the colour and the light of earth, and is seen from any distance", Range(0, 1)) = 0
        [NoScaleOffset] _WeedMap("The duckweed, a metre of it", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Mountain.hlsl"
            #include "Rings.hlsl"

            // Where the bank was opened the water that runs there is drawn by itself (GuWorld/Flow): a dot for each node of its net.
            TEXTURE2D(_WeedMap);
            SAMPLER(sampler_WeedMap);
            TEXTURE2D(_GuFlowMap);
            SAMPLER(sampler_GuFlowMap);
            // The picture's corner, one over its side, whether there is any.
            float4 _GuFlowAt;
            // Where the great fall comes down (x, z), half its breadth, how much of it does now; the way along the wall there; how high the pool stands.
            float4 _GuFallFoot;
            float4 _GuFallFootWay;

            CBUFFER_START(UnityPerMaterial)
                half4 _Deep;
                half4 _Shallow;
                half4 _Foam;
                half _Clarity;
                half _WaveScale;
                half _WaveStrength;
                half _Ripples;
                half _FlowSpeed;
                half _Sun;
                half _FoamShore;
                half _FoamRapids;
                half _Opacity;
                float4 _PoolAt;
                float4 _FallWay;
                half _Mirror;
                half4 _MirrorTint;
                half4 _Film;
                half4 _WeedTint;
                half _Weed;
                half _Sparks;
                half _Muddy;
            CBUFFER_END

            TEXTURE2D(_Rim);
            SAMPLER(sampler_Rim);

            // The sky's colours, set by the game's atmosphere every frame (a fallback grey-blue if not).
            half4 _GW_SkyTop;
            half4 _GW_SkyHorizon;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // The place; then what a brook carries there: loess, and how free it is of the marsh's black (a mesh that tells neither reads 0 and 1).
                float4 uv : TEXCOORD0;
                half4 colour : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screen : TEXCOORD1;
                half4 colour : TEXCOORD2;
                float4 uv : TEXCOORD3;
                // How the stream falls; the fog's share.
                half4 lean : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.screen = ComputeScreenPos(position.positionCS);

                // The far land is drawn in ever coarser pieces, and their corners stood out of the great river's face: far off it comes before what lies a hundredth nearer.
                #if UNITY_REVERSED_Z
                output.positionCS.z *= 1 + _Muddy * 0.012 * saturate((distance(position.positionWS, _WorldSpaceCameraPos) - 900) / 3000);
                #endif
                output.colour = input.colour;
                output.uv = float4(input.uv.xyz, 1 - input.uv.w);
                output.lean = half4(TransformObjectToWorldNormal(input.normalOS), ComputeFogFactor(position.positionCS.z));
                return output;
            }

            // ---------------------------------------------------------------- Noise

            // Waves: three octaves turned against each other; returns the slope (dh/dx, dh/dz).
            float2 Waves(float2 p)
            {
                float2 slope = 0;
                float amplitude = 1;
                float2x2 turn = float2x2(0.8, -0.6, 0.6, 0.8);

                for (int octave = 0; octave < 3; octave++)
                {
                    slope += GuPatchLean(p).yz * amplitude;
                    p = mul(turn, p) * 2.03 + 17.1;
                    amplitude *= 0.5;
                }

                return slope;
            }

            // The white of rapids: streaks torn along the current, winding round what lies in the bed (q: metres across and along).
            float Torn(float2 q)
            {
                q.x += (GuPatch(q * float2(0.60, 0.38) + 3.7) - 0.5) * 1.1;
                return GuPatch(q * float2(1.25, 0.30)) * 0.40 + GuPatch(q * float2(3.9, 0.95) + 7.7) * 0.36 + GuPatch(q * float2(11.0, 3.1) + 3.1) * 0.24;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 world = input.positionWS;
                // How large a dot of the picture is on the water, before the look is led on.
                float fine = max(length(ddx(world.xz)), length(ddy(world.xz)));
                float3 look = normalize(world - _WorldSpaceCameraPos);
                // Where it was struck its face is not level: the look goes on into the hollow, or meets the crest before.
                float4 swell;
                float onward = GuSwell(world, look, swell);
                float eyes = 1 + onward / max(0.2, distance(world, _WorldSpaceCameraPos));
                world += look * onward;
                float2 flow = input.colour.rg * 2 - 1;
                float flowLength = length(flow);
                flow = flowLength > 0.01 ? flow / flowLength : float2(0, 1);
                half speed = input.colour.a;
                half middle = input.colour.b;

                // Two phases of the flow map, half a cycle apart, faded so the reset is never seen.
                float time = _Time.y * 0.35;
                float phaseA = frac(time);
                float phaseB = frac(time + 0.5);
                float weightA = 1 - abs(1 - 2 * phaseA);
                float run = _FlowSpeed * (0.3 + speed * 2.2);
                float2 p = world.xz * _WaveScale;
                float2 slopeA = Waves(p - flow * phaseA * run + float2(0.0, 0.0));
                float2 slopeB = Waves(p - flow * phaseB * run + float2(5.2, 1.3));
                float2 slope = (slopeA * weightA + slopeB * (1 - weightA)) * _WaveStrength;

                // Fine ripples that do not follow the current (the wind's), and near by finer ones on them. The large waves are the weaker of the two: a river leans by three
                // degrees, not by ten, or what it mirrors is torn into blots.
                slope += Waves(world.xz * 2.6 + _Time.y * float2(0.31, -0.23)) * _Ripples * 0.171;
                half finest = saturate(1.2 - fine * 10.8);

                [branch] if (finest > 0.01)
                {
                    slope += Waves(world.xz * 9 + _Time.y * float2(0.83, 0.57)) * (_Ripples * 0.171 * finest);
                }

                // What fell into it.
                float3 rings = GuRings(world.xz);
                slope += rings.xy + swell.xy;
                rings.z = max(rings.z, swell.z);
                half churn = 0;

                [branch] if (_GuFallFoot.w > 0.01 && abs(world.y - _GuFallFootWay.z) < 3)
                {
                    // Under the great fall it boils white, and goes out from there over the pool in torn rafts of foam.
                    float2 off = world.xz - _GuFallFoot.xy;
                    float side = dot(off, _GuFallFootWay.xy);
                    off -= _GuFallFootWay.xy * clamp(side, -_GuFallFoot.z, _GuFallFoot.z);
                    float away = length(off);

                    [branch] if (away < 34)
                    {
                        float2 out_ = off / max(0.3, away);
                        float goes = 3.4 * exp(-away * 0.06);
                        float2 a = world.xz - out_ * phaseA * goes, b = world.xz - out_ * phaseB * goes + 7.7;
                        float wide = GuPatch(a * 0.42) * weightA + GuPatch(b * 0.42) * (1 - weightA);
                        float fineA = GuPatch(a * 1.9) * 0.6 + GuPatch(a * 5.7) * 0.4, fineB = GuPatch(b * 1.9) * 0.6 + GuPatch(b * 5.7) * 0.4;
                        float body_ = wide * 0.45 + (fineA * weightA + fineB * (1 - weightA)) * 0.55;
                        float strong = _GuFallFoot.w * (1.05 * exp(-away * 0.55) + 0.52 * exp(-away * 0.10));
                        churn = smoothstep(0.80, 1.02, body_ + strong * 0.72);
                        slope += (Waves(a * 0.8) * weightA + Waves(b * 0.8) * (1 - weightA)) * saturate(strong) * 0.55;
                    }
                }

                float3 fall = normalize(input.lean.xyz);
                float3 normal = normalize(float3(fall.x / max(0.2, fall.y) - slope.x, 1, fall.z / max(0.2, fall.y) - slope.y));
                float3 view = normalize(GetWorldSpaceViewDir(world));

                // The depth of water under this point, from the scene's depth (if the camera keeps it).
                float2 screenUV = input.screen.xy / input.screen.w;
                float sceneRaw = SampleSceneDepth(screenUV + slope * 0.01);
                float sceneEye = LinearEyeDepth(sceneRaw, _ZBufferParams);
                float surfaceEye = input.screen.w * eyes;

                // What the ripples bent the look to stands before the water, not under it: taken for a shoal, every stone had a white line round it.
                [branch] if (sceneEye < surfaceEye - 0.03)
                {
                    sceneRaw = SampleSceneDepth(screenUV);
                    sceneEye = LinearEyeDepth(sceneRaw, _ZBufferParams);
                }

                float depth = sceneEye - surfaceEye;
                // Without a depth texture (it reads as the far plane), fall back on the distance from the bank.
                // (Down in a trench struck into it the bed may lie before the water's face: there is none left over it.)
                depth = sceneRaw <= 0.000001 || sceneRaw >= 0.999999 || depth < -0.03 && onward < 0.02 ? middle * 3 : max(0, depth);

                // A brook grows thick with loess toward the great river, and is black where it leaves the marsh; clouds of either go before it.
                half drifts = GuPatch((world.xz - flow * _Time.y * 0.5) * 0.11) - 0.5;
                half silt = saturate(input.uv.z * 1.05 + drifts * 1.1 * input.uv.z * (1 - input.uv.z)), peat = saturate(input.uv.w * 1.05 + drifts * 1.1 * input.uv.w * (1 - input.uv.w));
                half3 deepHue = lerp(lerp(_Deep.rgb, half3(0.127, 0.095, 0.053), silt), half3(0.0009, 0.0007, 0.0006), peat);
                half3 shallowHue = lerp(lerp(_Shallow.rgb, half3(0.208, 0.162, 0.095), silt), lerp(half3(0.050, 0.030, 0.012), half3(0.0020, 0.0014, 0.0011), saturate(peat * 2 - 1)), saturate(peat * 2));
                half clarity = lerp(lerp(_Clarity, 0.55, silt), 0.32, peat);
                half leastSeen = lerp(lerp(_Opacity, 0.90, silt), 0.94, peat);
                half soil = max(_Muddy, silt);

                half shallowShare = saturate(exp(-depth / clarity));
                half3 water = lerp(deepHue, shallowHue, shallowShare);
                half weed = 0, film = 0;
                half3 weedy = 0;

                [branch] if (_Weed > 0)
                {
                    // A film in slow patches; the duckweed in rafts, thick where the peat is near, scattered beyond.
                    float2 q = world.xz;
                    float wide = GuPatch(q * 0.045 + 3.1) * 0.55 + GuPatch(q * 0.13) * 0.30 + GuPatch(q * 0.37) * 0.15;
                    float drift = GuPatch((q + float2(_Time.y * 0.02, 0)) * 0.6) * 0.6 + GuPatch(q * 1.9) * 0.4;
                    // So thin that only what is mirrored in it takes its colour; a seventh of the water has it.
                    film = smoothstep(0.42, 0.66, drift) * smoothstep(0.56, 0.68, wide);
                    float rafts = GuPatch(q * 0.085 + 7.3) * 0.42 + GuPatch(q * 0.42) * 0.33 + GuPatch(q * 1.7) * 0.25;
                    half cover = smoothstep(0.55, 0.74, rafts + 0.30 * exp(-depth * 5) - 0.06);
                    // Two metres of it laid one over the other, each in its own way, so that no square of it is seen twice.
                    half4 one = SAMPLE_TEXTURE2D(_WeedMap, sampler_WeedMap, q), two = SAMPLE_TEXTURE2D(_WeedMap, sampler_WeedMap, q.yx * 0.83 + 0.37);
                    half4 leaves = GuPatch(q * 0.9 + 5) > 0.5 ? one : two;
                    // Far off its leaves are smaller than a dot of the picture.
                    half close = saturate(1.3 - 26 * max(length(ddx(q)), length(ddy(q))));
                    weed = _Weed * lerp(cover * 0.72, leaves.a * smoothstep(0.18, 0.60, cover + (leaves.g - 0.25) * 0.5), close) * saturate(depth * 14);
                    weedy = lerp(_WeedTint.rgb * (0.75 + 0.5 * GuPatch(q * 29)), leaves.rgb * 0.62, close);
                    // A blow parts it, and it is minutes before it has closed again.
                    half left = GuWeedLeft(q) * (1 - saturate(rings.z * 2.2));
                    weed *= left;
                    film *= left;
                }

                // Light: the sun on the water, the shadows over it, the sky's light into it.
                Light sun = GetMainLight(TransformWorldToShadowCoord(world));
                half shadow = lerp(0.55, 1, sun.shadowAttenuation);
                water *= (0.35 + 0.65 * saturate(dot(normal, sun.direction) * 0.5 + 0.5)) * shadow;
                // By night and under a storm the water and its foam are as dark as all else.
                half3 bright = saturate((sun.color * (0.30 + 0.35 * shadow * GuSunAt(world)) + SampleSH(half3(0, 1, 0))) * 0.95);
                water *= bright;

                // The walls of a hollow are full of air: lighter and greyer than the deep, with strands that run down them.
                [branch] if (swell.w < -0.03)
                {
                    half strands = GuPatch(float2(world.x * 3.1 + world.z * 2.3, world.y * 1.3 + _Time.y * 1.7) + swell.xy * 0.5) * 0.6 + GuPatch(float2(world.x * 9.7 - world.z * 8.1, world.y * 2.9 + _Time.y * 2.6)) * 0.4;
                    half airy = saturate(-swell.w * 2.6) * saturate(0.40 + 0.75 * strands);
                    water = lerp(water, lerp(half3(0.235, 0.300, 0.305), shallowHue * 1.5, soil) * (0.62 + 0.5 * strands) * bright * shadow, airy * 0.72 * (1 - 0.6 * peat));
                }

                // The sky's light in it, in its own colour: as it was, its blue put the yellow out.
                water += SampleSH(normal) * 0.12 * (deepHue / max(0.001, max(deepHue.r, max(deepHue.g, deepHue.b)))) * (1 - 0.8 * peat);

                [branch] if (soil > 0.02)
                {
                    // Water so full of soil gives the light back as the land beside it does, and as what has run out of it into a ditch (GuWorld/Flow); the soil hangs in it in clouds that go with the stream.
                    half clouds = GuPatch((world.xz - flow * phaseA * run * 2) * 0.043) * weightA + GuPatch((world.xz - flow * phaseB * run * 2) * 0.043 + 3.7) * (1 - weightA);
                    // And in long threads that lie along it (the picture's place: metres across from the middle, metres down from the spring): from above it was as even as sand.
                    float along = input.uv.y - _Time.y * 1.5;
                    half broad = GuPatch(float2(input.uv.x * 0.050 + 21, along * 0.0040 + 21));
                    half thin = GuPatch(float2(input.uv.x * 0.14 + 3 * broad + 5, along * 0.011 + 5));
                    // Far off the thin ones are smaller than a dot of the picture.
                    half threads = broad * 0.6 + lerp(0.5, thin, saturate(1.4 - fine * 0.14)) * 0.4;
                    // As thick as it is its ripples have a light and a dark side, like those of sand: by what they mirror alone the water at one's feet was as smooth as a floor.
                    half lean = lerp(1, 4, saturate(1.2 - fine * 6));
                    half lit = saturate(dot(normalize(half3(normal.x * lean, normal.y, normal.z * lean)), sun.direction));
                    half3 thick = lerp(deepHue, shallowHue, saturate(shallowShare + 0.9 * (threads - 0.5))) * (0.74 + 0.30 * clouds + 0.22 * threads)
                        * (sun.color * lit * lerp(0.25, 1, sun.shadowAttenuation * GuSunAt(world)) + SampleSH(half3(0, 1, 0)));
                    water = lerp(water, thick, soil);
                }

                // The sky reflected (Fresnel, Schlick's with the water's 0.02).
                half fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(normal, view)), 5);
                float3 reflected = reflect(-view, normal);
                half3 top = _GW_SkyTop.a > 0 ? _GW_SkyTop.rgb : half3(0.25, 0.35, 0.5);
                half3 horizon = _GW_SkyHorizon.a > 0 ? _GW_SkyHorizon.rgb : half3(0.55, 0.62, 0.7);
                half3 sky = lerp(horizon, top, saturate(reflected.y * 1.6));
                // Where the mountain stands between the water and the sun, it is mostly the mountain that is mirrored.
                half open = _GuCover.x == 0 ? 1 : lerp(_GuHorizonTold > 0.5 ? 0.55 : 0.42, 1, GuSunAt(world));

                // A pool under a wall mirrors the wall as high as it stands, and the white of the fall in it.
                float2 from = world.xz - _PoolAt.xy;
                // The stream that leaves it takes over by its edge, and mirrors the wall no farther than it is seen there.
                float out_ = length(from) / max(1, _PoolAt.z);
                half its = _PoolAt.w > 1.5 ? (1 - smoothstep(1.0, 2.2, out_)) * step(abs(world.y - _FallWay.w), 8) : _PoolAt.w;

                [branch] if (its > 0.004)
                {
                    float2 way = reflected.xz / max(0.001, length(reflected.xz));
                    float along = dot(from, way);
                    float to = max(3, -along + sqrt(max(0, along * along + _PoolAt.z * _PoolAt.z - dot(from, from))));
                    float2 hit = from + way * to;
                    float round = atan2(hit.x, hit.y) * 0.15915494;
                    float steep = max(0, reflected.y) / max(0.02, length(reflected.xz)) * to / _PoolAt.z;
                    float rim = SAMPLE_TEXTURE2D_LOD(_Rim, sampler_Rim, float2(round, 0.5), 0).r * 4;
                    half3 lights = SampleSH(half3(0, 0.6, 0)) + sun.color * 0.30 * GuSunAt(world + float3(0, 50, 0));
                    half3 stone = half3(0.120, 0.117, 0.110) * lights * (0.60 + 0.80 * GuPatch(float2(round * 110, steep * 9)));
                    float off = abs(frac(round - _FallWay.x + 0.5) - 0.5);
                    half white = smoothstep(_FallWay.y * 1.7, _FallWay.y * 0.6, off) * smoothstep(_FallWay.z * 1.05, _FallWay.z * 0.9, steep);
                    stone = lerp(stone, _Foam.rgb * lights * 0.75, white * 0.85);
                    sky = lerp(sky, stone, smoothstep(-0.08, 0.08, rim - steep) * its);
                    open = lerp(open, 1, its);
                }

                // All round stands the mountain, and every water mirrors it as high as it stands there: the river did not, and where it ran into a pit the two were seen apart.
                [branch] if (_GuCover.x != 0 && its < 0.996)
                {
                    sky = lerp(GuMirrored(sky, reflected, world, sun.color, fine), sky, its);
                }

                // A river between its banks mirrors the far one, as high as its slope and its trees stand, not the bare sky down to the water.
                // Looked down upon it shows its own depth: the bank would lie on it in blots.
                half low = _GuCover.x != 0 && _Mirror > 0.9 ? smoothstep(0.40, 0.14, view.y) * (1 - its) * 0.75 : 0;

                [branch] if (low > 0.004)
                {
                    float flat_ = max(0.02, length(reflected.xz));
                    float2 there = world.xz + reflected.xz / flat_ * 55;
                    half3 bank = SAMPLE_TEXTURE2D_LOD(_GuLand, sampler_GuLand, there / (GU_HALF * 2) + 0.5, 1).rgb * (_GuYear.w > 0.5 ? lerp(half3(1, 1, 1), _GuEarthHue.rgb, 0.7) : half3(1, 1, 1));
                    float rim = 0.05 + 0.32 * GuPatch(there * 0.045);
                    half3 lit = SampleSH(half3(0, 0.6, 0)) + sun.color * 0.30 * GuSunAt(world);
                    sky = lerp(sky, bank * lit * 0.85, smoothstep(-0.12, 0.10, rim - max(0, reflected.y) / flat_) * low);
                }

                sky *= open * _Mirror * lerp(_MirrorTint.rgb, _Film.rgb, film);
                half3 colour = lerp(water, sky, saturate(fresnel * 0.85));

                // The sun's glitter: not one white blot but sparks, each ripple its own.
                half shines = sun.shadowAttenuation * GuSunAt(world);

                [branch] if (shines > 0.01)
                {
                    colour += sun.color * (min(GuGlitter(world.xz, normal, view, sun.direction, _Sparks, fine) * _Sun * 0.29, 2.5) * shines);
                }

                // Foam: a broken band where the water meets the bank and the stones, and the white of rapids.
                float foamNoise = GuPatch(world.xz * 2.3 + _Time.y * float2(0.21, -0.17));
                half shore = saturate(1 - depth / max(0.01, _FoamShore)) * smoothstep(0.30, 0.62, foamNoise) * saturate(1 - onward * 4);
                half rapids = 0;
                half body = 0.5;

                [branch] if (speed > 0.32 && _FoamRapids > 0)
                {
                    // The same two phases, in the stream's own metres; what the blend takes from the contrast is given back.
                    float reach = (0.7 + 2.6 * speed) / 0.35;
                    float a = Torn(input.uv - float2(0, phaseA * reach)) - 0.5;
                    float b = Torn(input.uv - float2(4.1, phaseB * reach + 9.3)) - 0.5;
                    body = 0.5 + (a * weightA + b * (1 - weightA)) / sqrt(max(0.3, weightA * weightA + (1 - weightA) * (1 - weightA)));
                    half least = lerp(0.70, 0.50, saturate((speed - 0.32) * 1.6));
                    // Where it runs fastest hardly any of it is clear.
                    least -= 0.16 * smoothstep(0.70, 1.0, speed);
                    rapids = smoothstep(least, least + 0.17, body) * saturate(_FoamRapids) * saturate(middle * 6);
                }

                half foam = max(churn * 0.92, saturate(shore * 0.6 + rapids * 0.86) * (1 - _Weed));
                half light = 1;

                [branch] if (rings.z > 0.01)
                {
                    half stirred = GuFoam(world.xz + world.y * float2(0.71, 0.53), rings.z, light) * (1 - 0.72 * _Weed);
                    light = lerp(1, light, step(foam, stirred));
                    foam = max(foam, stirred);
                }

                colour = lerp(colour, lerp(_Foam.rgb, shallowHue * 1.6, 0.35 * soil) * (0.5 + 0.35 * shadow) * (0.62 + 0.6 * body) * bright * light, foam);

                [branch] if (weed > 0.003)
                {
                    // The duckweed lies on the water as leaves do on the ground.
                    colour = lerp(colour, weedy * (sun.color * (0.35 + 0.65 * shadow) * GuSunAt(world) * 0.75 * saturate(sun.direction.y * 1.4 + 0.15) + SampleSH(half3(0, 1, 0))), weed);
                }

                // Down a steep rock a brook is as white as the great fall (Cascade.shader): torn by the rock's ribs, whiter on its ledges.
                half drop = smoothstep(0.93, 0.62, fall.y), sheet = 0;

                [branch] if (drop > 0.01)
                {
                    // Metres down the slope, whatever its lean: not by dividing by it, or between two rows of the mesh the streaks would be drawn out without end.
                    float lie = input.uv.y * 0.45 - world.y * 0.9;
                    float2 q = float2(input.uv.x, lie - _Time.y * 8);
                    half streak = GuPatch(float2(q.x * 3.1 + 17, q.y * 0.30));
                    half n = GuPatch(float2(q.x * 0.9, q.y * 0.16)) * 0.45 + streak * 0.35 + GuPatch(float2(q.x * 10 + 41, q.y * 0.62)) * 0.20;
                    // These stand still: they are the rock's.
                    half rib = GuPatch(float2(input.uv.x * 0.62 + 9, lie * 0.085 + 4));
                    half ledge = GuPatch(float2(input.uv.x * 0.33 + 31, lie * 0.27 + GuPatch(float2(input.uv.x * 1.3 + 3, lie * 0.11)) * 1.4));
                    sheet = smoothstep(0.26, 0.52, n * 0.50 + 0.62 * saturate((middle + (ledge - 0.5) * 0.22) * 2.3) - 0.55 * smoothstep(0.56, 0.84, rib) - 0.14);
                    half white = saturate(0.34 + (n - 0.5) * 1.7 + 0.30 * smoothstep(0.45, 0.90, ledge));
                    half3 falls = lerp(half3(0.34, 0.51, 0.60) * (0.30 + 0.6 * streak), _Foam.rgb * 0.92, white);
                    falls *= sun.color * (0.42 + 0.28 * saturate(sun.direction.y)) * GuSunAt(world) + SampleSH(half3(0, 1, 0));
                    colour = lerp(colour, falls, drop * sheet);
                }

                // Seen through where it is shallow, and at the bank it thins out to nothing.
                half alpha = saturate(lerp(leastSeen, 1, 1 - shallowShare) + fresnel * 0.4 + foam);
                // On the rock the sheet is thin and yet hides it.
                alpha = lerp(alpha * saturate(depth * 4), sheet * 0.95 * saturate(depth * 12), drop);
                alpha = max(alpha, weed);
                alpha *= _PoolAt.w > 1.5 && its > 0 ? smoothstep(0.86, 1.04, out_) : 1;

                [branch] if (_GuFlowAt.w > 0)
                {
                    float2 dot_ = (world.xz - _GuFlowAt.xy) * _GuFlowAt.z;
                    // It goes only when the running water lies over it in full (Flow.shader): both half gone at once, the bed shone through between them in bright teeth.
                    alpha *= all(dot_ > 0) && all(dot_ < 1) ? 1 - smoothstep(0.5, 1, SAMPLE_TEXTURE2D_LOD(_GuFlowMap, sampler_GuFlowMap, dot_, 0).r) : 1;
                }

                colour = _GuCover.x == 0 ? MixFog(colour, input.lean.w) : GuAir(colour, world);

                return half4(colour, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
