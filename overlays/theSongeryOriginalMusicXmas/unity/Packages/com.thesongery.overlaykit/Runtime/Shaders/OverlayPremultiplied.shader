// Premultiplied-alpha unlit shader for everything that ends up in an overlay layer.
//
// Why: blending ordinary (straight) alpha onto a transparent render target corrupts the alpha channel
// (dark fringes, wrong opacity). Premultiplied "over" (One, OneMinusSrcAlpha) gives exact color AND alpha,
// which the exporter un-premultiplies into straight-alpha PNGs.
//
// Works with particles (vertex color), meshes and sprites/quads. Plain CG + UnityCG so it runs on URP
// (as an SRPDefaultUnlit pass) and on the Built-in pipeline.
Shader "OverlayKit/Premultiplied"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [Toggle] _SourcePremultiplied ("Texture is already premultiplied", Float) = 0
        [Toggle] _Additive ("Additive (adds light, no coverage)", Float) = 0
        _Opacity ("Opacity", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _Color;
            float _SourcePremultiplied;
            float _Additive;
            float _Opacity;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float4 t = tex2D(_MainTex, i.uv);
                if (_SourcePremultiplied < 0.5) t.rgb *= t.a;
                float k = i.color.a * _Opacity;
                float4 c = float4(t.rgb * i.color.rgb * k, t.a * k);
                if (_Additive > 0.5) c.a = 0;
                return c;
            }
            ENDCG
        }
    }
}
