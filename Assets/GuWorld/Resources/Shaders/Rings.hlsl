// What fell into the water: rings that run out from it, and the froth it left (told by LivingFx, seen in GuWorld/Water and GuWorld/Flow).
#ifndef GU_RINGS_INCLUDED
#define GU_RINGS_INCLUDED

// Where (x, z), seconds since, how wide it struck; none: no width.
float4 _GuRingAt[8];
// How many there are.
float _GuRingsNow;

// A gust over the water: where it came down (x, z), seconds since, how far it goes; its way (x, z), half its width.
float4 _GuGustAt[2];
float4 _GuGustWay[2];
float _GuGustsNow;
// Where a blow parted the duckweed: the place (x, z), how wide the gap is now.
float4 _GuWeedGone[8];
float _GuWeedGoneNow;

// How high the land stands round the eye, by thirty-two ways from the north eastward (rise over run); told by Horizon a few times a second. 0: nobody tells it.
float _GuHorizon[32];
float _GuHorizonTold;

// What small water or ice mirrors that way: the sky, or the mountain where it stands higher than one looks.
// `fine`: metres of the water to a dot of the picture. Far off a dot takes in many ripples, and the two run into one another there; with one
// hard edge for all the river looked like painted cloth.
half3 GuMirrored(half3 sky, float3 way, float3 at, half3 sunny, float fine)
{
    [branch] if (_GuHorizonTold > 0.5)
    {
        float flat_ = max(0.02, length(way.xz)), turn = atan2(way.x, way.z) * 5.0929582 + 32;
        int i = (int)turn;
        float rim = lerp(_GuHorizon[i % 32], _GuHorizon[(i + 1) % 32], turn - i), steep = way.y / flat_;
        half3 lights = SampleSH(half3(0, 0.6, 0)) + sunny * 0.30 * GuSunAt(at + float3(0, 50, 0));
        half3 land = half3(0.088, 0.096, 0.080) * lights * (0.65 + 0.70 * GuPatch(float2(turn * 3.5, steep * 9)));
        float soft = 0.06 + 0.44 * saturate(fine * 5);
        sky = lerp(sky, land, smoothstep(-soft, soft, rim - steep));
    }

    return sky;
}

// Foam, a metre and six tenths of it (Resources/Ground/foam): where it holds longest (R), its blots (G), its grain (B).
TEXTURE2D(_GuFoamMap); SAMPLER(sampler_GuFoamMap);

// How much white lies at a place whose water is stirred so much (0-1): lace full of holes, four fifths of it white at the blow, a fifth a moment later,
// then nothing. Laid twice, in two sizes and turned, so that it is never seen to come again. `light`: how bright it is there.
half GuFoam(float2 p, half stirred, out half light)
{
    half3 a = SAMPLE_TEXTURE2D(_GuFoamMap, sampler_GuFoamMap, p / 1.6).rgb;
    half3 b = SAMPLE_TEXTURE2D(_GuFoamMap, sampler_GuFoamMap, float2(0.7986 * p.x - 0.6018 * p.y, 0.6018 * p.x + 0.7986 * p.y) / 4.3).rgb;
    half keep = a.r * 0.46 + b.g * 0.30 + GuPatch(p * 0.9 + 3.1) * 0.24, k = 1 - 0.72 * stirred;
    light = a.b;

    return max(smoothstep(0, 0.16, keep - k), 0.35 * smoothstep(0, 0.40, keep + 0.18 * (1 - a.r) - k)) * saturate(stirred * 4);
}

// How much of the duckweed is left at a place, 0-1: the gaps close slowly, from their torn edges.
half GuWeedLeft(float2 p)
{
    half left = 1;

    [branch] if (_GuWeedGoneNow > 0.5)
    {
        float torn = (GuPatch(p * 1.7) - 0.5) * 1.3 + (GuPatch(p * 6.1) - 0.5) * 0.5;

        for (int k = 0; k < 8; k++)
        {
            float4 one = _GuWeedGone[k];

            [branch] if (one.z > 0)
            {
                left = min(left, smoothstep(one.z - 0.35, one.z + 0.35, length(p - one.xy) + torn * min(1, one.z * 0.5)));
            }
        }
    }

    return left;
}

