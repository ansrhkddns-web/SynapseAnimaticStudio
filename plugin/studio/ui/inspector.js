import * as M from "../core/model.js";
import { $, el, icon, btn, paint } from "./dom.js";
import { t } from "./i18n.js";

const LOOK = [["x", "가로 위치", 0.1], ["y", "세로 위치", 0.1], ["scale", "배율", 0.5], ["rot", "회전", 0.2], ["opacity", "불투명도", 0.5]], CROP = [["cropL", "왼쪽 자르기", 0.2], ["cropR", "오른쪽 자르기", 0.2], ["cropT", "위 자르기", 0.2], ["cropB", "아래 자르기", 0.2]];
const COLOR = [["exposure", "노출", 0.02], ["contrast", "대비", 0.5], ["sat", "채도", 0.5], ["temp", "색온도", 0.5], ["tint", "색조", 0.5], ["shadows", "어두운 곳", 0.5], ["highlights", "밝은 곳", 0.5], ["vignette", "가장자리 어둡게", 0.5], ["grain", "입자", 0.5], ["blur", "흐리게", 0.5]];
const SLIDE = { x: [-100, 100], y: [-100, 100], scale: [10, 300], rot: [-180, 180], gain: [-36, 12] };
const round = (n) => Math.round(n * 100) / 100;

/** Number that can be typed or dragged sideways. */
export function num(get, set, { step = 1, min = -Infinity, max = Infinity, live } = {}) {
  const i = el("input", { className: "num", spellcheck: false }), show = () => { if (document.activeElement !== i || i.readOnly) { const v = get(); i.value = v == null ? "–" : round(v); } }; i.readOnly = true; const cl = (v) => Math.max(min, Math.min(max, v));
  i.onpointerdown = (e) => { if (!i.readOnly || e.button) return; e.preventDefault(); const x = e.clientX, v0 = get() ?? 0; let v = null; i.setPointerCapture(e.pointerId); i.onpointermove = (m) => { const d = m.clientX - x; if (v === null && Math.abs(d) < 3) return; v = cl(round(v0 + d * step * (m.shiftKey ? 5 : m.altKey ? 0.1 : 1))); i.value = v; (live || (() => {}))(v); }; i.onpointerup = () => { i.onpointermove = i.onpointerup = null; if (v !== null) set(v); else { i.readOnly = false; i.focus(); i.select(); } }; };
  i.onfocus = () => { i.readOnly = false; i.select(); }; i.onblur = () => { const v = parseFloat(i.value.replace(",", ".")); i.readOnly = true; if (Number.isFinite(v) && round(v) !== round(get() ?? NaN)) set(cl(v)); show(); }; i.onkeydown = (e) => { e.stopPropagation(); if (e.key === "Enter") i.blur(); if (e.key === "Escape") { i.value = round(get() ?? 0); i.blur(); } if (e.key === "ArrowUp" || e.key === "ArrowDown") { e.preventDefault(); const v = cl(round((parseFloat(i.value) || 0) + step * 2 * (e.key === "ArrowUp" ? 1 : -1))); i.value = v; set(v); } }; i.refresh = show; show(); return i;
}

