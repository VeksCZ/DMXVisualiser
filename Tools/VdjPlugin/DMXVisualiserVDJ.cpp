// DMX Visualiser – přijímač obrazu pro VirtualDJ 8 (64 bit)
//
// Vizualizace pro VirtualDJ, která ukazuje obraz posílaný DMX Visualiserem přes Spout.
// Napsáno od nuly, bez Spout SDK: čte jen veřejný formát sdílené paměti Spoutu
// (jméno vysílače -> SharedTextureInfo) a sdílenou texturu DirectX 11.
//
// Proč vlastní a ne SpoutReceiver:
//  - nepotřebuje SpoutPanel ani nic instalovat, zná jméno vysílače "DMX Visualiser",
//  - na pořadí spouštění nezáleží: dokud vizualizér nevysílá, nic nekreslí
//    a vysílač hledá jednou za půl vteřiny,
//  - ve vykreslovacím vlákně VirtualDJ nikdy nečeká: zámek textury zkouší bez čekání
//    a kopíruje jen nové snímky, jinak nechá předchozí.
//
// Sestavení: build.cmd (MSVC x64). Výsledek se kopíruje do
// Assets/StreamingAssets/VirtualDJ, odkud ho vizualizér umí nainstalovat.

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <stdint.h>
#include <string.h>
#include <stdio.h>
#include <wchar.h>
#include <tlhelp32.h>

#define NODLLEXPORT   // export řeší linker (/EXPORT), deklarace v combaseapi.h by kolidovala
#include "sdk/vdjVideo8.h"

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "d3dcompiler.lib")

static const char* kSenderName = "DMX Visualiser";
static const ULONGLONG kSearchMs = 500;   // jak často hledat vysílač, když není připojený
static const ULONGLONG kCheckMs = 1000;   // jak často ověřit, že vysílač pořád existuje
static const ULONGLONG kStaleMs = 3000;   // bez nového snímku tak dlouho = vysílač skončil (i po pádu)

// Značka „VirtualDJ obraz právě ukazuje“: čas posledního vykreslení (GetTickCount64).
// Vizualizér v režimu „jen posílat obraz“ podle ní kreslí, jen když se někdo dívá.
static const char* kWatchName = "DMX Visualiser VDJ watch";

// Formát sdílené paměti vysílače (Spout 2.007, SpoutSenderNames.h)
struct SharedTextureInfo {
	uint32_t shareHandle;
	uint32_t width;
	uint32_t height;
	uint32_t format;
	uint32_t usage;
	uint8_t  description[256];
	uint32_t partnerId;
};

// Vrchol tak, jak ho čeká vertex shader VirtualDJ (DX11): pozice v pixelech, barva float4, UV
struct QuadVertex {
	float x, y, z;
	float r, g, b, a;
	float u, v;
};

static const char* kPixelShader =
	"Texture2D tex : register(t0);\n"
	"SamplerState smp : register(s0);\n"
	"float4 main(float4 pos : SV_Position, float4 col : COLOR, float2 uv : TEXCOORD) : SV_TARGET0\n"
	"{ float4 c = tex.Sample(smp, uv); c.a = 1.0; return c; }\n";

template <class T> static void SafeRelease(T** p) { if (*p) { (*p)->Release(); *p = nullptr; } }

class DmxVisualiserReceiver : public IVdjPluginVideoFx8
{
public:
	HRESULT VDJ_API OnLoad() override { return S_OK; }

	HRESULT VDJ_API OnGetPluginInfo(TVdjPluginInfo8* info) override
	{
		info->PluginName = "DMX Visualiser";
		info->Author = "VeksCZ";
		info->Description = "Obraz z DMX Visualiseru (Spout). Pripoji se sam, jakmile vizualizer bezi.";
		info->Version = "1.4";
		info->Bitmap = NULL;
		info->Flags = VDJFLAG_VIDEO_OVERLAY | VDJFLAG_VIDEO_OUTPUTRESOLUTION;
		return S_OK;
	}

