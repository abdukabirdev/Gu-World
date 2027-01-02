// The bare mountain's face, shared by all that draws its ground: the terrain near the walker (MountainGround), the
// far land and the ranges round it (MountainFar), the squares the living world opened (Soil). Near by it is seven
// layers brought from Blender (grass, forest floor, rock, scree, moss, soil, mud) laid by the plan's weights; from
// some 200 m on it is one picture of the whole mountain, painted by the same weights (Resources/Mountain/land.png),
// with the light of its own 8 m heights. Set once for all by Scripts/World/Mountain/MountainScene.
#ifndef GU_MOUNTAIN_INCLUDED
#define GU_MOUNTAIN_INCLUDED
#include "Noise.hlsl"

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
// What of its colours goes with the year: grass, woods that shed their leaves, maples (their shares).
TEXTURE2D(_GuLandYear);
// How it lies at large, without its ledges and bumps: how level it is (the cosine of its slope), how hollow (0.5: neither hollow nor crest).
TEXTURE2D(_GuLandForm);
TEXTURE2D(_GuClouds); SAMPLER(sampler_GuClouds);
// The far land takes the layers' pictures without the first of them, whose own sampler is then not there: this one belongs to none.
SAMPLER(gu_trilinear_repeat_sampler);

// 1 on the bare mountain (nought anywhere else), 1 where snow lies at any height, how wet the ground is, how much the clouds shade.
float4 _GuCover;
// How deep the snow lies (metres) at every 75 m of height (Seasons): on level ground at the height i * 75 and at the next (x, y), on boughs (z, w).
float4 _GuSnowDeep[33];
#ifndef GU_YEAR_TOLD
#define GU_YEAR_TOLD
// The day of the year (0-40, with its hours), how high the grass stands, how much fallen leaf lies, 1 where there is a year at all (Seasons).
float4 _GuYear;
#endif
// What the green of the blades, the turf and the floor of the woods are multiplied by now (rgb); how many of the flowers, how much of the ferns, how many of the mushrooms there are (w).
half4 _GuGrassHue;
half4 _GuEarthHue;
half4 _GuFloorHue;
// A wood from afar at every 75 m of height, the broad trees and after them the maples: what its summer green is multiplied by and what its mere brightness is, both together.
float4 _GuFarOwn[66];
float4 _GuFarTurned[66];
// The clouds' drift (x, z), the size of the clouds' noise on the ground (1/m), how much of the sky they fill.
float4 _GuDrift;
// Where the mountain's own shadow falls: two pictures of the whole square, 1 in the sun, a little while apart
// (x: how strong, 0 none; y: how far it is from the first to the next). MountainShade makes them.
TEXTURE2D(_GuShade); SAMPLER(sampler_GuShade);
TEXTURE2D(_GuShadeNext);
float4 _GuShadeIs;

// The black marsh: its middle (x, z), one over its half axes. The pool under the great fall: its middle (x, z), its level (0: one is far from it); the marsh's level.
float4 _GuMarsh;
float4 _GuPool;

// The wolf den one is near to (DenScene): its middle (x, z), the sine and cosine of the way its mouth looks; the sheet round it (red: how
// bare the ground is trodden, green: how little of the sky the rock over it leaves): its corner (ahead, aside), one over its sides; 0: none near.
TEXTURE2D(_GuDenMap);
float4 _GuDen;
float4 _GuDenSheet;

// Half the map's side, metres (MountainScene tells it).
float _GuHalf;
#define GU_HALF _GuHalf

// The number of one cell, or of any other place that asks for one of its own.
float GuCell(float2 p)
{
    p = frac(p * float2(0.1031, 0.1030));
    p += dot(p, p.yx + 33.33);

    return frac((p.x + p.y) * p.x);
}

// The spray of the great fall: round its pool all is wet for ever.
half GuSpray(float3 at)
{
    half spray = 0;

    [branch] if (_GuPool.z > 0)
    {
        spray = 0.85 * smoothstep(84, 62, distance(at.xz, _GuPool.xy)) * smoothstep(16, 3, abs(at.y - _GuPool.z));
    }

    return spray;
}

// How wet a place is: the rain, or the spray.
half GuDamp(float3 at)
{
    return max(_GuCover.z, GuSpray(at));
}

// How much higher a picture's relief stands one dot of the screen to the right, and one down. ddx and ddy have one answer for every four dots, and
// from near by that was a grid on the bark. `size`: how many dots the picture has; `coarse`: how much blunter than the picture the relief is read.
half2 GuSteps(TEXTURE2D_PARAM(map, sam), float2 uv, float2 dx, float2 dy, float size, float coarse)
{
    // A step is never shorter than a dot of the picture: between two of them it is flat.
    float2 far = max(2.2, 1.3 / max(1e-6, float2(length(dx), length(dy)) * size));
    float2 gx = dx * coarse, gy = dy * coarse;
    half here = SAMPLE_TEXTURE2D_GRAD(map, sam, uv, gx, gy).r;

    return half2(SAMPLE_TEXTURE2D_GRAD(map, sam, uv + dx * far.x, gx, gy).r - here, SAMPLE_TEXTURE2D_GRAD(map, sam, uv + dy * far.y, gx, gy).r - here) / far;
}

// How much of the black marsh a place is (Massif.Marsh).
half GuBog(float3 at)
{
    float2 off = (at.xz - _GuMarsh.xy) * _GuMarsh.zw;
    float out2 = dot(off, off);

    return _GuMarsh.z == 0 || out2 > 1.69 ? 0 : smoothstep(1.30, 1.08, sqrt(out2)) * smoothstep(3.7, 0.9, at.y - _GuPool.w);
}

