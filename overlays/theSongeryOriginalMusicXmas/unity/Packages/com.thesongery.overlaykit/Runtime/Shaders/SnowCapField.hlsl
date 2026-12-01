// The snow-cap field, shared by the caps shader and the falling clumps/powder, so they agree on every pixel.
// Needs SnowCommon.hlsl. All uniforms are set by SnowCaps.FillShared().
//
// Every upward-facing surface pixel s puts an ellipse of snow on top of itself:
//   height H(s) = thickness x slope x free-space limit x run-end taper x noise x letter variance x growth(frame)
//   width       = H x widthRatio (so caps overhang the ends of strokes and round off)
// The cap is the union of those ellipses. "How deep inside" an ellipse a pixel is gives a dome height,
// whose gradient is the normal used for lighting, so 2D caps shade like 3D snow.
//
// Outro: the cap is cut into cells (bricks of _CapCell px). A cell is released (stops drawing in the caps and starts
// falling as a clump) _CapReleaseLead frames before the first stroke pixel under it unwrites.
#ifndef OVERLAYKIT_SNOW_CAP_FIELD
#define OVERLAYKIT_SNOW_CAP_FIELD

float  _CapFrame;       // current frame (sparkle twinkle, release)
float  _CapGrowFrame;   // frame used for the cap's size (the falling clumps use the hold frame)
float  _CapSeed;
float  _CapThickness;   // px
float  _CapWidth;       // ellipse half-width / height
float  _CapSink;        // px the cap's base extends down behind the letter
float  _CapMinUp;
float  _CapSlopePower;
float  _CapSpaceFill;
float  _CapEndTaper;    // px
float  _CapNoise;
float  _CapNoiseScale;  // px
float  _CapLetterVar;
float  _CapGrowDelay;   // frames after a pixel is written
float  _CapFullFrame;   // every cap is full by this frame
float  _CapReleaseLead; // frames before the stroke under a cell unwrites
int    _CapReach;       // px searched sideways
float  _CapOpacity;
float  _CapCell;        // clump cell size, px
int    _CapSearch;      // px searched down from a cell for the stroke it rests on
float  _CapReleaseFrom; // no cell is released before this frame (skips the release search during the intro)
float4 _CapLetterScale[32]; // x = per-letter height multiplier, y = per-letter grow-start offset (frames)

static const float NeverReleased = 1e6;

// Snow height (px) on surface pixel s; 0 = none.
float CapHeight(int2 s)
{
    float4 su = LetterLoad(_LetterSurface, s);
    int upB = ToByte(su.r);
    if (upB == 0) return 0;
    float up = DecodeSigned(upB);
    float slope = saturate((up - _CapMinUp) / max(1e-3, 1.0 - _CapMinUp));
    if (slope <= 0) return 0;
    slope = pow(slope, _CapSlopePower);

    float4 tm = LetterLoad(_LetterTimes, s);
    int written = DecodeFrame(tm.r, tm.g);
    int letter = ToByte(LetterLoad(_LetterInfo, s).g) - 1;
    float4 per = letter >= 0 && letter < 32 ? _CapLetterScale[letter] : float4(1, 0, 0, 0);

    // Growth: from (write + delay) to a shared end frame, so late letters catch up.
    float start = written + _CapGrowDelay + per.y;
    float g = saturate((_CapGrowFrame - start) / max(1.0, _CapFullFrame - start));
    g = 1.0 - (1.0 - g) * (1.0 - g);
    if (g <= 0) return 0;

    float nx = s.x / max(1.0, _CapNoiseScale);
    float n = 1.0 + _CapNoise * (ValueNoise1(nx + s.y * 0.173 + _CapSeed * 13.1) * 2.0 - 1.0)
                  + 0.3 * _CapNoise * (ValueNoise1(nx * 2.3 + s.y * 0.37 + _CapSeed * 7.7) * 2.0 - 1.0);
    float lv = (1.0 + _CapLetterVar * (Hash11(letter * 7.31 + _CapSeed) * 2.0 - 1.0)) * per.x;

    float runEnd = min(ToByte(su.b), ToByte(su.a));
    float taper = lerp(0.3, 1.0, sqrt(saturate(runEnd / max(1.0, _CapEndTaper))));

    float h = _CapThickness * slope * max(0.0, n) * lv * taper * g;
    float space = ToByte(su.g);
    return min(h, space * _CapSpaceFill * smoothstep(3.0, 14.0, space));
}

// How far inside the cap the pixel is: e > 0 inside (1 = centre of an ellipse), plus helpers.
//   e  max over the ellipses (crisp silhouette)
//   z  dome height, softmax-weighted over every ellipse covering the pixel (smooth shading: neighbouring
//      columns whose surfaces sit a pixel apart would otherwise show as vertical streaks)
struct Cap { float e; float b; float v; float z; };

