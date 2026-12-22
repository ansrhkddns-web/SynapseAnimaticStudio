// The animatic: a plain JSON description of a film in shots. Claude (or any tool) writes it, the studio applies it,
// and either side can send a newer one. Loading is a three-way merge: what changed in the file since last time is applied,
// what the user changed by hand stays, and where both changed the same thing the user wins and the report says so.
import fs from "node:fs";
import path from "node:path";
import * as M from "./model.js";
import * as Media from "./media.js";

export const VERSION = 1;
const KINDS = { shots: "video", sound: "audio", titles: "text" };
const TEXT_FIELDS = ["label", "note", "prompt", "words"], PLAIN = [...TEXT_FIELDS, "color", "pace", "reverse", "blend", "fit", "disabled"], RICH = ["props", "keys", "transition", "fadeIn", "fadeOut", "text"];
const ITEM = new Set(["id", "track", "start", "dur", "file", "takes", "in", "speed", "mute", ...PLAIN, ...RICH]);
const TOP = new Set(["animatic", "name", "width", "height", "fps", "units", "rev", "partial", "remove", "markers", "answers", "requests", "$schema", ...Object.keys(KINDS)]);
const fail = (m) => { throw new M.EditError(m); };
const sorted = (v) => (Array.isArray(v) ? v.map(sorted) : v && typeof v === "object" ? Object.fromEntries(Object.keys(v).sort().map((k) => [k, sorted(v[k])])) : v);
const same = (a, b) => JSON.stringify(sorted(a ?? null)) === JSON.stringify(sorted(b ?? null));
const r4 = (n) => Math.round(n * 1e4) / 1e4;
const state = (s) => path.join(s.aux, "animatic.json");

/** Every clip in one comparable form. All times are frames. */
function norm(p) {
  const out = {};
  for (const [id, c] of Object.entries(p.clips)) {
    const x = { track: c.track, time: [c.start, c.dur] };
    if (c.media) { x.media = c.media; x.src = [r4(c.in || 0), r4(M.speedOf(c))]; }
    for (const k of [...PLAIN, "props", "keys", "transition", "fadeIn", "fadeOut"]) if (c[k] !== undefined && !(k === "props" && !Object.keys(c[k]).length)) x[k] = c[k];
    if (c.sound === false) x.mute = true;
    if (c.text) x.text = Object.fromEntries(Object.entries(c.text).filter(([k, v]) => k === "text" || v !== M.TEXT_DEFAULT[k]));
    out[id] = x;
  }
  return out;
}

/** Read a file or an object. Says exactly which entry is wrong. */
export function parse(input) {
  let d = input; if (typeof input === "string") { try { d = JSON.parse(input.replace(/^\uFEFF/, "")); } catch (e) { fail("This is not valid JSON: " + e.message); } }
  if (!d || typeof d !== "object" || Array.isArray(d) || !d.animatic) fail('Not an animatic. The file needs "animatic": 1 and a "shots" list');
  if (d.animatic > VERSION) fail("This animatic was made for a newer version of the studio");
  for (const k of Object.keys(d)) if (!TOP.has(k)) fail(`Unknown key "${k}". Use: ${[...TOP].join(", ")}`);
  if (d.units && !["seconds", "frames"].includes(d.units)) fail('"units" must be "seconds" or "frames"');
  const seen = new Set();
  for (const sec of Object.keys(KINDS)) {
    if (d[sec] === undefined) continue; if (!Array.isArray(d[sec])) fail(`"${sec}" must be a list`);
    d[sec].forEach((x, i) => {
      const at = `${sec}[${i}]${x?.id ? ` "${x.id}"` : ""}`; if (!x || typeof x !== "object") fail(`${at} must be an object`);
      if (typeof x.id !== "string" || !/^[A-Za-z0-9][\w-]{0,39}$/.test(x.id) || x.id in {}) fail(`${at} needs an "id" of letters, digits, _ or -. Keep the same id for the same shot in every version`);
      if (seen.has(x.id)) fail(`${at}: this id is used twice`); seen.add(x.id);
      for (const k of Object.keys(x)) if (!ITEM.has(k)) fail(`${at}: unknown field "${k}". Use: ${[...ITEM].join(", ")}`);
      for (const k of ["start", "dur", "in", "speed"]) if (x[k] != null && !(Number.isFinite(x[k]) && x[k] >= 0)) fail(`${at}: "${k}" must be a number, 0 or more`);
      if (x.dur === 0) fail(`${at}: "dur" must be more than 0`);
    });
  }
  for (const a of d.answers || []) if (a.state && !["open", "doing", "review"].includes(a.state)) fail("Only the user marks a request done");
  return d;
}

