// Loads LotusSound.Engine.dll in this process (never in the Windows audio engine), drives it like the audio engine does,
// and checks the sound that comes out. Settings are read from %ProgramData%, which this test points to its own folder.
// Usage: EngineTest.exe <path to LotusSound.Engine.dll> <scratch folder>
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <objbase.h>
#include <mmreg.h>
#include <ks.h>
#include <ksmedia.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>
#include <cmath>
#include <cstdio>
#include <vector>
#include <string>

static const CLSID CLSID_Engine = { 0x6f3a5c1e, 0x6b0d, 0x4c4b, { 0x9c, 0x2e, 0x5a, 0x1f, 0x0e, 0x7d, 0x3b, 0x21 } };
static int failures = 0;
static void Check(bool ok, const char* what, double value)
{
    std::printf("%s %-58s %.4f\n", ok ? "[OK]  " : "[FAIL]", what, value);
    if (!ok) failures++;
}

// Minimal IAudioMediaType (the SDK helper needs ATL); the engine only reads the uncompressed format.
class MediaType final : public IAudioMediaType
{
public:
    MediaType(const GUID& sub, UINT32 ch, UINT32 bytes, float rate) { f.guidFormatType = sub; f.dwSamplesPerFrame = ch; f.dwBytesPerSampleContainer = bytes; f.dwValidBitsPerSample = bytes * 8; f.fFramesPerSecond = rate; f.dwChannelMask = KSAUDIO_SPEAKER_STEREO; }
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override { if (riid == __uuidof(IUnknown) || riid == __uuidof(IAudioMediaType)) { *ppv = this; AddRef(); return S_OK; } *ppv = nullptr; return E_NOINTERFACE; }
    STDMETHODIMP_(ULONG) AddRef() override { return ++refs; }
    STDMETHODIMP_(ULONG) Release() override { const ULONG r = --refs; if (!r) delete this; return r; }
    STDMETHODIMP IsCompressedFormat(BOOL* c) override { *c = FALSE; return S_OK; }
    STDMETHODIMP IsEqual(IAudioMediaType*, DWORD*) override { return E_NOTIMPL; }
    STDMETHODIMP_(const WAVEFORMATEX*) GetAudioFormat() override { return nullptr; }
    STDMETHODIMP GetUncompressedAudioFormat(UNCOMPRESSEDAUDIOFORMAT* out) override { *out = f; return S_OK; }
private:
    UNCOMPRESSEDAUDIOFORMAT f{};
    ULONG refs = 1;
};

// Stands for the audio engine, which creates effects aggregated.
class Outer final : public IUnknown
{
public:
    IUnknown* inner = nullptr; ULONG refs = 1;
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override { if (riid == __uuidof(IUnknown)) { *ppv = this; AddRef(); return S_OK; } return inner->QueryInterface(riid, ppv); }
    STDMETHODIMP_(ULONG) AddRef() override { return ++refs; }
    STDMETHODIMP_(ULONG) Release() override { return --refs; }
};

static std::wstring settingsFolder;
static void WriteSettings(const char* text)
{
    std::wstring path = settingsFolder + L"\\default.txt";
    if (!text) { DeleteFileW(path.c_str()); return; }
    FILE* f = nullptr;
    _wfopen_s(&f, path.c_str(), L"wb");
    std::fputs(text, f);
    std::fclose(f);
}

struct Rig
{
    IAudioProcessingObject* apo = nullptr;
    IAudioProcessingObjectRT* rt = nullptr;
    IAudioProcessingObjectConfiguration* cfg = nullptr;
    IAudioMediaType* type = nullptr;
};

