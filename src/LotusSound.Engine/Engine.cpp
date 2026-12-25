// Lotus Sound engine: an endpoint effect APO (Audio Processing Object) written for Lotus Sound.
// It joins the endpoint's own effect chain (the driver's effects keep running), and applies, per output device:
// preamp, up to 16 biquad filters (RBJ cookbook), left/right gain (balance), mono and channel swap.
//
// Real-time rules: APOProcess never allocates, locks, reads files or logs. A worker thread reads the device's settings file
// (written by the Lotus Sound app), computes the coefficients and publishes them through an atomic index (triple buffer).
// The same worker writes a small status file (frames processed, format) so the app can show OK only with proof.
//
// Settings: %ProgramData%\LotusSound\engine\<device>.txt, one command per line:
//   preamp <dB> | gain <left dB> <right dB> | mono 0/1 | swap 0/1 | bypass 0/1 | band <PK|LS|HS|LP|HP> <Hz> <dB> <Q>
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <objbase.h>
#include <mmreg.h>
#include <ks.h>
#include <ksmedia.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>
#include <mmdeviceapi.h>
#include <propvarutil.h>
#include <cwctype>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <cwchar>
#include <new>
#include <initializer_list>

// {6F3A5C1E-6B0D-4C4B-9C2E-5A1F0E7D3B21}
static const CLSID CLSID_LotusSoundEngine = { 0x6f3a5c1e, 0x6b0d, 0x4c4b, { 0x9c, 0x2e, 0x5a, 0x1f, 0x0e, 0x7d, 0x3b, 0x21 } };
static const wchar_t* ClsidText = L"{6F3A5C1E-6B0D-4C4B-9C2E-5A1F0E7D3B21}";
static const wchar_t* FriendlyName = L"Lotus Sound Engine";

// PKEY_AudioEndpoint_GUID
static const PROPERTYKEY EndpointGuidKey = { { 0x1da5d803, 0xd492, 0x4edd, { 0x8c, 0x23, 0xe0, 0xc0, 0xff, 0xee, 0x7f, 0x0e } }, 4 };
static HMODULE g_module = nullptr;
static std::atomic<long> g_objects{ 0 }, g_locks{ 0 };

namespace
{
    constexpr int MaxBands = 16, MaxChannels = 8;

    struct Biquad { double b0 = 1, b1 = 0, b2 = 0, a1 = 0, a2 = 0; };

    struct Params
    {
        float preamp = 1.0f, gainLeft = 1.0f, gainRight = 1.0f;
        bool mono = false, swap = false, bypass = false;
        int bands = 0;
        Biquad band[MaxBands];
        unsigned version = 0;
    };

    double DbToLinear(double db) { return std::pow(10.0, db / 20.0); }

