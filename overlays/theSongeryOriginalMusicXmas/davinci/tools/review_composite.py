"""Quick look at Unity layers composited like Resolve does: background, layers (bottom to top), base logo on top.

Usage (from the davinci folder, with its .venv):
    .venv/Scripts/python.exe -I tools/review_composite.py 726 Caps
    .venv/Scripts/python.exe -I tools/review_composite.py 726 Back,Caps --out ../renders/_review/hold

The layers given are all *behind* the base (that's what this checks). Writes <out>_full.png (dark and bright
backgrounds stacked) plus two 2x/3x crops of "Songery" and "The".
"""
import argparse
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
XMAS = HERE.parent.parent  # overlays/theSongeryOriginalMusicXmas
RENDERS = XMAS / "renders"
BASE = XMAS.parent / "baseRavenAnimation" / "images" / "TheSongeryOriginalMusic{:03d}.png"


def straight(path):
    return np.asarray(Image.open(path).convert("RGBA")).astype(np.float32) / 255.0


def over(dst, src):
    a = src[..., 3:4]
    return src[..., :3] * a + dst * (1.0 - a)


def save(img, path, size=None):
    im = Image.fromarray((img * 255.0).clip(0, 255).astype(np.uint8))
    if size:
        im = im.resize(size, Image.NEAREST)
    im.save(path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("frame", type=int)
    ap.add_argument("layers", nargs="?", default="Caps", help="comma-separated Unity layers behind the base")
    ap.add_argument("--out", default=None, help="output prefix (default renders/_review/<layers>_<frame>)")
    a = ap.parse_args()

    layers = [l for l in a.layers.split(",") if l]
    out = Path(a.out) if a.out else RENDERS / "_review" / f"{'_'.join(layers).lower()}_{a.frame}"
    out.parent.mkdir(parents=True, exist_ok=True)

    rows = []
    for bg in ([0.10, 0.11, 0.14], [0.85, 0.87, 0.90]):
        img = np.ones((456, 1280, 3), np.float32) * np.array(bg, np.float32)
        for l in layers:
            img = over(img, straight(RENDERS / l / f"Xmas_{l}_{a.frame:04d}.png"))
        img = over(img, straight(str(BASE).format(a.frame)))
        rows.append(img)

    save(np.concatenate(rows, 0), f"{out}_full.png")
    save(rows[0][120:340, 520:1080], f"{out}_songery_2x.png", (1120, 440))
    save(rows[0][110:290, 200:520], f"{out}_the_3x.png", (960, 540))
    print(f"wrote {out}_full.png, _songery_2x.png, _the_3x.png")


if __name__ == "__main__":
    main()
