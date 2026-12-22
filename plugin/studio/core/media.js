// Everything that needs ffmpeg: probing files, thumbnails, waveforms, stills, scene and beat detection.
import { spawn } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { config } from "./store.js";

const EXE = process.platform === "win32" ? ".exe" : "";
export const KINDS = { video: /\.(mp4|m4v|mov|mkv|webm|avi|mts|m2ts|mpg|mpeg|wmv|mxf)$/i, audio: /\.(wav|mp3|m4a|aac|flac|ogg|opus|aif|aiff|wma)$/i, image: /\.(png|jpe?g|webp|gif|bmp|avif|tiff?)$/i };
export const kindOf = (f) => Object.keys(KINDS).find((k) => KINDS[k].test(f)) || null;

let found;
/** ffmpeg is not bundled. Looks in: SAS_FFMPEG, the saved setting, next to the app, PATH, usual places. */
export function ffmpegDir() {
  if (found) return found;
  const near = path.resolve(import.meta.dirname, "../../..");
  const dirs = [process.env.SAS_FFMPEG, config().ffmpeg, path.join(near, "ffmpeg"), path.join(near, "ffmpeg", "bin"), ...(process.env.PATH || "").split(path.delimiter), "/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", process.env.LOCALAPPDATA && path.join(process.env.LOCALAPPDATA, "Microsoft", "WinGet", "Links")];
  for (const d of dirs) if (d && fs.existsSync(path.join(d, "ffmpeg" + EXE)) && fs.existsSync(path.join(d, "ffprobe" + EXE))) return (found = d);
  return null;
}
export const FFMPEG_HELP = "ffmpeg was not found. Install it (Windows: winget install Gyan.FFmpeg, macOS: brew install ffmpeg) or choose its folder in Settings.";

// Heavy work is queued: two at a time with few threads, so the PC stays usable. Only long conversions also get a low priority:
// on hybrid processors a low-priority job can sit on busy slow cores without ever running, so one that writes nothing is raised again.
let running = 0; const queue = [];
const slot = () => new Promise((r) => { const go = () => { running++; r(); }; running < 2 ? go() : queue.push(go); });
const release = () => { running--; queue.shift()?.(); };
export async function run(tool, args, { max = 64e6, heavy = true, low = false } = {}) {
  const dir = ffmpegDir(); if (!dir) throw new Error(FFMPEG_HELP);
  if (heavy) await slot();
  try {
    return await new Promise((resolve, reject) => {
      const p = spawn(path.join(dir, tool + EXE), args, { windowsHide: true, stdio: ["ignore", "pipe", "pipe"] });
      const prio = (v) => { try { os.setPriority(p.pid, os.constants.priority[v]); } catch {} };
      const grown = () => { try { return fs.statSync(args.at(-1)).size; } catch { return 0; } };
      let last = 0; const watch = low && setInterval(() => { const n = grown(); if (n === last) { prio("PRIORITY_NORMAL"); clearInterval(watch); } last = n; }, 10000);
      if (low) prio("PRIORITY_BELOW_NORMAL");
      const out = []; let size = 0, err = "";
      p.stdout.on("data", (d) => { size += d.length; if (size > max) p.kill(); else out.push(d); });
      p.stderr.on("data", (d) => { err = (err + d).slice(-200000); });
      p.on("error", (e) => { clearInterval(watch); reject(e); });
      p.on("close", (code) => (clearInterval(watch), code === 0 ? resolve({ out: Buffer.concat(out), err }) : reject(new Error(`${tool}: ${err.trim().split("\n").slice(-3).join(" ") || "stopped"}`))));
    });
  } finally { if (heavy) release(); }
}
const Q = ["-hide_banner", "-nostdin", "-loglevel", "error", "-threads", "4"];
const frac = (s) => { const [a, b = 1] = String(s || "0").split("/").map(Number); return b ? a / b : 0; };