export class Inspector {
  constructor(app) { this.app = app; this.root = $("#prop"); this.open = JSON.parse(localStorage.open || '{"shot":1,"pic":1,"speed":1,"sound":1,"text":1,"trans":1,"takes":1,"set":1}'); this.live = []; }
  get p() { return this.app.view; } get ids() { return [...this.app.tl.sel].filter((id) => this.p.clips[id]); } get c() { return this.p.clips[this.ids[0]]; }
  k() { const c = this.c; return c ? Math.max(0, Math.min(c.dur - 1, Math.round(this.app.player.frame) - c.start)) : 0; }
  update(force) { const c = this.c, sig = this.ids.join() + "|" + (c ? [c.media, c.track, !!c.text, c.transition?.type, (c.takes || []).join(), c.pace, c.reverse, c.sound, c.fit, c.blend, this.app.player.compare?.media, c.text?.font, c.text?.anim, c.text?.align].join() : JSON.stringify(this.p.settings)); if (force || sig !== this.sig) { if (this.root.contains(document.activeElement) && document.activeElement.matches("textarea,input:not([type=range])")) document.activeElement.blur(); this.sig = sig; this.build(); } else this.refresh(); }
  /** Update shown values. The panel may still belong to a clip that has just gone. */
  refresh() { if (this.ids[0] === this.first) this.live.forEach((f) => f()); }
  set(f, label) { this.app.commit(this.ids.map((id) => ({ op: "setClip", id, ...f })), label); }
  /** Property change that respects keyframes: with keys, the value is written at the playhead. */
  propOps(name, v) { const f = Math.round(this.app.player.frame); return this.ids.map((id) => { const c = this.app.doc.clips[id], L = c.keys?.[name]; if (!L) return { op: "setClip", id, props: { [name]: v } }; const k = Math.max(0, Math.min(c.dur - 1, f - c.start)), old = L.find((x) => x[0] === k); return { op: "setClip", id, keys: { [name]: [...L.filter((x) => x[0] !== k), [k, v, old?.[2] || "inout"]] } }; }); }
  sec(id, title, body, extra) { const d = el("details", { open: !!this.open[id] }, el("summary", {}, title, extra), el("div", { className: "b" }, body)); d.ontoggle = () => { this.open[id] = d.open ? 1 : 0; localStorage.open = JSON.stringify(this.open); }; return d; }
  prop([name, label, step]) {
    const [def, lo, hi] = M.PROPS[name], [a, b] = SLIDE[name] || [lo, hi], get = () => (this.c ? M.propAt(this.c, name, this.k()) : def), live = (v) => { this.app.preview(this.propOps(name, v)); }, set = (v) => this.app.commit(this.propOps(name, v), t(label));
    const n = num(get, set, { step, min: lo, max: hi, live }), s = el("input", { type: "range", min: a, max: b, step }), keyB = el("button", { title: t("키프레임") }, icon("key")), go = el("button", { title: t("이전 키프레임") }, icon("kp")), lab = el("span", { textContent: t(label), title: t("처음대로") });
    s.oninput = () => { n.value = s.value; live(+s.value); }; s.onchange = () => { set(+s.value); s.blur(); }; lab.ondblclick = () => this.app.commit(this.ids.map((id) => ({ op: "setClip", id, props: { [name]: null }, keys: { [name]: null } })), t(label));
    keyB.onclick = () => { const c = this.c, k = this.k(), L = c.keys?.[name] || [], on = L.some((x) => x[0] === k); this.app.commit(this.ids.map((id) => { const c = this.app.doc.clips[id], L = c.keys?.[name] || []; return on ? { op: "setClip", id, keys: { [name]: L.filter((x) => x[0] !== k) }, ...(L.length === 1 ? { props: { [name]: L[0][1] } } : {}) } : { op: "setClip", id, keys: { [name]: [...L, [k, M.propAt(c, name, k), "inout"]] } }; }), t("키프레임")); };
    go.onclick = () => { const L = (this.c.keys?.[name] || []).map((x) => x[0]); if (!L.length) return; const k = this.k(); this.app.player.seek(this.c.start + (L.filter((x) => x < k).at(-1) ?? L.at(-1))); };
    const f = () => { n.refresh(); if (document.activeElement !== s) s.value = get(); const L = this.c?.keys?.[name]; keyB.className = L ? (L.some((x) => x[0] === this.k()) ? "on" : "has") : ""; go.style.visibility = L ? "" : "hidden"; }; this.live.push(f); f(); return el("div", { className: "pr" }, lab, s, n, go, keyB);
  }
  line(label, ...x) { return el("div", { className: "ln" }, el("span", { textContent: t(label) }), ...x); }
  choose(label, list, get, set) { const s = el("select", { onchange: () => { set(s.value); s.blur(); } }, list.map(([v, l]) => el("option", { value: v, textContent: t(l) }))); const f = () => (s.value = get()); f(); this.live.push(f); return this.line(label, s); }
  number(label, get, set, o) { const n = num(get, set, o); this.live.push(n.refresh); return this.line(label, n); }
  area(field, label, rows = 2) { const a = el("textarea", { rows, spellcheck: false, value: this.c[field] || "" }), id = this.ids[0]; a.onchange = () => { if (this.app.doc.clips[id]) this.app.commit([{ op: "setClip", id, [field]: a.value.trim() || null }], t(label)); }; a.onkeydown = (e) => e.stopPropagation(); this.live.push(() => { if (document.activeElement !== a) a.value = this.c?.[field] || ""; }); return el("div", {}, el("span", { className: "mu", textContent: t(label) }), a); }

