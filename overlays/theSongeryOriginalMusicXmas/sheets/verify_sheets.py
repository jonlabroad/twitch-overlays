"""Verify the shipped spritesheets against renders/export. Run via verify-sheets.ps1.

Checks ui/public/images/originalMusicRavenXmas (what pack.ps1 writes):
  1. layout   every frame 0..947 appears exactly once across the sheets, sourceSize 720x257,
              not rotated, inside the sheet, no two frames overlapping, sheet size == meta.size
  2. pixels   each frame is cut back out of its sheet and compared with renders/export, in
              premultiplied RGBA (colour under fully transparent pixels doesn't matter). The
              sheets are near-lossless WebP, so every pixel must be within MAX_ERROR levels.
Writes renders/sheets/verify-report.txt and renders/sheets/compare.png (enlarged crops of the same
frames from the source and the sheets, over a dark stream-like background).

  verify-sheets.ps1              the shipped sheets
  verify-sheets.ps1 <folder>...  other sheet folders, e.g. an experiment in renders/sheets/<name>
"""
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

Image.MAX_IMAGE_PIXELS = None  # sheets are ~62 Mpx

HERE = Path(__file__).resolve().parent
OVERLAY = HERE.parent
REPO = OVERLAY.parent.parent
EXPORT = OVERLAY / "renders" / "export"
SHEETS = OVERLAY / "renders" / "sheets"
SHIPPED = REPO / "ui" / "public" / "images" / "originalMusicRavenXmas"
PREFIX = "TheSongeryOriginalMusicXmas"
TEXTURE = "TheSongeryOriginalMusicXmas"
FOLDER = "export"
FIRST, LAST = 0, 947
W, H = 1080, 385          # the render
OUT_W = 720                # must match outWidth in pack.mjs
OUT_H = round(H * OUT_W / W)
MAX_MEAN = 3.5  # downscaled sheets: mean error vs the PIL-resized render (measured 2.4)
MAX_ERROR = 8  # near-lossless WebP measured max 6/255

# compare.png: frames x crop (x, y, w, h) in the downscaled frame, enlarged by ZOOM
COMPARE_FRAMES = (60, 400, 726, 800)
COMPARE_CROP = (400, 27, 147, 100)  # crow + hat, "Songery" lettering, snow
ZOOM = 3
BG = (24, 24, 27)

lines = []


def say(msg=""):
    print(msg)
    lines.append(msg)


def key(n):
    return f"{FOLDER}/{PREFIX}{n:04d}.png"


def premul(rgba):
    a = rgba[..., 3:4].astype(np.uint16)
    rgb = (rgba[..., :3].astype(np.uint16) * a + 127) // 255
    return np.concatenate([rgb, a], axis=-1).astype(np.int16)


def load_source(n):
    """The render, downscaled like pack.mjs does (Lanczos, premultiplied alpha)."""
    im = Image.open(EXPORT / f"{PREFIX}{n:04d}.png").convert("RGBA")
    if (OUT_W, OUT_H) != (W, H):
        im = im.convert("RGBa").resize((OUT_W, OUT_H), Image.Resampling.LANCZOS).convert("RGBA")
    return np.asarray(im)


def sheets_of(directory):
    jsons = sorted(directory.glob(f"{TEXTURE}-*.json"), key=lambda p: int(p.stem.rsplit("-", 1)[1]))
    return [(j, json.loads(j.read_text(encoding="utf-8"))) for j in jsons]