// Its peat, black with a breath of violet, green with moss on the hummocks, brown between them; `albedo` is what the layers show there: its grain is kept.
half3 GuPeat(float3 at, half3 albedo)
{
    half grain = clamp(dot(albedo, half3(0.3, 0.59, 0.11)) / 0.085, 0.35, 2.2);
    float small = GuPatch(at.xz * 0.9) * 0.6 + GuPatch(at.xz * 3.1) * 0.4;
    float wide = GuPatch(at.xz * 0.42 + 5) * 0.6 + GuPatch(at.xz * 1.7) * 0.4;
    half3 peat = lerp(half3(0.0082, 0.0068, 0.0086), half3(0.0300, 0.0235, 0.0300), small);
    peat = lerp(peat, half3(0.0560, 0.0370, 0.0200), 0.55 * smoothstep(0.46, 0.32, wide));
    half crown = smoothstep(0.03, 0.40, at.y - _GuPool.w) * smoothstep(0.44, 0.62, wide);
    peat = lerp(peat, lerp(half3(0.0150, 0.0250, 0.0085), half3(0.0680, 0.0980, 0.0260), GuPatch(at.xz * 9)), 0.85 * crown);

    return peat * (0.45 + 0.55 * grain);
}

// Before a wolf den: how bare the ground is trodden, and how dark it is under the rock.
half2 GuLair(float3 at)
{
    if (_GuDenSheet.z == 0)
    {
        return 0;
    }

    float2 off = at.xz - _GuDen.xy;
    float2 over = (float2(_GuDen.w * off.x - _GuDen.z * off.y, _GuDen.z * off.x + _GuDen.w * off.y) - _GuDenSheet.yx) * _GuDenSheet.wz;

    return any(abs(over - 0.5) > 0.5) ? 0 : SAMPLE_TEXTURE2D_LOD(_GuDenMap, gu_trilinear_repeat_sampler, over, 0).rg;
}

// A bolt that stands these few frames in the sun's place (MountainAir): where it is, how many metres its light goes; w 0: none.
float4 _GuBolt;

// With the eyes under water (Scripts/World/Mountain/Depths): how high its face stands, 1 if they are under it, the share of light it drinks a metre, how clear it is.
float4 _GuUnder;

// What of the sun comes down through the water: less with every metre, and drawn together by the waves into a net of light that plays over the bottom.
half GuSunUnder(float3 at)
{
    float deep = _GuUnder.x - at.y;

    if (deep <= 0)
    {
        return 1;
    }

    float2 p = at.xz + at.y * float2(0.31, 0.47);
    half a = GuPatch(p * 1.15 + _Time.y * float2(0.33, 0.21)), b = GuPatch(float2(0.8 * p.x - 0.6 * p.y, 0.6 * p.x + 0.8 * p.y) * 1.45 - _Time.y * float2(0.24, 0.35) + 7);
    half net = 1 - abs(a + b - 1) * 2.2;
    net = net > 0 ? net * net * net : 0;

    return exp(-deep * _GuUnder.z) * (0.50 + 2.1 * net * saturate(1.15 - deep / 20) * _GuUnder.w);
}

// How much of the sun comes down to a place: the clouds' shadows drift over, the mountain throws its own.
half GuSunAt(float3 at)
{
    half sun = 1;

    [branch] if (_GuUnder.y > 0.5)
    {
        sun = GuSunUnder(at);
    }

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

    float3 off = (at - _GuBolt.xyz) / max(1, _GuBolt.w);

    return _GuBolt.w > 0.5 ? saturate(1.15 - dot(off, off)) : sun;
}

