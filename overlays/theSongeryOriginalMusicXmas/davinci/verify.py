"""Verify the Resolve render against the sources (plan §5). Run via davinci/verify.ps1.

Checks
  1. export/          948 PNGs TheSongeryOriginalMusicXmas0000..0947, 1080x385 RGBA
  2. export-native/   948 PNGs, 1280x456 RGBA
  3. stacking         export-native == Front over (Base over Caps over Pile over Back), in numpy with
                      premultiplied alpha. The only allowed difference is the hat (added in
                      Resolve), so every frame's difference must be a small, compact region.
  4. timing           falling-snow layers are empty at 0 (idle frame before an intro), 726 (hold) and
                      947 (last shown frame, idle after an outro); Pile and Caps are empty at 0 and 947
  5. delivery         export == a plain downscale of export-native (same composite, just resized)

Writes renders/_logs/verify-report.txt and renders/_logs/verify-diff.png (biggest differences).
Sizes/range must match scripts/xmas_config.lua.
"""
import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]                  # overlays/theSongeryOriginalMusicXmas
BASE = ROOT.parent / "baseRavenAnimation" / "images"
FIRST, LAST = 0, 947
NAME = "TheSongeryOriginalMusicXmas"
OUTPUTS = {"export": (1080, 385), "export-native": (1280, 456)}
HOLD = 726
DIFF_THRESHOLD = 3          # /255, premultiplied, per channel: above this a pixel "differs"
HAT_MAX_BOX = (260, 220)    # px at 1280x456: any difference region bigger than this is not just the hat
STPADDYS = Path(r"D:\Cloud\Dropbox\General\art\TheSongery\overlays\OriginalMusic"
                r"\OriginalMusicRavenStPaddys\export")      # reference for the hat placement check
HAT_FRAMES = (250, 450, 600, 726, 800)

LOG = ROOT / "renders" / "_logs"
lines: list[str] = []
fails = 0


def say(s: str = "") -> None:
    print(s)
    lines.append(s)


def check(name: str, ok: bool, detail: str = "") -> bool:
    global fails
    if not ok:
        fails += 1
    say(f"{'PASS' if ok else 'FAIL'}  {name:<44} {detail}")
    return ok


def load(p: Path) -> np.ndarray:
    """RGBA float32 0..1, premultiplied."""
    a = np.asarray(Image.open(p).convert("RGBA"), dtype=np.float32) / 255.0
    a[..., :3] *= a[..., 3:4]
    return a


def over(fg: np.ndarray, bg: np.ndarray) -> np.ndarray:
    return fg + bg * (1.0 - fg[..., 3:4])


def src(layer: str, f: int) -> Path:
    if layer == "Base":
        return BASE / f"TheSongeryOriginalMusic{f:03d}.png"
    return ROOT / "renders" / layer / f"Xmas_{layer}_{f:04d}.png"