/** Turn the document into the comparable form, on the project's frames. */
function resolve(p, d, idOf) {
  const fps = p.settings.fps, inFrames = d.units === "frames", len = (v) => (inFrames ? v : v * fps), out = {}, tracks = [];
  for (const [sec, kind] of Object.entries(KINDS)) {
    const list = d[sec] || [], end = {}, first = Object.entries(p.tracks).filter(([, t]) => t.kind === kind).sort((a, b) => a[1].order - b[1].order)[0]?.[0] || kind[0] + "1";
    list.forEach((x, i) => {
      const now = p.clips[x.id], track = x.track || (d.partial && now?.track) || first, y = { track };
      if (p.tracks[track] ? p.tracks[track].kind !== kind : tracks.some((t) => t.id === track && t.kind !== kind)) fail(`"${x.id}": track "${track}" is not a ${kind} track`);
      if (!p.tracks[track] && !tracks.some((t) => t.id === track)) tracks.push({ op: "addTrack", id: track, kind, name: track.toUpperCase() });
      const file = x.file ? idOf(x.file) : null, m = file && p.media[file]; if (x.file !== undefined) y.media = file || undefined;
      const given = x.start != null || x.dur != null || !d.partial;
      if (given) {
        const a = x.start != null ? len(x.start) : d.partial && now ? now.start : end[track] ?? 0, next = list.slice(i + 1).find((n) => (n.track || first) === track);
        let b = x.dur != null ? a + len(x.dur) : d.partial && now ? a + now.dur : next?.start != null ? len(next.start) : m && m.kind !== "image" ? a + (m.duration * fps - len(x.in || 0)) / (x.speed || 1) : null;
        if (b === null) { if (x.file && !file && !now) { d.skip = [...(d.skip || []), x.id]; return; } fail(`"${x.id}" needs "dur"`); } const s = Math.round(a), e = Math.max(s + 1, x.dur == null && m && m.kind !== "image" && next?.start == null ? Math.floor(b + 1e-6) : Math.round(b)); y.time = [s, e - s]; end[track] = b;
      }
      if (file ? !d.partial || x.in !== undefined || x.speed !== undefined || !now : x.in !== undefined || x.speed !== undefined) { const old = now?.media ? [now.in || 0, M.speedOf(now)] : [0, 1]; y.src = [r4(x.in != null ? len(x.in) : d.partial ? old[0] : 0), r4(x.speed ?? (d.partial ? old[1] : 1))]; }
      for (const k of [...PLAIN, ...RICH]) if (x[k] !== undefined && x[k] !== null && x[k] !== "" && x[k] !== false) y[k] = x[k]; else if (d.partial && x[k] !== undefined) y[k] = null;
      if (y.pace === "even") delete y.pace; if (y.blend === "normal") delete y.blend;
      if (y.fadeIn) y.fadeIn = Math.round(len(y.fadeIn)); if (y.fadeOut) y.fadeOut = Math.round(len(y.fadeOut));
      if (y.transition) y.transition = { type: y.transition.type, dur: Math.max(1, Math.round(y.transition.dur ? len(y.transition.dur) : 12)) };
      if (y.keys) y.keys = Object.fromEntries(Object.entries(y.keys).map(([k, L]) => [k, L.map(([f, v, e]) => [Math.round(len(f)), v, e || "linear"])]));
      if (x.mute) y.mute = true; else if (d.partial && x.mute === false) y.mute = null;
      if (kind === "text") { const t = typeof y.text === "string" ? { text: y.text } : y.text; if (t?.text) y.text = Object.fromEntries(Object.entries(t).filter(([k, v]) => k === "text" || v !== M.TEXT_DEFAULT[k])); else if (!now) fail(`"${x.id}" needs "text"`); } else if (y.text) fail(`"${x.id}": put text on screen in "titles", spoken words in "words"`);
      y.takes = (x.takes || []).map(idOf); out[x.id] = y;
    });
  }
  return { items: out, tracks };
}

