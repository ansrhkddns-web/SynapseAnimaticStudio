import test, { before, after } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs"; import os from "node:os"; import path from "node:path"; import { spawn, spawnSync } from "node:child_process";
const root = path.resolve(import.meta.dirname, ".."), tmp = fs.mkdtempSync(path.join(os.tmpdir(), "sas 한글 ")), env = { ...process.env, SAS_HOME: path.join(tmp, "home") };
process.env.SAS_HOME = env.SAS_HOME;
const { Store } = await import("../plugin/studio/core/store.js"), Media = await import("../plugin/studio/core/media.js");
const ff = Media.ffmpegDir(), dir = path.join(tmp, "프로젝트 1"); let srv, base, url, mcp, n = 0; const wait = new Map();
const get = (p, o = {}) => fetch(base + p, { ...o, headers: { "x-token": url.searchParams.get("token"), ...o.headers } });
const rpc = (method, params) => new Promise((ok) => { const id = ++n; wait.set(id, ok); mcp.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n"); });
const tool = async (name, args) => { const r = await rpc("tools/call", { name, arguments: args }); if (r.result.isError) throw new Error(r.result.content[0].text); return r.result.content; };
before(async () => {
  Store.create(dir, { name: "시험", fps: 24 });
  if (ff) { const mk = (a) => { const r = spawnSync(path.join(ff, "ffmpeg"), ["-v", "error", ...a], { cwd: dir }); assert.equal(r.status, 0, String(r.stderr)); };
    mk(["-f", "lavfi", "-i", "testsrc2=s=320x180:r=24:d=3", "-f", "lavfi", "-i", "sine=440:d=3", "-pix_fmt", "yuv420p", "-c:v", "libx264", "영상 a.mp4"]); mk(["-f", "lavfi", "-i", "color=red:s=320x180:r=24:d=1", "-f", "lavfi", "-i", "color=blue:s=320x180:r=24:d=1", "-filter_complex", "concat=n=2", "-c:v", "prores_ks", "b.mov"]);
    mk(["-f", "lavfi", "-i", "aevalsrc='if(lt(mod(t,0.5),0.03),sin(6.28*110*t)*0.8+sin(6.28*2500*t)*0.4,0)':d=16:s=44100", "click.wav"]); }
  srv = spawn(process.execPath, [path.join(root, "plugin/studio/server/main.js"), dir, "--no-open"], { env }); srv.stderr.on("data", (d) => process.stderr.write(d));
  url = new URL(JSON.parse(await new Promise((ok) => srv.stdout.once("data", (d) => ok(String(d))))).url); base = url.origin;
  mcp = spawn(process.execPath, [path.join(root, "plugin/studio/mcp/server.js")], { env }); let b = ""; mcp.stderr.on("data", (d) => process.stderr.write(d)); mcp.stdout.setEncoding("utf8"); mcp.stdout.on("data", (d) => { b += d; let i; while ((i = b.indexOf("\n")) >= 0) { const m = JSON.parse(b.slice(0, i)); b = b.slice(i + 1); wait.get(m.id)?.(m); } });
});
after(() => { mcp?.stdin.end(); mcp?.kill(); srv?.kill(); setTimeout(() => { try { wipe(tmp); } catch {} }, 300); });
// fs.rmSync(recursive) kills Node 24 on Windows when the path has non-ASCII letters
function wipe(d) { for (const e of fs.readdirSync(d, { withFileTypes: true })) { const f = path.join(d, e.name); e.isDirectory() ? wipe(f) : fs.unlinkSync(f); } fs.rmdirSync(d); }

test("the server refuses strangers", async () => {
  assert.equal((await fetch(base + "/api/home")).status, 403);
  assert.equal((await get("/api/home", { headers: { origin: "https://evil.example" } })).status, 403);
  assert.equal((await get("/ui/../../.mcp.json")).status, 404); assert.equal((await get("/ui/..%2f..%2f.mcp.json")).status, 404); assert.equal((await get("/server/main.js")).status, 404);
  assert.equal((await get("/api/home")).status, 200);
});
test("Claude and the user edit one timeline", { skip: !ff }, async () => {
  const init = await rpc("initialize", { protocolVersion: "2025-06-18" }); assert.equal(init.result.serverInfo.name, "synapse-animatic-studio");
  assert.match((await tool("project_open", { path: dir }))[0].text, /시험/);
  const list = (await tool("media_import", { paths: [dir] }))[0].text.split("\n"); assert.equal(list.length, 3, list.join("\n")); assert.match(list.join(), /영상 a\.mp4 3\.00s 320x180 24fps with sound/);
  const id = Object.fromEntries(list.map((l) => [l.split(" ").slice(2).join(" ").replace(/\.\w+ .*/, ""), l.split(" ")[0]])), a = id["영상 a"], b = id.b;
  await tool("timeline_edit", { label: "첫 배치", ops: [{ op: "addClip", id: "one", track: "v1", media: a, dur: 30 }, { op: "addClip", id: "two", track: "v1", media: b }] });
  const key = url.searchParams.get("p"), doc = await (await get(`/api/p/${key}/doc`)).json(); assert.equal(doc.doc.clips.two.start, 30); assert.deepEqual(doc.undo, { label: "첫 배치", by: "claude" });
  const post = (n, o) => get(`/api/p/${key}/${n}`, { method: "POST", body: JSON.stringify(o) });
  // both write at the same time: nothing is lost
  await Promise.all(Array.from({ length: 20 }, (_, i) => (i % 2 ? post("edit", { ops: [{ op: "setMarker", id: "u" + i, at: i }] }) : tool("timeline_edit", { label: "m", ops: [{ op: "setMarker", id: "c" + i, at: i }] }))));
  assert.equal(Object.keys(new Store(dir).read().markers).length, 20);
  await post("edit", { ops: [{ op: "addRequest", id: "r1", clips: ["two"], text: "더 짧게", pin: { x: 0.5, y: 0.25 } }] });
  assert.match((await tool("requests_read", {}))[0].text, /r1 \[open\] two.*50% across, 25% down\n\s+더 짧게/);
  await assert.rejects(tool("requests_answer", { answers: [{ id: "r1", state: "done" }] }), /must be one of: open, doing, review/);
  await tool("requests_answer", { answers: [{ id: "r1", state: "review", reply: "줄였습니다" }] });
  await post("step", { which: "undo" }); const p = new Store(dir).read(); assert.equal(Object.keys(p.markers).length, 19); assert.equal(p.requests.r1.thread[0].text, "줄였습니다");
  await assert.rejects(tool("timeline_edit", { label: "x", ops: [{ op: "setClip", id: "nope" }] }), /No clip "nope"/);
  await assert.rejects(tool("timeline_look", { frames: [1] }), /not open/);
});
test("an animatic goes out and the user's edits come back", { skip: !ff }, async () => {
  const d2 = path.join(tmp, "애니메틱"); fs.mkdirSync(d2); fs.copyFileSync(path.join(dir, "영상 a.mp4"), path.join(d2, "a.mp4"));
  const film = { animatic: 1, name: "밤", width: 1280, height: 720, fps: 24, shots: [{ id: "s1", dur: 1, file: "a.mp4", label: "하나" }, { id: "s2", dur: 2, note: "빈 샷" }] };
  fs.writeFileSync(path.join(d2, "animatic.json"), JSON.stringify(film));
  const post = async (u, o) => { const r = await get(u, { method: "POST", body: JSON.stringify(o) }), j = await r.json(); assert.equal(r.status, 200, JSON.stringify(j)); return j; };
  const o = await post("/api/animatic-open", { file: path.join(d2, "animatic.json") }); assert.ok(o.key); assert.equal(new Store(d2).read().settings.width, 1280);
  await tool("project_open", { path: d2 }); const rev = JSON.parse((await tool("animatic_read", {}))[0].text).rev;
  await post(`/api/p/${o.key}/edit`, { ops: [{ op: "setClip", id: "s1", label: "내 이름" }, { op: "addRequest", id: "q", clips: ["s2"], text: "밤으로" }] });
  const c = JSON.parse((await tool("animatic_read", { since: rev }))[0].text); assert.deepEqual(c.changed.s1.label, ["하나", "내 이름"]); assert.deepEqual(c.by, ["user"]);
  film.shots[0].label = "첫째"; film.shots[1].file = "a.mp4"; film.answers = [{ id: "q", state: "review", reply: "바꿨습니다" }];
  const t = (await tool("animatic_load", { animatic: film, label: "둘째 판" }))[0].text; assert.match(t, /s2 \(/); assert.match(t, /[Kk]ept/);
  const p = new Store(d2).read(); assert.equal(p.clips.s1.label, "내 이름"); assert.ok(p.clips.s2.media); assert.equal(p.requests.q.state, "review");
  await assert.rejects(tool("animatic_load", { label: "x", animatic: { animatic: 1, shotz: [] } }), /shotz/);
  await tool("project_open", { path: dir });
});
test("media: stills, thumbs, waves, copies, beats, scenes", { skip: !ff }, async () => {
  const key = url.searchParams.get("p"), m = new Store(dir).read().media, of = (n) => Object.keys(m).find((k) => m[k].name === n), q = (n, id, h) => get(`/api/p/${key}/${n}?id=${id}`, { headers: h });
  const s = await tool("media_look", { media: of("b.mov") }); assert.equal(s[0].mimeType, "image/jpeg"); assert.ok(s[0].data.length > 500);
  assert.equal((await q("thumbs", of("영상 a.mp4"))).headers.get("content-type"), "image/jpeg");
  const w = new Uint8Array(await (await q("wave", of("영상 a.mp4"))).arrayBuffer()); assert.ok(Math.abs(w.length - 300) < 8 && w[100] > 10, w.length + " " + w[100]);
  const part = await q("source", of("영상 a.mp4"), { range: "bytes=4-7" }); assert.equal(part.status, 206); assert.equal(await part.text(), "ftyp");
  assert.equal(await (await q("source", of("b.mov"), { range: "bytes=4-7" })).text(), "ftyp"); // ProRes arrives as an mp4 edit copy
  assert.match((await tool("media_analyze", { media: of("b.mov"), what: "scenes" }))[0].text, /1\.0\d\d|0\.958|1\.000/);
  assert.match((await tool("media_analyze", { media: of("click.wav"), what: "beats" }))[0].text, /About (119|120|121)/);
});