// The air between: near by as the engine's linear fog has it, far off it thickens ever more slowly, so the ranges stay behind one another.
half GuHaze(float3 at)
{
    float far = distance(at, _WorldSpaceCameraPos);
    // From under water: what stands over its face is drunk only by the water between.
    far *= _GuUnder.y > 0.5 && at.y > _GuUnder.x ? saturate((_GuUnder.x - _WorldSpaceCameraPos.y) / max(0.01, at.y - _WorldSpaceCameraPos.y)) : 1;
    // Linear fog's own numbers: the share of what is seen = far * z + w.
    float lin = saturate(1 - (far * unity_FogParams.z + unity_FogParams.w));
    float reach = -1 / min(-1e-6, unity_FogParams.z);
    // From above the summit one looks down through thin air: the whole massif lies there, only the edge of it is lost in the blue.
    float over = saturate((_WorldSpaceCameraPos.y - 2500) / 2500);
    float thin = 1 - exp(-1.1 * (1 - 0.6 * over) * max(0, far - (unity_FogParams.w - 1) * reach) / reach);
    thin = max(thin, over * smoothstep(18000, 34000, far));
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

// Where the snow is gone though it lies all round (Scripts/World/Living/Thaws): the share that is gone, by dots of half a metre that come again every
// 128 metres; the middle of what is drawn (x, z), how far it goes from there, 1 if there is any.
TEXTURE2D(_GuThaw);
float4 _GuThawAt;

// The share of the snow that is left at a place.
half GuThawed(float2 at)
{
    half left = 1;

    [branch] if (_GuThawAt.w > 0.5)
    {
        float2 off = abs(at - _GuThawAt.xy);
        half near = saturate((_GuThawAt.z - max(off.x, off.y)) * 0.25);

        [branch] if (near > 0)
        {
            left = 1 - near * SAMPLE_TEXTURE2D_LOD(_GuThaw, gu_trilinear_repeat_sampler, at / 128, 0).r;
        }
    }

    return left;
}

// Metres of snow at a height: on level ground, on boughs.
float2 GuSnowAt(float high)
{
    float u = clamp(high / 75, 0, 31.999);
    float4 to = _GuSnowDeep[(int)u];

    return lerp(to.xz, to.yw, frac(u));
}

// How many metres lower the snow lies at a place than by its height alone: its edge comes down in tongues as wide as a hillside, and no line goes round
// the mountains, near or far. The same is reckoned in Core (Climate.Edge): what one sees and what the rules know is one snow.
float GuSnowEdge(float2 p)
{
    return 62 * (sin(p.x * 0.0052 + 1.6 * sin(p.y * 0.0037)) + sin(p.y * 0.0061 + 1.6 * sin(p.x * 0.0043) + 2.1)) + 34 * sin(p.x * 0.017 + p.y * 0.011 + 1.3 * sin(p.y * 0.0152 - p.x * 0.0071));
}

// Rime: how much of it the hour has left (x: it comes after dusk, and the morning's sun takes it), from what height up it is cold enough for it (y), how soon it is thick above that (z).
float4 _GuRime;

half GuRimed(float3 at)
{
    return _GuRime.x * saturate((at.y + 0.5 * GuSnowEdge(at.xz) - _GuRime.y) * _GuRime.z);
}

// How much of it is seen: a finger's breadth lies in patches, a hand's breadth hides all that is level, more hides what is steep as well.
half GuSnowMuch(float depth)
{
    return min(2.2, 1.5 * pow(max(0, depth) / 0.12, 0.6));
}

// New snow as the eye sees it. In the full sun nothing there is as bright, and the eye shuts a little: taken as it is, it was a sheet of white paper
// with neither drifts nor shade on it. `bright`: how clean it is.
half3 GuSnowy(half bright)
{
    return half3(0.87, 0.925, 1) * bright / (1 + 0.24 * dot(_MainLightColor.rgb, half3(0.3, 0.59, 0.11)));
}

// What the wind makes of deep snow: long low drifts across its way, smaller ones on them from two hundred metres on, ripples at one's feet.
half3 GuDrifts(half3 normal, float3 at, half deep)
{
    [branch] if (deep > 0.01)
    {
        float d = distance(at, _WorldSpaceCameraPos);
        half much = saturate(deep * 1.6) * saturate((1500 - d) / 1000) * saturate(normal.y * 2 - 0.6);

        [branch] if (much > 0.01)
        {
            float2 p = float2(0.94 * at.x + 0.34 * at.z, 0.94 * at.z - 0.34 * at.x);
            p.y += 2.6 * sin(p.x * 0.061);
            const float2 broad = float2(0.052, 0.145), small = float2(0.21, 0.62), fine = float2(0.9, 3.1);
            float2 lean = GuPatchLean(p * broad).yz * broad * 1.5;
            half near = saturate((220 - d) / 160), close = saturate((45 - d) / 30);

            [branch] if (near > 0.01) { lean += GuPatchLean(p * small + 7).yz * small * (0.22 * near); }
            [branch] if (close > 0.01) { lean += GuPatchLean(p * fine + 3).yz * fine * (0.026 * close); }

            lean = float2(0.94 * lean.x - 0.34 * lean.y, 0.34 * lean.x + 0.94 * lean.y) * much;
            normal = normalize(half3(normal.x - lean.x, normal.y, normal.z - lean.y));
        }
    }

    return normal;
}

// Snow lies on what faces up, in the lee first. Where it is cold enough for it and where not any more is no line: the patches come down the slope here and stay high there.
half GuSnow(float3 at, half up)
{
    if (_GuCover.y < 0.003)
    {
        return 0;
    }

    float n = GuPatch(at.xz * 0.11) * 0.6 + GuPatch(at.xz * 0.9) * 0.4;
    // Far off its patches are smaller than a dot of the picture: an even edge instead of a ragged one.
    n = lerp(n, 0.5, saturate((distance(at, _WorldSpaceCameraPos) - 1500) / 4000));

    return saturate((GuSnowMuch(GuSnowAt(at.y + (n - 0.5) * 140 + GuSnowEdge(at.xz)).x * GuThawed(at.xz)) - (1 - n) * 0.5) * 3) * smoothstep(0.30, 0.68, up);
}

// Snow on leaves, needles, boughs: by what has lately fallen, it slides off and thaws in a day or two. How much of it there is at a place: what faces up holds it.
// On a cold clear night they are grey with rime.
half GuSnowBoughs(float3 at)
{
    return max(0.4 * GuRimed(at), _GuCover.y < 0.003 ? 0 : saturate(GuSnowAt(at.y + GuSnowEdge(at.xz)).y * GuThawed(at.xz) / 0.035));
}

half GuSnowCrown(float3 at, half up)
{
    return GuSnowBoughs(at) * smoothstep(0.15, 0.60, up);
}

// Snow on the land itself: whole on gentle slopes, in patches on steep ones, deep in the hollows and blown off the ribs. Told by how the land lies
// at large: by its facets it lay only on the rock's ledges, and the peak was striped. `deep`: how much of the ground's own relief it hides.
half GuSnowLand(float3 at, half up, out half deep)
{
    deep = 0;

    if (_GuCover.y < 0.003)
    {
        return 0;
    }

    float d = distance(at, _WorldSpaceCameraPos);
    float2 over = at.xz / (GU_HALF * 2) + 0.5;
    half2 form = all(abs(over - 0.5) < 0.4995) ? SAMPLE_TEXTURE2D_LOD(_GuLandForm, gu_trilinear_repeat_sampler, over, 0).rg : half2(up, 0.5);
    float n = GuPatch(at.xz * 0.021) * 0.42 + GuPatch(at.xz * 0.083) * 0.34 + lerp(GuPatch(at.xz * 0.47), 0.5, saturate(d / 900)) * 0.24;
    // Far off its small patches are smaller than a dot of the picture.
    n = lerp(n, 0.5, saturate((d - 1500) / 4000));
    half much = GuSnowMuch(GuSnowAt(at.y + (n - 0.5) * 140 + GuSnowEdge(at.xz)).x * GuThawed(at.xz));
    half holds = smoothstep(0.50, 0.84, form.x);
    half lies = much * (lerp(0.10, 1.25, holds) + (form.y * 2 - 1) * 0.75);
    half snow = saturate((lies - (1 - n) * 0.62) * 3.2);
    // Its edge near by is torn, not smeared: it ends in tongues and crumbs among the stones.
    half close = saturate((170 - d) / 120);

    [branch] if (close > 0 && snow > 0.004 && snow < 0.996)
    {
        float2 side = at.xz + at.y * float2(0.53, -0.47);
        half torn = GuPatch(side * 1.3) * 0.6 + GuPatch(side * 4.9) * 0.4;
        snow = lerp(snow, smoothstep(0.40, 0.60, snow + (torn - 0.5) * 0.9), close);
    }

    // Farther off it is torn as well, in patches as large as are still seen there (finer ones would only flicker): left soft, it looked out of focus.
    half mid = saturate((1100 - d) / 500) * (1 - close);

    [branch] if (mid > 0 && snow > 0.004 && snow < 0.996)
    {
        half torn = GuPatch(at.xz * 0.42) * 0.45 + lerp(0.5, GuPatch(at.xz * 1.7), saturate((700 - d) / 350)) * 0.35 + lerp(0.5, GuPatch(at.xz * 5.3), saturate((300 - d) / 150)) * 0.20;
        snow = lerp(snow, smoothstep(0.43, 0.57, snow + (torn - 0.5) * 0.95), mid);
    }

    // Steeper than fifty-five degrees none of it holds; from afar that is not asked, or the peak would be striped.
    snow *= lerp(1, smoothstep(0.42, 0.56, up), saturate((700 - d) / 400));
    deep = snow * saturate(lies - 0.35);

    return snow;
}

// What stands on the mountain under the same weather: darker when wet, white on top under the snow.
half3 GuCovered(half3 albedo, float3 at, half up, half drinks)
{
    albedo *= 1 - drinks * GuDamp(at);

    return lerp(albedo, GuSnowy(0.90), GuSnow(at, up) * 0.9);
}

// The same for trunks and boughs.
half3 GuCoveredBough(half3 albedo, float3 at, half up, half drinks)
{
    albedo *= 1 - drinks * GuDamp(at);

    return lerp(albedo, GuSnowy(0.90), GuSnowCrown(at, up) * 0.9);
}

struct GuFace
{
    half3 albedo;
    half smooth;
    // How the ground's own bumps turn its normal, x and z.
    half2 lie;
    // How much of the shine any ground has it keeps: loose black soil has next to none.
    half gleam;
    // How much of it is a wood's floor: there crowns stand over it.
    half roof;
};

// The rock of Qing Mao is grey and cold: its pictures were taken in warm light, and looked like sand.
static const half3 GU_ROCK = half3(0.76, 0.84, 0.92);

// What kind of rock the mountain is made of there: its hue over the grey of the pictures (rgb, one half: none) and how many of its beds are dark (w).
// Pale limestone, grey granite, dark slate, reddish sandstone: one kind goes over into another within some hundred metres.
TEXTURE2D(_GuRockKind);

half4 GuRockKind(float3 at)
{
    return SAMPLE_TEXTURE2D_LOD(_GuRockKind, gu_trilinear_repeat_sampler, clamp(at.xz / (GU_HALF * 2) + 0.5, 0.001, 0.999), 0);
}

// How dark a dark bed is.
#define GU_BED_DARK 0.38

// What the time of the year makes of a colour of full summer, by what grows there (`of`: turf, broad trees, maples, each its share) and how high up:
// in the woods from above or from below.
half3 GuHueOfYear(half3 c, half3 of, float high)
{
    half bright = dot(c, half3(0.3, 0.59, 0.11));
    float u = clamp(high / 75, 0, 31.999);
    int i = (int)u;
    half k = frac(u);
    half3 broad = c * lerp(_GuFarOwn[i].rgb, _GuFarOwn[i + 1].rgb, k) + bright * lerp(_GuFarTurned[i].rgb, _GuFarTurned[i + 1].rgb, k);
    half3 maple = c * lerp(_GuFarOwn[i + 33].rgb, _GuFarOwn[i + 34].rgb, k) + bright * lerp(_GuFarTurned[i + 33].rgb, _GuFarTurned[i + 34].rgb, k);

    return c * saturate(1 - of.r - of.g - of.b) + c * _GuEarthHue.rgb * of.r + broad * of.g + maple * of.b;
}

// How much of a dot of the far pictures is bare rock: what has hardly a colour of its own.
half GuStony(half3 c)
{
    half most = max(c.r, max(c.g, c.b));

    return smoothstep(0.46, 0.24, (most - min(c.r, min(c.g, c.b))) / max(0.01, most));
}

// The picture of the whole mountain, and how it lies.
half3 GuAfar(float3 at, out half3 normal)
{
    float2 over = at.xz / (GU_HALF * 2) + 0.5;
    half2 packed = SAMPLE_TEXTURE2D(_GuLandLie, sampler_GuLandLie, over).rg * 2 - 1;
    half2 rise = packed * abs(packed) * 3;
    normal = normalize(half3(-rise.x, 1, -rise.y));
    half3 c = SAMPLE_TEXTURE2D(_GuLand, sampler_GuLand, over).rgb;
    half rock = GuStony(c);

    // The colours of the picture are those of full summer. Bare rock and steep walls know no seasons: the crowns on a cliff's edge had all of it red in autumn.
    [branch] if (_GuYear.w > 0.5)
    {
        c = GuHueOfYear(c, SAMPLE_TEXTURE2D(_GuLandYear, sampler_GuLandLie, over).rgb * ((1 - rock) * smoothstep(0.58, 0.76, normal.y)), at.y);
    }

    c *= lerp(1, GU_ROCK, rock);
    float d = distance(at, _WorldSpaceCameraPos);

    // Its dots are eight metres: nearer than a kilometre or two the layers' own pictures, many times enlarged, give back the grain.
    float near = saturate((3400 - d) / 2400);

    // Great walls are built of beds and streaked by what runs down them: without that the peak, from two or three kilometres, was as smooth as clay.
    half sheer = smoothstep(0.88, 0.66, normal.y) * smoothstep(200, 700, d);

    [branch] if (sheer > 0.01)
    {
        float2 wall = abs(normal.x) > abs(normal.z) ? at.zy : at.xy;
        half fold = GuPatch(at.xz * 0.0031);
        float lie = at.y + dot(at.xz, float2(0.13, 0.08)) + fold * 60 + GuPatch(at.xz * 0.014 + 7) * 14 + GuPatch(wall * 0.05 + 3) * 6;
        half beds = GuPatch(float2(lie * 0.030, 0.5)) * 0.6 + GuPatch(float2(lie * 0.095, 7.5)) * 0.4;
        half shown = smoothstep(0.30, 0.60, GuPatch(float2(lie * 0.010 + 40, fold * 4 + (at.x - at.z) * 0.0035)));
        half stain = GuPatch(float2(wall.x * 0.040 + GuPatch(wall * 0.011 + 5) * 1.6, wall.y * 0.0055)) * 0.6 + GuPatch(float2(wall.x * 0.11 + 21, wall.y * 0.014 + 2)) * 0.4;
        half great = SAMPLE_TEXTURE2D(_GuM2, gu_trilinear_repeat_sampler, mul(float2x2(0.79, -0.61, 0.61, 0.79), wall) / 310).g / max(0.02, SAMPLE_TEXTURE2D_LOD(_GuM2, gu_trilinear_repeat_sampler, float2(0.5, 0.5), 9).g);
        c *= (1 - 0.22 * smoothstep(0.48, 0.68, beds) * shown * sheer) * (1 + (stain - 0.5) * 0.55 * sheer) * (1 + (clamp(great, 0.4, 1.8) - 1) * 0.40 * sheer * (1 - 0.65 * near));
    }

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
            // Rock from the side it faces: its cracks and its relief. In two sizes as well, one turned: a single one hung the wall by the great fall in even folds, like a curtain.
            float2 side = abs(normal.x) > abs(normal.z) ? at.zy : at.xy;
            const float2x2 round = float2x2(0.79, -0.61, 0.61, 0.79);
            float2 wide = mul(round, side) / 117;
            half turn = 0.3 + 0.7 * smoothstep(0.36, 0.64, GuPatch(side * 0.0125 + 3.1) * 0.65 + GuPatch(side * 0.041 + 9) * 0.35);
            half hard = lerp(SAMPLE_TEXTURE2D(_GuM2, gu_trilinear_repeat_sampler, side / 46).g, SAMPLE_TEXTURE2D(_GuM2, gu_trilinear_repeat_sampler, wide).g, turn);
            hard /= max(0.02, SAMPLE_TEXTURE2D_LOD(_GuM2, gu_trilinear_repeat_sampler, float2(0.5, 0.5), 9).g);
            half2 bump = UnpackNormal(SAMPLE_TEXTURE2D(_GuN2, gu_trilinear_repeat_sampler, side / 46)).xy;
            bump = lerp(bump, mul(UnpackNormal(SAMPLE_TEXTURE2D(_GuN2, gu_trilinear_repeat_sampler, wide)).xy, (half2x2)round), turn);
            grain = lerp(soft, hard, steep);
            half3 along = abs(normal.x) > abs(normal.z) ? half3(0, bump.y, bump.x) : half3(bump.x, bump.y, 0);
            normal = normalize(normal + along * (1.5 * steep * near));
        }

        c *= lerp(1, clamp(grain, 0.35, 1.9), 0.75 * near);
    }

    half bog = GuBog(at);

    [branch] if (bog > 0.01)
    {
        c = lerp(c, GuPeat(at, c), bog);
    }

    // Never more than all of the light comes back, whatever a card makes of the pictures.
    return saturate(c * 0.90);
}

