// Reading films and sound with Media Foundation, on the graphics card when it can.
#include "common.h"
static const LONGLONG SEC = 10000000;
static UINT32 u32(IMFAttributes* a, REFGUID k, UINT32 d) { UINT32 v; return SUCCEEDED(a->GetUINT32(k, &v)) ? v : d; }

struct Video {
	ComPtr<IMFSourceReader> r; ComPtr<IMFSample> cur, nxt; LONGLONG curT = -1, nxtT = -1, first = 0, seekBack = 0; bool eos = false, stack = false, hd = true;
	int cw = 0, ch = 0, ax = 0, ay = 0, aw = 0, ah = 0, turn = 0, w = 0, h = 0, stride = 0; bool full = false; int matrix = 709; double fps = 24;
	ComPtr<ID3D11Texture2D> nv, ty, tc; ComPtr<ID3D11ShaderResourceView> sy, sc; DXGI_FORMAT fmt = DXGI_FORMAT_UNKNOWN; Tex* last = nullptr; LONGLONG lastT = -1; std::mutex m;
	~Video() { release(last); }

	static bool light(IMFMediaSource* ms) {
		ComPtr<IMFPresentationDescriptor> pd; DWORD n = 0; if (FAILED(ms->CreatePresentationDescriptor(&pd))) return false; pd->GetStreamDescriptorCount(&n);
		for (DWORD i = 0; i < n; i++) { BOOL on; ComPtr<IMFStreamDescriptor> sd; ComPtr<IMFMediaTypeHandler> h; GUID k, sub; ComPtr<IMFMediaType> t; UINT32 W, H; if (FAILED(pd->GetStreamDescriptorByIndex(i, &on, &sd)) || FAILED(sd->GetMediaTypeHandler(&h)) || FAILED(h->GetMajorType(&k)) || k != MFMediaType_Video) continue; return SUCCEEDED(h->GetMediaTypeByIndex(0, &t)) && SUCCEEDED(t->GetGUID(MF_MT_SUBTYPE, &sub)) && sub == MFVideoFormat_H264 && SUCCEEDED(MFGetAttributeSize(t.Get(), MF_MT_FRAME_SIZE, &W, &H)) && (UINT64)W * H <= 1920 * 1088; } return false;
	}
	void open(const wchar_t* path, bool stacked, bool hardware) {
		ComPtr<IMFAttributes> a; ok(MFCreateAttributes(&a, 6), "attributes"); a->SetUINT32(MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, TRUE); hd = hardware && g.mgr;
		// Starting a decoder on the card takes 0.2 s, ten times longer than on the processor, so ordinary H.264 up to full HD stays off the card.
		ComPtr<IMFSourceResolver> rs; ComPtr<IUnknown> un; ComPtr<IMFMediaSource> ms; MF_OBJECT_TYPE ot; ok(MFCreateSourceResolver(&rs), "resolver"); ok(rs->CreateObjectFromURL(path, MF_RESOLUTION_MEDIASOURCE | MF_RESOLUTION_CONTENT_DOES_NOT_HAVE_TO_MATCH_EXTENSION_OR_MIME_TYPE, nullptr, &ot, &un), "cannot open the film"); ok(un.As(&ms), "cannot open the film");
		if (light(ms.Get())) hd = false; if (hd) a->SetUnknown(MF_SOURCE_READER_D3D_MANAGER, g.mgr.Get());
		ok(MFCreateSourceReaderFromMediaSource(ms.Get(), a.Get(), &r), "cannot open the film"); r->SetStreamSelection((DWORD)MF_SOURCE_READER_ALL_STREAMS, FALSE); ok(r->SetStreamSelection((DWORD)MF_SOURCE_READER_FIRST_VIDEO_STREAM, TRUE), "no picture");
		ComPtr<IMFMediaType> n; ok(r->GetNativeMediaType((DWORD)MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, &n), "no picture"); turn = (int)(u32(n.Get(), MF_MT_VIDEO_ROTATION, 0) / 90) & 3;
		ComPtr<IMFMediaType> t; MFCreateMediaType(&t); t->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video); t->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12); ok(r->SetCurrentMediaType((DWORD)MF_SOURCE_READER_FIRST_VIDEO_STREAM, nullptr, t.Get()), "this kind of film cannot be decoded here");
		stack = stacked; format(); step(); if (!nxt) throw std::runtime_error("the film has no pictures"); first = nxtT; cur = nxt; curT = nxtT; step();
	}
	void format() {
		ComPtr<IMFMediaType> t; ok(r->GetCurrentMediaType((DWORD)MF_SOURCE_READER_FIRST_VIDEO_STREAM, &t), "format"); UINT32 W, H; ok(MFGetAttributeSize(t.Get(), MF_MT_FRAME_SIZE, &W, &H), "size"); cw = W; ch = H; ax = ay = 0; aw = W; ah = H;
		MFVideoArea ap{}; UINT32 got; if (SUCCEEDED(t->GetBlob(MF_MT_MINIMUM_DISPLAY_APERTURE, (UINT8*)&ap, sizeof ap, &got)) && ap.Area.cx > 0) { ax = ap.OffsetX.value; ay = ap.OffsetY.value; aw = ap.Area.cx; ah = ap.Area.cy; }
		UINT32 n = 0, d = 0; if (SUCCEEDED(MFGetAttributeRatio(t.Get(), MF_MT_FRAME_RATE, &n, &d)) && n && d) fps = (double)n / d; UINT32 pn = 1, pd = 1; MFGetAttributeRatio(t.Get(), MF_MT_PIXEL_ASPECT_RATIO, &pn, &pd); if (!pn || !pd) pn = pd = 1;
		stride = (int)(INT32)u32(t.Get(), MF_MT_DEFAULT_STRIDE, cw); w = (int)std::lround((double)aw * pn / pd); h = stack ? ah / 2 : ah; if (turn & 1) std::swap(w, h);
		UINT32 mx = u32(t.Get(), MF_MT_YUV_MATRIX, 0); matrix = mx == MFVideoTransferMatrix_BT709 ? 709 : mx == MFVideoTransferMatrix_BT601 ? 601 : mx == MFVideoTransferMatrix_BT2020_10 || mx == MFVideoTransferMatrix_BT2020_12 ? 2020 : ah >= 720 ? 709 : 601; full = u32(t.Get(), MF_MT_VIDEO_NOMINAL_RANGE, 0) == MFNominalRange_0_255;
	}
	void step() {
		nxt.Reset(); while (!eos) { DWORD fl = 0, ix; LONGLONG ts = 0; ComPtr<IMFSample> s; ok(r->ReadSample((DWORD)MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, &ix, &fl, &ts, &s), "cannot read the film"); if (fl & MF_SOURCE_READERF_ERROR) throw std::runtime_error("the film is damaged"); if (fl & MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED) { format(); nv.Reset(); ty.Reset(); } if (fl & MF_SOURCE_READERF_ENDOFSTREAM) eos = true; if (s) { nxt = s; nxtT = ts; return; } }
	}
	void seek(LONGLONG t) {
		for (LONGLONG back = 0;; back = back ? back * 3 : SEC) { LONGLONG to = std::max<LONGLONG>(0, t - back); PROPVARIANT v; PropVariantInit(&v); v.vt = VT_I8; v.hVal.QuadPart = to; cur.Reset(); nxt.Reset(); eos = false; HRESULT h = r->SetCurrentPosition(GUID_NULL, v); if (FAILED(h) && to > 0) continue; /* past the end of the file: look further back */ ok(h, "cannot move inside the film"); step(); if (!nxt) { if (to == 0) return; continue; } if (nxtT <= t || to == 0) return; }
	}
	/// Picture shown at `s` seconds after the first one.
	Tex* at(double s) {
		std::lock_guard<std::mutex> l(m); LONGLONG want = first + (LONGLONG)((s + 0.002) * SEC); if (want < first) want = first;
		if (!cur || want < curT || (nxt && want > nxtT + SEC)) { if (!(cur && eos && !nxt && want >= curT)) { seek(want); if (nxt) { cur = nxt; curT = nxtT; step(); } } }
		while (nxt && nxtT <= want) { cur = nxt; curT = nxtT; step(); }
		if (!cur) throw std::runtime_error("no picture at this time"); if (last && lastT == curT) { last->refs++; return last; }
		Tex* t = convert(cur.Get()); release(last); last = t; lastT = curT; t->refs++; return t;
	}
	Tex* convert(IMFSample* s) {
		ComPtr<IMFMediaBuffer> b; ok(s->GetBufferByIndex(0, &b), "buffer"); ComPtr<IMFDXGIBuffer> dx; float tw, th; Hold l(g.lock);
		if (SUCCEEDED(b.As(&dx))) {
			ComPtr<ID3D11Texture2D> src; UINT sub; ok(dx->GetResource(IID_PPV_ARGS(&src)), "surface"); dx->GetSubresourceIndex(&sub); D3D11_TEXTURE2D_DESC d; src->GetDesc(&d);
			D3D11_TEXTURE2D_DESC o{}; if (nv) nv->GetDesc(&o); if (!nv || o.Width != d.Width || o.Height != d.Height || o.Format != d.Format) {
				d.ArraySize = 1; d.MipLevels = 1; d.Usage = D3D11_USAGE_DEFAULT; d.BindFlags = D3D11_BIND_SHADER_RESOURCE; d.CPUAccessFlags = 0; d.MiscFlags = 0; nv.Reset(); ok(g.dev->CreateTexture2D(&d, nullptr, &nv), "picture copy"); bool ten = d.Format == DXGI_FORMAT_P010;
				D3D11_SHADER_RESOURCE_VIEW_DESC v{}; v.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D; v.Texture2D.MipLevels = 1; v.Format = ten ? DXGI_FORMAT_R16_UNORM : DXGI_FORMAT_R8_UNORM; ok(g.dev->CreateShaderResourceView(nv.Get(), &v, &sy), "view"); v.Format = ten ? DXGI_FORMAT_R16G16_UNORM : DXGI_FORMAT_R8G8_UNORM; ok(g.dev->CreateShaderResourceView(nv.Get(), &v, &sc), "view");
			}
			g.ctx->CopySubresourceRegion(nv.Get(), 0, 0, 0, 0, src.Get(), sub, nullptr); nv->GetDesc(&d); tw = (float)d.Width; th = (float)d.Height;
		} else {
			if (!ty) { D3D11_TEXTURE2D_DESC d{}; d.Width = cw; d.Height = ch; d.MipLevels = d.ArraySize = 1; d.SampleDesc.Count = 1; d.BindFlags = D3D11_BIND_SHADER_RESOURCE; d.Format = DXGI_FORMAT_R8_UNORM; ok(g.dev->CreateTexture2D(&d, nullptr, &ty), "luma"); d.Width = (cw + 1) / 2; d.Height = (ch + 1) / 2; d.Format = DXGI_FORMAT_R8G8_UNORM; tc.Reset(); ok(g.dev->CreateTexture2D(&d, nullptr, &tc), "chroma"); ok(g.dev->CreateShaderResourceView(ty.Get(), nullptr, &sy), "view"); ok(g.dev->CreateShaderResourceView(tc.Get(), nullptr, &sc), "view"); }
			ComPtr<IMF2DBuffer> b2; BYTE* p; LONG pitch = stride; DWORD len = 0; bool two = SUCCEEDED(b.As(&b2)) && SUCCEEDED(b2->Lock2D(&p, &pitch)); if (!two) { ok(b->Lock(&p, nullptr, &len), "lock"); pitch = stride; }
			g.ctx->UpdateSubresource(ty.Get(), 0, nullptr, p, pitch, 0); g.ctx->UpdateSubresource(tc.Get(), 0, nullptr, p + (size_t)pitch * ch, pitch, 0); if (two) b2->Unlock2D(); else b->Unlock(); tw = (float)cw; th = (float)ch;
		}
		double kr = matrix == 601 ? .299 : matrix == 2020 ? .2627 : .2126, kb = matrix == 601 ? .114 : matrix == 2020 ? .0593 : .0722, kg = 1 - kr - kb; float ys = full ? 1.f : 255 / 219.f, cs = full ? 1.f : 255 / 224.f;
		float k[28] = {ax / tw, ay / th, aw / tw, ah / th, .5f / tw, 0, (float)turn, stack ? 1.f : 0.f, ys, 0, (float)(2 * (1 - kr)) * cs, 0, ys, (float)(-2 * (1 - kb) * kb / kg) * cs, (float)(-2 * (1 - kr) * kr / kg) * cs, 0, ys, (float)(2 * (1 - kb)) * cs, 0, 0, full ? 0 : -16 / 255.f, -128 / 255.f, -128 / 255.f, 0, (ax + .5f) / tw, (ay + .5f) / th, (ax + aw - .5f) / tw, (ay + ah - .5f) / th};
		Tex* t = newTex(w, h); pass("yuv", t->rtv.Get(), w, h, {sy.Get(), sc.Get()}, k, 28); return t;
	}
};
struct VidInfo { int w, h; double fps, duration; };
API Video* vid_open(const wchar_t* path, int stack, VidInfo* i) {
	return guard([&]() -> Video* {
		CoInitializeEx(nullptr, COINIT_MULTITHREADED); std::unique_ptr<Video> v(new Video); try { v->open(path, stack != 0, true); v->at(0)->refs--; } catch (...) { if (!v->hd) throw; v.reset(new Video); v->open(path, stack != 0, false); }
		PROPVARIANT d; PropVariantInit(&d); double dur = 0; if (SUCCEEDED(v->r->GetPresentationAttribute((DWORD)MF_SOURCE_READER_MEDIASOURCE, MF_PD_DURATION, &d))) dur = d.uhVal.QuadPart / 1e7; if (i) *i = {v->w, v->h, v->fps, dur}; return v.release();
	}, (Video*)nullptr);
}
API Tex* vid_at(Video* v, double s) { return guard([&] { return v->at(s); }, (Tex*)nullptr); }
API void vid_close(Video* v) { guard([&] { delete v; return 0; }, 0); }

