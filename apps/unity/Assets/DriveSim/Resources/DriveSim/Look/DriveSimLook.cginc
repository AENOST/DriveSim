// What the game's own shaders share: procedural noise, rain on the ground, and the lamps of an evening.
// The numbers starting with _DS are set for the whole game by LookDirector.cs. Left alone they are all 0, which means a
// dry, clear day: a shader works without the director too (in the editor's scene view, say).
#ifndef DRIVESIM_LOOK_INCLUDED
#define DRIVESIM_LOOK_INCLUDED

float4 _DSWeather;      // x wet ground, y rain falling, z evening, w 1 = full quality
float4 _DSLamp[16];     // xyz where a street lamp's light sits, w how strong it is here (0 = none)
float4 _DSLampColour;   // rgb, w how many of the sixteen are in use
float4 _DSHeadPos;      // the learner's headlights: xyz, w strength
float4 _DSHeadDir;
float4 _DSMirrorOn;     // x 1 = _DSMirror holds the town mirrored in the road, for the camera drawing now
sampler2D _DSMirror;
float4 _DSGrass;       // x 1 = real blades stand on the ground (TownGrass), y how far the thick of them reaches

// ---- noise. Cells repeat after 512, so the hash stays exact far from the middle of town.
float DSHash(float2 c)
{
    c -= 512.0 * floor(c / 512.0);
    float3 p = frac(c.xyx * 0.1031); p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

// Smooth noise: x the value 0..1, yz how it slopes.
float3 DSNoise(float2 p)
{
    float2 i = floor(p), f = p - i, u = f * f * (3.0 - 2.0 * f), du = 6.0 * f * (1.0 - f);
    float a = DSHash(i), b = DSHash(i + float2(1, 0)), c = DSHash(i + float2(0, 1)), d = DSHash(i + float2(1, 1));
    float k = a - b - c + d;
    return float3(a + (b - a) * u.x + (c - a) * u.y + k * u.x * u.y, du * (float2(b - a, c - a) + k * u.yx));
}

float DSNoise3(float3 p)
{
    float z = floor(p.z), f = p.z - z; f = f * f * (3.0 - 2.0 * f);
    return lerp(DSNoise(p.xy + z * float2(37, 17)).x, DSNoise(p.xy + (z + 1.0) * float2(37, 17)).x, f);
}

// 1 where a pattern of this many cells a metre is big enough to see, 0 where it would only flicker.
float DSSeen(float2 p) { float2 w = fwidth(p); return saturate(1.4 - 1.6 * max(w.x, w.y)); }

// ---- the meadow's own colours, for the ground and for the blades that stand on it.
// No lawn goes on for a kilometre: fields of their own colour, dry and lush patches.
float3 DSMeadow(float3 c, float2 xz)
{
    float field = DSNoise(xz * 0.013 + 4.0).x, patch = DSNoise(xz * 0.06).x * 0.6 + DSNoise(xz * 0.19 + 9.0).x * 0.4;
    float straw = smoothstep(0.42, 0.72, field * 0.65 + patch * 0.35);
    float3 m = c * lerp(float3(0.74, 0.70, 0.78), float3(1.10, 0.92, 1.05), saturate(patch * 1.6 - 0.3));
    return lerp(m, dot(m, float3(0.35, 0.5, 0.15)) * float3(1.42, 1.24, 0.66), straw * 0.75);
}

// ---- rain on the ground
// How much water stands here, 0..1. Puddles lie in the same places every time.
float DSPuddle(float2 xz, float wet)
{
    float n = DSNoise(xz * 0.23).x * 0.60 + DSNoise(xz * 0.71 + 31.7).x * 0.29 + DSNoise(xz * 2.3 + 7.1).x * 0.11;
    float level = lerp(0.95, 0.575, wet);
    return smoothstep(level, level + 0.07, n);
}

// Rings from the drops that land now: how the water slopes.
float2 DSRipples(float2 xz, float t)
{
    float2 slope = 0;
    [unroll] for (int k = 0; k < 2; k++)
    {
        float2 p = xz * (k == 0 ? 3.1 : 4.7) + k * 19.3, cell = floor(p);
        float h = DSHash(cell + k * 57.0), age = frac(t * (1.1 + 0.5 * h) + h * 7.0);
        float2 at = 0.3 + 0.4 * float2(DSHash(cell + 11.0), DSHash(cell + 23.0)), d = p - cell - at;
        float r = length(d) + 1e-4, ring = (r - age * 0.42) * 34.0;
        slope += d / r * sin(ring) * exp(-ring * ring * 0.09) * (1.0 - age) * saturate((0.5 - max(abs(p.x - cell.x - 0.5), abs(p.y - cell.y - 0.5))) * 8.0);
    }
    return slope;
}

// The net of light on the bottom of shallow, moving water: where its waves gather the light.
float DSCaustic(float2 xz, float t)
{
    float2 p = frac(xz * 0.55) * 6.2831853 - 250.0, i = p; float c = 1.0;
    [unroll] for (int n = 1; n <= 4; n++)
    {
        float s = t * (1.0 - 3.5 / n);
        i = p + float2(cos(s - i.x) + sin(s + i.y), sin(s - i.y) + cos(s + i.x));
        c += 1.0 / length(p / (float2(sin(i.x + s), cos(i.y + s)) / 0.005));
    }
    c = 1.17 - pow(abs(c / 4.0), 1.4);
    return saturate(pow(abs(c), 8.0));
}

// ---- the lamps of an evening. Worked out here, not by Unity: a real lamp would draw every house around it once more.
float3 DSStreetLight(float3 wp, float3 n)
{
    float sum = 0;
    int count = (int)_DSLampColour.w;
    [loop] for (int i = 0; i < 16; i++)
    {
        if (i >= count) break;
        float3 v = _DSLamp[i].xyz - wp; float d2 = dot(v, v), edge = saturate(1.0 - d2 * d2 / 160000.0);   // gone at 20 m
        float3 l = v * rsqrt(d2 + 1e-3);
        sum += _DSLamp[i].w * edge * edge * saturate(dot(n, l) * 0.8 + 0.2) * saturate(l.y * 1.5 + 0.25) * 22.0 / (d2 + 6.0);
    }
    return sum * _DSLampColour.rgb;
}

// Dipped headlights: a wide low cone that stops at the height of the lamps.
float DSHeadBeam(float3 wp, out float3 l)
{
    float3 v = wp - _DSHeadPos.xyz; float d = length(v) + 1e-3; l = -v / d;
    float ahead = dot(v, _DSHeadDir.xyz) / d, up = v.y / d;
    return _DSHeadPos.w * smoothstep(0.80, 0.985, ahead) * (1.0 - smoothstep(-0.02, 0.03, up)) / (1.0 + d * d / 260.0) * saturate(1.0 - d / 70.0);
}

float3 DSEvening(float3 wp, float3 n)
{
    float3 l; float beam = DSHeadBeam(wp, l);
    return DSStreetLight(wp, n) + float3(2.5, 2.35, 2.1) * beam * (0.30 + 0.70 * saturate(dot(n, l)));
}

// The town mirrored in the road, at this place on the screen. blur 0 = still water, 1 = wet asphalt: rough, so the light
// smears, and mostly up and down.
float3 DSMirrored(float2 uv, float2 push, float blur)
{
    uv += push;
    float lod = blur * 4.0, reach = blur * 0.045;
    float3 c = tex2Dlod(_DSMirror, float4(uv, 0, lod)).rgb * 0.4;
    c += tex2Dlod(_DSMirror, float4(uv + float2(0, reach), 0, lod)).rgb * 0.2 + tex2Dlod(_DSMirror, float4(uv - float2(0, reach), 0, lod)).rgb * 0.2;
    c += tex2Dlod(_DSMirror, float4(uv + float2(0, 2.0 * reach), 0, lod)).rgb * 0.1 + tex2Dlod(_DSMirror, float4(uv - float2(0, 2.0 * reach), 0, lod)).rgb * 0.1;
    return c;
}
#endif
