import * as M from "../core/model.js";
import { $, el, icon, paint, drag } from "./dom.js";
import { t } from "./i18n.js";

const RULER = 24, H = { video: 60, text: 30, audio: 46 }, EDGE = 7;
const store = (c) => { const { track, start, id, takes, ...f } = c; return f; };
/** Operation that places a copy of a clip. */
export const copyOp = (c, track, start, mode) => ({ op: "addClip", track, start, mode, ...JSON.parse(JSON.stringify(store(c))) });

export class Timeline {
  constructor(app) {
    this.app = app; this.cv = $("#tl"); this.z = 4; this.sx = 0; this.sy = 0; this.tool = "sel"; this.snap = localStorage.snap !== "0"; this.sel = new Set(); this.flash = new Map(); this.hover = null; this.rows = [];
    const c = this.cv; c.onpointerdown = (e) => this.down(e); c.onpointermove = (e) => { if (!this.busy) this.point(e); }; c.onpointerleave = () => { this.tip = null; }; c.oncontextmenu = (e) => { e.preventDefault(); this.menu(e); }; c.ondblclick = (e) => { const h = this.hit(e); if (h?.clip) app.openClip(h.clip); };
    c.parentNode.addEventListener("wheel", (e) => { e.preventDefault(); if (e.ctrlKey || e.altKey) this.zoom(this.z * Math.exp(-e.deltaY * 0.0022), this.xy(e)[0]); else if (e.shiftKey || Math.abs(e.deltaX) > Math.abs(e.deltaY)) this.scroll((e.deltaX || e.deltaY) / this.z); else if (this.total > c.clientHeight) { this.sy = Math.max(0, Math.min(this.total - c.clientHeight + 20, this.sy + e.deltaY)); this.draw(); } else this.scroll(e.deltaY / this.z); }, { passive: false });
    $("#mini").onpointerdown = (e) => { const go = (x) => { const m = $("#mini"), r = m.getBoundingClientRect(); this.sx = Math.max(0, ((x.clientX - r.left) / r.width) * this.len() - this.cv.clientWidth / this.z / 2); this.draw(); }; go(e); drag(e, go); };
    this.drop(); new ResizeObserver(() => this.draw()).observe(c);
  }
  get p() { return this.app.view; }
  len() { return Math.max(M.projectLength(this.p), 1) * 1.05 + 24; }
  X(f) { return (f - this.sx) * this.z; } F(x) { return x / this.z + this.sx; }
  xy(e) { const r = this.cv.getBoundingClientRect(); return [e.clientX - r.left, e.clientY - r.top]; }
  scroll(d) { this.sx = Math.max(0, Math.min(Math.max(0, this.len() - 60 / this.z), this.sx + d)); this.draw(); }
  zoom(z, at = this.X(this.app.player.frame)) { if (at < 0 || at > this.cv.clientWidth) at = this.cv.clientWidth / 2; const f = this.F(at); this.z = Math.max(0.02, Math.min(60, z)); this.sx = Math.max(0, f - at / this.z); this.draw(); }
  fit() { this.z = Math.max(0.02, Math.min(30, (this.cv.clientWidth - 30) / Math.max(24, M.projectLength(this.p)))); this.sx = 0; this.draw(); }
  follow(f) { const x = this.X(f), w = this.cv.clientWidth; if (this.app.player.playing && !this.busy && (x > w - 20 || x < 0)) { this.sx = Math.max(0, f - 40 / this.z); this.draw(); } $("#ph").style.transform = `translateX(${this.X(f)}px)`; $("#ph").hidden = x < -1 || x > w + 1; }
  layout() {
    const p = this.p; let y = RULER; this.rows = [...M.pictureTracks(p).reverse(), ...M.audioTracks(p)].map((tr) => { const h = tr.height || H[tr.kind], r = { ...tr, y: y - this.sy, h }; y += h; return r; }); this.total = y;
    const sig = JSON.stringify(this.rows) ; if (sig !== this.headSig) { this.headSig = sig; this.heads(); }
  }
  heads() {
    const T = (id, k, label, n) => { const tr = this.p.tracks[id]; return el("button", { title: t(label), className: tr[k] ? "on" : "", onclick: () => this.app.commit([{ op: "setTrack", id, [k]: !tr[k] }], t(label)) }, n.length === 1 ? n : icon(n)); };
    $("#heads").replaceChildren(...this.rows.map((r) => { const h = el("div", { className: "th", style: `top:${r.y}px;height:${r.h}px`, title: r.name }, el("b", { textContent: r.name, ondblclick: () => this.app.renameTrack(r.id) }), ...(r.kind !== "audio" ? [T(r.id, "hidden", "숨기기", "eye")] : []), ...(r.kind !== "text" ? [T(r.id, "muted", "소리 끄기", "mute"), T(r.id, "solo", "솔로", "S")] : []), T(r.id, "locked", "잠그기", "lock")); h.oncontextmenu = (e) => { e.preventDefault(); this.app.trackMenu(e, r.id); }; return h; }), el("div", { className: "th", style: `top:0;height:${RULER}px;z-index:2` }, el("b", {}), el("button", { title: t("영상 트랙 추가"), textContent: "+V", onclick: () => this.app.run("vtrack") }), el("button", { title: t("소리 트랙 추가"), textContent: "+A", onclick: () => this.app.run("atrack") })));
  }
  draw() { if (this.raf) return; this.raf = requestAnimationFrame(() => { this.raf = 0; if (this.app.view && this.cv.clientWidth) this.render(); }); }

