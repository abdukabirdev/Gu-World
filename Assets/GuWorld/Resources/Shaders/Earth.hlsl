// The thirteen earths of Qing Mao as they look once they are opened or thrown: turf, litter, blue-black soil, clay, sand,
// pebbles, silt, peat, scree, rubble, pale and dark rock, frozen ground (Core/Living/Beds.cs, in the same order; their pictures
// one over another in two arrays, Scripts/World/Living/EarthLook; over them all, the fourteenth, sand as it lies level). Shared by the opened ground (Soil) and the lumps that fly from it (Clod).
#ifndef GU_EARTH_INCLUDED
#define GU_EARTH_INCLUDED

#define GU_EARTHS 13
#define GU_BEDS 16

#ifndef GU_EARTHS_TOLD
#define GU_EARTHS_TOLD
TEXTURE2D_ARRAY(_GuEarths); SAMPLER(sampler_GuEarths);
// Their relief: how it leans along the picture and up it, how high it stands.
TEXTURE2D_ARRAY(_GuEarthReliefs);
#endif
// Marks, two metres of them: at what strength of a fire a spot burns (even from 0 to 1, in chunks), where ash lies, how light it is there, cracks.
TEXTURE2D(_GuMarks);

// By what the picture, which is the dry earth, is multiplied: as it lies in a pit (w: how it shines), wet (w: its tile, metres), frozen (w: how strong its relief is), burnt.
float4 _GuEarthPit[GU_EARTHS];
float4 _GuEarthWet[GU_EARTHS];
float4 _GuEarthCold[GU_EARTHS];
float4 _GuEarthBurnt[GU_EARTHS];

// What lies under a kind of place: down to how many metres each of the first four goes, which earths they are, and the one under them all.
float4 _GuBedTo[GU_BEDS];
float4 _GuBedOf[GU_BEDS];
float4 _GuBedLast[GU_BEDS];

struct GuEarth
{
    half3 albedo;
    half smooth;
    // How its own relief turns the normal; how high it stands there (0-1).
    half3 bump;
    half high;
};

// Which two earths meet nearest to where one looks so many metres down, and how far one is from the upper into the lower (0-1,
// over ten centimetres). The edges between them wander by some centimetres, a thin one's less.
void GuLayers(int bed, float deep, float rough, out int up, out int low, out half into)
{
    float4 to = _GuBedTo[bed];
    to += (rough - 0.5) * min(float4(0.14, 0.18, 0.20, 0.20), to * 1.1);
    int i = (int)dot(step(to, deep), 1);
    float over = i > 0 ? deep - dot(to, (float4)(i - 1 == int4(0, 1, 2, 3))) : 9;
    float under = i < 4 ? dot(to, (float4)(i == int4(0, 1, 2, 3))) - deep : 9;
    int a = over < under ? i - 1 : i;
    up = (int)(a < 4 ? dot(_GuBedOf[bed], (float4)(a == int4(0, 1, 2, 3))) + 0.5 : _GuBedLast[bed].x + 0.5);
    low = (int)(a < 3 ? dot(_GuBedOf[bed], (float4)(a + 1 == int4(0, 1, 2, 3))) + 0.5 : _GuBedLast[bed].x + 0.5);
    into = saturate(0.5 + (over < under ? over : -under) * 10);
}

