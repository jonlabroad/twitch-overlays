"""Checks on the rendered snow layers (Unity renders in ../renders/<Layer>/).

    .venv/Scripts/python.exe -I tools/snow_check.py caps            # per-letter amounts + growth curve
    .venv/Scripts/python.exe -I tools/snow_check.py clean           # snow-free frames (0, lastShown, 948)

caps: each cap pixel is assigned to the letter whose stroke it rests on (first solid ink below it in its column,
from the baked LetterMaps). Snow per letter = cap area / that letter's surface length (px of snow per px of
upward-facing edge), at the capsFull frame, so letters of different sizes compare fairly.
"""
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
XMAS = HERE.parent.parent
RENDERS = XMAS / "renders"
BAKED = XMAS / "unity" / "Assets" / "Xmas" / "Effects" / "Snow" / "Baked"
H, W = 456, 1280


def png(path):
    return np.asarray(Image.open(path).convert("RGBA")).astype(np.int64)


def layer(name, f):
    p = RENDERS / name / f"Xmas_{name}_{f:04d}.png"
    return png(p) if p.exists() else None


def letter_labels():
    text = (BAKED / "LetterMaps.asset").read_text(encoding="utf-8")
    return re.findall(r"^\s*- label: (\S+)", text, re.M)


def resting_letter():
    """For every pixel, the letter index of the first solid ink pixel below it (-1 if none within 40 px)."""
    info = png(BAKED / "LetterMaps_Letter.png")
    cov, idx = info[..., 0], info[..., 1] - 1
    solid = cov >= 128
    out = np.full((H, W), -1, np.int64)
    below = np.full(W, -1, np.int64)
    dist = np.full(W, 10**6, np.int64)
    for y in range(H - 1, -1, -1):
        row = solid[y]
        below = np.where(row, idx[y], below)
        dist = np.where(row, 0, dist + 1)
        out[y] = np.where(~row & (dist <= 40), below, -1)
    surf = png(BAKED / "LetterMaps_Surface.png")[..., 0] > 0
    return out, idx, surf


def caps():
    labels = letter_labels()
    rest, idx, surf = resting_letter()
    n = len(labels)
    surf_len = np.array([max(1, int((surf & (idx == k)).sum())) for k in range(n)])
    frames = [60, 120, 180, 250, 330, 400, 500, 600, 660, 726]
    print("snow px per px of surface, per letter (columns = frames)")
    print("      " + "".join(f"{f:>7}" for f in frames))
    table = np.zeros((n, len(frames)))
    for j, f in enumerate(frames):
        a = layer("Caps", f)[..., 3] / 255.0
        for k in range(n):
            table[k, j] = (a * (rest == k)).sum() / surf_len[k]
    for k in range(n):
        print(f"{k:2} {labels[k]:<3}" + "".join(f"{v:7.2f}" for v in table[k]))
    full = table[:, frames.index(660)]
    mean = full.mean()
    print(f"\nat capsFull (660): mean {mean:.2f}, min {full.min():.2f} ({labels[full.argmin()]}), "
          f"max {full.max():.2f} ({labels[full.argmax()]}), spread {100 * (full.max() - full.min()) / mean:.0f}% of mean")
    dev = np.abs(full / mean - 1)
    print("within ±25% of mean:", "yes" if dev.max() <= 0.25 else f"NO ({', '.join(labels[k] for k in np.nonzero(dev > 0.25)[0])})")


def clean():
    ok = True
    for f in (0, 947, 948):
        for name in ("Caps", "Pile", "Back", "Front"):
            img = layer(name, f)
            if img is None:
                continue
            n = int((img[..., 3] > 0).sum())
            ok &= n == 0
            print(f"{name:5} frame {f}: {'clean' if n == 0 else f'{n} px NOT clean'}")
    print("OK" if ok else "FAIL")