  render() {
    this.layout(); const p = this.p, fps = p.settings.fps, [g, W, Hh] = paint(this.cv), font = '"Wanted Sans Variable","Malgun Gothic",sans-serif'; g.textBaseline = "middle";
    for (const r of this.rows) { g.fillStyle = r.kind === "audio" ? "#151716" : "#171717"; g.fillRect(0, r.y, W, r.h - 1); }
    const lp = this.app.range; if (lp) { g.fillStyle = "#ff8a1f14"; g.fillRect(this.X(lp[0]), RULER, (lp[1] - lp[0]) * this.z, Hh); }
    const open = {}; for (const r of Object.values(p.requests)) if (r.state !== "done") for (const c of r.clips) open[c] = open[c] === "open" ? "open" : r.state;
    for (const r of this.rows) for (const c of M.clipsOf(p, r.id)) {
      const x = this.X(c.start), w = c.dur * this.z; if (x > W || x + w < 0) continue; const y = r.y + 1, h = r.h - 3, sel = this.sel.has(c.id), m = p.media[c.media];
      g.save(); g.beginPath(); g.rect(x, y, Math.max(1, w - 1), h); g.clip(); g.globalAlpha = c.disabled || r.hidden || (r.muted && r.kind === "audio") ? 0.35 : 1;
      g.fillStyle = c.color || (r.kind === "audio" ? "#1f3a33" : r.kind === "text" ? "#3f3558" : m ? "#2c3642" : "#3a3a3a"); g.fillRect(x, y, w, h);
      const top = r.kind === "text" ? h : 16;
      if (m && r.kind === "video" && w > 6) { const wave = m.hasAudio && c.sound !== false && h > 50 ? 14 : 0; this.thumbs(g, c, x, y + top, w, h - top - wave, W, fps); if (wave) this.wave(g, c, x, y + h - wave, w, wave, W, fps, "#7fae9e"); }
      if (r.kind === "audio") this.wave(g, c, x, y + top, w, h - top, W, fps, "#58b795");
      if (!m && !c.text && r.kind === "video") { g.strokeStyle = "#555"; g.setLineDash([4, 4]); g.strokeRect(x + 2, y + top + 1, w - 5, h - top - 3); g.setLineDash([]); }
      if (c.transition) { const tw = c.transition.dur * this.z; g.fillStyle = "#ffffff30"; g.beginPath(); g.moveTo(x, y + h); g.lineTo(x + tw, y + top); g.lineTo(x + tw, y + h); g.fill(); g.strokeStyle = "#ffffffa0"; g.beginPath(); g.moveTo(x, y + h); g.lineTo(x + tw, y + top); g.stroke(); }
      g.fillStyle = "#00000070"; for (const [k, a] of [["fadeIn", 0], ["fadeOut", 1]]) if (c[k]) { const fw = c[k] * this.z, x0 = a ? x + w : x, s = a ? -1 : 1; g.beginPath(); g.moveTo(x0, y + top); g.lineTo(x0 + s * fw, y + top); g.lineTo(x0, y + h); g.fill(); }
      if (w > 14) { g.fillStyle = r.kind === "text" ? "transparent" : "#0006"; g.fillRect(x, y, w, 16); g.fillStyle = "#eee"; g.font = `12px ${font}`; const v = M.speedOf(c); g.fillText((c.text ? c.text.text.replace(/\n/g, " ") : c.label || (m ? m.name.replace(/\.\w+$/, "") : c.note || t("빈 샷"))) + (Math.abs(v - 1) > 0.001 && m ? `  ${Math.round(v * 100)}%` : "") + (c.reverse ? " ◀" : ""), Math.max(x, 0) + 5 + (open[c.id] ? 11 : 0), y + (r.kind === "text" ? h / 2 : 8.5)); }
      if (open[c.id]) { g.fillStyle = { open: "#ff5b45", doing: "#d9a441", review: "#5db4ff" }[open[c.id]]; g.beginPath(); g.arc(Math.max(x, 0) + 8, y + 8, 4, 0, 7); g.fill(); }
      if (c.keys && sel) { g.fillStyle = "#ff8a1f"; for (const L of Object.values(c.keys)) for (const [f] of L) { const kx = x + f * this.z; g.beginPath(); g.moveTo(kx, y + h - 9); g.lineTo(kx + 4, y + h - 5); g.lineTo(kx, y + h - 1); g.lineTo(kx - 4, y + h - 5); g.fill(); } }
      if (sel && w > 40 && r.kind !== "text") { g.fillStyle = "#fff"; for (const fx of [x + (c.fadeIn || 0) * this.z, x + w - (c.fadeOut || 0) * this.z]) g.fillRect(Math.max(x + 1, Math.min(x + w - 7, fx - 3)), y + top, 6, 6); }
      g.restore(); const fl = this.flash.get(c.id);
      if (sel || fl) { g.strokeStyle = sel ? "#ff8a1f" : "#5db4ff"; g.lineWidth = 2; g.strokeRect(x + 1, y + 1, Math.max(1, w - 3), h - 2); g.lineWidth = 1; }
    }
    // ruler
    g.fillStyle = "#232323"; g.fillRect(0, 0, W, RULER); const steps = [1, 2, 5, 10, fps, fps * 2, fps * 5, fps * 10, fps * 30, fps * 60, fps * 120, fps * 300, fps * 600].map(Math.round), st = steps.find((s) => s * this.z >= 84) || steps.at(-1), sub = steps.filter((s) => st % s === 0 && s * this.z >= 7)[0] || st;
    g.font = `12px ${font}`; g.strokeStyle = "#5a5a5a"; g.fillStyle = "#b5b5b5"; g.beginPath(); for (let f = Math.floor(this.sx / sub) * sub; this.X(f) < W; f += sub) { const x = Math.round(this.X(f)) + 0.5, big = f % st === 0; g.moveTo(x, big ? 14 : 19); g.lineTo(x, RULER); if (big) g.fillText(M.timecode(f, fps).replace(/^00:/, ""), x + 4, 9); } g.stroke();
    if (lp) { g.fillStyle = "#ff8a1f"; g.fillRect(this.X(lp[0]), RULER - 4, (lp[1] - lp[0]) * this.z, 3); }
    for (const [, m] of Object.entries(p.markers)) { const x = this.X(m.at); if (x < -8 || x > W + 8) continue; if (m.kind === "beat") { g.fillStyle = "#6cc39180"; g.fillRect(x, RULER - 5, 1, 5); if (this.z > 1.2) { g.fillStyle = "#6cc39116"; g.fillRect(x, RULER, 1, Hh); } } else { g.fillStyle = m.color || "#6cc391"; g.beginPath(); g.moveTo(x - 5, 11); g.lineTo(x + 5, 11); g.lineTo(x + 5, 17); g.lineTo(x, 23); g.lineTo(x - 5, 17); g.fill(); if (m.label && this.z > 0.5) g.fillText(m.label, x + 8, 17); } }
    if (this.box) { const [a, b, c, d] = this.box; g.fillStyle = "#ff8a1f20"; g.strokeStyle = "#ff8a1f"; g.fillRect(a, b, c - a, d - b); g.strokeRect(a, b, c - a, d - b); }
    if (this.snapAt != null) { g.fillStyle = "#fff"; g.fillRect(Math.round(this.X(this.snapAt)), RULER, 1, Hh); }
    if (this.dropAt) { g.fillStyle = "#ff8a1f50"; g.fillRect(this.X(this.dropAt.f), this.dropAt.y, Math.max(3, this.dropAt.n * this.z), this.dropAt.h); }
    this.follow(this.app.player.frame); this.mini();
  }
  thumbs(g, c, x, y, w, h, W, fps) {
    const m = this.p.media[c.media], sheet = this.app.lib.thumbs(this.p, c.media); if (!sheet || h < 6) return; const tw = (h * 16) / 9, img = m.kind === "image", step = Math.max(0.25, (m.duration || 0) / 200), n = img ? 1 : Math.max(1, Math.min(200, Math.ceil(m.duration / step)));
    for (let i = Math.max(0, Math.floor(-x / tw)); i * tw < w && x + i * tw < W; i++) { const s = M.sourceFrame(c, Math.min(c.dur - 1, (i * tw) / this.z)) / fps, k = img ? 0 : Math.max(0, Math.min(n - 1, Math.floor(s / step))); g.drawImage(sheet, (k % 20) * 160, Math.floor(k / 20) * 90, 160, 90, x + i * tw, y, tw, h); }
  }
  wave(g, c, x, y, w, h, W, fps, color) {
    const d = this.app.lib.wave(this.p, c.media); if (!d) return; g.fillStyle = color; const a = Math.max(0, Math.floor(-x)), b = Math.min(w, W - x), amp = 10 ** (M.propAt(c, "gain", 0) / 20); g.beginPath();
    for (let i = a; i < b; i++) { let s0 = (M.sourceFrame(c, i / this.z) / fps) * 100, s1 = (M.sourceFrame(c, (i + 1) / this.z) / fps) * 100, v = 0; if (s1 < s0) [s0, s1] = [s1, s0]; for (let j = Math.floor(s0), e = Math.min(d.length, Math.max(Math.floor(s0) + 1, Math.ceil(s1))), q = Math.max(1, Math.floor((e - j) / 40)); j < e; j += q) v = Math.max(v, d[j] || 0); const k = Math.max(0.5, Math.min(h, (v / 255) * amp * h)); g.rect(x + i, y + (h - k) / 2, 1, k); } g.fill();
  }
  mini() { const [g, W, h] = paint($("#mini")), n = this.len(), k = W / n; const R = this.rows, q = (h - 2) / Math.max(1, R.length); R.forEach((r, i) => { g.fillStyle = r.kind === "audio" ? "#2f6b58" : r.kind === "text" ? "#6a5a96" : "#5b6b7d"; for (const c of M.clipsOf(this.p, r.id)) g.fillRect(c.start * k, 1 + i * q, Math.max(1, c.dur * k - 0.5), Math.max(1, q - 0.5)); }); g.strokeStyle = "#ff8a1f"; g.strokeRect(this.sx * k + 0.5, 0.5, Math.min(W - 1, (this.cv.clientWidth / this.z) * k), h - 1); g.fillStyle = "#ff8a1f"; g.fillRect(this.app.player.frame * k, 0, 1, h); }

