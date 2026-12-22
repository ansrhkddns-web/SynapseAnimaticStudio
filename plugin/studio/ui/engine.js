// Picture and sound. One compositor and one mixer serve the preview, Claude's still frames and the export,
// so what you see is what you get.
import * as MB from "../vendor/mediabunny.min.mjs";
import * as M from "../core/model.js";

/* ================= sources ================= */
const url = (key, id, m, name = "source") => `/api/p/${key}/${name}?id=${id}&v=${m.size || 0}-${m.mtime || 0}`;

/** Bounded range reads. Open-ended streams would hold the browser's six connections and stall everything else. */
function ranges(u) {
  const read = async (a, b) => { const r = await fetch(u, { headers: { range: `bytes=${a}-${b - 1}` } }); if (r.status !== 206) throw new Error("Failed to read media"); return r; };
  return new MB.CustomSource({ getSize: async () => { const r = await read(0, 1); await r.arrayBuffer(); return +r.headers.get("content-range").split("/")[1]; }, read: async (a, b) => new Uint8Array(await (await read(a, b)).arrayBuffer()), prefetchProfile: "network", maxCacheSize: 4 << 20, handleUnhandledError: (e) => console.warn("media", e) });
}
class Source {
  constructor(key, id, m) { this.key = key; this.id = id; this.m = m; this.chunks = new Map(); }
  get input() { return (this._in ||= new MB.Input({ formats: MB.ALL_FORMATS, source: ranges(url(this.key, this.id, this.m)) })); }
  video() {
    return (this._v ||= (async () => {
      if (this.m.kind === "image") { const r = await fetch(url(this.key, this.id, this.m)); if (!r.ok) throw new Error("missing"); return { image: await createImageBitmap(await r.blob()) }; }
      const t = await this.input.getPrimaryVideoTrack(); if (!t || !(await t.canDecode())) throw new Error("cannot decode " + this.m.name);
      return { sink: new MB.VideoSampleSink(t), first: await t.getFirstTimestamp(), end: await t.computeDuration() };
    })());
  }
  /** Source position in seconds -> timestamp safely inside the frame shown there. */
  static stamp(v, s, fps) { return Math.max(v.first, Math.min(v.first + s + 0.002, v.end - 0.5 / (fps || 24))); }
  audio() {
    return (this._a ||= (async () => {
      const t = await this.input.getPrimaryAudioTrack(); if (!t || !(await t.canDecode())) return null;
      return { sink: new MB.AudioBufferSink(t), first: Math.max(0, await t.getFirstTimestamp()), rate: await (t.getSampleRate?.() ?? t.sampleRate) };
    })());
  }
  /** Five-second blocks of decoded sound, stereo. */
  pcm(n) {
    let c = this.chunks.get(n); if (c) { this.chunks.delete(n); this.chunks.set(n, c); return c; }
    c = (async () => {
      const a = await this.audio(); if (!a) return null;
      const len = Math.round(5 * a.rate), at = n * len, L = new Float32Array(len), R = new Float32Array(len);
      for await (const { buffer, timestamp } of a.sink.buffers(at / a.rate, (at + len) / a.rate)) {
        const o = Math.round(timestamp * a.rate) - at, l = buffer.getChannelData(0), r = buffer.numberOfChannels > 1 ? buffer.getChannelData(1) : l;
        for (let i = Math.max(0, -o), e = Math.min(l.length, len - o); i < e; i++) { L[o + i] = l[i]; R[o + i] = r[i]; }
      }
      return { L, R };
    })().catch((e) => { console.warn(this.m.name, e); return null; });
    this.chunks.set(n, c); if (this.chunks.size > 24) this.chunks.delete(this.chunks.keys().next().value);
    return c;
  }
  dispose() { try { this._in?.dispose?.(); } catch {} this._v?.then((v) => v.image?.close()).catch(() => {}); }
}
export class Library {
  constructor(key) { this.key = key; this.map = new Map(); this.sheets = new Map(); this.waiting = []; this.onload = () => {}; this.first = () => new Set(); }
  get(p, id) {
    const m = p.media[id]; if (!m) return null; const v = `${m.path}|${m.size}|${m.mtime}`; let s = this.map.get(id);
    if (!s || s.ver !== v) { s?.dispose(); s = new Source(this.key, id, m); s.ver = v; this.map.set(id, s); } return s;
  }
  /** Thumbnail sheet as an <img>, waveform as bytes; null until loaded. */
  thumbs(p, id) { return this.#lazy("t" + id, p.media[id], async (m) => { const i = new Image(); i.src = url(this.key, id, m, "thumbs"); await i.decode(); return i; }); }
  wave(p, id) { return this.#lazy("w" + id, p.media[id], async (m) => { const r = await fetch(url(this.key, id, m, "wave")); return r.ok ? new Uint8Array(await r.arrayBuffer()) : null; }); }
  #lazy(k, m, f) { if (!m) return null; const e = this.sheets.get(k); if (e) return e.v; const n = { v: null }; this.sheets.set(k, n); this.waiting.push({ k, go: () => f(m).then((v) => { n.v = v; this.onload(); }, () => {}) }); this.#pump(); return null; }
  /** Two at a time, pictures on screen first: the browser allows six connections and playback needs them more. */
  async #pump() { if (this.pumping >= 2) return; this.pumping = (this.pumping || 0) + 1; while (this.waiting.length) { const see = this.first(), at = (f) => this.waiting.findIndex(f), a = at((w) => see.has(w.k)), i = a < 0 ? at((w) => w.k[0] === "w") : a; await this.waiting.splice(Math.max(0, i), 1)[0].go(); } this.pumping--; }
}

/* ================= text ================= */
const wrapText = (g, text, w) => text.split("\n").flatMap((line) => { const out = []; let cur = ""; for (const word of line.split(/(?<=\s)/)) { if (cur && g.measureText((cur + word).trimEnd()).width > w) { out.push(cur.trimEnd()); cur = word; } else cur += word; } out.push(cur.trimEnd()); return out; });
export function drawText(g, t, W, H, k, dur, fps) {
  g.clearRect(0, 0, W, H);
  const px = (t.size / 100) * H, u = Math.min(1, k / Math.max(1, fps * 0.4)), out = Math.min(1, (dur - 1 - k) / Math.max(1, fps * 0.25)), e = 1 - (1 - u) ** 3;
  g.font = `${t.weight} ${px}px "${t.font}", "Wanted", sans-serif`; g.letterSpacing = `${(t.track / 100) * px}px`; g.textBaseline = "alphabetic"; g.textAlign = "left";
  const lines = wrapText(g, t.text, W * 0.9), widths = lines.map((l) => g.measureText(l).width), lh = px * t.line, bw = Math.max(...widths), bh = lines.length * lh, x0 = t.align === "left" ? W * 0.05 : t.align === "right" ? W * 0.95 - bw : (W - bw) / 2, y0 = (H - bh) / 2;
  let alpha = 1, dy = 0, sc = 1;
  if (t.anim === "fade") alpha = Math.min(u, Math.max(0, out)); if (t.anim === "rise") { alpha = Math.min(u, Math.max(0, out)); dy = (1 - e) * px * 0.6; } if (t.anim === "pop") { alpha = Math.min(1, u * 3); sc = 1 + 2.7 * (u - 1) ** 3 + 1.7 * (u - 1) ** 2; }
  g.save(); g.globalAlpha = alpha; g.translate(W / 2, H / 2 + dy); g.scale(sc, sc); g.translate(-W / 2, -H / 2);
  if (t.box > 0) { g.globalAlpha = alpha * (t.box / 100); g.fillStyle = t.boxColor; const p = px * 0.35; g.fillRect(x0 - p, y0 - p * 0.5, bw + 2 * p, bh + p); g.globalAlpha = alpha; }
  const total = lines.join("").length, words = t.text.split(/\s+/).filter(Boolean).length, speed = Math.max(1, dur * 0.6); let seen = 0, w = 0;
  lines.forEach((l, i) => {
    const x = x0 + (t.align === "center" ? (bw - widths[i]) / 2 : t.align === "right" ? bw - widths[i] : 0), y = y0 + i * lh + lh / 2 + px * 0.36;
    const put = (s, sx, a = 1) => {
      if (!s) return; g.save(); g.globalAlpha *= a;
      if (t.shadow > 0) { g.shadowColor = `rgba(0,0,0,${t.shadow / 100})`; g.shadowBlur = px * 0.18; g.shadowOffsetY = px * 0.03; }
      if (t.stroke > 0) { g.lineJoin = "round"; g.lineWidth = (t.stroke / 100) * px * 2; g.strokeStyle = t.strokeColor; g.strokeText(s, sx, y); g.shadowColor = "transparent"; }
      g.fillStyle = t.color; g.fillText(s, sx, y); g.restore();
    };
    if (t.anim === "type") { const n = Math.floor((total * (k + 1)) / speed) - seen; put(l.slice(0, Math.max(0, n)), x); seen += l.length; }
    else if (t.anim === "words") { let sx = x; for (const part of l.split(/(?<=\s)/)) { put(part, sx, Math.max(0, Math.min(1, (k + 1 - (w * speed) / Math.max(1, words)) / (fps * 0.15)))); sx += g.measureText(part).width; w++; } }
    else put(l, x);
  });
  g.restore();
}

/* ================= compositor ================= */
const VS = `#version 300 es
in vec2 a;out vec2 uv;void main(){uv=a*.5+.5;gl_Position=vec4(a,0,1);}`;
const LAYER = `#version 300 es
precision highp float;in vec2 uv;out vec4 o;uniform sampler2D s;uniform vec2 res,src,pos;uniform float scale,rot,alpha,flat_;uniform vec4 crop;
uniform float ex,ct,sat,temp,tint,sh,hi;
void main(){vec2 p=(uv-.5-vec2(pos.x,-pos.y))*res;float c=cos(rot),n=sin(rot);p=mat2(c,n,-n,c)*p;p/=src*scale;vec2 q=vec2(p.x+.5,.5-p.y);
vec2 w=max(fwidth(q),1e-6);vec2 lo=vec2(crop.x,crop.z),up=1.-vec2(crop.y,crop.w);vec2 e=clamp((q-lo)/w+.5,0.,1.)*clamp((up-q)/w+.5,0.,1.);
vec4 t=texture(s,clamp(q,vec2(0.),vec2(1.)));if(flat_>.5){t.rgb=t.a>0.?t.rgb/t.a:t.rgb;}
vec3 v=t.rgb;
if(ex!=0.||temp!=0.||tint!=0.){v=pow(max(v,0.),vec3(2.2))*exp2(ex)*vec3(1.+temp*.35,1.-tint*.2,1.-temp*.35);v=mix(v,1.-exp(-(v-.8)*1.4)*.2+0.*v,step(.8,v)*step(1e-4,abs(ex)));v=pow(max(v,0.),vec3(1./2.2));}
float y=dot(v,vec3(.2126,.7152,.0722));v+=sh*.35*(1.-smoothstep(0.,.6,y))*(y+.12)+hi*.35*smoothstep(.4,1.,y);
v=(v-.45)*(ct>0.?1.+ct*1.2:1.+ct*.8)+.45;y=dot(v,vec3(.2126,.7152,.0722));v=mix(vec3(y),v,sat);
float a=t.a*alpha*e.x*e.y;o=vec4(clamp(v,0.,1.)*a,a);}`;
const BLUR = `#version 300 es
precision highp float;in vec2 uv;out vec4 o;uniform sampler2D s;uniform vec2 d;void main(){vec4 c=vec4(0);float w=0.;for(int i=-12;i<=12;i++){float f=float(i)/12.;float g=exp(-4.5*f*f);c+=texture(s,uv+d*f)*g;w+=g;}o=c/w;}`;
const MIX = `#version 300 es
precision highp float;in vec2 uv;out vec4 o;uniform sampler2D s,b;uniform int mode;uniform float vig,grain,seed,asp;
float h(vec2 p){p=fract(p*vec2(443.897,441.423)+seed);p+=dot(p,p.yx+19.19);return fract((p.x+p.y)*p.x);}
void main(){vec4 a=texture(s,uv),d=texture(b,uv);vec3 c=a.a>0.?a.rgb/a.a:vec3(0),g=d.rgb;
if(vig>0.){vec2 p=(uv-.5)*vec2(asp,1.);c*=1.-vig*smoothstep(.3,1.05,length(p)*1.15);}
if(grain>0.)c+=(h(floor(gl_FragCoord.xy))-.5)*grain*.35*(1.-.5*dot(c,vec3(.333)));
c=clamp(c,0.,1.);vec3 r=c;if(mode==1)r=min(c+g,1.);if(mode==2)r=1.-(1.-c)*(1.-g);if(mode==3)r=c*g;if(mode==4)r=mix(2.*c*g,1.-2.*(1.-c)*(1.-g),step(.5,g));
o=vec4(mix(g,r,a.a),1.);}`;
const TRANS = `#version 300 es
precision highp float;in vec2 uv;out vec4 o;uniform sampler2D s,b;uniform int mode;uniform float u;
vec4 A(vec2 p){return p==clamp(p,0.,1.)?texture(b,p):vec4(0);}vec4 B(vec2 p){return p==clamp(p,0.,1.)?texture(s,p):vec4(0);}
vec4 blurA(vec2 p,float r){vec4 c=vec4(0);for(int i=0;i<16;i++){float t=float(i)*2.399,q=sqrt((float(i)+.5)/16.);c+=texture(b,clamp(p+vec2(cos(t),sin(t))*q*r,0.,1.));}return c/16.;}
vec4 blurB(vec2 p,float r){vec4 c=vec4(0);for(int i=0;i<16;i++){float t=float(i)*2.399,q=sqrt((float(i)+.5)/16.);c+=texture(s,clamp(p+vec2(cos(t),sin(t))*q*r,0.,1.));}return c/16.;}
void main(){float e=u*u*(3.-2.*u);
if(mode==0)o=mix(A(uv),B(uv),u);
else if(mode==1)o=u<.5?mix(A(uv),vec4(0,0,0,1),u*2.):mix(vec4(0,0,0,1),B(uv),u*2.-1.);
else if(mode==2)o=min(mix(A(uv),B(uv),step(.25,u))+vec4(vec3(1.-smoothstep(.0,1.,abs(u-.25)*(u<.25?4.:1.34))),0.),1.);
else if(mode==3)o=mix(A(uv),B(uv),smoothstep(uv.x-.02,uv.x+.02,e*1.04-.02));
else if(mode==4){o=uv.x<1.-e?A(uv+vec2(e,0)):B(uv-vec2(1.-e,0));}
else if(mode==5){vec2 c=uv-.5;o=mix(A(c/(1.+e*1.5)+.5),B(c/(1.6-.6*e)*1.+.5),smoothstep(.3,.7,u));}
else o=mix(blurA(uv,.06*sin(u*3.1416)),blurB(uv,.06*sin(u*3.1416)),smoothstep(.25,.75,u));}`;
const COPY = `#version 300 es
precision highp float;in vec2 uv;out vec4 o;uniform sampler2D s;uniform vec4 box;void main(){vec2 p=(uv-box.xy)/box.zw;o=p==clamp(p,0.,1.)?texture(s,p):vec4(.055,.055,.055,1.);o.a=1.;}`;

export class Compositor {
  constructor(canvas) {
    this.cv = canvas; const gl = (this.gl = canvas.getContext("webgl2", { alpha: false, antialias: false, preserveDrawingBuffer: true, powerPreference: "high-performance" })); if (!gl) throw new Error("WebGL2 is not available");
    this.max = gl.getParameter(gl.MAX_TEXTURE_SIZE);
    const vb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, vb); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    this.P = Object.fromEntries(Object.entries({ LAYER, BLUR, MIX, TRANS, COPY }).map(([k, fs]) => [k, this.#program(fs)])); this.tex = new Map(); this.fb = []; gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
  }
  #program(fs) {
    const gl = this.gl, p = gl.createProgram(); for (const [t, s] of [[gl.VERTEX_SHADER, VS], [gl.FRAGMENT_SHADER, fs]]) { const x = gl.createShader(t); gl.shaderSource(x, s); gl.compileShader(x); if (!gl.getShaderParameter(x, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(x)); gl.attachShader(p, x); }
    gl.bindAttribLocation(p, 0, "a"); gl.linkProgram(p); const u = {}; for (let i = 0; i < gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS); i++) { const n = gl.getActiveUniform(p, i).name; u[n] = gl.getUniformLocation(p, n); } return { p, u };
  }
  size(w, h) {
    if (this.w === w && this.h === h) return; this.w = w; this.h = h; const gl = this.gl;
    for (const f of this.fb) { gl.deleteTexture(f.t); gl.deleteFramebuffer(f.f); }
    this.fb = Array.from({ length: 6 }, () => { const t = this.#texture(), f = gl.createFramebuffer(); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, null); gl.bindFramebuffer(gl.FRAMEBUFFER, f); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t, 0); return { t, f }; });
    this.text = new OffscreenCanvas(w, h); this.tg = this.text.getContext("2d"); this.textKey = new Map();
  }
  #texture() { const gl = this.gl, t = gl.createTexture(); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, t); for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, k, v); return t; }
  #upload(key, src, mip) {
    const gl = this.gl; let t = this.tex.get(key); if (!t) { t = this.#texture(); this.tex.set(key, t); if (this.tex.size > 40) { const [k, v] = this.tex.entries().next().value; gl.deleteTexture(v); this.tex.delete(k); } } else { this.tex.delete(key); this.tex.set(key, t); }
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, t); if (src) { gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, src); if (mip) { gl.generateMipmap(gl.TEXTURE_2D); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); } } return t;
  }
  #pass(name, target, textures, set) {
    const gl = this.gl, { p, u } = this.P[name]; gl.bindFramebuffer(gl.FRAMEBUFFER, target ? target.f : null); gl.viewport(0, 0, target ? this.w : this.cv.width, target ? this.h : this.cv.height); gl.useProgram(p);
    textures.forEach((t, i) => { gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(gl.TEXTURE_2D, t); gl.uniform1i(u[i ? "b" : "s"], i); });
    for (const [k, v] of Object.entries(set)) if (u[k]) { if (Array.isArray(v)) gl[`uniform${v.length}f`](u[k], ...v); else if (k === "mode") gl.uniform1i(u[k], v); else gl.uniform1f(u[k], v); }
    gl.drawArrays(gl.TRIANGLES, 0, 3);
  }
  /** pic: { frame: VideoFrame|ImageBitmap|canvas|null, key, w, h, still } */
  #layer(c, k, pic, target, fps) {
    const v = (n) => M.propAt(c, n, k), gl = this.gl; let t, w, h, flat = 0;
    if (c.text) {
      const key = "text" + (c.id || ""), sig = JSON.stringify(c.text) + this.w + "x" + this.h + (c.text.anim === "none" ? "" : `|${k}/${c.dur}`), same = this.textKey.get(key) === sig;
      if (!same) { drawText(this.tg, c.text, this.w, this.h, k, c.dur, fps); this.textKey.set(key, sig); }
      gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true); t = this.#upload(key, same && this.tex.has(key) ? null : (same && drawText(this.tg, c.text, this.w, this.h, k, c.dur, fps), this.text)); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false); w = this.w; h = this.h; flat = 1;
    } else if (pic) { const seen = pic.still && this.tex.has(pic.key); t = this.#upload(pic.key, seen ? null : pic.frame, pic.still); w = pic.w; h = pic.h; }
    if (!t) { gl.bindFramebuffer(gl.FRAMEBUFFER, target.f); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT); return; }
    const f = c.fit === "cover" ? Math.max(this.w / w, this.h / h) : c.fit === "fill" ? 0 : Math.min(this.w / w, this.h / h), fade = Math.min(1, c.fadeIn ? (k + 1) / (c.fadeIn + 1) : 1, c.fadeOut ? (c.dur - k) / (c.fadeOut + 1) : 1), blur = v("blur");
    this.#pass("LAYER", blur > 0 ? this.fb[4] : target, [t], { res: [this.w, this.h], src: f ? [w * f, h * f] : [this.w, this.h], pos: [v("x") / 100, v("y") / 100], scale: v("scale") / 100, rot: (v("rot") * Math.PI) / 180, alpha: (v("opacity") / 100) * (this.fadeSound ? 1 : fade), flat_: flat, crop: [v("cropL") / 100, v("cropR") / 100, v("cropT") / 100, v("cropB") / 100], ex: v("exposure"), ct: v("contrast") / 100, sat: v("sat") / 100, temp: v("temp") / 100, tint: v("tint") / 100, sh: v("shadows") / 100, hi: v("highlights") / 100 });
    if (blur > 0) { const r = (blur / 100) * 0.08; this.#pass("BLUR", this.fb[5], [this.fb[4].t], { d: [r, 0] }); this.#pass("BLUR", target, [this.fb[5].t], { d: [0, (r * this.w) / this.h] }); }
  }
  /** Draw prepared layers. box places the frame inside the canvas as [x, y, w, h] in 0..1. */
  render(p, layers, frame, { box = [0, 0, 1, 1], clear = true } = {}) {
    const gl = this.gl, fps = p.settings.fps; let acc = this.fb[0], next = this.fb[1]; gl.disable(gl.BLEND); gl.disable(gl.SCISSOR_TEST);
    const bg = parseInt((p.settings.background || "#000000").slice(1), 16); gl.bindFramebuffer(gl.FRAMEBUFFER, acc.f); gl.clearColor((bg >> 16) / 255, ((bg >> 8) & 255) / 255, (bg & 255) / 255, 1); gl.clear(gl.COLOR_BUFFER_BIT);
    for (const l of layers) {
      const c = l.clip; if (c.disabled) continue; let from = this.fb[2];
      this.#layer(c, l.k, l.pic, this.fb[2], fps);
      if (l.transition) {
        const tr = l.transition; if (tr.from && !tr.from.clip.disabled) this.#layer(tr.from.clip, tr.from.k, tr.from.pic, this.fb[3], fps); else { gl.bindFramebuffer(gl.FRAMEBUFFER, this.fb[3].f); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT); }
        this.#pass("TRANS", this.fb[4], [this.fb[2].t, this.fb[3].t], { mode: M.TRANSITIONS.indexOf(tr.type), u: tr.u }); from = this.fb[4];
      }
      this.#pass("MIX", next, [from.t, acc.t], { mode: M.BLENDS.indexOf(c.blend || "normal"), vig: M.propAt(c, "vignette", l.k) / 100, grain: M.propAt(c, "grain", l.k) / 100, seed: (frame * 0.6180339) % 1, asp: this.w / this.h }); [acc, next] = [next, acc];
    }
    const { width: W, height: H } = this.cv; gl.enable(gl.SCISSOR_TEST); if (clear) gl.scissor(0, 0, W, H); else gl.scissor(Math.floor(box[0] * W), Math.floor((1 - box[1] - box[3]) * H), Math.ceil(box[2] * W), Math.ceil(box[3] * H));
    this.#pass("COPY", null, [acc.t], { box: [box[0], 1 - box[1] - box[3], box[2], box[3]] }); gl.disable(gl.SCISSOR_TEST);
  }
}

