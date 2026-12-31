// The bare mountain's face, shared by all that draws its ground: the terrain near the walker (MountainGround), the
// far land and the ranges round it (MountainFar), the squares the living world opened (Soil). Near by it is seven
// layers brought from Blender (grass, forest floor, rock, scree, moss, soil, mud) laid by the plan's weights; from
// some 200 m on it is one picture of the whole mountain, painted by the same weights (Resources/Mountain/land.png),
// with the light of its own 8 m heights. Set once for all by Scripts/World/Mountain/MountainScene.
#ifndef GU_MOUNTAIN_INCLUDED
#define GU_MOUNTAIN_INCLUDED

TEXTURE2D(_GuM0); SAMPLER(sampler_GuM0);
TEXTURE2D(_GuM1);
TEXTURE2D(_GuM2);
TEXTURE2D(_GuM3);
TEXTURE2D(_GuM4);
TEXTURE2D(_GuM5);
TEXTURE2D(_GuM6);
// Their bumps: moss (and grass), soil (and floor, mud), rock, scree.
TEXTURE2D(_GuN0); SAMPLER(sampler_GuN0);
TEXTURE2D(_GuN1);
TEXTURE2D(_GuN2);
TEXTURE2D(_GuN3);
// The whole mountain: its colours, its slopes (rise eastward and northward, 0.5 is level), the clouds' noise.
TEXTURE2D(_GuLand); SAMPLER(sampler_GuLand);
TEXTURE2D(_GuLandLie); SAMPLER(sampler_GuLandLie);
TEXTURE2D(_GuClouds); SAMPLER(sampler_GuClouds);
// The far land takes the layers' pictures without the first of them, whose own sampler is then not there: this one belongs to none.
SAMPLER(gu_trilinear_repeat_sampler);

// The snow's line (metres), how much snow there is, how wet the ground is, how much the clouds shade.
float4 _GuCover;
// The clouds' drift (x, z), the size of the clouds' noise on the ground (1/m), how much of the sky they fill.
float4 _GuDrift;
// Where the mountain's own shadow falls: two pictures of the whole square, 1 in the sun, a little while apart
// (x: how strong, 0 none; y: how far it is from the first to the next). MountainShade makes them.
TEXTURE2D(_GuShade); SAMPLER(sampler_GuShade);
TEXTURE2D(_GuShadeNext);
float4 _GuShadeIs;

#define GU_HALF 8000.0

float GuCell(float2 p)
{
    p = frac(p * float2(0.1031, 0.1030));
    p += dot(p, p.yx + 33.33);

    return frac((p.x + p.y) * p.x);
}

float GuPatch(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3 - 2 * f);

    return lerp(lerp(GuCell(i), GuCell(i + float2(1, 0)), f.x), lerp(GuCell(i + float2(0, 1)), GuCell(i + 1), f.x), f.y);
}

// How much of the sun comes down to a place: the clouds' shadows drift over, the mountain throws its own.
half GuSunAt(float3 at)
{
    half sun = 1;

    if (_GuCover.w > 0.001)
    {
        half cloud = SAMPLE_TEXTURE2D_LOD(_GuClouds, sampler_GuClouds, at.xz * _GuDrift.z + _GuDrift.xy, 1).r;
        sun *= 1 - _GuCover.w * smoothstep(1 - _GuDrift.w, 1.25 - _GuDrift.w, cloud);
    }

    if (_GuShadeIs.x > 0.001)
    {
        float2 over = at.xz / (GU_HALF * 2) + 0.5;
        half shade = all(abs(over - 0.5) < 0.5) ? lerp(SAMPLE_TEXTURE2D_LOD(_GuShade, sampler_GuShade, over, 0).r, SAMPLE_TEXTURE2D_LOD(_GuShadeNext, sampler_GuShade, over, 0).r, _GuShadeIs.y) : 1;
        sun *= lerp(1, shade, _GuShadeIs.x);
    }

    return sun;
}

// The air between: near by as the engine's linear fog has it, far off it thickens ever more slowly, so the ranges stay behind one another.
half GuHaze(float3 at)
{
    float far = distance(at, _WorldSpaceCameraPos);
    // Linear fog's own numbers: the share of what is seen = far * z + w.
    float lin = saturate(1 - (far * unity_FogParams.z + unity_FogParams.w));
    float reach = -1 / min(-1e-6, unity_FogParams.z);
    float thin = 1 - exp(-1.1 * max(0, far - (unity_FogParams.w - 1) * reach) / reach);
    // The air is thinner over the peaks.
    thin *= 1 - 0.35 * saturate((at.y - 300) / 1800);

    return lerp(min(thin, 0.93), lin, saturate((2600 - reach) / 1400));
}

