// The year of a tree's leaves on the bare mountain: Core's Climate.Leaves told over again for the shaders, by the numbers
// Scripts/World/Mountain/Seasons tells them. A tree's own number (when its turn comes, which of the autumn's tones it takes)
// comes of its size, the one thing that the trees near by and the squares of the far woods both know of it; it is rounded to
// 1/255, because the far squares keep it in a corner's alpha. Where there is no year (the old world: _GuYear.w is nought)
// every leaf stays as its picture has it.
#ifndef GU_LEAVES_INCLUDED
#define GU_LEAVES_INCLUDED

#ifndef GU_YEAR_TOLD
#define GU_YEAR_TOLD
// The day of the year (0-40, with its hours), how high the grass stands, how much fallen leaf lies, 1 where there is a year at all (Seasons).
float4 _GuYear;
#endif
// By a tree's way through the year (Climate.Leafy): from which day to which it opens, from which to which it turns; from which to which it
// drops them, how many stay on it, how far they turn.
float4 _GuLeafOpens[12];
float4 _GuLeafFalls[12];
// What a broad leaf's picture is multiplied by in full summer; how light the evergreens are now.
half4 _GuLeafHue;

#define GU_MAPLE 0
#define GU_BROAD 1
#define GU_WILLOW 2
#define GU_PLUM 3
#define GU_BAMBOO 6
// The plum's blossom, out on the bare wood before its leaves.
#define GU_BLOSSOM 11

struct GuLeafing
{
    // The share of its leaves it has; how far they have turned (0 green, 0.45 gold, 0.7 orange, 1 red); how fresh they are (1 as they open).
    half leaves;
    half turned;
    half fresh;
};

float GuRamp(float from, float to, float at)
{
    return saturate((at - from) / max(0.001, to - from));
}

// By its size, as Core's Climate.NumberOf has it.
float GuTreeNumber()
{
    float4x4 place = GetObjectToWorldMatrix();

    return round(frac(length(float3(place._m00, place._m10, place._m20)) * 97.31) * 255) / 255;
}

// `high`: metres above the sea. Spring climbs the slopes and autumn comes down them, a day for every 300 m.
GuLeafing GuLeaves(int kind, float high, float number)
{
    GuLeafing of;
    of.leaves = 1;
    of.turned = 0;
    of.fresh = 0;
    float4 opens = _GuLeafOpens[kind];
    float4 falls = _GuLeafFalls[kind];

    if (falls.z < 1)
    {
        float d = _GuYear.x;
        float own = (number - 0.5) * 3, higher = (high - 770) / 300;
        float late = d - own - higher, early = d - own + higher;
        // What is left of this year's leaves, and those of the next.
        float left = d > 12 ? 1 - GuRamp(falls.x, falls.y, early) : GuRamp(opens.x, opens.y, late) * (kind == GU_BLOSSOM ? 1 - GuRamp(falls.x, falls.y, late) : 1);
        float next = d > 30 ? GuRamp(opens.x, opens.y, late - 40) : 0;
        of.leaves = max(falls.z, max(left, next));
        float most = kind == GU_BROAD && frac(number * 5) < 0.2 ? 0.6 : kind == GU_MAPLE ? 0.45 + 0.55 * frac(number * 7.3) : falls.w;
        of.turned = d <= 12 || next > left ? 0 : most * GuRamp(opens.z, opens.w, early);
        of.fresh = d > 30 ? step(left, next) : 1 - GuRamp(opens.y + 3, opens.y + 9, late);

        if (kind == GU_MAPLE && d >= 8)
        {
            // In the middle of summer one maple in twenty-five is red already.
            of.turned = max(of.turned, frac(number * 13.7) < 0.04 ? 0.55 : 0.25 * frac(number * 5.1) * GuRamp(8, 14, d));
        }
    }

    return of;
}

// Of a crown without its leaves: how many of its cards go (boughs seen from afar, sprays seen from near by), and from what depth of the painted wood on a twig is drawn on those that stay.
#define GU_BARE_BOUGHS 0.76
#define GU_BARE_SPRAYS 0.50
#define GU_TWIG_BOUGHS 0.50
#define GU_TWIG_SPRAYS 0.40

