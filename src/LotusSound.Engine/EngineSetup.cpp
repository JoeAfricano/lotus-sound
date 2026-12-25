// Lotus Sound engine setup: puts the engine on one output device, and takes it off again exactly as it was.
// Run as administrator, once per action. Every value it changes is saved first in a backup file; "remove" restores it.
//
//   EngineSetup install <endpoint id {guid}>   copy + register the engine, allow unsigned audio effects, add the engine
//                                              after the driver's endpoint effects, restart the Windows audio service
//   EngineSetup remove  <endpoint id {guid}>   restore the saved values, unregister, restart the audio service
//   EngineSetup check   <endpoint id {guid}>   prints what is set now (no change)
// Exit code 0 = done and read back; anything else = failed (and nothing is left half done when it can be undone).
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <aclapi.h>
#include <sddl.h>
#include <shlobj.h>
#include <cstdio>
#include <string>
#include <vector>
#include <initializer_list>
#include <cwctype>
#include <psapi.h>
#include <tlhelp32.h>
#include <mmsystem.h>
#include <mmdeviceapi.h>

static const wchar_t* Clsid = L"{6F3A5C1E-6B0D-4C4B-9C2E-5A1F0E7D3B21}";
static const wchar_t* EndpointEffects = L"{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},15"; // composite endpoint effect (EFX) list
static const wchar_t* EndpointModes = L"{d3993a3f-99c2-4402-b5ec-a92a0367664b},7";   // EFX processing modes
static const wchar_t* DefaultMode = L"{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}";
static const wchar_t* AudioKey = L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Audio";
static const wchar_t* Unsigned = L"DisableProtectedAudioDG";

struct Value { bool exists = false; DWORD type = 0; std::vector<BYTE> data; };

static void Say(const wchar_t* format, ...)
{
    va_list a; va_start(a, format); vfwprintf(stdout, format, a); va_end(a); fputwc(L'\n', stdout); fflush(stdout);
}

static bool Privilege(const wchar_t* name)
{
    HANDLE token;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &token)) return false;
    TOKEN_PRIVILEGES tp{ 1 };
    LookupPrivilegeValueW(nullptr, name, &tp.Privileges[0].Luid);
    tp.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
    const bool ok = AdjustTokenPrivileges(token, FALSE, &tp, 0, nullptr, nullptr) && GetLastError() == ERROR_SUCCESS;
    CloseHandle(token);
    return ok;
}

static Value Read(HKEY root, const std::wstring& key, const wchar_t* name)
{
    Value v; HKEY h;
    if (RegOpenKeyExW(root, key.c_str(), 0, KEY_QUERY_VALUE | KEY_WOW64_64KEY, &h) != ERROR_SUCCESS) return v;
    DWORD size = 0;
    if (RegQueryValueExW(h, name, nullptr, &v.type, nullptr, &size) == ERROR_SUCCESS)
    {
        v.data.resize(size);
        v.exists = RegQueryValueExW(h, name, nullptr, &v.type, v.data.data(), &size) == ERROR_SUCCESS;
    }
    RegCloseKey(h);
    return v;
}

// Writes through the backup/restore privilege: the device keys belong to the system, not to administrators.
static bool Write(HKEY root, const std::wstring& key, const wchar_t* name, const Value& v)
{
    HKEY h;
    if (RegCreateKeyExW(root, key.c_str(), 0, nullptr, REG_OPTION_BACKUP_RESTORE, KEY_SET_VALUE | KEY_WOW64_64KEY, nullptr, &h, nullptr) != ERROR_SUCCESS) return false;
    const LSTATUS s = v.exists ? RegSetValueExW(h, name, 0, v.type, v.data.data(), static_cast<DWORD>(v.data.size()))
                               : RegDeleteValueW(h, name);
    RegCloseKey(h);
    return s == ERROR_SUCCESS || (!v.exists && s == ERROR_FILE_NOT_FOUND);
}

static bool Same(const Value& a, const Value& b) { return a.exists == b.exists && (!a.exists || (a.type == b.type && a.data == b.data)); }