// Sine on the left (1 kHz, amplitude 0.25), silence on the right; returns RMS of the last half of each channel.
static void Run(Rig& r, double freq, double& rmsL, double& rmsR, double* microsPerBlock = nullptr)
{
    const UINT32 frames = 480, blocks = 200, ch = 2;
    std::vector<float> in(frames * ch), out(frames * ch);
    APO_CONNECTION_PROPERTY pin{}, pout{};
    pin.pBuffer = reinterpret_cast<UINT_PTR>(in.data()); pin.u32BufferFlags = BUFFER_VALID; pin.u32Signature = APO_CONNECTION_PROPERTY_SIGNATURE;
    pout.pBuffer = reinterpret_cast<UINT_PTR>(out.data()); pout.u32Signature = APO_CONNECTION_PROPERTY_SIGNATURE;
    APO_CONNECTION_PROPERTY* pins[1] = { &pin };
    APO_CONNECTION_PROPERTY* pouts[1] = { &pout };
    double sl = 0, sr = 0; int n = 0; UINT64 t = 0;
    LARGE_INTEGER q0, q1, fq; QueryPerformanceFrequency(&fq);
    for (UINT32 b = 0; b < blocks; b++)
    {
        for (UINT32 i = 0; i < frames; i++)
        {
            const double ph = 2 * 3.141592653589793 * freq * (b * frames + i) / 48000.0;
            in[i * 2] = static_cast<float>(0.25 * std::sin(ph)); in[i * 2 + 1] = 0;
        }
        pin.u32ValidFrameCount = frames;
        QueryPerformanceCounter(&q0);
        r.rt->APOProcess(1, pins, 1, pouts);
        QueryPerformanceCounter(&q1);
        t += q1.QuadPart - q0.QuadPart;
        if (b >= blocks / 2)
            for (UINT32 i = 0; i < frames; i++) { sl += out[i * 2] * out[i * 2]; sr += out[i * 2 + 1] * out[i * 2 + 1]; n++; }
    }
    rmsL = std::sqrt(sl / n); rmsR = std::sqrt(sr / n);
    if (microsPerBlock) *microsPerBlock = 1e6 * t / fq.QuadPart / blocks;
}