export async function probe(file) {
  const kind = kindOf(file), st = fs.statSync(file);
  const { out } = await run("ffprobe", ["-v", "error", "-show_streams", "-show_format", "-of", "json", file], { heavy: false });
  const j = JSON.parse(out), v = j.streams.find((s) => s.codec_type === "video" && !s.disposition?.attached_pic), a = j.streams.find((s) => s.codec_type === "audio");
  const real = kind === "image" ? "image" : v ? "video" : a ? "audio" : null;
  if (!real) throw new Error(`${path.basename(file)} has no picture or sound`);
  const m = { kind: real, size: st.size, mtime: Math.round(st.mtimeMs) };
  if (v) {
    const turn = Math.abs(v.side_data_list?.find((s) => s.rotation)?.rotation || 0) % 180 === 90;
    Object.assign(m, { width: turn ? v.height : v.width, height: turn ? v.width : v.height, codec: v.codec_name, pixfmt: v.pix_fmt });
    if (/yuva|rgba|bgra|argb|gbrap/.test(v.pix_fmt || "") || v.tags?.alpha_mode === "1") m.alpha = true;
  }
  if (real !== "image") m.duration = +(real === "video" && +v.duration > 0 ? v.duration : j.format.duration || a?.duration || 0);
  if (real === "video") m.fps = +frac(v.avg_frame_rate !== "0/0" ? v.avg_frame_rate : v.r_frame_rate).toFixed(4);
  if (a) Object.assign(m, { hasAudio: true, channels: a.channels, sampleRate: +a.sample_rate, acodec: a.codec_name });
  return m;
}
/** Files the editor cannot decode itself get an edit copy at full size and very high quality. */
export const needsCopy = (m, file) => m.kind === "video" && (!["h264", "vp8", "vp9", "av1"].includes(m.codec) || !/\.(mp4|m4v|mov|webm|mkv)$/i.test(file) || /4[24][024]p1|422|444/.test(m.pixfmt || "") && m.codec === "h264")
  || m.kind === "audio" && !/\.(wav|mp3|m4a|aac|flac|ogg|opus)$/i.test(file) || m.kind === "image" && /\.(tiff?|bmp)$/i.test(file);

