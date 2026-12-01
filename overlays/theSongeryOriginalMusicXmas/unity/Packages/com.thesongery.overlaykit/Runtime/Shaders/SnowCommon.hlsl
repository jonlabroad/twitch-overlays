// Shared helpers for the snow shaders: deterministic hashes/noise, LetterMaps decoding, SnowLook lighting.
#ifndef OVERLAYKIT_SNOW_COMMON
#define OVERLAYKIT_SNOW_COMMON

// ------------------------------------------------------------------ hashes / noise (deterministic, seedable)

float Hash11(float p)
{
    p = frac(p * 0.1031);
    p *= p + 33.33;
    p *= p + p;
    return frac(p);
}

float Hash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float2 Hash22(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy);
}

// Smooth 1D value noise, 0..1.
float ValueNoise1(float x)
{
    float i = floor(x), f = frac(x);
    float u = f * f * (3.0 - 2.0 * f);
    return lerp(Hash11(i), Hash11(i + 1.0), u);
}

// Smooth 2D value noise, 0..1.
float ValueNoise2(float2 p)
{
    float2 i = floor(p), f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// ------------------------------------------------------------------ LetterMaps (see LetterMaps.cs for the encoding)

Texture2D<float4> _LetterTimes;
Texture2D<float4> _LetterInfo;
Texture2D<float4> _LetterSurface;
float4 _LetterTexel; // 1/w, 1/h, w, h

float4 LetterLoad(Texture2D<float4> t, int2 c)
{
    if (c.x < 0 || c.y < 0 || c.x >= (int)_LetterTexel.z || c.y >= (int)_LetterTexel.w) return 0;
    return t.Load(int3(c, 0));
}

int ToByte(float v) { return (int)round(v * 255.0); }
float DecodeSigned(int b) { return b == 0 ? 0.0 : ((b - 1) / 254.0) * 2.0 - 1.0; }
int DecodeFrame(float hi, float lo) { return ToByte(hi) * 256 + ToByte(lo) - 1; }

// ------------------------------------------------------------------ SnowLook (set by SnowLook.Apply)

float  _SnowIntensity;
float4 _SnowAlbedo;
float4 _SnowLightDir;
float4 _SnowSunColor;
float  _SnowSunIntensity;
float4 _SnowSkyColor;
float  _SnowSkyIntensity;
float  _SnowWrap;
float  _SnowContactShadow;
float4 _SnowShadowTint;
float4 _SnowRimColor;
float  _SnowRimStrength;
float  _SnowRimPower;
float  _SnowLumpiness;
float  _SnowEdgeJitter;
float  _SnowSparkleDensity;
float  _SnowSparkleIntensity;
float4 _SnowSparkleColor;
float  _SnowSparkleCell;
float  _SnowSparkleTwinkle;

// Lit snow colour (not premultiplied).
//   n          normal, y up, z toward the camera
//   thickness  0 at the silhouette .. 1 deep inside (drives translucency at thin edges)
//   contact    0 where the snow touches what it rests on .. 1 away from it (drives the contact shadow)
//   pixel      pixel position (for sparkle cells), frame (for twinkle), seed
float3 ShadeSnow(float3 n, float thickness, float contact, float2 pixel, float frame, float seed)
{
    float I = _SnowIntensity;
    float3 L = normalize(_SnowLightDir.xyz);
    float ndl = dot(n, L);
    float wrap = saturate((ndl + _SnowWrap) / (1.0 + _SnowWrap));
    // Sky fill never drops below 40%: snow bounces light into its own undersides, they're blue, never black.
    float sky = 0.4 + 0.6 * saturate(0.5 + 0.5 * n.y);

    float3 light = _SnowSunColor.rgb * _SnowSunIntensity * wrap + _SnowSkyColor.rgb * _SnowSkyIntensity * sky;
    float3 col = _SnowAlbedo.rgb * light;

    // Contact shadow: blue-tinted occlusion where the snow meets its support.
    float occl = (1.0 - smoothstep(0.0, 0.45, contact)) * saturate(_SnowContactShadow * I);
    col *= lerp(1.0.xxx, _SnowShadowTint.rgb, occl);

    // Translucency at thin edges, stronger on the side facing away from the light.
    float rim = pow(saturate(1.0 - thickness), _SnowRimPower) * _SnowRimStrength * I;
    col += _SnowRimColor.rgb * rim * (0.6 + 0.4 * saturate(-ndl + 0.5));

    // Sparkle: one candidate glint per cell, lit only where the surface faces the light, twinkling per frame.
    float cellSize = max(1.0, _SnowSparkleCell);
    float2 cell = floor(pixel / cellSize);
    float pick = Hash21(cell + seed * 17.0);
    float density = saturate(_SnowSparkleDensity * I);
    if (pick > 1.0 - density)
    {
        float2 at = (cell + 0.15 + 0.7 * Hash22(cell + seed * 3.1)) * cellSize;
        float d = length(pixel + 0.5 - at);
        float glint = saturate(1.0 - d / 1.25);
        float phase = Hash21(cell * 1.7 + seed) * 6.2831853;
        float tw = pow(saturate(sin(frame * _SnowSparkleTwinkle + phase)), 6.0);
        float facing = pow(saturate(dot(n, normalize(L + float3(0, 0, 1)))), 6.0);
        col += _SnowSparkleColor.rgb * (_SnowSparkleIntensity * I) * glint * tw * facing;
    }
    return col;
}

#endif
