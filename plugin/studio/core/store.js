// A project is a folder: project.json (the document) and .studio/ (history, cache). Any process may edit it;
// a lock directory keeps writes one at a time, and every write is atomic.
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import crypto from "node:crypto";
import * as M from "./model.js";

export const HOME = process.env.SAS_HOME || path.join(os.homedir(), ".synapse-animatic-studio");
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
export const keyOf = (dir) => crypto.createHash("sha1").update(process.platform === "win32" ? path.resolve(dir).toLowerCase() : path.resolve(dir)).digest("hex").slice(0, 12);

export function writeAtomic(file, text) {
  const tmp = `${file}.${process.pid}.tmp`;
  fs.writeFileSync(tmp, text);
  for (let i = 0; ; i++) {
    try { fs.renameSync(tmp, file); return; } catch (e) {
      // Windows: another process may be reading the file at this instant
      if (i >= 40 || !["EPERM", "EACCES", "EBUSY"].includes(e.code)) { try { fs.unlinkSync(tmp); } catch {} throw e; }
      Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 10);
    }
  }
}
const readJson = (file, fallback) => { try { return JSON.parse(fs.readFileSync(file, "utf8")); } catch (e) { if (e.code === "ENOENT") return fallback; throw e; } };

export class Store {
  constructor(dir) {
    this.dir = path.resolve(dir); this.file = path.join(this.dir, "project.json"); this.aux = path.join(this.dir, ".studio");
    this.log = path.join(this.aux, "history.jsonl"); this.cache = path.join(this.aux, "cache"); this.key = keyOf(this.dir);
  }
  static isProject(dir) { return fs.existsSync(path.join(dir, "project.json")); }
  static create(dir, options) {
    const s = new Store(dir);
    if (fs.existsSync(s.file)) throw new M.EditError(`There is already a project in ${s.dir}`);
    fs.mkdirSync(s.cache, { recursive: true });
    writeAtomic(s.file, JSON.stringify(M.createProject({ name: path.basename(s.dir), ...options }), null, 1));
    writeAtomic(path.join(s.aux, ".gitignore"), "cache/\nlock/\n");
    return s;
  }
  read() {
    const p = readJson(this.file, null);
    if (!p) throw new M.EditError(`No project in ${this.dir}`);
    return M.validate(p);
  }
  async locked(fn) {
    const lock = path.join(this.aux, "lock");
    fs.mkdirSync(this.aux, { recursive: true });
    for (let i = 0; ; i++) {
      try { fs.mkdirSync(lock); break; } catch (e) {
        if (!["EEXIST", "EPERM", "EACCES"].includes(e.code)) throw e;
        try { if (Date.now() - fs.statSync(lock).mtimeMs > 15000) { fs.rmdirSync(lock); continue; } } catch {}
        if (i > 500) throw new Error("The project is busy. Try again.");
        await sleep(10 + Math.random() * 10);
      }
    }
    try { return await fn(); } finally { try { fs.rmdirSync(lock); } catch {} }
  }
  history() {
    let text; try { text = fs.readFileSync(this.log, "utf8"); } catch { return []; }
    const out = [];
    for (const line of text.split("\n")) if (line) try { out.push(JSON.parse(line)); } catch {} // a torn last line is ignored
    return out;
  }
  /** What undo and redo would touch next. Notes and requests are conversation, not edits, so they are never undone. */
  stacks() {
    const undo = [], redo = [];
    for (const h of this.history()) {
      if (h.talk) continue;
      if (h.undoes) redo.push(undo.pop()); else if (h.redoes) undo.push(redo.pop()); else { undo.push(h); redo.length = 0; }
    }
    return { undo, redo };
  }
  #commit(project, diff, entry) {
    project.rev = (project.rev || 0) + 1;
    fs.appendFileSync(this.log, JSON.stringify({ rev: project.rev, at: new Date().toISOString(), ...entry, diff }) + "\n");
    writeAtomic(this.file, JSON.stringify(project, null, 1));
    if (project.rev % 50 === 0) this.#backup(project);
    return project.rev;
  }
  #backup(project) {
    const dir = path.join(this.aux, "backup"); fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, `${String(project.rev).padStart(7, "0")}.json`), JSON.stringify(project));
    for (const f of fs.readdirSync(dir).sort().slice(0, -20)) fs.unlinkSync(path.join(dir, f));
  }
  edit(ops, { by = "user", label = "" } = {}) {
    return this.locked(() => {
      ops = ops.map((o) => (o?.op === "setRequest" && o.reply ? { ...o, by } : o));
      const r = M.apply(this.read(), ops);
      if (!Object.keys(r.diff).length) return { rev: r.project.rev, results: r.results, project: r.project, changed: false };
      const talk = Object.keys(r.diff).every((k) => k.startsWith("requests/"));
      this.#commit(r.project, r.diff, { by, label: label || ops[0].op, ...(talk ? { talk: true } : {}) });
      return { rev: r.project.rev, results: r.results, project: r.project, changed: true };
    });
  }
  step(which, by = "user") {
    return this.locked(() => {
      const h = this.stacks()[which].at(-1);
      if (!h) throw new M.EditError(which === "undo" ? "Nothing to undo" : "Nothing to redo");
      const p = M.patch(this.read(), h.diff, which === "undo" ? -1 : 1);
      this.#commit(p, h.diff, { by, label: h.label, [which === "undo" ? "undoes" : "redoes"]: h.rev });
      return { rev: p.rev, label: h.label, by: h.by, project: p };
    });
  }
  /** Files inside the project folder are stored relative, so the folder can move or go into git. */
  toStored(file) { const r = path.relative(this.dir, path.resolve(this.dir, file)); return r.startsWith("..") || path.isAbsolute(r) ? path.resolve(this.dir, file) : r.split(path.sep).join("/"); }
  toFile(stored) { return path.resolve(this.dir, stored); }
}

/* ---------- things shared by all projects of this user ---------- */
export const recents = () => readJson(path.join(HOME, "recent.json"), []).filter((r) => r?.dir);
export function remember(store, name) {
  fs.mkdirSync(HOME, { recursive: true });
  const list = recents().filter((r) => keyOf(r.dir) !== store.key);
  writeAtomic(path.join(HOME, "recent.json"), JSON.stringify([{ dir: store.dir, name, at: Date.now() }, ...list].slice(0, 60), null, 1));
}
export function forget(key) { writeAtomic(path.join(HOME, "recent.json"), JSON.stringify(recents().filter((r) => keyOf(r.dir) !== key), null, 1)); }
export const serverInfo = () => readJson(path.join(HOME, "server.json"), null);
export const config = () => readJson(path.join(HOME, "config.json"), {});
export function saveConfig(c) { fs.mkdirSync(HOME, { recursive: true }); writeAtomic(path.join(HOME, "config.json"), JSON.stringify({ ...config(), ...c }, null, 1)); }