/* ================= decoding ================= */
const needs = (layers) => layers.flatMap((l) => [l, ...(l.transition?.from ? [l.transition.from] : [])]).filter((l) => l.clip.media && !l.clip.disabled);
const samplePic = async (sample, key) => {
  const rot = sample.rotation || 0; let frame, w = sample.displayWidth, h = sample.displayHeight;
  if (rot) { frame = new OffscreenCanvas(w, h); sample.draw(frame.getContext("2d"), 0, 0, w, h); sample.close(); return { frame, key, w, h, close() {} }; }
  frame = sample.toVideoFrame(); sample.close(); return { frame, key, w, h, close() { frame.close(); } };
};
/** Pictures of one clip, frame after frame, decoded ahead. */
class Reader {
  constructor(lib, p, clip, k0, step = 1) {
    this.clip = clip; this.sig = Reader.sig(clip) + step; this.q = []; this.next = k0; this.step = step; this.done = false; this.last = null; this.waiters = [];
    this.run(lib, p, k0).catch((e) => { if (!this.done) console.warn(clip.id, e); this.done = true; this.#wake(); });
  }
  static sig(c) { return JSON.stringify([c.media, c.in, c.span, c.dur, c.pace, c.reverse]); }
  #wake() { this.waiters.splice(0).forEach((f) => f()); }
  async run(lib, p, k0) {
    const src = lib.get(p, this.clip.media), v = await src.video(), fps = p.settings.fps; if (v.image) { this.still = { frame: v.image, key: "m" + this.clip.media + src.ver, w: v.image.width, h: v.image.height, still: true, close() {} }; this.#wake(); return; }
    const self = this; function* stamps() { for (let k = k0, end = self.clip.dur + 300; k < end && !self.closed; k += self.step) yield Source.stamp(v, M.sourceFrame(self.clip, k) / fps, src.m.fps); }
    let k = k0; for await (const s of v.sink.samplesAtTimestamps(stamps())) {
      if (this.closed) { s?.close(); return; }
      if (s) this.q.push({ k, pic: await samplePic(s, "c" + this.clip.id) }); else this.q.push({ k, pic: null }); this.#wake(); k += this.step;
      while (this.q.length >= 10 && !this.closed) await new Promise((r) => (this.resume = r));
    }
    this.done = true; this.#wake(); // past the end the last picture is held
  }
  /** Newest decoded picture at or before k. */
  take(k) {
    if (this.still) return this.still; while (this.q.length && this.q[0].k <= k) { const x = this.q.shift(); if (x.pic) { this.last?.pic.close(); this.last = x; } this.resume?.(); }
    return this.last?.pic || null;
  }
  async exact(k) { for (;;) { if (this.still || this.done) break; if (this.last?.k >= k || (this.q.length && this.q.at(-1).k >= k)) break; await new Promise((r) => this.waiters.push(r)); } return this.take(k); }
  ready(k) { return this.still || this.done || this.last?.k >= k || this.q.some((x) => x.k >= k); }
  close() { this.done = this.closed = true; this.resume?.(); this.q.forEach((x) => x.pic?.close()); this.q = []; this.last?.pic.close(); this.last = null; this.#wake(); }
}
class Readers {
  constructor(lib) { this.lib = lib; this.map = new Map(); }
  get(p, c, k, step = 1) { let r = this.map.get(c.id); if (r && r.sig !== Reader.sig(c) + step) { r.close(); r = null; } if (!r) { r = new Reader(this.lib, p, c, Math.max(k, 0), step); this.map.set(c.id, r); } return r; }
  keep(ids) { for (const [id, r] of this.map) if (!ids.has(id)) { r.close(); this.map.delete(id); } }
  clear() { this.keep(new Set()); }
}

/* ================= sound ================= */
/** Mix [from, from+n) output samples of the project into stereo. Used for playback and export alike. */
export async function mix(p, lib, from, n, rate, meters) {
  const L = new Float32Array(n), R = new Float32Array(n), fps = p.settings.fps, spf = rate / fps;
  await Promise.all(M.audibleClips(p).filter((c) => !c.disabled && c.start * spf < from + n && M.endOf(c) * spf > from).map(async (c) => {
    const src = lib.get(p, c.media), a = await src.audio().catch(() => null); if (!a) return;
    const t = p.tracks[c.track], c0 = c.start * spf, i0 = Math.max(0, Math.ceil(c0 - from)), i1 = Math.min(n, Math.ceil(M.endOf(c) * spf - from)); if (i1 <= i0) return;
    const curve = M.paceCurve(c.dur, c.pace), span = c.span ?? c.dur, plain = !curve && !c.reverse, per = a.rate / fps, v = span / c.dur;
    const at = plain ? (i) => (c.in + ((from + i - c0) / spf) * v - a.first * fps) * per : (i) => (M.sourceFrame(c, (from + i - c0) / spf) + (c.reverse ? v : 0) - a.first * fps) * per;
    // a.first is already part of the timestamps in pcm(), so add it back once
    const off = a.first * a.rate, block = Math.round(5 * a.rate), p0 = at(i0) + off, p1 = at(i1 - 1) + off, b0 = Math.max(0, Math.floor((Math.min(p0, p1) - 2) / block)), b1 = Math.max(0, Math.floor((Math.max(p0, p1) + 3) / block)), B = [];
    for (let b = b0; b <= b1; b++) B[b] = await src.pcm(b);
    const sL = (j) => { const b = B[Math.floor(j / block)]; return b ? b.L[j - Math.floor(j / block) * block] : 0; }, sR = (j) => { const b = B[Math.floor(j / block)]; return b ? b.R[j - Math.floor(j / block) * block] : 0; };
    const exact = plain && Math.abs(per * v / spf - 1) < 1e-9 && Math.abs(p0 - Math.round(p0)) < 1e-3, base = Math.round(p0) - i0, still = v === 0;
    let peak = 0, g = 0, gl = 1, gr = 1; const tg = 10 ** ((t.gain || 0) / 20), edge = rate * 0.003, len = c.dur * spf;
    for (let i = i0; i < i1; i++) {
      const o = from + i - c0;
      if (((i - i0) & 63) === 0) { const k = o / spf; g = tg * 10 ** (M.propAt(c, "gain", k) / 20) * Math.min(1, c.fadeIn ? k / c.fadeIn : 1, c.fadeOut ? (c.dur - k) / c.fadeOut : 1); const pan = M.propAt(c, "pan", k) / 100; gl = Math.min(1, 1 - pan); gr = Math.min(1, 1 + pan); }
      let x, y; if (still) x = y = 0; else if (exact) { x = sL(base + i); y = sR(base + i); } else {
        const q = at(i) + off, j = Math.floor(q), f = q - j, h = (s) => { const a0 = s(j - 1), a1 = s(j), a2 = s(j + 1), a3 = s(j + 2); return a1 + 0.5 * f * (a2 - a0 + f * (2 * a0 - 5 * a1 + 4 * a2 - a3 + f * (3 * (a1 - a2) + a3 - a0))); }; x = h(sL); y = h(sR); }
      const e = g * Math.min(1, (o + 1) / edge, (len - o) / edge); // 3 ms edges so cuts never click
      x *= e * gl; y *= e * gr; L[i] += x; R[i] += y; peak = Math.max(peak, Math.abs(x), Math.abs(y));
    }
    if (meters) meters[c.track] = Math.max(meters[c.track] || 0, peak);
  }));
  return { L, R };
}

/* ================= player ================= */
export class Player {
  constructor(canvas, lib) {
    this.comp = new Compositor(canvas); this.cv = canvas; this.lib = lib; this.readers = new Readers(lib); this.p = null; this.frame = 0; this.playing = 0; this.loop = null; this.compare = null; this.meter = { L: 0, R: 0, tracks: {} };
    this.volume = 1; this.dropped = 0; this.want = 0; this.onframe = () => {}; this.onstate = () => {};
  }
  set(p) { this.p = p; this.fit(); if (this.playing) this.#remix(); else this.draw(); }
  /** Preview at the size it is shown, never above the project size. */
  fit() {
    const { width: w, height: h } = this.p.settings, r = this.cv.getBoundingClientRect(), d = devicePixelRatio || 1, k = Math.min(1, Math.max(0.2, (r.width * d) / w || 0.5)), W = Math.round(w * k), H = Math.round(h * k); if (this.cv.width !== W || this.cv.height !== H) { this.cv.width = W; this.cv.height = H; } this.comp.size(W, H);
  }
  #variant() { const { clip, media } = this.compare, c = this.p.clips[clip]; if (!c || !this.p.media[media]) return null; const total = M.mediaFrames(this.p, media), span = Math.min(c.span ?? c.dur, total); return { ...this.p, clips: { ...this.p.clips, [clip]: { ...c, media, span, in: Math.min(c.in || 0, total - span), transition: undefined } } }; }
  #show(p, layers, frame) {
    const o = this.compare && this.#variant(); if (o) { this.comp.render(p, this.otherLayers || [], frame, { box: [0, 0.25, 0.4975, 0.4975] }); this.comp.render(p, layers, frame, { box: [0.5025, 0.25, 0.4975, 0.4975], clear: false }); } else this.comp.render(p, layers, frame);
  }
  /** Draw the current frame while stopped. Only the newest request is finished. */
  async draw() {
    if (!this.p || this.playing) return; const my = ++this.want; if (this.busy) return; this.busy = true;
    try { let done; do { done = this.want; await this.#still(this.p, Math.round(this.frame), done); } while (done !== this.want && !this.playing); } finally { this.busy = false; } if (my && this.waitDraw) { this.waitDraw.splice(0).forEach((f) => f()); }
  }
  async layersNow(p, frame) {
    const layers = M.layersAt(p, frame), open = [];
    await Promise.all(needs(layers).map(async (l) => { try { const s = this.lib.get(p, l.clip.media), v = await s.video(); if (v.image) { l.pic = { frame: v.image, key: "m" + l.clip.media + s.ver, w: v.image.width, h: v.image.height, still: true }; return; } const x = await v.sink.getSample(Source.stamp(v, M.sourceFrame(l.clip, l.k) / p.settings.fps, s.m.fps)); if (x) { l.pic = await samplePic(x, "s" + l.clip.id); open.push(l.pic); } } catch (e) { l.error = e; } }));
    return { layers, close: () => open.forEach((x) => x.close()), errors: needs(layers).filter((l) => l.error) };
  }
  async #still(p, frame, token) {
    const a = await this.layersNow(p, frame); if (token !== this.want || this.playing) { a.close(); return; }
    let b; if (this.compare) { const v = this.#variant(); if (v) { b = await this.layersNow(v, frame); this.otherLayers = b.layers; } }
    if (token === this.want && !this.playing) { this.#show(p, a.layers, frame); this.onframe(frame, a.errors); } a.close(); b?.close(); this.otherLayers = null;
  }
  seek(f) { f = Math.max(0, Math.min(Math.round(f), Math.max(0, M.projectLength(this.p) - 1))); this.frame = f; if (this.playing) { const r = this.playing; this.stop(true); this.play(r); } else { this.onframe(f); this.draw(); } }
  range() { const n = M.projectLength(this.p); return this.loop && this.loop[1] > this.loop[0] ? [this.loop[0], Math.min(n, this.loop[1])] : [0, n]; }
  async play(rate = 1) {
    const n = M.projectLength(this.p); if (!n) return; if (this.playing) this.stop(true); const [a, b] = this.range(); if (this.loop ? this.frame < a || this.frame >= b - 1 : rate > 0 && this.frame >= b - 1) this.frame = a; if (rate < 0 && this.frame <= 0) this.frame = b - 1;
    this.ctx ||= new AudioContext({ sampleRate: this.p.settings.sampleRate, latencyHint: "interactive" }); this.ctx.resume(); if (!this.gain) { this.gain = this.ctx.createGain(); this.gain.connect(this.ctx.destination); } this.gain.gain.value = this.volume;
    this.playing = rate; this.want++; this.dropped = 0; this.session = {}; this.shown = -1; this.onstate();
    const s = this.session; this.f0 = this.frame; this.t0 = null; if (rate > 0) this.#prepare(this.frame);
    const first = rate > 0 ? needs(M.layersAt(this.p, this.frame)).map((l) => this.readers.get(this.p, l.clip, l.k, rate)) : [], t = performance.now(); while (first.some((r) => !r.ready(0)) && performance.now() - t < 1500 && this.session === s) await new Promise((r) => setTimeout(r, 8));
    if (this.session !== s) return; if (rate === 1) { await this.#sound(s, this.f0, this.ctx.currentTime + 0.08, true); if (this.session !== s) return; } else this.t0 = this.ctx.currentTime + 0.03; this.#tick(s);
  }
  async #sound(s, f0, _, first) {
    const rate = this.ctx.sampleRate, spf = rate / this.p.settings.fps, n = Math.round(rate * 0.25), start = Math.round(f0 * spf); s.nodes ||= []; s.meters = []; let i = 0;
    const make = async () => { const m = {}, x = await mix(this.p, this.lib, start + i * n, n, rate, m), b = this.ctx.createBuffer(2, n, rate); b.copyToChannel(x.L, 0); b.copyToChannel(x.R, 1); return { b, m, x }; };
    let next = await make(); if (this.session !== s) return; const t0 = this.ctx.currentTime + 0.06; this.t0 = t0 + (this.ctx.outputLatency || 0) * 0.5; if (first) this.f0 = f0; s.sound = {};
    const id = s.sound; (async () => {
      for (; this.session === s && s.sound === id; i++, next = await make()) {
        if (this.session !== s || s.sound !== id) return; const node = this.ctx.createBufferSource(); node.buffer = next.b; node.connect(this.gain); const at = t0 + (i * n) / rate; node.start(Math.max(at, 0)); s.nodes.push(node); node.onended = () => { s.nodes = s.nodes.filter((x) => x !== node); };
        let pl = 0, pr = 0; for (let j = 0; j < n; j++) { pl = Math.max(pl, Math.abs(next.x.L[j])); pr = Math.max(pr, Math.abs(next.x.R[j])); } s.meters.push({ at, L: pl, R: pr, tracks: next.m });
        while (this.session === s && s.sound === id && at - this.ctx.currentTime > 0.5) await new Promise((r) => setTimeout(r, 40));
      }
    })();
  }
  /** The timeline changed while playing: keep the clock, replace sound that has not been heard yet. */
  #remix() { if (this.playing === 1) { const f = this.now(); const s = this.session; s.nodes?.forEach((n) => { try { n.stop(); } catch {} }); this.frame = Math.floor(f); this.#sound(s, this.frame, 0, true); } }
  now() { return this.t0 === null ? this.f0 : this.f0 + Math.max(0, this.ctx.currentTime - this.t0) * this.p.settings.fps * this.playing; }
  #prepare(f) { // open the clips that start within the next second
    const ids = new Set(), ahead = Math.round(this.p.settings.fps * Math.max(1, this.playing)); for (const c of this.active(f, f + ahead)) { ids.add(c.id); this.readers.get(this.p, c, Math.max(0, f - c.start), this.playing); } this.readers.keep(ids);
  }
  active(a, b) { return Object.entries(this.p.clips).filter(([, c]) => { const t = this.p.tracks[c.track]; return c.media && !c.disabled && t.kind === "video" && !t.hidden && c.start < b && M.endOf(c) + this.#tail(c) > a; }).map(([id, c]) => ({ id, ...c })); }
  #tail(c) { const n = Object.values(this.p.clips).find((x) => x.track === c.track && x.start === M.endOf(c)); return n?.transition?.dur || 0; }
  #tick(s) {
    if (this.session !== s) return; const p = this.p, [a, b] = this.range(); let f = Math.floor(this.now() + 1e-6);
    if (this.playing > 0 && f >= b) { if (this.loop) { this.frame = a; const r = this.playing; this.stop(true); this.play(r); return; } this.frame = b - 1; this.stop(); return; }
    if (this.playing < 0 && f < 0) { this.frame = 0; this.stop(); return; }
    if (f !== this.shown) {
      if (this.shown >= 0 && f > this.shown + this.playing) this.dropped += f - this.shown - 1; this.shown = f; this.frame = f; this.onframe(f);
      if (this.playing > 0) {
        this.#prepare(f); const layers = M.layersAt(p, f); let ok = true; for (const l of needs(layers)) { const r = this.readers.get(p, l.clip, l.k, this.playing); l.pic = r.take(l.k); if (!l.pic) ok = false; }
        if (this.compare) { const v = this.#variant(); if (v) { const o = M.layersAt(v, f); for (const l of needs(o)) { const id = l.clip.id === this.compare.clip ? "cmp" : l.clip.id; this.cmp ||= new Readers(this.lib); l.pic = this.cmp.get(v, { ...l.clip, id }, l.k, this.playing).take(l.k); } this.otherLayers = o; } }
        if (ok) this.#show(p, layers, f);
      } else if (!this.busy) { this.busy = true; this.layersNow(p, f).then((x) => { if (this.session === s) this.comp.render(p, x.layers, f); x.close(); }).finally(() => { this.busy = false; }); }
      const t = this.ctx.currentTime, m = s.meters?.findLast?.((x) => x.at <= t); if (m) this.meter = m;
    }
    requestAnimationFrame(() => this.#tick(s));
  }
  stop(quiet) { if (!this.playing) return; const s = this.session; this.session = null; this.playing = 0; s?.nodes?.forEach((n) => { try { n.stop(); } catch {} }); this.readers.clear(); this.cmp?.clear(); this.meter = { L: 0, R: 0, tracks: {} }; if (!quiet) { this.onstate(); this.onframe(this.frame); this.draw(); } }
  /** Exact frames as one JPEG sheet, for Claude. */
  sheet(...a) { return (this.sheets = (this.sheets || Promise.resolve()).catch(() => {}).then(() => this.#sheet(...a))); }
  async #sheet(p, frames, width = 640) {
    const h = Math.round((width * p.settings.height) / p.settings.width), cols = Math.min(4, frames.length), cv = new OffscreenCanvas(cols * width, Math.ceil(frames.length / cols) * h), g = cv.getContext("2d"), one = new OffscreenCanvas(width, h), comp = (this.snap ||= new Compositor(one)); comp.cv.width = width; comp.cv.height = h; comp.size(width, h);
    for (let i = 0; i < frames.length; i++) { const a = await this.layersNow(p, frames[i]); comp.render(p, a.layers, frames[i]); a.close(); g.drawImage(comp.cv, (i % cols) * width, Math.floor(i / cols) * h); }
    return cv.convertToBlob({ type: "image/jpeg", quality: 0.85 });
  }
}

/* ================= export ================= */
export const QUALITY = { draft: 0.045, high: 0.14, max: 0.3 };
export async function exportVideo(p, lib, { from = 0, to = M.projectLength(p), height, quality = "high", write, onprogress = () => {}, signal }) {
  to = Math.min(to, M.projectLength(p)); if (to <= from) throw new Error("There is nothing to export");
  const fps = p.settings.fps, H = Math.round((height || p.settings.height) / 2) * 2, W = Math.round((H * p.settings.width) / p.settings.height / 2) * 2, cv = new OffscreenCanvas(W, H), comp = new Compositor(cv); comp.size(W, H);
  const bitrate = Math.round(W * H * fps * QUALITY[quality]), vc = await MB.getFirstEncodableVideoCodec(["avc", "hevc", "vp9"], { width: W, height: H, bitrate }), ac = await MB.getFirstEncodableAudioCodec(["aac", "opus"], { numberOfChannels: 2, sampleRate: p.settings.sampleRate, bitrate: 256000 }); if (!vc) throw new Error("This computer cannot encode video here");
  const out = new MB.Output({ format: new MB.Mp4OutputFormat({ fastStart: false }), target: new MB.StreamTarget(new WritableStream({ write: (c) => write(c.data, c.position) }), { chunked: true, chunkSize: 8 << 20 }) });
  const vs = new MB.CanvasSource(cv, { codec: vc, bitrate, keyFrameInterval: 2, latencyMode: "quality" }); out.addVideoTrack(vs, { frameRate: fps }); let as; if (ac) { as = new MB.AudioBufferSource({ codec: ac, bitrate: 256000 }); out.addAudioTrack(as); }
  const readers = new Readers(lib), rate = p.settings.sampleRate, spf = rate / fps; let snd = Math.round(from * spf); const sndEnd = Math.round(to * spf); await out.start();
  try {
    for (let f = from; f < to; f++) {
      if (signal?.aborted) throw new Error("cancelled");
      while (as && snd < Math.min(sndEnd, (f + fps) * spf)) { const n = Math.min(rate, sndEnd - snd), x = await mix(p, lib, snd, n, rate); for (const ch of [x.L, x.R]) for (let i = 0; i < n; i++) ch[i] = Math.max(-1, Math.min(1, ch[i])); const b = new AudioBuffer({ numberOfChannels: 2, length: n, sampleRate: rate }); b.copyToChannel(x.L, 0); b.copyToChannel(x.R, 1); await as.add(b); snd += n; }
      const layers = M.layersAt(p, f), ids = new Set(); for (const l of needs(layers)) { ids.add(l.clip.id); const r = readers.get(p, l.clip, l.k); l.pic = await r.exact(l.k); if (!l.pic) throw new Error(`Cannot read "${p.media[l.clip.media].name}"`); }
      readers.keep(ids); comp.render(p, layers, f); await vs.add((f - from) / fps, 1 / fps); if (f % 6 === 0) onprogress((f - from) / (to - from));
    }
    await out.finalize(); onprogress(1); return { width: W, height: H, video: vc, audio: ac };
  } catch (e) { await out.cancel().catch(() => {}); throw e; } finally { readers.clear(); comp.gl.getExtension("WEBGL_lose_context")?.loseContext(); }
}