const making = new Map();
/** Build a cache file once, even when asked for twice at the same time. */
async function cached(store, id, m, ext, make) {
  const file = path.join(store.cache, `${id}-${m.size || 0}-${m.mtime || 0}.${ext}`);
  if (fs.existsSync(file)) return file;
  if (!making.has(file)) making.set(file, (async () => {
    fs.mkdirSync(store.cache, { recursive: true });
    const tmp = file.replace(/(\.\w+)$/, `.part${process.pid}$1`);
    try { await make(tmp); fs.renameSync(tmp, file); return file; } finally { making.delete(file); try { fs.unlinkSync(tmp); } catch {} }
  })());
  return making.get(file);
}
export const TH = { w: 160, h: 90, cols: 20, max: 200 };
export const thumbStep = (m) => Math.max(0.25, (m.duration || 0) / TH.max);
export const thumbs = (store, id, m) => cached(store, id, m, "jpg", (out) => {
  const src = store.toFile(m.path), fit = `scale=${TH.w}:${TH.h}:force_original_aspect_ratio=increase,crop=${TH.w}:${TH.h}`;
  if (m.kind === "image") return run("ffmpeg", [...Q, "-i", src, "-frames:v", "1", "-vf", fit, "-q:v", "4", "-y", out]);
  const step = thumbStep(m), n = Math.max(1, Math.min(TH.max, Math.ceil(m.duration / step)));
  return run("ffmpeg", [...Q, "-i", src, "-an", "-frames:v", "1", "-vf", `fps=1/${step}:start_time=0:round=down,${fit},tile=${TH.cols}x${Math.ceil(n / TH.cols)}`, "-q:v", "5", "-y", out]);
});
export const WAVE_HZ = 100;
/** Peaks as bytes, 100 per second. */
export const wave = (store, id, m) => cached(store, id, m, "peaks", async (out) => {
  const { out: pcm } = await run("ffmpeg", [...Q, "-i", store.toFile(m.path), "-vn", "-ac", "1", "-ar", "8000", "-f", "s16le", "-"], { max: 1e9 });
  const n = Math.floor(pcm.length / 2), per = 8000 / WAVE_HZ, peaks = Buffer.alloc(Math.ceil(n / per));
  for (let i = 0; i < peaks.length; i++) { let p = 0; for (let j = i * per; j < Math.min(n, (i + 1) * per); j++) p = Math.max(p, Math.abs(pcm.readInt16LE(j * 2))); peaks[i] = Math.min(255, Math.round((p / 32768) * 255)); }
  fs.writeFileSync(out, peaks);
});
export const editCopy = (store, id, m) => {
  const src = store.toFile(m.path);
  if (m.kind === "image") return cached(store, id, m, "png", (out) => run("ffmpeg", [...Q, "-i", src, "-frames:v", "1", "-y", out]));
  if (m.kind === "audio") return cached(store, id, m, "wav", (out) => run("ffmpeg", [...Q, "-i", src, "-vn", "-c:a", "pcm_s16le", "-y", out]));
  const alpha = m.alpha;
  return cached(store, id, m, alpha ? "webm" : "mp4", (out) => run("ffmpeg", [...Q, "-i", src, "-map", "0:v:0", "-map", "0:a:0?", ...(alpha ? ["-c:v", "libvpx-vp9", "-pix_fmt", "yuva420p", "-crf", "15", "-b:v", "0", "-row-mt", "1", "-c:a", "libopus"] : ["-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "12", "-preset", "veryfast", "-g", "24", "-c:a", "aac", "-b:a", "256k", "-movflags", "+faststart"]), "-y", out], { low: true }));
};
/** Windows has no decoder for see-through film, so the native window gets colour above and transparency below in one picture. */
export const stackedCopy = (store, id, m) => cached(store, id + "-stack", m, "mp4", (out) => run("ffmpeg", [...Q, ...(/^vp[89]$/.test(m.codec) ? ["-c:v", m.codec === "vp8" ? "libvpx" : "libvpx-vp9"] : []), "-i", store.toFile(m.path), "-filter_complex", "[0:v]format=yuva444p,split[a][b];[b]alphaextract,format=yuv444p[c];[a]format=yuv444p[d];[d][c]vstack,scale=trunc(iw/2)*2:trunc(ih/4)*4,format=yuv420p[o]", "-map", "[o]", "-map", "0:a:0?", "-c:v", "libx264", "-crf", "12", "-preset", "veryfast", "-g", "24", "-c:a", "aac", "-b:a", "256k", "-y", out], { low: true }));
/** Copy without the notes that cameras, phones and generators hide in files. Picture and sound are not touched, except that stills are written again. */
export const cleanCopy = (src, out, kind) => run("ffmpeg", [...Q, "-i", src, "-map_metadata", "-1", "-map_metadata:s", "-1", "-map_chapters", "-1", ...(kind === "image" ? ["-frames:v", "1", "-q:v", "1"] : ["-map", "0:v:0?", "-map", "0:a:0?", "-c", "copy", "-fflags", "+bitexact"]), "-y", out]);
/** Chromium cannot always write AAC, which many players and sites expect. The picture is copied untouched. */
/** What a long import is doing now, for whoever shows it */
export const work = { what: "", n: 0, of: 0 };
/** Parts of one film as files of their own, to the frame. The film is decoded once for many parts: [from, to, file] in seconds. */
export async function cutParts(src, parts) {
  const fps = (await probe(src)).fps || 24;
  for (let i = 0; i < parts.length; i += 24) {
    const some = parts.slice(i, i + 24), first = Math.max(0, Math.min(...some.map((x) => x[0])) - 0.4 / fps);
    await run("ffmpeg", [...Q, "-ss", String(first), "-i", src, ...some.flatMap(([a, b, out]) => ["-ss", String(Math.max(0, a - 0.4 / fps - first)), "-t", String(b - a), "-map", "0:v:0", "-map", "0:a:0?", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "14", "-pix_fmt", "yuv420p", "-c:a", "aac", "-map_metadata", "-1", "-threads", "2", "-y", out + ".part.mp4"])]);
    for (const [, , out] of some) fs.renameSync(out + ".part.mp4", out); work.n += some.length;
  }
}
export async function toAac(file) {
  const out = file + ".aac.mp4";
  try { await run("ffmpeg", [...Q, "-i", file, "-map", "0", "-c:v", "copy", "-c:a", "aac", "-b:a", "320k", "-movflags", "+faststart", "-y", out]); fs.renameSync(out, file); } finally { try { fs.unlinkSync(out); } catch {} }
}
/** One labelled contact sheet of source frames, for looking at a clip without opening the editor. */
export async function stills(file, times, width = 480) {
  const cols = Math.min(4, times.length), args = [...Q]; const h = Math.round((width * 9) / 16 / 2) * 2;
  times.forEach((t) => args.push("-ss", String(Math.max(0, t)), "-i", file));
  const label = times.map((t, i) => `[${i}:v]trim=end_frame=1,scale=${width}:${h}:force_original_aspect_ratio=decrease,pad=${width}:${h}:(ow-iw)/2:(oh-ih)/2,setsar=1[a${i}]`);
  const layout = times.map((_, i) => `${(i % cols) * width}_${Math.floor(i / cols) * h}`).join("|");
  const tail = times.length > 1 ? `;${times.map((_, i) => `[a${i}]`).join("")}xstack=inputs=${times.length}:layout=${layout}:fill=black[o]` : ";[a0]null[o]";
  const { out } = await run("ffmpeg", [...args, "-filter_complex", label.join(";") + tail, "-map", "[o]", "-frames:v", "1", "-q:v", "4", "-f", "mjpeg", "-"]);
  return out;
}
export async function scenes(file, threshold = 10) {
  const { err } = await run("ffmpeg", ["-hide_banner", "-nostdin", "-threads", "4", "-i", file, "-an", "-vf", `scale=320:-2,scdet=threshold=${threshold}`, "-f", "null", "-"]);
  return [...err.matchAll(/lavfi\.scd\.score:\s*([\d.]+),\s*lavfi\.scd\.time:\s*([\d.]+)/g)].map((m) => ({ time: +m[2], score: +m[1] }));
}
/** Onsets and a steady beat grid, estimated from loudness changes in three bands. */
export async function beats(file) {
  const sr = 11025, hop = 128, hz = sr / hop;
  const { out } = await run("ffmpeg", [...Q, "-i", file, "-vn", "-ac", "1", "-ar", String(sr), "-f", "f32le", "-"], { max: 1e9 });
  const x = new Float32Array(out.buffer.slice(out.byteOffset, out.byteOffset + (out.length & ~3))), n = Math.floor(x.length / hop);
  const flux = new Float32Array(n); let lo = 0, mid = 0; const last = [0, 0, 0];
  for (let i = 0; i < n; i++) {
    const e = [0, 0, 0];
    for (let j = 0; j < hop; j++) { const s = x[i * hop + j]; lo += 0.08 * (s - lo); mid += 0.55 * (s - mid); e[0] += lo * lo; e[1] += (mid - lo) ** 2; e[2] += (s - mid) ** 2; }
    for (let b = 0; b < 3; b++) { const v = Math.log(1 + 1000 * e[b] / hop); flux[i] += Math.max(0, v - last[b]); last[b] = 0.6 * last[b] + 0.4 * v; }
  }
  const win = Math.round(hz * 0.4), on = new Float32Array(n); let sum = 0;
  for (let i = 0; i < n + win; i++) { if (i < n) sum += flux[i]; if (i >= 2 * win) sum -= flux[i - 2 * win]; const c = i - win; if (c >= 0 && c < n) on[c] = Math.max(0, flux[c] - (sum / Math.min(2 * win, i + 1)) * 1.1); }
  const ac = (lag) => { let s = 0; const k = Math.floor(lag), f = lag - k; for (let i = 0; i + k + 1 < n; i++) s += on[i] * (on[i + k] * (1 - f) + on[i + k + 1] * f); return s / (n - lag); };
  let best = 0, bpm = 0;
  for (let b = 60; b <= 190; b += 0.5) { const lag = (hz * 60) / b, s = (ac(lag) + 0.5 * ac(lag * 2) + 0.25 * ac(lag * 4)) * Math.exp(-0.5 * (Math.log2(b / 120) / 0.8) ** 2); if (s > best) { best = s; bpm = b; } }
  if (!bpm) return { bpm: 0, beats: [], onsets: [] };
  // Dynamic programming: follow strong onsets while staying near the tempo.
  const T = (hz * 60) / bpm, score = new Float32Array(n), from = new Int32Array(n).fill(-1), norm = Math.sqrt(on.reduce((s, v) => s + v * v, 0) / n) || 1;
  for (let i = 0; i < n; i++) { let m = 0; for (let j = Math.max(0, Math.round(i - 2 * T)); j <= i - T / 2; j++) { const s = score[j] - 60 * Math.log((i - j) / T) ** 2; if (s > m) { m = s; from[i] = j; } } score[i] = on[i] / norm + m; }
  let i = n - 1; for (let j = Math.max(0, Math.floor(n - T)); j < n; j++) if (score[j] > score[i]) i = j;
  const grid = []; for (; i >= 0; i = from[i]) grid.push(+(i / hz).toFixed(3)); grid.reverse();
  const onsets = []; for (let k = 2; k < n - 2; k++) if (on[k] > norm * 1.6 && on[k] >= on[k - 1] && on[k] >= on[k + 1] && on[k] > on[k - 2] && on[k] >= on[k + 2]) onsets.push(+(k / hz).toFixed(3));
  return { bpm: grid.length > 8 ? +(((grid.length - 1) * 60) / (grid.at(-1) - grid[0])).toFixed(1) : bpm, beats: grid, onsets };
}
/** Prepare files for addMedia operations. Folders are searched, unsupported files are reported. */
export async function describe(store, inputs) {
  const files = [], skipped = [];
  const walk = (f, depth) => { const st = fs.statSync(f, { throwIfNoEntry: false }); if (!st) skipped.push([f, "not found"]); else if (st.isDirectory()) { if (depth < 4) for (const e of fs.readdirSync(f).sort()) if (!e.startsWith(".") && (fs.statSync(path.join(f, e), { throwIfNoEntry: false })?.isDirectory() || kindOf(e))) walk(path.join(f, e), depth + 1); } else if (kindOf(f)) files.push(f); else skipped.push([f, "not a video, sound or picture"]); };
  inputs.forEach((f) => walk(path.resolve(store.dir, f), 0));
  if (files.length && !ffmpegDir()) throw new Error(FFMPEG_HELP);
  const have = new Map(Object.entries(store.read().media).map(([id, m]) => [store.toFile(m.path), id])), ops = [], known = [];
  const fresh = files.filter((f) => !have.has(f) || !known.push(have.get(f))), found = []; let next = 0; Object.assign(work, { what: "read", n: 0, of: fresh.length });
  await Promise.all(Array.from({ length: 6 }, async () => { while (next < fresh.length) { const i = next++, f = fresh[i]; try { found[i] = { op: "addMedia", path: store.toStored(f), ...(await probe(f)) }; } catch (e) { skipped.push([f, e.message]); } work.n++; } })); work.what = "";
  ops.push(...found.filter(Boolean));
  return { ops, known, skipped };
}