half3 GuAir(half3 colour, float3 at)
{
    // The mountain's fog is always linear (MountainAir); its keyword is not asked, the engine turns it into a branch of its own.
    return unity_FogParams.z < 0 ? lerp(colour, unity_FogColor.rgb, GuHaze(at)) : colour;
}

// The same worked out at the corners, for what stands on the mountain in great numbers; anywhere else the engine's own fog.
half GuFar(float3 at, float deep)
{
    if (_GuCover.x == 0)
    {
        return ComputeFogFactor(deep);
    }

    return unity_FogParams.z < 0 ? GuHaze(at) : 0;
}

half3 GuMisted(half3 colour, half far)
{
    return _GuCover.x == 0 ? MixFog(colour, far) : lerp(colour, unity_FogColor.rgb, far);
}

// Snow lies on what faces up, above its line, in the lee first.
half GuSnow(float3 at, half up)
{
    if (_GuCover.y < 0.003)
    {
        return 0;
    }

    float n = GuPatch(at.xz * 0.11) * 0.6 + GuPatch(at.xz * 0.9) * 0.4;
    // Far off its patches are smaller than a dot of the picture: an even edge instead of a ragged one.
    float far = saturate((distance(at, _WorldSpaceCameraPos) - 1500) / 4000);
    n = lerp(n, 0.5, far);
    // And a wide one: from afar the ranges are not cut across by a white line.
    float above = saturate((at.y - _GuCover.x + (n - 0.5) * 140) / (160 + 520 * far));

    return saturate((_GuCover.y * 1.5 * above - (1 - n) * 0.5) * 3) * smoothstep(0.30, 0.68, up);
}

// What stands on the mountain under the same weather: darker when wet, white on top under the snow.
half3 GuCovered(half3 albedo, float3 at, half up, half drinks)
{
    albedo *= 1 - drinks * _GuCover.z;

    return lerp(albedo, half3(0.78, 0.83, 0.90), GuSnow(at, up) * 0.9);
}

struct GuFace
{
    half3 albedo;
    half smooth;
    // How the ground's own bumps turn its normal, x and z.
    half2 lie;
};

// The picture of the whole mountain, and how it lies.
half3 GuAfar(float3 at, out half3 normal)
{
    float2 over = at.xz / (GU_HALF * 2) + 0.5;
    half2 packed = SAMPLE_TEXTURE2D(_GuLandLie, sampler_GuLandLie, over).rg * 2 - 1;
    half2 rise = packed * abs(packed) * 3;
    normal = normalize(half3(-rise.x, 1, -rise.y));
    half3 c = SAMPLE_TEXTURE2D(_GuLand, sampler_GuLand, over).rgb;
    float d = distance(at, _WorldSpaceCameraPos);

    // Its dots are eight metres: nearer than a kilometre or two the layers' own pictures, many times enlarged, give back the grain.
    float near = saturate((3400 - d) / 2400);

    [branch] if (near > 0)
    {
        c *= 1 + near * ((GuPatch(at.xz * 0.19) - 0.5) * 0.35 + (GuPatch(at.xz * 0.055) - 0.5) * 0.35);
        half steep = smoothstep(0.88, 0.66, normal.y);
        // In two sizes, one turned: a single one is seen to come again every so many metres.
        half soft = 0.5 * (SAMPLE_TEXTURE2D(_GuM4, gu_trilinear_repeat_sampler, at.xz / 23).g + SAMPLE_TEXTURE2D(_GuM4, gu_trilinear_repeat_sampler, float2(0.79 * at.x - 0.61 * at.z, 0.61 * at.x + 0.79 * at.z) / 61).g);
        soft = 1 + 1.35 * (soft / max(0.02, SAMPLE_TEXTURE2D_LOD(_GuM4, gu_trilinear_repeat_sampler, float2(0.5, 0.5), 9).g) - 1);
        half grain = lerp(soft, 1, steep);

        [branch] if (steep > 0.01)
        {
            // Rock from the side it faces: its cracks and its relief.
            float2 side = abs(normal.x) > abs(normal.z) ? at.zy : at.xy;
            half hard = SAMPLE_TEXTURE2D(_GuM2, gu_trilinear_repeat_sampler, side / 46).g / max(0.02, SAMPLE_TEXTURE2D_LOD(_GuM2, gu_trilinear_repeat_sampler, float2(0.5, 0.5), 9).g);
            half2 bump = UnpackNormal(SAMPLE_TEXTURE2D(_GuN2, gu_trilinear_repeat_sampler, side / 46)).xy;
            grain = lerp(soft, hard, steep);
            half3 along = abs(normal.x) > abs(normal.z) ? half3(0, bump.y, bump.x) : half3(bump.x, bump.y, 0);
            normal = normalize(normal + along * (1.5 * steep * near));
        }

        c *= lerp(1, clamp(grain, 0.35, 1.9), 0.75 * near);
    }

    // Never more than all of the light comes back, whatever a card makes of the pictures.
    return saturate(c * 0.90);
}