  build() {
    this.live = []; this.first = this.ids[0]; const c = this.c, R = this.root; if (!c) return R.replaceChildren(...this.project());
    const m = this.p.media[c.media], kind = this.p.tracks[c.track].kind, one = this.ids.length === 1, S = []; if (!one) S.push(el("p", { className: "b mu", textContent: t("클립 {0}개 선택", this.ids.length) }));
    if (one && kind === "video") S.push(this.sec("shot", t("장면"), [this.area("label", "제목", 1), this.area("note", "내용"), this.area("words", "가사·대사"), this.area("prompt", "생성 프롬프트", 3)]));
    if (c.text) S.push(this.text(c));
    if (kind !== "audio") {
      S.push(this.sec("pic", t("화면"), [...LOOK.map((x) => this.prop(x)), ...(m ? [this.choose("채우기", [["", "맞추기"], ["cover", "꽉 채우기"], ["fill", "늘려 채우기"]], () => this.c.fit || "", (v) => this.set({ fit: v || null }, t("채우기")))] : []), this.choose("합성", [["normal", "보통"], ["add", "더하기"], ["screen", "스크린"], ["multiply", "곱하기"], ["overlay", "오버레이"]], () => this.c.blend || "normal", (v) => this.set({ blend: v }, t("합성"))), ...CROP.map((x) => this.prop(x))], this.reset([...LOOK, ...CROP], "화면")));
      S.push(this.sec("color", t("색"), COLOR.map((x) => this.prop(x)), this.reset(COLOR, "색")));
    }
    if (m && m.kind !== "image") S.push(this.speed());
    if (m && (m.kind === "audio" || m.hasAudio)) S.push(this.sec("sound", t("소리"), [...(kind === "video" ? [el("label", { className: "row" }, this.check(() => this.c.sound !== false, (v) => this.set({ sound: v ? null : false }, t("이 클립 소리"))), t("이 클립 소리"), el("i", { className: "sp" }), btn(t("소리 떼어내기"), () => this.app.run("detach")))] : []), this.prop(["gain", "음량", 0.2]), this.prop(["pan", "좌우", 0.5])]));
    const fps = this.p.settings.fps; S.push(this.sec("trans", t("전환"), [...(kind !== "audio" ? [this.choose("전환", [["", "없음"], ["dissolve", "디졸브"], ["dip", "어둡게 넘기기"], ["flash", "번쩍"], ["wipe", "밀어 닦기"], ["slide", "밀기"], ["zoom", "확대 넘기기"], ["blur", "흐려 넘기기"]], () => this.c.transition?.type || "", (v) => this.set({ transition: v ? { type: v, dur: this.c.transition?.dur || Math.round(fps / 2) } : null }, t("전환"))), ...(c.transition ? [this.number("길이", () => this.c.transition?.dur, (v) => this.set({ transition: { type: this.c.transition.type, dur: v } }, t("전환")), { min: 1, step: 0.3 })] : [])] : []), this.number("점점 나타남", () => this.c.fadeIn || 0, (v) => this.set({ fadeIn: Math.round(v) || null }, t("점점 나타남")), { min: 0, step: 0.5 }), this.number("점점 사라짐", () => this.c.fadeOut || 0, (v) => this.set({ fadeOut: Math.round(v) || null }, t("점점 사라짐")), { min: 0, step: 0.5 })]));
    if (one && m) S.push(this.takes(c)); R.replaceChildren(...S);
  }
  check(get, set) { const i = el("input", { type: "checkbox", checked: get(), onchange: () => set(i.checked) }); this.live.push(() => (i.checked = get())); return i; }
  reset(list, label) { return el("button", { type: "button", textContent: t("처음대로"), onclick: (e) => { e.preventDefault(); const n = Object.fromEntries(list.map(([k]) => [k, null])); this.app.commit(this.ids.map((id) => ({ op: "setClip", id, props: n, keys: n })), t(label) + " " + t("처음대로")); } }); }
  speed() {
    const n = num(() => M.speedOf(this.c) * 100, (v) => this.app.commit(this.ids.map((id) => { const c = this.app.doc.clips[id], total = M.mediaFrames(this.p, c.media), sp = v / 100, span = c.span ?? c.dur, dur = Math.max(1, Math.round(span / sp)); return { op: "setClip", id, dur, span: Math.min(total, dur * sp) }; }), t("속도")), { min: 5, max: 2000 }); this.live.push(n.refresh);
    const curve = { even: "M4 11H40", accel: "M4 19C22 19 34 14 40 3", decel: "M4 3C10 14 22 19 40 19", burst: "M4 18C16 18 16 4 22 4S28 18 40 18" }, names = { even: "일정하게", accel: "점점 빠르게", decel: "점점 느리게", burst: "가운데 빠르게" };
    return this.sec("speed", t("속도"), [this.line("속도", n), el("div", { className: "pc" }, M.PACES.map((k) => { const b = btn("", () => this.set({ pace: k }, t(names[k])), "box" + ((this.c.pace || "even") === k ? " on" : "")); b.title = t(names[k]); b.innerHTML = `<svg viewBox="0 0 44 22"><path d="${curve[k]}"/></svg>`; return b; })), el("label", { className: "row" }, this.check(() => !!this.c.reverse, (v) => this.set({ reverse: v || null }, t("거꾸로"))), t("거꾸로"))]);
  }
  text(c) {
    const T = (k, v, live) => { const ops = this.ids.filter((id) => this.app.doc.clips[id].text).map((id) => ({ op: "setClip", id, text: { [k]: v } })); live ? this.app.preview(ops) : this.app.commit(ops, t("글자")); }, get = (k) => this.c.text?.[k], n = (k, label, o) => this.number(label, () => get(k), (v) => T(k, v), { live: (v) => T(k, v, 1), ...o }), color = (k, label) => { const i = el("input", { type: "color", value: get(k), oninput: () => T(k, i.value, 1), onchange: () => T(k, i.value) }); return this.line(label, i); };
    const a = el("textarea", { rows: 3, value: c.text.text, oninput: () => T("text", a.value, 1), onchange: () => T("text", a.value), onkeydown: (e) => e.stopPropagation() }); this.textArea = a; this.live.push(() => { if (document.activeElement !== a) a.value = get("text"); });
    const f = el("input", { value: c.text.font, onchange: () => T("font", f.value.trim() || "Wanted Sans Variable"), onkeydown: (e) => e.stopPropagation() }); f.setAttribute("list", "fonts"); this.app.fonts();
    return this.sec("text", t("글자"), [a, this.line("글꼴", f), n("size", "크기", { min: 0.5, max: 60, step: 0.05 }), n("weight", "굵기", { min: 100, max: 1000, step: 5 }), this.choose("정렬", [["left", "왼쪽"], ["center", "가운데"], ["right", "오른쪽"]], () => get("align"), (v) => T("align", v)), color("color", "글자색"), n("stroke", "외곽선", { min: 0, max: 40, step: 0.1 }), color("strokeColor", "외곽선"), n("shadow", "그림자", { min: 0, max: 100 }), n("box", "바탕", { min: 0, max: 100 }), color("boxColor", "바탕"), n("track", "자간", { min: -20, max: 100, step: 0.2 }), n("line", "줄 간격", { min: 0.7, max: 3, step: 0.01 }), this.choose("움직임", [["none", "없음"], ["fade", "서서히"], ["rise", "떠오르기"], ["type", "타자"], ["words", "낱말씩"], ["pop", "튀어나오기"]], () => get("anim"), (v) => T("anim", v))]);
  }
  takes(c) {
    const app = this.app, cmp = app.player.compare, row = (id, now) => { const m = this.p.media[id]; if (!m) return null; const cv = el("canvas"); this.app.poster(cv, id, now ? c : null); return el("div", { className: "tk" }, cv, el("span", { textContent: m.name, title: m.name }), now ? el("b", { textContent: t("지금") }) : el("div", { className: "row" }, btn(cmp?.media === id ? t("비교 끝내기") : t("비교"), () => app.compare(cmp?.media === id ? null : { clip: this.ids[0], media: id })), btn(t("이걸로 바꾸기"), () => { app.compare(null); app.commit([{ op: "replace", id: this.ids[0], media: id }], t("이걸로 바꾸기")); }))); };
    return this.sec("takes", t("테이크"), [row(c.media, true), ...(c.takes || []).map((id) => row(id))]);
  }
  project() {
    const s = this.p.settings, set = (k, v) => this.app.commit([{ op: "settings", [k]: v }], t("프로젝트 설정")), col = el("input", { type: "color", value: s.background, onchange: () => set("background", col.value) });
    return [el("p", { className: "b mu", textContent: t("클립을 고르면 속성이 나옵니다") }), this.sec("set", t("프로젝트 설정"), [this.number("가로", () => this.p.settings.width, (v) => set("width", v), { min: 64, max: 7680, step: 2 }), this.number("세로", () => this.p.settings.height, (v) => set("height", v), { min: 64, max: 7680, step: 2 }), this.number("초당 프레임", () => this.p.settings.fps, (v) => set("fps", v), { min: 1, max: 120, step: 0.1 }), this.line("배경색", col)])];
  }
}

