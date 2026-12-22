#include "common.h"
#include "shaders.h"
#include <mutex>
Gpu g; static std::string last; static std::mutex lastLock;
void remember(const char* what, HRESULT hr) { char b[400]; sprintf_s(b, "%s (0x%08lX)", what, (unsigned long)hr); std::lock_guard<std::mutex> l(lastLock); last = b; }
API int sas_error(char* out, int n) { std::lock_guard<std::mutex> l(lastLock); strncpy_s(out, n, last.c_str(), _TRUNCATE); return (int)last.size(); }

static std::deque<Tex*> pool; // free textures, newest at the back
Tex* newTex(int w, int h, bool mips) {
	Hold l(g.lock);
	if (!mips) for (auto it = pool.begin(); it != pool.end(); ++it) if ((*it)->w == w && (*it)->h == h) { Tex* t = *it; pool.erase(it); t->refs = 1; return t; }
	auto t = std::make_unique<Tex>(); t->w = w; t->h = h; t->mips = mips;
	D3D11_TEXTURE2D_DESC d{}; d.Width = w; d.Height = h; d.MipLevels = mips ? 0 : 1; d.ArraySize = 1; d.Format = DXGI_FORMAT_B8G8R8A8_UNORM; d.SampleDesc.Count = 1; d.BindFlags = D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET; if (mips) d.MiscFlags = D3D11_RESOURCE_MISC_GENERATE_MIPS;
	ok(g.dev->CreateTexture2D(&d, nullptr, &t->t), "texture"); ok(g.dev->CreateShaderResourceView(t->t.Get(), nullptr, &t->srv), "texture view"); ok(g.dev->CreateRenderTargetView(t->t.Get(), nullptr, &t->rtv), "render target");
	return t.release();
}
void release(Tex* t) {
	if (!t || --t->refs > 0) return; Hold l(g.lock);
	if (t->mips) { delete t; return; }
	pool.push_back(t); size_t bytes = 0; for (auto* p : pool) bytes += (size_t)p->w * p->h * 4;
	while (pool.size() > 1 && bytes > (size_t)160 << 20) { bytes -= (size_t)pool.front()->w * pool.front()->h * 4; delete pool.front(); pool.pop_front(); }
}
API void tex_ref(Tex* t) { if (t) t->refs++; }
API void tex_release(Tex* t) { release(t); }
API void tex_size(Tex* t, int* w, int* h) { *w = t ? t->w : 0; *h = t ? t->h : 0; }

static ID3D11PixelShader* shader(const char* name) {
	auto& p = g.ps[name]; if (p) return p.Get();
	ComPtr<ID3DBlob> b, e; std::string src = std::string(HEAD) + BODY;
	if (FAILED(D3DCompile(src.c_str(), src.size(), name, nullptr, nullptr, name, "ps_5_0", D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &b, &e))) throw std::runtime_error(e ? (const char*)e->GetBufferPointer() : name);
	ok(g.dev->CreatePixelShader(b->GetBufferPointer(), b->GetBufferSize(), nullptr, &p), name); return p.Get();
}
void pass(const char* name, ID3D11RenderTargetView* target, int w, int h, std::initializer_list<ID3D11ShaderResourceView*> in, const float* v, int n, bool trilinear) {
	auto* c = g.ctx.Get(); auto* ps = shader(name); D3D11_MAPPED_SUBRESOURCE m; ok(c->Map(g.cb.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &m), "constants"); memset(m.pData, 0, 256); memcpy(m.pData, v, sizeof(float) * std::min(n, 64)); c->Unmap(g.cb.Get(), 0);
	ID3D11ShaderResourceView* none[4] = {}; c->PSSetShaderResources(0, 4, none); c->OMSetRenderTargets(1, &target, nullptr);
	D3D11_VIEWPORT vp{0, 0, (float)w, (float)h, 0, 1}; c->RSSetViewports(1, &vp); c->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST); c->IASetInputLayout(nullptr); c->VSSetShader(g.vs.Get(), nullptr, 0); c->PSSetShader(ps, nullptr, 0);
	c->PSSetConstantBuffers(0, 1, g.cb.GetAddressOf()); ID3D11SamplerState* s = trilinear ? g.tri.Get() : g.linear.Get(); c->PSSetSamplers(0, 1, &s);
	std::vector<ID3D11ShaderResourceView*> r(in); c->PSSetShaderResources(0, (UINT)r.size(), r.data()); c->Draw(3, 0); c->PSSetShaderResources(0, 4, none);
}

