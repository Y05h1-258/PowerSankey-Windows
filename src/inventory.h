#pragma once
#include <dxcore.h>
#include <wrl/client.h>
#include <cwctype>
#include <string_view>
using Microsoft::WRL::ComPtr;
inline wstring lower(wstring name)
{
    for (auto &c : name)
        c = (wchar_t)towlower(c);
    return name;
}
inline wstring clean(wstring s)
{
    while (!s.empty() && iswspace(s.back()))
        s.pop_back();
    while (!s.empty() && iswspace(s.front()))
        s.erase(0, 1);
    auto n = lower(s);
    for (auto p : {L"to be filled", L"default string", L"system product", L"o.e.m.", L"not applicable",
                   L"invalid", L"unknown", L"not specified"})
        if (n.find(p) != wstring::npos)
            return {};
    return s;
}
inline wstring reg(const wchar_t *path, const wchar_t *name)
{
    wchar_t text[256]{};
    DWORD n = sizeof(text);
    if (RegGetValueW(HKEY_LOCAL_MACHINE, path, name, RRF_RT_REG_SZ, nullptr, text, &n) != ERROR_SUCCESS)
        return {};
    return clean(text);
}
inline wstring wide(const char *str)
{
    int n = MultiByteToWideChar(CP_UTF8, 0, str, -1, nullptr, 0);
    if (n < 2)
        return {};
    wstring x(n, 0);
    MultiByteToWideChar(CP_UTF8, 0, str, -1, x.data(), n);
    x.pop_back();
    return clean(x);
}
struct Inventory
{
    wstring pc, cpu, gpu, integrated;
    int nvidia = 0, other = 0;
    bool reliable = false;
    static void append(wstring &base, const wstring &piece)
    {
        if (piece.empty())
            return;
        if (!base.empty())
            base += L" + ";
        base += piece;
    }
    bool dx(HMODULE dxcore)
    {
        using Create = HRESULT(WINAPI *)(REFIID, void **);
#pragma warning(push)
#pragma warning(disable : 4191)
        auto create = reinterpret_cast<Create>(GetProcAddress(dxcore, "DXCoreCreateAdapterFactory"));
#pragma warning(pop)
        ComPtr<IDXCoreAdapterFactory> factory;
        if (!create || FAILED(create(IID_PPV_ARGS(&factory))))
            return false;
        ComPtr<IDXCoreAdapterList> list;
        if (FAILED(
                factory->CreateAdapterList(1, &DXCORE_ADAPTER_ATTRIBUTE_D3D11_GRAPHICS, IID_PPV_ARGS(&list))))
            return false;
        int present = 0;
        bool cleanList = true;
        for (uint32_t i = 0; i < list->GetAdapterCount(); ++i)
        {
            ComPtr<IDXCoreAdapter> a;
            if (FAILED(list->GetAdapter(i, IID_PPV_ARGS(&a))))
            {
                cleanList = false;
                continue;
            }
            using P = DXCoreAdapterProperty;
            bool hardware = false, igpu = false;
            DXCoreHardwareID id{};
            if (FAILED(a->GetProperty(P::IsHardware, &hardware)) || !hardware)
                continue;
            if (FAILED(a->GetProperty(P::HardwareID, &id)) || FAILED(a->GetProperty(P::IsIntegrated, &igpu)))
            {
                cleanList = false;
                continue;
            }
            if (id.vendorID == 0x1414 || id.vendorID == 0)
                continue;
            size_t n = 0;
            wstring name;
            if (SUCCEEDED(a->GetPropertySize(P::DriverDescription, &n)) && n && n < 8192)
            {
                vector<char> buf(n + 1);
                if (SUCCEEDED(a->GetProperty(P::DriverDescription, n, buf.data())))
                    name = wide(buf.data());
            }
            if (name.empty())
                name = L"GPU";
            present++;
            if (igpu)
                append(integrated, name);
            else
            {
                append(gpu, name);
                if (id.vendorID == 0x10de)
                    nvidia++;
                else
                    other++;
            }
        }
        return present > 0 && cleanList;
    }
    void inspect()
    {
        *this = Inventory{};
        const wchar_t *bios = L"HARDWARE\\DESCRIPTION\\System\\BIOS";
        pc = reg(bios, L"SystemProductName");
        cpu = reg(L"HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", L"ProcessorNameString");
        if (pc.empty())
            pc = reg(bios, L"SystemFamily");
        if (pc.empty())
            pc = L"Windows PC";
        if (cpu.empty())
        {
#if defined(_M_ARM64)
            cpu = L"ARM64";
#else
            cpu = L"CPU";
#endif
        }
        auto core = LoadLibraryExW(L"dxcore.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (core)
        {
            reliable = dx(core);
            FreeLibrary(core);
        }
        if (!reliable && gpu.empty() && integrated.empty())
        {
            DISPLAY_DEVICEW d{};
            d.cb = sizeof d;
            for (DWORD i = 0; EnumDisplayDevicesW(nullptr, i, &d, 0); ++i)
            {
                auto name = clean(d.DeviceString);
                if (!lower(d.DeviceID).starts_with(L"pci\\"))
                    continue;
                if (lower(name).find(L"nvidia") != wstring::npos)
                {
                    if (!nvidia)
                        gpu = name;
                    nvidia = 1;
                }
                else if (integrated.empty())
                    integrated = name;
            }
        }
    }
    bool integratedOnly() const
    {
        return reliable && !integrated.empty() && !nvidia && !other;
    }
};
