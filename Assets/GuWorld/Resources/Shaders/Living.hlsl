// What the living world does to everything it draws. A blow's shock runs over the grass and the
// woods: they bow away from it and swing back (four shocks at once, set by LivingFx). A thing is
// charred, soaked, frosted or bared of leaves by its own state (_State: burnt, wet, frozen, leaves
// gone), given to the few things that were touched by a property block; everything else has zeros.
#ifndef GU_LIVING_INCLUDED
#define GU_LIVING_INCLUDED

#define GU_SHOCKS 4

// The middle (x, z), the reach in metres, the strength; then the way (x, z; none: outward), the seconds since.
float4 _GuShockAt[GU_SHOCKS];
float4 _GuShockWay[GU_SHOCKS];

// How far a thing bows at a height over its foot. Grass gives at once; a trunk (stiff 1) bends by its height.
float3 GuShock(float3 foot, float height, float stiff)
{
    float3 bow = 0;

    if (height <= 0.01)
    {
        return bow;
    }

    float give = lerp(height * 0.55 / (1 + height * 0.6), 0.055 * height * height / (height + 14), stiff);
    float swift = lerp(9.5, 5.2, stiff);
    float calm = lerp(2.6, 1.2, stiff);

    for (int i = 0; i < GU_SHOCKS; i++)
    {
        float4 at = _GuShockAt[i];
        float4 way = _GuShockWay[i];
        float2 to = foot.xz - at.xy;
        float far = length(to);

        // The front runs outward at 45 m/s.
        float late = way.z - far / 45;

        if (at.w > 0.001 && late > 0 && far < at.z)
        {
            float2 out_ = dot(way.xy, way.xy) > 0.01 ? way.xy : to / max(far, 0.05);
            float fades = 1 - far / at.z;
            float swing = (1 - exp(-late * 16)) * exp(-late * calm) * cos(late * swift);
            bow.xz += out_ * (at.w * fades * swing * give);
        }
    }

    // What bows comes down a little.
    bow.y = -dot(bow.xz, bow.xz) / max(0.6, height * 1.6);

    return bow;
}

float GuHash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17;

    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float GuNoise(float3 p)
{
    float3 cell = floor(p);
    float3 t = frac(p);
    t = t * t * (3 - 2 * t);

    return lerp(lerp(lerp(GuHash(cell), GuHash(cell + float3(1, 0, 0)), t.x), lerp(GuHash(cell + float3(0, 1, 0)), GuHash(cell + float3(1, 1, 0)), t.x), t.y),
        lerp(lerp(GuHash(cell + float3(0, 0, 1)), GuHash(cell + float3(1, 0, 1)), t.x), lerp(GuHash(cell + float3(0, 1, 1)), GuHash(cell + 1), t.x), t.y), t.z);
}

// What has become of the ground round the hero (Scripts/World/Living/GroundMap): burnt, wet, frozen, trodden; the picture's corner (x, z), its size, 1 if there is one.
TEXTURE2D(_GuGround);
SAMPLER(sampler_GuGround);
float4 _GuGroundAt;

half4 GuGroundAt(float2 at)
{
    float2 uv = (at - _GuGroundAt.xy) / max(1, _GuGroundAt.z);
    half4 ground = half4(0, 0, 0, 0);

    [branch] if (_GuGroundAt.w > 0.5 && all(abs(uv - 0.5) < 0.49))
    {
        ground = SAMPLE_TEXTURE2D_LOD(_GuGround, sampler_GuGround, uv, 0);
    }

    return ground;
}

// What stands on the ground shares its lot: rime on the faces that look up, soot low down where the fire went by, wet from the jet.
// `ground`: what became of the ground there; `high`: metres over it.
half4 GuBeside(half4 state, half4 ground, half up, half high)
{
    half low = saturate(1.6 - high * 0.6);
    state.x = max(state.x, ground.x * 0.55 * low * saturate(0.95 - up));
    state.y = max(state.y, ground.y * low);
    state.z = max(state.z, ground.z * low * smoothstep(-0.55, 0.5, up));

    return state;
}