	HRESULT VDJ_API OnStart() override
	{
		if (!ctx) InitDevice();
		// Vizualizér neběží? Spustit ho (minimalizovaný, posílá obraz) – cestu zapsal jeho instalátor
		if (!VisualiserRunning()) LaunchVisualiser();
		return S_OK;
	}
	HRESULT VDJ_API OnStop() override { Disconnect(); return S_OK; }
	HRESULT VDJ_API OnDeviceInit() override { return InitDevice(); }
	HRESULT VDJ_API OnDeviceClose() override { ReleaseAll(); return S_OK; }
	ULONG VDJ_API Release() override
	{
		ReleaseAll();
		if (watch) { UnmapViewOfFile((void*)watch); watch = nullptr; }
		if (watchMap) { CloseHandle(watchMap); watchMap = NULL; }
		delete this;
		return 0;
	}

	HRESULT VDJ_API OnDraw() override
	{
		MarkWatching();
		if (!ctx && InitDevice() != S_OK) return S_OK;
		if (!Update()) return S_OK;   // žádný obraz: necháme, co VirtualDJ už nakreslil

		if (!FillQuad()) return S_OK;
		UINT stride = sizeof(QuadVertex), offset = 0;
		ctx->PSSetShader(ps, nullptr, 0);
		ctx->PSSetShaderResources(0, 1, &srv);
		ctx->IASetVertexBuffers(0, 1, &vb, &stride, &offset);
		ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
		ctx->Draw(6, 0);
		return S_OK;
	}

private:
	ID3D11Device* dev = nullptr;            // patří VirtualDJ, neuvolňujeme
	ID3D11DeviceContext* ctx = nullptr;
	ID3D11PixelShader* ps = nullptr;
	ID3D11Buffer* vb = nullptr;

	// připojení k vysílači
	HANDLE infoMap = NULL;
	const SharedTextureInfo* info = nullptr;
	HANDLE accessMutex = NULL;
	HANDLE frameSemaphore = NULL;
	ID3D11Texture2D* shared = nullptr;      // textura vysílače
	ID3D11Texture2D* local = nullptr;       // naše kopie, ze které kreslíme
	ID3D11ShaderResourceView* srv = nullptr;
	uint32_t curHandle = 0, curW = 0, curH = 0, curFormat = 0;
	long lastFrame = -1;
	bool haveFrame = false;
	ULONGLONG nextSearch = 0, nextCheck = 0, lastNewFrame = 0, lastDraw = 0;
	HANDLE watchMap = NULL;
	volatile ULONGLONG* watch = nullptr;

	static bool VisualiserRunning()
	{
		HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
		if (snap == INVALID_HANDLE_VALUE) return false;
		PROCESSENTRY32W pe = { sizeof(pe) };
		bool found = false;
		for (BOOL ok = Process32FirstW(snap, &pe); ok; ok = Process32NextW(snap, &pe))
			if (_wcsicmp(pe.szExeFile, L"DMXVisualiser.exe") == 0) { found = true; break; }
		CloseHandle(snap);
		return found;
	}

	// Cesta k vizualizéru je v souboru DMXVisualiserVDJ.path vedle této knihovny (UTF-8, zapisuje VdjInstaller)
	static void LaunchVisualiser()
	{
		static ULONGLONG lastLaunch = 0;
		ULONGLONG now = GetTickCount64();
		if (lastLaunch && now - lastLaunch < 20000) return;   // nespouštět opakovaně, než naběhne

		HMODULE self = NULL;
		GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
			(LPCWSTR)&LaunchVisualiser, &self);
		wchar_t pathFile[MAX_PATH];
		DWORD n = GetModuleFileNameW(self, pathFile, MAX_PATH);
		if (!n || n >= MAX_PATH) return;
		wchar_t* dot = wcsrchr(pathFile, L'.');
		if (!dot) return;
		wcscpy_s(dot, MAX_PATH - (dot - pathFile), L".path");

