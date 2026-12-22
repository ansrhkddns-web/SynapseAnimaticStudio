import test, { after } from "node:test"; import assert from "node:assert/strict"; import fs from "node:fs"; import os from "node:os"; import path from "node:path"; import { execFileSync } from "node:child_process";
const root = fs.mkdtempSync(path.join(os.tmpdir(), "sas 애니메틱 ")); process.env.SAS_HOME = path.join(root, "home");
const { Store } = await import("../plugin/studio/core/store.js"), M = await import("../plugin/studio/core/model.js"), Media = await import("../plugin/studio/core/media.js"), A = await import("../plugin/studio/core/animatic.js");
const wipe = (d) => { for (const e of fs.readdirSync(d, { withFileTypes: true })) { const f = path.join(d, e.name); e.isDirectory() ? wipe(f) : fs.unlinkSync(f); } fs.rmdirSync(d); }; after(() => wipe(root));
const dir = Media.ffmpegDir(), ff = (...a) => execFileSync(path.join(dir, "ffmpeg"), ["-v", "error", "-y", ...a]);
if (dir) { ff("-f", "lavfi", "-i", "testsrc=s=64x36:r=24:d=4", "-metadata", "comment=C:/Users/secret/workflow", path.join(root, "a.mp4")); ff("-f", "lavfi", "-i", "color=red:s=64x36:r=24:d=1", path.join(root, "b.mp4")); ff("-f", "lavfi", "-i", "color=blue:s=64x36", "-frames:v", "1", path.join(root, "c.png")); ff("-f", "lavfi", "-i", "sine=d=6", path.join(root, "song.wav")); }
let n = 0; const make = () => Store.create(path.join(root, "p" + ++n), { name: "t" }), doc = (x = {}) => ({ animatic: 1, name: "Film", fps: 24, shots: [{ id: "s1", dur: 1.5, label: "one", file: "a.mp4" }, { id: "s2", dur: 2, note: "empty shot", prompt: "secret prompt" }, { id: "s3", dur: 1, file: "c.png" }], sound: [{ id: "song", start: 0, file: "song.wav" }], titles: [{ id: "t1x", start: 0.5, dur: 1, text: "Hello" }], ...x });
const load = (s, d, o) => A.load(s, d, { root, ...o }), C = (s) => s.read().clips, edit = (s, ...ops) => s.edit(ops, { by: "user", label: "hand" });