int wmain(int argc, wchar_t** argv)
{
    if (argc < 3) { std::puts("usage: EngineTest <dll> <folder>"); return 2; }
    std::wstring root = argv[2];
    SetEnvironmentVariableW(L"ProgramData", root.c_str());
    settingsFolder = root + L"\\LotusSound\\engine";
    CreateDirectoryW((root + L"\\LotusSound").c_str(), nullptr);
    CreateDirectoryW(settingsFolder.c_str(), nullptr);
    WriteSettings(nullptr);
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);

    HMODULE dll = LoadLibraryW(argv[1]);
    if (!dll) { std::puts("[FAIL] could not load the engine"); return 1; }
    auto getClass = reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(dll, "DllGetClassObject"));
    IClassFactory* factory = nullptr;
    Check(getClass && SUCCEEDED(getClass(CLSID_Engine, __uuidof(IClassFactory), reinterpret_cast<void**>(&factory))), "class factory", 0);
    {
        Outer o;
        Check(SUCCEEDED(factory->CreateInstance(&o, __uuidof(IUnknown), reinterpret_cast<void**>(&o.inner))), "created aggregated (as the audio engine does)", 0);
        IAudioProcessingObject* a = nullptr;
        Check(SUCCEEDED(o.QueryInterface(__uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&a))) && a, "aggregated: effect interface reachable", 0);
        const ULONG before = o.refs; a->AddRef(); a->Release();
        IUnknown* back = nullptr; a->QueryInterface(__uuidof(IUnknown), reinterpret_cast<void**>(&back));
        Check(back == &o && o.refs == before + 1, "aggregated: identity and references go to the outer object", o.refs);
        back->Release(); a->Release();
        IAudioProcessingObject* refused = nullptr;
        Check(factory->CreateInstance(&o, __uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&refused)) == CLASS_E_NOAGGREGATION, "aggregated: refuses anything but IUnknown", 0);
        Check(o.inner->Release() == 0, "aggregated: inner object freed", 0);
    }
    Rig r;
    Check(SUCCEEDED(factory->CreateInstance(nullptr, __uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&r.apo))), "create engine", 0);
    r.apo->QueryInterface(__uuidof(IAudioProcessingObjectRT), reinterpret_cast<void**>(&r.rt));
    r.apo->QueryInterface(__uuidof(IAudioProcessingObjectConfiguration), reinterpret_cast<void**>(&r.cfg));
    Check(r.rt && r.cfg, "real-time and configuration interfaces", 0);
    Check(SUCCEEDED(r.apo->Initialize(0, nullptr)), "initialize", 0);

    r.type = new MediaType(KSDATAFORMAT_SUBTYPE_IEEE_FLOAT, 2, 4, 48000);
    IAudioMediaType* supported = nullptr;
    Check(r.apo->IsInputFormatSupported(nullptr, r.type, &supported) == S_OK, "accepts float stereo", 0);
    if (supported) supported->Release();

    IAudioMediaType* pcmType = new MediaType(KSDATAFORMAT_SUBTYPE_PCM, 2, 2, 48000);
    supported = nullptr;
    Check(r.apo->IsInputFormatSupported(nullptr, pcmType, &supported) != S_OK, "refuses 16-bit PCM", 0);

    APO_CONNECTION_DESCRIPTOR din{ APO_CONNECTION_BUFFER_TYPE_EXTERNAL, 0, 480, r.type, APO_CONNECTION_DESCRIPTOR_SIGNATURE };
    APO_CONNECTION_DESCRIPTOR dout = din;
    APO_CONNECTION_DESCRIPTOR* dins[1] = { &din };
    APO_CONNECTION_DESCRIPTOR* douts[1] = { &dout };
    Check(SUCCEEDED(r.cfg->LockForProcess(1, dins, 1, douts)), "lock for process", 0);

    double l, rr, us;
    Run(r, 1000, l, rr, &us);
    Check(std::fabs(l - 0.25 / std::sqrt(2.0)) < 1e-4 && rr < 1e-6, "no settings file: sound passes untouched (left RMS)", l);

    auto reload = [&](const char* text) { WriteSettings(text); Sleep(600); };
    reload("band PK 1000 6 1\n");
    Run(r, 1000, l, rr);
    Check(std::fabs(20 * std::log10(l / (0.25 / std::sqrt(2.0))) - 6) < 0.1, "+6 dB peak at 1 kHz gives +6 dB (dB measured)", 20 * std::log10(l / (0.25 / std::sqrt(2.0))));
    Run(r, 100, l, rr);
    Check(std::fabs(20 * std::log10(l / (0.25 / std::sqrt(2.0)))) < 0.3, "same band leaves 100 Hz almost alone (dB)", 20 * std::log10(l / (0.25 / std::sqrt(2.0))));

    reload("preamp -6\n");
    Run(r, 1000, l, rr);
    Check(std::fabs(20 * std::log10(l / (0.25 / std::sqrt(2.0))) + 6) < 0.05, "preamp -6 dB (dB measured)", 20 * std::log10(l / (0.25 / std::sqrt(2.0))));

    reload("swap 1\n");
    Run(r, 1000, l, rr);
    Check(l < 1e-6 && std::fabs(rr - 0.25 / std::sqrt(2.0)) < 1e-4, "swap: left sound comes out on the right", rr);

    reload("mono 1\n");
    Run(r, 1000, l, rr);
    Check(std::fabs(l - rr) < 1e-6 && std::fabs(l - 0.125 / std::sqrt(2.0)) < 1e-4, "mono: both sides equal, half each", l);

    reload("gain 0 -60\nmono 1\n");
    Run(r, 1000, l, rr);
    Check(rr < l * 0.0011, "balance: right at -60 dB", 20 * std::log10(rr / l));

    reload("bypass 1\nband PK 1000 12 1\n");
    Run(r, 1000, l, rr);
    Check(std::fabs(l - 0.25 / std::sqrt(2.0)) < 1e-4, "bypass: untouched even with a band", l);

    reload("band PK 1000 nonsense\nfoo bar\npreamp 999\n");
    Run(r, 1000, l, rr);
    Check(std::fabs(20 * std::log10(l / (0.25 / std::sqrt(2.0))) - 12) < 0.05, "bad lines ignored, preamp capped at +12 dB", 20 * std::log10(l / (0.25 / std::sqrt(2.0))));

    reload("band PK 31 3 1\nband PK 62 3 1\nband PK 125 3 1\nband PK 250 3 1\nband PK 500 3 1\nband PK 1000 3 1\nband PK 2000 3 1\nband PK 4000 3 1\nband PK 8000 3 1\nband PK 16000 3 1\nband LS 100 2 0.7\nband HS 8000 2 0.7\nband HP 20 0 0.7\nband LP 20000 0 0.7\nband PK 3000 -2 2\nband PK 6000 -2 2\n");
    Run(r, 1000, l, rr, &us);
    Check(us < 100, "16 bands: microseconds per 10 ms block (limit 100)", us);

    WriteSettings(nullptr); Sleep(2500);
    std::wstring status = settingsFolder + L"\\status-default.txt";
    FILE* f = nullptr; _wfopen_s(&f, status.c_str(), L"r");
    char text[512] = {}; if (f) { std::fread(text, 1, sizeof(text) - 1, f); std::fclose(f); }
    Check(std::strstr(text, "frames ") && std::strstr(text, "rate 48000") && std::strstr(text, "channels 2"), "status file reports frames, rate and channels", 0);

    r.cfg->UnlockForProcess();
    r.type->Release(); pcmType->Release(); r.cfg->Release(); r.rt->Release(); r.apo->Release(); factory->Release();
    std::printf("%s\n", failures ? "FAILED" : "ALL OK");
    return failures ? 1 : 0;
}