/// Start the engine. font: a font file that is offered next to the installed ones. Returns 1 for a graphics card, 2 for the software renderer, 0 when neither works.
API int sas_init(int software, const wchar_t* font) {
	return guard([&] {
		Hold l(g.lock); if (g.dev) return g.warp ? 2 : 1;
		CoInitializeEx(nullptr, COINIT_MULTITHREADED); ok(MFStartup(MF_VERSION), "Media Foundation is missing. Windows N needs the Media Feature Pack");
		D3D_FEATURE_LEVEL want[] = {D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0}; UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT; HRESULT hr = E_FAIL;
		if (!software) { hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, flags | D3D11_CREATE_DEVICE_VIDEO_SUPPORT, want, 2, D3D11_SDK_VERSION, &g.dev, nullptr, &g.ctx); if (FAILED(hr)) hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, flags, want, 2, D3D11_SDK_VERSION, &g.dev, nullptr, &g.ctx); }
		if (FAILED(hr)) { g.warp = true; ok(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, flags, want, 2, D3D11_SDK_VERSION, &g.dev, nullptr, &g.ctx), "Direct3D 11"); }
		ComPtr<ID3D10Multithread> mt; if (SUCCEEDED(g.dev.As(&mt))) mt->SetMultithreadProtected(TRUE);
		ComPtr<IDXGIDevice> dx; ok(g.dev.As(&dx), "DXGI"); ComPtr<IDXGIAdapter> ad; if (SUCCEEDED(dx->GetAdapter(&ad))) { DXGI_ADAPTER_DESC d; if (SUCCEEDED(ad->GetDesc(&d))) g.card = d.Description; }
		if (!g.warp) { UINT token; if (SUCCEEDED(MFCreateDXGIDeviceManager(&token, &g.mgr)) && FAILED(g.mgr->ResetDevice(g.dev.Get(), token))) g.mgr.Reset(); }
		ComPtr<ID3DBlob> b, e; const char* vs = "struct V{float4 p:SV_Position;float2 uv:TEXCOORD;};V main(uint i:SV_VertexID){V o;o.uv=float2((i<<1)&2,i&2);o.p=float4(o.uv*float2(2,-2)+float2(-1,1),0,1);return o;}";
		ok(D3DCompile(vs, strlen(vs), "vs", nullptr, nullptr, "main", "vs_5_0", 0, 0, &b, &e), "vertex shader"); ok(g.dev->CreateVertexShader(b->GetBufferPointer(), b->GetBufferSize(), nullptr, &g.vs), "vertex shader");
		D3D11_SAMPLER_DESC s{}; s.Filter = D3D11_FILTER_MIN_MAG_LINEAR_MIP_POINT; s.AddressU = s.AddressV = s.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP; s.MaxLOD = 0; ok(g.dev->CreateSamplerState(&s, &g.linear), "sampler"); s.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR; s.MaxLOD = D3D11_FLOAT32_MAX; ok(g.dev->CreateSamplerState(&s, &g.tri), "sampler");
		D3D11_BUFFER_DESC cb{256, D3D11_USAGE_DYNAMIC, D3D11_BIND_CONSTANT_BUFFER, D3D11_CPU_ACCESS_WRITE, 0, 0}; ok(g.dev->CreateBuffer(&cb, nullptr, &g.cb), "constants");
		D2D1_FACTORY_OPTIONS fo{}; ok(D2D1CreateFactory(D2D1_FACTORY_TYPE_MULTI_THREADED, __uuidof(ID2D1Factory1), &fo, (void**)g.d2f.GetAddressOf()), "Direct2D"); ok(g.d2f->CreateDevice(dx.Get(), &g.d2dev), "Direct2D"); ok(g.d2dev->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE, &g.d2), "Direct2D");
		ok(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory5), (IUnknown**)g.dw.GetAddressOf()), "DirectWrite"); g.dw.As(&g.dw6);
		if (font && *font) { ComPtr<IDWriteFontSetBuilder1> sb; ComPtr<IDWriteFontFile> ff; ComPtr<IDWriteFontSet> set; if (SUCCEEDED(g.dw->CreateFontSetBuilder(&sb)) && SUCCEEDED(g.dw->CreateFontFileReference(font, nullptr, &ff)) && SUCCEEDED(sb->AddFontFile(ff.Get())) && SUCCEEDED(sb->CreateFontSet(&set))) g.dw->CreateFontCollectionFromFontSet(set.Get(), &g.fonts); }
		return g.warp ? 2 : 1;
	}, 0);
}
API int sas_card(wchar_t* out, int n) { wcsncpy_s(out, n, g.card.c_str(), _TRUNCATE); return g.warp ? 1 : 0; }
API int sas_lost() { return g.dev && FAILED(g.dev->GetDeviceRemovedReason()); }