// An earth from the sides it faces. `px`, `py`: how far `at` goes to the next dot of the screen, aside and down. `damp`: 0 dry, 1 as it
// lies in a pit. `state`: burnt, wet, frozen.
GuEarth GuEarthAt(int n, float3 at, float3 px, float3 py, half3 normal, half damp, half3 state)
{
    half3 w = normal * normal;
    w *= w;
    w /= w.x + w.y + w.z;
    w = max(0, w - 0.09);
    w /= w.x + w.y + w.z;
    float by = 1 / _GuEarthWet[n].w;
    at *= by;
    px *= by;
    py *= by;
    half3 c = 0;
    half3 lie = 0;
    half high = 0;

    [branch] if (w.x > 0)
    {
        half3 k = SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarthReliefs, sampler_GuEarths, at.zy, n, px.zy, py.zy).rgb;
        c += SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarths, sampler_GuEarths, at.zy, n, px.zy, py.zy).rgb * w.x;
        lie.zy += (k.xy * 2 - 1) * w.x;
        high += k.z * w.x;
    }

    [branch] if (w.y > 0)
    {
        // Sand lies in layers, and they are level: seen from above they run across the way a slope falls, not down it like the boards of a roof.
        bool aside = n == 4 && abs(normal.x) > abs(normal.z) * (0.70 + 0.60 * frac(sin(dot(floor(at.xz * 5), float2(12.9898, 78.233))) * 43758.5453));
        float2 on = aside ? at.zx : at.xz, dx = aside ? px.zx : px.xz, dy = aside ? py.zx : py.xz;
        half3 k = SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarthReliefs, sampler_GuEarths, on, n, dx, dy).rgb;
        half2 leans = (k.xy * 2 - 1) * w.y;
        half3 top = SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarths, sampler_GuEarths, on, n, dx, dy).rgb;
        leans = aside ? leans.yx : leans;
        // What looks up out of it is not a cut through its layers, but one of them: its own picture, as on a bank, with the ripples half trodden out.
        half level = n == 4 ? smoothstep(0.64, 0.78, normal.y) : 0;

        [branch] if (level > 0.01)
        {
            const float to = 2 / 2.6;
            top = lerp(top, SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarths, sampler_GuEarths, at.xz * to, 13, px.xz * to, py.xz * to).rgb, level);
            leans = lerp(leans, (SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarthReliefs, sampler_GuEarths, at.xz * to, 13, px.xz * to, py.xz * to).xy * 2 - 1) * (0.4 * w.y), level);
        }

        c += top * w.y;
        lie.xz += leans;
        high += k.z * w.y;
    }

    [branch] if (w.z > 0)
    {
        half3 k = SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarthReliefs, sampler_GuEarths, at.xy, n, px.xy, py.xy).rgb;
        c += SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarths, sampler_GuEarths, at.xy, n, px.xy, py.xy).rgb * w.z;
        lie.xy += (k.xy * 2 - 1) * w.z;
        high += k.z * w.z;
    }

    half3 tint = lerp(1, _GuEarthPit[n].rgb, damp);
    tint = lerp(tint, _GuEarthWet[n].rgb, state.y);
    tint = lerp(tint, _GuEarthCold[n].rgb, state.z);
    tint = lerp(tint, _GuEarthBurnt[n].rgb, state.x);
    GuEarth earth;
    earth.albedo = c * tint;
    // Water stands in its hollows first.
    earth.smooth = lerp(_GuEarthPit[n].w, 0.62, saturate(state.y * 1.5 - high * 0.7));
    earth.smooth = lerp(earth.smooth, 0.45, state.z * 0.8);
    earth.bump = lie * _GuEarthCold[n].w;
    earth.high = high;

    return earth;
}

// Cracks over rock, from the side it faces most: `much` 0 none, 0.3 the widest of them alone, 1 all of them. They are a finger wide where
// it was struck and as thin as a thread at the edge.
half GuCracks(float3 at, float3 px, float3 py, half3 normal, half much)
{
    much *= 0.58;
    half3 w = abs(normal);
    bool x = w.x > w.y && w.x > w.z, y = !x && w.y > w.z;
    half c = SAMPLE_TEXTURE2D_GRAD(_GuMarks, sampler_GuEarths, (x ? at.zy : y ? at.xz : at.xy) * 0.5, (x ? px.zy : y ? px.xz : px.xy) * 0.5, (x ? py.zy : y ? py.xz : py.xy) * 0.5).a;

    return smoothstep(1 - much, 1.15 - much, c) * saturate(much * 6);
}

// What one sees of a bed so many metres down: one earth, and near the edge of the next the one between the lumps of the other.
GuEarth GuBedAt(int bed, float deep, float rough, float3 at, float3 px, float3 py, half3 normal, half damp, half3 state, out bool rock)
{
    int up, low;
    half into;
    GuLayers(bed, deep, rough, up, low, into);
    int n = into < 0.5 ? up : low;
    rock = n == 10 || n == 11;
    GuEarth earth = GuEarthAt(n, at, px, py, normal, damp, state);

    [branch] if (up != low && into > 0.01 && into < 0.99)
    {
        int m = into < 0.5 ? low : up;
        GuEarth other = GuEarthAt(m, at, px, py, normal, damp, state);
        half down = smoothstep(0, 1, into + 0.8 * (into < 0.5 ? other.high - earth.high : earth.high - other.high));
        half share = into < 0.5 ? down : 1 - down;
        earth.albedo = lerp(earth.albedo, other.albedo, share);
        earth.smooth = lerp(earth.smooth, other.smooth, share);
        earth.bump = lerp(earth.bump, other.bump, share);
        earth.high = lerp(earth.high, other.high, share);
    }

    return earth;
}

#endif