    // RBJ Audio EQ Cookbook; the same formulas the app uses to draw the curve.
    Biquad Design(wchar_t kind, double f, double gainDb, double q, double rate)
    {
        Biquad c;
        if (f <= 0 || f >= rate * 0.49 || q <= 0) return c;
        const double w = 2 * 3.141592653589793 * f / rate, cw = std::cos(w), sw = std::sin(w), alpha = sw / (2 * q);
        const double A = std::pow(10.0, gainDb / 40.0);
        double b0, b1, b2, a0, a1, a2;
        switch (kind)
        {
        case L'L': { const double s = 2 * std::sqrt(A) * alpha;
            b0 = A * ((A + 1) - (A - 1) * cw + s); b1 = 2 * A * ((A - 1) - (A + 1) * cw); b2 = A * ((A + 1) - (A - 1) * cw - s);
            a0 = (A + 1) + (A - 1) * cw + s; a1 = -2 * ((A - 1) + (A + 1) * cw); a2 = (A + 1) + (A - 1) * cw - s; break; }
        case L'H': { const double s = 2 * std::sqrt(A) * alpha;
            b0 = A * ((A + 1) + (A - 1) * cw + s); b1 = -2 * A * ((A - 1) + (A + 1) * cw); b2 = A * ((A + 1) + (A - 1) * cw - s);
            a0 = (A + 1) - (A - 1) * cw + s; a1 = 2 * ((A - 1) - (A + 1) * cw); a2 = (A + 1) - (A - 1) * cw - s; break; }
        case L'l': b0 = (1 - cw) / 2; b1 = 1 - cw; b2 = (1 - cw) / 2; a0 = 1 + alpha; a1 = -2 * cw; a2 = 1 - alpha; break; // low-pass
        case L'h': b0 = (1 + cw) / 2; b1 = -(1 + cw); b2 = (1 + cw) / 2; a0 = 1 + alpha; a1 = -2 * cw; a2 = 1 - alpha; break; // high-pass
        default: b0 = 1 + alpha * A; b1 = -2 * cw; b2 = 1 - alpha * A; a0 = 1 + alpha / A; a1 = -2 * cw; a2 = 1 - alpha / A; break; // peaking
        }
        c.b0 = b0 / a0; c.b1 = b1 / a0; c.b2 = b2 / a0; c.a1 = a1 / a0; c.a2 = a2 / a0;
        return c;
    }

    bool ProgramDataFolder(wchar_t* out, size_t size)
    {
        wchar_t base[MAX_PATH];
        if (!GetEnvironmentVariableW(L"ProgramData", base, MAX_PATH)) wcscpy_s(base, L"C:\\ProgramData");
        return swprintf_s(out, size, L"%s\\LotusSound\\engine", base) > 0;
    }

    // Short trace of setup calls (never from the audio thread), at most 200 lines per process, for diagnosis.
    std::atomic<int> traceLines{ 0 };
    void Trace(const wchar_t* format, ...)
    {
        if (traceLines++ >= 200) return;
        wchar_t folder[MAX_PATH], path[MAX_PATH], text[512];
        if (!ProgramDataFolder(folder, MAX_PATH)) return;
        swprintf_s(path, L"%s\\trace.txt", folder);
        va_list a; va_start(a, format); vswprintf_s(text, format, a); va_end(a);
        SYSTEMTIME t; GetLocalTime(&t);
        wchar_t temp[MAX_PATH], tempPath[MAX_PATH];
        GetTempPathW(MAX_PATH, temp);
        swprintf_s(tempPath, L"%sLotusSoundEngine-trace.txt", temp);
        for (const wchar_t* target : { static_cast<const wchar_t*>(path), static_cast<const wchar_t*>(tempPath), L"C:\\Users\\Public\\LotusSoundEngine-trace.txt" })
        {
            FILE* f = nullptr;
            if (_wfopen_s(&f, target, L"a") != 0 || !f) continue;
            fwprintf(f, L"%02u:%02u:%02u pid %lu %s\n", t.wHour, t.wMinute, t.wSecond, GetCurrentProcessId(), text);
            fclose(f);
        }
    }
}
class Engine final : public IAudioProcessingObject, public IAudioProcessingObjectRT, public IAudioProcessingObjectConfiguration, public IAudioSystemEffects2
{
public:
    // The Windows audio engine creates effects aggregated (it passes its own outer object); then every interface's
    // AddRef/Release/QueryInterface goes to the outer object, and only "inner" owns this object's lifetime.
    explicit Engine(IUnknown* outerUnknown) : outer(outerUnknown ? outerUnknown : &inner) { inner.self = this; ++g_objects; }
    ~Engine()
    {
        StopWorker();
        --g_objects;
    }

    struct Inner final : IUnknown
    {
        Engine* self = nullptr;
        std::atomic<ULONG> refs{ 1 };
        STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override
        {
            if (!ppv) return E_POINTER;
            if (riid == __uuidof(IUnknown)) { *ppv = static_cast<IUnknown*>(this); AddRef(); return S_OK; }
            return self->Interface(riid, ppv);
        }
        STDMETHODIMP_(ULONG) AddRef() override { return ++refs; }
        STDMETHODIMP_(ULONG) Release() override { const ULONG r = --refs; if (!r) delete self; return r; }
    } inner;