  /* ---------- pointing ---------- */
  row(y) { return this.rows.find((r) => y >= r.y && y < r.y + r.h); }
  hit(e) {
    const [x, y] = this.xy(e); if (y < RULER) return { ruler: true, x, y }; const r = this.row(y); if (!r) return { x, y }; const L = M.clipsOf(this.p, r.id), f = this.F(x), c = L.find((c) => f >= c.start && f < M.endOf(c)); if (!c) { const n = L.find((c) => Math.abs(this.X(c.start) - x) < EDGE || Math.abs(this.X(M.endOf(c)) - x) < EDGE); return n ? { x, y, r, clip: n.id, c: n, edge: Math.abs(this.X(n.start) - x) < EDGE ? "in" : "out" } : { x, y, r }; }
    const a = this.X(c.start), b = this.X(M.endOf(c)), edge = Math.min(EDGE, (b - a) / 4), top = r.y + 17, o = { x, y, r, clip: c.id, c };
    if (this.sel.has(c.id) && b - a > 40 && r.kind !== "text" && y >= top && y < top + 9) { if (Math.abs(x - a - (c.fadeIn || 0) * this.z) < 6 && (c.fadeIn || x - a > 1)) return { ...o, fade: "fadeIn" }; if (Math.abs(b - (c.fadeOut || 0) * this.z - x) < 6) return { ...o, fade: "fadeOut" }; }
    if (c.transition && Math.abs(x - a - c.transition.dur * this.z) < 5 && y > top + 9) return { ...o, trans: true };
    if (x - a < edge) o.edge = "in"; else if (b - x < edge) o.edge = "out"; return o;
  }
  point(e) { const h = this.hit(e), T = this.tool; this.cv.style.cursor = h.ruler ? "default" : T === "cut" ? "crosshair" : T === "slip" ? (h.clip ? "ew-resize" : "default") : h.fade || h.trans ? "pointer" : h.edge ? (T === "roll" ? "col-resize" : h.edge === "in" ? "w-resize" : "e-resize") : "default"; }
  snapTo(f, skip, extra = []) { this.snapAt = null; if (!this.snap || this.noSnap) return Math.round(f); let best = 9 / this.z, at = null; const see = (v) => { const d = Math.abs(v - f); if (d < best) { best = d; at = v; } }; see(this.app.player.frame); see(0); for (const [id, c] of Object.entries(this.app.doc.clips)) if (!skip?.has(id)) { see(c.start); see(M.endOf(c)); } for (const m of Object.values(this.p.markers)) see(m.at); (this.app.range || []).forEach(see); extra.forEach(see); if (at !== null) { this.snapAt = at; return at; } return Math.round(f); }
  /** Snap whichever of several edges is closest; returns the frame offset to use. */
  snapDelta(d, edges, skip) { let best = null, mark = null; for (const e of edges) { const s = this.snapTo(e + d, skip); if (this.snapAt !== null && (best === null || Math.abs(s - e - d) < Math.abs(best - d))) { best = s - e; mark = this.snapAt; } } this.snapAt = mark; return best ?? Math.round(d); }
  select(ids, add) { if (!add) this.sel.clear(); for (const id of ids) this.sel.add(id); this.app.selected(); this.draw(); }

