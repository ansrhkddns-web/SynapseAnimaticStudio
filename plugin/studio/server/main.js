#!/usr/bin/env node
// Local editor server. Listens on 127.0.0.1 only and answers only to pages it served itself (secret token).
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import crypto from "node:crypto";
import { spawn } from "node:child_process";
import { Store, HOME, recents, remember, forget, serverInfo, writeAtomic, keyOf, config, saveConfig } from "../core/store.js";
import * as Animatic from "../core/animatic.js"; import * as Media from "../core/media.js";
import { EditError, apply } from "../core/model.js";

const ROOT = path.resolve(import.meta.dirname, ".."), VERSION = JSON.parse(fs.readFileSync(path.join(ROOT, "..", ".claude-plugin", "plugin.json"), "utf8")).version;
const REPO = path.resolve(ROOT, "../..");
/** Where Claude Code installs the plugin from: the published repository, or this folder when there is none yet. */
const MARKET = process.env.SAS_MARKET || (() => { try { return JSON.parse(fs.readFileSync(path.join(ROOT, "..", ".claude-plugin", "plugin.json"), "utf8")).repository?.replace(/^https:\/\/github\.com\//, "") || REPO; } catch { return REPO; } })();
const args = process.argv.slice(2), flag = (n) => { const i = args.indexOf(n); return i < 0 ? null : args.splice(i, 2)[1]; };
const wantPort = +(flag("--port") || 0), noOpen = args.includes("--no-open"), first = args.find((a) => !a.startsWith("--"));
const token = crypto.randomBytes(24).toString("base64url");
const MIME = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".mjs": "text/javascript; charset=utf-8", ".css": "text/css; charset=utf-8", ".json": "application/json", ".svg": "image/svg+xml", ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg", ".webp": "image/webp", ".gif": "image/gif", ".avif": "image/avif", ".mp4": "video/mp4", ".m4v": "video/mp4", ".mov": "video/quicktime", ".webm": "video/webm", ".mkv": "video/x-matroska", ".wav": "audio/wav", ".mp3": "audio/mpeg", ".m4a": "audio/mp4", ".aac": "audio/aac", ".flac": "audio/flac", ".ogg": "audio/ogg", ".opus": "audio/ogg", ".otf": "font/otf", ".woff2": "font/woff2", ".ttf": "font/ttf" };

const open = new Map(); // key -> { store, rev, clients, view, watch }
const jobs = new Map(); // id -> { resolve, reject, timer }  (work handed to an open editor window)
const exportsNow = new Map();
class Bad extends Error { constructor(code, m) { super(m); this.code = code; } }

function project(key) {
  let p = open.get(key);
  if (p) return p;
  const r = recents().find((r) => keyOf(r.dir) === key); if (!r) throw new Bad(404, "Unknown project");
  const store = new Store(r.dir), doc = store.read();
  p = { store, rev: doc.rev, clients: new Set(), view: null };
  const look = () => { try { const rev = store.read().rev; if (rev !== p.rev) { p.rev = rev; send(p, "change", { rev }); } } catch {} };
  let t; try { p.watch = fs.watch(store.dir, (_, f) => { if (f === "project.json") { clearTimeout(t); t = setTimeout(look, 30); } }); p.watch.on("error", () => {}); } catch {}
  p.poll = setInterval(look, 2000); p.poll.unref();
  open.set(key, p); return p;
}
const send = (p, type, data) => { for (const c of p.clients) c.res.write(`event: ${type}\ndata: ${JSON.stringify(data)}\n\n`); };
/** Hand work to an editor window, the only place that can composite and encode pictures. */
function ask(p, type, data, ms) {
  const c = [...p.clients].at(-1); if (!c) throw new Bad(409, "The studio window for this project is not open");
  const id = crypto.randomUUID();
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => { jobs.delete(id); reject(new Bad(504, "The studio window did not answer")); }, ms);
    jobs.set(id, { resolve, reject, timer }); c.res.write(`event: job\ndata: ${JSON.stringify({ id, type, ...data })}\n\n`);
  });
}
const body = (req, max = 32e6) => new Promise((resolve, reject) => { const b = []; let n = 0; req.on("data", (d) => { n += d.length; if (n > max) { reject(new Bad(413, "Too large")); req.destroy(); } else b.push(d); }); req.on("end", () => resolve(Buffer.concat(b))); req.on("error", reject); });
const json = async (req) => { try { return JSON.parse((await body(req)).toString() || "{}"); } catch (e) { throw e instanceof Bad ? e : new Bad(400, "Bad JSON"); } };
const reply = (res, v, code = 200) => { const b = Buffer.from(JSON.stringify(v)); res.writeHead(code, { "content-type": "application/json", "content-length": b.length, "cache-control": "no-store" }); res.end(b); };

function file(req, res, f, cache = "no-cache") {
  const st = fs.statSync(f, { throwIfNoEntry: false }); if (!st?.isFile()) throw new Bad(404, "File not found: " + path.basename(f));
  const tag = `"${st.size.toString(36)}-${Math.round(st.mtimeMs).toString(36)}"`, h = { "content-type": MIME[path.extname(f).toLowerCase()] || "application/octet-stream", "accept-ranges": "bytes", etag: tag, "cache-control": cache };
  if (!req.headers.range && req.headers["if-none-match"] === tag) { res.writeHead(304, h); return res.end(); }
  let a = 0, b = st.size - 1, code = 200; const m = /^bytes=(\d*)-(\d*)$/.exec(req.headers.range || "");
  if (m && (m[1] || m[2])) { if (m[1]) { a = +m[1]; if (m[2]) b = Math.min(b, +m[2]); } else a = Math.max(0, st.size - +m[2]); if (a > b) { res.writeHead(416, { "content-range": `bytes */${st.size}` }); return res.end(); } code = 206; h["content-range"] = `bytes ${a}-${b}/${st.size}`; }
  h["content-length"] = Math.max(0, b - a + 1); res.writeHead(code, h);
  if (req.method === "HEAD" || !st.size) return res.end();
  const s = fs.createReadStream(f, { start: a, end: b }); s.on("error", () => res.destroy()); res.on("close", () => s.destroy()); s.pipe(res);
}
const free = (dir, name) => { const x = path.parse(name.replace(/[\\/:*?"<>|\x00-\x1f]/g, "_")); for (let i = 0; ; i++) { const f = path.join(dir, x.name + (i ? ` (${i})` : "") + x.ext); if (!fs.existsSync(f)) return f; } };
function openProject(dir) { const s = new Store(dir), d = s.read(); remember(s, d.name); return { key: s.key, dir: s.dir, name: d.name }; }

const API = {
  "GET home": () => ({ version: VERSION, market: MARKET, ffmpeg: Media.ffmpegDir(), config: config(), user: os.homedir(), recents: recents().map((r) => ({ ...r, key: keyOf(r.dir), missing: !Store.isProject(r.dir) })) }),
  "POST open": async (req) => { const o = await json(req); if (!Store.isProject(o.dir || "")) throw new Bad(404, "There is no project in this folder"); return openProject(o.dir); },
  "POST create": async (req) => { const o = await json(req); if (!path.isAbsolute(o.dir || "")) throw new Bad(400, "Choose a folder"); Store.create(o.dir, o.options); return openProject(o.dir); },
  "GET progress": () => Media.work,
  /** Open an animatic file: the project lives in the same folder. */
  "POST animatic-open": async (req) => { const o = await json(req), f = path.resolve(o.file || ""), root = path.dirname(f), dir = o.dir ? path.resolve(o.dir) : root, d = Animatic.parse(fs.readFileSync(f, "utf8")); if (!Store.isProject(dir)) Store.create(dir, JSON.parse(JSON.stringify({ name: d.name, width: d.width, height: d.height, fps: d.fps }))); const report = await Animatic.load(new Store(dir), d, { by: "user", root, label: o.label }); return { ...openProject(dir), report }; },
  "POST forget": async (req) => { forget((await json(req)).key); return {}; },
  "POST config": async (req) => { const { ffmpeg, lang } = await json(req); if (ffmpeg && !fs.existsSync(path.join(ffmpeg, process.platform === "win32" ? "ffmpeg.exe" : "ffmpeg"))) throw new Bad(400, "ffmpeg is not in this folder"); saveConfig(JSON.parse(JSON.stringify({ ffmpeg, lang }))); return { ffmpeg: Media.ffmpegDir() }; },
  /** Folder listing for the open and import dialogs. */
  "GET files": (req, u) => {
    const dir = u.searchParams.get("dir");
    if (!dir) { const L = [os.homedir(), ...["Desktop", "Videos", "Movies", "Documents", "Downloads"].map((d) => path.join(os.homedir(), d))].filter((d) => fs.existsSync(d)); if (process.platform === "win32") for (let c = 65; c < 91; c++) { const d = String.fromCharCode(c) + ":\\"; try { if (fs.existsSync(d)) L.push(d); } catch {} } else L.push("/"); return { dir: "", parent: null, items: L.map((d) => ({ name: d, path: d, dir: true })) }; }
    const at = path.resolve(dir), items = [];
    for (const e of fs.readdirSync(at, { withFileTypes: true })) { if (/^[.$]/.test(e.name)) continue; const f = path.join(at, e.name), d = e.isDirectory(); if (d || (u.searchParams.get("json") ? /\.json$/i.test(e.name) && e.name !== "project.json" : Media.kindOf(e.name))) items.push({ name: e.name, path: f, dir: d, kind: Media.kindOf(e.name), project: d && Store.isProject(f) }); }
    items.sort((a, b) => b.dir - a.dir || a.name.localeCompare(b.name, undefined, { numeric: true }));
    const up = path.dirname(at); return { dir: at, parent: up === at ? "" : up, project: Store.isProject(at), items: items.slice(0, 5000) };
  },
};
const PAPI = {
  "GET doc": (p) => { const d = p.store.read(), s = p.store.stacks(); return { doc: d, dir: p.store.dir, undo: s.undo.at(-1) && { label: s.undo.at(-1).label, by: s.undo.at(-1).by }, redo: s.redo.at(-1) && { label: s.redo.at(-1).label, by: s.redo.at(-1).by } }; },
  "POST edit": async (p, req) => { const o = await json(req), r = await p.store.edit(o.ops, { by: o.by === "claude" ? "claude" : "user", label: o.label }); p.rev = r.rev; if (r.changed) send(p, "change", { rev: r.rev, from: o.client }); return { rev: r.rev, results: r.results }; },
  /** Point a source at another file, for media that moved. The clips stay as they are. */
  "POST relink": async (p, req) => { const o = await json(req), d = await Media.describe(p.store, [o.file]); if (d.known.length) throw new Bad(400, "This file is already in the project"); if (!d.ops.length) throw new Bad(400, d.skipped[0]?.[1] || "File not found"); const { op, id, added, ...m } = { name: path.basename(o.file), ...d.ops[0] }, r = await p.store.edit([{ op: "setMedia", id: o.id, ...m }], { by: "user", label: o.label }); p.rev = r.rev; send(p, "change", { rev: r.rev }); return { rev: r.rev }; },
  /** What the operations would change, without saving. The window shows this while something is dragged. */
  "POST preview": async (p, req) => { const { diff } = apply(p.store.read(), (await json(req)).ops); return { rev: p.rev, diff: Object.fromEntries(Object.entries(diff).map(([k, v]) => [k, v[1]])) }; },
  "POST step": async (p, req) => { const o = await json(req), one = () => p.store.step(o.which === "redo" ? "redo" : "undo", o.by === "claude" ? "claude" : "user"); let r = await one(); for (let i = 1; i < Math.min(1000, o.count || 1); i++) r = await one(); p.rev = r.rev; send(p, "change", { rev: r.rev }); return { rev: r.rev, label: r.label, by: r.by }; },
  /** steps: how many undos take the project back to just after this entry. */
  "GET history": (p) => { const u = p.store.stacks().undo, n = new Map(u.map((h, i) => [h.rev, u.length - 1 - i])); return p.store.history().slice(-300).reverse().map(({ diff, ...h }) => ({ ...h, count: Object.keys(diff).length, steps: n.get(h.rev) })); },
  "POST import": async (p, req) => { const o = await json(req), d = await Media.describe(p.store, o.paths); if (d.ops.length) { const r = await p.store.edit(d.ops, { by: "user", label: "import" }); d.ids = r.results; p.rev = r.rev; send(p, "change", { rev: r.rev }); } return { ids: d.ids || [], known: d.known, skipped: d.skipped }; },
  "POST animatic": async (p, req) => { const o = await json(req), f = path.resolve(o.file || ""), r = await Animatic.load(p.store, fs.readFileSync(f, "utf8"), { by: "user", root: path.dirname(f), label: o.label, force: !!o.force }); p.rev = r.rev; send(p, "change", { rev: r.rev }); return r; },
  "POST animatic-pack": async (p, req) => { const o = await json(req), dir = path.join(p.store.dir, "exports"); fs.mkdirSync(dir, { recursive: true }); return Animatic.pack(p.store, free(dir, (p.store.read().name || "animatic") + " animatic"), { prompts: !!o.prompts }); },
  /** Dropped files have no path in a browser, so they are copied into the project's media folder. */
  "POST upload": async (p, req, u) => {
    const name = path.basename(u.searchParams.get("name") || ""); if (!Media.kindOf(name)) throw new Bad(400, "Not a video, sound or picture");
    const dir = path.join(p.store.dir, "media"); fs.mkdirSync(dir, { recursive: true }); const f = free(dir, name), w = fs.createWriteStream(f, { flags: "wx" });
    await new Promise((ok, no) => { req.pipe(w); w.on("finish", ok); w.on("error", no); req.on("aborted", () => { w.destroy(); fs.unlink(f, () => {}); no(new Bad(400, "Upload stopped")); }); }); return { path: f };
  },
  "GET source": async (p, req, u, res) => { const [id, m] = media(p, u), f = p.store.toFile(m.path); file(req, res, Media.needsCopy(m, f) ? await Media.editCopy(p.store, id, m) : f); },
  /** Where the native window reads a source from. copy=1 asks for the edit copy when the computer cannot decode the original. */
  "GET path": async (p, req, u) => { const [id, m] = media(p, u), f = p.store.toFile(m.path); if (!fs.existsSync(f)) throw new Bad(404, "File not found: " + path.basename(f)); if (m.kind === "video" && m.alpha) return { file: await Media.stackedCopy(p.store, id, m), stacked: true }; return { file: u.searchParams.get("copy") || (Media.needsCopy(m, f) && m.kind !== "image") ? await Media.editCopy(p.store, id, m) : f }; },
  "GET thumbs": async (p, req, u, res) => { const [id, m] = media(p, u); file(req, res, await Media.thumbs(p.store, id, m), "max-age=31536000"); },
  "GET wave": async (p, req, u, res) => { const [id, m] = media(p, u); file(req, res, await Media.wave(p.store, id, m), "max-age=31536000"); },
  "POST beats": async (p, req) => { const o = await json(req), m = p.store.read().media[o.media]; if (!m) throw new Bad(404, "No media"); return Media.beats(p.store.toFile(m.path)); },
  "POST scenes": async (p, req) => { const o = await json(req), m = p.store.read().media[o.media]; if (!m) throw new Bad(404, "No media"); return Media.scenes(p.store.toFile(m.path), o.threshold); },
  "POST view": async (p, req) => { p.view = { ...(await json(req)), at: Date.now() }; return {}; },
  "GET view": (p) => ({ open: p.clients.size, view: p.clients.size ? p.view : null }),
  "POST cover": async (p, req) => { fs.mkdirSync(p.store.aux, { recursive: true }); fs.writeFileSync(path.join(p.store.aux, "cover.jpg"), await body(req, 4e6)); return {}; },
  "GET cover": (p, req, u, res) => file(req, res, path.join(p.store.aux, "cover.jpg")),
  "POST look": async (p, req) => ask(p, "look", await json(req), 60000),
  "POST export": async (p, req) => { const o = await json(req); return ask(p, "export", o, 20000); },
  "POST done": async (p, req) => { const o = await json(req), j = jobs.get(o.id); if (j) { clearTimeout(j.timer); jobs.delete(o.id); o.error ? j.reject(new Bad(500, o.error)) : j.resolve(o.result ?? {}); } return {}; },
  "GET exports": () => [...exportsNow.values()].map(({ fd, ...e }) => e),
  "POST export-start": async (p, req) => { const o = await json(req), dir = path.join(p.store.dir, "exports"); fs.mkdirSync(dir, { recursive: true }); const f = free(dir, o.name), id = crypto.randomUUID(), tmp = f + ".part"; exportsNow.set(id, { id, name: path.basename(f), file: f, tmp, state: "running", progress: 0, started: Date.now(), fd: o.native ? null : fs.openSync(tmp, "w") }); return { id, file: f, tmp }; },
  "POST export-progress": async (p, req) => { const o = await json(req), e = exportsNow.get(o.id); if (e?.state !== "running") throw new Bad(404, "No such export"); e.progress = o.progress; e.touched = Date.now(); return {}; },
  "POST export-write": async (p, req, u) => { const e = exportsNow.get(u.searchParams.get("id")); if (e?.state !== "running") throw new Bad(404, "No such export"); const b = await body(req, 64e6); fs.writeSync(e.fd, b, 0, b.length, +u.searchParams.get("pos")); e.touched = Date.now(); e.progress = +(u.searchParams.get("progress") || e.progress); return {}; },
  "POST export-end": async (p, req) => { const o = await json(req), e = exportsNow.get(o.id); if (!e || e.state !== "running") return {}; if (e.fd !== null) fs.closeSync(e.fd); if (o.error) { fs.rmSync(e.tmp, { force: true }); e.state = "failed"; e.error = o.error; } else { if (o.audio && o.audio !== "aac" && Media.ffmpegDir()) await Media.toAac(e.tmp).catch((x) => console.error(x)); fs.renameSync(e.tmp, e.file); e.state = "done"; e.progress = 1; e.size = fs.statSync(e.file).size; } e.ended = Date.now(); return { file: e.file, size: e.size }; },
  "POST reveal": async (p, req) => { const f = path.resolve((await json(req)).file || p.store.dir); if (f !== p.store.dir && !f.startsWith(p.store.dir + path.sep)) throw new Bad(403, "Outside the project"); const [c, a] = process.platform === "win32" ? ["explorer.exe", ["/select," + f]] : process.platform === "darwin" ? ["open", ["-R", f]] : ["xdg-open", [path.dirname(f)]]; spawn(c, a, { detached: true, stdio: "ignore", windowsVerbatimArguments: false }).on("error", () => {}).unref(); return {}; },
  "GET events": (p, req, u, res) => {
    res.writeHead(200, { "content-type": "text/event-stream", "cache-control": "no-store", connection: "keep-alive" }); res.write("retry: 1000\n\n");
    const c = { res }; p.clients.add(c); const beat = setInterval(() => res.write(": \n\n"), 15000);
    req.on("close", () => { clearInterval(beat); p.clients.delete(c); });
  },
};
// A window that was closed or crashed in the middle of an export must not leave half a file behind.
setInterval(() => { for (const e of exportsNow.values()) if (e.state === "running" && Date.now() - (e.touched || e.started) > 300000) { try { if (e.fd !== null) fs.closeSync(e.fd); fs.rmSync(e.tmp, { force: true }); } catch {} e.state = "failed"; e.error = "The studio window was closed"; } }, 30000).unref();
const media = (p, u) => { const id = u.searchParams.get("id"), m = p.store.read().media[id]; if (!m) throw new Bad(404, "No media"); return [id, m]; };
const same = (a) => typeof a === "string" && a.length === token.length && crypto.timingSafeEqual(Buffer.from(a), Buffer.from(token));

const server = http.createServer(async (req, res) => {
  try {
    const { port } = server.address(), host = req.headers.host;
    if (host !== `127.0.0.1:${port}` && host !== `localhost:${port}`) throw new Bad(403, "Wrong host");
    if (req.headers.origin && req.headers.origin !== `http://${host}`) throw new Bad(403, "Wrong origin");
    const u = new URL(req.url, `http://${host}`), cookie = /(?:^|;\s*)sas=([\w-]+)/.exec(req.headers.cookie || "")?.[1];
    if (same(u.searchParams.get("token"))) { u.searchParams.delete("token"); res.writeHead(303, { "set-cookie": `sas=${token}; HttpOnly; SameSite=Strict; Path=/`, location: u.pathname + u.search }); return res.end(); }
    if (!same(cookie) && !same(req.headers["x-token"])) { res.writeHead(403, { "content-type": "text/plain; charset=utf-8" }); return res.end("Open Synapse Animatic Studio from Claude or from its shortcut."); }
    const parts = u.pathname.split("/").filter(Boolean).map(decodeURIComponent);
    if (parts[0] === "api") {
      const h = API[`${req.method} ${parts[1]}`]; if (h) return reply(res, await h(req, u));
      if (parts[1] === "p") { const p = project(parts[2]), g = PAPI[`${req.method} ${parts[3]}`]; if (g) { const v = await g(p, req, u, res); if (v !== undefined && !res.headersSent) reply(res, v); return; } }
      throw new Bad(404, "Not found");
    }
    const f = path.resolve(ROOT, parts.length ? parts.join("/") : "ui/index.html");
    if (!["ui", "core", "vendor"].some((d) => f.startsWith(path.join(ROOT, d) + path.sep))) throw new Bad(404, "Not found");
    res.setHeader("content-security-policy", "default-src 'self'; img-src 'self' blob: data: https://thumbs.synapse; media-src 'self' blob:; style-src 'self' 'unsafe-inline'; worker-src 'self' blob:; frame-ancestors 'none'"); res.setHeader("x-content-type-options", "nosniff");
    file(req, res, f);
  } catch (e) {
    const code = e instanceof Bad ? e.code : e instanceof EditError ? 422 : 500; if (code === 500) console.error(e);
    if (res.headersSent) res.destroy(); else reply(res, { error: e.message }, code);
  }
});
export function show(url) { const [c, a] = process.platform === "win32" ? ["rundll32", ["url.dll,FileProtocolHandler", url]] : [process.platform === "darwin" ? "open" : "xdg-open", [url]]; spawn(c, a, { detached: true, stdio: "ignore" }).on("error", () => {}).unref(); }

// One server per user and version: a second start only reports the running one. One of another version may lack what this window needs.
const old = serverInfo(), lives = (pid) => { try { process.kill(pid, 0); return true; } catch (e) { return e.code === "EPERM"; } };
const alive = old && lives(old.pid) && (await fetch(`http://127.0.0.1:${old.port}/api/home`, { headers: { "x-token": old.token }, signal: AbortSignal.timeout(1500) }).then((r) => r.ok && r.json()).catch(() => null));
let target = "";
if (first) target = "?p=" + openProject(path.resolve(first)).key;
const link = (port, t) => `http://127.0.0.1:${port}/${target}${target ? "&" : "?"}token=${t}`;
if (alive?.version === VERSION) { console.log(JSON.stringify({ url: link(old.port, old.token), port: old.port, already: true })); if (!noOpen) show(link(old.port, old.token)); process.exit(0); }
server.listen(wantPort, "127.0.0.1", () => {
  const { port } = server.address(); fs.mkdirSync(HOME, { recursive: true });
  writeAtomic(path.join(HOME, "server.json"), JSON.stringify({ port, token, pid: process.pid, version: VERSION })); try { fs.chmodSync(path.join(HOME, "server.json"), 0o600); } catch {}
  console.log(JSON.stringify({ url: link(port, token), port })); if (!noOpen) show(link(port, token));
});
const bye = () => { try { if (serverInfo()?.pid === process.pid) fs.unlinkSync(path.join(HOME, "server.json")); } catch {} process.exit(0); };
process.on("SIGINT", bye); process.on("SIGTERM", bye);