/// Stills: png, jpg, gif, bmp, tif, webp and whatever else Windows can read. Straight alpha.
API Tex* img_open(const wchar_t* path) {
	return guard([&]() -> Tex* {
		CoInitializeEx(nullptr, COINIT_MULTITHREADED); ComPtr<IWICImagingFactory> f; ok(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&f)), "WIC");
		ComPtr<IWICBitmapDecoder> d; ok(f->CreateDecoderFromFilename(path, nullptr, GENERIC_READ, WICDecodeMetadataCacheOnDemand, &d), "cannot read the picture"); ComPtr<IWICBitmapFrameDecode> fr; ok(d->GetFrame(0, &fr), "cannot read the picture"); ComPtr<IWICBitmapSource> src = fr;
		ComPtr<IWICMetadataQueryReader> mq; if (SUCCEEDED(fr->GetMetadataQueryReader(&mq))) { // photos carry their turn as a note
			PROPVARIANT v; PropVariantInit(&v); if (SUCCEEDED(mq->GetMetadataByName(L"/app1/ifd/{ushort=274}", &v)) && v.vt == VT_UI2) { static const int T[9] = {0, 0, 8, 2, 16, 8 | 1, 1, 8 | 3, 3}; int o = v.uiVal <= 8 ? T[v.uiVal] : 0; if (o) { ComPtr<IWICBitmapFlipRotator> r; if (SUCCEEDED(f->CreateBitmapFlipRotator(&r)) && SUCCEEDED(r->Initialize(src.Get(), (WICBitmapTransformOptions)o))) src = r; } } PropVariantClear(&v);
		}
		ComPtr<IWICFormatConverter> c; ok(f->CreateFormatConverter(&c), "WIC"); ok(c->Initialize(src.Get(), GUID_WICPixelFormat32bppBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom), "cannot convert the picture"); src = c;
		UINT w, h; ok(src->GetSize(&w, &h), "picture size"); if (!w || !h) throw std::runtime_error("empty picture"); if (std::max(w, h) > 16384) { double k = 16384.0 / std::max(w, h); ComPtr<IWICBitmapScaler> s; ok(f->CreateBitmapScaler(&s), "WIC"); w = std::max(1u, (UINT)(w * k)); h = std::max(1u, (UINT)(h * k)); ok(s->Initialize(src.Get(), w, h, WICBitmapInterpolationModeFant), "scale"); src = s; }
		std::vector<BYTE> px((size_t)w * h * 4); ok(src->CopyPixels(nullptr, w * 4, (UINT)px.size(), px.data()), "cannot read the picture");
		Hold l(g.lock); Tex* t = newTex(w, h, true); g.ctx->UpdateSubresource(t->t.Get(), 0, nullptr, px.data(), w * 4, 0); g.ctx->GenerateMips(t->srv.Get()); return t;
	}, (Tex*)nullptr);
}