// The earths of the pits (Earth.hlsl): of two of them, pebbles and sand, the banks are laid too.
#ifndef GU_EARTHS_TOLD
#define GU_EARTHS_TOLD
TEXTURE2D_ARRAY(_GuEarths); SAMPLER(sampler_GuEarths);
// Their relief: how it leans along the picture and up it, how high it stands.
TEXTURE2D_ARRAY(_GuEarthReliefs);
#endif

// Sand that lies level has a picture of its own, the last in the arrays (EarthLook): the other is of a cut through it, in slanting layers, and laid flat it was a floor of boards.
#define GU_SAND_TOP 13

// `hue`: what the time of the year makes of its colour (it takes no more and no less of the ground for that).
void GuLay(inout half4 sum, inout half2 lie, inout half all, float share, half4 c, half4 packed, half strong, half shine, half3 hue)
{
    // What is light in a layer (a stone, a crest) stands out of what is dark in another.
    half light = dot(c.rgb, half3(0.3, 0.59, 0.11));
    half w = share * (0.12 + 2.6 * light);
    sum += half4(c.rgb * hue, shine) * w;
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

// At arm's length a dot of these pictures is as large as a finger-nail. The same picture once more, several times finer and turned, gives the stone and
// the turf their grain back: how much lighter or darker than the whole it is at `p` (`size`: its side there, metres).
half GuGrain(TEXTURE2D_PARAM(map, sam), float2 p, float2 px, float2 py, float size)
{
    const float2x2 round = float2x2(0.79, -0.61, 0.61, 0.79);
    half fine = SAMPLE_TEXTURE2D_GRAD(map, sam, mul(round, p) / size, mul(round, px) / size, mul(round, py) / size).g;

    return clamp(fine / max(0.02, SAMPLE_TEXTURE2D_LOD(map, gu_trilinear_repeat_sampler, float2(0.5, 0.5), 9).g), 0.25, 2.2) - 1;
}

// The near face by its weights: a is grass, floor, rock, scree; b moss, soil, mud. `away` is the same place from the eye: far from the middle of the map
// `at` is told too roughly for the steps from dot to dot.
GuFace GuNear(float3 at, float3 away, half3 normal, half4 a, half4 b)
{
    // Nothing but rock holds on a wall, whatever its weights say: they are laid from above.
    half wall = smoothstep(0.64, 0.36, normal.y);
    a.z = lerp(a.z, 1, wall);
    a.xyw *= 1 - wall;
    b *= 1 - wall;
    float2 dx = ddx(away.xz), dy = ddy(away.xz);
    half4 sum = 0;
    half2 lie = 0;
    half all = 0.0001;
    bool year = _GuYear.w > 0.5;
    half3 turf = year ? _GuEarthHue.rgb : half3(1, 1, 1);
    half close = 1 - smoothstep(2, 7, length(away));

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

        [branch] if (close > 0.01) { meadow.rgb *= 1 + 0.6 * close * GuGrain(TEXTURE2D_ARGS(_GuM0, sampler_GuM0), at.xz, dx, dy, 1.16); }

        GuLay(sum, lie, all, a.x, meadow, GU_TAKE(_GuN0, sampler_GuN0, 4.3), 0.7, 0.05, turf);
    }

    [branch] if (a.y > 0.01) { GuLay(sum, lie, all, a.y, GU_TAKE(_GuM1, sampler_GuM0, 3.4), GU_TAKE(_GuN1, sampler_GuN0, 3.4), 0.9, 0.06, year ? _GuFloorHue.rgb : half3(1, 1, 1)); }
    [branch] if (a.w > 0.01)
    {
        // By running water it is not scree that lies, but what the river has rolled: no mud is laid anywhere else (but in a den's yard and in the marsh).
        half rolled = smoothstep(0.004, 0.02, b.z) * (1 - GuBog(at)) * step(GuLair(at).x, 0.01);

        [branch] if (rolled < 0.99)
        {
            half4 scree = GU_TAKE(_GuM3, sampler_GuM0, 5.2);
            // As with the grass: from some way off its stones stood in rows, the same ones again and again. A larger and turned one lies over it there.
            half wide = smoothstep(12, 48, length(away)) * 0.66;

            [branch] if (wide > 0.01)
            {
                const float2x2 round = float2x2(0.79, -0.61, 0.61, 0.79);
                scree = lerp(scree, SAMPLE_TEXTURE2D_GRAD(_GuM3, sampler_GuM0, mul(round, at.xz) / 14.3, mul(round, dx) / 14.3, mul(round, dy) / 14.3), wide);
            }

            // The great white slabs of that picture came again and again in a row, like sheets of paper laid out.
            scree.rgb /= 1 + 4.0 * max(0, dot(scree.rgb, half3(0.3, 0.59, 0.11)) - 0.20);

            [branch] if (close > 0.01) { scree.rgb *= 1 + 0.7 * close * GuGrain(TEXTURE2D_ARGS(_GuM2, sampler_GuM0), at.xz, dx, dy, 1.42); }

            GuLay(sum, lie, all, a.w * (1 - rolled), scree, GU_TAKE(_GuN3, sampler_GuN0, 5.2), 1.1 * (1 - 0.8 * wide), 0.12, year ? half3(0.87, 0.95, 1.11) : half3(1, 1, 1));
        }

        [branch] if (rolled > 0.01)
        {
            // Pebbles, and sand in the quiet places; wet along the water.
            // Sand lies where the ground is nearly level, up to some eighteen degrees; on the sheer rock of a fall it hung like paint.
            half sandy = smoothstep(0.50, 0.60, GuPatch(at.xz * 0.11 + 5) * 0.72 + GuPatch(at.xz * 0.7) * 0.28) * smoothstep(0.88, 0.95, normal.y);
            half wet = smoothstep(0.66, 0.84, a.w);
            half3 bank = 0;
            half2 leans = 0;

            [branch] if (sandy < 0.99)
            {
                bank += SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarths, sampler_GuEarths, at.xz / 1.7, 5, dx / 1.7, dy / 1.7).rgb * (1 - sandy);
                leans += (SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarthReliefs, sampler_GuEarths, at.xz / 1.7, 5, dx / 1.7, dy / 1.7).xy * 2 - 1) * (1 - sandy);
            }

            [branch] if (sandy > 0.01)
            {
                const float2x2 round = float2x2(0.34, -0.94, 0.94, 0.34);
                float2 p = mul(round, at.xz);
                float2 px = mul(round, dx) / 2.6, py = mul(round, dy) / 2.6;
                half3 sand = SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarths, sampler_GuEarths, p / 2.6, GU_SAND_TOP, px, py).rgb * (0.90 + 0.20 * GuPatch(p * 0.43 + 3));
                // The water has combed it into ripples; higher up the wind has smoothed them.
                half2 combed = (SAMPLE_TEXTURE2D_ARRAY_GRAD(_GuEarthReliefs, sampler_GuEarths, p / 2.6, GU_SAND_TOP, px, py).xy * 2 - 1) * (sandy * lerp(0.45, 1, wet));
                leans += half2(0.34, -0.94) * combed.x + half2(0.94, 0.34) * combed.y;
                // Ground from the mountain's grey rock, it is greyer than the picture.
                bank += sand * half3(0.64, 0.72, 0.90) * sandy;
            }

            bank *= lerp(0.86, 0.52, wet);
            // Where it is too steep for pebbles to lie, the rock that is there has the word.
            half k = a.w * rolled * max(0.02, smoothstep(0.74, 0.84, normal.y)) * (0.12 + 2.6 * dot(bank, half3(0.3, 0.59, 0.11)));
            sum += half4(bank, lerp(0.16, 0.42, wet)) * k;
            lie += leans * k;
            all += k;
        }
    }
    [branch] if (b.x > 0.01) { GuLay(sum, lie, all, b.x, GU_TAKE(_GuM4, sampler_GuM0, 3.1), GU_TAKE(_GuN0, sampler_GuN0, 3.1), 0.9, 0.08, lerp(half3(1, 1, 1), turf, 0.6)); }
    [branch] if (b.y > 0.01) { GuLay(sum, lie, all, b.y, GU_TAKE(_GuM5, sampler_GuM0, 4.7), GU_TAKE(_GuN1, sampler_GuN0, 4.7), 1.0, 0.07, half3(1, 1, 1)); }
    [branch] if (b.z > 0.01) { GuLay(sum, lie, all, b.z, GU_TAKE(_GuM6, sampler_GuM0, 3.9), GU_TAKE(_GuN1, sampler_GuN0, 3.9), 0.6, 0.32, half3(1, 1, 1)); }

    // Rock from the side it faces, so a wall is not smeared.
    [branch] if (a.z > 0.01)
    {
        float3 px = ddx(away), py = ddy(away);
        // Where a facet stands edge on to a side, that side is left out: its picture would only be smeared along the facet.
        float3 facet = cross(py, px);
        facet = abs(facet) / max(1e-12, length(facet));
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

        [branch] if (close > 0.01)
        {
            bool top = w.y > max(w.x, w.z), aside = w.x > w.z;
            c.rgb *= 1 + 0.75 * close * GuGrain(TEXTURE2D_ARGS(_GuM2, sampler_GuM0), top ? at.xz : aside ? at.zy : at.xy, top ? px.xz : aside ? px.zy : px.xy, top ? py.xz : aside ? py.zy : py.xy, 1.42);
        }

        // Beds of paler and darker stone, one over another: they dip and bend, and come out of the wall here and there, not in one line from end to end of it.
        half fold = GuPatch(at.xz * 0.05);
        float beds = at.y + dot(at.xz, float2(0.13, 0.08)) + fold * 3.1 + GuPatch(at.xz * 0.31 + 11) * 0.8;
        half bed = GuPatch(float2(beds * 0.23, 0.5)) - 0.5;
        half4 kind = GuRockKind(at);
        half layer = GuPatch(float2(beds * 0.71, 3.5));
        half shown = smoothstep(0.28, 0.62, GuPatch(float2(beds * 0.17 + 40, fold * 4 + (at.x - at.z) * 0.02)));
        // The picture's own cracks and faces tear its edge (0.162: how light the picture is as a whole).
        half dark = smoothstep(-0.14, 0.22, kind.a - layer + 0.22 * (clamp(c.g / 0.162, 0.4, 1.8) - 1)) * shown;
        c.rgb *= (1 + bed * 0.55) * GU_ROCK * kind.rgb * 2 * (1 - GU_BED_DARK * dark);
        half light = dot(c.rgb, half3(0.3, 0.59, 0.11));
        half k = a.z * (0.12 + 2.6 * light);
        sum += half4(c.rgb, 0.16) * k;
        lie += n * (1.35 * k);
        all += k;
    }

    GuFace face;
    face.gleam = 1;
    face.roof = a.y;
    face.albedo = sum.rgb / all;
    face.smooth = sum.a / all;
    face.lie = lie / all;

    // No two places quite alike: the same tile never shows as a tile (nor, on a wall, as a stripe).
    float2 over = at.xz + at.y * float2(0.61, -0.47);
    float broad = GuPatch(over * 0.043) * 0.55 + GuPatch(over * 0.21 + 7) * 0.45;
    face.albedo *= 0.66 + 0.48 * broad;
    half bog = GuBog(at);

    [branch] if (bog > 0.01)
    {
        face.albedo = lerp(face.albedo, GuPeat(at, face.albedo), bog);
        // Wet only at the water's edge: with a shine all over it gave back the sky and the sun, and the black peat looked like pale sand.
        half wet = smoothstep(0.16, 0.02, at.y - _GuPool.w);
        face.smooth = lerp(face.smooth, lerp(0.05, 0.36, wet), bog);
        face.gleam = lerp(1, lerp(0.2, 0.5, wet), bog);
    }

    half2 lair = GuLair(at);

    [branch] if (lair.x + lair.y > 0.004)
    {
        // The wolves have trodden all that grew there into the blue-black soil of the mountain.
        half grain = clamp(dot(face.albedo, half3(0.3, 0.59, 0.11)) / 0.085, 0.3, 1.7);
        face.albedo = lerp(face.albedo, half3(0.0205, 0.0218, 0.0285) * (0.35 + 0.65 * grain), 0.96 * lair.x);
        // Dull: a shine gave back the sky, and the dark soil looked grey from a man's height.
        face.smooth = lerp(face.smooth, 0.05, lair.x) * (1 - lair.y);
        face.gleam = lerp(face.gleam, 0.2, lair.x) * (1 - lair.y);
        // (Not to nothing: looked into from the mouth it was a hole in the picture.)
        face.albedo *= 1 - 0.74 * lair.y;
    }

    return face;
}