def out(kind: str, f: int) -> Path:
    return ROOT / "renders" / kind / f"{NAME}{f:04d}.png"


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--every", type=int, default=1, help="check every Nth frame in the pixel checks")
    args = ap.parse_args()
    frames = range(FIRST, LAST + 1)
    say(f"== TheSongery Xmas verify   root={ROOT}")

    # 1/2. counts, names, sizes
    for kind, (w, h) in OUTPUTS.items():
        d = ROOT / "renders" / kind
        files = sorted(d.glob("*.png")) if d.exists() else []
        expected = {out(kind, f).name for f in frames}
        names = {p.name for p in files}
        check(f"{kind}: frame files", names == expected,
              f"{len(names)} files, missing {len(expected - names)}, unexpected {len(names - expected)}")
        bad = [p.name for p in files if Image.open(p).size != (w, h) or Image.open(p).mode != "RGBA"]
        check(f"{kind}: all {w}x{h} RGBA", not bad, ", ".join(bad[:5]))
    if fails:
        finish()

    # 3. stacking (native vs numpy reference without the hat)
    diff_frames, worst = [], []
    union = None
    big = []
    for f in frames[:: args.every]:
        under = load(src("Back", f))
        for name in ("Pile", "Caps"):
            under = over(load(src(name, f)), under)
        ref = over(load(src("Front", f)), over(load(src("Base", f)), under))
        nat = load(out("export-native", f))
        d = np.abs(nat - ref).max(axis=2) * 255.0
        mask = d > DIFF_THRESHOLD
        if mask.any():
            ys, xs = np.nonzero(mask)
            box = (int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1)
            diff_frames.append(f)
            union = box if union is None else (min(union[0], box[0]), min(union[1], box[1]),
                                               max(union[2], box[2]), max(union[3], box[3]))
            bw, bh = box[2] - box[0], box[3] - box[1]
            if bw > HAT_MAX_BOX[0] or bh > HAT_MAX_BOX[1]:
                big.append((f, box))
            worst.append((float(d[mask].sum()), f, box))
    n = len(range(FIRST, LAST + 1)[:: args.every])
    say(f"INFO  stacking: {n - len(diff_frames)}/{n} frames identical to Back+Pile+Caps+Base+Front "
        f"(within {DIFF_THRESHOLD}/255); {len(diff_frames)} differ (expected: the hat)")
    if diff_frames:
        say(f"INFO  stacking: differing frames {diff_frames[0]}..{diff_frames[-1]}, union box {union}")
    check("stacking: differences are hat-sized regions only", not big,
          "; ".join(f"{f}:{b}" for f, b in big[:5]))

    # 4. timing
    for f in (FIRST, HOLD, LAST):
        a_back = np.asarray(Image.open(src("Back", f)).convert("RGBA"))[..., 3].max()
        a_front = np.asarray(Image.open(src("Front", f)).convert("RGBA"))[..., 3].max()
        check(f"timing: no snow at frame {f}", a_back == 0 and a_front == 0,
              f"Back max alpha {a_back}, Front max alpha {a_front}")
    # Accumulated snow (pile, caps) is meant to be there at the hold, but not on the idle frames.
    for f in (FIRST, LAST):
        a = {n: np.asarray(Image.open(src(n, f)).convert("RGBA"))[..., 3].max() for n in ("Pile", "Caps")}
        check(f"timing: no accumulated snow at frame {f}", max(a.values()) == 0,
              ", ".join(f"{n} max alpha {v}" for n, v in a.items()))

    # 5. delivery is the native composite, downscaled
    psnrs = []
    for f in (0, 300, HOLD, LAST):
        nat = Image.open(out("export-native", f)).convert("RGBA")
        small = load_img_premul(nat.resize(OUTPUTS["export"], Image.Resampling.BILINEAR))
        dl = load(out("export", f))
        mse = float(((small - dl) ** 2).mean())
        psnrs.append(99.0 if mse == 0 else 10 * np.log10(1.0 / mse))
    check("delivery: export ~ downscaled export-native", min(psnrs) > 30,
          "PSNR " + ", ".join(f"{p:.1f}" for p in psnrs) + " dB")

    # 6. hat placement vs St Paddy's (only meaningful while hat.png IS the St Paddy's hat)
    assets = Path(__file__).resolve().parent / "assets"
    if (assets / "hat.png").read_bytes() == (assets / "hat-stpaddys.png").read_bytes() and STPADDYS.exists():
        worst_d = 0.0
        rows = []
        for f in HAT_FRAMES:
            s, x = green_hat(STPADDYS / f"TheSongeryOriginalMusicStPaddys{f:04d}.png"), green_hat(out("export", f))
            if not (s and x):
                rows.append(f"{f}:missing")
                worst_d = 99.0
                continue
            d = max(abs(s[0] - x[0]), abs(s[1] - x[1]), abs(s[2] - x[2]), abs(s[3] - x[3]))
            worst_d = max(worst_d, d)
            rows.append(f"{f}:({x[0]:.0f},{x[1]:.0f}) {x[2]}x{x[3]} vs ({s[0]:.0f},{s[1]:.0f}) {s[2]}x{s[3]}")
        check("hat: same place/size as St Paddy's export", worst_d <= 2.0,
              f"max deviation {worst_d:.1f}px @1080 | " + "  ".join(rows))
        # visible on exactly the same frames (St Paddy's: 170..852)
        mismatch = [f for f in frames[:: args.every]
                    if (green_hat(STPADDYS / f"TheSongeryOriginalMusicStPaddys{f:04d}.png") is None)
                    != (green_hat(out("export", f)) is None)]
        check("hat: visible on the same frames as St Paddy's", not mismatch,
              f"{len(mismatch)} frames differ" + (f", e.g. {mismatch[:8]}" if mismatch else ""))
    else:
        say("INFO  hat: hat.png is not the St Paddy's hat; placement is checked with Hat Check instead")

    # diff contact sheet: the 6 frames with the most difference, crop around the union box
    if worst and union is not None:
        worst.sort(reverse=True)
        pad = 20
        x0, y0 = max(0, union[0] - pad), max(0, union[1] - pad)
        x1, y1 = min(1280, union[2] + pad), min(456, union[3] + pad)
        tiles = []
        for _, f, _ in worst[:6]:
            nat = Image.open(out("export-native", f)).convert("RGBA").crop((x0, y0, x1, y1))
            bg = Image.new("RGBA", nat.size, (40, 40, 40, 255))
            tiles.append(Image.alpha_composite(bg, nat))
        sheet = Image.new("RGBA", (sum(t.width for t in tiles) + 4 * len(tiles), tiles[0].height), (0, 0, 0, 255))
        x = 0
        for t in tiles:
            sheet.paste(t, (x, 0))
            x += t.width + 4
        LOG.mkdir(parents=True, exist_ok=True)
        sheet.save(LOG / "verify-diff.png")
        say(f"INFO  diff sheet: frames {[f for _, f, _ in worst[:6]]} -> {LOG / 'verify-diff.png'}")

    finish()


def green_hat(p: Path):
    """Centroid + bbox size of the (green) St Paddy's hat near the crow's head, in 1080x385 pixels."""
    a = np.asarray(Image.open(p).convert("RGBA")).astype(int)
    r, g, b, al = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    m = (al > 200) & (g > r + 40) & (g > b + 20)
    m[220:, :] = False                      # head area only: excludes the clover and coin pile
    m[:, :560] = False
    ys, xs = np.nonzero(m)
    if len(xs) < 30:
        return None
    return xs.mean(), ys.mean(), int(xs.max() - xs.min() + 1), int(ys.max() - ys.min() + 1)


def load_img_premul(img: Image.Image) -> np.ndarray:
    a = np.asarray(img.convert("RGBA"), dtype=np.float32) / 255.0
    a[..., :3] *= a[..., 3:4]
    return a


def finish() -> None:
    say()
    say(f"RESULT  {'OK' if fails == 0 else 'FAILED'}  ({fails} fail)")
    LOG.mkdir(parents=True, exist_ok=True)
    (LOG / "verify-report.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    sys.exit(0 if fails == 0 else 1)


if __name__ == "__main__":
    main()