    HRESULT Interface(REFIID riid, void** ppv)
    {
        if (riid == __uuidof(IAudioProcessingObject)) *ppv = static_cast<IAudioProcessingObject*>(this);
        else if (riid == __uuidof(IAudioProcessingObjectRT)) *ppv = static_cast<IAudioProcessingObjectRT*>(this);
        else if (riid == __uuidof(IAudioProcessingObjectConfiguration)) *ppv = static_cast<IAudioProcessingObjectConfiguration*>(this);
        else if (riid == __uuidof(IAudioSystemEffects) || riid == __uuidof(IAudioSystemEffects2)) *ppv = static_cast<IAudioSystemEffects2*>(this);
        else
        {
            wchar_t g[64]; StringFromGUID2(riid, g, 64);
            Trace(L"asked for interface %s (not offered)", g);
            *ppv = nullptr; return E_NOINTERFACE;
        }
        outer->AddRef();
        return S_OK;
    }

    // IUnknown of every interface: delegates to the outer object (or to "inner" when not aggregated)
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override { return outer->QueryInterface(riid, ppv); }
    STDMETHODIMP_(ULONG) AddRef() override { return outer->AddRef(); }
    STDMETHODIMP_(ULONG) Release() override { return outer->Release(); }

    // IAudioProcessingObject
    STDMETHODIMP Reset() override { resetState = true; return S_OK; }
    STDMETHODIMP GetLatency(HNSTIME* t) override { if (!t) return E_POINTER; *t = 0; return S_OK; }
    STDMETHODIMP GetRegistrationProperties(APO_REG_PROPERTIES** props) override
    {
        Trace(L"registration properties asked");
        if (!props) return E_POINTER;
        auto* p = static_cast<APO_REG_PROPERTIES*>(CoTaskMemAlloc(sizeof(APO_REG_PROPERTIES)));
        if (!p) return E_OUTOFMEMORY;
        ZeroMemory(p, sizeof(*p));
        p->clsid = CLSID_LotusSoundEngine;
        p->Flags = static_cast<APO_FLAG>(APO_FLAG_FRAMESPERSECOND_MUST_MATCH | APO_FLAG_BITSPERSAMPLE_MUST_MATCH | APO_FLAG_INPLACE);
        wcscpy_s(p->szFriendlyName, FriendlyName);
        wcscpy_s(p->szCopyrightInfo, L"Lotus Sound (MIT)");
        p->u32MajorVersion = 1; p->u32MinorVersion = 0;
        p->u32MinInputConnections = 1; p->u32MaxInputConnections = 1; p->u32MinOutputConnections = 1; p->u32MaxOutputConnections = 1;
        p->u32MaxInstances = 0xffffffff;
        p->u32NumAPOInterfaces = 1;
        p->iidAPOInterfaceList[0] = __uuidof(IAudioProcessingObject);
        *props = p;
        return S_OK;
    }
    STDMETHODIMP Initialize(UINT32 size, BYTE* data) override
    {
        // Which output device we run on names its settings file; without it, "default".
        wcscpy_s(device, L"default");
        if (data && size >= sizeof(APOInitSystemEffects2) && reinterpret_cast<APOInitBaseStruct*>(data)->cbSize >= sizeof(APOInitSystemEffects2))
        {
            auto* init = reinterpret_cast<APOInitSystemEffects2*>(data);
            // The endpoint's own GUID names its settings file (the collection item is the driver's filter, not the endpoint).
            PROPVARIANT v; PropVariantInit(&v);
            if (init->pAPOEndpointProperties && SUCCEEDED(init->pAPOEndpointProperties->GetValue(EndpointGuidKey, &v)) && v.vt == VT_LPWSTR && v.pwszVal)
                wcsncpy_s(device, v.pwszVal, _TRUNCATE);
            PropVariantClear(&v);
            for (wchar_t* c = device; *c; c++) // never a path separator or other odd character in a file name
                if (!iswalnum(*c) && *c != L'{' && *c != L'}' && *c != L'-') *c = L'_';
            Trace(L"initialize device %s discovery %d mode %08lx", device, init->InitializeForDiscoveryOnly, init->AudioProcessingMode.Data1);
        }
        if (!data || size < sizeof(APOInitSystemEffects2)) Trace(L"initialize without device info (size %u)", size);
        return S_OK;
    }
    STDMETHODIMP IsInputFormatSupported(IAudioMediaType* opposite, IAudioMediaType* requested, IAudioMediaType** supported) override
    { return CheckFormat(opposite, requested, supported); }
    STDMETHODIMP IsOutputFormatSupported(IAudioMediaType* opposite, IAudioMediaType* requested, IAudioMediaType** supported) override
    { return CheckFormat(opposite, requested, supported); }
    STDMETHODIMP GetInputChannelCount(UINT32* count) override { if (!count) return E_POINTER; *count = channels; return S_OK; }

