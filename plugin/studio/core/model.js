// Project model: pure functions shared by the editor UI, the local server and the MCP server.
// All timeline positions are integer frames at settings.fps. Source positions (`in`, `span`) are
// measured in the same unit: source seconds * fps, and may be fractional.

export const FORMAT = 1;
export const COLLECTIONS = ["media", "tracks", "clips", "markers", "requests"];
export const EASES = ["linear", "in", "out", "inout", "hold"];
export const PACES = ["even", "accel", "decel", "burst"];
export const TRANSITIONS = ["dissolve", "dip", "flash", "wipe", "slide", "zoom", "blur"];
export const BLENDS = ["normal", "add", "screen", "multiply", "overlay"];
export const REQUEST_STATES = ["open", "doing", "review", "done"];

/** Animatable clip properties: [default, min, max] */
export const PROPS = {
  x: [0, -400, 400], y: [0, -400, 400], scale: [100, 1, 2000], rot: [0, -3600, 3600], opacity: [100, 0, 100],
  cropL: [0, 0, 100], cropR: [0, 0, 100], cropT: [0, 0, 100], cropB: [0, 0, 100],
  exposure: [0, -4, 4], contrast: [0, -100, 100], sat: [100, 0, 300], temp: [0, -100, 100], tint: [0, -100, 100],
  shadows: [0, -100, 100], highlights: [0, -100, 100], vignette: [0, 0, 100], grain: [0, 0, 100], blur: [0, 0, 100],
  gain: [0, -60, 24], pan: [0, -100, 100],
};
export const TEXT_DEFAULT = { text: "", font: "Wanted Sans Variable", size: 6, weight: 700, color: "#ffffff", align: "center", box: 0, boxColor: "#000000", stroke: 0, strokeColor: "#000000", shadow: 40, track: 0, line: 1.3, anim: "none" };
export const TEXT_ANIMS = ["none", "fade", "rise", "type", "words", "pop"];

export class EditError extends Error {}
const fail = (m) => { throw new EditError(m); };
const isObj = (v) => v && typeof v === "object" && !Array.isArray(v);
const clone = (v) => (v === undefined ? undefined : JSON.parse(JSON.stringify(v)));
const int = (v, name) => (Number.isFinite(v) ? Math.round(v) : fail(`${name} must be a number of frames`));
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

export function newId(prefix, has) {
  for (;;) {
    const id = prefix + Math.random().toString(36).slice(2, 8);
    if (!has?.[id]) return id;
  }
}

export function createProject({ name = "Untitled", width = 1920, height = 1080, fps = 24, sampleRate = 48000 } = {}) {
  return {
    format: FORMAT, id: newId("p"), name, rev: 0,
    settings: { width, height, fps, sampleRate, background: "#000000" },
    media: {}, clips: {}, markers: {}, requests: {},
    tracks: {
      v1: { kind: "video", name: "V1", order: 0 },
      v2: { kind: "video", name: "V2", order: 1 },
      t1: { kind: "text", name: "T1", order: 2 },
      a1: { kind: "audio", name: "A1", order: 0 },
      a2: { kind: "audio", name: "A2", order: 1 },
    },
  };
}

/* ---------- reading ---------- */

export const clipsOf = (p, track) => Object.entries(p.clips).filter(([, c]) => c.track === track).map(([id, c]) => ({ id, ...c })).sort((a, b) => a.start - b.start);
export const endOf = (c) => c.start + c.dur;
export const projectLength = (p) => Object.values(p.clips).reduce((m, c) => Math.max(m, endOf(c)), 0);
/** Bottom-to-top list of picture tracks. */
export const pictureTracks = (p) => Object.entries(p.tracks).filter(([, t]) => t.kind !== "audio").map(([id, t]) => ({ id, ...t })).sort((a, b) => a.order - b.order);
export const audioTracks = (p) => Object.entries(p.tracks).filter(([, t]) => t.kind === "audio").map(([id, t]) => ({ id, ...t })).sort((a, b) => a.order - b.order);
export const mediaFrames = (p, id) => { const m = p.media[id]; return !m ? 0 : m.kind === "image" ? Infinity : (m.duration || 0) * p.settings.fps; };

