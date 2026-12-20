#include "engine.h"
#include <knownfolders.h>
#include <shellapi.h>
#include <strsafe.h>
using namespace ps;
namespace
{
constexpr UINT TrayMsg = WM_APP + 10, Command = WM_APP + 11, Route = WM_APP + 12;
constexpr int Show = 1, Mini = 2, Bills = 3, Settings = 4, Reload = 5, Quit = 6, Flush = 7, Devices = 8;
UINT recreate = 0;
wstring home, folder, wclass, mapName;
bool lab = false, stopping = false, hasTray = false;
HWND hwnd = nullptr;
HANDLE panel = nullptr;
DWORD panelPID = 0;
HICON baseIcon = nullptr;
NOTIFYICONDATAW tray{};
Sensors hw;
Config cfg;
Ledger ledger;
Shared *view = nullptr;
Frame last;
double tickAt = 0;
int notified = 0, notificationMonth = 0;
bool hardwareDirty = false;
int sessionStart = 1;
int interval = 1;
int previousPeriod = 1;
HICON numeric(int number, bool measured)
{
    const int s = 48;
    BITMAPINFO b{};
    b.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    b.bmiHeader.biWidth = s;
    b.bmiHeader.biHeight = -s;
    b.bmiHeader.biPlanes = 1;
    b.bmiHeader.biBitCount = 32;
    b.bmiHeader.biCompression = BI_RGB;
    HDC dc = CreateCompatibleDC(nullptr);
    unsigned *px = nullptr;
    auto img = CreateDIBSection(dc, &b, DIB_RGB_COLORS, (void **)&px, nullptr, 0);
    if (!dc || !img || !px)
    {
        if (img)
            DeleteObject(img);
        if (dc)
            DeleteDC(dc);
        return nullptr;
    }
    auto old = SelectObject(dc, img);
    ZeroMemory(px, s * s * 4);
    auto font =
        CreateFontW(number > 99 ? -29 : -36, 0, 0, 0, FW_BOLD, 0, 0, 0, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                    CLIP_DEFAULT_PRECIS, ANTIALIASED_QUALITY, DEFAULT_PITCH, L"Segoe UI");
    auto oldfont = SelectObject(dc, font);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, RGB(255, 255, 255));
    wchar_t str[16];
    swprintf_s(str, L"%d", number);
    RECT box{0, -2, s, s};
    DrawTextW(dc, str, -1, &box, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX | DT_NOCLIP);
    GdiFlush();
    for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            auto &p = px[y * s + x];
            int l = int(p & 255);
            int a = std::max(0, std::abs(2 * x - 47) - 28), d = std::max(0, std::abs(2 * y - 47) - 28);
            if (a * a + d * d > 400)
            {
                p = 0;
                continue;
            }
            int red = measured ? 0 : 12 + y, green = measured ? 125 : 111 - y, blue = measured ? 97 : 230;
            auto color = [&](int c) { return c + (255 - c) * l / 255; };
            p = 0xff000000 | (color(red) << 16) | (color(green) << 8) | color(blue);
        }
    SelectObject(dc, oldfont);
    SelectObject(dc, old);
    DeleteObject(font);
    DeleteDC(dc);
    unsigned char bits[s * 8]{};
    HBITMAP mask = CreateBitmap(s, s, 1, 1, bits);
    ICONINFO ii{TRUE, 0, 0, mask, img};
    auto result = CreateIconIndirect(&ii);
    DeleteObject(mask);
    DeleteObject(img);
    return result;
}
wstring wfmt(double v)
{
    if (!isfinite(v))
        return L"—";
    wchar_t buf[32];
    swprintf_s(buf, L"%.1f W", v);
    return buf;
}
void updateTray(bool force = false)
{
    if (lab)
        return;
    static int old = -999;
    int value = cfg.tray && isfinite(last.load) ? int(std::round(last.load)) : -1;
    const int key = value + (last.kind == 2 ? 1000 : 0);
    tray.cbSize = sizeof tray;
    tray.hWnd = hwnd;
    tray.uID = 1;
    tray.uFlags = NIF_MESSAGE | NIF_TIP | NIF_SHOWTIP;
    tray.uCallbackMessage = TrayMsg;
    HICON icon = nullptr;
    if (force || !hasTray || old != key)
    {
        if (value >= 0)
            icon = numeric(value, last.kind == 2);
        tray.hIcon = icon ? icon : baseIcon;
        tray.uFlags |= NIF_ICON;
        old = key;
    }
    wchar_t bill[48]{};
    if (cfg.price < 0)
        StringCchCopyW(bill, 48, L"请设置电价");
    else if (ledger.today.wallSecs <= 0)
        StringCchCopyW(bill, 48, L"计费数据不足");
    else
        StringCchPrintfW(bill, 48, L"今日约 ¥%.4f", ledger.today.cost);
    StringCchPrintfW(tray.szTip, ARRAYSIZE(tray.szTip),
                     L"PowerSankey · %s\n整机 %s  ·  %s\nCPU %s  /  GPU %s\n插座 %s%s  ·  %s%s",
                     last.ac == 1   ? L"已接电源"
                     : last.ac == 0 ? L"电池供电"
                                    : L"读取中",
                     wfmt(last.load).c_str(),
                     last.kind == 2 ? L"电池实测"
                     : last.kind    ? L"估算"
                                    : L"数据不足",
                     wfmt(last.cpu).c_str(), wfmt(last.gpu).c_str(),
                     last.wallMode == 1 ? L"外部 "
                     : last.ac == 1     ? L"≈ "
                                        : L"",
                     wfmt(last.wall).c_str(), bill, ledger.ok ? L"" : L" · 存储异常");
    if (Shell_NotifyIconW(hasTray ? NIM_MODIFY : NIM_ADD, &tray))
    {
        if (!hasTray)
        {
            tray.uVersion = NOTIFYICON_VERSION_4;
            Shell_NotifyIconW(NIM_SETVERSION, &tray);
        }
        hasTray = true;
    }
    else
        hasTray = false;
    if (icon)
        DestroyIcon(icon);
}
bool alive()
{
    if (panel && WaitForSingleObject(panel, 0) == WAIT_OBJECT_0)
    {
        CloseHandle(panel);
        panel = nullptr;
        panelPID = 0;
    }
    return panel != nullptr;
}
void schedule(int seconds)
{
    interval = seconds;
    SetCoalescableTimer(hwnd, 1, seconds * 1000, nullptr, seconds == 1 ? 20 : 100);
}
void openPanel(int page)
{
    if (alive())
    {
        AllowSetForegroundWindow(panelPID);
        EnumWindows(
            [](HWND h, LPARAM p) -> BOOL {
                DWORD id{};
                GetWindowThreadProcessId(h, &id);
                if (id == panelPID && IsWindowVisible(h))
                    PostMessageW(h, Route, p, 0);
                return TRUE;
            },
            page);
        return;
    }
    wstring path = folder + L"\\panel\\PowerSankey.Panel.exe";
    if (GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES)
        path = folder + L"\\PowerSankey.Panel.exe";
    wstring args = L"\"" + path + L"\" " + std::to_wstring(page);
    STARTUPINFOW si{sizeof si};
    PROCESS_INFORMATION pi{};
    if (CreateProcessW(path.c_str(), args.data(), nullptr, nullptr, FALSE, 0, nullptr, folder.c_str(), &si,
                       &pi))
    {
        CloseHandle(pi.hThread);
        panel = pi.hProcess;
        panelPID = pi.dwProcessId;
        AllowSetForegroundWindow(panelPID);
        schedule(1);
    }
    else if (!lab)
        MessageBoxW(hwnd, L"找不到界面程序，请检查安装目录中的 PowerSankey.Panel.exe。", L"PowerSankey",
                    MB_OK | MB_ICONERROR);
}
void checkBudget()
{
    if (!cfg.budget || !cfg.notifications || !ledger.ok || !cfg.price)
        return;
    if (notificationMonth != ledger.day / 100)
    {
        notificationMonth = ledger.day / 100;
        notified = 0;
    }
    int level = ledger.month.cost * 100 >= cfg.budget        ? 100
                : ledger.month.cost * 100 >= cfg.budget * .8 ? 80
                                                             : 0;
    if (level <= notified)
        return;
    notified = level;
    if (level == 100)
        ledger.db.alert(notificationMonth, 80);
    if (!ledger.db.alert(notificationMonth, level) || lab || !hasTray)
        return;
    NOTIFYICONDATAW n{};
    n.cbSize = sizeof n;
    n.hWnd = hwnd;
    n.uID = 1;
    n.uFlags = NIF_INFO;
    n.dwInfoFlags = NIIF_INFO | NIIF_NOSOUND;
    StringCchPrintfW(n.szInfoTitle, ARRAYSIZE(n.szInfoTitle), L"PowerSankey · 月度用电预算已达 %d%%", level);
    StringCchPrintfW(n.szInfo, ARRAYSIZE(n.szInfo), L"本月预估费用 ¥%.2f，预算 ¥%.2f。", ledger.month.cost,
                     cfg.budget / 100.);
    Shell_NotifyIconW(NIM_MODIFY, &n);
}
void publish(bool add)
{
    StringCchCopyNW(view->device, 128, hw.machine.pc.c_str(), 127);
    StringCchCopyNW(view->processor, 128, hw.machine.cpu.c_str(), 127);
    StringCchCopyNW(view->graphics, 128, hw.machine.gpu.c_str(), 127);
    StringCchCopyNW(view->integrated, 128, hw.machine.integrated.c_str(), 127);
    view->day = ledger.day;
    view->dbOK = ledger.ok;
    view->interval = interval;
    view->today = ledger.today;
    view->month = ledger.month;
    view->session = ledger.session;
    view->pending = ledger.pending;
    view->config = cfg;
    if (add)
    {
        view->ring[view->index] = last;
        view->index = (view->index + 1) % Ring;
        view->count = std::min(view->count + 1, Ring);
    }
    InterlockedIncrement(&view->seq);
}
void tick()
{
    double begin = mono();
    if (tickAt > 0 && begin - tickAt < .35)
        return;
    int limit = std::max(interval, previousPeriod);
    if (tickAt > 0 && begin - tickAt > limit * 2 + 2)
        hw.reset();
    if (hardwareDirty)
    {
        hw.reset();
        hardwareDirty = false;
    }
    hw.allowLhm = cfg.lhm == 1;
    auto r = hw.sample();
    auto now = utcMs();
    auto f = model(r, cfg, now, cfg.wall ? wallInput(home + L"\\wall-watts.txt", now) : NAN);
    f.seconds = validInterval(begin - tickAt, last.time, now, limit);
    tickAt = begin;
    int next = alive() ? 1 : cfg.interval;
    if (interval != next)
        schedule(next);
    previousPeriod = interval;
    InterlockedIncrement(&view->seq);
    ledger.integrate(last, f, cfg);
    if (sessionStart)
    {
        ledger.db.event(now, 1, f.load);
        sessionStart = 0;
    }
    if (last.time && last.ac != f.ac && f.ac >= 0)
        ledger.db.event(now, f.ac == 1 ? 2 : 3, f.load);
    if (last.time && last.wallMode != f.wallMode && cfg.wall)
        ledger.db.event(now, f.wallMode == 1 ? 7 : 8, f.wall);
    if (last.time && !f.seconds && begin > 5 && tickAt != 0)
        ledger.db.event(now, 9, f.load);
    last = f;
    publish(true);
    updateTray();
    checkBudget();
}
void save(bool reload = false)
{
    // Finish the previous rate interval before accepting a new tariff.
    if (reload && tickAt > 0 && mono() - tickAt > .35)
        tick();
    InterlockedIncrement(&view->seq);
    ledger.save();
    if (reload)
    {
        auto previous = cfg;
        cfg = Config::load(home + L"\\settings.ini");
        if (cfg.price != previous.price)
            ledger.db.event(utcMs(), 6, NAN);
        if (cfg.budget != previous.budget)
            notified = 0;
        schedule(alive() ? 1 : cfg.interval);
    }
    publish(false);
    if (reload)
        updateTray(true);
}
void menu()
{
    HMENU m = CreatePopupMenu();
    auto item = [&](int v, LPCWSTR label) { AppendMenuW(m, MF_STRING, v, label); };
    item(Show, L"实时功耗");
    item(Mini, L"桌面悬浮窗");
    item(Bills, L"用电与电费");
    item(Devices, L"传感器");
    item(Settings, L"设置");
    AppendMenuW(m, MF_SEPARATOR, 0, nullptr);
    item(Quit, L"退出并停止计量");
    SetMenuDefaultItem(m, Show, FALSE);
    POINT p;
    GetCursorPos(&p);
    SetForegroundWindow(hwnd);
    int choice =
        TrackPopupMenu(m, TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY, p.x, p.y, 0, hwnd, nullptr);
    DestroyMenu(m);
    PostMessageW(hwnd, WM_NULL, 0, 0);
    if (choice)
        PostMessageW(hwnd, Command, choice, 0);
}
void end()
{
    if (stopping)
        return;
    if (tickAt > 0 && mono() - tickAt > .35)
        tick();
    stopping = true;
    KillTimer(hwnd, 1);
    save();
    ledger.db.event(utcMs(), 10, last.load);
    if (hasTray)
        Shell_NotifyIconW(NIM_DELETE, &tray);
    if (alive())
    {
        EnumWindows(
            [](HWND h, LPARAM) -> BOOL {
                DWORD id{};
                GetWindowThreadProcessId(h, &id);
                if (id == panelPID && IsWindowVisible(h))
                    PostMessageW(h, WM_CLOSE, 0, 0);
                return TRUE;
            },
            0);
        CloseHandle(panel);
        panel = nullptr;
    }
    PostQuitMessage(0);
}
LRESULT CALLBACK handler(HWND window, UINT msg, WPARAM w, LPARAM l)
{
    if (!hwnd || !view)
        return DefWindowProcW(window, msg, w, l);
    if (recreate && msg == recreate)
    {
        hasTray = false;
        updateTray(true);
        return 0;
    }
    switch (msg)
    {
    case WM_TIMER:
        if (w == 1 && !stopping)
            tick();
        return 0;
    case TrayMsg:
        switch (LOWORD(l))
        {
        case NIN_SELECT:
        case NIN_KEYSELECT:
            openPanel(Show);
            break;
        case WM_CONTEXTMENU:
            menu();
            break;
        }
        return 0;
    case Command:
        if (w == Reload)
            save(true);
        else if (w == Flush)
            save();
        else if (w == Quit)
            end();
        else if ((w >= Show && w <= Settings) || w == Devices)
            openPanel((int)w);
        return 1;
    case WM_DISPLAYCHANGE:
        hardwareDirty = true;
        break;
    case WM_POWERBROADCAST:
        if (w == PBT_APMSUSPEND)
        {
            if (tickAt > 0 && mono() - tickAt > .35)
                tick();
            save();
            ledger.db.event(utcMs(), 4, last.load);
            tickAt = 0;
            hw.reset();
        }
        else if (w == PBT_APMRESUMEAUTOMATIC || w == PBT_APMRESUMESUSPEND)
        {
            if (w == PBT_APMRESUMEAUTOMATIC)
                ledger.db.event(utcMs(), 5, NAN);
            tickAt = 0;
            hw.reset();
            schedule(1);
        }
        else if (w == PBT_APMPOWERSTATUSCHANGE && mono() - tickAt > .4)
            tick();
        return TRUE;
    case WM_QUERYENDSESSION:
        save();
        return TRUE;
    case WM_ENDSESSION:
        if (w)
            end();
        return 0;
    case WM_CLOSE:
        end();
        return 0;
    }
    return DefWindowProcW(window, msg, w, l);
}
} // namespace
int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR cmd, int)
{
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    HRESULT com = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    wchar_t path[32768];
    GetModuleFileNameW(nullptr, path, ARRAYSIZE(path));
    folder = std::filesystem::path(path).parent_path().wstring();
    wchar_t test[16]{};
    lab = GetEnvironmentVariableW(L"PSK_LAB", test, 16) == 1 && test[0] == L'1';
    wclass = lab ? L"PSK.Watts.Lab" : L"PSK.Watts";
    mapName = L"Local\\" + wclass + L".Data2";
    int page = Show;
    if (!_wcsicmp(cmd, L"--background"))
        page = 0;
    if (!_wcsicmp(cmd, L"--mini"))
        page = Mini;
    if (!_wcsicmp(cmd, L"--settings"))
        page = Settings;
    if (!_wcsicmp(cmd, L"--bill"))
        page = Bills;
    if (!_wcsicmp(cmd, L"--sensors"))
        page = Devices;
    if (!_wcsicmp(cmd, L"--quit"))
        page = Quit;
    HANDLE mutex = CreateMutexW(nullptr, TRUE, (L"Local\\" + wclass + L".Singleton").c_str());
    if (!mutex)
        return 1;
    if (GetLastError() == ERROR_ALREADY_EXISTS)
    {
        if (!page)
            return 0;
        for (int i = 0; i < 50; i++)
        {
            if (auto dest = FindWindowW(wclass.c_str(), nullptr))
            {
                DWORD id = 0;
                GetWindowThreadProcessId(dest, &id);
                AllowSetForegroundWindow(id);
                PostMessageW(dest, Command, page, 0);
                return 0;
            }
            Sleep(60);
        }
        return 1;
    }
    if (page == Quit)
        return 0;
    PWSTR local = nullptr;
    if (FAILED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &local)))
        return 2;
    home = lab ? folder + L"\\lab" : wstring(local) + L"\\PowerSankey";
    CoTaskMemFree(local);
    std::error_code ec;
    std::filesystem::create_directories(home, ec);
    cfg = Config::load(home + L"\\settings.ini");
    auto mapping =
        CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0, sizeof(Shared), mapName.c_str());
    if (!mapping)
        return 3;
    view = (Shared *)MapViewOfFile(mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(Shared));
    if (!view)
        return 4;
    new (view) Shared;
    view->pid = (int)GetCurrentProcessId();
    view->started = utcMs();
    ledger.start(home + L"\\energy.sqlite", view->started);
    WNDCLASSW wc{};
    wc.hInstance = instance;
    wc.lpszClassName = wclass.c_str();
    wc.lpfnWndProc = handler;
    RegisterClassW(&wc);
    hwnd = CreateWindowExW(WS_EX_TOOLWINDOW, wclass.c_str(), L"PowerSankey Meter", WS_POPUP, 0, 0, 0, 0,
                           nullptr, nullptr, instance, nullptr);
    if (!hwnd)
        return 5;
    baseIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
    recreate = RegisterWindowMessageW(L"TaskbarCreated");
    schedule(1);
    tick();
    if (page)
        openPanel(page);
    MSG msg{};
    while (GetMessageW(&msg, nullptr, 0, 0) > 0)
    {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    DestroyWindow(hwnd);
    hwnd = nullptr;
    UnmapViewOfFile(view);
    view = nullptr;
    CloseHandle(mapping);
    ledger.db.close();
    hw.reset();
    if (SUCCEEDED(com))
        CoUninitialize();
    ReleaseMutex(mutex);
    CloseHandle(mutex);
    return 0;
}
