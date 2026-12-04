// Snow pile along the bottom: a 3D heightfield mesh (SnowPile component), lit with the shared SnowLook.
// Vertex colour: a = coverage (thin snow fades out, so the bare ground plane never shows),
//                r = height fraction (low areas/dips get the blue contact shadow).
// Depth-tested (ZWrite On) so the front of the drift hides what's behind it, and future objects (presents, a tree)
// sink into it. Output is premultiplied, like everything else in an overlay layer.
// The melting snow stays opaque (only its thin fringe fades), so the buried part of a prop (the gifts) never ghosts
// through the drift in front of it. No stencil tricks: the editor's renderer doesn't clear the stencil between
// frames, which left holes where a gift had been.
Shader "OverlayKit/SnowPile"
{
    Properties { }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite On
        ZTest LEqual
        Cull Back
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "UnityCG.cginc"
            #include "SnowCommon.hlsl"

            float _PileFrame;
            float _PileSeed;
            float _PileWet;      // 0 dry .. 1 wet (melting)
            float _PileOpacity;
            float _PilePPU;      // pixels per world unit, for pixel-stable noise/sparkle
            float _PileRelief;
            float _PileExposure;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float3 wn : TEXCOORD0; float3 wp : TEXCOORD1; float4 color : COLOR; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float a = saturate(i.color.a) * _PileOpacity;
                clip(a - 0.002);

                // World normal -> view space for an ortho camera looking down +z: z toward the camera is -z world.
                float3 n = normalize(i.wn);
                n.z = -n.z;

                // Small lumps: perturb the normal with the gradient of a pixel-space noise.
                float2 pix = i.wp.xy * _PilePPU;
                float2 q = pix * 0.3 + _PileSeed * 3.7;
                float e = 0.5;
                float gx = ValueNoise2(q + float2(e, 0)) - ValueNoise2(q - float2(e, 0));
                float gy = ValueNoise2(q + float2(0, e)) - ValueNoise2(q - float2(0, e));
                float bump = _SnowLumpiness * _SnowIntensity * 0.22 * (1.0 - 0.7 * _PileWet);
                n = normalize(n + float3(-gx, -gy, 0) * bump);

                // Thin fringe (fading out) gets no translucency glow.
                float thickness = max(saturate(n.z * 1.2), 1.0 - saturate(i.color.a));
                float3 col = ShadeSnow(n, thickness, i.color.r, pix, _PileFrame, _PileSeed) * _PileExposure;

                // Relief: a low grazing light from the upper left brings out the drifts' shape, since the main
                // light mostly faces the camera and lights every front slope the same.
                float graze = saturate(dot(n, normalize(float3(-0.75, 0.6, 0.12))));
                col *= lerp(1.0, lerp(0.72, 1.08, graze), _PileRelief);

                // Melting: darker, bluer, glossy.
                float3 L = normalize(_SnowLightDir.xyz);
                float3 h = normalize(L + float3(0, 0, 1));
                float spec = pow(saturate(dot(n, h)), lerp(24.0, 90.0, _PileWet)) * _PileWet * 1.1;
                col = lerp(col, col * float3(0.78, 0.85, 0.96), _PileWet * 0.8) + spec;
                return float4(col * a, a);
            }
            ENDCG
        }
    }
}