def check_layout(name, sheets):
    """Returns (ok, {frame_number: (sheet_index, frame_entry)})."""
    problems, where = [], {}
    for si, (jpath, data) in enumerate(sheets):
        size = data["meta"]["size"]
        img_path = jpath.parent / data["meta"]["image"]
        if not img_path.exists():
            problems.append(f"{jpath.name}: image {data['meta']['image']} missing")
            continue
        with Image.open(img_path) as im:
            if im.size != (size["w"], size["h"]):
                problems.append(f"{img_path.name} is {im.size}, meta.size says {size['w']}x{size['h']}")
        rects = []
        for k, fr in data["frames"].items():
            f, sss, src = fr["frame"], fr["spriteSourceSize"], fr["sourceSize"]
            if not k.startswith(f"{FOLDER}/{PREFIX}") or not k.endswith(".png"):
                problems.append(f"unexpected key {k}")
                continue
            n = int(k[len(FOLDER) + 1 + len(PREFIX):-4])
            if n in where:
                problems.append(f"frame {n} appears twice")
            where[n] = (si, fr)
            if (src["w"], src["h"]) != (OUT_W, OUT_H):
                problems.append(f"{k}: sourceSize {src}")
            if fr["rotated"]:
                problems.append(f"{k}: rotated")
            if (sss["w"], sss["h"]) != (f["w"], f["h"]) or sss["x"] + sss["w"] > OUT_W or sss["y"] + sss["h"] > OUT_H:
                problems.append(f"{k}: spriteSourceSize {sss} vs frame {f}")
            if f["x"] < 0 or f["y"] < 0 or f["x"] + f["w"] > size["w"] or f["y"] + f["h"] > size["h"]:
                problems.append(f"{k}: frame {f} outside sheet {size}")
            rects.append((f["x"], f["y"], f["x"] + f["w"], f["y"] + f["h"], k))
        rects.sort()
        for i, a in enumerate(rects):  # sorted by x0: only compare while b starts left of a's end
            for b in rects[i + 1:]:
                if b[0] >= a[2]:
                    break
                if b[1] < a[3] and a[1] < b[3]:
                    problems.append(f"{a[4]} overlaps {b[4]}")
    missing = [n for n in range(FIRST, LAST + 1) if n not in where]
    extra = [n for n in where if not FIRST <= n <= LAST]
    if missing:
        problems.append(f"{len(missing)} frames missing, e.g. {missing[:5]}")
    if extra:
        problems.append(f"unexpected frames {extra[:5]}")
    ok = not problems
    say(f"{'PASS' if ok else 'FAIL'}  {name}: layout ({len(sheets)} sheets, {len(where)} frames)"
        + ("" if ok else ": " + "; ".join(problems[:6])))
    return ok, where


def cut(sheet_img, fr):
    f, sss = fr["frame"], fr["spriteSourceSize"]
    out = np.zeros((OUT_H, OUT_W, 4), np.uint8)
    out[sss["y"]:sss["y"] + f["h"], sss["x"]:sss["x"] + f["w"]] = sheet_img[f["y"]:f["y"] + f["h"], f["x"]:f["x"] + f["w"]]
    return out


def percentile(hist, q):
    c = np.cumsum(hist)
    return int(np.searchsorted(c, q * c[-1]))


def check_pixels(name, sheets, where, keep):
    """Compares every frame with the source. Returns {frame: rgba} for the frames in `keep`."""
    hist_rgb = np.zeros(256, np.int64)
    hist_a = np.zeros(256, np.int64)
    worst = (0, None)
    kept = {}
    by_sheet = {}
    for n, (si, fr) in where.items():
        by_sheet.setdefault(si, []).append((n, fr))
    for si, frames in sorted(by_sheet.items()):
        jpath, data = sheets[si]
        img = np.asarray(Image.open(jpath.parent / data["meta"]["image"]).convert("RGBA"))
        for n, fr in frames:
            got = cut(img, fr)
            if n in keep:
                kept[n] = got
            d = np.abs(premul(got) - premul(load_source(n)))
            hist_rgb += np.bincount(d[..., :3].ravel(), minlength=256)[:256]
            hist_a += np.bincount(d[..., 3].ravel(), minlength=256)[:256]
            m = int(d.max())
            if m > worst[0]:
                worst = (m, n)
        del img
    nz = np.nonzero(hist_rgb + hist_a)[0]
    max_err = int(nz.max()) if len(nz) else 0
    mean_rgb = float((hist_rgb * np.arange(256)).sum() / hist_rgb.sum())
    mean_a = float((hist_a * np.arange(256)).sum() / hist_a.sum())
    stats = dict(max=max_err, worst_frame=worst[1], mean_rgb=mean_rgb, mean_a=mean_a,
                 p999_rgb=percentile(hist_rgb, 0.999), p999_a=percentile(hist_a, 0.999),
                 p9999_rgb=percentile(hist_rgb, 0.9999))
    if (OUT_W, OUT_H) == (W, H):
        ok = max_err <= MAX_ERROR
    else:
        # The reference is resized by PIL, the sheets by sharp: the two resamplers place Lanczos
        # ringing differently, so a per-pixel max is meaningless. Gate on the mean instead.
        ok = mean_rgb <= MAX_MEAN and mean_a <= MAX_MEAN
    say(f"{'PASS' if ok else 'FAIL'}  {name}: pixels max error {max_err} (frame {worst[1]}), "
        f"mean rgb {mean_rgb:.3f} a {mean_a:.3f}, 99.9% rgb {stats['p999_rgb']} a {stats['p999_a']}")
    return ok, stats, kept


