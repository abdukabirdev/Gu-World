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

// Charred, soaked, frosted. `at` is a point of the thing's own space, so the marks do not swim.
half3 GuTouched(half3 albedo, half4 state, float3 at)
{
    if (dot(state, half4(1, 1, 1, 0)) < 0.01)
    {
        return albedo;
    }

    float n = GuNoise(at * 2.7) * 0.6 + GuNoise(at * 9.1) * 0.4;
    float fine = GuNoise(at * 27);
    half burnt = saturate((state.x * 1.5 - n * 0.6) * 2);
    half frost = saturate((state.z * 1.4 - n * 0.7) * 1.6);
    albedo = lerp(albedo, half3(0.016, 0.014, 0.013) + albedo * 0.10, burnt);
    albedo *= 1 - 0.38 * state.y;
    // Rime: a crust of crystals with the thing itself between them, never one white sheet.
    albedo = lerp(albedo, half3(0.60, 0.69, 0.78) * (0.70 + 0.5 * GuNoise(at * 71)), frost * (0.38 + 0.5 * fine));

    return albedo;
}

// Embers in the cracks of what burns now (state.x between nothing and all).
half3 GuEmbers(half4 state, float3 at)
{
    half hot = saturate(state.x * 4) * saturate((0.95 - state.x) * 6);

    if (hot < 0.01)
    {
        return 0;
    }

    float n = GuNoise(at * 5 + float3(0, _Time.y * 0.35, 0));

    return half3(2.6, 0.62, 0.10) * hot * saturate((n - 0.62) * 6) * (0.7 + 0.3 * sin(_Time.y * 7 + at.y * 9));
}

#endif