    // IAudioProcessingObjectConfiguration
    STDMETHODIMP LockForProcess(UINT32 nIn, APO_CONNECTION_DESCRIPTOR** in, UINT32 nOut, APO_CONNECTION_DESCRIPTOR** out) override
    {
        if (nIn != 1 || nOut != 1 || !in || !out || !in[0] || !in[0]->pFormat) return E_INVALIDARG;
        UNCOMPRESSEDAUDIOFORMAT f{};
        if (FAILED(in[0]->pFormat->GetUncompressedAudioFormat(&f))) return E_INVALIDARG;
        channels = f.dwSamplesPerFrame; rate = f.fFramesPerSecond;
        if (channels == 0 || channels > 32 || rate <= 0) return APOERR_FORMAT_NOT_SUPPORTED;
        resetState = true;
        Trace(L"lock for process %s %u ch %.0f Hz", device, channels, rate);
        StartWorker();
        locked = true;
        return S_OK;
    }
    STDMETHODIMP UnlockForProcess() override { locked = false; return S_OK; }

    // IAudioProcessingObjectRT: no allocation, no lock, no I/O.
    STDMETHODIMP_(void) APOProcess(UINT32 nIn, APO_CONNECTION_PROPERTY** in, UINT32 nOut, APO_CONNECTION_PROPERTY** out) override
    {
        if (nIn < 1 || nOut < 1) return;
        APO_CONNECTION_PROPERTY* src = in[0];
        APO_CONNECTION_PROPERTY* dst = out[0];
        const UINT32 frames = src->u32ValidFrameCount;
        dst->u32ValidFrameCount = frames;
        dst->u32BufferFlags = src->u32BufferFlags;
        auto* input = reinterpret_cast<float*>(src->pBuffer);
        auto* output = reinterpret_cast<float*>(dst->pBuffer);
        const UINT32 ch = channels;
        if (src->u32BufferFlags == BUFFER_SILENT)
        {
            if (output != input) ZeroMemory(output, frames * ch * sizeof(float));
            return;
        }
        const Params& p = params[current.load(std::memory_order_acquire)];
        if (p.version != seenVersion || resetState) { ZeroMemory(state, sizeof(state)); seenVersion = p.version; resetState = false; }
        processed.fetch_add(frames, std::memory_order_relaxed);
        if (p.bypass)
        {
            if (output != input) CopyMemory(output, input, frames * ch * sizeof(float));
            return;
        }
        const UINT32 eqChannels = ch < MaxChannels ? ch : MaxChannels;
        for (UINT32 i = 0; i < frames; i++)
        {
            float* x = input + i * ch;
            float* y = output + i * ch;
            float l = ch > 0 ? x[0] : 0, r = ch > 1 ? x[1] : 0;
            if (ch >= 2)
            {
                if (p.swap) { const float t = l; l = r; r = t; }
                if (p.mono) { const float m = 0.5f * (l + r); l = r = m; }
            }
            for (UINT32 c = 0; c < ch; c++)
            {
                double v = c == 0 ? l : c == 1 ? r : x[c];
                v *= p.preamp;
                if (c < eqChannels)
                    for (int b = 0; b < p.bands; b++)
                    {
                        const Biquad& k = p.band[b];
                        double* s = state[c][b];
                        const double o = k.b0 * v + s[0];
                        s[0] = k.b1 * v - k.a1 * o + s[1];
                        s[1] = k.b2 * v - k.a2 * o;
                        v = o;
                    }
                if (c == 0) v *= p.gainLeft; else if (c == 1) v *= p.gainRight;
                y[c] = static_cast<float>(v);
            }
        }
    }
    STDMETHODIMP_(UINT32) CalcInputFrames(UINT32 n) override { return n; }
    STDMETHODIMP_(UINT32) CalcOutputFrames(UINT32 n) override { return n; }

