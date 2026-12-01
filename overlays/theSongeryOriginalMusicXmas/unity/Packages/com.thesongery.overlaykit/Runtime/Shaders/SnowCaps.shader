// Snow caps on the letters, generated from LetterMaps (no simulation). Driven by the SnowCaps component.
// The cap shape and shading live in SnowCapField.hlsl (shared with the falling clumps).
// In the outro each cell of the cap stops drawing here on its release frame, exactly when its clump starts falling.
// Output is premultiplied (One, OneMinusSrcAlpha), like everything else in an overlay layer.
Shader "OverlayKit/SnowCaps"
{
    Properties { }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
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

            float4 _CapRect; // pixel rect the quad covers: x0, y0, x1, y1 (y up, row 0 = bottom)

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 px : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.px = lerp(_CapRect.xy, _CapRect.zw, v.uv);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                int2 p = int2(floor(i.px));
                if (_CapFrame >= _CapReleaseFrom && _CapFrame >= CellRelease(CellOf(p))) return 0;
                return CapShade(p);
            }
            ENDCG
        }
    }
}