const RATE = { accel: (u) => 0.9 + 1.9 * u ** 2.2, decel: (u) => 0.9 + 1.9 * (1 - u) ** 2.2, burst: (u) => 0.85 + 1.9 * Math.exp(-(((u - 0.48) / 0.17) ** 2)) };
const curves = new Map();
/** Cumulative share of the source used before each output frame, 0..1. */
export function paceCurve(n, pace) {
  const f = RATE[pace];
  if (!f) return null;
  const key = n + pace;
  let c = curves.get(key);
  if (!c) {
    c = new Float64Array(n + 1);
    for (let i = 0; i < n; i++) c[i + 1] = c[i] + f((i + 0.5) / n);
    for (let i = 1; i <= n; i++) c[i] /= c[n] || 1;
    c[n] = 1;
    if (curves.size > 400) curves.clear();
    curves.set(key, c);
  }
  return c;
}
/** Source frame shown at `k` frames after the clip start. k may run outside 0..dur (transitions, held tails). */
export function sourceFrame(c, k) {
  const n = c.dur, span = c.span ?? n;
  let u;
  const curve = paceCurve(n, c.pace);
  if (!curve) u = k / n;
  else if (k <= 0) u = k * curve[1];
  else if (k >= n) u = 1 + (k - n) * (1 - curve[n - 1]);
  else { const i = Math.floor(k); u = curve[i] + (curve[i + 1] - curve[i]) * (k - i); }
  return c.reverse ? c.in + span * (1 - u) - span / n : c.in + span * u;
}
export const speedOf = (c) => (c.span ?? c.dur) / c.dur;

const ease = { linear: (u) => u, in: (u) => u * u * u, out: (u) => 1 - (1 - u) ** 3, inout: (u) => (u < 0.5 ? 4 * u ** 3 : 1 - (-2 * u + 2) ** 3 / 2), hold: () => 0 };
/** Value of an animatable property at clip-local frame k. Keyframes: [[frame, value, ease], ...] */
export function propAt(c, name, k) {
  const keys = c.keys?.[name];
  if (!keys?.length) return c.props?.[name] ?? PROPS[name][0];
  if (k <= keys[0][0]) return keys[0][1];
  for (let i = 1; i < keys.length; i++) {
    const [f1, v1] = keys[i];
    if (k < f1) { const [f0, v0, e] = keys[i - 1]; return v0 + (v1 - v0) * (ease[e] || ease.linear)((k - f0) / (f1 - f0)); }
  }
  return keys[keys.length - 1][1];
}

/** What to draw at a frame, bottom to top. A transition keeps the previous clip running under/over the new one. */
export function layersAt(p, frame) {
  const out = [];
  for (const t of pictureTracks(p)) {
    if (t.hidden) continue;
    const list = clipsOf(p, t.id), i = list.findIndex((c) => frame >= c.start && frame < endOf(c));
    if (i < 0) continue;
    const c = list[i], k = frame - c.start, tr = c.transition;
    if (tr && k < tr.dur) {
      const prev = list[i - 1], joined = prev && endOf(prev) === c.start;
      out.push({ clip: c, k, transition: { type: tr.type, u: (k + 1) / (tr.dur + 1), from: joined ? { clip: prev, k: frame - prev.start } : null } });
    } else out.push({ clip: c, k });
  }
  return out;
}
/** Audible clips: clips on audio tracks, plus the sound of video clips. Solo wins over mute. */
export function audibleClips(p) {
  const solo = Object.values(p.tracks).some((t) => t.solo);
  return Object.entries(p.clips).filter(([, c]) => {
    const t = p.tracks[c.track], m = p.media[c.media];
    return t && m && c.sound !== false && (m.kind === "audio" || m.hasAudio) && !(solo ? !t.solo : t.muted);
  }).map(([id, c]) => ({ id, ...c }));
}

/* ---------- editing ---------- */

const CLIP_FIELDS = ["label", "note", "prompt", "words", "wordsAlt", "color", "pace", "reverse", "blend", "fit", "sound", "fadeIn", "fadeOut", "disabled"];

