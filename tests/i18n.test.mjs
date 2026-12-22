import test from "node:test"; import assert from "node:assert/strict"; import fs from "node:fs"; import path from "node:path";
const dir = path.resolve(import.meta.dirname, "../plugin/studio/ui"), read = (f) => fs.readFileSync(path.join(dir, f), "utf8");
test("every Korean text on screen has an English one", async () => {
  const { EN } = await import("data:text/javascript;base64," + Buffer.from("globalThis.localStorage={};Object.defineProperty(globalThis,'navigator',{value:{language:'en'},configurable:true});\n" + read("i18n.js")).toString("base64"));
  const ok = new Set(["가A", "한국어", "시냅스<br>애니메틱 스튜디오", "시냅스\\n애니메틱 스튜디오", "시냅스 애니메틱 스튜디오", "열기.txt", "오류.log", "프로젝트.json", "기본_프로젝트.json"]), missing = new Set(), need = (s) => { s = s.trim(); if (/[가-힣]/.test(s) && !(s in EN) && !ok.has(s)) missing.add(s); };
  for (const f of fs.readdirSync(dir).filter((f) => f.endsWith(".js") && f !== "i18n.js")) for (const m of read(f).replace(/\/\*[\s\S]*?\*\//g, "").matchAll(/"((?:[^"\\\n]|\\.)*)"/g)) need(m[1]);
  for (const m of read("index.html").matchAll(/>([^<>]*[가-힣][^<>]*)<|(?:title|placeholder|aria-label)="([^"]*[가-힣][^"]*)"/g)) need(m[1] ?? m[2]);
  const app = path.resolve(import.meta.dirname, "../windows/app"); for (const f of fs.readdirSync(app).filter((f) => f.endsWith(".cs"))) for (const l of fs.readFileSync(path.join(app, f), "utf8").split("\n")) for (const m of l.replace(/^\s*\/\/.*/, "").matchAll(/"((?:[^"\\\n]|\\.)*)"/g)) need(m[1]);
  assert.deepEqual([...missing], []);
});