test("a first animatic fills an empty project", { skip: !dir }, async () => {
  const s = make(), r = await load(s, doc()), c = C(s); assert.deepEqual(r.added, ["s1", "s2", "s3", "song", "t1x"]); assert.equal(s.read().name, "Film");
  assert.deepEqual([c.s1.start, c.s1.dur, c.s2.start, c.s2.dur, c.s3.start], [0, 36, 36, 48, 84]); assert.equal(c.s2.media, undefined); assert.equal(c.song.dur, 144); assert.equal(c.t1x.text.text, "Hello"); assert.equal(c.t1x.start, 12);
  const again = await load(s, doc()); assert.deepEqual([again.added, again.changed, again.removed, again.kept, again.rev], [[], [], [], [], r.rev], "the same file changes nothing");
});
test("both sides change: the file's news arrive and hand edits stay", { skip: !dir }, async () => {
  const s = make(); await load(s, doc()); await edit(s, { op: "setClip", id: "s1", label: "mine", props: { exposure: 1 } }, { op: "trim", id: "s3", edge: "out", to: 100 });
  const d = doc(); d.shots[1].file = "b.mp4"; d.shots[0].note = "new note"; d.shots[0].label = "theirs"; d.shots.push({ id: "s4", start: 5, dur: 1 }); d.shots[2].dur = 1;
  const r = await load(s, d), c = C(s); assert.equal(c.s1.label, "mine"); assert.equal(c.s1.note, "new note"); assert.equal(c.s1.props.exposure, 1); assert.equal(c.s3.dur, 16); assert.ok(c.s2.media); assert.equal(c.s4.start, 120); assert.deepEqual(r.kept, [["s1", ["label"]]]);
  const q = await load(s, d); assert.equal(q.rev, s.read().rev); assert.equal(C(s).s1.label, "mine", "kept on the next load too"); await load(s, d, { force: true }); assert.equal(C(s).s1.label, "theirs");
});
test("a picture the user swapped is kept, and the new one becomes a take", { skip: !dir }, async () => {
  const s = make(); await load(s, doc()); const [red] = (await s.edit((await Media.describe(s, [path.join(root, "b.mp4")])).ops, {})).results; await edit(s, { op: "replace", id: "s1", media: red });
  const d = doc(); d.shots[0].file = "c.png"; const r = await load(s, d), c = C(s).s1, name = (i) => s.read().media[i].name; assert.equal(name(c.media), "b.mp4"); assert.ok(c.takes.map(name).includes("c.png")); assert.deepEqual(r.kept[0][1], ["picture"]);
});
test("shots dropped by the file go, unless the user worked on them; shots the user deleted stay away", { skip: !dir }, async () => {
  const s = make(); await load(s, doc()); await edit(s, { op: "setClip", id: "s3", note: "I need this" }, { op: "remove", id: "t1x" });
  const d = doc(); d.shots = [d.shots[0]]; const r = await load(s, d); assert.deepEqual(r.removed, ["s2"]); assert.deepEqual(r.kept.map((x) => x[0]), ["s3"]); assert.deepEqual(r.deleted, ["t1x"]); assert.ok(C(s).s3); assert.ok(!C(s).t1x);
});
test("times that no longer fit change nothing and say why", { skip: !dir }, async () => {
  const s = make(); await load(s, doc()); await edit(s, { op: "setClip", id: "s3", dur: 60 }); const before = JSON.stringify(s.read()), d = doc(); d.shots.push({ id: "s4", start: 4.5, dur: 1 });
  await assert.rejects(load(s, d), /overlap.*Nothing was changed/s); assert.equal(JSON.stringify(s.read()), before);
});
test("read, change, send back", { skip: !dir }, async () => {
  const s = make(); await load(s, doc()); await edit(s, { op: "setClip", id: "s1", transition: { type: "flash", dur: 6 }, keys: { scale: [[0, 100, "out"], [20, 130, "linear"]] } }, { op: "addRequest", id: "r1", clips: ["s1"], text: "darker" });
  const d = A.dump(s); assert.equal(d.requests[0].text, "darker"); const rev = s.read().rev; const same = await load(s, d, { root: s.dir }); assert.deepEqual([same.changed, same.kept, same.removed], [[], [], []]);
  await edit(s, { op: "setClip", id: "s2", note: "by hand" }); const ch = A.changes(s, rev); assert.deepEqual(ch.changed, { s2: { note: ["empty shot", "by hand"] } });
  const r = await A.load(s, { animatic: 1, units: "frames", rev, partial: true, shots: [{ id: "s1", props: { exposure: -0.5 } }], answers: [{ id: "r1", state: "review", reply: "done" }] });
  const p = s.read(); assert.equal(p.clips.s1.props.exposure, -0.5); assert.ok(p.clips.s1.transition && p.clips.s1.keys && p.clips.s1.media); assert.equal(p.clips.s2.note, "by hand"); assert.equal(p.requests.r1.state, "review"); assert.deepEqual(r.changed, [["s1", ["props"]]]);
  await s.step("undo"); assert.equal(s.read().clips.s1.props, undefined); assert.equal(s.read().requests.r1.state, "review");
});
test("a missing file is reported and never empties a shot", { skip: !dir }, async () => {
  const s = make(); await load(s, doc()); const d = doc(); d.shots[0].file = "gone.mp4"; const m = C(s).s1.media, r = await load(s, d); assert.equal(C(s).s1.media, m); assert.match(r.missing[0], /gone\.mp4/);
  const q = await load(make(), { animatic: 1, shots: [{ id: "a", dur: 1 }], sound: [{ id: "song", file: "none.wav" }] }); assert.deepEqual(q.added, ["a"]); assert.equal(q.missing.length, 1);
});
test("a part of a reel becomes a file of its own, to the frame", { skip: !dir }, async () => {
  const s = make(), d = { animatic: 1, fps: 24, units: "frames", shots: [{ id: "a", dur: 24, file: "a.mp4#t=0,1" }, { id: "b", file: "a.mp4#t=1.5,3.25", takes: ["a.mp4#t=0,1", "b.mp4"] }, { id: "c", dur: 5, file: "none.mp4#t=0,1" }] }, r = await load(s, d), p = s.read(), m = (id) => p.media[id];
  assert.deepEqual([p.clips.a.dur, p.clips.b.dur, Math.round(m(p.clips.b.media).duration * 24)], [24, 42, 42]); assert.equal(p.clips.b.takes.length, 2); assert.ok(p.clips.b.takes.includes(p.clips.a.media)); assert.equal(r.missing.length, 1);
  const again = await load(s, d); assert.deepEqual([again.added, again.changed, again.kept], [[], [], []]); await assert.rejects(load(make(), { animatic: 1, shots: [{ id: "a", file: "a.mp4#t=2,1" }] }), /end after it begins/);
});
test("mistakes are named", () => {
  for (const [d, re] of [[{}, /"animatic": 1/], [{ animatic: 9 }, /newer/], [{ animatic: 1, shots: [{ id: "a b" }] }, /shots\[0\]/], [{ animatic: 1, shots: [{ id: "__proto__" }] }, /shots\[0\]/], [{ animatic: 1, shots: [{ id: "constructor" }] }, /shots\[0\]/], [{ animatic: 1, shots: [{ id: "a" }, { id: "a" }] }, /twice/], [{ animatic: 1, shots: [{ id: "a", length: 3 }] }, /unknown field "length"/], [{ animatic: 1, answers: [{ id: "r", state: "done" }] }, /Only the user/], ["{", /valid JSON/]]) assert.throws(() => A.parse(d), re);
});
test("a packed animatic opens elsewhere and gives nothing away", { skip: !dir }, async () => {
  const s = make(); await load(s, doc()); await edit(s, { op: "addRequest", clips: ["s1"], text: "private talk" }); const out = path.join(root, "out"); await A.pack(s, out); const text = fs.readFileSync(path.join(out, "animatic.json"), "utf8");
  for (const w of ["secret prompt", "private talk", root, root.replaceAll("\\", "\\\\"), "a.mp4", os.userInfo().username]) assert.ok(!text.includes(w), w); for (const f of fs.readdirSync(path.join(out, "media"))) assert.ok(!fs.readFileSync(path.join(out, "media", f)).includes("secret"), f);
  const s2 = make(), r = await A.load(s2, text, { root: out, by: "user" }); assert.equal(r.missing.length, 0); assert.equal(M.projectLength(s2.read()), M.projectLength(s.read())); assert.deepEqual(Object.values(C(s2)).map((c) => [c.start, c.dur]).sort(), Object.values(C(s)).map((c) => [c.start, c.dur]).sort());
});