  down(e) {
    if (e.button === 2) return; const app = this.app, h = this.hit(e), doc = app.doc; this.cv.focus({ preventScroll: true });
    if (e.button === 1) { const x0 = e.clientX, s0 = this.sx, y0 = e.clientY, v0 = this.sy; e.preventDefault(); return this.go(e, (m) => { this.sx = Math.max(0, s0 - (m.clientX - x0) / this.z); this.sy = Math.max(0, Math.min(Math.max(0, this.total - this.cv.clientHeight), v0 - (m.clientY - y0))); this.draw(); }); }
    if (h.ruler) { const go = (m) => { this.noSnap = !m.shiftKey; app.player.seek(this.snapTo(this.F(this.xy(m)[0]))); this.snapAt = null; }; go(e); return this.go(e, go); }
    if (this.tool === "cut") { const at = this.snapTo(this.F(h.x)); this.snapAt = null; if (h.clip) app.commit([e.shiftKey ? { op: "split", at } : { op: "split", at, id: h.clip }], t("자르기")); return; }
    if (!h.clip) { // marquee
      if (!e.shiftKey) this.select([]); const base = new Set(this.sel); return this.go(e, (m) => { const [x, y] = this.xy(m), a = Math.min(x, h.x), b = Math.max(x, h.x), c = Math.min(y, h.y), d = Math.max(y, h.y); this.box = [a, c, b, d]; const ids = new Set(base); for (const r of this.rows) if (r.y < d && r.y + r.h > c && !r.locked) for (const k of M.clipsOf(this.p, r.id)) if (this.X(k.start) < b && this.X(M.endOf(k)) > a) ids.add(k.id); this.sel = ids; app.selected(true); this.draw(); }, () => { this.box = null; app.selected(); this.draw(); });
    }
    const many = e.shiftKey || (e.ctrlKey && !h.edge); if (many) { const s = new Set(this.sel); s.has(h.clip) ? s.delete(h.clip) : s.add(h.clip); if (e.shiftKey) { this.select(s); return; } } else if (!this.sel.has(h.clip)) this.select([h.clip]);
    const c = doc.clips[h.clip], x0 = h.x, y0 = h.y; if (!c || doc.tracks[c.track].locked) return; let ops = null, label = ""; const show = (o, l) => { ops = o; label = l; app.preview(o); this.draw(); }, end = () => { this.snapAt = null; if (ops) app.commit(ops, label); else app.preview(null); };
    const df = (m) => (this.xy(m)[0] - x0) / this.z, moved = (m) => Math.abs(this.xy(m)[0] - x0) > 3 || Math.abs(this.xy(m)[1] - y0) > 6;
    if (h.fade) return this.go(e, (m) => { const d = df(m) * (h.fade === "fadeIn" ? 1 : -1), v = Math.max(0, Math.min(c.dur, Math.round((c[h.fade] || 0) + d))); show([{ op: "setClip", id: h.clip, [h.fade]: v || null }], h.fade === "fadeIn" ? t("점점 나타남") : t("점점 사라짐")); }, end);
    if (h.trans) return this.go(e, (m) => show([{ op: "setClip", id: h.clip, transition: { type: c.transition.type, dur: Math.max(1, Math.round(c.transition.dur + df(m))) } }], t("전환")), end);
    if (this.tool === "slip") return c.media && this.go(e, (m) => show([{ op: "slip", id: h.clip, by: -Math.round(df(m)) * (c.reverse ? -1 : 1) * M.speedOf(c) }], t("속 옮기기")), end);
    if (h.edge) {
      const L = M.clipsOf(doc, c.track), other = h.edge === "in" ? L.find((x) => M.endOf(x) === c.start) : L.find((x) => x.start === M.endOf(c)), ripple = this.tool === "ripple";
      return this.go(e, (m) => { if (!moved(m) && !ops) return; this.noSnap = m.altKey; const at = h.edge === "in" ? c.start : M.endOf(c), to = this.snapTo(at + df(m), new Set([h.clip])); app.player.playing || app.player.seekQuiet?.(to); if ((this.tool === "roll" || m.ctrlKey) && other) show([{ op: "roll", left: h.edge === "in" ? other.id : h.clip, right: h.edge === "in" ? h.clip : other.id, to }], t("경계 옮기기")); else show([{ op: "trim", id: h.clip, edge: h.edge, to, ripple }], ripple ? t("당겨 다듬기") : t("길이")); }, end);
    }
    const ids = [...this.sel].filter((id) => doc.clips[id] && !doc.tracks[doc.clips[id].track].locked), set = new Set(ids), cs = ids.map((id) => doc.clips[id]), edges = cs.flatMap((k) => [k.start, M.endOf(k)]), kinds = [...M.pictureTracks(doc).reverse(), ...M.audioTracks(doc)];
    this.go(e, (m) => {
      if (!ops && !moved(m)) return; this.noSnap = false; const delta = Math.max(-Math.min(...cs.map((k) => k.start)), this.snapDelta(df(m), edges, m.altKey ? null : set)), over = this.row(this.xy(m)[1]), map = {};
      if (over && over.id !== c.track) { const i = kinds.findIndex((k) => k.id === c.track), j = kinds.findIndex((k) => k.id === over.id); for (const k of new Set(cs.map((x) => x.track))) { const n = kinds[kinds.findIndex((q) => q.id === k) + j - i]; if (n && n.kind === doc.tracks[k].kind && !n.locked) map[k] = n.id; else { for (const q in map) delete map[q]; break; } } }
      const mode = m.ctrlKey ? "insert" : "overwrite";
      if (m.altKey) show(cs.map((k) => copyOp(k, map[k.track] || k.track, k.start + delta, mode)), t("복제")); else if (!delta && !Object.keys(map).length) { ops = null; app.preview(null); this.draw(); } else show([{ op: "move", ids, delta, trackMap: map, mode }], t("배치"));
    }, (m) => { if (!ops && !moved(m) && !many) this.select([h.clip]); if (!ops && many) { const s = new Set(this.sel); s.has(h.clip) ? s.delete(h.clip) : s.add(h.clip); this.select(s); } end(); });
  }
  go(e, move, up) { this.busy = true; drag(e, (m) => { const [x] = this.xy(m), w = this.cv.clientWidth; if (x < 0) this.scroll(-12 / this.z); else if (x > w) this.scroll(12 / this.z); move(m); }, (m) => { this.busy = false; up?.(m); this.draw(); }); }
  menu(e) { const h = this.hit(e); if (h.clip) { if (!this.sel.has(h.clip)) this.select([h.clip]); this.app.popup(e, ["split", "del", "rdel", 0, "copy", "cutc", "dup", 0, "dissolve", "detach", "toggle", 0, "req"]); } else this.app.popup(e, ["paste", 0, "text", "addshot", 0, "marker", "vtrack", "ttrack", "atrack"]); }

