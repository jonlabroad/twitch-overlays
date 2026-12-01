// Outro: each cell of a snow cap falls as a clump when the stroke under it unwrites, spinning a little and
// crumbling away (to the powder drawn by OverlayKit/SnowPowder) before it reaches the pile.
// One quad per cell (uv0 = corner, uv1 = cell index). The clump draws exactly the cap pixels of its cell
// (SnowCapField at the hold frame), so the handoff from the caps is seamless.
Shader "OverlayKit/SnowClumps"
{
    Properties { }
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" "IgnoreProjector"="True" }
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

            struct appdata { float4 vertex : POSITION; float2 corner : TEXCOORD0; float2 cell : TEXCOORD1; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 local : TEXCOORD0;               // px offset from the cell centre, unrotated
                nointerpolation float4 info : TEXCOORD1; // cell.xy, crumble 0..1, seed
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.local = 0; o.info = 0; o.pos = Offscreen;
                int2 cell = int2(round(v.cell));
                if (_FallFrame >= _FallGone || _FallFrame < _CapReleaseFrom) return o;
                Clump c = MakeClump(cell);
                float t = _FallFrame - c.release;
                if (t < 0 || t >= c.life || c.release >= NeverReleased) return o;
                if (CellOccupancy(cell) <= 0) return o;

                float cs = max(1.0, _CapCell) + 2.0; // 1 px margin for antialiased edges
                float2 local = (v.corner - 0.5) * cs;
                float2 p = ClumpPos(c, t) + Rotate(local, c.spin * t);
                o.pos = ToClip(p);
                o.local = local;
                o.info = float4(cell, t / max(1.0, c.life), c.seed);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                int2 cell = int2(i.info.xy);
                float2 centre = CellCenter(cell);
                int2 q = int2(floor(centre + i.local));
                if (any(CellOf(q) != cell)) return 0;
                float4 col = CapShade(q);
                // Crumble: pixels drop out in noisy order as the clump ages, the rest fade.
                float crumble = i.info.z;
                float n = ValueNoise2(float2(q) * 0.7 + i.info.w * 31.0);
                float keep = smoothstep(crumble - 0.15, crumble + 0.05, n) * (1.0 - smoothstep(0.75, 1.0, crumble));
                return col * keep;
            }
            ENDCG
        }
    }
}