// The sun on moving water. Every small facet of its face flashes when it happens to lean as the sun asks: many where the face mirrors
// it already, few far from there. None is smaller than two dots of the picture, so far off there are sparks too and never a white blot.
// `normal`: the face without its finest ripples; `rough`: how far these lean (0.04 a still pool, 0.13 a brook); `fine`: metres to a dot.
half GuGlitter(float2 p, float3 normal, float3 view, float3 sun, float rough, float fine)
{
    float3 between = normalize(sun + view);
    float2 off = between.xz / max(0.08, between.y) - normal.xz / max(0.08, normal.y);
    float share = exp(-dot(off, off) / (2 * rough * rough));
    half shine = 0;

    [branch] if (share > 0.015)
    {
        float size = 0.030 * exp2(ceil(max(0, log2(max(1e-5, fine) * 3.2 / 0.030))));
        float2 q = p / size, cell = floor(q);
        float own = GuCell(cell);
        float clock = _Time.y * (1.5 + 2 * own) + own * 41;
        float turn = floor(clock);
        float2 seat = 0.5 + (float2(GuCell(cell + turn * 3), GuCell(cell.yx + turn * 5 + 8)) - 0.5) * 0.56;
        half lit = step(GuCell(cell + turn * 7 + 31), 0.40 * share);
        // Short dashes, most of them faint and a few that dazzle: round and all alike they were confetti.
        float2 to = q - cell - seat;
        to.x += (GuCell(cell.yx + turn * 11 + 5) - 0.5) * 1.8 * to.y;
        float power = GuCell(cell + turn * 13 + 17);
        power *= power;
        shine = lit * saturate(1.2 - length(to * float2(3.2, 7.0))) * sin((clock - turn) * 3.14159) * (0.10 + 4.2 * power * power) + share * 0.05;
    }

    return shine;
}

// The water's true face where something struck it (World/Living/Swell): its height, its speed, its froth.
TEXTURE2D(_GuSwell);
SAMPLER(sampler_GuSwell);
// The square's corner (x, z), one over its side, how far the face stands from its level at most (0: it is still).
float4 _GuSwellAt;
// 1: what stands over the level is drawn by itself (GuWorld/Crest), here are only the hollows.
float _GuCrest;
// How deep the deepest of its hollows may be: more than it is rather than less, or the look ends in the air over the bottom.
float _GuSwellDeep;

float4 GuSwellOn(float2 p)
{
    return SAMPLE_TEXTURE2D_LOD(_GuSwell, sampler_GuSwell, (p - _GuSwellAt.xy) * _GuSwellAt.z, 0);
}