// Which card of its crown this is, 0-1: the place across the sheet has the card's number in whole twos on top of it (Forest.MeshOf). Nought where no number was told.
float GuCard(inout float2 uv)
{
    float n = max(0, floor(uv.x * 0.5));
    uv.x -= n > 0 ? n * 2 + 0.5 : 0;

    return frac(n * 0.6180340);
}

// A crown in leaf hides what is behind it, a bare one does not. Its cards lie thirty deep: with the twigs of all of them it was a grey ball again,
// and dear. Most of them go with the last of the leaves, each by its own number; what is left lets half of the sky through.
bool GuThinned(float card, half boughs, half bare)
{
    return card > 0 && card < (boughs > 0.5 ? GU_BARE_BOUGHS : GU_BARE_SPRAYS) * saturate((bare - 0.4) * 1.8);
}

// The autumn's tone of a tree, by the brightness of its green leaf (linear): a maple goes from gold through orange to red, each of the other
// broad trees has one of five (birch, hornbeam, oak, rowan, alder), a willow is yellow, a plum red-brown.
half3 GuAutumn(int kind, float number, half turned)
{
    half3 tone = half3(2.20, 1.25, 0.25);

    if (kind == GU_MAPLE)
    {
        tone = lerp(half3(2.30, 1.28, 0.09), half3(2.46, 0.86, 0.075), smoothstep(0.30, 0.62, turned));
        tone = lerp(tone, half3(2.20, 0.24, 0.05), smoothstep(0.62, 1.0, turned));
    }
    else if (kind == GU_BROAD)
    {
        float pick = frac(number * 31.7);
        tone = pick < 0.26 ? half3(3.53, 2.25, 0.34) : pick < 0.54 ? half3(3.04, 1.71, 0.31) : pick < 0.76 ? half3(2.12, 0.97, 0.29) : pick < 0.86 ? half3(3.11, 1.01, 0.25) : half3(1.48, 1.53, 0.34);
    }
    else if (kind == GU_WILLOW)
    {
        tone = half3(1.78, 1.29, 0.18);
    }
    else if (kind == GU_PLUM)
    {
        tone = half3(1.97, 0.81, 0.21);
    }

    return tone;
}

// The evergreens stand darker in winter; bamboo fades then to a dry yellowish green.
half3 GuEvergreen(int kind)
{
    half cold = _GuYear.x > 20 ? saturate((_GuYear.x - 27) / 4) : saturate((4 - _GuYear.x) / 4);

    return _GuLeafHue.w * lerp(half3(1, 1, 1), half3(1.15, 0.95, 0.90), kind == GU_BAMBOO ? cold : 0);
}

// The hue of a leaf: what it is multiplied by (rgb), and how much of its own colour is let go for its mere brightness first (a).
half4 GuLeafHueOf(int kind, float number, GuLeafing of)
{
    if (_GuLeafFalls[kind].z >= 1)
    {
        return half4(GuEvergreen(kind), 0);
    }

    if (kind == GU_BLOSSOM)
    {
        return half4(1, 1, 1, 0);
    }

    half3 summer = kind == GU_WILLOW ? lerp(half3(1, 1, 1), _GuLeafHue.rgb, 0.5) : _GuLeafHue.rgb;
    half3 spring = kind == GU_MAPLE ? half3(1.43, 1.94, 0.23) : kind == GU_WILLOW ? half3(1.09, 1.46, 0.19) : half3(1.34, 1.95, 0.26);
    half went = smoothstep(0.10, 0.40, of.turned);
    // What still hangs when the fall is over is dry and brown, whatever it was.
    half3 autumn = lerp(half3(1.75, 0.98, 0.46), GuAutumn(kind, number, of.turned), smoothstep(0.03, 0.14, of.leaves));

    return lerp(half4(lerp(summer, spring, of.fresh), of.fresh), half4(autumn, 1), went);
}

// What a bare crown's small twigs look like all together, where they are only painted.
half3 GuTwigs(int kind)
{
    return kind == GU_MAPLE ? half3(0.234, 0.185, 0.147) : kind == GU_WILLOW ? half3(0.168, 0.136, 0.066) : kind == GU_PLUM || kind == GU_BLOSSOM ? half3(0.083, 0.055, 0.064) : half3(0.167, 0.135, 0.111);
}

#endif
