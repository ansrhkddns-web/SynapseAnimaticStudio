import test from "node:test";
import assert from "node:assert/strict";
import * as M from "../plugin/studio/core/model.js";

const base = () => {
  let p = M.createProject({ name: "t" });
  p = M.apply(p, [
    { op: "addMedia", id: "m", path: "a.mp4", kind: "video", duration: 10, hasAudio: true },
    { op: "addMedia", id: "n", path: "b.mp4", kind: "video", duration: 10 },
    { op: "addMedia", id: "s", path: "s.wav", kind: "audio", duration: 60 },
    { op: "addClip", id: "a", track: "v1", media: "m", in: 24, dur: 48 },
    { op: "addClip", id: "b", track: "v1", media: "n", in: 48, dur: 48 },
    { op: "addClip", id: "c", track: "v1", media: "m", dur: 24 },
  ]).project;
  return p;
};
const pic = (p, f) => { const L = M.layersAt(p, f).at(-1); return L ? [L.clip.media, +M.sourceFrame(L.clip, L.k).toFixed(4)] : null; };

test("clips are laid end to end and read back", () => {
  const p = base();
  assert.deepEqual(M.clipsOf(p, "v1").map((c) => [c.id, c.start, c.dur]), [["a", 0, 48], ["b", 48, 48], ["c", 96, 24]]);
  assert.deepEqual(pic(p, 0), ["m", 24]); assert.deepEqual(pic(p, 50), ["n", 50]);
});
test("split does not change a single picture, at any speed", () => {
  for (const extra of [{}, { speed: 2 }, { speed: 0.5 }, { reverse: true }]) {
    const p = M.apply(base(), [{ op: "setClip", id: "a", ...extra }]).project, q = M.apply(p, [{ op: "split", at: 17 }]).project;
    for (let f = 0; f < 48; f++) assert.deepEqual(pic(q, f), pic(p, f), JSON.stringify(extra) + f);
  }
});
test("trims stop at the source and at the neighbour", () => {
  let p = M.apply(base(), [{ op: "trim", id: "a", edge: "out", to: 999 }]).project;
  assert.equal(M.endOf(p.clips.a), 48);
  p = M.apply(base(), [{ op: "trim", id: "a", edge: "out", to: 20 }]).project;
  assert.equal(p.clips.a.dur, 20); assert.equal(p.clips.b.start, 48);
  p = M.apply(p, [{ op: "trim", id: "b", edge: "in", to: 0 }]).project;
  assert.equal(p.clips.b.start, 20); assert.deepEqual(pic(p, 48), ["n", 48]);
});
test("ripple trims carry later clips and keep the clip start", () => {
  let p = M.apply(base(), [{ op: "trim", id: "a", edge: "in", to: 10, ripple: true }]).project;
  assert.deepEqual([p.clips.a.start, p.clips.a.in, p.clips.b.start], [0, 34, 38]);
  p = M.apply(p, [{ op: "trim", id: "a", edge: "in", to: -20, ripple: true }]).project;
  assert.deepEqual([p.clips.a.start, p.clips.a.in, p.clips.b.start], [0, 14, 58]);
  p = M.apply(base(), [{ op: "trim", id: "b", edge: "out", to: 100, ripple: true }]).project;
  assert.deepEqual([p.clips.b.dur, p.clips.c.start], [52, 100]);
});
test("roll moves the cut only and respects both sources", () => {
  let p = M.apply(base(), [{ op: "roll", left: "a", right: "b", to: 60 }]).project;
  assert.deepEqual([p.clips.a.dur, p.clips.b.start, p.clips.b.in, p.clips.c.start], [60, 60, 60, 96]);
  p = M.apply(base(), [{ op: "roll", left: "a", right: "b", to: 30 }]).project;
  assert.deepEqual([p.clips.a.dur, p.clips.b.start, p.clips.b.in], [30, 30, 30]);
  p = M.apply(base(), [{ op: "setClip", id: "b", in: 4 }, { op: "roll", left: "a", right: "b", to: 30 }]).project;
  assert.equal(p.clips.b.start, 44); assert.equal(p.clips.b.in, 0);
});
test("overwrite, insert, ripple delete", () => {
  let p = M.apply(base(), [{ op: "addClip", id: "x", track: "v1", media: "n", start: 10, dur: 20 }]).project;
  assert.deepEqual(M.clipsOf(p, "v1").map((c) => [c.start, c.dur]), [[0, 10], [10, 20], [30, 18], [48, 48], [96, 24]]); assert.deepEqual(pic(p, 30), ["m", 54]);
  p = M.apply(base(), [{ op: "addClip", id: "x", track: "v1", media: "n", start: 48, dur: 20, mode: "insert" }]).project;
  assert.deepEqual([p.clips.b.start, p.clips.c.start], [68, 116]);
  p = M.apply(base(), [{ op: "remove", id: "b", ripple: true }]).project; assert.equal(p.clips.c.start, 48);
  p = M.apply(base(), [{ op: "move", id: "c", start: 0, mode: "insert" }]).project;
  assert.deepEqual(M.clipsOf(p, "v1").map((c) => [c.id, c.start]), [["c", 0], ["a", 24], ["b", 72]]);
});
test("random edits never overlap and always undo exactly", () => {
  let seed = 7; const r = (n) => (seed = (seed * 48271) % 2147483647) % n;
  let p = base(), log = [];
  for (let i = 0; i < 3000; i++) {
    const ids = Object.keys(p.clips), id = ids[r(ids.length)], t = r(140) - 10;
    const op = [{ op: "trim", id, edge: r(2) ? "in" : "out", to: t, ripple: !!r(2) }, { op: "split", at: Math.max(1, t) }, { op: "move", id, delta: t - 60, mode: r(2) ? "insert" : "overwrite" }, { op: "slip", id, by: t - 60 }, { op: "setClip", id, dur: 1 + r(60) }, { op: "addClip", track: "v1", media: r(2) ? "m" : "n", start: Math.max(0, t), dur: 1 + r(50), mode: r(2) ? "insert" : "overwrite" }, { op: "remove", id, ripple: !!r(2) }][r(ids.length > 2 ? 7 : 6)];
    try { const a = M.apply(p, [op]); assert.deepEqual(M.patch(a.project, a.diff, -1).clips, p.clips); assert.deepEqual(M.patch(p, a.diff).clips, a.project.clips); p = a.project; log.push(op.op); } catch (e) { if (!(e instanceof M.EditError)) throw e; assert.doesNotMatch(e.message, /overlap|bad position/, JSON.stringify(op)); }
    for (const c of Object.values(p.clips)) { const n = M.mediaFrames(p, c.media); assert.ok(c.in >= -1e-6 && c.in + c.span <= n + 1e-6, JSON.stringify([op, c])); }
  }
  assert.ok(log.length > 1500, String(log.length));
});
test("failed batches change nothing; conflicts are refused", () => {
  const p = base(), before = JSON.stringify(p);
  assert.throws(() => M.apply(p, [{ op: "remove", id: "a" }, { op: "remove", id: "zz" }]), /Operation 2/); assert.equal(JSON.stringify(p), before);
  const a = M.apply(p, [{ op: "setClip", id: "a", label: "1" }]), b = M.apply(a.project, [{ op: "setClip", id: "a", label: "2" }]);
  assert.throws(() => M.patch(b.project, a.diff, -1), /Changed again/);
});
test("keyframes, pace, transitions, requests", () => {
  let p = M.apply(base(), [{ op: "setClip", id: "b", keys: { scale: [[0, 100, "linear"], [10, 200]] }, transition: { type: "dissolve", dur: 8 }, pace: "accel" }]).project;
  assert.equal(M.propAt(p.clips.b, "scale", 5), 150);
  const L = M.layersAt(p, 50)[0]; assert.equal(L.transition.from.clip.id, "a"); assert.equal(L.transition.from.k, 50);
  assert.ok(Math.abs(M.sourceFrame(p.clips.b, 48) - 96) < 1e-6);
  const r = M.apply(p, [{ op: "addRequest", clips: ["b"], text: "slower" }]); p = M.apply(r.project, [{ op: "setRequest", id: r.results[0], state: "review", reply: "ok", by: "claude" }]).project;
  assert.equal(p.requests[r.results[0]].thread[0].by, "claude");
  assert.equal(M.parseTimecode("00:00:02:12", 24), 60); assert.equal(M.timecode(60, 24), "00:00:02:12");
});