/* ---------- sound ---------- */
struct Audio {
	ComPtr<IMFSourceReader> r; int rate = 48000, ch = 2; LONGLONG first = 0; std::vector<float> L, R; int64_t at = 0; bool eos = false; std::mutex m;
	void open(const wchar_t* path) {
		ok(MFCreateSourceReaderFromURL(path, nullptr, &r), "cannot open the sound"); r->SetStreamSelection((DWORD)MF_SOURCE_READER_ALL_STREAMS, FALSE); ok(r->SetStreamSelection((DWORD)MF_SOURCE_READER_FIRST_AUDIO_STREAM, TRUE), "no sound");
		ComPtr<IMFMediaType> t; MFCreateMediaType(&t); t->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio); t->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_Float); ok(r->SetCurrentMediaType((DWORD)MF_SOURCE_READER_FIRST_AUDIO_STREAM, nullptr, t.Get()), "this kind of sound cannot be decoded here"); format();
	}
	void format() { ComPtr<IMFMediaType> t; ok(r->GetCurrentMediaType((DWORD)MF_SOURCE_READER_FIRST_AUDIO_STREAM, &t), "format"); rate = u32(t.Get(), MF_MT_AUDIO_SAMPLES_PER_SECOND, 48000); ch = std::max(1u, u32(t.Get(), MF_MT_AUDIO_NUM_CHANNELS, 2)); }
	bool more() {
		DWORD fl = 0, ix; LONGLONG ts = 0; ComPtr<IMFSample> s; ok(r->ReadSample((DWORD)MF_SOURCE_READER_FIRST_AUDIO_STREAM, 0, &ix, &fl, &ts, &s), "cannot read the sound"); if (fl & MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED) format(); if (fl & (MF_SOURCE_READERF_ENDOFSTREAM | MF_SOURCE_READERF_ERROR)) eos = true; if (!s) return !eos;
		ComPtr<IMFMediaBuffer> b; ok(s->ConvertToContiguousBuffer(&b), "buffer"); BYTE* p; DWORD len; ok(b->Lock(&p, nullptr, &len), "lock"); const float* f = (const float*)p; int64_t n = len / 4 / ch, pos = (int64_t)std::llround((double)ts * rate / SEC);
		if (L.empty()) at = pos; int64_t end = at + (int64_t)L.size(); if (std::llabs(pos - end) <= rate / 200) pos = end; // small rounding, not a gap
		if (pos > end) { L.resize((size_t)(pos - at)); R.resize((size_t)(pos - at)); } int64_t skip = std::max<int64_t>(0, end - pos);
		for (int64_t i = skip; i < n; i++) { L.push_back(f[i * ch]); R.push_back(ch > 1 ? f[i * ch + 1] : f[i * ch]); } b->Unlock(); return !eos;
	}
	void read(int64_t from, int n, float* l, float* rr) {
		std::lock_guard<std::mutex> k(m); int64_t end = at + (int64_t)L.size();
		if (L.empty() || from < at || from > end + rate * 2) { if (!(L.empty() && from < rate && !eos && at == 0 && from >= 0 && end == 0)) { PROPVARIANT v; PropVariantInit(&v); v.vt = VT_I8; v.hVal.QuadPart = std::max<LONGLONG>(0, (LONGLONG)((double)from / rate * SEC) - SEC / 5); ok(r->SetCurrentPosition(GUID_NULL, v), "cannot move inside the sound"); eos = false; } L.clear(); R.clear(); at = 0; }
		while (!eos && (L.empty() || at + (int64_t)L.size() < from + n)) more();
		for (int i = 0; i < n; i++) { int64_t j = from + i - at; bool in = j >= 0 && j < (int64_t)L.size(); l[i] = in ? L[(size_t)j] : 0; rr[i] = in ? R[(size_t)j] : 0; }
		int64_t old = from - at - rate; if (old > rate * 4) { L.erase(L.begin(), L.begin() + (size_t)std::min<int64_t>(old, L.size())); R.erase(R.begin(), R.begin() + (size_t)std::min<int64_t>(old, R.size())); at += old; }
	}
};
API Audio* aud_open(const wchar_t* path, int* rate) { return guard([&]() -> Audio* { CoInitializeEx(nullptr, COINIT_MULTITHREADED); std::unique_ptr<Audio> a(new Audio); a->open(path); *rate = a->rate; return a.release(); }, (Audio*)nullptr); }
API int aud_read(Audio* a, int64_t from, int n, float* l, float* r) { return guard([&] { a->read(from, n, l, r); return 1; }, 0); }
API void aud_close(Audio* a) { delete a; }