		HANDLE f = CreateFileW(pathFile, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
		if (f == INVALID_HANDLE_VALUE) return;
		char buf[2048];
		DWORD got = 0;
		BOOL ok = ReadFile(f, buf, sizeof(buf) - 1, &got, NULL);
		CloseHandle(f);
		if (!ok || !got) return;
		buf[got] = 0;
		char* s = buf;
		if ((unsigned char)s[0] == 0xEF && (unsigned char)s[1] == 0xBB && (unsigned char)s[2] == 0xBF) s += 3;
		for (char* e = s + strlen(s); e > s && (e[-1] == '\r' || e[-1] == '\n' || e[-1] == ' '); ) *--e = 0;

		wchar_t exe[MAX_PATH];
		if (!MultiByteToWideChar(CP_UTF8, 0, s, -1, exe, MAX_PATH)) return;
		if (GetFileAttributesW(exe) == INVALID_FILE_ATTRIBUTES) return;
		wchar_t dir[MAX_PATH];
		wcscpy_s(dir, exe);
		wchar_t* slash = wcsrchr(dir, L'\\');
		if (slash) *slash = 0;
		wchar_t cmd[MAX_PATH + 32];
		swprintf_s(cmd, L"\"%s\" --vdj", exe);

		STARTUPINFOW si = { sizeof(si) };
		si.dwFlags = STARTF_USESHOWWINDOW;
		si.wShowWindow = SW_HIDE;   // okno schované, vizualizér je jen ikona v oznamovací oblasti
		PROCESS_INFORMATION pi = {};
		if (CreateProcessW(exe, cmd, NULL, NULL, FALSE, BELOW_NORMAL_PRIORITY_CLASS, NULL, dir, &si, &pi))
		{
			CloseHandle(pi.hThread);
			CloseHandle(pi.hProcess);
			lastLaunch = now;
		}
	}