const WHAT = { time: "time", src: "part of the source", media: "picture", track: "track" };
/**
 * Apply an animatic. `root` is the folder relative files start from. force: the file wins where both sides changed.
 * Returns a report for the sender: what was applied, what was kept, what the user should be asked.
 */
export async function load(store, input, { by = "claude", root = store.dir, force = false, label } = {}) {
  const d = parse(input), files = [...new Set(Object.keys(KINDS).flatMap((s) => (d[s] || []).flatMap((x) => [x.file, ...(x.takes || [])])).filter(Boolean))], part = await pieces(store, files, root), abs = (f) => part.get(f) || path.resolve(root, f);
  const missing = files.filter((f) => !Media.kindOf(abs(f)) || !fs.statSync(abs(f), { throwIfNoEntry: false })?.isFile()), found = await Media.describe(store, files.filter((f) => !missing.includes(f)).map(abs)), bad = [...missing.map((f) => [f, "not found or not a video, sound or picture"]), ...found.skipped];
  let p = store.read(); const setup = [], S = p.settings, fresh = !Object.keys(p.clips).length;
  if (fresh) { const s = {}; for (const k of ["width", "height", "fps"]) if (d[k] && d[k] !== S[k]) s[k] = d[k]; if (Object.keys(s).length) setup.push({ op: "settings", ...s }); if (d.name) setup.push({ op: "rename", name: d.name }); }
  else if (d.fps && d.fps !== S.fps && d.units === "frames") fail(`This animatic counts frames at ${d.fps} fps, but the project runs at ${S.fps} fps`);
  p = M.apply(p, [...setup, ...found.ops]).project;
  const byFile = new Map(Object.entries(p.media).map(([id, m]) => [store.toFile(m.path), id])), idOf = (f) => byFile.get(abs(f)) || null;
  const { items, tracks } = resolve(p, d, idOf), now = norm(p), saved = readState(store), base = d.rev != null ? norm(at(store, d.rev)) : saved;
  const place = {}, rep = { added: [], changed: [], removed: [], kept: [], deleted: [], missing: bad.map(([f, why]) => `${f}: ${why}`) }, seen = { ...base }, applied = [];
  for (const [id, y] of Object.entries(items)) {
    const { takes, ...want } = y, c = now[id], b = base[id];
    if (!c) {
      if (b && !force) { if (!d.partial && Object.keys({ ...want, ...b }).every((k) => same(want[k], b[k]))) rep.deleted.push(id); else rep.kept.push([id, ["deleted by the user"]]); continue; }
      if (!want.time) fail(`"${id}" is not in the project, so it needs "dur"`);
      place[id] = clip(want, takes); rep.added.push(id); seen[id] = want; continue;
    }
    const f = {}, lost = [];
    for (const k of new Set([...Object.keys(want), ...(d.partial ? [] : Object.keys(c))])) {
      const v = want[k] ?? null, cur = c[k] ?? null, old = b?.[k] ?? null;
      if (same(v, cur)) continue;
      if (k === "media" && !v && y.media === undefined && bad.length) continue; // a missing file never empties a shot
      if (k === "src" && !("media" in f) && !want.media && !c.media) continue;
      if (b && same(v, old) && !force) { if (!d.partial || k in want) (seen[id] = { ...seen[id] })[k] = old; continue; } // only the user changed it
      if (!force && (b ? !same(cur, old) : by === "claude")) { lost.push(WHAT[k] || k); if (k === "media" && v) (takes.includes(v) || takes.push(v)); (seen[id] = { ...seen[id] })[k] = v; continue; }
      f[k] = v; applied.push([id, k]);
    }
    if (lost.includes("picture") && "src" in f) { delete f.src; applied.splice(applied.findIndex((x) => x[0] === id && x[1] === "src"), 1); }
    const newTakes = takes.filter((t) => t && t !== p.clips[id].media && !p.clips[id].takes?.includes(t));
    if (Object.keys(f).length || newTakes.length) { place[id] = clip(f, takes); rep.changed.push([id, [...Object.keys(f).map((k) => WHAT[k] || k), ...(newTakes.length ? ["takes"] : [])]]); }
    if (lost.length) rep.kept.push([id, lost]);
    seen[id] = { ...(seen[id] || {}), ...f };
  }
  const gone = d.partial ? d.remove || [] : Object.keys(base).filter((id) => !items[id] && now[id]);
  for (const id of gone) if (now[id]) { if (force || !base[id] || same(now[id], base[id])) { place[id] = null; rep.removed.push(id); delete seen[id]; } else rep.kept.push([id, ["the file dropped it, but the user changed it"]]); }
  const ops = [...setup, ...found.ops.map((o) => ({ id: idOf(store.toFile(o.path)), ...o })), ...tracks, ...(Object.keys(place).length ? [{ op: "place", clips: place }] : []), ...(d.markers || []).map((m, i) => ({ op: "setMarker", id: m.id || "am" + i, at: Math.round(d.units === "frames" ? m.at : m.at * p.settings.fps), label: m.label, kind: m.kind }))];
  let r = { rev: p.rev, changed: false };
  if (ops.length) { try { r = await store.edit(ops, { by, label: label || "animatic" }); } catch (e) { if (/overlap/.test(e.message) && !fresh) fail(`${e.message.replace(/^Operation.*?: /, "")}. The times in the file no longer fit the times the user set. Nothing was changed. Read the current animatic, make your change in that, and send it back.`); throw e; } }
  // Remember what was really stored (a short source is held to its length), so the next load does not mistake it for a hand edit.
  const after = norm(store.read()); for (const id of rep.added) seen[id] = after[id]; for (const [id, k] of applied) seen[id][k] = after[id][k];
  fs.mkdirSync(store.aux, { recursive: true }); fs.writeFileSync(state(store), JSON.stringify({ rev: r.rev, items: seen }));
  if (d.answers?.length) r = { ...r, ...(await store.edit(d.answers.map(({ id, state, reply }) => ({ op: "setRequest", id, state, reply })), { by, label: "answer" })) };
  return { rev: r.rev, ...rep };
}
/** "reel.mp4#t=12.5,15" means that part of a longer file. It is cut out, so every shot and take has a file of its own. */
async function pieces(store, files, root) {
  const out = new Map(), jobs = new Map();
  for (const f of files) {
    const m = /^(.+)#t=(\d+(?:\.\d+)?),(\d+(?:\.\d+)?)$/.exec(f), src = m && path.resolve(root, m[1]), st = src && fs.statSync(src, { throwIfNoEntry: false }); if (!m || !st?.isFile() || Media.kindOf(src) !== "video") continue;
    const a = +m[2], b = +m[3]; if (b <= a) fail(`"${f}": the part must end after it begins`); const to = path.join(store.dir, "media", "parts", `${path.basename(src, path.extname(src))} ${a}-${b} ${st.size.toString(36)}.mp4`);
    if (!fs.existsSync(to)) jobs.set(src, [...(jobs.get(src) || []), [a, b, to]]); out.set(f, to);
  }
  if (jobs.size) fs.mkdirSync(path.join(store.dir, "media", "parts"), { recursive: true }); Object.assign(Media.work, { what: jobs.size ? "cut" : "", n: 0, of: [...jobs.values()].reduce((n, L) => n + L.length, 0) }); await Promise.all([...jobs].map(([src, L]) => Media.cutParts(src, L.sort((x, y) => x[0] - y[0])))); return out;
}
export const lastRev = (s) => { try { return JSON.parse(fs.readFileSync(state(s), "utf8")).rev; } catch { return 0; } };
const readState = (s) => { try { return JSON.parse(fs.readFileSync(state(s), "utf8")).items; } catch { return {}; } };
function clip(f, takes) {
  const { time, src, media, mute, ...x } = f, c = { ...x, takes: takes.filter(Boolean) };
  if (time) [c.start, c.dur] = time; if (media !== undefined) c.media = media; if (src) [c.in, c.speed] = src; if (mute !== undefined) c.sound = mute ? false : null;
  return c;
}
/** The project as it was at a revision. */
function at(store, rev) {
  let p = store.read(); if (rev > p.rev) fail(`There is no revision ${rev} yet`);
  for (const h of store.history().reverse()) { if (h.rev <= rev) break; p = M.patch(p, h.diff, h.undoes ? 1 : -1); }
  return p;
}

