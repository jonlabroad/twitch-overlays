// Closed-form motion of snow falling off the letters (outro): clumps and the powder they crumble into.
// Everything is a function of the frame, so scrubbing and partial renders match full renders.
// Pixel space: y up (row 0 = bottom), like the cap field. Needs SnowCommon.hlsl + SnowCapField.hlsl.
#ifndef OVERLAYKIT_SNOW_FALLOFF
#define OVERLAYKIT_SNOW_FALLOFF

float _FallFrame;       // current frame
float _FallGravity;     // px / frame^2
float _FallSpread;      // max sideways speed, px / frame
float _FallPop;         // max upward kick, px / frame
float _FallSpin;        // max spin, radians / frame
float _FallDissolveMin; // frames a clump lasts before it has crumbled to powder
float _FallDissolveMax;
float _FallWind;        // breeze, px / frame (+ = right)
float _FallPileTop;     // y (px, y up) the falling snow must be gone above
float _FallGone;        // nothing is visible from this frame on (the frame the player leaves up)
float _FallPPU;         // pixels per world unit

struct Clump
{
    float release;  // frame it starts to fall
    float2 start;   // centre at release, px
    float2 vel0;    // px / frame
    float spin;     // radians / frame
    float life;     // frames until fully crumbled
    float seed;
};

Clump MakeClump(int2 cell)
{
    Clump c;
    c.seed = Hash21(float2(cell) * 1.37 + _CapSeed * 11.0);
    c.release = CellRelease(cell);
    c.start = CellCenter(cell);
    float h1 = Hash21(float2(cell) + 17.3), h2 = Hash21(float2(cell) + 41.9), h3 = Hash21(float2(cell) + 73.1);
    c.vel0 = float2((h1 * 2.0 - 1.0) * _FallSpread + _FallWind * 0.3, _FallPop * h2);
    c.spin = (h3 * 2.0 - 1.0) * _FallSpin;
    // Must have crumbled away before reaching the pile: time to fall to 12 px above its top.
    float drop = max(0.0, c.start.y - (_FallPileTop + 12.0));
    float tHit = (c.vel0.y + sqrt(c.vel0.y * c.vel0.y + 2.0 * _FallGravity * drop)) / max(1e-4, _FallGravity);
    c.life = min(lerp(_FallDissolveMin, _FallDissolveMax, c.seed), 0.9 * tHit);
    return c;
}

float2 ClumpPos(Clump c, float t)
{
    return c.start + float2(c.vel0.x * t + 0.004 * _FallWind * t * t, c.vel0.y * t - 0.5 * _FallGravity * t * t);
}

float2 ClumpVel(Clump c, float t)
{
    return float2(c.vel0.x + 0.008 * _FallWind * t, c.vel0.y - _FallGravity * t);
}

float2 Rotate(float2 v, float a)
{
    float s = sin(a), co = cos(a);
    return float2(co * v.x - s * v.y, s * v.x + co * v.y);
}

// Powder: starts at p0 with velocity v0, then drag pulls it toward the breeze (drifting slowly down).
float2 DriftPos(float2 p0, float2 v0, float2 vWind, float drag, float tau)
{
    float k = max(1e-3, drag);
    return p0 + vWind * tau + (v0 - vWind) * (1.0 - exp(-k * tau)) / k;
}

float4 ToClip(float2 px)
{
    return UnityObjectToClipPos(float4(px / _FallPPU, 0, 1));
}

static const float4 Offscreen = float4(2, 2, 2, 1);

#endif
