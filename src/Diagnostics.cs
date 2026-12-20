namespace Watts;

sealed partial class PanelWindow
{
    static string EventLabel(int k) => k switch
    {
        1 => "开始计量",
        2 => "切换到外部电源",
        3 => "切换到电池",
        4 => "系统即将睡眠",
        5 => "系统已唤醒",
        6 => "电价更新",
        7 => "电表数据可用",
        8 => "外部电表读数中断",
        9 => "采样间隔异常，未补算",
        10 => "停止计量",
        _ => "状态变化"
    };
    string DiagnosticText()
    {
        var f = meter.Last;
        var h = meter.Header;
        var lines = new[]{
            "PowerSankey 2.1 · Compatibility",
            "Windows "+Environment.OSVersion.Version+" / "+RuntimeInformation.OSArchitecture+" / "+RuntimeInformation.ProcessArchitecture,
            "CPU: "+meter.Processor,"Integrated: "+meter.Integrated,"Discrete: "+meter.Graphics,
            "EMI package: "+(f.CpuMode==1),"EMI PP0: "+double.IsFinite(f.Cores),"EMI PP1: "+double.IsFinite(f.Igpu),
            "GPU: "+(f.GpuMode switch{3=>"D3",5=>"integrated only",1=>"NVML",2=>"LHM",_=>"unavailable"}),
            "Battery present: "+(f.HasBattery==1),"Battery rate: "+double.IsFinite(f.Battery),
            "LHM enabled: "+(h.Lhm==1),"External input enabled: "+(h.Wall==1),"External reading: "+f.FromMeter,
            "Ledger ready: "+(h.DB==1),"Load mode: "+f.Kind
        };
        return string.Join(Environment.NewLine, lines);
    }
    void DeviceExtras(Canvas c, TextBlock source)
    {
        var footer = Card(root, 22, 551, 808, 139, true);
        var header = Label(footer, "", 23, 15, 15.5, Ink, true);
        var desc = Label(footer, "", 23, 49, 13.1, Mid);
        var hint = Label(footer, "", 23, 77, 12.7, Mid);
        var note = Label(footer, "", 23, 104, 12.4, Muted);
        if (devicePage == 1)
        {
            source.Text = "仅本地保存   ·   最近 120 条";
            Label(c, "日期", 25, 64, 12, Muted); Label(c, "时间", 182, 64, 12, Muted); Label(c, "事件", 324, 64, 12, Muted); Rule(c, 24, 88, 758);
            var list = new StackPanel();
            var scroll = Put(c, new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }, 24, 89, 760, 361);
            Accessible(scroll, "供电和计量事件");
            long readAt = 0; int previousCount = -1; long previousTime = -1;
            header.Text = "本次计量";
            note.Text = "事件从 2.0 起记录。供电状态切换和长间断的边界不按上一帧功率补算。";
            refresh = (f, h) =>
            {
                desc.Text = $"有效整机读数 {Duration(h.Session.LoadSecs)}    ·    外接电源 {Duration(h.Session.AcSecs)}    ·    电池实测 {Duration(h.Session.BatSecs)}";
                hint.Text = $"本次平均 {WattsOf(h.Session.Avg)}    ·    采样峰值 {(h.Session.LoadSecs > 0 ? WattsOf(h.Session.Peak) : "—")}    ·    计费数据缺失 {Duration(h.Session.Seconds - h.Session.WallSecs)}";
                if (Now - readAt < 4500) return; readAt = Now;
                var logs = Db.Events();
                if (logs.Count == previousCount && previousTime == logs.FirstOrDefault().Time) return;
                previousCount = logs.Count; previousTime = logs.FirstOrDefault().Time;
                list.Children.Clear();
                foreach (var (stamp, id) in logs)
                {
                    var time = DateTimeOffset.FromUnixTimeMilliseconds(stamp).LocalDateTime;
                    Canvas line = new() { Height = 43 };
                    Label(line, time.ToString("yyyy / MM / dd"), 1, 11, 14, Mid);
                    Label(line, time.ToString("HH:mm:ss"), 158, 10, 15, Ink, true, true);
                    Label(line, EventLabel(id), 300, 10, 14, id is 8 or 9 ? Orange : id is 2 or 5 or 7 ? Mint : Ink, true);
                    Rule(line, 0, 42, 720); list.Children.Add(line);
                }
                if (list.Children.Count == 0) list.Children.Add(Gap(T("还没有事件", 14, Muted), 5, 20));
            };
            return;
        }
        source.Text = Environment.OSVersion.Version.ToString() + "  ·  " + RuntimeInformation.OSArchitecture + "  /  " + RuntimeInformation.ProcessArchitecture;
        string[] names = { "处理器", "集成显卡", "独立显卡", "CPU 功率通道", "独显功率通道", "系统电池", "外部电表", "本地账本" };
        var vals = new TextBlock[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            double y = 69 + i * 49;
            Label(c, names[i], 25, y, 13.6, Muted);
            vals[i] = Label(c, "", 191, y, 14, Ink, true);
            vals[i].MaxWidth = 590; vals[i].TextTrimming = TextTrimming.CharacterEllipsis;
            if (i < 7) Rule(c, 25, y + 35, 756);
        }
        header.Text = "共享兼容性报告";
        desc.Text = "报告包含 Windows 版本、架构、CPU / GPU 名称和通道状态。不会写入用户名、序列号、路径、电价或账单。";
        note.Text = "报告只保存到你选择的位置，不会自动上传。";
        Put(footer, Btn("导出诊断", () =>
        {
            var file = new SaveFileDialog { FileName = "PowerSankey-compatibility.txt", Filter = "文本文件 (*.txt)|*.txt", AddExtension = true };
            if (file.ShowDialog(this) == true)
            {
                try { File.WriteAllText(file.FileName, DiagnosticText(), new UTF8Encoding(true)); note.Text = "诊断报告已保存。"; note.Foreground = B(Mint); }
                catch (Exception) { note.Text = "保存失败，请检查目标文件权限。"; note.Foreground = B(Orange); }
            }
        }, "导出本地兼容性报告", LightBlue, Blue, 16), 667, 10, 117, 34);
        refresh = (f, h) =>
        {
            string[] values ={meter.Processor,meter.Integrated,meter.Graphics,
                f.CpuMode==1?"Windows EMI · 封装能量差分":f.CpuMode==2?"LibreHardwareMonitor · CPU Package":"暂未找到可用的封装功率通道",
                f.GpuMode switch{1=>"NVIDIA NVML",2=>"LibreHardwareMonitor",3=>"D3 · 休眠",5=>"仅集成显卡，不重复计入",_=>"暂无兼容通道"},
                f.HasBattery==0?"无系统电池":f.BatteryName,
                h.Wall==0?"未启用，插电使用分项估算":f.FromMeter?"本地文件 · "+WattsOf(f.Wall):"暂未收到有效读数",
                h.DB==1?"正常 · SQLite": "账本写入异常"};
            for (int i = 0; i < values.Length; i++) { vals[i].Text = values[i].Length == 0 ? "未识别" : values[i]; vals[i].ToolTip = values[i]; }
            hint.Text = double.IsFinite(f.Load) ? "这些数据可用于反馈兼容性问题。上传前请先自行查看文件。" : "缺少读数时，可在设置的「预算与数据源」中接入本机 LibreHardwareMonitor 或外部功率计。";
        };
    }
}
