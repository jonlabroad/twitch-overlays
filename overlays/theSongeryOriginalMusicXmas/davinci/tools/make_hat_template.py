"""Build the hat drop-in assets from the St Paddy's hat (plan §3.1).

Writes into davinci/assets/:
  hat-stpaddys.png   the St Paddy's hat, unchanged (970x801) - reference + first hat.png
  hat.png            the hat the comp uses (only written if missing, never overwritten)
  hat-template.png   970x801 drawing guide: faint St Paddy's silhouette + outline, anchor
                     crosshair (where the hat sits on the crow's head) and brim-width ticks

A new hat must be drawn on a 970x801 canvas with its crown-base centre on the anchor and a brim
about as wide as the guide's; Hat_Track then places it exactly like the St Paddy's hat.

Usage:  davinci/.venv/Scripts/python -I davinci/tools/make_hat_template.py [path-to-stpaddys-hat.png]
"""
import shutil
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

DEFAULT_SRC = Path(r"D:\Cloud\Dropbox\General\art\TheSongery\overlays\OriginalMusic"
                   r"\OriginalMusicRavenStPaddys\hats\saint-patrick-s-day-hat.png")
ASSETS = Path(__file__).resolve().parents[1] / "assets"

SIZE = (970, 801)          # hat canvas; Hat_Track's Size keyframes were tuned for this
ANCHOR = (480, 620)        # crown-base centre (pixels, top-left origin); keep in sync with
                           # Hat_Fit.Pivot in fusion/Xmas.comp: (x+.5)/970, 1-(y+.5)/801
BRIM_Y = 520               # row where the brim is widest
GUIDE = (120, 120, 120)
MARK = (255, 0, 200)


def main() -> None:
    src = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_SRC
    hat = Image.open(src).convert("RGBA")
    if hat.size != SIZE:
        sys.exit(f"expected a {SIZE[0]}x{SIZE[1]} hat, got {hat.size}")

    ASSETS.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(src, ASSETS / "hat-stpaddys.png")
    if not (ASSETS / "hat.png").exists():
        shutil.copyfile(src, ASSETS / "hat.png")

    alpha = np.array(hat)[:, :, 3]
    solid = Image.fromarray(((alpha > 128) * 255).astype(np.uint8))
    edge = np.array(solid.filter(ImageFilter.MaxFilter(5))).astype(int) - np.array(
        solid.filter(ImageFilter.MinFilter(5))).astype(int)

    rows = np.nonzero(alpha[BRIM_Y] > 128)[0]
    brim_l, brim_r = int(rows.min()), int(rows.max())

    t = np.zeros((SIZE[1], SIZE[0], 4), np.uint8)
    t[..., :3] = GUIDE
    t[..., 3] = np.where(alpha > 128, 40, 0)            # faint silhouette
    t[..., 3] = np.where(edge > 0, 170, t[..., 3])       # outline
    img = Image.fromarray(t, "RGBA")

    d = ImageDraw.Draw(img)
    ax, ay = ANCHOR
    d.line([(ax - 60, ay), (ax + 60, ay)], fill=MARK + (255,), width=3)
    d.line([(ax, ay - 60), (ax, ay + 60)], fill=MARK + (255,), width=3)
    d.ellipse([ax - 8, ay - 8, ax + 8, ay + 8], outline=MARK + (255,), width=3)
    for x in (brim_l, brim_r):                            # brim-width ticks
        d.line([(x, BRIM_Y - 25), (x, BRIM_Y + 25)], fill=MARK + (255,), width=3)
    d.line([(brim_l, BRIM_Y), (brim_r, BRIM_Y)], fill=MARK + (110,), width=1)
    d.text((ax + 14, ay + 10), "anchor: crown-base centre", fill=MARK + (255,))
    d.text((brim_l, BRIM_Y + 30), f"brim width {brim_r - brim_l}px", fill=MARK + (255,))
    d.text((8, 8), "TheSongery hat template 970x801 - draw on a layer above, hide this, export hat.png",
           fill=GUIDE + (255,))
    img.save(ASSETS / "hat-template.png")

    print(f"anchor {ANCHOR}  -> Hat_Fit.Pivot = ({(ax + .5) / SIZE[0]:.4f}, {1 - (ay + .5) / SIZE[1]:.4f})")
    print(f"brim x {brim_l}..{brim_r} at y {BRIM_Y}")
    print(f"wrote {ASSETS}")


if __name__ == "__main__":
    main()