/* ---------- loudspeaker ---------- */
struct Out {
	ComPtr<IAudioClient> c; ComPtr<IAudioRenderClient> r; ComPtr<IAudioClock> clock; HANDLE ev = nullptr; UINT32 size = 0; UINT64 freq = 1; std::thread th; std::atomic<bool> run{false}, quit{false}, dead{false}; std::atomic<float> vol{1}; std::mutex m; std::deque<float> q; std::deque<std::pair<int64_t, int64_t>> spans; int64_t sent = 0, real = 0; int rate = 48000;
	void open(int hz) {
		rate = hz; ComPtr<IMMDeviceEnumerator> e; ok(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&e)), "sound device"); ComPtr<IMMDevice> d; ok(e->GetDefaultAudioEndpoint(eRender, eMultimedia, &d), "no loudspeaker"); ok(d->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, (void**)c.GetAddressOf()), "sound device");
		WAVEFORMATEX f{}; f.wFormatTag = WAVE_FORMAT_IEEE_FLOAT; f.nChannels = 2; f.nSamplesPerSec = hz; f.wBitsPerSample = 32; f.nBlockAlign = 8; f.nAvgBytesPerSec = hz * 8;
		ok(c->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY, 400000, 0, &f, nullptr), "sound device"); ev = CreateEventW(nullptr, FALSE, FALSE, nullptr); ok(c->SetEventHandle(ev), "sound device"); ok(c->GetBufferSize(&size), "sound device"); ok(c->GetService(IID_PPV_ARGS(&r)), "sound device"); ok(c->GetService(IID_PPV_ARGS(&clock)), "sound clock"); clock->GetFrequency(&freq);
		th = std::thread([this] { CoInitializeEx(nullptr, COINIT_MULTITHREADED); DWORD ix = 0; HANDLE t = AvSetMmThreadCharacteristicsW(L"Audio", &ix); while (!quit) { WaitForSingleObject(ev, 200); if (run && !quit) fill(); } if (t) AvRevertMmThreadCharacteristics(t); });
	}
	void fill() {
		std::lock_guard<std::mutex> l(m); if (!run) return; UINT32 pad; HRESULT hr = c->GetCurrentPadding(&pad); if (FAILED(hr)) { dead = true; return; } UINT32 n = size - pad; if (!n) return; BYTE* p; if (FAILED(r->GetBuffer(n, &p))) { dead = true; return; } float* f = (float*)p, v = vol; UINT32 have = (UINT32)std::min<size_t>(n, q.size() / 2);
		for (UINT32 i = 0; i < have * 2; i++) { f[i] = std::max(-1.f, std::min(1.f, q.front() * v)); q.pop_front(); } memset(f + have * 2, 0, (size_t)(n - have) * 8); r->ReleaseBuffer(n, 0);
		// remember which device frames carried film sound, so waiting for data never counts as playing
		if (have) spans.push_back({sent, real}); if (have < n) spans.push_back({sent + have, -(real + have) - 1}); sent += n; real += have; while (spans.size() > 400) spans.pop_front();
	}
	double pos() { std::lock_guard<std::mutex> l(m); UINT64 p = 0, t = 0; if (!run || FAILED(clock->GetPosition(&p, &t))) return 0; LARGE_INTEGER now, fq; QueryPerformanceCounter(&now); QueryPerformanceFrequency(&fq); double age = (double)now.QuadPart / fq.QuadPart - t / 1e7, d = (double)p / freq * rate + (p ? std::max(0., std::min(.05, age)) * rate : 0); for (auto it = spans.rbegin(); it != spans.rend(); ++it) if (d >= it->first) return it->second >= 0 ? std::min((double)real, it->second + d - it->first) : (double)(-it->second - 1); return 0; }
	void stop() { std::lock_guard<std::mutex> l(m); run = false; c->Stop(); c->Reset(); q.clear(); spans.clear(); sent = real = 0; }
	void start() { { std::lock_guard<std::mutex> l(m); run = true; } fill(); c->Start(); }
	~Out() { quit = true; if (ev) SetEvent(ev); if (th.joinable()) th.join(); if (c) c->Stop(); if (ev) CloseHandle(ev); }
};
API Out* out_open(int rate) { return guard([&]() -> Out* { CoInitializeEx(nullptr, COINIT_MULTITHREADED); std::unique_ptr<Out> o(new Out); o->open(rate); return o.release(); }, (Out*)nullptr); }
API int out_write(Out* o, const float* l, const float* r, int n) { if (o->dead) return -1; std::lock_guard<std::mutex> k(o->m); for (int i = 0; i < n; i++) { o->q.push_back(l[i]); o->q.push_back(r[i]); } return n; }
API int out_queued(Out* o) { std::lock_guard<std::mutex> k(o->m); return (int)(o->q.size() / 2); }
API double out_pos(Out* o) { return o->pos(); }
API void out_start(Out* o) { o->start(); }
API void out_stop(Out* o) { o->stop(); }
API void out_volume(Out* o, float v) { o->vol = v; }
API int out_dead(Out* o) { return o->dead; }
API void out_close(Out* o) { delete o; }