function needClip(p, id) { return p.clips[id] || fail(`No clip "${id}"`); }
function needTrack(p, id) { const t = p.tracks[id] || fail(`No track "${id}"`); if (t.locked) fail(`Track "${t.name || id}" is locked`); return t; }
function unlocked(p, id) { const c = needClip(p, id); needTrack(p, c.track); return c; }
function fits(p, track, mediaId, text) {
  const t = needTrack(p, track), m = mediaId ? p.media[mediaId] || fail(`No media "${mediaId}"`) : null;
  if (text ? t.kind !== "text" : t.kind === "text") fail(`Track "${t.name || track}" holds ${t.kind} clips`);
  if (m && t.kind === "audio" && m.kind !== "audio" && !m.hasAudio) fail(`"${m.name}" has no sound`);
  if (m && t.kind === "video" && m.kind === "audio") fail(`"${m.name}" is sound only, use an audio track`);
}
/** Keep the used range inside the source. */
function clampSource(p, c) {
  if (!c.media) { c.in = 0; delete c.span; return; }
  const total = mediaFrames(p, c.media);
  c.in = Math.max(0, c.in || 0);
  if (total === Infinity || !total) return;
  c.span = clamp(c.span ?? c.dur, 0, total);
  c.in = clamp(c.in, 0, total - c.span);
}
function cleanProps(props, k) {
  for (const [n, v] of Object.entries(props)) {
    const d = PROPS[n] || fail(`Unknown property "${n}". Use one of: ${Object.keys(PROPS).join(", ")}`);
    if (!Number.isFinite(v)) fail(`${k}.${n} must be a number`);
    props[n] = clamp(v, d[1], d[2]);
  }
  return props;
}
function setFields(p, c, f) {
  for (const [k, v] of Object.entries(f)) {
    if (k === "props") c.props = cleanProps({ ...c.props, ...Object.fromEntries(Object.entries(v).filter(([, x]) => x !== null)) }, "props"), Object.entries(v).forEach(([n, x]) => x === null && delete c.props[n]);
    else if (k === "keys") {
      c.keys = { ...c.keys };
      for (const [n, list] of Object.entries(v)) {
        const d = PROPS[n] || fail(`Unknown property "${n}"`);
        if (!list?.length) { delete c.keys[n]; continue; }
        const m = new Map();
        for (const [fr, val, e] of list) { if (!Number.isFinite(fr) || !Number.isFinite(val)) fail(`Bad keyframe for ${n}`); m.set(Math.round(fr), [Math.round(fr), clamp(val, d[1], d[2]), EASES.includes(e) ? e : "linear"]); }
        c.keys[n] = [...m.values()].sort((a, b) => a[0] - b[0]);
      }
      if (!Object.keys(c.keys).length) delete c.keys;
    } else if (k === "text") { if (!c.text) fail("Not a text clip"); c.text = { ...c.text, ...v }; if (!TEXT_ANIMS.includes(c.text.anim)) c.text.anim = "none"; }
    else if (k === "transition") {
      if (!v) { delete c.transition; continue; }
      if (!TRANSITIONS.includes(v.type)) fail(`Unknown transition "${v.type}". Use one of: ${TRANSITIONS.join(", ")}`);
      c.transition = { type: v.type, dur: clamp(int(v.dur ?? 12, "transition.dur"), 1, c.dur) };
    } else if (k === "speed") { if (!(v >= 0 && v <= 100)) fail("speed must be 0..100"); c.span = c.dur * v; }
    else if (k === "in" || k === "span") { if (!Number.isFinite(v) || v < 0) fail(`${k} must be 0 or more`); c[k] = v; }
    else if (k === "pace") { if (!PACES.includes(v)) fail(`pace must be one of: ${PACES.join(", ")}`); if (v === "even") delete c.pace; else c.pace = v; }
    else if (k === "blend") { if (!BLENDS.includes(v)) fail(`blend must be one of: ${BLENDS.join(", ")}`); if (v === "normal") delete c.blend; else c.blend = v; }
    else if (CLIP_FIELDS.includes(k)) { if (v === null || v === undefined || v === "") delete c[k]; else c[k] = v; }
    else fail(`Clip field "${k}" cannot be set here`);
  }
  if (c.transition) c.transition = { ...c.transition, dur: Math.min(c.transition.dur, c.dur) };
}
/** Cut the head (n > 0 removes frames, n < 0 reveals) while the rest of the picture stays where it was. */
function cutHead(p, c, n) {
  if (n < 0 && c.media) {
    const room = c.reverse ? mediaFrames(p, c.media) - (c.in + c.span) : c.in, v = speedOf(c);
    if (v > 0) n = Math.max(n, -Math.floor(room / v + 1e-6));
  }
  n = clamp(n, -c.start, c.dur - 1);
  if (!n) return 0;
  const s0 = sourceFrame({ ...c, reverse: false }, n), span = c.span ?? c.dur, used = s0 - c.in;
  if (c.media) { if (!c.reverse) c.in = Math.max(0, s0); c.span = Math.max(0, span - used); }
  c.start += n; c.dur -= n;
  if (c.keys) for (const k in c.keys) c.keys[k] = shiftKeys(c.keys[k], -n, c, k);
  return n;
}
function cutTail(p, c, n) { // n > 0 removes frames, n < 0 reveals
  if (n < 0 && c.media) {
    const room = c.reverse ? c.in : mediaFrames(p, c.media) - (c.in + c.span), v = speedOf(c);
    if (v > 0) n = Math.max(n, -Math.floor(room / v + 1e-6));
  }
  n = Math.min(n, c.dur - 1);
  if (!n) return 0;
  const span = c.span ?? c.dur, at = sourceFrame({ ...c, reverse: false }, c.dur - n) - c.in;
  if (c.media) { if (c.reverse) c.in = Math.max(0, c.in + span - at); c.span = Math.max(0, at); }
  c.dur -= n;
  if (c.transition) c.transition = { ...c.transition, dur: Math.min(c.transition.dur, c.dur) };
  return n;
}
function shiftKeys(list, by, c, name) {
  const moved = list.map(([f, v, e]) => [f + by, v, e]);
  if (moved.every(([f]) => f < 0)) return [[0, moved[moved.length - 1][1], "linear"]];
  return moved;
}
function splitAt(p, id, frame) {
  const c = needClip(p, id);
  if (frame <= c.start || frame >= endOf(c)) return null;
  const right = clone(c), k = frame - c.start, rid = newId("c", p.clips);
  // An eased clip becomes two evenly paced halves only if the curve cannot be kept: sample both sides so the picture is unchanged at the cut.
  cutTail(p, c, c.dur - k);
  cutHead(p, right, k);
  if (c.pace) { delete c.pace; delete right.pace; }
  delete right.transition; delete c.fadeOut; delete right.fadeIn;
  p.clips[rid] = right;
  return rid;
}
/** Clear [from, to) on a track so something can be placed there. */
function clearRange(p, track, from, to, except = new Set()) {
  for (const c of clipsOf(p, track)) {
    if (except.has(c.id) || endOf(c) <= from || c.start >= to) continue;
    const x = p.clips[c.id];
    if (c.start < from && endOf(c) > to) { const r = splitAt(p, c.id, from); cutHead(p, p.clips[r], to - from); }
    else if (c.start < from) cutTail(p, x, endOf(c) - from);
    else if (endOf(c) > to) cutHead(p, x, to - c.start);
    else delete p.clips[c.id];
  }
}
function openGap(p, tracks, at, n) {
  for (const id of tracks) {
    const over = clipsOf(p, id).find((c) => c.start < at && endOf(c) > at);
    if (over) splitAt(p, over.id, at);
  }
  for (const c of Object.values(p.clips)) if (tracks.has(c.track) && c.start >= at) c.start += n;
}
/** Close [at, at+n) on tracks; refuses if a clip would collide. */
function closeGap(p, tracks, at, n) {
  for (const c of Object.values(p.clips)) if (tracks.has(c.track) && c.start >= at + n) c.start -= n;
}
const rippleTracks = (p, own, all) => new Set(Object.keys(p.tracks).filter((id) => !p.tracks[id].locked && (id === own || (all && !clipsOf(p, id).some(() => false)))));