// Deep under the pool the bed is not seen through the water: nothing is painted there (1: none of it).
// (Not with the eyes under it: there the water between darkens what there is to be darkened.)
half GuSunk(float3 at)
{
    return _GuPool.z > 0 && _GuUnder.y < 0.5 && distance(at.xz, _GuPool.xy) < 62 ? smoothstep(3.4, 5.2, _GuPool.z - at.y) : 0;
}

// The unbroken face of the land at a place: near by its layers with their bumps, from some 200 m on the picture of the whole mountain. The terrain and
// the squares cut out of it (Soil.shader) both ask here, so that no square is ever told from the land round it. `up`: how the ground lies here,
// `turned`: the same with its bumps.
GuFace GuLandFace(float3 at, float3 away, half3 up, TEXTURE2D(first), TEXTURE2D(second), SAMPLER(take), float2 over, out half3 turned)
{
    float afar = smoothstep(85, 230, length(away));
    GuFace face = (GuFace)0;
    face.gleam = 1;
    turned = up;

    [branch] if (afar < 0.995)
    {
        face = GuNear(at, away, up, SAMPLE_TEXTURE2D_LOD(first, take, over, 0), SAMPLE_TEXTURE2D_LOD(second, take, over, 0));
        // In the rain the water lies over its relief.
        face.lie *= 1 - 0.55 * _GuCover.z;
        turned = normalize(half3(up.x + face.lie.x, up.y, up.z + face.lie.y));
    }

    [branch] if (afar > 0.005)
    {
        half3 lies;
        half3 picture = GuAfar(at, lies);
        face.albedo = lerp(face.albedo, picture, afar);
        turned = normalize(lerp(turned, lies, afar));
        face.smooth *= 1 - afar;
        face.roof *= 1 - afar;
        face.gleam = lerp(face.gleam, 1 - 0.7 * GuBog(at), afar);
    }

    return face;
}

