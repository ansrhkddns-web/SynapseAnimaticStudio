// Putting a frame together, lettering, and writing the film file.
#include "common.h"
struct Text { const wchar_t *text, *font; float size, weight; unsigned color, boxColor, strokeColor; int align, anim; float box, stroke, shadow, track, line; };
static const int LAYER_F = 24;

struct Comp { int w, h; Tex* fb[6]{}; Tex* out = nullptr; int acc = 0; ComPtr<ID3D11Texture2D> st, sy, sc, ry, rc; ComPtr<ID3D11RenderTargetView> vy, vc;
	void size(int W, int H, int OW, int OH) { if (!fb[0] || W != w || H != h) { w = W; h = H; for (auto*& f : fb) { release(f); f = newTex(w, h); } } if (!out || out->w != OW || out->h != OH) { release(out); out = newTex(OW, OH); st.Reset(); } }
	~Comp() { for (auto* f : fb) release(f); release(out); } };
static void clear(Tex* t, float r, float gg, float b, float a) { float c[4] = {r, gg, b, a}; g.ctx->ClearRenderTargetView(t->rtv.Get(), c); }

API Comp* comp_new() { return new Comp; }
API void comp_free(Comp* c) { Hold l(g.lock); delete c; }
/// w,h: the film frame. ow,oh: the picture it is placed in, usually the same.
API int comp_begin(Comp* c, int w, int h, int ow, int oh, unsigned bg) { return guard([&] { Hold l(g.lock); c->size(w, h, ow, oh); c->acc = 0; clear(c->fb[0], ((bg >> 16) & 255) / 255.f, ((bg >> 8) & 255) / 255.f, (bg & 255) / 255.f, 1); return 1; }, 0); }
/// p: the 24 numbers of the `layer` shader followed by blur (0..1). which: 0 the shot, 1 the shot before it in a transition.
API int comp_layer(Comp* c, Tex* t, const float* p, int which) {
	return guard([&] {
		Hold l(g.lock); Tex* to = c->fb[which ? 3 : 2]; if (!t) { clear(to, 0, 0, 0, 0); return 1; } float blur = p[LAYER_F]; Tex* first = blur > 0 ? c->fb[4] : to;
		pass("layer", first->rtv.Get(), c->w, c->h, {t->srv.Get()}, p, LAYER_F, t->mips);
		if (blur > 0) { float r = blur * .08f, a[4] = {r, 0, 0, 0}, b[4] = {0, r * c->w / c->h, 0, 0}; pass("blur", c->fb[5]->rtv.Get(), c->w, c->h, {c->fb[4]->srv.Get()}, a, 4); pass("blur", to->rtv.Get(), c->w, c->h, {c->fb[5]->srv.Get()}, b, 4); } return 1;
	}, 0);
}
/// Lay the prepared shot over the frame. trans < 0: no transition.
API int comp_mix(Comp* c, int trans, float u, int mode, float vig, float grain, float seed) {
	return guard([&] {
		Hold l(g.lock); Tex* from = c->fb[2]; if (trans >= 0) { float k[4] = {(float)trans, u, 0, 0}; pass("trans", c->fb[4]->rtv.Get(), c->w, c->h, {c->fb[2]->srv.Get(), c->fb[3]->srv.Get()}, k, 4); from = c->fb[4]; }
		float k[8] = {(float)mode, vig, grain, seed, (float)c->w / c->h, 0, 0, 0}; Tex *a = c->fb[c->acc], *n = c->fb[1 - c->acc]; pass("blend", n->rtv.Get(), c->w, c->h, {from->srv.Get(), a->srv.Get()}, k, 8); c->acc = 1 - c->acc; return 1;
	}, 0);
}
/// Put the finished frame into the output at a box given in 0..1.
API int comp_place(Comp* c, float x, float y, float w, float h, int wipe) { return guard([&] { Hold l(g.lock); if (wipe) clear(c->out, .055f, .055f, .055f, 1); float k[4] = {x, y, w, h}; pass("place", c->out->rtv.Get(), c->out->w, c->out->h, {c->fb[c->acc]->srv.Get()}, k, 4); return 1; }, 0); }
static void grab(ID3D11Texture2D* t, ComPtr<ID3D11Texture2D>& st, BYTE* to, int stride, int bytes, int rows) {
	if (!st) { D3D11_TEXTURE2D_DESC d; t->GetDesc(&d); d.Usage = D3D11_USAGE_STAGING; d.BindFlags = d.MiscFlags = 0; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ; ok(g.dev->CreateTexture2D(&d, nullptr, &st), "staging"); }
	g.ctx->CopyResource(st.Get(), t); D3D11_MAPPED_SUBRESOURCE m; ok(g.ctx->Map(st.Get(), 0, D3D11_MAP_READ, 0, &m), "read back"); for (int y = 0; y < rows; y++) memcpy(to + (size_t)y * stride, (BYTE*)m.pData + (size_t)y * m.RowPitch, bytes); g.ctx->Unmap(st.Get(), 0);
}
/// BGRA pixels of the output.
API int comp_read(Comp* c, BYTE* to, int stride) { return guard([&] { Hold l(g.lock); grab(c->out->t.Get(), c->st, to, stride, c->out->w * 4, c->out->h); return 1; }, 0); }

