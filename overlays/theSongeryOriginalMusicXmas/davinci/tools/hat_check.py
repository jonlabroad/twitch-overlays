"""Hat Check sheet: each frame rendered by "4 Hat Check" next to the same St Paddy's frame, cropped
around the crow's head and enlarged, so a new hat's fit can be judged at a glance.

Input:  renders/hat-check/hatcheck####.png  (1280x456, written by the Resolve menu script)
Ref:    St Paddy's export/ (1080x385, scaled up to 1280x456 for the comparison)
Output: renders/hat-check/hat-check-sheet.png
Run via davinci/hat-check.ps1.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]                       # overlays/theSongeryOriginalMusicXmas
CHECK = ROOT / "renders" / "hat-check"
STPADDYS = Path(r"D:\Cloud\Dropbox\General\art\TheSongery\overlays\OriginalMusic"
                r"\OriginalMusicRavenStPaddys\export\TheSongeryOriginalMusicStPaddys{:04d}.png")
SIZE = (1280, 456)
CROP = (240, 170)              # window around the hat, in 1280x456 pixels
ZOOM = 1.75
BG = (70, 70, 70, 255)


def hat_centre(img: Image.Image):
    """Centre of the green St Paddy's hat near the head (1280x456 coords), or None."""
    a = np.asarray(img).astype(int)
    r, g, b, al = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    m = (al > 200) & (g > r + 40) & (g > b + 20)
    m[int(SIZE[1] * 220 / 385):, :] = False
    m[:, : int(SIZE[0] * 560 / 1080)] = False
    ys, xs = np.nonzero(m)
    return (float(xs.mean()), float(ys.mean())) if len(xs) > 30 else None


def tile(img: Image.Image, centre, label: str) -> Image.Image:
    cx, cy = centre
    x0 = int(min(max(cx - CROP[0] / 2, 0), SIZE[0] - CROP[0]))
    y0 = int(min(max(cy - CROP[1] / 2, 0), SIZE[1] - CROP[1]))
    crop = img.crop((x0, y0, x0 + CROP[0], y0 + CROP[1]))
    bg = Image.new("RGBA", crop.size, BG)
    bg.alpha_composite(crop)
    t = bg.resize((int(CROP[0] * ZOOM), int(CROP[1] * ZOOM)), Image.Resampling.LANCZOS)
    d = ImageDraw.Draw(t)
    d.rectangle([0, 0, 8 + 7 * len(label), 16], fill=(0, 0, 0, 200))
    d.text((4, 3), label, fill=(255, 255, 255, 255))
    return t


def main() -> None:
    frames = sorted(int(p.stem[-4:]) for p in CHECK.glob("hatcheck[0-9][0-9][0-9][0-9].png"))
    if not frames:
        sys.exit(f"no hatcheck####.png in {CHECK}: run 'TheSongery Xmas > 4 Hat Check' in Resolve first")

    pairs = []
    for f in frames:
        xm = Image.open(CHECK / f"hatcheck{f:04d}.png").convert("RGBA")
        ref_p = Path(str(STPADDYS).format(f))
        ref = Image.open(ref_p).convert("RGBA").resize(SIZE, Image.Resampling.BILINEAR) if ref_p.exists() else None
        centre = (ref is not None and hat_centre(ref)) or hat_centre(xm) or (840.0, 90.0)
        a = tile(xm, centre, f"{f}  Xmas")
        b = tile(ref, centre, f"{f}  St Paddy's") if ref is not None else Image.new("RGBA", a.size, BG)
        pair = Image.new("RGBA", (a.width * 2 + 4, a.height), (0, 0, 0, 255))
        pair.paste(a, (0, 0))
        pair.paste(b, (a.width + 4, 0))
        pairs.append(pair)

    cols = 3
    rows = (len(pairs) + cols - 1) // cols
    pw, ph = pairs[0].size
    sheet = Image.new("RGBA", (cols * (pw + 12), rows * (ph + 12)), (20, 20, 20, 255))
    for i, p in enumerate(pairs):
        sheet.paste(p, ((i % cols) * (pw + 12), (i // cols) * (ph + 12)))
    out = CHECK / "hat-check-sheet.png"
    sheet.convert("RGB").save(out)
    print(f"{len(frames)} frames -> {out}")


if __name__ == "__main__":
    main()