    // IAudioSystemEffects2: no effects are listed in Windows Sound settings.
    STDMETHODIMP GetEffectsList(LPGUID* ids, UINT* count, HANDLE) override
    {
        if (!ids || !count) return E_POINTER;
        *ids = nullptr; *count = 0;
        return S_OK;
    }

private:
    HRESULT CheckFormat(IAudioMediaType* opposite, IAudioMediaType* requested, IAudioMediaType** supported)
    {
        if (!requested || !supported) return E_POINTER;
        *supported = nullptr;
        UNCOMPRESSEDAUDIOFORMAT f{};
        if (FAILED(requested->GetUncompressedAudioFormat(&f))) return APOERR_FORMAT_NOT_SUPPORTED;
        Trace(L"format %s %u ch %u bytes %.0f Hz", f.guidFormatType == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT ? L"float" : L"other", f.dwSamplesPerFrame, f.dwBytesPerSampleContainer, f.fFramesPerSecond);
        // Float 32-bit only (the shared-mode engine always gives that to endpoint effects).
        if (f.guidFormatType != KSDATAFORMAT_SUBTYPE_IEEE_FLOAT || f.dwBytesPerSampleContainer != 4) return APOERR_FORMAT_NOT_SUPPORTED;
        if (opposite)
        {
            UNCOMPRESSEDAUDIOFORMAT o{};
            if (SUCCEEDED(opposite->GetUncompressedAudioFormat(&o)) &&
                (o.dwSamplesPerFrame != f.dwSamplesPerFrame || o.fFramesPerSecond != f.fFramesPerSecond)) return APOERR_FORMAT_NOT_SUPPORTED;
        }
        requested->AddRef();
        *supported = requested;
        return S_OK;
    }

    void StartWorker()
    {
        if (worker) return;
        stopEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        LoadSettings(); // the first block already has the device's settings
        worker = CreateThread(nullptr, 0, [](LPVOID self) -> DWORD { static_cast<Engine*>(self)->Work(); return 0; }, this, 0, nullptr);
    }

    void StopWorker()
    {
        if (!worker) return;
        SetEvent(stopEvent);
        WaitForSingleObject(worker, 3000);
        CloseHandle(worker); CloseHandle(stopEvent);
        worker = nullptr; stopEvent = nullptr;
    }

