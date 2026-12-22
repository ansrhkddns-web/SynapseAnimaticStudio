// Works the off-screen program through its main edits and undoes each one: node windows/tools/smoke.mjs <project folder>
// Use a throwaway copy with at least six clips on the lowest video track. Start the program first with test.ps1.
import { connect } from "./drive.mjs";
import path from "node:path";

const go = await connect(), dir = path.resolve(process.argv[2]); let bad = 0;
const d = async (q) => { const r = await go(q); if (r.error) throw new Error(JSON.stringify(q) + " " + r.error); return r; };
const st = () => d({ do: "state" }), run = (id) => d({ do: "run", id }), wait = (ms) => d({ do: "wait", ms });
const ok = (n, c, x) => { if (!c) bad++; console.log(c ? "ok  " : "FAIL", n, c ? "" : JSON.stringify(x)); };
const until = async (f, ms = 8000) => { const t = Date.now(); let s; do { s = await st(); if (f(s)) return s; await wait(40); } while (Date.now() - t < ms); return s; };
await d({ do: "open", path: dir }); let s = await until((s) => s.editor && s.clips && Object.keys(s.clips).length); const low = s.tracks.find((t) => t[1] === "video")[0];
const all = JSON.stringify(s.clips), n = Object.keys(s.clips).length, row = Object.keys(s.clips).filter((i) => s.clips[i][0] === low).sort((a, b) => s.clips[a][1] - s.clips[b][1]), c = row[3], next = row[4], was = s.clips[c];
const clip = (id = c) => d({ do: "clip", id });
// does one thing, waits for the new revision, looks, undoes it and expects the film of before
async function step(name, act, look) {
  await d({ do: "sel", ids: [c] }); const rev = (await st()).rev; await act(); const s = await until((s) => s.rev > rev); let r = false, k = null; try { k = await clip().catch(() => null); r = s.rev > rev && await look(s, k); } catch (e) { k = e.message; } ok(name, r, [s.rev - rev, s.toast, s.clips[c], k]);
  if (s.rev > rev) { await run("undo"); const u = await until((u) => u.rev > s.rev && JSON.stringify(u.clips) === all, 4000); ok("  undone", JSON.stringify(u.clips) === all, [u.toast, u.undo]); }
}
await d({ do: "seek", frame: was[1] + 10 }); for (let i = 0; i < 6; i++) await run("zin"); await wait(300);
const w = await d({ do: "where", clip: c }), right = w.x + was[2] / 2 * w.z, drag = (at, to, o) => d({ do: "tl", at, to, ...o }), joined = (s) => s.clips[next][1] === s.clips[c][1] + s.clips[c][2];
await step("trim", () => drag([right - 2, w.y], [right - 30, w.y]), (s) => s.clips[c][2] < was[2] && s.clips[next][1] === was[1] + was[2]);
for (const [tool, f] of [["ripple", (s) => s.clips[c][2] < was[2] && joined(s)], ["roll", (s) => s.clips[c][2] < was[2] && joined(s)]]) { await run(tool); await step(tool, () => drag([right - 2, w.y], [right - 30, w.y]), f); }
await run("cut"); await step("razor", () => drag([w.x, w.y]), (s) => Object.keys(s.clips).length === n + 1); await run("sel");
await step("move", () => drag([w.x, w.y], [w.x, w.y - 60]), (s) => s.clips[c][0] !== low && s.clips[c][2] === was[2]);
await step("copy by Alt", () => drag([w.x, w.y], [w.x, w.y - 60], { mods: "alt" }), (s) => Object.keys(s.clips).length === n + 1);
await d({ do: "seek", frame: was[1] + 10 });
await step("split", () => run("split"), (s) => Object.keys(s.clips).length === n + 1 && s.clips[c][2] === 10);
await step("cut the head", () => run("trimin"), (s) => s.clips[c][1] === was[1] && s.clips[c][2] === was[2] - 10 && joined(s));
await step("dissolve", () => d({ do: "menu", of: "clip", id: c, pick: "전환>디졸브" }), (s, k) => k.transition?.type === "dissolve");
await step("200%", () => d({ do: "menu", of: "clip", id: c, pick: "속도>200%" }), (s, k) => Math.abs(k.span / k.dur - 2) < .1);
await step("off", () => run("toggle"), (s, k) => k.disabled === true);
await step("ripple delete", () => run("rdel"), (s) => Object.keys(s.clips).length === n - 1 && s.clips[next][1] === was[1]);
await step("delete", () => run("del"), (s) => Object.keys(s.clips).length === n - 1 && s.clips[next][1] === was[1] + was[2]);
await d({ do: "sel", ids: [c] }); await run("copy"); await d({ do: "seek", frame: s.length });
await step("paste at the end", () => run("paste"), (t) => Object.keys(t.clips).length === n + 1 && t.length === s.length + was[2]);
await d({ do: "range", a: was[1], b: was[1] + was[2] });
await step("lift", () => run("lift"), (t) => t.length === s.length && !t.clips[c]); await d({ do: "range", a: was[1], b: was[1] + was[2] });
await step("extract", () => run("extract"), (t) => t.length === s.length - was[2]);
await step("title", () => run("text"), (t) => Object.keys(t.clips).length === n + 1);
await step("tracks", () => run("vtrack"), (t) => t.tracks.length === s.tracks.length + 1);
s = await st(); ok("the film is as it was", JSON.stringify(s.clips) === all); console.log(bad ? `${bad} failed` : "all good"); go.close(); process.exit(bad ? 1 : 0);