/* ================= requests ================= */
const TAGS = ["다른 장면으로", "더 길게", "더 짧게", "움직임 줄이기", "움직임 키우기", "색 바꾸기", "싱크 맞추기"];
export class Requests {
  constructor(app) {
    this.app = app; this.pin = null; this.tags = new Set(); this.list = el("div"); this.tgt = el("div", { className: "row mu" }); this.txt = el("textarea", { rows: 3, placeholder: t("무엇을 바꿀까요?") }); this.pinB = btn("", () => { if (this.pin) { this.pin = null; this.update(); app.pins(); } else app.pinMode(true); }); this.pinB.prepend(icon("pin")); this.tagRow = el("div", { className: "row tags" }, TAGS.map((x) => { const b = btn(t(x), () => { this.tags.has(x) ? this.tags.delete(x) : this.tags.add(x); b.classList.toggle("on"); }); return b; }));
    this.txt.onkeydown = (e) => { e.stopPropagation(); if (e.key === "Enter" && !e.shiftKey && !e.isComposing) { e.preventDefault(); this.send(); } };
    $("#req").replaceChildren(el("div", { className: "b" }, this.tgt, this.txt, this.tagRow, el("div", { className: "row" }, this.pinB, el("button", { id: "rsub", type: "button", textContent: t("요청 남기기"), style: "flex:1", onclick: () => this.send() }))), this.list);
  }
  targets() { const a = this.app, s = [...a.tl.sel].filter((id) => a.view.clips[id]); if (s.length) return s; const l = M.layersAt(a.view, Math.round(a.player.frame)).filter((x) => a.view.tracks[x.clip.track].kind === "video"); return l.length ? [l.at(-1).clip.id] : []; }
  name(id) { const c = this.app.view.clips[id]; return !c ? "×" : c.label || (c.text ? c.text.text : this.app.view.media[c.media]?.name.replace(/\.\w+$/, "")) || t("빈 샷"); }
  async send() { const ok = await this.app.commit([{ op: "addRequest", clips: this.targets(), text: this.txt.value, tags: [...this.tags].map((x) => t(x)), pin: this.pin, at: Math.round(this.app.player.frame) }], t("요청")); if (!ok) return; this.txt.value = ""; this.tags.clear(); this.tagRow.querySelectorAll(".on").forEach((b) => b.classList.remove("on")); this.pin = null; this.update(); this.app.pins(); }
  update() {
    const p = this.app.view, ids = this.targets(); this.tgt.textContent = ids.length ? ids.slice(0, 4).map((i) => this.name(i)).join(", ") + (ids.length > 4 ? " +" + (ids.length - 4) : "") : t("전체 영상"); this.pinB.lastChild.textContent = this.pin ? t("위치 지우기") : t("위치 찍기");
    const all = Object.entries(p.requests), n = all.filter(([, r]) => r.state !== "done").length; $("#nreq").textContent = n || ""; const sig = JSON.stringify(p.requests) + Object.keys(p.clips).length; if (sig === this.sig) return; if (this.list.contains(document.activeElement)) return; this.sig = sig;
    const order = { review: 0, open: 1, doing: 2, done: 3 }, at = (r) => p.clips[r.clips[0]]?.start ?? r.at ?? 0; all.sort((a, b) => order[a[1].state] - order[b[1].state] || at(a[1]) - at(b[1])); const live = all.filter(([, r]) => r.state !== "done"), done = all.filter(([, r]) => r.state === "done");
    this.list.replaceChildren(...(all.length ? live.map((x) => this.card(...x)) : [el("p", { className: "b mu", textContent: t("아직 요청이 없습니다. 클립을 고르고 바꿀 점을 적으면 클로드가 읽습니다.") })]), ...(done.length ? [el("details", {}, el("summary", { textContent: t("완료한 요청 {0}개", done.length) }), done.map((x) => this.card(...x)))] : []));
  }
  card(id, r) {
    const a = this.app, set = (f) => a.commit([{ op: "setRequest", id, ...f }], t("요청")), st = { open: "보냄", doing: "작업 중", review: "확인해 주세요", done: "완료" }[r.state], reply = el("input", { placeholder: t("다시 요청할 내용"), style: "flex:1", onkeydown: (e) => { e.stopPropagation(); if (e.key === "Enter" && !e.isComposing && reply.value.trim()) { const v = reply.value; reply.blur(); this.sig = ""; set({ state: "open", reply: v }); } } });
    return el("div", { className: "r" }, el("div", { className: "head", onclick: () => a.showRequest(r) }, el("i", { className: "m " + r.state }), el("b", { textContent: r.clips.map((c) => this.name(c)).join(", ") || t("전체 영상") }), el("i", { className: "sp" }), el("span", { className: "mu", textContent: t(st) })), r.tags?.length ? el("p", { className: "mu", textContent: r.tags.join(", ") }) : null, r.text ? el("p", { textContent: r.text }) : null, (r.thread || []).map((x) => el("p", { className: x.by === "claude" ? "claude" : "", textContent: (x.by === "claude" ? t("클로드") : t("나")) + ": " + x.text })),
      el("div", { className: "row" }, r.state === "done" ? btn(t("다시 요청"), () => set({ state: "open" })) : [r.state === "review" ? btn(t("완료"), () => set({ state: "done" }), "box yes") : null, reply, btn(t("지우기"), () => a.commit([{ op: "removeRequest", id }], t("요청")), "")]));
  }
}
