// Presents (GiftDrop): shiny foil wrapping paper with a satin ribbon round it and a bow, lit with the shared SnowLook.
// Mesh is in Ground space (y = up out of the ground). Per vertex:
//   tangent = box: the gift's local +x axis; bow: the ribbon's direction (satin highlight runs across it)
//   uv0 = (local x, y, z px, material: 0 paper box, 1 ribbon, 2 knot)
//   uv1 = (gift local +z axis, ribbon half-width px)   uv2 = (paper rgb, gift index)
//   uv3 = (ribbon rgb, seed)   uv4 = (half width, half depth, height, bow shadow radius px)   uv5 = local normal
// The ribbon bands round the box are painted here from the local position, so they stay crisp.
// The pile publishes its height per frame (SnowPile.HeightTexture): the box darkens just above the snow.
// Nothing is clipped: the drift in front hides the buried part by depth (the pile stays opaque while it melts).
// Opaque but drawn before the pile (Queue Transparent-10) so the pile's soft edges blend over it.
// Output is premultiplied, like everything else in an overlay layer.
Shader "OverlayKit/Gift"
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

            float  _GiftPPU;
            sampler2D _GiftHeightTex;
            float4 _GiftHeightST;   // x0 px, 1 / (x1 - x0), 1 / depth px
            float4 _GiftHeightSize; // texels x, y, has texture
            float4 _GiftShine;      // specular, gloss power, sheen, reflection
            float4 _GiftFoil;       // crinkle, crinkle px, satin, satin power
            float4 _GiftMisc;       // contact px, exposure

            struct appdata
            {
                float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT;
                float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; float4 uv2 : TEXCOORD2;
                float4 uv3 : TEXCOORD3; float4 uv4 : TEXCOORD4; float4 uv5 : TEXCOORD5;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wn : TEXCOORD0;
                float3 wt : TEXCOORD1;   // world tangent (box: gift x axis)
                float4 wz : TEXCOORD2;   // world gift z axis, ribbon half-width
                float4 lp : TEXCOORD3;   // local px, material
                float3 ln : TEXCOORD4;   // local normal
                float3 gp : TEXCOORD5;   // Ground-space px
                float3 on : TEXCOORD6;   // Ground-space normal
                nointerpolation float4 paper : TEXCOORD7;
                nointerpolation float4 ribbon : TEXCOORD8;
                nointerpolation float4 box : TEXCOORD9;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.wt = normalize(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz));
                o.wz = float4(normalize(mul((float3x3)unity_ObjectToWorld, v.uv1.xyz)), v.uv1.w);
                o.lp = v.uv0;
                o.ln = v.uv5.xyz;
                o.gp = v.vertex.xyz * _GiftPPU;
                o.on = v.normal;
                o.paper = v.uv2;
                o.ribbon = v.uv3;
                o.box = v.uv4;
                return o;
            }

            float SnowAt(float2 xz)
            {
                if (_GiftHeightSize.z < 0.5) return -1e5;
                float2 n = _GiftHeightSize.xy;
                float2 f = float2((xz.x - _GiftHeightST.x) * _GiftHeightST.y, xz.y * _GiftHeightST.z) * (n - 1.0);
                float2 uv = (f + 0.5) / n;
                return tex2Dlod(_GiftHeightTex, float4(uv, 0, 0)).r;
            }

            // World (y up, z away from the camera) -> view (z toward the camera), as the other snow shaders do.
            float3 V3(float3 w) { return float3(w.x, w.y, -w.z); }

            float4 frag(v2f i) : SV_Target
            {
                // The snow height beside this point (sides sample a few px out, past the dent under the box), for the
                // contact shadow. Nothing is clipped: the drift in front hides the buried part by depth.
                float2 out2 = i.on.xz;
                float ol = length(out2);
                float2 at = i.gp.xz + (ol > 0.2 ? out2 / ol * 3.0 : 0.0);
                float snow = SnowAt(at);

                float mat = i.lp.w;
                float3 lp = i.lp.xyz, ln = normalize(i.ln);
                float rw = i.wz.w;

                float3 X = normalize(i.wt), Z = normalize(i.wz.xyz);
                float3 nW = normalize(i.wn);

                // ---- ribbon bands round the box (and the bow itself)
                float ribbonMask = 1.0;
                float edgeShade = 1.0;
                float3 dirW = X;
                if (mat < 0.5)
                {
                    float aa = 0.6;
                    float dA = rw - abs(lp.z); // band along x (on the top, bottom and +-x faces)
                    float dB = rw - abs(lp.x); // band along z (on the top, bottom and +-z faces)
                    float onA = abs(ln.z) < 0.75 ? smoothstep(-aa, aa, dA) : 0.0;
                    float onB = abs(ln.x) < 0.75 ? smoothstep(-aa, aa, dB) : 0.0;
                    ribbonMask = saturate(onA + onB);
                    // Raised look: the ribbon's edges darken a touch and it shadows the paper beside it.
                    float dIn = max(onB > 0.5 ? dB : -1e3, onA > 0.5 ? dA : -1e3);
                    float dOut = max(abs(ln.z) < 0.75 ? dA : -1e3, abs(ln.x) < 0.75 ? dB : -1e3);
                    edgeShade = ribbonMask > 0.5 ? lerp(0.78, 1.0, smoothstep(0.0, 1.1, dIn))
                                                 : lerp(0.72, 1.0, smoothstep(0.0, 1.6, -dOut));
                    float3 nn = normalize(nW);
                    dirW = onB > 0.5 ? normalize(cross(nn, X)) : normalize(cross(nn, Z));
                }
                else dirW = normalize(i.wt);

                float3 paper = i.paper.rgb, rib = i.ribbon.rgb;
                float3 albedo = lerp(paper, rib, ribbonMask);

                // ---- crinkled foil: bump the normal with noise in the face's own coordinates
                float3 n = nW;
                if (mat < 0.5 && ribbonMask < 0.99)
                {
                    float3 a = abs(ln);
                    float2 uv; float3 ua, va;
                    float3 Y = normalize(cross(Z, X));
                    if (a.y >= a.x && a.y >= a.z) { uv = lp.xz; ua = X; va = Z; }
                    else if (a.x >= a.z)          { uv = lp.zy; ua = Z; va = Y; }
                    else                          { uv = lp.xy; ua = X; va = Y; }
                    float2 q = uv / _GiftFoil.y + i.ribbon.w * 7.3;
                    float e = 0.35;
                    float gx = ValueNoise2(q + float2(e, 0)) - ValueNoise2(q - float2(e, 0));
                    float gy = ValueNoise2(q + float2(0, e)) - ValueNoise2(q - float2(0, e));
                    float2 q2 = q * 2.7 + 3.1;
                    gx += 0.5 * (ValueNoise2(q2 + float2(e, 0)) - ValueNoise2(q2 - float2(e, 0)));
                    gy += 0.5 * (ValueNoise2(q2 + float2(0, e)) - ValueNoise2(q2 - float2(0, e)));
                    n = normalize(n - (ua * gx + va * gy) * _GiftFoil.x * (1.0 - ribbonMask) * 1.6);
                }

                float3 nv = V3(n);
                float3 L = normalize(_SnowLightDir.xyz);
                float3 Vv = float3(0, 0, 1);
                float3 H = normalize(L + Vv);
                float ndl = dot(nv, L);
                float diff = saturate((ndl + 0.3) / 1.3);
                float sky = 0.45 + 0.55 * saturate(0.5 + 0.5 * nv.y);
                float3 sun = _SnowSunColor.rgb * _SnowSunIntensity;
                float3 skyC = _SnowSkyColor.rgb * _SnowSkyIntensity;
                float nh = saturate(dot(nv, H));

                // Fake environment seen in the reflected view direction: bright snow below, the dark night all round
                // the horizon, a soft sky above. The contrast between the bands is what makes the foil read as metal.
                float3 R = reflect(-Vv, nv);
                float3 envSky = lerp(_SnowSkyColor.rgb, float3(1, 1, 1), 0.5) * 1.1;
                float3 envSnow = _SnowAlbedo.rgb * (sun * 0.55 + skyC * 0.7);
                float3 envDark = float3(0.10, 0.11, 0.14);
                float3 env = lerp(envSnow, envDark, smoothstep(-0.22, -0.02, R.y));
                env = lerp(env, envSky, smoothstep(0.18, 0.5, R.y));
                float fres = 0.6 + 0.4 * pow(1.0 - saturate(nv.z), 2.0);

                float3 col;
                // Foil paper: a dark coloured base, a coloured reflection, a sharp coloured highlight + a broad sheen.
                float3 foil = paper * (sun * diff * 0.38 + skyC * sky * 0.3);
                foil += paper * env * _GiftShine.w * fres * 1.6;
                foil += lerp(paper, 1.0.xxx, 0.45) * sun * (_GiftShine.x * pow(nh, _GiftShine.y) + _GiftShine.z * pow(nh, 14.0));
                // Satin ribbon: more diffuse, an anisotropic highlight across its direction.
                float3 T = V3(dirW);
                float th = dot(T, H);
                float aniso = pow(saturate(sqrt(saturate(1.0 - th * th))), _GiftFoil.w);
                float3 satin = rib * (sun * diff * 0.85 + skyC * sky * 0.6);
                satin += lerp(rib, 1.0.xxx, 0.5) * sun * _GiftFoil.z * aniso * saturate(ndl + 0.4);
                satin += rib * env * 0.15 * fres;
                col = lerp(foil, satin, ribbonMask) * edgeShade;

                // The bow shades the top a little round the knot.
                if (mat < 0.5 && ln.y > 0.7)
                {
                    float r2 = dot(lp.xz, lp.xz) / max(1.0, i.box.w * i.box.w);
                    col *= 1.0 - 0.3 * exp(-r2);
                }
                if (mat > 1.5) col *= 0.85; // the knot sits in the loops' shade

                // Rim of sky light.
                float rim = pow(1.0 - saturate(nv.z), 3.0);
                col += _SnowRimColor.rgb * rim * _SnowRimStrength * 0.5;

                // Contact shadow just above the snow (blue, like the snow's own).
                float above = (i.gp.y - snow) / _GiftMisc.x;
                float occl = (1.0 - smoothstep(0.0, 1.0, above)) * saturate(_SnowContactShadow * _SnowIntensity * 1.3);
                col *= lerp(1.0.xxx, _SnowShadowTint.rgb * 0.75, occl);

                col *= _GiftMisc.y;
                return float4(col, 1.0);
            }
            ENDCG
        }
    }
}