  /* ---------- dropping media ---------- */
  drop() {
    const lane = $("#lane"), app = this.app, place = (e) => { const ids = app.dragging || [], p = app.doc, m = p.media[ids[0]], y = this.xy(e)[1], kind = m?.kind === "audio" ? "audio" : "video"; let r = this.row(y); if (!r || r.kind !== kind) { const R = this.rows.filter((r) => r.kind === kind && !r.locked); r = kind === "audio" ? R[0] : R.at(-1); } const n = ids.reduce((s, id) => s + (M.mediaFrames(p, id) === Infinity ? p.settings.fps * 3 : Math.floor(M.mediaFrames(p, id) + 1e-6)), 0); return r && { f: Math.max(0, this.snapDelta(this.F(this.xy(e)[0]), ids.length ? [0, n] : [0])), y: r.y, h: r.h, n, id: r.id }; };
    lane.ondragover = (e) => { e.preventDefault(); this.dropAt = place(e); this.draw(); }; lane.ondragleave = () => { this.dropAt = this.snapAt = null; this.draw(); };
    lane.ondrop = async (e) => { e.preventDefault(); const at = place(e), mode = e.ctrlKey ? "insert" : "overwrite"; this.dropAt = this.snapAt = null; let ids = app.dragging; if (e.dataTransfer.files.length) ids = await app.dropFiles(e.dataTransfer.files); app.dragging = null; this.draw(); if (ids?.length && at) app.place(ids, at.f, mode, at.id); };
  }
}
