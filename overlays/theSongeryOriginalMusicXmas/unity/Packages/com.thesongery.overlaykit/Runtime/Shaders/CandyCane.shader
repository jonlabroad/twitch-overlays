// Candy canes (CandyCaneCluster): helical red/white stripes with pinstripes, glossy hard-candy highlight, lit with the
// shared SnowLook so they match the snow. Mesh is in Ground space (y = up out of the ground), so:
//   - anything below the ground plane, or below the snow surface where the cane comes out, is clipped (a sinking
//     cane never pokes out under the pile, or shows through it while the melting pile is translucent);
//   - the cane darkens (blue contact shadow) just above the snow surface it comes out of.
// uv0 = (arc length px, angle 0..1 around the tube), uv1 = (snow height px at the cane, cane index).
// Opaque but drawn before the pile (Queue Transparent-10) so the pile's soft edges blend over it.
// Output is premultiplied, like everything else in an overlay layer.
Shader "OverlayKit/CandyCane"
{
    Properties { }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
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

            float  _CaneFrame;
            float  _CanePPU;
            float4 _CaneRed;
            float4 _CaneWhite;
            float4 _CaneStripe; // pitch px, band width, pin width, pin offset (fractions of a turn)
            float4 _CaneShine;  // specular, gloss power, sheen, twist (+1/-1)
            float4 _CaneMisc;   // contact px, exposure

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wn : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float2 info : TEXCOORD2;  // snow px, cane index
                float groundPx : TEXCOORD3; // height above the ground plane, px
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.info = v.uv1;
                o.groundPx = v.vertex.y * _CanePPU;
                return o;
            }

            // 1 inside a stripe of half-width hw centred on d = 0 (d = distance in turns), anti-aliased over aa.
            float Stripe(float d, float hw, float aa) { return 1.0 - smoothstep(hw - aa, hw + aa, d); }

            float4 frag(v2f i) : SV_Target
            {
                // Nothing under the ground or under the snow surface where the cane comes out (it's inside the snow).
                // Depth alone isn't enough: the melting pile is slightly translucent and would show a ghost cane.
                clip(i.groundPx);
                clip(i.groundPx - i.info.x + 1.5);

                // Helical stripes: one turn per pitch along the cane.
                float s = i.uv.x / _CaneStripe.x + _CaneShine.w * i.uv.y;
                float aa = max(fwidth(s), 1e-4) * 0.75;
                float d = abs(frac(s + 0.5) - 0.5);                  // distance to the band centre, 0..0.5
                float band = Stripe(d, _CaneStripe.y * 0.5, aa);
                float pin = Stripe(abs(d - _CaneStripe.w), _CaneStripe.z * 0.5, aa);
                float redMask = saturate(band + pin);
                float3 albedo = lerp(_CaneWhite.rgb, _CaneRed.rgb, redMask);

                // World normal -> view space for an ortho camera looking down +z (z toward the camera is -z world).
                float3 n = normalize(i.wn);
                n.z = -n.z;
                float3 L = normalize(_SnowLightDir.xyz);
                float ndl = dot(n, L);
                float wrap = 0.25;
                float diff = saturate((ndl + wrap) / (1.0 + wrap));
                float sky = 0.45 + 0.55 * saturate(0.5 + 0.5 * n.y);
                float3 light = _SnowSunColor.rgb * _SnowSunIntensity * diff + _SnowSkyColor.rgb * _SnowSkyIntensity * sky;
                float3 col = albedo * light;

                // Sugar: the white part glows a little on the shadow side (light scattering through it).
                col += _CaneWhite.rgb * (1.0 - redMask) * 0.08 * (1.0 - diff);

                // Hard candy: a sharp highlight plus a broad sheen, and a cool rim from the sky.
                float3 h = normalize(L + float3(0, 0, 1));
                float nh = saturate(dot(n, h));
                col += _SnowSunColor.rgb * (_CaneShine.x * pow(nh, _CaneShine.y) + _CaneShine.z * pow(nh, 12.0));
                float rim = pow(1.0 - saturate(n.z), 3.0);
                col += _SnowRimColor.rgb * rim * _SnowRimStrength * 0.8;

                // Contact shadow where it goes into the snow (blue, like the snow's own).
                float above = (i.groundPx - i.info.x) / _CaneMisc.x;
                float occl = (1.0 - smoothstep(0.0, 1.0, above)) * saturate(_SnowContactShadow * _SnowIntensity * 1.3);
                col *= lerp(1.0.xxx, _SnowShadowTint.rgb * 0.8, occl);

                col *= _CaneMisc.y;
                return float4(col, 1.0);
            }
            ENDCG
        }
    }
}