/* ---------- lettering ---------- */
static D2D1_COLOR_F col(unsigned c, float a) { return D2D1::ColorF(((c >> 16) & 255) / 255.f, ((c >> 8) & 255) / 255.f, (c & 255) / 255.f, a); }
struct Outline : IDWriteTextRenderer1 { // collects glyph shapes for the edge line
	ComPtr<ID2D1GeometrySink> sink; ULONG n = 1; std::vector<ComPtr<ID2D1Geometry>> all;
	STDMETHOD(QueryInterface)(REFIID i, void** p) override { if (i == __uuidof(IUnknown) || i == __uuidof(IDWritePixelSnapping) || i == __uuidof(IDWriteTextRenderer) || i == __uuidof(IDWriteTextRenderer1)) { *p = this; return S_OK; } *p = nullptr; return E_NOINTERFACE; } STDMETHOD_(ULONG, AddRef)() override { return ++n; } STDMETHOD_(ULONG, Release)() override { return --n; }
	STDMETHOD(IsPixelSnappingDisabled)(void*, BOOL* d) override { *d = TRUE; return S_OK; } STDMETHOD(GetCurrentTransform)(void*, DWRITE_MATRIX* m) override { *m = {1, 0, 0, 1, 0, 0}; return S_OK; } STDMETHOD(GetPixelsPerDip)(void*, FLOAT* p) override { *p = 1; return S_OK; }
	HRESULT run(float x, float y, const DWRITE_GLYPH_RUN* r) { ComPtr<ID2D1PathGeometry> pg; ComPtr<ID2D1GeometrySink> s; HRESULT hr = g.d2f->CreatePathGeometry(&pg); if (FAILED(hr)) return hr; pg->Open(&s); r->fontFace->GetGlyphRunOutline(r->fontEmSize, r->glyphIndices, r->glyphAdvances, r->glyphOffsets, r->glyphCount, r->isSideways, r->bidiLevel & 1, s.Get()); s->Close(); ComPtr<ID2D1TransformedGeometry> t; g.d2f->CreateTransformedGeometry(pg.Get(), D2D1::Matrix3x2F::Translation(x, y), &t); all.push_back(t); return S_OK; }
	STDMETHOD(DrawGlyphRun)(void*, FLOAT x, FLOAT y, DWRITE_MEASURING_MODE, const DWRITE_GLYPH_RUN* r, const DWRITE_GLYPH_RUN_DESCRIPTION*, IUnknown*) override { return run(x, y, r); }
	STDMETHOD(DrawGlyphRun)(void*, FLOAT x, FLOAT y, DWRITE_GLYPH_ORIENTATION_ANGLE, DWRITE_MEASURING_MODE, const DWRITE_GLYPH_RUN* r, const DWRITE_GLYPH_RUN_DESCRIPTION*, IUnknown*) override { return run(x, y, r); }
	STDMETHOD(DrawUnderline)(void*, FLOAT, FLOAT, const DWRITE_UNDERLINE*, IUnknown*) override { return S_OK; } STDMETHOD(DrawUnderline)(void*, FLOAT, FLOAT, DWRITE_GLYPH_ORIENTATION_ANGLE, const DWRITE_UNDERLINE*, IUnknown*) override { return S_OK; } STDMETHOD(DrawStrikethrough)(void*, FLOAT, FLOAT, const DWRITE_STRIKETHROUGH*, IUnknown*) override { return S_OK; } STDMETHOD(DrawStrikethrough)(void*, FLOAT, FLOAT, DWRITE_GLYPH_ORIENTATION_ANGLE, const DWRITE_STRIKETHROUGH*, IUnknown*) override { return S_OK; } STDMETHOD(DrawInlineObject)(void*, FLOAT, FLOAT, IDWriteInlineObject*, BOOL, BOOL, IUnknown*) override { return S_OK; } STDMETHOD(DrawInlineObject)(void*, FLOAT, FLOAT, DWRITE_GLYPH_ORIENTATION_ANGLE, IDWriteInlineObject*, BOOL, BOOL, IUnknown*) override { return S_OK; }
};
struct Pen {
	ComPtr<IDWriteTextFormat> f; float px, track;
	void make(const wchar_t* font, float weight, float size, float spacing) {
		px = size; track = spacing; std::wstring name = font; ComPtr<IDWriteFontCollection> c; UINT32 i; BOOL has = FALSE; if (g.fonts && SUCCEEDED(g.fonts->FindFamilyName(name.c_str(), &i, &has)) && has) c = g.fonts; if (!has) { ComPtr<IDWriteFontCollection> s; g.dw->GetSystemFontCollection(&s, FALSE); if (s) s->FindFamilyName(name.c_str(), &i, &has); if (!has && g.fonts) { UINT32 n; ComPtr<IDWriteFontFamily> ff; ComPtr<IDWriteLocalizedStrings> ls; if (SUCCEEDED(g.fonts->GetFontFamily(0, &ff)) && SUCCEEDED(ff->GetFamilyNames(&ls)) && SUCCEEDED(ls->GetStringLength(0, &n))) { name.assign(n + 1, 0); ls->GetString(0, &name[0], n + 1); name.resize(n); c = g.fonts; } } }
		if (g.dw6) { DWRITE_FONT_AXIS_VALUE ax{DWRITE_FONT_AXIS_TAG_WEIGHT, weight}; ComPtr<IDWriteTextFormat3> t; if (SUCCEEDED(g.dw6->CreateTextFormat(name.c_str(), c.Get(), &ax, 1, px, L"ko-kr", &t))) f = t; }
		if (!f) ok(g.dw->CreateTextFormat(name.c_str(), c.Get(), (DWRITE_FONT_WEIGHT)std::max(1, std::min(999, (int)weight)), DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, px, L"ko-kr", &f), "font"); f->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
	}
	ComPtr<IDWriteTextLayout> layout(const std::wstring& s) { ComPtr<IDWriteTextLayout> l; ok(g.dw->CreateTextLayout(s.c_str(), (UINT32)s.size(), f.Get(), 1e6f, 1e5f, &l), "text"); ComPtr<IDWriteTextLayout1> l1; if (track != 0 && SUCCEEDED(l.As(&l1))) l1->SetCharacterSpacing(0, track, 0, {0, (UINT32)s.size()}); return l; }
	float width(const std::wstring& s) { if (s.empty()) return 0; DWRITE_TEXT_METRICS m; auto l = layout(s); l->GetMetrics(&m); return m.widthIncludingTrailingWhitespace; }
};
static bool gap(wchar_t c) { return c == L' ' || c == L'\t' || c == 0xA0 || c == 0x3000 || c == L'\r'; }
static std::wstring trimEnd(std::wstring s) { while (!s.empty() && gap(s.back())) s.pop_back(); return s; }
static std::vector<std::wstring> words(const std::wstring& s) { std::vector<std::wstring> o; std::wstring c; for (size_t i = 0; i < s.size(); i++) { c += s[i]; if (gap(s[i])) { o.push_back(c); c.clear(); } } if (!c.empty()) o.push_back(c); return o; }
/// Lettering for frame k of a title that lasts dur frames, as a picture of w by h with premultiplied alpha.
API Tex* text_draw(const Text* t, int W, int H, double k, double dur, double fps) {
	return guard([&]() -> Tex* {
		Hold hold(g.lock); Tex* out = newTex(W, H); try {
		if (!out->d2d) { ComPtr<IDXGISurface> s; ok(out->t.As(&s), "surface"); D2D1_BITMAP_PROPERTIES1 bp = D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_TARGET, D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED)); ok(g.d2->CreateBitmapFromDxgiSurface(s.Get(), &bp, &out->d2d), "text picture"); }
		float px = t->size / 100 * H, u = (float)std::min(1., k / std::max(1., fps * .4)), outU = (float)std::min(1., (dur - 1 - k) / std::max(1., fps * .25)), e = 1 - powf(1 - u, 3); Pen pen; pen.make(t->font, t->weight, std::max(1.f, px), t->track / 100 * px);
		std::vector<std::wstring> lines; { std::wstring all = t->text, line; size_t a = 0; for (;;) { size_t b = all.find(L'\n', a); line = all.substr(a, b == std::wstring::npos ? b : b - a); std::wstring cur; for (auto& w : words(line)) { if (!cur.empty() && pen.width(trimEnd(cur + w)) > W * .9f) { lines.push_back(trimEnd(cur)); cur = w; } else cur += w; } lines.push_back(trimEnd(cur)); if (b == std::wstring::npos) break; a = b + 1; } }
		std::vector<float> wd; float bw = 0; for (auto& l : lines) { wd.push_back(pen.width(l)); bw = std::max(bw, wd.back()); } float lh = px * t->line, bh = lines.size() * lh, x0 = t->align == 0 ? W * .05f : t->align == 2 ? W * .95f - bw : (W - bw) / 2, y0 = (H - bh) / 2;
		float alpha = 1, dy = 0, sc = 1; float o = std::max(0.f, outU); if (t->anim == 1) alpha = std::min(u, o); if (t->anim == 2) { alpha = std::min(u, o); dy = (1 - e) * px * .6f; } if (t->anim == 5) { alpha = std::min(1.f, u * 3); sc = 1 + 2.7f * powf(u - 1, 3) + 1.7f * powf(u - 1, 2); }
		auto* d = g.d2.Get(); d->SetTarget(out->d2d.Get()); d->BeginDraw(); d->SetTransform(D2D1::IdentityMatrix()); d->Clear(D2D1::ColorF(0, 0, 0, 0)); auto M = D2D1::Matrix3x2F::Scale(std::max(.0001f, sc), std::max(.0001f, sc), D2D1::Point2F(W / 2.f, H / 2.f)) * D2D1::Matrix3x2F::Translation(0, dy); d->SetTransform(M); d->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE); d->SetAntialiasMode(D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
		ComPtr<ID2D1SolidColorBrush> br; ok(d->CreateSolidColorBrush(col(0, 1), &br), "brush"); if (t->box > 0) { br->SetColor(col(t->boxColor, alpha * t->box / 100)); float p = px * .35f; d->FillRectangle(D2D1::RectF(x0 - p, y0 - p * .5f, x0 + bw + p, y0 + bh + p * .5f), br.Get()); }
		ComPtr<ID2D1StrokeStyle> round; g.d2f->CreateStrokeStyle(D2D1::StrokeStyleProperties(D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND, D2D1_LINE_JOIN_ROUND), nullptr, 0, &round);
		auto put = [&](const std::wstring& s, float x, float y, float a) {
			a *= alpha; if (s.empty() || a <= 0) return; auto l = pen.layout(s); DWRITE_LINE_METRICS lm[4]; UINT32 n; l->GetLineMetrics(lm, 4, &n); float base = n ? lm[0].baseline : px, top = y - base; std::vector<ComPtr<ID2D1Geometry>> edge; if (t->stroke > 0) { Outline ol; l->Draw(nullptr, &ol, x, top); edge.swap(ol.all); }
			auto body = [&](ID2D1DeviceContext* dc, ID2D1SolidColorBrush* b, float aa) { if (!edge.empty()) { b->SetColor(col(t->strokeColor, aa)); for (auto& q : edge) dc->DrawGeometry(q.Get(), b, t->stroke / 100 * px * 2, round.Get()); } b->SetColor(col(t->color, aa)); dc->DrawTextLayout(D2D1::Point2F(x, top), l.Get(), b, D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT); };
			if (t->shadow > 0) { ComPtr<ID2D1CommandList> cl; ok(d->CreateCommandList(&cl), "text"); ComPtr<ID2D1Image> tg; d->GetTarget(&tg); D2D1_MATRIX_3X2_F keep; d->GetTransform(&keep); d->SetTarget(cl.Get()); d->SetTransform(D2D1::IdentityMatrix()); body(d, br.Get(), 1); d->SetTarget(tg.Get()); d->SetTransform(keep); ok(cl->Close(), "text"); ComPtr<ID2D1Effect> fx; if (SUCCEEDED(d->CreateEffect(CLSID_D2D1Shadow, &fx))) { fx->SetInput(0, cl.Get()); fx->SetValue(D2D1_SHADOW_PROP_BLUR_STANDARD_DEVIATION, std::max(.01f, px * .09f)); fx->SetValue(D2D1_SHADOW_PROP_COLOR, D2D1::Vector4F(0, 0, 0, t->shadow / 100 * a)); d->DrawImage(fx.Get(), D2D1::Point2F(0, px * .03f)); } }
			if (a < 1 && !edge.empty()) { ComPtr<ID2D1Layer> ly; d->PushLayer(D2D1::LayerParameters(D2D1::InfiniteRect(), nullptr, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE, D2D1::IdentityMatrix(), a), nullptr); body(d, br.Get(), 1); d->PopLayer(); } else body(d, br.Get(), a);
		};
		size_t total = 0, count = 0; for (auto& l : lines) total += l.size(); { bool in = false; for (const wchar_t* c = t->text; *c; c++) { bool s = gap(*c) || *c == L'\n'; if (!s && !in) count++; in = !s; } } double speed = std::max(1., dur * .6); size_t seen = 0; int w = 0;
		for (size_t i = 0; i < lines.size(); i++) {
			auto& l = lines[i]; float x = x0 + (t->align == 1 ? (bw - wd[i]) / 2 : t->align == 2 ? bw - wd[i] : 0), y = y0 + i * lh + lh / 2 + px * .36f;
			if (t->anim == 3) { long long n = (long long)std::floor(total * (k + 1) / speed) - (long long)seen; put(l.substr(0, (size_t)std::max(0LL, std::min<long long>(n, l.size()))), x, y, 1); seen += l.size(); }
			else if (t->anim == 4) { float sx = x; for (auto& p : words(l)) { put(p, sx, y, (float)std::max(0., std::min(1., (k + 1 - w * speed / std::max<size_t>(1, count)) / (fps * .15)))); sx += pen.width(p); w++; } } else put(l, x, y, 1);
		}
		HRESULT hr = d->EndDraw(); d->SetTarget(nullptr); ok(hr, "text"); return out;
		} catch (...) { g.d2->SetTarget(nullptr); release(out); throw; }
	}, (Tex*)nullptr);
}
/// Names of the installed fonts, one per line, in the language asked for.
API int font_list(wchar_t* out, int n) {
	return guard([&] { ComPtr<IDWriteFontCollection> c; ok(g.dw->GetSystemFontCollection(&c, FALSE), "fonts"); std::vector<std::wstring> v; wchar_t loc[LOCALE_NAME_MAX_LENGTH]; GetUserDefaultLocaleName(loc, LOCALE_NAME_MAX_LENGTH);
		for (UINT32 i = 0; i < c->GetFontFamilyCount(); i++) { ComPtr<IDWriteFontFamily> f; ComPtr<IDWriteLocalizedStrings> s; if (FAILED(c->GetFontFamily(i, &f)) || FAILED(f->GetFamilyNames(&s))) continue; UINT32 ix = 0; BOOL e = FALSE; s->FindLocaleName(loc, &ix, &e); if (!e) { s->FindLocaleName(L"en-us", &ix, &e); if (!e) ix = 0; } UINT32 len; s->GetStringLength(ix, &len); std::wstring w(len + 1, 0); s->GetString(ix, &w[0], len + 1); w.resize(len); v.push_back(w); }
		std::sort(v.begin(), v.end(), [](auto& a, auto& b) { return CompareStringEx(LOCALE_NAME_USER_DEFAULT, 0, a.c_str(), -1, b.c_str(), -1, nullptr, nullptr, 0) == CSTR_LESS_THAN; }); std::wstring all; for (auto& w : v) all += w + L"\n"; if (out) wcsncpy_s(out, n, all.c_str(), _TRUNCATE); return (int)all.size() + 1; }, 0);
}

