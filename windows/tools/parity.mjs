// The native window reads projects with its own code (windows/app/Model.cs). This checks that it reads them exactly as model.js does.
// node windows/tools/parity.mjs [project folder ...]     build windows/tools/check first
import fs from "node:fs"; import os from "node:os"; import path from "node:path"; import { spawnSync } from "node:child_process"; import * as M from "../../plugin/studio/core/model.js";
const PROPS = Object.keys(M.PROPS), rnd = (() => { let s = 7; return (n) => { s = (s * 16807) % 2147483647; return s % n; }; })();
function made() { // a project with everything in it
  let p = M.createProject({ name: 'a "b" \\ 가\n😀', width: 1280, height: 720, fps: 30000 / 1001 }); const ops = [{ op: "addMedia", id: "v", name: "v", path: "v.mp4", kind: "video", duration: 20, fps: 25, width: 1920, height: 1080, hasAudio: true }, { op: "addMedia", id: "i", name: "i", path: "i.png", kind: "image", width: 100, height: 50 }]; let at = 0;
  for (let i = 0; i < 60; i++) { const dur = 5 + rnd(40); ops.push({ op: "addClip", id: "c" + i, track: i % 5 ? "v1" : "v2", media: i % 4 ? "v" : "i", start: at, dur, in: rnd(200), speed: [1, 2, 0.5][rnd(3)], reverse: rnd(4) === 0, ...(rnd(2) ? { pace: ["accel", "decel", "burst"][rnd(3)] } : {}), ...(rnd(3) ? {} : { transition: { type: "wipe", dur: Math.min(dur, 8) } }), keys: { [PROPS[rnd(PROPS.length)]]: [[0, 10, "in"], [2, 20, "out"], [4, 5, "inout"], [dur, 30, "hold"]] } }); at += dur + (rnd(4) ? 0 : rnd(9)); }
  return M.apply(p, ops).project;
}
let bad = 0; for (const [name, doc] of [["made up", made()], ...process.argv.slice(2).map((d) => [path.basename(d), JSON.parse(fs.readFileSync(path.join(d, "project.json"), "utf8"))])]) {
  const n = M.projectLength(doc), frames = Array.from({ length: Math.min(1500, n + 5) }, (_, i) => Math.floor((i * (n + 5)) / Math.min(1500, n + 5))), times = ["0", "12", "01:00", "1:2:3:4", "3.5s", "x", "00:00:10:12", "1;5"];
  const f = path.join(os.tmpdir(), "sas-parity.json"); fs.writeFileSync(f, JSON.stringify({ doc, frames, times })); const r = spawnSync("windows/tools/check/bin/check.exe", ["model", f], { encoding: "utf8", maxBuffer: 1e9 }); if (r.status) throw new Error(r.stdout + r.stderr); const got = JSON.parse(r.stdout);
  const js = (l) => [l.clip.id, l.k, l.transition?.type ?? null, l.transition?.u ?? 0, l.transition?.from?.clip.id ?? null, l.transition?.from?.k ?? 0, M.sourceFrame(l.clip, l.k), PROPS.map((q) => M.propAt(l.clip, q, l.k))];
  const near = (a, b) => typeof a === "number" && typeof b === "number" ? Math.abs(a - b) < 1e-6 : Array.isArray(a) && Array.isArray(b) ? a.length === b.length && a.every((x, i) => near(x, b[i])) : a === b;
  const say = (w, a, b) => { if (!near(a, b)) { bad++; if (bad < 6) console.log(name, w, JSON.stringify(a)?.slice(0, 300), JSON.stringify(b)?.slice(0, 300)); } };
  frames.forEach((x, i) => { say("frame " + x, M.layersAt(doc, x).map(js), got.layers[i]); say("code " + x, M.timecode(x, doc.settings.fps), got.codes[i]); }); say("length", n, got.length); say("times", times.map((t) => M.parseTimecode(t, doc.settings.fps)), got.times);
  say("audible", M.audibleClips(doc).map((c) => c.id ?? c.clip?.id).sort(), got.audible.sort()); if (JSON.stringify(got.back) !== JSON.stringify(doc)) { bad++; console.log(name, "JSON does not survive"); } console.log(name, frames.length, "frames compared");
}
console.log(bad ? bad + " differences" : "same"); process.exit(bad ? 1 : 0);