	void MarkWatching()
	{
		if (!watch)
		{
			if (!watchMap) watchMap = CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, sizeof(ULONGLONG), kWatchName);
			if (watchMap) watch = (volatile ULONGLONG*)MapViewOfFile(watchMap, FILE_MAP_WRITE, 0, 0, sizeof(ULONGLONG));
			if (!watch) return;
		}
		*watch = GetTickCount64();
	}

	HRESULT InitDevice()
	{
		ReleaseAll();
		if (GetDevice(VdjVideoEngineDirectX11, (void**)&dev) != S_OK || !dev) { dev = nullptr; return E_FAIL; }
		dev->GetImmediateContext(&ctx);
		if (!ctx) return E_FAIL;

		D3D11_BUFFER_DESC bd = {};
		bd.Usage = D3D11_USAGE_DYNAMIC;
		bd.ByteWidth = sizeof(QuadVertex) * 6;
		bd.BindFlags = D3D11_BIND_VERTEX_BUFFER;
		bd.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
		if (FAILED(dev->CreateBuffer(&bd, nullptr, &vb))) return E_FAIL;

		ID3DBlob* code = nullptr;
		ID3DBlob* err = nullptr;
		HRESULT hr = D3DCompile(kPixelShader, strlen(kPixelShader), "dmxvis", nullptr, nullptr,
			"main", "ps_4_0", D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, &err);
		SafeRelease(&err);
		if (FAILED(hr) || !code) return E_FAIL;
		hr = dev->CreatePixelShader(code->GetBufferPointer(), code->GetBufferSize(), nullptr, &ps);
		code->Release();
		return SUCCEEDED(hr) ? S_OK : E_FAIL;
	}

	void ReleaseAll()
	{
		Disconnect();
		SafeRelease(&vb);
		SafeRelease(&ps);
		SafeRelease(&ctx);
		dev = nullptr;
	}

	void Disconnect()
	{
		SafeRelease(&srv);
		SafeRelease(&local);
		SafeRelease(&shared);
		if (info) { UnmapViewOfFile(info); info = nullptr; }
		if (infoMap) { CloseHandle(infoMap); infoMap = NULL; }
		if (accessMutex) { CloseHandle(accessMutex); accessMutex = NULL; }
		if (frameSemaphore) { CloseHandle(frameSemaphore); frameSemaphore = NULL; }
		curHandle = curW = curH = curFormat = 0;
		lastFrame = -1;
		haveFrame = false;
	}

	// Je vysílač v seznamu Spoutu? Při běžném ukončení se z něj odhlásí.
	// (Jeho vlastní sdílená paměť se tu ověřit nedá: drží ji naživu i náš otevřený handle.)
	static bool SenderListed()
	{
		HANDLE h = OpenFileMappingA(FILE_MAP_READ, FALSE, "SpoutSenderNames");
		if (!h) return false;
		bool found = false;
		const char* p = (const char*)MapViewOfFile(h, FILE_MAP_READ, 0, 0, 0);
		if (p)
		{
			MEMORY_BASIC_INFORMATION mbi = {};
			VirtualQuery(p, &mbi, sizeof(mbi));
			size_t n = mbi.RegionSize / 256;
			for (size_t i = 0; i < n && p[i * 256]; i++)
				if (strncmp(p + i * 256, kSenderName, 256) == 0) { found = true; break; }
			UnmapViewOfFile(p);
		}
		CloseHandle(h);
		return found;
	}

	bool Connect()
	{
		infoMap = OpenFileMappingA(FILE_MAP_READ, FALSE, kSenderName);
		if (!infoMap) return false;
		info = (const SharedTextureInfo*)MapViewOfFile(infoMap, FILE_MAP_READ, 0, 0, sizeof(SharedTextureInfo));
		if (!info) { Disconnect(); return false; }

		char name[300];
		sprintf_s(name, sizeof(name), "%s_SpoutAccessMutex", kSenderName);
		accessMutex = OpenMutexA(SYNCHRONIZE | MUTEX_MODIFY_STATE, FALSE, name);
		sprintf_s(name, sizeof(name), "%s_Count_Semaphore", kSenderName);
		frameSemaphore = OpenSemaphoreA(SYNCHRONIZE | SEMAPHORE_MODIFY_STATE, FALSE, name);
		return true;
	}

	// Připraví texturu vysílače a lokální kopii; při změně velikosti nebo handle je založí znovu.
	bool PrepareTextures()
	{
		const uint32_t h = info->shareHandle, w = info->width, hgt = info->height, fmt = info->format;
		if (!h || !w || !hgt) return false;
		if (shared && h == curHandle && w == curW && hgt == curH && fmt == curFormat) return true;

		SafeRelease(&srv);
		SafeRelease(&local);
		SafeRelease(&shared);
		haveFrame = false;

		if (FAILED(dev->OpenSharedResource((HANDLE)(uintptr_t)h, __uuidof(ID3D11Texture2D), (void**)&shared)) || !shared)
			return false;

		D3D11_TEXTURE2D_DESC sd;
		shared->GetDesc(&sd);
		D3D11_TEXTURE2D_DESC d = {};
		d.Width = sd.Width;
		d.Height = sd.Height;
		d.MipLevels = 1;
		d.ArraySize = 1;
		d.Format = sd.Format;
		d.SampleDesc.Count = 1;
		d.Usage = D3D11_USAGE_DEFAULT;
		d.BindFlags = D3D11_BIND_SHADER_RESOURCE;
		if (FAILED(dev->CreateTexture2D(&d, nullptr, &local))) { SafeRelease(&shared); return false; }
		if (FAILED(dev->CreateShaderResourceView(local, nullptr, &srv))) { SafeRelease(&local); SafeRelease(&shared); return false; }

		curHandle = h; curW = sd.Width; curH = sd.Height; curFormat = fmt;
		return true;
	}

	// Nový snímek? Semafor vysílače roste s každým odeslaným snímkem.
	bool IsNewFrame()
	{
		if (!frameSemaphore) return true;
		if (WaitForSingleObject(frameSemaphore, 0) != WAIT_OBJECT_0) return !haveFrame;
		long prev = 0;
		ReleaseSemaphore(frameSemaphore, 1, &prev);
		long count = prev + 1;
		if (count == lastFrame && haveFrame) return false;
		lastFrame = count;
		return true;
	}

	bool Update()
	{
		ULONGLONG now = GetTickCount64();
		// Po přestávce v kreslení (video ve VirtualDJ bylo vypnuté) vizualizér také nekreslil, nepočítat to jako pád
		if (now - lastDraw > 1000) lastNewFrame = now;
		lastDraw = now;
		if (!info)
		{
			if (now < nextSearch) return false;
			nextSearch = now + kSearchMs;
			if (!Connect()) return false;
			nextCheck = now + kCheckMs;
			lastNewFrame = now;
		}
		else if (now >= nextCheck)
		{
			nextCheck = now + kCheckMs;
			// Mapování drží paměť naživu i po zavření vysílače, proto ověřit jménem
			bool stale = frameSemaphore && now - lastNewFrame > kStaleMs;
			if (stale || !SenderListed()) { Disconnect(); nextSearch = now + kSearchMs; return false; }
		}

		if (!PrepareTextures()) return false;

		if (IsNewFrame())
		{
			lastNewFrame = now;
			// Bez čekání: když vysílač zrovna píše, vezmeme snímek příště
			DWORD w = accessMutex ? WaitForSingleObject(accessMutex, 0) : WAIT_OBJECT_0;
			if (w == WAIT_OBJECT_0 || w == WAIT_ABANDONED)
			{
				ctx->CopyResource(local, shared);
				haveFrame = true;
				if (accessMutex) ReleaseMutex(accessMutex);
			}
			else lastFrame = -1;   // zkusit znovu v dalším snímku
		}
		return haveFrame;
	}

	// Obraz vepsaný do výstupu se zachovaným poměrem stran
	bool FillQuad()
	{
		if (width <= 0 || height <= 0 || !curW || !curH) return false;
		float W = (float)width, H = (float)height;
		float sa = (float)curW / (float)curH, oa = W / H;
		float qw = W, qh = H;
		if (sa > oa) qh = W / sa; else qw = H * sa;
		float x0 = (W - qw) * 0.5f, y0 = (H - qh) * 0.5f, x1 = x0 + qw, y1 = y0 + qh;

		D3D11_MAPPED_SUBRESOURCE ms;
		if (FAILED(ctx->Map(vb, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) return false;
		QuadVertex* v = (QuadVertex*)ms.pData;
		const QuadVertex q[6] = {
			{ x0, y0, 0, 1, 1, 1, 1, 0, 0 }, { x1, y0, 0, 1, 1, 1, 1, 1, 0 }, { x1, y1, 0, 1, 1, 1, 1, 1, 1 },
			{ x0, y0, 0, 1, 1, 1, 1, 0, 0 }, { x1, y1, 0, 1, 1, 1, 1, 1, 1 }, { x0, y1, 0, 1, 1, 1, 1, 0, 1 },
		};
		memcpy(v, q, sizeof(q));
		ctx->Unmap(vb, 0);
		return true;
	}
};

extern "C" HRESULT __stdcall DllGetClassObject(const GUID& rclsid, const GUID& riid, void** ppObject)
{
	if (memcmp(&rclsid, &CLSID_VdjPlugin8, sizeof(GUID)) != 0) return CLASS_E_CLASSNOTAVAILABLE;
	if (memcmp(&riid, &IID_IVdjPluginVideoFx8, sizeof(GUID)) != 0) return CLASS_E_CLASSNOTAVAILABLE;
	*ppObject = new DmxVisualiserReceiver();
	return NO_ERROR;
}

BOOL APIENTRY DllMain(HMODULE, DWORD, LPVOID) { return TRUE; }
