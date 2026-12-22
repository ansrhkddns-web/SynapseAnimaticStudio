#!/usr/bin/env node
// MCP server (stdio, newline-delimited JSON-RPC). Edits project folders directly, and talks to the
// editor window when something has to be seen or encoded.
import fs from "node:fs";
import path from "node:path";
import { spawn } from "node:child_process";
import { Store, HOME, serverInfo, remember, recents, keyOf } from "../core/store.js";
import * as M from "../core/model.js";
import * as Animatic from "../core/animatic.js"; import * as Media from "../core/media.js";

const VERSION = JSON.parse(fs.readFileSync(path.join(import.meta.dirname, "../../.claude-plugin/plugin.json"), "utf8")).version;
let current = null;
const say = (m) => process.stdout.write(JSON.stringify(m) + "\n");
const fail = (m) => { throw new M.EditError(m); };

function store(a) {
  const dir = a.project ? path.resolve(a.project) : current; if (dir) { const s = new Store(dir); if (!Store.isProject(dir)) fail(`No project in ${dir}. Create one with project_open and create:true.`); current = s.dir; return s; }
  const last = recents().find((r) => Store.isProject(r.dir)); fail(`No project is open. Call project_open first.${last ? ` The user's most recent one is ${last.dir}` : ""}`);
}
async function call(s, method, name, body, ms = 90000) {
  const i = serverInfo(); if (!i) fail("The studio is not running. Call studio_open first.");
  let r; try { r = await fetch(`http://127.0.0.1:${i.port}/api/p/${s.key}/${name}`, { method, headers: { "x-token": i.token }, body: body && JSON.stringify(body), signal: AbortSignal.timeout(ms) }); } catch (e) { fail(e.name === "TimeoutError" ? "The studio did not answer in time." : "The studio is not running. Call studio_open first."); }
  const j = await r.json(); if (!r.ok) fail(j.error || "The studio refused"); return j;
}
const view = (s) => call(s, "GET", "view", null, 1500).catch(() => ({ open: 0 }));
const r2 = (n) => Math.round(n * 100) / 100;
const range = (c, fps) => `${c.start}-${M.endOf(c)} (${M.timecode(c.start, fps)}, ${r2(c.dur / fps)}s)`;

function clipLine(p, c) {
  const fps = p.settings.fps, m = p.media[c.media], x = [`${c.id} [${range(c, fps)}]`];
  if (c.label) x.push(`"${c.label}"`);
  if (c.text) x.push(`text:${JSON.stringify(c.text.text)}`); else if (m) x.push(`${m.name} (${c.media}) src ${r2(c.in / fps)}s+${r2((c.span ?? c.dur) / fps)}s x${r2(M.speedOf(c))}`); else x.push("EMPTY SHOT");
  for (const k of ["pace", "reverse", "blend"]) if (c[k]) x.push(`${k}:${c[k]}`);
  if (c.transition) x.push(`${c.transition.type} ${c.transition.dur}f`);
  if (c.props) x.push(JSON.stringify(c.props)); if (c.keys) x.push("keys:" + JSON.stringify(c.keys));
  if (c.words) x.push(`words:${JSON.stringify(c.words)}`); if (c.note) x.push(`note:${JSON.stringify(c.note)}`); if (c.prompt) x.push(`prompt:${JSON.stringify(c.prompt)}`);
  if (c.takes) x.push(`takes:${c.takes.join(",")}`); if (c.sound === false) x.push("no sound"); if (c.disabled) x.push("disabled");
  return "  " + x.join(" | ");
}
function requestLine(p, id, r) {
  const at = r.at ?? p.clips[r.clips[0]]?.start;
  return [`${id} [${r.state}] ${r.clips.map((c) => p.clips[c] ? `${c}${p.clips[c].label ? ` "${p.clips[c].label}"` : ""}` : `${c} (deleted)`).join(", ") || "whole film"}${at != null ? ` at frame ${at}` : ""}${r.pin ? ` pinned at ${Math.round(r.pin.x * 100)}% across, ${Math.round(r.pin.y * 100)}% down` : ""}`, ...(r.tags?.length ? ["   tags: " + r.tags.join(", ")] : []), ...(r.text ? ["   " + r.text] : []), ...(r.thread || []).map((t) => `   ${t.by}: ${t.text}`)].join("\n");
}
async function status(s) {
  const p = s.read(), fps = p.settings.fps, v = await view(s), n = (st) => Object.values(p.requests).filter((r) => r.state === st).length, empty = Object.values(p.clips).filter((c) => !c.media && !c.text && p.tracks[c.track].kind === "video").length;
  const tr = (t) => `  ${t.id} ${t.kind} "${t.name}" ${M.clipsOf(p, t.id).length} clips${t.locked ? ", locked" : ""}${t.muted ? ", muted" : ""}${t.hidden ? ", hidden" : ""}${t.gain ? `, ${t.gain} dB` : ""}`;
  const H = s.history(), last = H.filter((h) => h.by === "user").at(-1), sync = Animatic.lastRev(s), mine = sync && H.filter((h) => h.rev > sync && h.by === "user" && !h.talk).length;
  return [`"${p.name}"  ${s.dir}`, `${p.settings.width}x${p.settings.height} ${fps}fps, ${M.timecode(M.projectLength(p), fps)} (${M.projectLength(p)} frames), revision ${p.rev}`,
    `Tracks, top to bottom:`, ...M.pictureTracks(p).reverse().map(tr), ...M.audioTracks(p).map(tr), `Media: ${Object.keys(p.media).length}. Empty shots waiting for pictures: ${empty}.`,
    `Requests from the user: ${n("open")} open, ${n("doing")} in progress, ${n("review")} waiting for their check, ${n("done")} done.`,
    v.open ? `The studio window is open. ${v.view ? `Playhead at frame ${v.view.frame}${v.view.selection?.length ? `, selected: ${v.view.selection.join(", ")}` : ""}.` : ""}` : "The studio window is closed (studio_open shows it).", mine ? `The user made ${mine} edits since the last animatic. Before sending a new one: animatic_read with since:${sync}.` : "", last ? `The user's last change: ${last.label} at ${last.at}` : ""].filter(Boolean).join("\n");
}

const S = (d, x = {}) => ({ type: "string", description: d, ...x }), N = (d) => ({ type: "number", description: d }), B = (d) => ({ type: "boolean", description: d }), L = (items, d) => ({ type: "array", items, description: d });
const PROJ = { project: S("Project folder. Leave out to use the one opened last.") };
/** Says which argument is missing or wrong, in words Claude can act on. */
function check(schema, a, at = "") {
  for (const k of schema.required || []) if (a?.[k] === undefined) throw new Error(`"${at}${k}" is required`);
  for (const [k, v] of Object.entries(a || {})) {
    const d = schema.properties?.[k]; if (!d) throw new Error(`Unknown argument "${at}${k}". Use: ${Object.keys(schema.properties || {}).join(", ")}`);
    const type = Array.isArray(v) ? "array" : typeof v; if (d.type && type !== d.type) throw new Error(`"${at}${k}" must be ${d.type}`);
    if (d.enum && !d.enum.includes(v)) throw new Error(`"${at}${k}" must be one of: ${d.enum.join(", ")}`);
    if (type === "array" && d.items) v.forEach((x, i) => { if (d.items.properties) check(d.items, x, `${at}${k}[${i}].`); else if (typeof x !== d.items.type) throw new Error(`"${at}${k}[${i}]" must be ${d.items.type}`); });
  }
}
const tool = (name, description, properties, required, run, readOnlyHint = false) => ({ name, description, inputSchema: { type: "object", properties, required }, annotations: { title: name, readOnlyHint, destructiveHint: false, openWorldHint: false }, run });

const EDIT_HELP = `Change the timeline with a list of operations, applied together or not at all. The user sees it at once and can undo it as one step. All positions are whole frames on the timeline; "in" and "span" are source seconds multiplied by the project fps.

Clips
 {op:"addClip", track, media?, start?|"end", dur?, in?, speed?, mode:"overwrite"|"insert", label?, ...fields}  no media = an empty shot (storyboard placeholder); on a text track pass text:"..." or text:{text,size,color,align,anim,...}
 {op:"setClip", id, ...fields}   fields: label, note (what happens in the shot), prompt (generation prompt), words (lyric or line spoken), dur, in, span, speed, pace:"even|accel|decel|burst", reverse, blend, fit:"cover|contain", sound:false, fadeIn, fadeOut (frames), disabled, props:{x,y (% of frame),scale,rot,opacity,cropL..,exposure,contrast,sat,temp,tint,shadows,highlights,vignette,grain,blur,gain (dB),pan}, keys:{scale:[[frame,value,"linear|in|out|inout|hold"],...]} (clip-local frames), transition:{type:"dissolve|dip|flash|wipe|slide|zoom|blur",dur} at its start or null, text:{...}
 {op:"move", ids, delta|start, track?, mode?}  {op:"remove", ids, ripple?}  {op:"split", at, id?}
 {op:"trim", id, edge:"in"|"out", to, ripple?}  {op:"roll", left, right, to}  {op:"slip", id, by}
 {op:"replace", id, media, in?, span?}  new picture, same timing; the old one is kept as a take the user can compare
 {op:"addTake", id, media}  offer an alternative without switching  {op:"detachAudio", id}
Tracks {op:"addTrack", kind:"video|audio|text", name?} {op:"setTrack", id, name|muted|solo|hidden|locked|gain|order} {op:"removeTrack", id}
Markers {op:"setMarker", at, label?, kind?, color?} {op:"removeMarker", id}   Project {op:"rename", name} {op:"settings", width|height|fps|background}
Give new clips and media your own ids (id:"c_intro") when later operations in the same list refer to them.`;

const TOOLS = [
  tool("project_open", "Open a project folder, or create one with create:true. Call this first. Returns the project's state.", { path: S("Folder that holds, or will hold, project.json"), create: B("Create the project if the folder has none"), name: S("Title for a new project"), width: N("Default 1920"), height: N("Default 1080"), fps: N("Default 24. Cannot change once clips exist.") }, ["path"], async (a) => {
    const dir = path.resolve(a.path); if (!Store.isProject(dir)) { if (!a.create) fail(`No project in ${dir}. Pass create:true to make one.`); Store.create(dir, Object.fromEntries(["name", "width", "height", "fps"].filter((k) => a[k]).map((k) => [k, a[k]]))); }
    const s = new Store(dir); current = s.dir; remember(s, s.read().name); return status(s);
  }),
  tool("project_status", "The project at a glance: tracks, length, open requests, and where the user's playhead and selection are right now. Use it when the user says \"this shot\" or \"here\".", PROJ, [], (a) => status(store(a)), true),
  tool("studio_open", "Show the editor window to the user. Needed before timeline_look and export_video.", PROJ, [], async (a) => {
    const s = store(a); remember(s, s.read().name); const v = await view(s); if (v.open) return "The studio window is already open.";
    let exe = process.env.SAS_APP; try { exe ||= fs.readFileSync(path.join(HOME, "app.txt"), "utf8").trim(); } catch {} // written by the Windows app when it starts
    exe = exe && fs.existsSync(exe) ? exe : null;
    if (exe) spawn(exe, [s.dir], { detached: true, stdio: "ignore" }).unref(); else spawn(process.execPath, [path.join(import.meta.dirname, "../server/main.js"), s.dir], { detached: true, stdio: "ignore", windowsHide: true }).unref();
    for (let i = 0; i < 40; i++) { await new Promise((r) => setTimeout(r, 500)); if ((await view(s)).open) return "The studio window is open."; }
    return "Started the studio, but its window has not connected yet. Ask the user whether it opened.";
  }),
  tool("animatic_load", `Send an animatic to the studio: the whole film as a list of shots. This is the main way to hand over work. Send it again after every change: only the differences are applied, the user's hand edits stay, and the report says what was kept.

{animatic:1, name, width, height, fps, units:"seconds"|"frames", rev?, partial?, shots:[…], sound:[…], titles:[…], markers:[{id,at,label}], remove:[ids], answers:[{id,state:"doing|review",reply}]}
A shot: {id, start?, dur, file?, takes?, in?, speed?, mute?, label, note, words, prompt, pace, transition:{type,dur}, props, keys, fit, …}. Same fields as timeline_edit setClip. No start = right after the shot before. No file = an empty shot that waits for its picture. Titles need text. Sound may leave out dur.
Keep each id for the life of the shot. Seconds are the default unit; frames keep everything exact.
partial:true sends only the shots and fields that change; others stay, and "remove" lists shots to drop. Without partial, a shot missing from the list is removed.
rev: the revision you read with animatic_read. With it, "changed by the user" means changed after that revision.`, { ...PROJ, file: S("Path of an animatic.json. Files named in it are relative to its folder"), animatic: { type: "object", description: "The animatic itself, instead of a file. Files are relative to the project folder" }, label: S("What this version changes, in the user's language, a few words. Shown in their history."), force: B("The animatic wins where the user changed the same thing. Only when the user asks") }, ["label"], async (a) => {
    if (!a.file === !a.animatic) fail('Give either "file" or "animatic"'); const s = store(a), f = a.file && path.resolve(s.dir, a.file); if (f && !fs.existsSync(f)) fail(`No file ${f}`);
    const r = await Animatic.load(s, f ? fs.readFileSync(f, "utf8") : a.animatic, { by: "claude", root: f ? path.dirname(f) : s.dir, label: a.label, force: !!a.force }), n = (t, L) => (L.length ? `${t}: ${L.join(", ")}` : "");
    return [`Loaded. Revision ${r.rev}.`, n("Added", r.added), n("Changed", r.changed.map(([i, w]) => `${i} (${w.join(", ")})`)), n("Removed", r.removed), n("Kept as the user has it. Tell them, or ask", r.kept.map(([i, w]) => `${i} (${w.join(", ")})`)), n("Not added again, the user deleted them", r.deleted), n("Missing files", r.missing), !r.added.length && !r.changed.length && !r.removed.length ? "Nothing new in it." : ""].filter(Boolean).join("\n");
  }),
  tool("animatic_read", "Get the film back as an animatic, with the user's hand edits and open requests in it. Pass since to get only what changed after a revision you know: do this before you send a new version. Units are frames.", { ...PROJ, since: N("Revision you last loaded or read"), shots: L({ type: "string" }, "Only these shot ids"), file: S("Write it to this path instead of returning it. Good for long films") }, [], async (a) => {
    const s = store(a); if (a.since !== undefined) { const c = Animatic.changes(s, a.since); return !c.by.length ? `Nothing changed since revision ${a.since}.` : JSON.stringify(c); }
    const d = Animatic.dump(s, { only: a.shots && new Set(a.shots) }); if (a.file) { const f = path.resolve(s.dir, a.file); if (path.extname(f) !== ".json" || path.basename(f) === "project.json") fail("Choose a .json file other than project.json"); fs.writeFileSync(f, JSON.stringify(d, null, 1)); return `Wrote ${d.shots.length} shots, revision ${d.rev}, to ${f}`; }
    const t = JSON.stringify(d); return t.length > 48000 ? `The film has ${d.shots.length} shots, too many for one answer. Ask for some with "shots", or write it to a "file". Ids: ${d.shots.map((x) => x.id).join(" ")}` : t;
  }),
  tool("timeline_read", "List clips with ids, positions, sources, notes and words, track by track.", { ...PROJ, from: N("First frame"), to: N("Last frame"), track: S("Only this track id") }, [], (a) => {
    const p = store(a).read(), f = a.from ?? 0, t = a.to ?? Infinity, out = [];
    for (const tr of [...M.pictureTracks(p).reverse(), ...M.audioTracks(p)]) { if (a.track && tr.id !== a.track) continue; const c = M.clipsOf(p, tr.id).filter((c) => M.endOf(c) > f && c.start < t); out.push(`${tr.id} "${tr.name}" (${tr.kind})`, ...c.map((c) => clipLine(p, c))); }
    const m = Object.entries(p.markers).filter(([, m]) => m.at >= f && m.at < t && m.kind !== "beat"); if (m.length) out.push("Markers", ...m.map(([id, m]) => `  ${id} ${m.at} ${m.label || ""}`));
    const s = out.join("\n"); return s.length > 60000 ? s.slice(0, 60000) + "\n... cut here. Read a smaller range with from and to." : s;
  }, true),
  tool("timeline_edit", EDIT_HELP, { ...PROJ, ops: L({ type: "object" }, "Operations in order"), label: S("What this change is, in the user's language, a few words. Shown in their history.") }, ["ops", "label"], async (a) => { if (a.ops.some((o) => /Request$/.test(o.op))) fail("Requests belong to the user. Use requests_answer");
    const s = store(a), r = await s.edit(a.ops, { by: "claude", label: a.label }), made = r.results.map((x, i) => x && `${a.ops[i].op} -> ${[].concat(x).join(", ")}`).filter(Boolean);
    return `${r.changed ? "Done" : "Nothing changed"}. Revision ${r.rev}, length ${M.projectLength(r.project)} frames.${made.length ? "\n" + made.join("\n") : ""}`;
  }),
  tool("timeline_look", "See finished frames of the timeline exactly as they will export, with layers, color, text and transitions. Always look after an edit that changes the picture. The studio window must be open.", { ...PROJ, frames: L({ type: "number" }, "Up to 12 frame numbers") }, ["frames"], async (a) => {
    const s = store(a), r = await call(s, "POST", "look", { frames: a.frames.slice(0, 12).map(Math.round) }); return [{ type: "image", data: r.jpeg, mimeType: "image/jpeg" }, { type: "text", text: `Frames ${a.frames.slice(0, 12).join(", ")}, left to right, top to bottom.` }];
  }, true),
  tool("media_import", "Register video, sound and picture files or whole folders. Files stay where they are. Returns ids to use in timeline_edit.", { ...PROJ, paths: L({ type: "string" }, "Files or folders, absolute or relative to the project") }, ["paths"], async (a) => {
    const s = store(a), d = await Media.describe(s, a.paths), r = d.ops.length ? await s.edit(d.ops, { by: "claude", label: "import" }) : { results: [] }, p = s.read();
    return [...r.results, ...d.known].map((id) => mediaLine(p, id)).concat(d.skipped.map(([f, why]) => `SKIPPED ${f}: ${why}`)).join("\n") || "Nothing found.";
  }),
  tool("media_list", "List registered media with length, size, sound, and where each is used.", PROJ, [], (a) => { const p = store(a).read(); return Object.keys(p.media).map((id) => mediaLine(p, id)).join("\n") || "No media yet."; }, true),
  tool("media_look", "See still frames of one source file, to choose the part to use or to check a new render. Works without the studio window.", { ...PROJ, media: S("Media id"), times: L({ type: "number" }, "Seconds in the source, up to 12. Leave out for 8 evenly spaced frames.") }, ["media"], async (a) => {
    const s = store(a), m = s.read().media[a.media] || fail(`No media "${a.media}"`); if (m.kind === "audio") fail("Sound has no picture");
    const t = m.kind === "image" ? [0] : (a.times?.length ? a.times.slice(0, 12) : Array.from({ length: 8 }, (_, i) => ((i + 0.5) * m.duration) / 8)).map((x) => Math.max(0, Math.min(x, m.duration - 1.5 / (m.fps || 24))));
    return [{ type: "image", data: (await Media.stills(s.toFile(m.path), t)).toString("base64"), mimeType: "image/jpeg" }, { type: "text", text: `${m.name} at ${t.map((x) => x.toFixed(2) + "s").join(", ")}, left to right, top to bottom.` }];
  }, true),
  tool("media_analyze", "Find the beat of music (what:\"beats\", can write beat markers the timeline snaps to) or the cuts inside a finished video (what:\"scenes\"). Both are estimates.", { ...PROJ, media: S("Media id"), what: S("beats or scenes", { enum: ["beats", "scenes"] }), markers: B("beats only: write beat markers, placed where this sound sits on the timeline") }, ["media", "what"], async (a) => {
    const s = store(a), p = s.read(), m = p.media[a.media] || fail(`No media "${a.media}"`), f = s.toFile(m.path), fps = p.settings.fps;
    if (a.what === "scenes") { const c = await Media.scenes(f); return c.length ? `Cuts at (seconds): ${c.map((x) => x.time.toFixed(3)).join(", ")}` : "No cuts found."; }
    const b = await Media.beats(f), c = Object.values(p.clips).find((c) => c.media === a.media);
    if (a.markers) { const at = (t) => Math.round(c ? c.start + (t * fps - c.in) / M.speedOf(c) : t * fps); await s.edit([{ op: "setMarkers", replace: "beat", markers: b.beats.map((t) => ({ at: at(t), kind: "beat" })).filter((x) => x.at >= 0 && (!c || (x.at >= c.start && x.at < M.endOf(c)))) }], { by: "claude", label: "beats" }); }
    return `About ${b.bpm} BPM, ${b.beats.length} beats${a.markers ? ", written as markers" : ""}.\nBeats (s): ${b.beats.map((x) => x.toFixed(2)).join(" ")}\nStrong onsets (s): ${b.onsets.slice(0, 400).map((x) => x.toFixed(2)).join(" ")}`;
  }),
  tool("requests_read", "Read what the user asked to change. Each request names shots, a frame, sometimes a spot in the picture.", { ...PROJ, state: S("Default: open and doing", { enum: ["open", "doing", "review", "done", "all"] }) }, [], (a) => {
    const p = store(a).read(), want = a.state === "all" ? M.REQUEST_STATES : a.state ? [a.state] : ["open", "doing"], x = Object.entries(p.requests).filter(([, r]) => want.includes(r.state)); return x.length ? x.map(([id, r]) => requestLine(p, id, r)).join("\n") : "No such requests.";
  }, true),
  tool("requests_answer", "Answer requests. Set state \"doing\" when you start and \"review\" with a reply when the change is on the timeline. Only the user marks a request done. Say plainly what is not solved.", { ...PROJ, answers: L({ type: "object", properties: { id: S("Request id"), state: S("doing, review or open", { enum: ["open", "doing", "review"] }), reply: S("In the user's language: what changed, and what is still off") }, required: ["id"] }, "Answers") }, ["answers"], async (a) => {
    if (a.answers.some((x) => x.state === "done")) fail("Only the user marks a request done"); const r = await store(a).edit(a.answers.map(({ id, state, reply }) => ({ op: "setRequest", id, state, reply })), { by: "claude", label: "answer" }); return `Answered. Revision ${r.rev}`;
  }),
  tool("history", "See recent changes by the user and by you, or take back the latest one with undo:true. Undo only your own changes unless the user asks.", { ...PROJ, undo: B("Take back the latest change") }, [], async (a) => {
    const s = store(a); if (a.undo) { const r = await s.step("undo", "claude"); return `Took back "${r.label}" (by ${r.by}). Revision ${r.rev}`; }
    return s.history().slice(-30).reverse().map((h) => `${h.rev} ${new Date(h.at).toLocaleString("sv").slice(5, 16)} ${h.by}: ${h.undoes ? "undid " : h.redoes ? "redid " : ""}${h.label}`).join("\n") || "No changes yet.";
  }),
  tool("export_video", "Export the timeline to an mp4 in the project's exports folder. Runs in the studio window, which must stay open. Returns at once; check with export_status.", { ...PROJ, name: S("File name"), quality: S("draft for checking, high for delivery", { enum: ["draft", "high", "max"] }), from: N("First frame"), to: N("End frame"), height: N("Output height, default the project's") }, [], async (a) => {
    const s = store(a), { project, ...o } = a, r = await call(s, "POST", "export", o); return `Exporting to ${r.file}`;
  }),
  tool("export_status", "Progress of exports.", PROJ, [], async (a) => (await call(store(a), "GET", "exports")).map((e) => `${e.state} ${Math.round(e.progress * 100)}% ${e.file}${e.error ? " " + e.error : ""}`).join("\n") || "No exports in this session.", true),
];
function mediaLine(p, id) {
  const m = p.media[id], used = Object.entries(p.clips).filter(([, c]) => c.media === id).map(([c]) => c), take = Object.entries(p.clips).filter(([, c]) => c.takes?.includes(id)).map(([c]) => c);
  return `${id} ${m.kind} ${m.name}${m.duration ? ` ${m.duration.toFixed(2)}s` : ""}${m.width ? ` ${m.width}x${m.height}` : ""}${m.fps ? ` ${m.fps}fps` : ""}${m.kind === "video" ? (m.hasAudio ? " with sound" : " silent") : ""}${used.length ? ` used in ${used.join(", ")}` : ""}${take.length ? ` take of ${take.join(", ")}` : ""}`;
}

async function handle(m) {
  if (m.method === "initialize") return { protocolVersion: m.params?.protocolVersion || "2025-06-18", capabilities: { tools: {} }, serverInfo: { name: "synapse-animatic-studio", title: "Synapse Animatic Studio", version: VERSION }, instructions: "Make a film together with the user. You describe it as an animatic (a JSON list of shots) and send it with animatic_load; the user watches, edits by hand and pins requests; you read those back with animatic_read and requests_read, and send the next version. Start with project_open. Use timeline_edit for small direct edits, timeline_look to check the picture, requests_answer to reply. Hand edits are the user's: read before you write and never overwrite them unasked." };
  if (m.method === "ping") return {};
  if (m.method === "tools/list") return { tools: TOOLS.map(({ run, ...t }) => t) };
  if (m.method === "tools/call") {
    const t = TOOLS.find((t) => t.name === m.params?.name); if (!t) throw Object.assign(new Error("Unknown tool"), { code: -32602 });
    try { const a = m.params.arguments || {}; check(t.inputSchema, a); const r = await t.run(a); return { content: typeof r === "string" ? [{ type: "text", text: r }] : r }; } catch (e) { return { content: [{ type: "text", text: e.message }], isError: true }; }
  }
  throw Object.assign(new Error("Method not found"), { code: -32601 });
}
let buf = "";
process.stdin.setEncoding("utf8");
process.stdin.on("data", (d) => {
  buf += d; let i;
  while ((i = buf.indexOf("\n")) >= 0) {
    const line = buf.slice(0, i).trim(); buf = buf.slice(i + 1); if (!line) continue;
    let m; try { m = JSON.parse(line); } catch { say({ jsonrpc: "2.0", id: null, error: { code: -32700, message: "Parse error" } }); continue; }
    if (m.id === undefined) continue;
    handle(m).then((result) => say({ jsonrpc: "2.0", id: m.id, result }), (e) => say({ jsonrpc: "2.0", id: m.id, error: { code: e.code || -32603, message: e.message } }));
  }
});
let ending = false; process.stdin.on("end", () => { ending = true; setTimeout(() => process.exit(0), 200); });