static std::vector<std::wstring> Strings(const Value& v)
{
    std::vector<std::wstring> list;
    if (!v.exists || v.type != REG_MULTI_SZ) return list;
    const wchar_t* p = reinterpret_cast<const wchar_t*>(v.data.data());
    const wchar_t* end = p + v.data.size() / sizeof(wchar_t);
    while (p < end && *p) { list.emplace_back(p); p += list.back().size() + 1; }
    return list;
}

static Value MultiString(const std::vector<std::wstring>& list)
{
    Value v; v.exists = true; v.type = REG_MULTI_SZ;
    for (auto& s : list) { auto* b = reinterpret_cast<const BYTE*>(s.c_str()); v.data.insert(v.data.end(), b, b + (s.size() + 1) * sizeof(wchar_t)); }
    v.data.push_back(0); v.data.push_back(0);
    return v;
}

static Value Dword(DWORD d) { Value v; v.exists = true; v.type = REG_DWORD; v.data.resize(4); memcpy(v.data.data(), &d, 4); return v; }

static std::wstring Hex(const Value& v)
{
    if (!v.exists) return L"-";
    std::wstring s = std::to_wstring(v.type) + L":";
    wchar_t b[3];
    for (BYTE x : v.data) { swprintf_s(b, L"%02x", x); s += b; }
    return s;
}

static Value Unhex(const std::wstring& s)
{
    Value v;
    if (s == L"-" || s.empty()) return v;
    const size_t colon = s.find(L':');
    v.exists = true; v.type = static_cast<DWORD>(std::stoul(s.substr(0, colon)));
    for (size_t i = colon + 1; i + 1 < s.size(); i += 2) v.data.push_back(static_cast<BYTE>(std::stoul(s.substr(i, 2), nullptr, 16)));
    return v;
}

static std::wstring Folder(int id, const wchar_t* sub)
{
    PWSTR base = nullptr;
    SHGetKnownFolderPath(id == 0 ? FOLDERID_ProgramFiles : FOLDERID_ProgramData, 0, nullptr, &base);
    std::wstring f = std::wstring(base) + sub;
    CoTaskMemFree(base);
    return f;
}

static std::wstring Upper(std::wstring s)
{
    for (auto& c : s) c = static_cast<wchar_t>(towupper(c));
    return s;
}

// Full paths of the files in folder that match pattern (FindFirstFile wildcards).
static std::vector<std::wstring> Matches(const std::wstring& folder, const wchar_t* pattern)
{
    std::vector<std::wstring> found;
    WIN32_FIND_DATAW data;
    const HANDLE h = FindFirstFileW((folder + L"\\" + pattern).c_str(), &data);
    if (h == INVALID_HANDLE_VALUE) return found;
    do if (!(data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)) found.push_back(folder + L"\\" + data.cFileName);
    while (FindNextFileW(h, &data));
    FindClose(h);
    return found;
}

static bool RestartAudio()
{
    // Audiosrv depends on AudioEndpointBuilder; restarting the builder reloads the device effect lists.
    const int r = _wsystem(L"net stop audiosrv /y >nul 2>&1 & net stop AudioEndpointBuilder /y >nul 2>&1 & net start AudioEndpointBuilder >nul 2>&1 & net start audiosrv >nul 2>&1");
    (void)r;
    SC_HANDLE scm = OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT);
    SC_HANDLE s = scm ? OpenServiceW(scm, L"audiosrv", SERVICE_QUERY_STATUS) : nullptr;
    SERVICE_STATUS st{};
    const bool running = s && QueryServiceStatus(s, &st) && st.dwCurrentState == SERVICE_RUNNING;
    if (s) CloseServiceHandle(s);
    if (scm) CloseServiceHandle(scm);
    return running;
}

