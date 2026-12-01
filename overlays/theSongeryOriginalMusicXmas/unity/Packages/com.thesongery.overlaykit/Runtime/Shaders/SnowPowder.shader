// Powdery snow that drifts off on the breeze and fades: soft puffs, closed-form motion (scrub-safe).
// Two sources (_PowderMode):
//   0 = cap clumps: uv1 = cell, uv2.x = puff index. Each crumbling clump sheds a few puffs, which start with the
//       clump's position/velocity, then drag pulls them into the breeze. They fade out before reaching the pile.
//   1 = explicit (e.g. the crow's takeoff puff): uv1 = start px (y up), uv2 = (start frame, life),
//       uv3 = (vx, vy, gravity scale, drag), uv4 = (size start, size end, opacity, seed).
Shader "OverlayKit/SnowPowder"
{
    Properties { }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "UnityCG.cginc"
            #include "SnowCommon.hlsl"
            #include "SnowCapField.hlsl"
            #include "SnowFalloff.hlsl"

            float _PowderMode;
            float _PowderPerClump;
            float _PowderLifeMin, _PowderLifeMax;
            float _PowderSizeMin, _PowderSizeMax; // end size, px (diameter)
            float _PowderOpacity;
            float _PowderDrag;
            float _PowderFall;    // settling speed in the breeze, px / frame
            float _PowderFadeAbovePile;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 corner : TEXCOORD0;
                float2 a : TEXCOORD1;
                float2 b : TEXCOORD2;
                float4 c : TEXCOORD3;
                float4 d : TEXCOORD4;      // explicit: size start, size end, opacity, seed (not COLOR: that is clamped to 0..1)
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float2 info : TEXCOORD1; // alpha, seed
            };

            v2f Emit(float2 p, float size, float2 corner, float alpha, float seed)
            {
                v2f o;
                float2 q = p + (corner - 0.5) * size;
                o.pos = ToClip(q);
                o.uv = corner;
                o.info = float2(alpha, seed);
                return o;
            }

            v2f vert(appdata v)
            {
                v2f none; none.pos = Offscreen; none.uv = 0; none.info = 0;
                if (_FallFrame >= _FallGone) return none;
                float2 vWind = float2(_FallWind, -_PowderFall);

                if (_PowderMode < 0.5)
                {
                    if (_FallFrame < _CapReleaseFrom) return none;
                    int2 cell = int2(round(v.a));
                    Clump c = MakeClump(cell);
                    if (c.release >= NeverReleased || _FallFrame < c.release) return none;
                    float k = v.b.x;
                    float h0 = Hash21(float2(cell) * 0.73 + k * 7.1 + 3.3);
                    float h1 = Hash21(float2(cell) * 1.91 + k * 3.7 + 9.1);
                    float h2 = Hash21(float2(cell) * 2.57 + k * 5.3 + 1.7);
                    // Shed while the clump crumbles.
                    float ts = lerp(0.15, 0.95, h0) * c.life;
                    float tau = _FallFrame - (c.release + ts);
                    float life = lerp(_PowderLifeMin, _PowderLifeMax, h1);
                    if (tau < 0 || tau >= life) return none;
                    float occ = CellOccupancy(cell);
                    if (occ <= 0) return none;

                    float2 p0 = ClumpPos(c, ts) + (float2(h1, h2) - 0.5) * _CapCell;
                    float2 v0 = ClumpVel(c, ts) * 0.6 + (float2(h2, h0) - 0.5) * 0.4;
                    float2 p = DriftPos(p0, v0, vWind, _PowderDrag, tau);
                    float u = tau / life;
                    float size = lerp(_CapCell * 0.6, lerp(_PowderSizeMin, _PowderSizeMax, h2), sqrt(u));
                    float alpha = _PowderOpacity * occ * smoothstep(0.0, 0.12, u) * (1.0 - smoothstep(0.45, 1.0, u));
                    alpha *= smoothstep(_FallPileTop + 2.0, _FallPileTop + 2.0 + _PowderFadeAbovePile, p.y);
                    if (alpha <= 0.002) return none;
                    return Emit(p, size, v.corner, alpha, h0);
                }
                else
                {
                    float tau = _FallFrame - v.b.x;
                    float life = v.b.y;
                    if (tau < 0 || tau >= life) return none;
                    float2 v0 = v.c.xy;
                    float gScale = v.c.z, drag = v.c.w;
                    float2 p = DriftPos(v.a, v0, vWind, drag, tau) - float2(0, 0.5 * _FallGravity * gScale * tau * tau * exp(-drag * tau));
                    float u = tau / life;
                    float size = lerp(v.d.x, v.d.y, sqrt(u));
                    float alpha = v.d.z * smoothstep(0.0, 0.08, u) * (1.0 - smoothstep(0.35, 1.0, u));
                    if (alpha <= 0.002) return none;
                    return Emit(p, size, v.corner, alpha, v.d.w);
                }
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 d = i.uv * 2.0 - 1.0;
                float r = length(d);
                if (r >= 1.0) return 0;
                float n = ValueNoise2(i.uv * 5.0 + i.info.y * 57.0);
                float a = i.info.x * pow(1.0 - r, 1.6) * (0.65 + 0.35 * n);
                // Flat-lit snow dust: sun from the side, sky from above, a touch of the sparkle colour.
                float3 col = _SnowAlbedo.rgb * (_SnowSunColor.rgb * _SnowSunIntensity * 0.55 + _SnowSkyColor.rgb * _SnowSkyIntensity * 0.9);
                return float4(col * a, a);
            }
            ENDCG
        }
    }
}