Cap Field(int2 p)
{
    Cap best; best.e = -1; best.b = 1; best.v = 1; best.z = 0;
    float wSum = 0, zSum = 0;
    [loop] for (int dx = -_CapReach; dx <= _CapReach; dx++)
    {
        int2 c = int2(p.x + dx, p.y);
        int d = ToByte(LetterLoad(_LetterInfo, c).b);
        if (d == 0) continue;
        int2 s = int2(c.x, c.y - d);
        float h = CapHeight(s);
        if (h < 0.5) continue;
        float a = max(h * _CapWidth, 1.5);
        if (abs(dx) > a) continue;
        float yb = s.y + 0.5 - _CapSink, yt = s.y + 0.5 + h;
        float yc = 0.5 * (yb + yt), b = 0.5 * (yt - yb);
        float qx = dx / a, qy = (p.y + 0.5 - yc) / b;
        float e = 1.0 - (qx * qx + qy * qy);
        if (e > best.e) { best.e = e; best.b = min(a, b); best.v = saturate((p.y - s.y) / max(1.0, h)); }
        if (e > 0)
        {
            float w = exp(6.0 * e);
            wSum += w;
            zSum += w * sqrt(e) * min(a, b);
        }
    }
    best.z = wSum > 0 ? zSum / wSum : 0;
    return best;
}

// Dome height (px) plus a little lumpy bump, for normals.
float Dome(Cap c, int2 p)
{
    if (c.e <= 0) return 0;
    float bump = (ValueNoise2(p * 0.22 + _CapSeed * 5.3) - 0.5) * _SnowLumpiness * _SnowIntensity;
    return c.z + bump * saturate(c.e * 4.0);
}

float DomeAt(int2 q, float fallback)
{
    if (LetterLoad(_LetterInfo, q).r >= 0.5) return fallback;
    return Dome(Field(q), q);
}

// Antialiased coverage of the cap at p (0..1).
float CapCoverage(Cap c, int2 p)
{
    if (c.e <= -0.5) return 0;
    float jitter = (ValueNoise2(p * 0.55 + _CapSeed * 2.9) - 0.5) * 2.0 * _SnowEdgeJitter;
    float distPx = c.e * c.b * 0.5 + jitter;
    return saturate(distPx + 0.5) * _CapOpacity;
}

// Lit, premultiplied cap colour at p.
float4 CapShade(int2 p)
{
    Cap c = Field(p);
    float alpha = CapCoverage(c, p);
    if (alpha <= 0) return 0;

    // Normals from the dome over a 2 px step: wide enough to smooth the seams between neighbouring
    // columns' ellipses, small enough to keep the lumps. Neighbours inside the letter (where the cap's hidden base
    // is cut off) count as level with this pixel, otherwise the letter edge shows up as a fake cliff.
    const int k = 2;
    float zC = Dome(c, p);
    float zL = DomeAt(p + int2(-k, 0), zC);
    float zR = DomeAt(p + int2(k, 0), zC);
    float zD = DomeAt(p + int2(0, -k), zC);
    float zU = DomeAt(p + int2(0, k), zC);
    float3 n = normalize(float3(-(zR - zL) / (2.0 * k), -(zU - zD) / (2.0 * k), 1.0));

    float thickness = saturate(sqrt(max(c.e, 0)) * 1.4);
    float3 col = ShadeSnow(n, thickness, c.v, float2(p), _CapFrame, _CapSeed);
    return float4(col * alpha, alpha);
}

// ------------------------------------------------------------------ cells (outro clumps)

// Bricks: odd rows are shifted half a cell so the clump edges don't line up into a grid.
int2 CellOf(int2 p)
{
    int cs = max(1, (int)_CapCell);
    int cy = (int)floor(p.y / (float)cs);
    float shift = (cy & 1) ? cs * 0.5 : 0.0;
    return int2((int)floor((p.x + shift) / cs), cy);
}

float2 CellCenter(int2 cell)
{
    float cs = max(1.0, _CapCell);
    float shift = (cell.y & 1) ? cs * 0.5 : 0.0;
    return float2((cell.x + 0.5) * cs - shift, (cell.y + 0.5) * cs);
}

// First frame the cell no longer draws in the caps (it falls instead). NeverReleased if no stroke is found
// under it (then it has no snow either).
float CellRelease(int2 cell)
{
    float2 c = CellCenter(cell);
    int best = 1000000;
    // Look straight down from the cell centre, then further out to the sides (cells in a cap's overhang).
    static const float offsets[9] = { 0, -3, 3, -6, 6, -12, 12, -20, 20 };
    [loop] for (int k = 0; k < 9; k++)
    {
        int x = (int)floor(c.x + offsets[k]);
        [loop] for (int dy = 0; dy <= _CapSearch; dy++)
        {
            int2 q = int2(x, (int)floor(c.y) - dy);
            if (LetterLoad(_LetterInfo, q).r >= 0.5)
            {
                float4 tm = LetterLoad(_LetterTimes, q);
                int u = DecodeFrame(tm.b, tm.a);
                if (u >= 0) best = min(best, u);
                break;
            }
        }
        if (k == 0 && best < 1000000) break; // straight down is the stroke it rests on
        if (k == 2 && best < 1000000) break;
    }
    return best >= 1000000 ? NeverReleased : best - _CapReleaseLead;
}

// Fraction (0..1) of a few sample points in the cell that hold snow (at the cap's grown size).
float CellOccupancy(int2 cell)
{
    float2 c = CellCenter(cell);
    float q = _CapCell * 0.3;
    float2 pts[5] = { c, c + float2(-q, -q), c + float2(q, -q), c + float2(-q, q), c + float2(q, q) };
    float hit = 0;
    [unroll] for (int i = 0; i < 5; i++)
    {
        Cap f = Field(int2(floor(pts[i])));
        if (f.e > 0) hit += 1;
    }
    return hit / 5.0;
}

#endif
