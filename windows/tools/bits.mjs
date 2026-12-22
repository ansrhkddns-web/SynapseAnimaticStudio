// Compares an exported film with the project it came from, frame by frame. The sources count their own frame number in black and white bars.
// node windows/tools/bits.mjs <project folder> <film>      needs ffmpeg (SAS_FFMPEG)
import fs from "node:fs"; import path from "node:path"; import { spawnSync } from "node:child_process";
import { layersAt, sourceFrame, projectLength } from "../../plugin/studio/core/model.js";
const [dir, film] = process.argv.slice(2), p = JSON.parse(fs.readFileSync(path.join(dir, "project.json"), "utf8")), ff = path.join(process.env.SAS_FFMPEG || "", "ffmpeg");
const run = (...a) => { const r = spawnSync(ff, ["-v", "error", ...a], { maxBuffer: 1e9 }); if (r.status !== 0) throw new Error(r.error?.message || r.stderr + ""); return r.stdout; };
const W = 320, H = 180, v = run("-i", film, "-map", "0:v", "-vf", `scale=${W}:${H}`, "-f", "rawvideo", "-pix_fmt", "gray", "-"), n = v.length / W / H; let good = 0, seen = 0, bad = [];
for (let f = 0; f < n; f++) {
  const l = layersAt(p, f)[0]; const m = l && p.media[(l.clip ?? l.c).media]; if (!m || !/bits/.test(m.name)) continue; const c = l.clip ?? l.c, t = sourceFrame(c, f - c.start) / p.settings.fps, want = Math.floor((t + 0.002) * m.fps) & 255;
  let got = 0; for (let b = 0; b < 8; b++) if (v[f * W * H + 90 * W + b * 40 + 20] > 100) got |= 1 << b; seen++; if (got === want) good++; else bad.push(`${f}: ${got} instead of ${want}`);
}
console.log(`frames ${n} of ${projectLength(p)}, right ${good} of ${seen}`, bad.slice(0, 8).join(" | "));
const pcm = (f) => new Int16Array(new Uint8Array(run("-i", f, "-map", "0:a", "-ac", "1", "-ar", "48000", "-f", "s16le", "-")).buffer), a = pcm(film), c = Object.values(p.clips).find((c) => p.media[c.media]?.kind === "audio");
if (c) { const s = pcm(path.resolve(dir, p.media[c.media].path)), k = 2000 * p.settings.fps / p.settings.fps, off = Math.round((c.start - c.in) / p.settings.fps * 48000), from = Math.round(c.start / p.settings.fps * 48000) + 12000, len = 96000; let best = [-1, 0]; for (let d = -2400; d <= 2400; d++) { let q = 0; for (let i = 0; i < len; i += 1) q += a[from + i + d] * s[from + i - off]; if (q > best[0]) best = [q, d]; } console.log(`sound is ${best[1]} samples late (${(best[1] / 48).toFixed(2)} ms), length ${(a.length / 48000).toFixed(3)} s`); }
process.exit(bad.length ? 1 : 0);