// Who the audio engine runs as: user, app container, integrity, restricting SIDs (decides where it may write).
static void TokenInfo(HANDLE process)
{
    HANDLE t;
    if (!OpenProcessToken(process, TOKEN_QUERY, &t)) { Say(L"token: cannot open (%lu)", GetLastError()); return; }
    BYTE buf[4096]; DWORD n = 0; LPWSTR s = nullptr;
    if (GetTokenInformation(t, TokenUser, buf, sizeof(buf), &n) && ConvertSidToStringSidW(reinterpret_cast<TOKEN_USER*>(buf)->User.Sid, &s)) { Say(L"token user %s", s); LocalFree(s); }
    DWORD ac = 0;
    if (GetTokenInformation(t, TokenIsAppContainer, &ac, sizeof(ac), &n)) Say(L"token app container %lu", ac);
    if (GetTokenInformation(t, TokenIntegrityLevel, buf, sizeof(buf), &n) && ConvertSidToStringSidW(reinterpret_cast<TOKEN_MANDATORY_LABEL*>(buf)->Label.Sid, &s)) { Say(L"token integrity %s", s); LocalFree(s); }
    if (GetTokenInformation(t, TokenRestrictedSids, buf, sizeof(buf), &n))
    {
        auto* g = reinterpret_cast<TOKEN_GROUPS*>(buf);
        for (DWORD i = 0; i < g->GroupCount; i++) if (ConvertSidToStringSidW(g->Groups[i].Sid, &s)) { Say(L"token restricted %s", s); LocalFree(s); }
    }
    CloseHandle(t);
}

// Plays a system sound so the audio engine runs, then says whether its process has our engine loaded (needs administrator).
static void Diagnose()
{
    Privilege(SE_DEBUG_NAME);
    PlaySoundW(L"C:\\Windows\\Media\\Windows Background.wav", nullptr, SND_FILENAME | SND_ASYNC | SND_LOOP);
    Sleep(2500);
    bool found = false, seen = false;
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    PROCESSENTRY32W pe{ sizeof(pe) };
    for (BOOL more = Process32FirstW(snap, &pe); more; more = Process32NextW(snap, &pe))
    {
        const bool isAudiodg = !_wcsicmp(pe.szExeFile, L"audiodg.exe");
        seen |= isAudiodg;
        HANDLE p = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, FALSE, pe.th32ProcessID);
        if (p && isAudiodg) TokenInfo(p);
        if (!p) { if (isAudiodg) Say(L"audiodg %lu: cannot open (%lu)", pe.th32ProcessID, GetLastError()); continue; }
        HMODULE mods[512]; DWORD needed = 0;
        if (EnumProcessModulesEx(p, mods, sizeof(mods), &needed, LIST_MODULES_ALL))
            for (DWORD i = 0; i < needed / sizeof(HMODULE) && i < 512; i++)
            {
                wchar_t name[MAX_PATH];
                if (GetModuleBaseNameW(p, mods[i], name, MAX_PATH) && !_wcsicmp(name, L"LotusSound.Engine.dll")) { found |= isAudiodg; Say(L"loaded in %s (%lu)", pe.szExeFile, pe.th32ProcessID); }
            }
        CloseHandle(p);
    }
    CloseHandle(snap);
    PlaySoundW(nullptr, nullptr, 0);
    for (const wchar_t* trace : { L"C:\\ProgramData\\LotusSound\\engine\\trace.txt", L"C:\\Windows\\ServiceProfiles\\LocalService\\AppData\\Local\\Temp\\LotusSoundEngine-trace.txt", L"C:\\Users\\Public\\LotusSoundEngine-trace.txt" })
    {
        FILE* f = nullptr;
        if (_wfopen_s(&f, trace, L"r") != 0 || !f) { Say(L"no trace at %s", trace); continue; }
        Say(L"trace at %s:", trace);
        wchar_t line[512];
        while (fgetws(line, 512, f)) fputws(line, stdout);
        fclose(f);
    }
    Say(L"audiodg %s, engine %s", seen ? L"running" : L"not running", found ? L"LOADED" : L"not loaded");
}

static bool CallDll(const std::wstring& dll, const char* fn)
{
    HMODULE m = LoadLibraryW(dll.c_str());
    if (!m) return false;
    auto f = reinterpret_cast<HRESULT(STDAPICALLTYPE*)()>(GetProcAddress(m, fn));
    const bool ok = f && SUCCEEDED(f());
    FreeLibrary(m);
    return ok;
}