const OPS = {
  rename: (p, o) => { p.name = String(o.name || "").trim() || fail("name is empty"); },
  settings: (p, o) => {
    const { op, ...s } = o;
    for (const k of Object.keys(s)) if (!(k in p.settings)) fail(`Unknown setting "${k}"`);
    if (s.fps && s.fps !== p.settings.fps && Object.keys(p.clips).length) fail("fps can only change while the timeline is empty");
    for (const k of ["width", "height"]) if (s[k] !== undefined) s[k] = clamp(Math.round(s[k] / 2) * 2, 64, 7680);
    p.settings = { ...p.settings, ...s };
  },
  addMedia: (p, o) => {
    const { op, id = newId("m", p.media), ...m } = o;
    if (!m.path || !["video", "audio", "image"].includes(m.kind)) fail("addMedia needs path and kind (video, audio, image)");
    p.media[id] = { name: m.path.split(/[\\/]/).pop(), added: new Date().toISOString(), ...m };
    return id;
  },
  setMedia: (p, o) => { const { op, id, ...m } = o; if (!p.media[id]) fail(`No media "${id}"`); p.media[id] = { ...p.media[id], ...m }; for (const c of Object.values(p.clips)) if (c.media === id) clampSource(p, c); },
  removeMedia: (p, o) => {
    if (!p.media[o.id]) fail(`No media "${o.id}"`);
    if (Object.values(p.clips).some((c) => c.media === o.id)) fail(`"${p.media[o.id].name}" is used on the timeline`);
    delete p.media[o.id];
    for (const c of Object.values(p.clips)) if (c.takes?.includes(o.id)) c.takes = c.takes.filter((t) => t !== o.id);
  },
  addTrack: (p, o) => {
    if (!["video", "audio", "text"].includes(o.kind)) fail("Track kind must be video, audio or text");
    const id = o.id || newId(o.kind[0], p.tracks), group = o.kind === "audio" ? audioTracks(p) : pictureTracks(p), L = o.kind[0].toUpperCase();
    let n = 1; while (Object.values(p.tracks).some((t) => t.name === L + n)) n++;
    p.tracks[id] = { kind: o.kind, name: o.name || L + n, order: (group.at(-1)?.order ?? -1) + 1 };
    return id;
  },
  setTrack: (p, o) => {
    const t = p.tracks[o.id] || fail(`No track "${o.id}"`);
    for (const k of ["name", "muted", "solo", "hidden", "locked", "gain", "order", "height"]) if (o[k] !== undefined) { if (o[k] === false || o[k] === null) delete t[k]; else t[k] = o[k]; }
  },
  removeTrack: (p, o) => { needTrack(p, o.id); for (const c of clipsOf(p, o.id)) delete p.clips[c.id]; delete p.tracks[o.id]; },
  /** mode: "overwrite" (default) replaces what is there, "insert" pushes later clips on every unlocked track. */
  addClip: (p, o) => {
    const { op, id = newId("c", p.clips), track, media = null, mode = "overwrite", ...f } = o;
    if (p.clips[id]) fail(`Clip "${id}" already exists`);
    const text = f.text; delete f.text;
    fits(p, track, media, text);
    let start = f.start; delete f.start;
    if (start === undefined || start === "end") start = Math.max(0, ...clipsOf(p, track).map(endOf));
    start = Math.max(0, int(start, "start"));
    const srcIn = f.in ?? 0, total = mediaFrames(p, media);
    let dur = f.dur; delete f.dur;
    if (dur === undefined) dur = media && total !== Infinity ? Math.max(1, Math.floor((f.span ?? total - srcIn) / (f.speed || 1) + 1e-6)) : text ? p.settings.fps * 3 : p.settings.fps * 2;
    dur = Math.max(1, int(dur, "dur"));
    const c = { track, start, dur, ...(media ? { media, in: srcIn, span: f.span ?? dur } : {}) };
    if (text) c.text = { ...TEXT_DEFAULT, ...(typeof text === "string" ? { text } : text) };
    setFields(p, c, f); clampSource(p, c);
    if (mode === "insert") openGap(p, rippleTracks(p, track, true), start, dur); else clearRange(p, track, start, start + dur);
    p.clips[id] = c;
    return id;
  },
  setClip: (p, o) => {
    const { op, id, ...f } = o, c = unlocked(p, id);
    if (f.dur !== undefined) {
      const dur = Math.max(1, int(f.dur, "dur")), v = speedOf(c); delete f.dur;
      clearRange(p, c.track, c.start, c.start + dur, new Set([id]));
      if (c.media && f.span === undefined && f.speed === undefined) c.span = dur * v;
      c.dur = dur;
    }
    setFields(p, c, f); clampSource(p, c);
  },
  /** Move clips together. delta in frames; track (optional) only for one clip or same-kind shift via trackMap. */
  move: (p, o) => {
    const ids = [].concat(o.ids ?? o.id ?? fail("move needs ids")), set = new Set(ids), clips = ids.map((id) => unlocked(p, id));
    let delta = o.start !== undefined ? int(o.start, "start") - Math.min(...clips.map((c) => c.start)) : int(o.delta ?? 0, "delta");
    delta = Math.max(delta, -Math.min(...clips.map((c) => c.start)));
    const to = clips.map((c) => o.trackMap?.[c.track] ?? (ids.length === 1 ? o.track : undefined) ?? c.track);
    clips.forEach((c, i) => fits(p, to[i], c.media, c.text));
    const taken = clips.map((c) => ({ ...c }));
    ids.forEach((id) => delete p.clips[id]);
    if (o.mode === "insert") {
      for (const c of [...taken].sort((a, b) => b.start - a.start)) closeGap(p, new Set([c.track]), c.start, c.dur);
      const at = Math.min(...taken.map((c) => c.start)) + delta, len = Math.max(...taken.map(endOf)) + delta - at;
      openGap(p, new Set(to), at, len);
    } else taken.forEach((c, i) => clearRange(p, to[i], c.start + delta, endOf(c) + delta, set));
    taken.forEach((c, i) => { p.clips[ids[i]] = { ...c, start: c.start + delta, track: to[i] }; });
  },
  /** ripple closes the hole on the clip's own track, or on every unlocked track with all:true. */
  remove: (p, o) => {
    const ids = [].concat(o.ids ?? o.id ?? fail("remove needs ids")), gone = ids.map((id) => ({ ...unlocked(p, id) }));
    ids.forEach((id) => delete p.clips[id]);
    if (o.ripple) for (const c of gone.sort((a, b) => b.start - a.start)) closeGap(p, new Set([c.track]), c.start, c.dur);
  },
  /** Cut at a frame: one clip, or every unlocked clip under it. */
  split: (p, o) => {
    const at = int(o.at, "at"), ids = o.id ? [o.id] : Object.keys(p.clips).filter((id) => { const c = p.clips[id]; return !p.tracks[c.track]?.locked && c.start < at && endOf(c) > at && (!o.tracks || o.tracks.includes(c.track)); });
    if (o.id) unlocked(p, o.id);
    const made = ids.map((id) => splitAt(p, id, at)).filter(Boolean);
    if (!made.length) fail("Nothing to cut at this frame");
    return made;
  },
  /** edge: "in" | "out", to: timeline frame. ripple moves later clips on the track along. */
  trim: (p, o) => {
    const c = unlocked(p, o.id), to = int(o.to, "to"), end = endOf(c);
    if (o.edge === "in") {
      const list = clipsOf(p, c.track), prev = list.filter((x) => endOf(x) <= c.start).at(-1), old = c.start;
      let n = to - c.start; if (!o.ripple && prev) n = Math.max(n, endOf(prev) - c.start);
      if (o.ripple && n < 0) { c.start += 1e7; n = cutHead(p, c, n); c.start = old; }
      else { n = cutHead(p, c, n); if (o.ripple) c.start = old; }
      if (o.ripple) for (const x of list) if (x.start >= end && x.id !== o.id) p.clips[x.id].start -= n;
    } else if (o.edge === "out") {
      const next = clipsOf(p, c.track).find((x) => x.start >= end);
      let n = end - to; if (!o.ripple && next) n = Math.max(n, end - next.start);
      n = cutTail(p, c, n);
      if (o.ripple) for (const x of clipsOf(p, c.track)) if (x.start >= end && x.id !== o.id) p.clips[x.id].start -= n;
    } else fail('edge must be "in" or "out"');
  },
  /** Move the cut between two touching clips. */
  roll: (p, o) => {
    const a = unlocked(p, o.left), b = unlocked(p, o.right);
    if (a.track !== b.track || endOf(a) !== b.start) fail("The two clips do not touch");
    const probe = (n) => { const x = clone(a), y = clone(b); return n > 0 ? Math.min(-cutTail(p, x, -n), cutHead(p, y, n)) : -Math.min(cutTail(p, x, -n), -cutHead(p, y, n)); };
    const n = probe(int(o.to, "to") - b.start);
    if (n > 0) { cutTail(p, a, -n); cutHead(p, b, n); } else if (n < 0) { cutTail(p, a, -n); cutHead(p, b, n); }
  },
  /** Show a different part of the source without moving the clip. */
  slip: (p, o) => { const c = unlocked(p, o.id); if (!c.media) fail("Nothing to slip"); c.in = (c.in || 0) + (Number.isFinite(o.by) ? o.by : fail("slip needs by")); clampSource(p, c); },
  /** Swap the picture, keep timing. The old one stays in takes so it can be compared and restored. */
  replace: (p, o) => {
    const c = unlocked(p, o.id); fits(p, c.track, o.media, false);
    if (!p.media[o.media]) fail(`No media "${o.media}"`);
    c.takes = [...new Set([...(c.takes || []), ...(c.media ? [c.media] : [])])].filter((m) => m !== o.media);
    if (!c.takes.length) delete c.takes;
    c.media = o.media; c.in = o.in ?? c.in ?? 0; c.span = o.span ?? c.span ?? c.dur; clampSource(p, c);
  },
  addTake: (p, o) => { const c = needClip(p, o.id); if (!p.media[o.media]) fail(`No media "${o.media}"`); if (c.media !== o.media) c.takes = [...new Set([...(c.takes || []), o.media])]; },
  detachAudio: (p, o) => {
    const c = unlocked(p, o.id), m = p.media[c.media]; if (!m?.hasAudio || m.kind === "audio") fail("This clip has no sound to detach");
    const track = o.track || audioTracks(p).find((t) => !t.locked && !clipsOf(p, t.id).some((x) => x.start < endOf(c) && endOf(x) > c.start))?.id || OPS.addTrack(p, { kind: "audio" });
    const id = newId("c", p.clips), { track: _, transition, keys, props, takes, blend, ...rest } = clone(c);
    p.clips[id] = { ...rest, track }; c.sound = false; return id;
  },
  /** Put clips exactly where the caller says, all at once: { id: {track,start,dur,media,in,speed,...fields} | null }. Used by animatics. */
  place: (p, o) => {
    for (const [id, f] of Object.entries(o.clips)) {
      if (p.clips[id]) unlocked(p, id);
      if (!f) { delete p.clips[id]; continue; }
      const { track, start, dur, media, in: from, speed, takes, ...rest } = f, c = p.clips[id] || {}, had = c.media;
      c.track = track ?? c.track; c.start = int(start ?? c.start, "start"); const v = had ? speedOf(c) : 1; c.dur = Math.max(1, int(dur ?? c.dur, "dur"));
      if (rest.text) { c.text = { ...TEXT_DEFAULT, ...rest.text }; delete rest.text; }
      if (media !== undefined) c.media = media; if (!c.media) { delete c.media; delete c.in; delete c.span; }
      fits(p, c.track, c.media, c.text);
      if (c.media) { if (from !== undefined) c.in = from ?? 0; c.in ??= 0; c.span = c.dur * (speed ?? v); }
      const t = new Set([...(c.takes || []), ...(takes || []), ...(had && had !== c.media ? [had] : [])].filter((m) => p.media[m])); t.delete(c.media); if (t.size) c.takes = [...t]; else delete c.takes;
      for (const k of ["props", "keys"]) if (k in rest) { delete c[k]; if (!rest[k]) delete rest[k]; }
      setFields(p, c, rest); if (c.media) clampSource(p, c); p.clips[id] = c;
    }
  },
  setMarker: (p, o) => { const { op, id = newId("k", p.markers), ...m } = o; p.markers[id] = { ...p.markers[id], ...m, at: int(m.at ?? p.markers[id]?.at, "at") }; return id; },
  setMarkers: (p, o) => { if (o.replace) for (const [id, m] of Object.entries(p.markers)) if (m.kind === o.replace) delete p.markers[id]; for (const m of o.markers) OPS.setMarker(p, m); },
  removeMarker: (p, o) => { delete p.markers[o.id]; },
  addRequest: (p, o) => {
    const { op, id = newId("r", p.requests), clips = [], text = "", tags = [], pin = null, at = null } = o;
    clips.forEach((c) => needClip(p, c));
    if (!text.trim() && !tags.length && !pin) fail("The request is empty");
    p.requests[id] = { clips, text: text.trim(), tags, pin, at, state: "open", created: new Date().toISOString(), thread: [] };
    return id;
  },
  setRequest: (p, o) => {
    const r = p.requests[o.id] || fail(`No request "${o.id}"`);
    if (o.state !== undefined) { if (!REQUEST_STATES.includes(o.state)) fail(`state must be one of: ${REQUEST_STATES.join(", ")}`); r.state = o.state; }
    if (o.text !== undefined) r.text = o.text;
    if (o.reply) r.thread = [...(r.thread || []), { by: o.by || "user", text: String(o.reply), at: new Date().toISOString() }];
  },
  removeRequest: (p, o) => { delete p.requests[o.id]; },
};
export const OP_NAMES = Object.keys(OPS);

