// Shared pieces of the engine: one Direct3D 11 device, one lock around its immediate context, pictures as reference-counted textures.
#pragma once
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11_4.h>
#include <dxgi1_2.h>
#include <d3dcompiler.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <mferror.h>
#include <codecapi.h>
#include <wincodec.h>
#include <d2d1_3.h>
#include <d2d1effects.h>
#include <dwrite_3.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <avrt.h>
#include <wrl/client.h>
#include <atomic>
#include <algorithm>
#include <cmath>
#include <deque>
#include <mutex>
#include <stdexcept>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>
using Microsoft::WRL::ComPtr;
#define API extern "C" __declspec(dllexport)

struct Fail : std::runtime_error { HRESULT hr; Fail(HRESULT h, const char* w) : std::runtime_error(w), hr(h) {} };
inline void ok(HRESULT hr, const char* what) { if (FAILED(hr)) throw Fail(hr, what); }
void remember(const char* what, HRESULT hr);
/// Every exported call goes through this: no exception ever crosses into the program.
template <class F, class R> R guard(F f, R bad) { try { return f(); } catch (const Fail& e) { remember(e.what(), e.hr); } catch (const std::exception& e) { remember(e.what(), E_FAIL); } catch (...) { remember("unknown", E_FAIL); } return bad; }

struct Tex {
	ComPtr<ID3D11Texture2D> t; ComPtr<ID3D11ShaderResourceView> srv; ComPtr<ID3D11RenderTargetView> rtv; ComPtr<ID2D1Bitmap1> d2d;
	int w = 0, h = 0; bool mips = false; std::atomic<int> refs{1};
};
struct Gpu {
	ComPtr<ID3D11Device> dev; ComPtr<ID3D11DeviceContext> ctx; ComPtr<IMFDXGIDeviceManager> mgr;
	ComPtr<ID2D1Factory1> d2f; ComPtr<ID2D1Device> d2dev; ComPtr<ID2D1DeviceContext> d2; ComPtr<IDWriteFactory5> dw; ComPtr<IDWriteFactory6> dw6; ComPtr<IDWriteFontCollection1> fonts;
	ComPtr<ID3D11VertexShader> vs; ComPtr<ID3D11SamplerState> linear, tri; ComPtr<ID3D11Buffer> cb;
	std::unordered_map<std::string, ComPtr<ID3D11PixelShader>> ps;
	std::recursive_mutex lock; bool warp = false; std::wstring card;
};
extern Gpu g;
using Hold = std::lock_guard<std::recursive_mutex>;
Tex* newTex(int w, int h, bool mips = false);
void release(Tex*);
/// One full-screen pass. `cb` is 8 float4.
void pass(const char* shader, ID3D11RenderTargetView* target, int w, int h, std::initializer_list<ID3D11ShaderResourceView*> in, const float* cb, int floats, bool trilinear = false);
