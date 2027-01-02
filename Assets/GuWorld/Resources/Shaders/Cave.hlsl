// The light inside a cave (Core/Gen/Caves, Shine): a box of dots, in each the colour of what glows there (the root of a quarter of it)
// and how much of the day comes so far. Out of doors the day's share is one.
#ifndef GU_CAVE
#define GU_CAVE

TEXTURE3D(_CaveLight);
SAMPLER(sampler_CaveLight);
// The open sky's light as it is out of doors now (within, the scene's own ambient is turned down): told by Scripts/World/Mountain/Hollows.
float4 _GuCaveSky;

// rgb: the glow; a: the day's share.
half4 GuCave(float3 at, float3 from, float3 size)
{
    half4 lit = SAMPLE_TEXTURE3D_LOD(_CaveLight, sampler_CaveLight, saturate((at - from) * size), 0);

    return half4(lit.rgb * lit.rgb * 4, lit.a);
}

// Far down a cave everything goes into the dark, and a little into the glow's own colour.
half3 GuCaveAir(half3 colour, half4 lit, float far, half fog)
{
    half3 deep = lerp(lit.rgb * 0.05 + half3(0.0015, 0.002, 0.003), colour, exp(-far * 0.011));

    return lerp(deep, GuMisted(colour, fog), lit.a);
}

#endif