    // Write time + size of this output's file and default.txt: the folder also holds our own status and trace files, whose
    // writes fire the same notification. Reload only when a settings file really changed.
    ULONGLONG SettingsFingerprint(const wchar_t* folder) const
    {
        ULONGLONG print = 1469598103934665603ULL;
        for (const wchar_t* name : { static_cast<const wchar_t*>(device), L"default" })
        {
            wchar_t path[MAX_PATH];
            swprintf_s(path, L"%s\\%s.txt", folder, name);
            WIN32_FILE_ATTRIBUTE_DATA data{};
            const ULONGLONG part = GetFileAttributesExW(path, GetFileExInfoStandard, &data)
                ? (static_cast<ULONGLONG>(data.ftLastWriteTime.dwHighDateTime) << 32 | data.ftLastWriteTime.dwLowDateTime) ^ data.nFileSizeLow : 0;
            print = (print ^ part) * 1099511628211ULL;
        }
        return print;
    }

    void Work()
    {
        wchar_t folder[MAX_PATH];
        ProgramDataFolder(folder, MAX_PATH);
        ULONGLONG loaded = SettingsFingerprint(folder);
        HANDLE change = FindFirstChangeNotificationW(folder, FALSE, FILE_NOTIFY_CHANGE_LAST_WRITE | FILE_NOTIFY_CHANGE_FILE_NAME);
        ULONGLONG lastStatus = 0;
        for (;;)
        {
            HANDLE waits[2] = { stopEvent, change };
            const DWORD r = WaitForMultipleObjects(change != INVALID_HANDLE_VALUE ? 2 : 1, waits, FALSE, 1000);
            if (r == WAIT_OBJECT_0) break;
            if (r == WAIT_OBJECT_0 + 1)
            {
                Sleep(50);
                const ULONGLONG now = SettingsFingerprint(folder);
                if (now != loaded) { loaded = now; LoadSettings(); }
                FindNextChangeNotification(change);
            }
            if (GetTickCount64() - lastStatus >= 2000) { WriteStatus(); lastStatus = GetTickCount64(); }
        }
        if (change != INVALID_HANDLE_VALUE) FindCloseChangeNotification(change);
        WriteStatus();
    }

    void LoadSettings()
    {
        wchar_t folder[MAX_PATH], path[MAX_PATH];
        ProgramDataFolder(folder, MAX_PATH);
        swprintf_s(path, L"%s\\%s.txt", folder, device);
        FILE* file = nullptr;
        if (_wfopen_s(&file, path, L"r, ccs=UTF-8") != 0 || !file)
        {
            swprintf_s(path, L"%s\\default.txt", folder);
            if (_wfopen_s(&file, path, L"r, ccs=UTF-8") != 0) file = nullptr;
        }
        const int next = (current.load() + 1) % 3;
        Params& p = params[next];
        p = Params{};
        p.bypass = file == nullptr; // no settings: the sound passes untouched
        settingsFound = file != nullptr;
        if (file)
        {
            wchar_t line[256];
            while (fgetws(line, 256, file))
            {
                wchar_t word[16] = {}, kind[8] = {};
                double a = 0, b = 0, c = 0;
                if (swscanf_s(line, L"%15s", word, 16) != 1) continue;
                if (!wcscmp(word, L"preamp") && swscanf_s(line, L"%*s %lf", &a) == 1) p.preamp = static_cast<float>(DbToLinear(a < -30 ? -30 : a > 12 ? 12 : a));
                else if (!wcscmp(word, L"gain") && swscanf_s(line, L"%*s %lf %lf", &a, &b) == 2)
                { p.gainLeft = static_cast<float>(DbToLinear(a < -60 ? -60 : a > 6 ? 6 : a)); p.gainRight = static_cast<float>(DbToLinear(b < -60 ? -60 : b > 6 ? 6 : b)); }
                else if (!wcscmp(word, L"mono") && swscanf_s(line, L"%*s %lf", &a) == 1) p.mono = a != 0;
                else if (!wcscmp(word, L"swap") && swscanf_s(line, L"%*s %lf", &a) == 1) p.swap = a != 0;
                else if (!wcscmp(word, L"bypass") && swscanf_s(line, L"%*s %lf", &a) == 1) p.bypass = a != 0;
                else if (!wcscmp(word, L"band") && p.bands < MaxBands && swscanf_s(line, L"%*s %7s %lf %lf %lf", kind, 8, &a, &b, &c) == 4)
                {
                    const wchar_t k = !wcscmp(kind, L"LS") ? L'L' : !wcscmp(kind, L"HS") ? L'H' : !wcscmp(kind, L"LP") ? L'l' : !wcscmp(kind, L"HP") ? L'h' : L'P';
                    p.band[p.bands++] = Design(k, a, b < -24 ? -24 : b > 24 ? 24 : b, c, rate > 0 ? rate : 48000);
                }
            }
            fclose(file);
        }
        p.version = ++versionCounter;
        current.store(next, std::memory_order_release);
    }

