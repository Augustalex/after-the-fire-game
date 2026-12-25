#ifndef AFTER_THE_FIRE_GROWTH
#define AFTER_THE_FIRE_GROWTH

// How far ash and grass have spread over the islands that burned. Growth.cs paints the map: red is ash, green is grass.
// Everything is zero where nothing has grown, so other ground that uses the same material looks like it always has.

TEXTURE2D(_GrowthMap);
SAMPLER(sampler_GrowthMap);
TEXTURE2D(_GrowthAsh);
TEXTURE2D(_GrowthGrass);
SAMPLER(sampler_GrowthGrass);

// The corner of the map in the world, and one divided by its size.
float4 _GrowthArea;

float GrowthHash(float2 p)
{
    p = frac(p * float2(.1031, .1030));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}

float GrowthNoise(float2 p)
{
    const float2 i = floor(p);
    float2 f = p - i;
    f *= f * (3 - 2 * f);
    return lerp(lerp(GrowthHash(i), GrowthHash(i + float2(1, 0)), f.x),
                lerp(GrowthHash(i + float2(0, 1)), GrowthHash(i + 1), f.x), f.y);
}

/// Turns the soft edge in the map into a ragged one.
float GrowthEdge(float amount, float noise)
{
    return smoothstep(.44, .56, amount + (noise - .5) * 1.7 * amount * (1 - amount) * 2);
}

void Growth_float(float4 Burning, float2 UV, float3 World, out float4 Out)
{
    Out = Burning;
#ifndef SHADERGRAPH_PREVIEW
    const float2 spot = (World.xz - _GrowthArea.xy) * _GrowthArea.zw;
    if (_GrowthArea.z == 0 || any(spot != saturate(spot))) return;

    const float2 amount = SAMPLE_TEXTURE2D_LOD(_GrowthMap, sampler_GrowthMap, spot, 0).rg;
    const float noise = GrowthNoise(World.xz * .9) * .6 + GrowthNoise(World.xz * 2.7 + World.y) * .4;
    const float ash = GrowthEdge(amount.r, noise);
    const float grass = GrowthEdge(amount.g, noise);

    // Newly grown grass is bright for a moment.
    Out.rgb = lerp(Out.rgb, SAMPLE_TEXTURE2D(_GrowthAsh, sampler_GrowthGrass, UV).rgb, ash);
    Out.rgb = lerp(Out.rgb, SAMPLE_TEXTURE2D(_GrowthGrass, sampler_GrowthGrass, UV).rgb, grass);
    Out.rgb += float3(.42, .5, .08) * grass * saturate(1 - amount.g) * 1.6;
#endif
}

void Growth_half(half4 Burning, half2 UV, float3 World, out half4 Out)
{
    float4 result;
    Growth_float(Burning, UV, World, result);
    Out = result;
}

#endif