/* ---------- writing the film ---------- */
struct Enc {
	ComPtr<IMFSinkWriter> w; ComPtr<IMFByteStream> bs; DWORD vs = 0, as = 0; int W, H, rate; UINT32 fn, fd; bool sound; int64_t frames = 0, samples = 0; int skip = 0;
	void open(const wchar_t* path, int ww, int hh, UINT32 n, UINT32 d, UINT32 bitrate, int hz, int codec, int hardware) {
		W = ww; H = hh; fn = n; fd = d; rate = hz; sound = hz > 0; ComPtr<IMFAttributes> a; MFCreateAttributes(&a, 5); a->SetGUID(MF_TRANSCODE_CONTAINERTYPE, MFTranscodeContainerType_MPEG4); a->SetUINT32(MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, hardware); a->SetUINT32(MF_SINK_WRITER_DISABLE_THROTTLING, FALSE); // moov-before-mdat is left off: Windows writes damaged files with it
		ok(MFCreateFile(MF_ACCESSMODE_READWRITE, MF_OPENMODE_DELETE_IF_EXIST, MF_FILEFLAGS_NONE, path, &bs), "cannot write here"); ok(MFCreateSinkWriterFromURL(nullptr, bs.Get(), a.Get(), &w), "mp4 writer"); ComPtr<IMFMediaType> o, i;
		auto colour = [](IMFMediaType* t) { t->SetUINT32(MF_MT_YUV_MATRIX, MFVideoTransferMatrix_BT709); t->SetUINT32(MF_MT_VIDEO_PRIMARIES, MFVideoPrimaries_BT709); t->SetUINT32(MF_MT_TRANSFER_FUNCTION, MFVideoTransFunc_709); t->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235); t->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive); MFSetAttributeRatio(t, MF_MT_PIXEL_ASPECT_RATIO, 1, 1); };
		MFCreateMediaType(&o); o->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video); o->SetGUID(MF_MT_SUBTYPE, codec == 1 ? MFVideoFormat_HEVC : MFVideoFormat_H264); o->SetUINT32(MF_MT_AVG_BITRATE, bitrate); MFSetAttributeSize(o.Get(), MF_MT_FRAME_SIZE, W, H); MFSetAttributeRatio(o.Get(), MF_MT_FRAME_RATE, fn, fd); colour(o.Get()); o->SetUINT32(MF_MT_MPEG2_PROFILE, codec == 1 ? eAVEncH265VProfile_Main_420_8 : eAVEncH264VProfile_High); o->SetUINT32(MF_MT_MAX_KEYFRAME_SPACING, (UINT32)std::max(1., 2. * fn / fd)); ok(w->AddStream(o.Get(), &vs), "this size cannot be encoded here");
		MFCreateMediaType(&i); i->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video); i->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12); MFSetAttributeSize(i.Get(), MF_MT_FRAME_SIZE, W, H); MFSetAttributeRatio(i.Get(), MF_MT_FRAME_RATE, fn, fd); colour(i.Get()); i->SetUINT32(MF_MT_DEFAULT_STRIDE, W);
		ComPtr<IMFAttributes> ec; MFCreateAttributes(&ec, 4); ec->SetUINT32(CODECAPI_AVEncCommonRateControlMode, eAVEncCommonRateControlMode_PeakConstrainedVBR); ec->SetUINT32(CODECAPI_AVEncCommonMeanBitRate, bitrate); ec->SetUINT32(CODECAPI_AVEncCommonMaxBitRate, bitrate * 2); ec->SetUINT32(CODECAPI_AVEncCommonQualityVsSpeed, 100); if (FAILED(w->SetInputMediaType(vs, i.Get(), ec.Get()))) ok(w->SetInputMediaType(vs, i.Get(), nullptr), "this size cannot be encoded here");
		if (sound) { ComPtr<IMFMediaType> ao, ai; MFCreateMediaType(&ao); ao->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio); ao->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_AAC); ao->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16); ao->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, rate); ao->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, 2); ao->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 24000); ok(w->AddStream(ao.Get(), &as), "AAC"); MFCreateMediaType(&ai); ai->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio); ai->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_PCM); ai->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16); ai->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, rate); ai->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, 2); ai->SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT, 4); ai->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, rate * 4); ok(w->SetInputMediaType(as, ai.Get(), nullptr), "AAC"); }
		ok(w->BeginWriting(), "cannot start writing");
	}
	LONGLONG when(int64_t f) { return (LONGLONG)((double)f * fd / fn * 1e7 + .5); }
	void video(Comp* c) {
		DWORD n = (DWORD)(W * H * 3 / 2); ComPtr<IMFMediaBuffer> b; ok(MFCreateMemoryBuffer(n, &b), "memory"); BYTE* p; ok(b->Lock(&p, nullptr, nullptr), "lock");
		{ Hold l(g.lock); if (!c->ry) { D3D11_TEXTURE2D_DESC d{}; d.Width = W; d.Height = H; d.MipLevels = d.ArraySize = 1; d.SampleDesc.Count = 1; d.BindFlags = D3D11_BIND_RENDER_TARGET; d.Format = DXGI_FORMAT_R8_UNORM; ok(g.dev->CreateTexture2D(&d, nullptr, &c->ry), "luma"); d.Width = W / 2; d.Height = H / 2; d.Format = DXGI_FORMAT_R8G8_UNORM; ok(g.dev->CreateTexture2D(&d, nullptr, &c->rc), "chroma"); ok(g.dev->CreateRenderTargetView(c->ry.Get(), nullptr, &c->vy), "luma"); ok(g.dev->CreateRenderTargetView(c->rc.Get(), nullptr, &c->vc), "chroma"); }
		  float k[4] = {1.f / W, 1.f / H, 0, 0}; auto* s = c->fb[c->acc]->srv.Get(); pass("luma", c->vy.Get(), W, H, {s}, k, 4); pass("chroma", c->vc.Get(), W / 2, H / 2, {s}, k, 4); grab(c->ry.Get(), c->sy, p, W, W, H); grab(c->rc.Get(), c->sc, p + (size_t)W * H, W, W, H / 2); }
		b->Unlock(); b->SetCurrentLength(n); ComPtr<IMFSample> s; MFCreateSample(&s); s->AddBuffer(b.Get()); s->SetSampleTime(when(frames)); s->SetSampleDuration(when(frames + 1) - when(frames)); ok(w->WriteSample(vs, s.Get()), "the encoder stopped"); frames++;
	}
	void audio(const float* l, const float* r, int n) {
		if (!sound || n <= 0) return; ComPtr<IMFMediaBuffer> b; ok(MFCreateMemoryBuffer(n * 4, &b), "memory"); short* p; ok(b->Lock((BYTE**)&p, nullptr, nullptr), "lock"); for (int i = 0; i < n; i++) { p[i * 2] = (short)std::lround(std::max(-1.f, std::min(1.f, l[i])) * 32767); p[i * 2 + 1] = (short)std::lround(std::max(-1.f, std::min(1.f, r[i])) * 32767); } b->Unlock(); b->SetCurrentLength(n * 4);
		ComPtr<IMFSample> s; MFCreateSample(&s); s->AddBuffer(b.Get()); s->SetSampleTime((LONGLONG)(samples * 1e7 / rate)); s->SetSampleDuration((LONGLONG)(n * 1e7 / rate)); ok(w->WriteSample(as, s.Get()), "the sound encoder stopped"); samples += n;
	}
};
API Enc* enc_open(const wchar_t* path, int w, int h, unsigned fn, unsigned fd, unsigned bitrate, int rate, int codec) {
	return guard([&]() -> Enc* { CoInitializeEx(nullptr, COINIT_MULTITHREADED); for (int hw = 1; hw >= 0; hw--) { std::unique_ptr<Enc> e(new Enc); try { e->open(path, w, h, fn, fd, bitrate, rate, codec, hw); return e.release(); } catch (...) { if (!hw) throw; } } return nullptr; }, (Enc*)nullptr);
}
API int enc_video(Enc* e, Comp* c) { return guard([&] { e->video(c); return 1; }, 0); }
API int enc_audio(Enc* e, const float* l, const float* r, int n) { return guard([&] { e->audio(l, r, n); return 1; }, 0); }
API int enc_close(Enc* e, int keep) { return guard([&] { std::unique_ptr<Enc> d(e); if (keep) ok(e->w->Finalize(), "cannot finish the file"); e->w.Reset(); e->bs->Close(); return 1; }, 0); }