    void WriteStatus()
    {
        wchar_t folder[MAX_PATH], path[MAX_PATH], temp[MAX_PATH];
        ProgramDataFolder(folder, MAX_PATH);
        swprintf_s(path, L"%s\\status-%s.txt", folder, device);
        swprintf_s(temp, L"%s.tmp", path);
        FILE* file = nullptr;
        if (_wfopen_s(&file, temp, L"w") != 0 || !file) return;
        SYSTEMTIME now; GetSystemTime(&now);
        fwprintf(file, L"engine 1.0\nprocess %lu\nframes %llu\nrate %.0f\nchannels %u\nsettings %d\nversion %u\nutc %04u-%02u-%02uT%02u:%02u:%02uZ\n",
            GetCurrentProcessId(), processed.load(), rate, channels, settingsFound ? 1 : 0, versionCounter,
            now.wYear, now.wMonth, now.wDay, now.wHour, now.wMinute, now.wSecond);
        fclose(file);
        MoveFileExW(temp, path, MOVEFILE_REPLACE_EXISTING);
    }

    IUnknown* outer;
    wchar_t device[64] = L"default";
    UINT32 channels = 2;
    float rate = 48000;
    bool locked = false, settingsFound = false;
    std::atomic<bool> resetState{ true };
    Params params[3];
    std::atomic<int> current{ 0 };
    unsigned versionCounter = 0, seenVersion = 0;
    double state[MaxChannels][MaxBands][2] = {};
    std::atomic<unsigned long long> processed{ 0 };
    HANDLE worker = nullptr, stopEvent = nullptr;
};

class Factory final : public IClassFactory
{
public:
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == __uuidof(IUnknown) || riid == __uuidof(IClassFactory)) { *ppv = this; return S_OK; }
        { wchar_t g[64]; StringFromGUID2(riid, g, 64); Trace(L"factory asked for %s", g); }
        *ppv = nullptr; return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return 2; }
    STDMETHODIMP_(ULONG) Release() override { return 1; }
    STDMETHODIMP CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override
    {
        if (outer && riid != __uuidof(IUnknown)) return CLASS_E_NOAGGREGATION;
        { wchar_t g[64]; StringFromGUID2(riid, g, 64); Trace(L"create instance for %s", g); }
        auto* e = new (std::nothrow) Engine(outer);
        if (!e) return E_OUTOFMEMORY;
        const HRESULT hr = e->inner.QueryInterface(riid, ppv);
        e->inner.Release();
        return hr;
    }
    STDMETHODIMP LockServer(BOOL lock) override { lock ? ++g_locks : --g_locks; return S_OK; }
};

static Factory g_factory;

// ---- registration (regsvr32): the COM class and the audio engine's APO entry; nothing else in the system changes here ----
static bool SetString(HKEY root, const wchar_t* key, const wchar_t* name, const wchar_t* value)
{
    HKEY h;
    if (RegCreateKeyExW(root, key, 0, nullptr, 0, KEY_SET_VALUE, nullptr, &h, nullptr) != ERROR_SUCCESS) return false;
    const LSTATUS s = RegSetValueExW(h, name, 0, REG_SZ, reinterpret_cast<const BYTE*>(value), static_cast<DWORD>((wcslen(value) + 1) * sizeof(wchar_t)));
    RegCloseKey(h);
    return s == ERROR_SUCCESS;
}