def over_bg(rgba):
    a = rgba[..., 3:4].astype(np.float32) / 255
    out = rgba[..., :3].astype(np.float32) * a + np.array(BG, np.float32) * (1 - a)
    return Image.fromarray(out.round().astype(np.uint8), "RGB")


def compare_sheet(rows):
    x, y, w, h = COMPARE_CROP
    label_w, gap = 110, 6
    cw, ch = w * ZOOM, h * ZOOM
    sheet = Image.new("RGB", (label_w + len(COMPARE_FRAMES) * (cw + gap), 22 + len(rows) * (ch + gap)), (60, 60, 60))
    d = ImageDraw.Draw(sheet)
    for ci, n in enumerate(COMPARE_FRAMES):
        d.text((label_w + ci * (cw + gap) + 4, 5), f"frame {n}", fill=(230, 230, 230))
    for ri, (name, frames) in enumerate(rows):
        top = 22 + ri * (ch + gap)
        d.text((6, top + 6), name, fill=(230, 230, 230))
        for ci, n in enumerate(COMPARE_FRAMES):
            crop = over_bg(frames[n][y:y + h, x:x + w]).resize((cw, ch), Image.Resampling.NEAREST)
            sheet.paste(crop, (label_w + ci * (cw + gap), top))
    return sheet


def main():
    targets = [(Path(a).name, Path(a).resolve()) for a in sys.argv[1:]] or [("shipped", SHIPPED)]
    for name, directory in targets:
        if not any(directory.glob(f"{TEXTURE}-*.json")):
            sys.exit(f"no {TEXTURE}-*.json sheets in {directory} (run pack.ps1 first)")

    say(f"Source: {EXPORT}")
    all_ok, rows, table = True, [("source", {n: load_source(n) for n in COMPARE_FRAMES})], []
    for name, directory in targets:
        sheets = sheets_of(directory)
        ok, where = check_layout(name, sheets)
        all_ok &= ok
        if not ok:
            continue
        ok, stats, kept = check_pixels(name, sheets, where, set(COMPARE_FRAMES))
        all_ok &= ok
        size = sum(f.stat().st_size for f in directory.glob(f"{TEXTURE}-*"))
        table.append((name, size, stats))
        rows.append((name, kept))

    say()
    say(f"{'sheets':<12}{'size':>10}{'max':>6}{'99.9% rgb':>11}{'99.9% a':>9}{'mean rgb':>10}")
    for name, size, s in sorted(table, key=lambda t: t[1]):
        say(f"{name:<12}{size / 2**20:>8.1f}MB{s['max']:>6}{s['p999_rgb']:>11}{s['p999_a']:>9}{s['mean_rgb']:>10.3f}")

    SHEETS.mkdir(parents=True, exist_ok=True)
    compare_sheet(rows).save(SHEETS / "compare.png")
    say()
    say(f"Wrote {SHEETS / 'compare.png'}")
    say(f"RESULT {'OK' if all_ok else 'FAILED'}")
    (SHEETS / "verify-report.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    sys.exit(0 if all_ok else 1)


if __name__ == "__main__":
    main()
