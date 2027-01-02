// The random numbers all the noise is made of: 256 x 256 cells laid out as a picture (Scripts/World/Chances), that come again and again. Each dot holds
// four of them: its own cell's and those of the next ones, to the right, above and across. Reckoned in the shaders themselves a flat noise cost sixty
// steps and a solid one a hundred and forty, and the near rock, the stones and the water ask for a dozen of them in every dot of the screen.
#ifndef GU_NOISE_INCLUDED
#define GU_NOISE_INCLUDED

TEXTURE2D(_GuChances);

// The numbers at the corners of a cell: (0, 0), (1, 0), (0, 1), (1, 1).
float4 GuCorners(float2 cell)
{
    return LOAD_TEXTURE2D(_GuChances, (int2)cell & 255);
}

// Patches as large as a cell, 0-1, each running over into the next.
float GuPatch(float2 p)
{
    float2 i = floor(p), f = p - i;
    f = f * f * (3 - 2 * f);
    float4 c = GuCorners(i);
    float2 pair = lerp(c.xz, c.yw, f.x);

    return lerp(pair.x, pair.y, f.y);
}

// The same with how it leans: its value (x), its slope along both sides of `p` (y, z).
float3 GuPatchLean(float2 p)
{
    float2 i = floor(p), f = p - i, u = f * f * (3 - 2 * f), d = 6 * f * (1 - f);
    float4 c = GuCorners(i);
    float2 rise = c.yz - c.x;
    float last = c.x - c.y - c.z + c.w;

    return float3(c.x + dot(rise, u) + last * u.x * u.y, d * (rise + last * u.yx));
}

// The solid one: every layer of cells lies somewhere else in the picture.
float GuNoise(float3 p)
{
    float3 i = floor(p), f = p - i;
    f = f * f * (3 - 2 * f);
    int3 cell = (int3)i;
    int2 low = cell.xy + cell.z * int2(37, 113);
    float4 c = lerp(LOAD_TEXTURE2D(_GuChances, low & 255), LOAD_TEXTURE2D(_GuChances, (low + int2(37, 113)) & 255), f.z);
    float2 pair = lerp(c.xz, c.yw, f.x);

    return lerp(pair.x, pair.y, f.y);
}

#endif
