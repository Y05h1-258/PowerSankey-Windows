#pragma once
#include <wbemidl.h>
#include <map>
#include <charconv>
#include <string_view>
// Optional, local-only WMI fallback. Never installs or starts a driver.
struct Lhm
{
    ComPtr<IWbemServices> service;
    double nextTry = 0;
    static wstring property(IWbemClassObject *obj, LPCWSTR name)
    {
        VARIANT value{};
        wstring result;
        if (SUCCEEDED(obj->Get(name, 0, &value, nullptr, nullptr)) && value.vt == VT_BSTR && value.bstrVal)
            result = lower(value.bstrVal);
        VariantClear(&value);
        return result;
    }
    bool read(double &cpu, double &gpu, int dedicated)
    {
        if (mono() < nextTry)
            return false;
        if (!service)
        {
            ComPtr<IWbemLocator> locator;
            if (FAILED(CoCreateInstance(CLSID_WbemLocator, nullptr, CLSCTX_INPROC_SERVER,
                                        IID_PPV_ARGS(&locator))))
                return false;
            auto path = SysAllocString(L"ROOT\\LibreHardwareMonitor");
            HRESULT hr = locator->ConnectServer(path, nullptr, nullptr, nullptr,
                                                WBEM_FLAG_CONNECT_USE_MAX_WAIT, nullptr, nullptr, &service);
            SysFreeString(path);
            if (FAILED(hr) || !service)
                return false;
        }
        auto lang = SysAllocString(L"WQL"),
             query = SysAllocString(L"SELECT Identifier,Name,Value FROM Sensor WHERE SensorType='Power'");
        ComPtr<IEnumWbemClassObject> rows;
        HRESULT hr = service->ExecQuery(lang, query, WBEM_FLAG_FORWARD_ONLY | WBEM_FLAG_RETURN_IMMEDIATELY,
                                        nullptr, &rows);
        SysFreeString(lang);
        SysFreeString(query);
        if (FAILED(hr) || !rows)
            return false;
        std::map<wstring, std::pair<int, double>> selected;
        const double end = mono() + .25;
        while (true)
        {
            if (mono() > end)
                return false;
            ComPtr<IWbemClassObject> obj;
            ULONG got = 0;
            hr = rows->Next(110, 1, &obj, &got);
            if (FAILED(hr) || hr == WBEM_S_TIMEDOUT)
                return false;
            if (!got)
                break;
            auto path = property(obj.Get(), L"Identifier"), name = property(obj.Get(), L"Name");
            auto slash = path.rfind(L"/power/");
            if (slash == wstring::npos)
                continue;
            auto device = path.substr(0, slash);
            int rank = 0;
            if (name == L"cpu package" && device.find(L"cpu") != wstring::npos)
                rank = 4;
            else if (device.find(L"gpu") != wstring::npos || device.find(L"ati") != wstring::npos)
            {
                if (name == L"gpu board power" || name == L"gpu total board power")
                    rank = 3;
                if (name == L"gpu package" || name == L"gpu power" || name == L"gpu total")
                    rank = 2;
            }
            if (!rank)
                continue;
            VARIANT v{}, n{};
            double w = NAN;
            if (SUCCEEDED(obj->Get(L"Value", 0, &v, nullptr, nullptr)) && v.vt != VT_EMPTY &&
                v.vt != VT_NULL && SUCCEEDED(VariantChangeType(&n, &v, 0, VT_R8)))
                w = n.dblVal;
            VariantClear(&v);
            VariantClear(&n);
            if (w > 0 && w <= 1800 && rank > selected[device].first)
                selected[device] = {rank, w};
        }
        double c = 0, g = 0;
        int count = 0;
        for (auto &entry : selected)
        {
            auto [rank, value] = entry.second;
            if (rank == 4)
                c += value;
            else if (rank > 0)
            {
                g += value;
                count++;
            }
        }
        if (c > 0)
            cpu = c;
        if (count == dedicated && count > 0 && g > 0)
            gpu = g;
        return true;
    }
    void fallback(Reading &r, int dedicated)
    {
        if (mono() < nextTry)
            return;
        double c = NAN, g = NAN;
        if (!read(c, g, dedicated))
        {
            service.Reset();
            nextTry = mono() + 30;
            return;
        }
        if (!isfinite(r.cpu) && isfinite(c))
        {
            r.cpu = c;
            r.cpuMode = 2;
        }
        if (!isfinite(r.gpu) && r.gpuMode != 3 && r.gpuMode != 5 && isfinite(g))
        {
            r.gpu = g;
            r.gpuMode = 2;
        }
    }
};
// A strict local bridge for optional external meters. Timestamp is UTC Unix milliseconds.
// A writer must atomically replace a single line, e.g. "1731000000123 62.75".
inline double parseWall(std::string_view input, int64_t now)
{
    while (!input.empty() && strchr("\r\n \t", input.back()))
        input.remove_suffix(1);
    int64_t stamp = 0;
    double watts = NAN;
    auto end = input.data() + input.size();
    auto t = std::from_chars(input.data(), end, stamp);
    if (t.ec != std::errc{} || t.ptr == end || *t.ptr != ' ' || stamp > now + 1500 || stamp < now - 8000)
        return NAN;
    auto w = std::from_chars(t.ptr + 1, end, watts);
    if (w.ec != std::errc{} || w.ptr != end || !isfinite(watts) || watts <= 0 || watts > 10000)
        return NAN;
    return watts;
}
inline double wallInput(const wstring &path, int64_t now)
{
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           nullptr, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
    if (h == INVALID_HANDLE_VALUE)
        return NAN;
    BY_HANDLE_FILE_INFORMATION info{};
    char data[96]{};
    DWORD size = 0;
    bool ok = GetFileInformationByHandle(h, &info) &&
              !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) && !info.nFileSizeHigh &&
              info.nFileSizeLow > 0 && info.nFileSizeLow < sizeof(data) &&
              ReadFile(h, data, sizeof(data), &size, nullptr);
    CloseHandle(h);
    return ok && size ? parseWall({data, size}, now) : NAN;
}