// Rain darkens the ground and stands in its hollows; then the snow over all. `opened`: how much of the ground is dug up here (the snow that lay on it is
// gone); `roof`: how much of a wood's floor it is. Returns how deep the snow lies: how much of the relief under it is not seen.
half GuWeather(float3 at, half3 normal, half opened, half roof, inout half3 albedo, inout half smooth)
{
    [branch] if (_GuCover.z > 0.003)
    {
        albedo *= 1 - 0.38 * _GuCover.z;
        // Water stands only where the land is all but level (full under 2.5 degrees, none beyond 5), in pools with torn edges; a slope is merely wet.
        half pool = smoothstep(0.58, 0.70, GuPatch(at.xz * 0.6) * 0.72 + GuPatch(at.xz * 2.9 + 4) * 0.28) * smoothstep(0.9962, 0.9990, normal.y);
        albedo *= 1 - 0.30 * pool * _GuCover.z;
        // Under the crowns a puddle has little of the sky to mirror: as bright as in the open it looked like old snow.
        smooth = lerp(smooth, (0.28 + 0.50 * pool) * (1 - 0.45 * pool * roof), _GuCover.z * saturate(normal.y * 1.4 - 0.4));
    }

    half spray = GuSpray(at) * (1 - _GuCover.z);
    albedo *= 1 - 0.38 * spray;
    smooth = lerp(smooth, 0.56, 0.85 * spray * saturate(normal.y * 1.4 - 0.4));

    // On a cold clear night all that lies open is grey with rime, by patches.
    half rime = GuRimed(at) * (1 - opened) * saturate(normal.y * 2 - 0.9);

    [branch] if (rime > 0.01)
    {
        albedo = lerp(albedo, GuSnowy(0.78), 0.55 * rime * smoothstep(0.24, 0.72, GuPatch(at.xz * 0.31 + 1.7) * 0.5 + GuPatch(at.xz * 2.3) * 0.5));
    }

    half deep;
    half snow = GuSnowLand(at, normal.y, deep) * (1 - 0.85 * opened);
    albedo = lerp(albedo, GuSnowy(0.865 + 0.055 * deep), snow);
    smooth = lerp(smooth, 0.25, snow);

    return deep * (1 - opened);
}

#endif