void GuLay(inout half4 sum, inout half2 lie, inout half all, float share, half4 c, half4 packed, half strong, half shine)
{
    // What is light in a layer (a stone, a crest) stands out of what is dark in another.
    half light = dot(c.rgb, half3(0.3, 0.59, 0.11));
    half w = share * (0.12 + 2.6 * light);
    sum += half4(c.rgb, shine) * w;
    lie += UnpackNormal(packed).xy * (strong * w);
    all += w;
}

#define GU_TAKE(map, sam, size) SAMPLE_TEXTURE2D_GRAD(map, sam, at.xz / size, dx / size, dy / size)

// A wall's rock seen from its side (p: metres along it and up it): here in one size, there in another and turned, so the tile is never seen to come again.
void GuWall(float2 p, float2 px, float2 py, out half4 c, out half2 n)
{
    const float size = 7.5, other = 17.3;
    half turn = smoothstep(0.36, 0.64, GuPatch(p * 0.13 + 3.1) * 0.65 + GuPatch(p * 0.41) * 0.35);
    c = 0;
    n = 0;

    [branch] if (turn < 0.99)
    {
        c = SAMPLE_TEXTURE2D_GRAD(_GuM2, sampler_GuM0, p / size, px / size, py / size) * (1 - turn);
        n = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_GuN2, sampler_GuN0, p / size, px / size, py / size)).xy * (1 - turn);
    }

    [branch] if (turn > 0.01)
    {
        const float2x2 round = float2x2(0.79, -0.61, 0.61, 0.79);
        float2 q = mul(round, p) / other, qx = mul(round, px) / other, qy = mul(round, py) / other;
        c += SAMPLE_TEXTURE2D_GRAD(_GuM2, sampler_GuM0, q, qx, qy) * turn;
        // Its slopes turned back into the wall's own ways.
        n += mul(UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_GuN2, sampler_GuN0, q, qx, qy)).xy, (half2x2)round) * turn;
    }
}

