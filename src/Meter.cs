global using System;
global using System.Runtime.InteropServices;
global using System.IO;
global using System.IO.MemoryMappedFiles;
global using System.Collections.Generic;
global using System.Linq;
global using System.Globalization;
global using System.Diagnostics;
global using System.Threading;
global using System.Text;
global using Microsoft.Win32;
global using static System.Math;
global using static Watts.Values;
namespace Watts;

[StructLayout(LayoutKind.Sequential)]
struct Frame
{
    public long Time;
    public double Cpu, Cores, Igpu, Gpu, Battery, Voltage, Capacity, Full, Other, Load, Adapter, Wall, Seconds;
    public int Ac, Percent, GpuMode, Kind, CpuMode, HasBattery, WallMode, Reserved;
    public readonly bool Integrated => GpuMode == 5;
    public readonly bool FromMeter => WallMode == 1;
    public readonly string GridPower => Ac == 0 ? "插座  0 W" : FromMeter ? "外部电表  " + WattsOf(Wall) : WallMode == -1 ? "电表数据中断" : double.IsFinite(Wall) ? "插座估算  " + WattsOf(Wall) : "插座暂无数据";
    public readonly bool Direct => Kind == 2;
    public readonly string Source => Ac == 0 ? "电池供电" : Ac != 1 ? "电源未知" : Battery > 0 ? "正在充电" : Battery < 0 ? "混合供电" : "已接电源";
    public readonly string State => Kind switch { 1 => "估算", 2 => "电池实测", 3 => "估算", 4 => "估算", 5 => "推算", _ => "缺读数" };
    public readonly string GpuName => Integrated ? "无独显" : GpuMode == 3 ? "已休眠" : WattsOf(Gpu);
    public readonly string BatteryName => !double.IsFinite(Battery) ? "暂无读数" : Battery == 0 ? "未充放电" : (Battery < 0 ? "放电 " : "充电 ") + WattsOf(Abs(Battery));
    public readonly bool Mismatch => Full > 0 && Percent >= 0 && Abs(Capacity * 100 / Full - Percent) > 3;
    public readonly double Get(int mode) => mode switch { 1 => Wall, 2 => Cpu, 3 => Gpu, _ => Load };
    public static Frame Blank => new() { Ac = -1, HasBattery = -1, Percent = -1, Cpu = double.NaN, Cores = double.NaN, Igpu = double.NaN, Gpu = double.NaN, Battery = double.NaN, Voltage = double.NaN, Capacity = double.NaN, Full = double.NaN, Other = double.NaN, Load = double.NaN, Adapter = double.NaN, Wall = double.NaN };
}
[StructLayout(LayoutKind.Sequential)]
struct Totals
{
    public double Seconds, LoadSecs, WallSecs, BatSecs, LoadWh, WallWh, BatteryWh, Cost, CpuWh, GpuWh, Peak, WallPeak, ChargeWh, CpuSecs, GpuSecs, AcSecs;
    public readonly double Avg => LoadSecs > 0 ? 3600 * LoadWh / LoadSecs : double.NaN;
    public readonly string Bill => WallSecs > 0 ? "¥" + Cost.ToString("F4") : "—";
    public readonly string Energy => WallSecs > 0 ? Wh(WallWh) : "—";
    public static Totals operator +(Totals x, Totals y) => new()
    {
        Seconds = x.Seconds + y.Seconds,
        LoadSecs = x.LoadSecs + y.LoadSecs,
        WallSecs = x.WallSecs + y.WallSecs,
        BatSecs = x.BatSecs + y.BatSecs,
        LoadWh = x.LoadWh + y.LoadWh,
        WallWh = x.WallWh + y.WallWh,
        BatteryWh = x.BatteryWh + y.BatteryWh,
        Cost = x.Cost + y.Cost,
        CpuWh = x.CpuWh + y.CpuWh,
        GpuWh = x.GpuWh + y.GpuWh,
        Peak = Max(x.Peak, y.Peak),
        WallPeak = Max(x.WallPeak, y.WallPeak),
        ChargeWh = x.ChargeWh + y.ChargeWh,
        CpuSecs = x.CpuSecs + y.CpuSecs,
        GpuSecs = x.GpuSecs + y.GpuSecs,
        AcSecs = x.AcSecs + y.AcSecs
    };
}
[StructLayout(LayoutKind.Sequential)]
struct Row
{
    public int Day, Slot, Price, Base, Eff, Charge;
    public Totals Data;
    public int External, Pad;
    public readonly DateTime Date => DateTime.ParseExact(Day.ToString(), "yyyyMMdd", CultureInfo.InvariantCulture).AddMinutes(Slot * 5);
    public readonly string Key => $"{Day}/{Slot}/{Price}/{Base}/{Eff}/{Charge}/{External}";
}
[StructLayout(LayoutKind.Sequential)]
struct Info
{
    public int Sequence, Version, Next, Count, Day, DB, Interval, PID;
    public Totals Today, Month, Session;
    public Row Pending;
    public int Price, Base, Eff, IntervalSetting, Charge, Tray, Budget, Lhm, Wall, Notifications;
    public long Started;
}
static class Values
{
    public static bool Lab = Environment.GetEnvironmentVariable("PSK_LAB") == "1";
    public static string Folder = LocateFolder();
    static string LocateFolder()
    {
        var bin = new DirectoryInfo(AppContext.BaseDirectory);
        if (bin.Name.Equals("panel", StringComparison.OrdinalIgnoreCase) && bin.Parent != null && File.Exists(Path.Combine(bin.Parent.FullName, "PowerSankey.exe"))) return bin.Parent.FullName;
        return bin.FullName;
    }
    public static string Home = Lab ? Path.Combine(Folder, "lab") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PowerSankey");
    public static string ConfigPath => Path.Combine(Home, "settings.ini");
    public static string AppPath => Path.Combine(Folder, "PowerSankey.exe");
    public static string Cls = Lab ? "PSK.Watts.Lab" : "PSK.Watts";
    public static string F(double n, string format = "F1") => double.IsFinite(n) ? n.ToString(format) : "—";
    public static string WattsOf(double n) => double.IsFinite(n) ? F(n) + " W" : "—";
    public static string Wh(double n) => n >= 1000 ? F(n / 1000, "F3") + " kWh" : F(n, "F2") + " Wh";
    public static string Duration(double s)
    {
        int n = (int)Max(0, s);
        return n >= 86400 ? $"{n / 86400} 天 {n / 3600 % 24} 小时" : n >= 3600 ? $"{n / 3600} 小时 {n / 60 % 60} 分" : n >= 60 ? $"{n / 60} 分 {n % 60} 秒" : $"{n} 秒";
    }
    public static int DayKey(DateTime d) => d.Year * 10000 + d.Month * 100 + d.Day;
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public static void Log(Exception e)
    {
        try { Directory.CreateDirectory(Home); File.AppendAllText(Path.Combine(Home, "panel.log"), DateTime.Now + " " + e + "\n"); } catch { }
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, nint w, nint l);
    public static bool Signal(int command) => SendMessageTimeout(FindWindow(Cls, null), 0x800B, command, 0, 2, 2000, out var r) != 0 && r == 1;
}
sealed class Meter : IDisposable
{
    MemoryMappedFile? map; MemoryMappedViewAccessor? accessor;
    public Info Header;
    public string PC = "Windows PC", Processor = "CPU", Graphics = "", Integrated = "";
    public string Tag => PC.Length > 14 ? "PC" : PC;
    static string Name(MemoryMappedViewAccessor a, int index)
    {
        byte[] b = new byte[256]; a.ReadArray(624 + 144 * 4096 + 256 * index, b, 0, b.Length);
        return Encoding.Unicode.GetString(b).TrimEnd('\0');
    }
    public Frame Last = Frame.Blank;
    public readonly List<Frame> History = new(4096);
    public bool Stale => Last.Time == 0 || Now - Last.Time > Max(6000, Header.Interval * 3000 + 2000) || Now < Last.Time - 2000;
    public bool Read()
    {
        if (map == null)
        {
            map = MemoryMappedFile.OpenExisting(@"Local\" + Cls + ".Data2", MemoryMappedFileRights.Read);
            accessor = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        }
        var a = accessor!;
        for (int retry = 0; retry < 6; retry++)
        {
            int seq = a.ReadInt32(0);
            if ((seq & 1) != 0) { Thread.Sleep(1); continue; }
            if (seq == Header.Sequence && seq != 0) return false;
            Thread.MemoryBarrier();
            a.Read(0, out Info h);
            if (h.Version != 20261221 || h.Count <= 0 || h.Next < 0 || h.Next >= 4096 || h.Count > 4096) return false;
            if (h.Started != Header.Started || h.Count < 4 || h.Count % 30 == 0 || History.Count % 30 == 0)
            {
                PC = Name(a, 0); Processor = Name(a, 1); Graphics = Name(a, 2); Integrated = Name(a, 3);
            }
            var tmp = new List<Frame>(20);
            for (int j = 1; j <= h.Count; j++)
            {
                int i = (4096 + h.Next - j) % 4096;
                a.Read(624 + i * 144, out Frame f);
                if (f.Time == Last.Time && h.Started == Header.Started) break;
                tmp.Add(f);
            }
            Thread.MemoryBarrier();
            if (seq != a.ReadInt32(0)) continue;
            if (h.Started != Header.Started) History.Clear();
            tmp.Reverse();
            foreach (var f in tmp)
            {
                if (f.Time <= Last.Time) History.Clear();
                Last = f;
                History.Add(f);
            }
            if (History.Count > 4096) History.RemoveRange(0, History.Count - 4096);
            Header = h; return true;
        }
        return false;
    }
    public List<Row> Records(int start, int end, bool group = false)
    {
        for (int i = 0; i < 4; i++)
        {
            Read();
            var h = Header;
            var rows = Db.Read(start, end, group);
            if (h.Pending.Day >= start && h.Pending.Day <= end && h.Pending.Data.Seconds > 0) rows.Add(h.Pending);
            if (accessor!.ReadInt32(0) == h.Sequence)
            {
                return rows.GroupBy(x => x.Key).Select(grp => { var r = grp.First(); r.Data = grp.Aggregate(default(Totals), (acc, item) => acc + item.Data); return r; }).OrderBy(x => x.Day).ThenBy(x => x.Slot).ToList();
            }
            Thread.Sleep(10);
        }
        throw new IOException("数据正在写入，请稍后重试");
    }
    public void Dispose() { accessor?.Dispose(); map?.Dispose(); }
}
static class Db
{
    // WinSQLite uses SQLITE_APICALL (__stdcall on 32-bit Windows).
    const string Sqlite = "winsqlite3.dll";
    [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out nint db, int flags, nint vfs);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] static extern int sqlite3_prepare_v2(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int n, out nint stmt, nint tail);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] static extern int sqlite3_step(nint p);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] static extern double sqlite3_column_double(nint p, int i);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] static extern int sqlite3_finalize(nint p);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] static extern int sqlite3_close_v2(nint db);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] static extern int sqlite3_busy_timeout(nint db, int t);
    public static List<Row> Read(int start, int end, bool group = false)
    {
        nint db = 0, p = 0;
        List<Row> result = new();
        try
        {
            if (sqlite3_open_v2(Path.Combine(Home, "energy.sqlite"), out db, 1, 0) != 0) throw new IOException("账本暂不可用");
            sqlite3_busy_timeout(db, 600);
            var fields = group ? "day,0,rate,base,eff,charge,sum(seconds),sum(loadSecs),sum(wallSecs),sum(batSecs),sum(loadWh),sum(wallWh),sum(batteryWh),sum(cost),sum(cpuWh),sum(gpuWh),max(peak),max(wallPeak),sum(chargeWh),sum(cpuSecs),sum(gpuSecs),sum(acSecs),external" : "*";
            var tail = group ? " GROUP BY day,rate,base,eff,charge,external ORDER BY day" : " ORDER BY day,slot";
            if (sqlite3_prepare_v2(db, $"SELECT {fields} FROM power_history WHERE day BETWEEN {start} AND {end}" + tail, -1, out p, 0) != 0) throw new IOException("无法读取账本");
            double V(int i) => sqlite3_column_double(p, i);
            int code;
            while ((code = sqlite3_step(p)) == 100) result.Add(new()
            {
                External = (int)V(22),
                Day = (int)V(0),
                Slot = (int)V(1),
                Price = (int)V(2),
                Base = (int)V(3),
                Eff = (int)V(4),
                Charge = (int)V(5),
                Data = new()
                {
                    Seconds = V(6),
                    LoadSecs = V(7),
                    WallSecs = V(8),
                    BatSecs = V(9),
                    LoadWh = V(10),
                    WallWh = V(11),
                    BatteryWh = V(12),
                    Cost = V(13),
                    CpuWh = V(14),
                    GpuWh = V(15),
                    Peak = V(16),
                    WallPeak = V(17),
                    ChargeWh = V(18),
                    CpuSecs = V(19),
                    GpuSecs = V(20),
                    AcSecs = V(21)
                }
            });
            if (code != 101) throw new IOException("读取账本失败");
            return result;
        }
        finally { if (p != 0) sqlite3_finalize(p); if (db != 0) sqlite3_close_v2(db); }
    }
    public static List<(long Time, int Kind)> Events()
    {
        nint db = 0, p = 0; List<(long, int)> rows = new();
        try
        {
            if (sqlite3_open_v2(Path.Combine(Home, "energy.sqlite"), out db, 1, 0) != 0) return rows;
            if (sqlite3_prepare_v2(db, "SELECT stamp,kind FROM events ORDER BY stamp DESC LIMIT 120", -1, out p, 0) != 0) return rows;
            while (sqlite3_step(p) == 100) rows.Add(((long)sqlite3_column_double(p, 0), (int)sqlite3_column_double(p, 1)));
            return rows;
        }
        finally { if (p != 0) sqlite3_finalize(p); if (db != 0) sqlite3_close_v2(db); }
    }
    public static void Csv(string path, List<Row> rows)
    {
        using var w = new StreamWriter(path, false, new UTF8Encoding(true));
        w.WriteLine("本地时间段起点(5分钟),插座来源,单价(元/kWh),其他估值(W),适配器效率(%),充电效率(%),在线秒,接电秒,整机有效秒,插座有效秒(含离线电池零取电),电池实测秒,整机能耗含估算(Wh),插座取电(Wh),电池放电实测(Wh),估算费用(元),CPU封装(Wh),GPU采样积分(Wh),整机峰值含估算(W),插座峰值估算(W),充入电池(Wh),CPU有效秒,GPU有效秒");
        foreach (var r in rows)
        {
            var t = r.Data;
            w.WriteLine(r.Date.ToString("yyyy-MM-dd HH:mm") + "," + (r.External == 1 ? "外部电表" : "模型/电池零取电") + "," + (r.Price < 0 ? "" : (r.Price / 10000.0).ToString("F4")) + "," + string.Join(",", new[] { r.Base / 100.0, r.Eff, r.Charge, t.Seconds, t.AcSecs, t.LoadSecs, t.WallSecs, t.BatSecs, t.LoadWh, t.WallWh, t.BatteryWh, t.Cost, t.CpuWh, t.GpuWh, t.Peak, t.WallPeak, t.ChargeWh, t.CpuSecs, t.GpuSecs }.Select(x => x.ToString("0.##########", CultureInfo.InvariantCulture))));
        }
    }
}
sealed class Options
{
    public int Price = -1, Budget = 0, Lhm = 0, Wall = 0, Notifications = 1, Base = 1200, Eff = 90, Charge = 90, Interval = 2, Theme = 0, Tray = 1, Motion = 1, Scale = 100;
    public double MiniX = double.NaN, MiniY = double.NaN;
    public bool Calibrated = false;
    public static Options Load()
    {
        var o = new Options();
        if (!File.Exists(ConfigPath)) return o;
        foreach (var line in File.ReadAllLines(ConfigPath))
        {
            var a = line.Split('='); if (a.Length != 2) continue;
            if (double.TryParse(a[1], out double d) && double.IsFinite(d))
            {
                if (a[0] == "x") o.MiniX = d; if (a[0] == "y") o.MiniY = d;
            }
            if (!int.TryParse(a[1], out int v)) continue;
            switch (a[0])
            {
                case "price": o.Price = Clamp(v, -1, 999999); break;
                case "budget": o.Budget = Clamp(v, 0, 99999999); break;
                case "lhm": o.Lhm = v == 1 ? 1 : 0; break;
                case "wall": o.Wall = v == 1 ? 1 : 0; break;
                case "notifications": o.Notifications = v == 1 ? 1 : 0; break;
                case "base": o.Base = Clamp(v, 0, 8000); break;
                case "eff": o.Eff = Clamp(v, 50, 100); break;
                case "charge": o.Charge = Clamp(v, 50, 100); break;
                case "interval" when v is 1 or 2 or 5 or 10: o.Interval = v; break;
                case "tray": o.Tray = v != 0 ? 1 : 0; break;
                case "theme": o.Theme = Clamp(v, 0, 2); break;
                case "motion": o.Motion = v != 0 ? 1 : 0; break;
                case "scale" when v is 90 or 100 or 110 or 120: o.Scale = v; break;
                case "calibrated": o.Calibrated = v == 1; break;
            }
        }
        return o;
    }
    public void Save()
    {
        Directory.CreateDirectory(Home);
        string t = ConfigPath + ".tmp";
        File.WriteAllText(t, $"price={Price}\nbudget={Budget}\nlhm={Lhm}\nwall={Wall}\nnotifications={Notifications}\nbase={Base}\neff={Eff}\ncharge={Charge}\ninterval={Interval}\ntray={Tray}\ntheme={Theme}\nmotion={Motion}\nscale={Scale}\ncalibrated={(Calibrated ? 1 : 0)}\nx={MiniX}\ny={MiniY}\n", new UTF8Encoding(false));
        File.Move(t, ConfigPath, true);
    }
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Cmd => "\"" + AppPath + "\" --background";
    public static bool Startup
    {
        get { if (Lab) return false; using var k = Registry.CurrentUser.OpenSubKey(Run); return string.Equals(k?.GetValue("PowerSankey") as string, Cmd, StringComparison.OrdinalIgnoreCase); }
        set
        {
            if (Lab) return;
            using var k = Registry.CurrentUser.CreateSubKey(Run);
            if (value) k.SetValue("PowerSankey", Cmd); else k.DeleteValue("PowerSankey", false);
        }
    }
}
