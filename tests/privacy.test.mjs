import test from "node:test"; import assert from "node:assert/strict"; import fs from "node:fs"; import os from "node:os"; import path from "node:path"; import { execFileSync } from "node:child_process";
const root = path.resolve(import.meta.dirname, "..");
test("nothing private in the files that get published", (t) => {
  let L; try { L = execFileSync("git", ["-C", root, "ls-files", "-z", "--cached", "--others", "--exclude-standard"]).toString().split("\0").filter(Boolean); } catch { return t.skip("not a git checkout"); }
  const user = os.userInfo().username, words = [/[A-Z]:[\\/]Users[\\/](?!secret)\w+/, /\/(?:Users|home)\/(?!runner|secret)[a-z]\w+\//, /[\w.+-]+@(?!v\d)(?:gmail|naver|daum|outlook|hotmail)\.\w+/i, /claude\.ai\/artifact\/[\w-]{8,}/, /\b(?:sk-ant|ghp_|github_pat_)[\w-]{10,}/]; if (user.length > 3 && !["runner", "root", "runneradmin"].includes(user)) words.push(new RegExp(user, "i"));
  for (const f of L) { if (/\.(png|ico|otf|webp|jpg|dll|exe)$/.test(f) || f.includes("vendor/")) continue; const s = fs.readFileSync(path.join(root, f), "utf8"); for (const w of words) assert.ok(!w.test(s), `${f}: ${w}`); }
});
test("the format is documented once", () => { const r = (f) => fs.readFileSync(path.join(root, f), "utf8"); assert.equal(r("docs/ANIMATIC.md"), r("plugin/skills/animatic-studio/animatic.md")); });