// The near face by its weights: a is grass, floor, rock, scree; b moss, soil, mud.
GuFace GuNear(float3 at, half3 normal, half4 a, half4 b)
{
    // Nothing but rock holds on a wall, whatever its weights say: they are laid from above.
    half wall = smoothstep(0.64, 0.36, normal.y);
    a.z = lerp(a.z, 1, wall);
    a.xyw *= 1 - wall;
    b *= 1 - wall;
    float2 dx = ddx(at.xz), dy = ddy(at.xz);
    half4 sum = 0;
    half2 lie = 0;
    half all = 0.0001;


    [branch] if (a.x > 0.01)
    {
        half4 meadow = GU_TAKE(_GuM0, sampler_GuM0, 4.3);
        // Where its blades are no longer told apart, a larger and turned one lies over it: the tile is not seen to come again.
        half wide = smoothstep(14, 60, distance(at, _WorldSpaceCameraPos)) * 0.62;

        [branch] if (wide > 0.01)
        {
            const float2x2 round = float2x2(0.79, -0.61, 0.61, 0.79);
            meadow = lerp(meadow, SAMPLE_TEXTURE2D_GRAD(_GuM0, sampler_GuM0, mul(round, at.xz) / 15.7, mul(round, dx) / 15.7, mul(round, dy) / 15.7), wide);
        }

        GuLay(sum, lie, all, a.x, meadow, GU_TAKE(_GuN0, sampler_GuN0, 4.3), 0.7, 0.05);
    }

    [branch] if (a.y > 0.01) { GuLay(sum, lie, all, a.y, GU_TAKE(_GuM1, sampler_GuM0, 3.4), GU_TAKE(_GuN1, sampler_GuN0, 3.4), 0.9, 0.06); }
    [branch] if (a.w > 0.01) { GuLay(sum, lie, all, a.w, GU_TAKE(_GuM3, sampler_GuM0, 5.2), GU_TAKE(_GuN3, sampler_GuN0, 5.2), 1.1, 0.12); }
    [branch] if (b.x > 0.01) { GuLay(sum, lie, all, b.x, GU_TAKE(_GuM4, sampler_GuM0, 3.1), GU_TAKE(_GuN0, sampler_GuN0, 3.1), 0.9, 0.08); }
    [branch] if (b.y > 0.01) { GuLay(sum, lie, all, b.y, GU_TAKE(_GuM5, sampler_GuM0, 4.7), GU_TAKE(_GuN1, sampler_GuN0, 4.7), 1.0, 0.07); }
    [branch] if (b.z > 0.01) { GuLay(sum, lie, all, b.z, GU_TAKE(_GuM6, sampler_GuM0, 3.9), GU_TAKE(_GuN1, sampler_GuN0, 3.9), 0.6, 0.32); }

    // Rock from the side it faces, so a wall is not smeared.
    [branch] if (a.z > 0.01)
    {
        float3 px = ddx(at), py = ddy(at);
        // Where a facet stands edge on to a side, that side is left out: its picture would only be smeared along the facet.
        float3 facet = cross(py, px);
        facet = abs(facet) / max(1e-9, length(facet));
        half3 w = pow(abs(normal), 5) * smoothstep(0.08, 0.38, facet) + 0.01 * facet;
        w /= w.x + w.y + w.z;
        const float size = 7.5;
        half4 c = 0;
        half2 n = 0;

        [branch] if (w.y > 0.06)
        {
            c += GU_TAKE(_GuM2, sampler_GuM0, size) * w.y;
            n += UnpackNormal(GU_TAKE(_GuN2, sampler_GuN0, size)).xy * w.y;
        }

        [branch] if (w.x > 0.06)
        {
            half4 k;
            half2 t;
            GuWall(at.zy, px.zy, py.zy, k, t);
            c += k * w.x;
            n += half2(t.y * sign(normal.x) * 0.6, t.x) * w.x;
        }

        [branch] if (w.z > 0.06)
        {
            half4 k;
            half2 t;
            GuWall(at.xy, px.xy, py.xy, k, t);
            c += k * w.z;
            n += half2(t.x, t.y * sign(normal.z) * 0.6) * w.z;
        }

        // Beds of paler and darker stone, one over another.
        half bed = GuPatch(float2(at.y * 0.23 + GuPatch(at.xz * 0.02) * 3, 0.5)) - 0.5;
        c.rgb *= 1 + bed * 0.35;
        half light = dot(c.rgb, half3(0.3, 0.59, 0.11));
        half k = a.z * (0.12 + 2.6 * light);
        sum += half4(c.rgb, 0.16) * k;
        lie += n * (1.35 * k);
        all += k;
    }

    GuFace face;
    face.albedo = sum.rgb / all;
    face.smooth = sum.a / all;
    face.lie = lie / all;

    // No two places quite alike: the same tile never shows as a tile (nor, on a wall, as a stripe).
    float2 over = at.xz + at.y * float2(0.61, -0.47);
    float broad = GuPatch(over * 0.043) * 0.55 + GuPatch(over * 0.21 + 7) * 0.45;
    face.albedo *= 0.66 + 0.48 * broad;

    return face;
}

// Rain darkens the ground and stands in its hollows; then the snow over all.
void GuWeather(float3 at, half3 normal, inout half3 albedo, inout half smooth)
{
    half wet = _GuCover.z;

    if (wet > 0.003)
    {
        albedo *= 1 - 0.38 * wet;
        smooth = lerp(smooth, 0.45 + 0.35 * smoothstep(0.55, 0.75, GuPatch(at.xz * 0.6)), wet * saturate(normal.y * 1.4 - 0.4));
    }

    half snow = GuSnow(at, normal.y);
    albedo = lerp(albedo, half3(0.80, 0.85, 0.92), snow);
    smooth = lerp(smooth, 0.25, snow);
}

#endif