// Follows a look on from the level face to the true one: `at` where it meets the level, `way` where it goes. Returns how many metres farther it goes
// (less than nothing: a crest met it before). `face`: the slope there (xy), the froth (z), the height (w).
float GuSwell(float3 at, float3 way, out float4 face)
{
    face = 0;
    float goes = 0;

    [branch] if (_GuSwellAt.w > 0.001)
    {
        float2 q = (at.xz - _GuSwellAt.xy) * _GuSwellAt.z;

        [branch] if (all(q > 0.004) && all(q < 0.996))
        {
            float down = max(0.07, -way.y), most = _GuSwellAt.w;

            // Ripples no higher than a hand's breadth need no such walk: their slope shows them.
            [branch] if (most > 0.085)
            {
                // No farther than a few metres aside: at a low look a wave hides what lies behind it anyway.
                // (As high up as it may stand: begun lower, the look cut every crest off flat.)
                const int steps = 24;
                float from = _GuCrest > 0.5 ? 0 : -min(0.85 * most / down, 4), to = min(max(most, _GuSwellDeep) / down, 9), each = (to - from) / steps;
                float top = _GuCrest > 0.5 ? 0.012 : 9, before = 1, was = from, hollow = 0;

                // Most of the square is all but level: five glances at its coarse picture (a dot is over a metre) spare the walk there.
                for (int c = 0; c < 5; c++)
                {
                    float rough = SAMPLE_TEXTURE2D_LOD(_GuSwell, sampler_GuSwell, (at.xz + way.xz * lerp(from, to, c * 0.25) - _GuSwellAt.xy) * _GuSwellAt.z, 4).r;
                    hollow = max(hollow, _GuCrest > 0.5 ? -rough : abs(rough));
                }

                [loop] for (int k = 0; k <= steps && hollow > 0.022; k++)
                {
                    float t = from + each * k;
                    float3 p = at + way * t;
                    float over = p.y - at.y - min(top, GuSwellOn(p.xz).r);

                    if (over <= 0)
                    {
                        goes = k == 0 ? t : was + each * before / max(1e-4, before - over);
                        break;
                    }

                    before = over;
                    was = t;
                }
            }

            float2 p = at.xz + way.xz * goes;
            const float d = 0.16;
            float4 here = GuSwellOn(p);
            face = float4((GuSwellOn(p + float2(d, 0)).r - GuSwellOn(p - float2(d, 0)).r) / (2 * d), (GuSwellOn(p + float2(0, d)).r - GuSwellOn(p - float2(0, d)).r) / (2 * d), here.b, here.r);
        }
    }

    return goes;
}

// The slope of the water's face by the rings (xy), and how much froth lies there (z).
float3 GuRings(float2 p)
{
    float3 sum = 0;

    [branch] if (_GuGustsNow > 0.5)
    {
        for (int i = 0; i < 2; i++)
        {
            float4 at = _GuGustAt[i];

            [branch] if (at.w > 0)
            {
                float2 way = _GuGustWay[i].xy, to = p - at.xy;
                float along = dot(to, way), aside = abs(dot(to, float2(-way.y, way.x)));
                float wide = _GuGustWay[i].z + max(0, along) * 0.25;
                // Ripples in bands across the wind, with its front, gone in three seconds.
                float here = smoothstep(at.z * 11 + 0.5, at.z * 11 - 1.5, along) * smoothstep(-wide, 0, along) * smoothstep(at.w, at.w * 0.55, along) * smoothstep(wide, wide * 0.4, aside) * exp(-at.z * 1.2);
                float bend = along * 11 - at.z * 16 + GuPatch(to * 1.3) * 7;
                sum.xy += way * (sin(bend) + 0.5 * sin(bend * 2.3 + aside * 3)) * 0.22 * here;
            }
        }
    }

    [branch] if (_GuRingsNow > 0.5)
    {
        for (int k = 0; k < 8; k++)
        {
            float4 one = _GuRingAt[k];

            [branch] if (one.w > 0)
            {
                float2 off = p - one.xy;
                float far = length(off);
                // The ring of a blast is higher than a stone's, runs faster and farther.
                float great = min(one.w, 3);
                // How far behind the foremost ring.
                float behind = one.w * 0.5 + one.z * (1.2 + 0.6 * great) - far;
                float wave = 0.32 + 0.10 * one.z + 0.16 * great;
                float packet = smoothstep(-0.15, 0.1, behind) * exp(-max(0, behind) / (1.0 + one.z * 0.7));
                sum.xy += off / max(0.05, far) * (sin(behind * 6.2831853 / wave) * packet * exp(-one.z * (1.0 - 0.21 * great)) / (1 + far * (0.28 - 0.06 * great)) * saturate(one.w) * 0.60);
                sum.z = max(sum.z, 0.42 * saturate(1.2 - far / (one.w * (0.8 + 0.22 * one.z))) * saturate(1.1 - one.z / 1.3));
            }
        }
    }

    return sum;
}

#endif