// Charred, soaked, frosted. `at` is a point of the thing's own space, so the marks do not swim.
half3 GuTouched(half3 albedo, half4 state, float3 at)
{
    albedo *= 1 - 0.38 * state.y;

    // Each asks for its own noise and no more: a crown has many leaves over one another, and every one of them pays.
    [branch] if (state.x + state.z > 0.01)
    {
        float n = GuNoise(at * 2.7) * 0.6 + GuNoise(at * 9.1) * 0.4;
        half burnt = saturate((state.x * 1.5 - n * 0.6) * 2);
        half frost = saturate((state.z * 1.4 - n * 0.7) * 1.6);
        // Coal is as black of a bleached snag as of a fir: only the grain of what it was shows, not how light that was. Between the two it is scorched brown: a
        // pale bough went from white to black at once, and was striped like a birch.
        half3 coal = half3(0.0155, 0.0135, 0.0122) + albedo * 0.10 / (1 + 8 * dot(albedo, half3(0.3, 0.59, 0.11)));
        albedo = max(0.002, albedo) * pow(max(0.002, coal) / max(0.002, albedo), smoothstep(0, 0.85, burnt)) * lerp(half3(1, 1, 1), half3(1.06, 0.86, 0.66), 4 * burnt * (1 - burnt));

        // Rime: a crust of crystals with the thing itself between them, never one white sheet.
        [branch] if (frost > 0.004)
        {
            albedo = lerp(albedo, half3(0.50, 0.58, 0.66) * (0.70 + 0.5 * GuNoise(at * 71)), frost * (0.38 + 0.5 * GuNoise(at * 27)));
        }
    }

    return albedo;
}

// What has burnt out has ash on the faces that look up: grey on the black, in patches.
half3 GuAshen(half3 albedo, half4 state, half up, float3 at)
{
    half ash = saturate(state.x * 1.6 - 0.6) * saturate(up * 1.7 - 0.55) * (1 - state.y);

    [branch] if (ash > 0.01)
    {
        albedo = lerp(albedo, half3(0.270, 0.250, 0.228), 0.62 * ash * smoothstep(0.36, 0.72, GuNoise(at * 3.7) * 0.6 + GuNoise(at * 17) * 0.4));
    }

    return albedo;
}

// How far up a tree the fire has been (fire.y to fire.z, metres of the tree's own space; nothing told: all of it).
// Beyond it the tree is whole; the edge between them is ragged, in tongues that run up the bark.
half4 GuClimbed(half4 state, float4 fire, float3 at)
{
    [branch] if (state.x > 0.001 && fire.z > fire.y)
    {
        float y = at.y + (GuNoise(at * float3(4.3, 0.8, 4.3)) - 0.5) * 1.8;
        state.x *= saturate((y - fire.y) * 1.4) * saturate((fire.z - y) * 1.4);
    }

    return state;
}

// Embers. fire.x: how much it glows (1 while it burns, dying down when it is out; what is only charred is black and
// dead). `crack`: 1 at the bottom of a crack and along a broken rim, 0 on the face of the thing. They live in the
// cracks of what is charred and along the line the fire eats forward by; never in patches over the whole.
half3 GuEmbers(half4 state, float4 fire, float3 at, half crack)
{
    half3 glow = half3(0, 0, 0);

    [branch] if (fire.x > 0.01 && state.x > 0.005)
    {
        float n = GuNoise(at * 2.7) * 0.6 + GuNoise(at * 9.1) * 0.4;
        half burnt = saturate((state.x * 1.5 - n * 0.6) * 2);
        half line_ = saturate(1 - abs(burnt - 0.28) * 7) * saturate(GuNoise(at * 31) * 2.4 - 0.9);
        // They breathe: one brightens as another dims.
        half breath = 0.35 + 0.65 * smoothstep(0.25, 0.75, GuNoise(at * 4.7 + float3(0, _Time.y * 0.45, 0)));
        // Not every crack is hot: here a patch of them, there another, a tenth of the bark at the foot, less the higher.
        half patch_ = smoothstep(0.56, 0.76, GuNoise(at * 1.9 + float3(7.3, -_Time.y * 0.05, 2.1)) + 0.03 - 0.10 * saturate(at.y / 14));
        half hot = saturate(crack * burnt * patch_ + line_ * 0.6) * breath * fire.x;
        glow = lerp(half3(0.30, 0.024, 0.003), half3(0.95, 0.20, 0.028), hot) * hot;
    }

    return glow;
}

#endif