function check(p) {
  const by = {};
  for (const [id, c] of Object.entries(p.clips)) {
    if (!p.tracks[c.track]) fail(`Clip "${id}" is on a missing track`);
    if (!Number.isInteger(c.start) || !Number.isInteger(c.dur) || c.start < 0 || c.dur < 1) fail(`Clip "${id}" has a bad position`);
    (by[c.track] ||= []).push([c.start, endOf(c), id]);
  }
  for (const L of Object.values(by)) { L.sort((a, b) => a[0] - b[0]); for (let i = 1; i < L.length; i++) if (L[i][0] < L[i - 1][1]) fail(`Clips "${L[i - 1][2]}" and "${L[i][2]}" would overlap`); }
}

/** Entity-level difference: { "clips/abc": [before|null, after|null], ... } */
export function diff(a, b) {
  const d = {};
  for (const k of ["name", "settings"]) if (JSON.stringify(a[k]) !== JSON.stringify(b[k])) d[k] = [a[k], b[k]];
  for (const col of COLLECTIONS) for (const id of new Set([...Object.keys(a[col]), ...Object.keys(b[col])])) {
    const x = a[col][id], y = b[col][id];
    if (x !== y && JSON.stringify(x) !== JSON.stringify(y)) d[`${col}/${id}`] = [x ?? null, y ?? null];
  }
  return d;
}
/** Apply a difference (dir 1) or take it back (dir -1). Refuses if someone changed the same thing since. */
export function patch(p, d, dir = 1) {
  const q = clone(p), [from, to] = dir > 0 ? [0, 1] : [1, 0];
  const same = (a, b) => JSON.stringify(sorted(a ?? null)) === JSON.stringify(sorted(b ?? null));
  for (const [path, v] of Object.entries(d)) {
    const [col, id] = path.split("/");
    if (!same(id ? q[col][id] : q[col], v[from])) fail(`Changed again since: ${path}`);
    if (!id) q[col] = clone(v[to]); else if (v[to] === null) delete q[col][id]; else q[col][id] = clone(v[to]);
  }
  check(q);
  return q;
}
const sorted = (v) => (Array.isArray(v) ? v.map(sorted) : isObj(v) ? Object.fromEntries(Object.keys(v).sort().map((k) => [k, sorted(v[k])])) : v);