def hold():
    """The player freezes on 726 and resumes at 727: nothing may jump between them (sparkle twinkle aside)."""
    ok = True
    for name in ("Pile", "Caps", "Back", "Front"):
        a, b = layer(name, 726), layer(name, 727)
        if a is None or b is None:
            continue
        pa = a[..., :3] * a[..., 3:4] / 255.0  # premultiplied, so invisible pixels don't count
        pb = b[..., :3] * b[..., 3:4] / 255.0
        d = np.abs(pa - pb).max(-1)
        da = np.abs(a[..., 3] - b[..., 3])
        big = int((d > 24).sum())
        ok &= name in ("Back", "Front") or big < 200
        print(f"{name:5} 726->727: alpha changed px {int((da > 8).sum()):6}, colour jumps > 24/255: {big:6}, max {d.max():.0f}")
    print("OK (snow layers continuous; Back/Front are falling flakes and move every frame)" if ok else "FAIL")


def bounds():
    """Falling cap snow must never reach the pile: no Caps pixel at or below the pile's top in its column."""
    worst = 0
    for f in range(727, 948):
        c, p = layer("Caps", f), layer("Pile", f)
        if c is None or p is None:
            continue
        pa, ca = p[..., 3] > 8, c[..., 3] > 8
        top = np.where(pa.any(0), pa.argmax(0), H)  # first pile row per column
        rows = np.arange(H)[:, None]
        n = int((ca & (rows >= top[None, :])).sum())
        worst = max(worst, n)
    print(f"max cap pixels overlapping the pile in any outro frame: {worst}", "OK" if worst == 0 else "FAIL")


def cane_mask(img):
    """Red candy-cane stripes in a Pile frame (the snow is white/blue, so red-dominant pixels are cane)."""
    r, g, b, a = (img[..., i] for i in range(4))
    return (a > 128) & (r - np.maximum(g, b) > 60)


def canes():
    """Candy canes (on the Pile layer): hidden before the pops and after the sinks, settled well before the hold,
    and clear of the letters and the crow."""
    ok = True
    counts = {f: int(cane_mask(m).sum()) for f in range(0, 949) if (m := layer("Pile", f)) is not None}
    shown = [f for f, n in counts.items() if n > 0]
    if not shown:
        print("no cane pixels in any frame: FAIL")
        return
    print(f"canes visible frames {shown[0]}..{shown[-1]} ({len(shown)} frames)")
    ok &= shown[0] >= 540 and shown[-1] < 815  # pop marker 560; gone before the caps start falling (815)

    # Settled: the stripes are identical from the last cane's settle (604 + 70) to the hold.
    a, b = layer("Pile", 680), layer("Pile", 726)
    ma, mb = cane_mask(a), cane_mask(b)
    diff = int((ma ^ mb).sum())
    col = np.abs(a[..., :3] - b[..., :3]).max(-1)[ma & mb]
    print(f"settled 680 vs 726: mask diff {diff} px, max colour diff on cane {int(col.max()) if col.size else 0}")
    ok &= diff == 0

    # Clearance from the letters (baked letter coverage) and the crow (x 760..950, above y 300).
    info = png(BAKED / "LetterMaps_Letter.png")
    letters = info[..., 0] >= 32
    crow = np.zeros((H, W), bool)
    crow[:300, 760:950] = True
    worst_l = worst_c = 0
    union = np.zeros((H, W), bool)
    for f in shown:
        m = cane_mask(layer("Pile", f))
        union |= m
        # Dilate 4 px so "touching" counts too.
        d = m.copy()
        for dy, dx in ((0, 4), (0, -4), (4, 0), (-4, 0)):
            d |= np.roll(m, (dy, dx), (0, 1))
        worst_l = max(worst_l, int((d & letters).sum()))
        worst_c = max(worst_c, int((d & crow).sum()))
    ys, xs = np.nonzero(union)
    print(f"cane bounds over all frames: x {xs.min()}..{xs.max()}, y {ys.min()}..{ys.max()}")
    print(f"max cane px within 4 px of the letters: {worst_l}, of the crow box: {worst_c}")
    ok &= worst_l == 0 and worst_c == 0
    print("OK" if ok else "FAIL")


if __name__ == "__main__":
    {"caps": caps, "clean": clean, "hold": hold, "bounds": bounds, "canes": canes}[sys.argv[1] if len(sys.argv) > 1 else "caps"]()