static bool SetDword(HKEY root, const wchar_t* key, const wchar_t* name, DWORD value)
{
    HKEY h;
    if (RegCreateKeyExW(root, key, 0, nullptr, 0, KEY_SET_VALUE, nullptr, &h, nullptr) != ERROR_SUCCESS) return false;
    const LSTATUS s = RegSetValueExW(h, name, 0, REG_DWORD, reinterpret_cast<const BYTE*>(&value), sizeof(value));
    RegCloseKey(h);
    return s == ERROR_SUCCESS;
}

STDAPI DllRegisterServer()
{
    wchar_t path[MAX_PATH], key[256], iid[64];
    GetModuleFileNameW(g_module, path, MAX_PATH);
    swprintf_s(key, L"SOFTWARE\\Classes\\CLSID\\%s", ClsidText);
    bool ok = SetString(HKEY_LOCAL_MACHINE, key, nullptr, FriendlyName);
    swprintf_s(key, L"SOFTWARE\\Classes\\CLSID\\%s\\InprocServer32", ClsidText);
    ok &= SetString(HKEY_LOCAL_MACHINE, key, nullptr, path);
    ok &= SetString(HKEY_LOCAL_MACHINE, key, L"ThreadingModel", L"Both");
    swprintf_s(key, L"SOFTWARE\\Classes\\AudioEngine\\AudioProcessingObjects\\%s", ClsidText);
    ok &= SetString(HKEY_LOCAL_MACHINE, key, L"FriendlyName", FriendlyName);
    ok &= SetString(HKEY_LOCAL_MACHINE, key, L"Copyright", L"Lotus Sound (MIT)");
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"MajorVersion", 1);
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"MinorVersion", 0);
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"Flags", APO_FLAG_FRAMESPERSECOND_MUST_MATCH | APO_FLAG_BITSPERSAMPLE_MUST_MATCH | APO_FLAG_INPLACE);
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"MinInputConnections", 1);
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"MaxInputConnections", 1);
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"MinOutputConnections", 1);
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"MaxOutputConnections", 1);
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"MaxInstances", 0xffffffff);
    ok &= SetDword(HKEY_LOCAL_MACHINE, key, L"NumAPOInterfaces", 1);
    StringFromGUID2(__uuidof(IAudioProcessingObject), iid, 64);
    ok &= SetString(HKEY_LOCAL_MACHINE, key, L"APOInterface0", iid);
    return ok ? S_OK : E_ACCESSDENIED;
}

STDAPI DllUnregisterServer()
{
    wchar_t key[256];
    swprintf_s(key, L"SOFTWARE\\Classes\\AudioEngine\\AudioProcessingObjects\\%s", ClsidText);
    RegDeleteTreeW(HKEY_LOCAL_MACHINE, key);
    swprintf_s(key, L"SOFTWARE\\Classes\\CLSID\\%s", ClsidText);
    RegDeleteTreeW(HKEY_LOCAL_MACHINE, key);
    return S_OK;
}

STDAPI DllGetClassObject(REFCLSID clsid, REFIID riid, void** ppv)
{
    { wchar_t c[64], i[64]; StringFromGUID2(clsid, c, 64); StringFromGUID2(riid, i, 64); Trace(L"class object %s for %s", c, i); }
    if (clsid != CLSID_LotusSoundEngine) return CLASS_E_CLASSNOTAVAILABLE;
    return g_factory.QueryInterface(riid, ppv);
}

STDAPI DllCanUnloadNow() { return g_objects == 0 && g_locks == 0 ? S_OK : S_FALSE; }

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) { g_module = module; DisableThreadLibraryCalls(module); }
    return TRUE;
}