/** Run operations all-or-nothing. Returns { project, diff, results }. The input is not modified. */
export function apply(project, ops) {
  const p = clone(project), results = [];
  ops.forEach((o, i) => {
    const f = Object.hasOwn(OPS, o?.op) ? OPS[o.op] : fail(`Unknown operation "${o?.op}". Use one of: ${OP_NAMES.join(", ")}`);
    try { results.push(f(p, clone(o)) ?? null); } catch (e) { if (e instanceof EditError) e.message = `Operation ${i + 1} (${o.op}): ${e.message}`; throw e; }
  });
  check(p);
  return { project: p, diff: diff(project, p), results };
}
export function validate(p) {
  if (p?.format !== FORMAT) fail(p?.format > FORMAT ? "This project was made with a newer version of Synapse Animatic Studio" : "Not a Synapse Animatic Studio project");
  for (const c of COLLECTIONS) if (!isObj(p[c])) fail(`Project file is damaged: ${c}`);
  check(p); return p;
}

/* ---------- timecode ---------- */
export function timecode(f, fps) { f = Math.max(0, Math.round(f)); const r = Math.round(fps), p2 = (n) => String(n).padStart(2, "0"), s = Math.floor(f / r); return `${p2(Math.floor(s / 3600))}:${p2(Math.floor(s / 60) % 60)}:${p2(s % 60)}:${p2(f % r)}`; }
export function parseTimecode(s, fps) {
  s = String(s).trim();
  if (/^\d+$/.test(s)) return +s;
  if (/^[\d.]+s$/.test(s)) return Math.round(parseFloat(s) * fps);
  const a = s.split(/[:;]/).map(Number); if (a.some((n) => !Number.isFinite(n))) return null;
  const f = a.pop(); return Math.round(a.reduce((t, n) => t * 60 + n, 0) * Math.round(fps) + f);
}