static int Run(const std::wstring& action, const std::wstring& id)
{
    if (id.size() != 38 || id[0] != L'{') { Say(L"FAIL bad endpoint id"); return 2; }
    const std::wstring fx = L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\MMDevices\\Audio\\Render\\" + id + L"\\FxProperties";
    const std::wstring dataFolder = Folder(1, L"\\LotusSound\\engine");
    const std::wstring backup = dataFolder + L"\\backup-" + id + L".txt";
    const std::wstring installFolder = Folder(0, L"\\Lotus Sound Engine");
    const std::wstring dll = installFolder + L"\\LotusSound.Engine.dll";

    if (action == L"check")
    {
        const auto list = Strings(Read(HKEY_LOCAL_MACHINE, fx, EndpointEffects));
        bool on = false;
        for (auto& s : list) { Say(L"effect %s", s.c_str()); on |= _wcsicmp(s.c_str(), Clsid) == 0; }
        Say(L"engine %s", on ? L"on" : L"off");
        Say(L"unsigned %s", Hex(Read(HKEY_LOCAL_MACHINE, AudioKey, Unsigned)).c_str());
        Say(L"backup %s", GetFileAttributesW(backup.c_str()) != INVALID_FILE_ATTRIBUTES ? L"yes" : L"no");
        return 0;
    }
    if (!Privilege(SE_RESTORE_NAME) || !Privilege(SE_BACKUP_NAME)) { Say(L"FAIL needs administrator"); return 3; }

    if (action == L"install")
    {
        // 1. Settings folder: the app (normal user) writes settings, the audio engine (Local Service) reads them and writes status.
        SHCreateDirectoryExW(nullptr, dataFolder.c_str(), nullptr);
        PSECURITY_DESCRIPTOR sd = nullptr;
        if (ConvertStringSecurityDescriptorToSecurityDescriptorW(L"D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1301bf;;;BU)(A;OICI;0x1301bf;;;LS)(A;OICI;0x1200a9;;;AC)(A;OICI;0x1301bf;;;WR)(A;OICI;0x1301bf;;;S-1-15-2-1)(A;OICI;0x1301bf;;;S-1-15-2-2)", SDDL_REVISION_1, &sd, nullptr))
        {
            BOOL present, defaulted; PACL dacl = nullptr;
            GetSecurityDescriptorDacl(sd, &present, &dacl, &defaulted);
            SetNamedSecurityInfoW(const_cast<wchar_t*>(dataFolder.c_str()), SE_FILE_OBJECT, DACL_SECURITY_INFORMATION | PROTECTED_DACL_SECURITY_INFORMATION, nullptr, nullptr, dacl, nullptr);
            LocalFree(sd);
        }
        // 2. Backup before any change (kept if one already exists: it holds the values from before the first install).
        const Value oldEffects = Read(HKEY_LOCAL_MACHINE, fx, EndpointEffects), oldModes = Read(HKEY_LOCAL_MACHINE, fx, EndpointModes);
        const Value oldUnsigned = Read(HKEY_LOCAL_MACHINE, AudioKey, Unsigned);
        if (GetFileAttributesW(backup.c_str()) == INVALID_FILE_ATTRIBUTES)
        {
            FILE* f = nullptr;
            if (_wfopen_s(&f, backup.c_str(), L"w") != 0 || !f) { Say(L"FAIL cannot write backup"); return 4; }
            // The "unsigned effects" value is machine-wide: when another output already has the engine, its backup holds the
            // value from before Lotus Sound, so this one copies it (whichever output is removed last puts that back).
            std::wstring unsignedHex = Hex(oldUnsigned);
            for (const auto& other : Matches(dataFolder, L"backup-*.txt"))
            {
                FILE* o = nullptr; wchar_t line[8192];
                if (_wcsicmp(other.c_str(), backup.c_str()) == 0 || _wfopen_s(&o, other.c_str(), L"r") != 0 || !o) continue;
                while (fgetws(line, 8192, o))
                    if (wcsncmp(line, L"unsigned ", 9) == 0) { unsignedHex = line + 9; while (!unsignedHex.empty() && iswspace(unsignedHex.back())) unsignedHex.pop_back(); }
                fclose(o);
                break;
            }
            fwprintf(f, L"effects %s\nmodes %s\nunsigned %s\n", Hex(oldEffects).c_str(), Hex(oldModes).c_str(), unsignedHex.c_str());
            fclose(f);
        }
        Say(L"backup %s", backup.c_str());
        // 3. Copy and register.
        wchar_t self[MAX_PATH]; GetModuleFileNameW(nullptr, self, MAX_PATH);
        std::wstring source = self; source = source.substr(0, source.find_last_of(L'\\')) + L"\\LotusSound.Engine.dll";
        SHCreateDirectoryExW(nullptr, installFolder.c_str(), nullptr);
        if (!CopyFileW(source.c_str(), dll.c_str(), FALSE))
        {
            // In use by the audio service: a loaded DLL can be renamed; the old copy goes away on remove or at the next start.
            const std::wstring old = dll + L".old-" + std::to_wstring(GetTickCount64());
            if (!MoveFileExW(dll.c_str(), old.c_str(), 0) || !CopyFileW(source.c_str(), dll.c_str(), FALSE)) { Say(L"FAIL copy engine (%lu)", GetLastError()); return 5; }
            MoveFileExW(old.c_str(), nullptr, MOVEFILE_DELAY_UNTIL_REBOOT);
            Say(L"engine in use: old copy renamed");
        }
        if (!CallDll(dll, "DllRegisterServer")) { Say(L"FAIL register engine"); return 5; }
        // 4. Allow effects without Microsoft signature, add the engine after the driver's endpoint effects.
        auto list = Strings(oldEffects);
        bool present = false;
        for (auto& s : list) present |= _wcsicmp(s.c_str(), Clsid) == 0;
        if (!present) list.push_back(Clsid);
        bool ok = Write(HKEY_LOCAL_MACHINE, AudioKey, Unsigned, Dword(1));
        ok &= Write(HKEY_LOCAL_MACHINE, fx, EndpointEffects, MultiString(list));
        if (!oldModes.exists) ok &= Write(HKEY_LOCAL_MACHINE, fx, EndpointModes, MultiString({ DefaultMode }));
        if (!ok || !Same(Read(HKEY_LOCAL_MACHINE, fx, EndpointEffects), MultiString(list)))
        {
            Say(L"FAIL write device effects; restoring");
            Write(HKEY_LOCAL_MACHINE, fx, EndpointEffects, oldEffects); Write(HKEY_LOCAL_MACHINE, fx, EndpointModes, oldModes);
            Write(HKEY_LOCAL_MACHINE, AudioKey, Unsigned, oldUnsigned);
            return 6;
        }
        Say(L"effects written and read back");
        Say(RestartAudio() ? L"audio restarted" : L"WARN audio service not running after restart");
        Diagnose();
        Say(L"OK installed");
        return 0;
    }

    if (action == L"diagnose") { Diagnose(); return 0; }

    if (action == L"remove")
    {
        FILE* f = nullptr;
        if (_wfopen_s(&f, backup.c_str(), L"r") != 0 || !f) { Say(L"FAIL no backup for this device"); return 4; }
        wchar_t line[8192]; Value effects, modes, unsignedValue;
        while (fgetws(line, 8192, f))
        {
            std::wstring s = line; while (!s.empty() && (s.back() == L'\n' || s.back() == L'\r')) s.pop_back();
            const size_t sp = s.find(L' ');
            if (sp == std::wstring::npos) continue;
            const std::wstring k = s.substr(0, sp), v = s.substr(sp + 1);
            if (k == L"effects") effects = Unhex(v); else if (k == L"modes") modes = Unhex(v); else if (k == L"unsigned") unsignedValue = Unhex(v);
        }
        fclose(f);
        // Other outputs with the engine (their own backup files) still need the machine-wide "unsigned effects" value and the DLL.
        bool last = true;
        for (const auto& other : Matches(dataFolder, L"backup-*.txt")) if (_wcsicmp(other.c_str(), backup.c_str()) != 0) last = false;
        bool ok = Write(HKEY_LOCAL_MACHINE, fx, EndpointEffects, effects) && Write(HKEY_LOCAL_MACHINE, fx, EndpointModes, modes);
        if (last) ok &= Write(HKEY_LOCAL_MACHINE, AudioKey, Unsigned, unsignedValue);
        ok &= Same(Read(HKEY_LOCAL_MACHINE, fx, EndpointEffects), effects) && Same(Read(HKEY_LOCAL_MACHINE, fx, EndpointModes), modes)
           && (!last || Same(Read(HKEY_LOCAL_MACHINE, AudioKey, Unsigned), unsignedValue));
        if (!ok) { Say(L"FAIL restore did not read back"); return 6; }
        Say(L"values restored and read back");
        Say(RestartAudio() ? L"audio restarted" : L"WARN audio service not running after restart");
        DeleteFileW(backup.c_str());
        DeleteFileW((dataFolder + L"\\status-" + Upper(id) + L".txt").c_str());
        // Another output still has the engine (its own backup file): keep the DLL and its registration for it.
        if (!last) { Say(L"OK removed (engine kept for other outputs)"); return 0; }
        CallDll(dll, "DllUnregisterServer");
        if (!DeleteFileW(dll.c_str())) MoveFileExW(dll.c_str(), nullptr, MOVEFILE_DELAY_UNTIL_REBOOT);
        // Copies renamed while audiodg had them loaded; after the restart nothing holds them.
        for (const auto& old : Matches(installFolder, L"LotusSound.Engine.dll.old-*"))
            if (!DeleteFileW(old.c_str())) MoveFileExW(old.c_str(), nullptr, MOVEFILE_DELAY_UNTIL_REBOOT);
        RemoveDirectoryW(installFolder.c_str());
        // The engine's own files (status, trace, settings). setup-*.log are written by the developer test tasks only.
        for (const wchar_t* pattern : { L"status-*.txt", L"trace.txt", L"default.txt", L"{*}.txt" })
            for (const auto& file : Matches(dataFolder, pattern)) DeleteFileW(file.c_str());
        RemoveDirectoryW(dataFolder.c_str());
        Say(L"OK removed");
        return 0;
    }
    Say(L"usage: EngineSetup install|remove|check {endpoint-guid}");
    return 2;
}