/** The project as an animatic, in frames, so nothing is lost on the way back. */
export function dump(store, { p = store.read(), only, rename, prompts = true, requests = true } = {}) {
  const N = norm(p), d = { animatic: VERSION, name: p.name, width: p.settings.width, height: p.settings.height, fps: p.settings.fps, units: "frames", rev: p.rev, shots: [], sound: [], titles: [] }, name = (id) => (rename ? rename(id) : p.media[id]?.path);
  for (const [id, x] of Object.entries(N).sort((a, b) => a[1].time[0] - b[1].time[0])) {
    if (only && !only.has(id)) continue; const { time, media, src, track, prompt, ...rest } = x, kind = p.tracks[track].kind, sec = Object.keys(KINDS).find((k) => KINDS[k] === kind);
    d[sec].push({ id, track, start: time[0], dur: time[1], ...(media ? { file: name(media), ...(src[0] ? { in: src[0] } : {}), ...(src[1] !== 1 ? { speed: src[1] } : {}) } : {}), ...rest, ...(prompt && prompts ? { prompt } : {}), ...(p.clips[id].takes?.length && !rename ? { takes: p.clips[id].takes.map(name) } : {}) });
  }
  const mk = Object.entries(p.markers).filter(([, m]) => m.kind !== "beat"); if (mk.length && !only) d.markers = mk.map(([id, m]) => ({ id, at: m.at, label: m.label, kind: m.kind }));
  if (requests) d.requests = Object.entries(p.requests).filter(([, r]) => r.state !== "done").map(([id, r]) => ({ id, shots: r.clips, state: r.state, at: r.at, text: r.text, tags: r.tags, pin: r.pin, thread: r.thread }));
  for (const k of ["sound", "titles"]) if (!d[k].length) delete d[k]; return d;
}
/** What changed since a revision, shot by shot, and by whom. */
export function changes(store, rev) {
  const p = store.read(), a = norm(at(store, rev)), b = norm(p), L = store.history().filter((h) => h.rev > rev), out = { rev: p.rev, added: [], removed: [], changed: {}, by: [...new Set(L.map((h) => h.by))] };
  for (const id of new Set([...Object.keys(a), ...Object.keys(b)])) { if (!a[id]) out.added.push(id); else if (!b[id]) out.removed.push(id); else { const f = [...new Set([...Object.keys(a[id]), ...Object.keys(b[id])])].filter((k) => !same(a[id][k], b[id][k])); if (f.length) out.changed[id] = Object.fromEntries(f.map((k) => [WHAT[k] || k, [a[id][k] ?? null, b[id][k] ?? null]])); } }
  return out;
}

/**
 * A folder someone else can open: animatic.json and copies of the files it uses, named after the shots.
 * No folder names, no embedded metadata (cameras and generators write some), no history, no requests, and prompts only when asked.
 */
export async function pack(store, dir, { prompts = false } = {}) {
  const p = store.read(), names = new Map(); fs.mkdirSync(path.join(dir, "media"), { recursive: true });
  for (const [id, c] of Object.entries(p.clips).sort((a, b) => a[1].start - b[1].start)) if (c.media && !names.has(c.media)) { const m = p.media[c.media], e = path.extname(m.path).toLowerCase(); names.set(c.media, `media/${id}${m.kind === "image" ? (/^\.jpe?g$/.test(e) ? ".jpg" : ".png") : e}`); }
  for (const [id, f] of names) await Media.cleanCopy(store.toFile(p.media[id].path), path.join(dir, f), p.media[id].kind);
  const d = dump(store, { p, rename: (id) => names.get(id), prompts, requests: false }); delete d.rev; fs.writeFileSync(path.join(dir, "animatic.json"), JSON.stringify(d, null, 1)); return { dir, files: names.size };
}
