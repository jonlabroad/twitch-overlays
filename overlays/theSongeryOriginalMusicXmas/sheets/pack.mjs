// Packs renders/export (the Resolve render) into the spritesheets the React overlay loads:
//   ui/public/images/originalMusicRavenXmas/TheSongeryOriginalMusicXmas-{n}.json + .webp
// See README.md in this folder. Run via pack.ps1.
//
// Packing uses free-tex-packer-core (the engine behind the free-tex-packer GUI) with the options
// of St Paddy's TheSongeryOriginalMusicStPaddys-Packer.ftpp, so the JSON is the same format the
// Pixi loader already reads. The packer's PNG sheets are then re-encoded as near-lossless WebP
// (every pixel within a few levels of the render, ~73 MB instead of ~170 MB as PNG).

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { packAsync } from "free-tex-packer-core";
import sharp from "sharp";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const OVERLAY = path.resolve(HERE, "..");
const REPO = path.resolve(OVERLAY, "..", "..");

const C = {
  exportDir: path.join(OVERLAY, "renders", "export"),
  outDir: path.join(REPO, "ui", "public", "images", "originalMusicRavenXmas"),
  component: path.join(REPO, "ui", "src", "components", "TheSongeryOriginalMusicRavenXmas", "TheSongeryOriginalMusicRavenXmas.tsx"),
  framePrefix: "TheSongeryOriginalMusicXmas", // TheSongeryOriginalMusicXmas0000.png
  textureName: "TheSongeryOriginalMusicXmas", // TheSongeryOriginalMusicXmas-0.json/.webp
  folderName: "export",                        // frame keys: export/TheSongeryOriginalMusicXmas0000.png
  first: 0,
  last: 947,
  width: 1080,
  height: 385,
  // The overlay shows at ~616 px wide on a 1080p stream, so the sheets don't need the 1080 px render.
  // Frames are Lanczos-downscaled to this width just before packing (everything upstream stays 1080).
  // Smaller = fewer sheets and less GPU memory. 1080 packs the frames as rendered.
  outWidth: 720,
};
C.outHeight = Math.round((C.height * C.outWidth) / C.width); // 257

// St Paddy's .ftpp packOptions, verbatim where they apply.
const PACK_OPTIONS = {
  textureName: C.textureName,
  textureFormat: "png",
  removeFileExtension: false,
  prependFolderName: true,
  base64Export: false,
  tinify: false,
  scale: 1,
  filter: "none",
  exporter: "JsonHash",
  width: 8192,
  height: 8192,
  fixedSize: false,
  powerOfTwo: false,
  padding: 2,
  extrude: 0,
  allowRotation: false,
  allowTrim: true,
  trimMode: "trim",
  alphaThreshold: 0,
  detectIdentical: false,
  packer: "MaxRectsBin",
  packerMethod: "BestShortSideFit",
};

// Near-lossless WebP: alpha is lossless, colour is adjusted by at most a few levels.
const encodeSheet = (pngBuffer) =>
  sharp(pngBuffer, { limitInputPixels: false }).webp({ nearLossless: true, quality: 60, effort: 6 }).toBuffer();

// ------------------------------------------------------------------ helpers

function die(msg) {
  console.error(`ERROR: ${msg}`);
  process.exit(1);
}
const mb = (bytes) => (bytes / 1024 / 1024).toFixed(1) + " MB";
const pad4 = (n) => String(n).padStart(4, "0");
const seconds = (t0) => ((Date.now() - t0) / 1000).toFixed(0) + " s";