// "{0.0.0.00000000}.{guid}" → "{guid}" of the output Windows plays on now (the installer's choice).
static std::wstring DefaultOutput()
{
    std::wstring id;
    if (FAILED(CoInitializeEx(nullptr, COINIT_MULTITHREADED))) return id;
    IMMDeviceEnumerator* devices = nullptr;
    if (SUCCEEDED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&devices))))
    {
        IMMDevice* device = nullptr;
        if (SUCCEEDED(devices->GetDefaultAudioEndpoint(eRender, eConsole, &device)))
        {
            LPWSTR full = nullptr;
            if (SUCCEEDED(device->GetId(&full)))
            {
                const std::wstring s = full;
                const size_t dot = s.rfind(L'.');
                if (dot != std::wstring::npos) id = s.substr(dot + 1);
                CoTaskMemFree(full);
            }
            device->Release();
        }
        devices->Release();
    }
    CoUninitialize();
    return id;
}

//   EngineSetup install default   the output Windows plays on now (used by the Lotus Sound installer)
//   EngineSetup remove  all       every output that has the engine (used by the Lotus Sound uninstaller)
int wmain(int argc, wchar_t** argv)
{
    if (argc < 3) { Say(L"usage: EngineSetup install|remove|check {endpoint-guid}|default|all"); return 2; }
    const std::wstring action = argv[1], target = argv[2];
    if (target == L"default")
    {
        const std::wstring id = DefaultOutput();
        if (id.empty()) { Say(L"FAIL no default output"); return 3; }
        Say(L"default output %s", id.c_str());
        return Run(action, id);
    }
    if (target == L"all" && action == L"remove")
    {
        int worst = 0, count = 0;
        for (const auto& backup : Matches(Folder(1, L"\\LotusSound\\engine"), L"backup-*.txt"))
        {
            const size_t open = backup.rfind(L"backup-") + 7;
            const int code = Run(action, backup.substr(open, backup.size() - open - 4));
            if (code != 0) worst = code;
            ++count;
        }
        if (count == 0) Say(L"OK nothing to remove");
        return worst;
    }
    return Run(action, target);
}
