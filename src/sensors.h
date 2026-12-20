#pragma once
#include <windows.h>
#include <cfgmgr32.h>
#include <winioctl.h>
#include <initguid.h>
#include <emi.h>
#include <poclass.h>
#include <cmath>
#include <string>
#include <vector>
#include <array>
#include <algorithm>
#include <cstdio>
#include <cstdint>
#include <memory>
using std::isfinite;
using std::vector;
using std::wstring;
inline double mono()
{
    LARGE_INTEGER q{}, f{};
    QueryPerformanceCounter(&q);
    QueryPerformanceFrequency(&f);
    return double(q.QuadPart) / double(f.QuadPart);
}
inline vector<wstring> interfaces(GUID g)
{
    ULONG size = 0;
    vector<wstring> v;
    if (CM_Get_Device_Interface_List_SizeW(&size, &g, nullptr, CM_GET_DEVICE_INTERFACE_LIST_PRESENT) !=
            CR_SUCCESS ||
        !size)
        return v;
    vector<wchar_t> s(size + 1);
    if (CM_Get_Device_Interface_ListW(&g, nullptr, s.data(), size, CM_GET_DEVICE_INTERFACE_LIST_PRESENT) ==
        CR_SUCCESS)
        for (auto p = s.data(); *p; p += wcslen(p) + 1)
            v.emplace_back(p);
    return v;
}
struct File
{
    HANDLE h = INVALID_HANDLE_VALUE;
    File() = default;
    File(const File &) = delete;
    File &operator=(const File &) = delete;
    ~File()
    {
        close();
    }
    void close()
    {
        if (h != INVALID_HANDLE_VALUE)
        {
            CloseHandle(h);
            h = INVALID_HANDLE_VALUE;
        }
    }
    bool open(const wstring &path)
    {
        close();
        h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                        OPEN_EXISTING, 0, nullptr);
        return h != INVALID_HANDLE_VALUE;
    }
    bool read(DWORD ioctl, void *out, DWORD olen, void *in = nullptr, DWORD ilen = 0)
    {
        DWORD got = 0;
        return DeviceIoControl(h, ioctl, in, ilen, out, olen, &got, nullptr) && got >= olen;
    }
};
#include "inventory.h"
struct Reading
{
    double cpu = NAN, cores = NAN, igpu = NAN, gpu = NAN, battery = NAN, voltage = NAN, capacity = NAN,
           full = NAN;
    int ac = -1, percent = -1, gpuMode = 0, cpuMode = 0,
        hasBattery = -1; // GPU 1 NVML, 2 LHM, 3 D3, 5 integrated only
};
#include "links.h"
inline void sumPart(double &total, double w)
{
    total = isfinite(total) ? total + w : w;
}
struct Energy : File
{
    vector<wstring> names;
    vector<EMI_CHANNEL_MEASUREMENT_DATA> last, cur;
    bool init(const wstring &path)
    {
        if (!open(path))
            return false;
        EMI_VERSION v{};
        EMI_METADATA_SIZE size{};
        if (!read(IOCTL_EMI_GET_VERSION, &v, sizeof v) ||
            !read(IOCTL_EMI_GET_METADATA_SIZE, &size, sizeof size) || size.MetadataSize > 65536 ||
            size.MetadataSize < 68)
            return false;
        vector<BYTE> data(size.MetadataSize + 8);
        if (!read(IOCTL_EMI_GET_METADATA, data.data(), size.MetadataSize))
            return false;
        const auto end = data.data() + size.MetadataSize;
        if (v.EmiVersion == 1)
        {
            auto m = (EMI_METADATA_V1 *)data.data();
            if (size.MetadataSize < 72 || m->MeasurementUnit != EmiMeasurementUnitPicowattHours)
                return false;
            names.push_back(m->MeteredHardwareName);
        }
        else if (v.EmiVersion == 2)
        {
            auto m = (EMI_METADATA_V2 *)data.data();
            auto c = m->Channels;
            if (!m->ChannelCount || m->ChannelCount > 128)
                return false;
            for (int i = 0; i < m->ChannelCount; i++)
            {
                if ((BYTE *)c + 6 > end || (BYTE *)c + 6 + c->ChannelNameSize > end ||
                    c->MeasurementUnit != EmiMeasurementUnitPicowattHours)
                    return false;
                names.emplace_back(c->ChannelName, wcsnlen(c->ChannelName, c->ChannelNameSize / 2));
                c = EMI_CHANNEL_V2_NEXT_CHANNEL(c);
            }
        }
        else
            return false;
        last.resize(names.size());
        cur.resize(names.size());
        return true;
    }
    bool tick(Reading &a)
    {
        if (!read(IOCTL_EMI_GET_MEASUREMENT, cur.data(), DWORD(cur.size() * sizeof(cur[0]))))
            return false;
        for (size_t i = 0; i < cur.size(); i++)
        {
            auto &p = last[i], &s = cur[i];
            if (!p.AbsoluteTime || s.AbsoluteTime <= p.AbsoluteTime || s.AbsoluteEnergy < p.AbsoluteEnergy)
                continue;
            double dt = (s.AbsoluteTime - p.AbsoluteTime) * 1e-7;
            if (dt < .15 || dt > 35)
                continue;
            double w = (s.AbsoluteEnergy - p.AbsoluteEnergy) * 3.6e-9 / dt;
            if (!(w >= 0 && w < 1800))
                continue;
            const auto n = lower(names[i]);
            if ((n.ends_with(L"_pkg") || n == L"cpu package" || n == L"rapl_package" ||
                 n == L"package power") &&
                w > 0)
            {
                sumPart(a.cpu, w);
                a.cpuMode = 1;
            }
            else if (n.ends_with(L"_pp0"))
                sumPart(a.cores, w);
            else if (n.ends_with(L"_pp1"))
                sumPart(a.igpu, w);
        }
        last.swap(cur);
        return true;
    }
};
struct Battery : File
{
    ULONG tag = 0;
    double next = 0;
    int systemCount = 0;
    BATTERY_INFORMATION info{};
    bool init()
    {
        systemCount = 0;
        auto devices = interfaces(GUID_DEVICE_BATTERY);
        if (devices.size() > 1)
        {
            for (auto &name : devices)
            {
                File f;
                ULONG wait = 0, id = 0;
                BATTERY_INFORMATION data{};
                if (!f.open(name) || !f.read(IOCTL_BATTERY_QUERY_TAG, &id, sizeof id, &wait, sizeof wait) ||
                    !id)
                    continue;
                BATTERY_QUERY_INFORMATION q{id, BatteryInformation, 0};
                if (f.read(IOCTL_BATTERY_QUERY_INFORMATION, &data, sizeof data, &q, sizeof q) &&
                    (data.Capabilities & BATTERY_SYSTEM_BATTERY))
                    systemCount++;
            }
            if (systemCount > 1)
                return false;
        }
        for (auto &name : devices)
        {
            ULONG wait = 0;
            if (!open(name) || !read(IOCTL_BATTERY_QUERY_TAG, &tag, sizeof tag, &wait, sizeof wait) || !tag)
                continue;
            BATTERY_QUERY_INFORMATION q{tag, BatteryInformation, 0};
            if (read(IOCTL_BATTERY_QUERY_INFORMATION, &info, sizeof info, &q, sizeof q) &&
                (info.Capabilities & BATTERY_SYSTEM_BATTERY))
                return true;
        }
        close();
        return false;
    }
    void tick(Reading &a)
    {
        SYSTEM_POWER_STATUS sys{};
        if (GetSystemPowerStatus(&sys))
        {
            if (sys.ACLineStatus <= 1)
                a.ac = sys.ACLineStatus;
            if (sys.BatteryLifePercent <= 100)
                a.percent = sys.BatteryLifePercent;
            if (sys.BatteryFlag != 255)
                a.hasBattery = (sys.BatteryFlag & 128) ? 0 : 1;
        }
        if (a.hasBattery == 0)
        {
            a.percent = -1;
            if (a.ac < 0)
                a.ac = 1;
            return;
        }
        if (h == INVALID_HANDLE_VALUE && (mono() < next || !init()))
        {
            if (mono() >= next)
                next = mono() + 15;
            return; // Multiple system batteries cannot safely use a single pack as the total.
        }
        a.hasBattery = 1;
        BATTERY_WAIT_STATUS wait{tag, 0, 0, 0, 0};
        BATTERY_STATUS st{};
        if (!read(IOCTL_BATTERY_QUERY_STATUS, &st, sizeof st, &wait, sizeof wait))
        {
            close();
            return;
        }
        int online = (st.PowerState & BATTERY_POWER_ON_LINE) ? 1 : 0;
        if (a.ac >= 0 && a.ac != online)
        {
            a.ac = -1;
            return;
        }
        a.ac = online;
        if (st.Voltage && st.Voltage < 100000)
            a.voltage = st.Voltage * .001;
        if (info.Capabilities & BATTERY_CAPACITY_RELATIVE)
            return;
        if (info.FullChargedCapacity && info.FullChargedCapacity != BATTERY_UNKNOWN_CAPACITY)
            a.full = info.FullChargedCapacity * .001;
        if (st.Capacity != BATTERY_UNKNOWN_CAPACITY)
            a.capacity = st.Capacity * .001;
        if (st.Rate >= -350000 && st.Rate <= 350000)
        {
            if (!st.Rate && (!online || (st.PowerState & (BATTERY_DISCHARGING | BATTERY_CHARGING))))
                return;
            if (st.Rate > 0 && (st.PowerState & BATTERY_DISCHARGING))
                return;
            if (st.Rate < 0 && (st.PowerState & BATTERY_CHARGING))
                return;
            a.battery = st.Rate * .001;
        }
    }
};
struct Nvidia
{
    HMODULE lib = nullptr;
    void *device = nullptr;
    int (*start)() = nullptr, (*stop)() = nullptr, (*get)(unsigned, void **) = nullptr,
        (*power)(void *, unsigned *) = nullptr;
    double nextTry = 0;
    unsigned mw = 0;
    DEVINST devnode = 0;
    int state()
    {
        if (!devnode)
        {
            ULONG length = 0;
            const ULONG flags = CM_GETIDLIST_FILTER_ENUMERATOR | CM_GETIDLIST_FILTER_PRESENT;
            if (CM_Get_Device_ID_List_SizeW(&length, L"PCI", flags) != CR_SUCCESS)
                return -1;
            vector<wchar_t> ids(length + 1);
            if (CM_Get_Device_ID_ListW(L"PCI", ids.data(), length, flags) != CR_SUCCESS)
                return -1;
            for (auto p = ids.data(); *p; p += wcslen(p) + 1)
            {
                if (_wcsnicmp(p, L"PCI\\VEN_10DE", 12))
                    continue;
                DEVINST d{};
                wchar_t cls[64]{};
                ULONG len = sizeof cls;
                if (!CM_Locate_DevNodeW(&d, p, CM_LOCATE_DEVNODE_NORMAL) &&
                    !CM_Get_DevNode_Registry_PropertyW(d, CM_DRP_CLASS, nullptr, cls, &len, 0) &&
                    !_wcsicmp(cls, L"Display"))
                {
                    devnode = d;
                    break;
                }
            }
        }
        CM_POWER_DATA pd{};
        ULONG len = sizeof pd;
        if (!devnode ||
            CM_Get_DevNode_Registry_PropertyW(devnode, CM_DRP_DEVICE_POWER_DATA, nullptr, &pd, &len, 0))
        {
            devnode = 0;
            return -1;
        }
        return int(pd.PD_MostRecentPowerState);
    }
    void reset()
    {
        if (device && stop)
            stop();
        device = nullptr;
        if (lib)
        {
            FreeLibrary(lib);
            lib = nullptr;
        }
    }
    ~Nvidia()
    {
        reset();
    }
    bool init()
    {
        lib = LoadLibraryExW(L"nvml.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (!lib)
            return false;
#pragma warning(push)
#pragma warning(disable : 4191)
#define FN(x, name) x = reinterpret_cast<decltype(x)>(GetProcAddress(lib, "nvml" #name))
        FN(start, Init_v2);
        FN(stop, Shutdown);
        FN(get, DeviceGetHandleByIndex_v2);
        FN(power, DeviceGetPowerUsage);
#undef FN
#pragma warning(pop)
        if (!start || !stop || !get || !power || start())
            return false;
        if (get(0, &device))
        {
            device = nullptr;
            stop();
            return false;
        }
        return true;
    }
    void tick(Reading &a, bool enabled = true)
    {
        if (!enabled)
        {
            reset();
            a.gpuMode = 4;
            return;
        }
        if (state() == PowerDeviceD3)
        {
            reset();
            a.gpuMode = 3;
            return;
        }
        if (mono() < nextTry)
            return;
        if (!device && !init())
        {
            reset();
            nextTry = mono() + 30;
            return;
        }
        // On the development laptop, the cumulative energy counter disagreed with
        // the averaged power API even at constant idle. Only use the latter.
        mw = 0;
        if (!power(device, &mw) && mw && mw < 1800000)
        {
            a.gpu = mw * .001;
            a.gpuMode = 1;
        }
        else
        {
            reset();
            nextTry = mono() + 10;
        }
    }
};
struct Sensors
{
    Nvidia nv;
    Battery battery;
    Inventory machine;
    Lhm bridge;
    bool initialized = false;
    bool allowLhm = false;
    void inspect()
    {
        machine.inspect();
        initialized = true;
    }
    vector<std::unique_ptr<Energy>> channels;
    double next = 0;
    void discover()
    {
        channels.clear();
        for (auto &path : interfaces(GUID_DEVICE_ENERGY_METER))
        {
            auto e = std::make_unique<Energy>();
            if (e->init(path))
                channels.push_back(std::move(e));
        }
        next = mono() + 15;
    }
    Reading sample(bool gpu = true)
    {
        Reading a;
        if (!initialized)
            inspect();
        if (channels.empty() && mono() >= next)
            discover();
        bool bad = false;
        for (auto &e : channels)
            if (!e->tick(a))
                bad = true;
        if (bad)
        {
            channels.clear();
            next = 0;
        }
        battery.tick(a);
        if (machine.integratedOnly())
        {
            nv.reset();
            a.gpuMode = 5;
        }
        else if (machine.nvidia == 1 && !machine.other)
            nv.tick(a, gpu);
        else
            nv.reset();
        if (allowLhm && (!isfinite(a.cpu) || (!isfinite(a.gpu) && a.gpuMode != 3 && a.gpuMode != 5)))
            bridge.fallback(a, machine.reliable ? machine.nvidia + machine.other : 0);
        else
            bridge.service.Reset();
        return a;
    }
    void reset()
    {
        channels.clear();
        next = 0;
        battery.close();
        battery.next = 0;
        nv.reset();
        nv.nextTry = 0;
        bridge.service.Reset();
        bridge.nextTry = 0;
        initialized = false;
    }
};