async function readFrames() {
  if (!fs.existsSync(C.exportDir)) die(`missing ${C.exportDir} (run 3 Render in Resolve first)`);
  const expected = [];
  for (let n = C.first; n <= C.last; n++) expected.push(`${C.framePrefix}${pad4(n)}.png`);
  const present = new Set(fs.readdirSync(C.exportDir).filter((f) => f.toLowerCase().endsWith(".png")));
  const missing = expected.filter((f) => !present.has(f));
  const extra = [...present].filter((f) => !expected.includes(f));
  if (missing.length) die(`${missing.length} frames missing from ${C.exportDir}, e.g. ${missing.slice(0, 3).join(", ")}`);
  if (extra.length) die(`unexpected files in ${C.exportDir}: ${extra.slice(0, 5).join(", ")}`);

  const files = [];
  for (const name of expected) {
    let contents = fs.readFileSync(path.join(C.exportDir, name));
    const meta = await sharp(contents).metadata();
    if (meta.width !== C.width || meta.height !== C.height || meta.channels !== 4) {
      die(`${name} is ${meta.width}x${meta.height}x${meta.channels}, expected ${C.width}x${C.height} RGBA`);
    }
    // The path's folder becomes the frame key prefix (prependFolderName), as in St Paddy's.
    if (C.outWidth !== C.width) {
      // sharp premultiplies alpha when resizing, so soft snow edges get no dark fringes.
      contents = await sharp(contents).resize(C.outWidth, C.outHeight, { kernel: "lanczos3" }).png().toBuffer();
    }
    files.push({ path: `${C.folderName}/${name}`, contents });
  }
  console.log(`read ${files.length} frames (${C.width}x${C.height}) from ${C.exportDir}, packing at ${C.outWidth}x${C.outHeight}`);
  return files;
}

// ------------------------------------------------------------------ main

const files = await readFrames();

let t0 = Date.now();
console.log("packing (free-tex-packer-core, St Paddy's options) ...");
const packed = await packAsync(files, { ...PACK_OPTIONS });
const byName = new Map(packed.map((f) => [f.name, f.buffer]));
const jsonNames = [...byName.keys()].filter((n) => n.endsWith(".json"));
console.log(`  ${jsonNames.length} sheets in ${seconds(t0)}`);

t0 = Date.now();
console.log("encoding WebP ...");
const out = [];
let frames = 0;
for (const jsonName of jsonNames) {
  const json = JSON.parse(byName.get(jsonName).toString("utf8"));
  frames += Object.keys(json.frames).length;
  const png = byName.get(json.meta.image);
  if (!png) die(`packer output has no ${json.meta.image}`);
  json.meta.image = json.meta.image.replace(/\.png$/, ".webp");
  out.push({ name: jsonName, buffer: Buffer.from(JSON.stringify(json, null, 2) + "\n") });
  out.push({ name: json.meta.image, buffer: await encodeSheet(png) });
}
if (frames !== files.length) die(`packed ${frames} frames, expected ${files.length}`);
console.log(`  done in ${seconds(t0)}`);

// Replace the old sheets (so going from e.g. 8 sheets to 7 leaves no stale -7 behind).
fs.mkdirSync(C.outDir, { recursive: true });
for (const f of fs.readdirSync(C.outDir)) {
  if (f.startsWith(C.textureName + "-")) fs.rmSync(path.join(C.outDir, f));
}
for (const f of out) fs.writeFileSync(path.join(C.outDir, f.name), f.buffer);
const total = out.reduce((sum, f) => sum + f.buffer.length, 0);
console.log(`wrote ${jsonNames.length} sheets, ${frames} frames, ${mb(total)} -> ${C.outDir}`);

// The component lists its sheets by count; make sure it matches.
if (!fs.existsSync(C.component)) {
  console.warn(`WARN  component not found: ${C.component}`);
} else {
  const m = fs.readFileSync(C.component, "utf8").match(/spritesheetCount\s*=\s*(\d+)/);
  if (!m) console.warn(`WARN  no spritesheetCount in ${C.component}`);
  else if (+m[1] !== jsonNames.length) {
    console.warn(`WARN  ${path.basename(C.component)} has spritesheetCount = ${m[1]}; set it to ${jsonNames.length}`);
    process.exitCode = 2;
  } else console.log(`component spritesheetCount = ${jsonNames.length} (matches)`);
}
