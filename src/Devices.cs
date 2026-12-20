namespace Watts;

sealed partial class PanelWindow
{
    int devicePage;
    void Devices()
    {
        var c = Card(root, 22, 68, 808, 467);
        Put(c, Seg(new[] { "功耗明细", "供电记录", "兼容诊断" }, devicePage, i => { devicePage = i; Build(8); }, 287, 34), 19, 12);
        var source = Right(c, "", 310, 19, 473, 13.2, Mid);
        source.TextTrimming = TextTrimming.CharacterEllipsis;
        if (devicePage != 0) { DeviceExtras(c, source); return; }
        string[] columns = { "部件", "当前功率", "数据类型", "读数来源与口径" };
        double[] xx = { 25, 193, 330, 429 };
        for (int i = 0; i < 4; i++) Label(c, columns[i], xx[i], 61, 12.2, Muted);
        Rule(c, 24, 89, 759);
        string[] names = { "CPU 封装", "    处理器核心", "    集成显卡", "独立显卡", "其他硬件", "电池", "整机负载", "适配器输出", "插座取电", "适配器损耗" };
        var values = new TextBlock[10]; var tags = new Border[10]; var comments = new TextBlock[10];
        for (int i = 0; i < 10; i++)
        {
            double cy = 98 + 36.5 * i;
            if (i == 4 || i == 6) Rule(c, 24, cy - 8, 759);
            Label(c, names[i], xx[0], cy + 1, 13.7, i == 1 || i == 2 ? Muted : Ink, i != 1 && i != 2);
            values[i] = Label(c, "—", xx[1], cy, 15, Ink, true, true);
            tags[i] = Put(c, Badge("实测", Mint, Sea, 11.7), xx[2], cy - 1);
            comments[i] = Label(c, "", xx[3], cy + 2, 12.6, Mid); comments[i].MaxWidth = 356; comments[i].TextTrimming = TextTrimming.CharacterEllipsis;
        }
        var info = Card(root, 22, 551, 808, 139, true);
        var head = Label(info, "估算依据", 24, 16, 15, Ink, true);
        var one = Label(info, "", 24, 49, 13, Mid);
        var two = Label(info, "", 24, 76, 13, Mid);
        var three = Label(info, "", 24, 103, 12.3, Muted);
        Put(info, Btn("校准与设置  ›", () => Navigate(4), "校准估算参数", LightBlue, Blue, 15), 667, 11, 117, 32);
        void R(int i, string num, string kind, string note)
        {
            values[i].Text = num; comments[i].Text = note; comments[i].ToolTip = note;
            var (fg, bg) = kind switch { "实测" or "外部上报" => (Mint, Sea), "估算" => (Orange, Honey), "差额" or "供电状态" => (Blue, LightBlue), _ => (Muted, Soft) };
            SetBadge(tags[i], kind, fg, bg);
        }
        string Sense(double v) => double.IsFinite(v) ? "实测" : "无读数";
        string Est(double v) => double.IsFinite(v) ? "估算" : "无读数";
        refresh = (f, h) =>
        {
            var wh = f.Mismatch ? "容量与百分比不同步" : $"{F(f.Capacity, "F2")} / {F(f.Full, "F2")} Wh";
            source.Text = $"{f.Source}    ·    电池 {(f.Percent >= 0 ? f.Percent + "%" : "—")}    ·    {F(f.Voltage, "F2")} V    ·    {wh}";
            if (f.HasBattery == 0) source.Text = "交流供电    ·    未检测到电池";
            source.Foreground = B(f.Mismatch ? Orange : Mid);
            string W2(double v) => double.IsFinite(v) ? F(v, "F2") + " W" : "—";
            R(0, W2(f.Cpu), Sense(f.Cpu), f.CpuMode == 1 ? "EMI · " + meter.Processor : f.CpuMode == 2 ? "LibreHardwareMonitor · CPU Package" : "未找到封装通道，请参阅兼容诊断");
            R(1, W2(f.Cores), Sense(f.Cores), double.IsFinite(f.Cores) ? "RAPL PP0，已包含在封装内" : "未提供独立读数");
            R(2, W2(f.Igpu), Sense(f.Igpu), double.IsFinite(f.Igpu) ? "RAPL PP1，已包含在封装内" : meter.Integrated.Length > 0 ? meter.Integrated + " · 无分项功率" : "未提供独立读数");
            R(3, f.Integrated || f.GpuMode == 3 ? f.GpuName : W2(f.Gpu), f.Integrated ? "无独显" : f.GpuMode == 3 ? "估算" : Sense(f.Gpu),
              f.GpuMode switch { 1 => "NVML · " + meter.Graphics, 2 => "LibreHardwareMonitor · " + meter.Graphics, 3 => "独显休眠，按 0 W 估算", 5 => "仅集显，不额外叠加功率", _ => "无有效读数，请参阅兼容诊断" });
            R(4, WattsOf(f.Other), f.Direct || f.FromMeter ? (double.IsFinite(f.Other) ? "差额" : "未分项") : Est(f.Other),
                f.Direct || f.FromMeter ? (double.IsFinite(f.Other) ? "整机减去已计量分项" : "分项与总量不同步，无法拆分") : opts.Calibrated ? "校准后的固定值，含内屏、内存、主板等" : "未校准的固定值，含内屏、内存、主板等");
            R(5, f.HasBattery == 0 ? "无电池" : f.BatteryName, f.HasBattery == 0 ? "不适用" : Sense(f.Battery), "Windows 电池接口 · 充放电速率");
            R(6, WattsOf(f.Load), f.Direct ? "实测" : Est(f.Load), f.Direct ? "电池端放电，含从电脑取电的外设" : f.FromMeter ? "插座功率按效率折算后扣减充电输入" : f.Kind == 3 ? "放电速率缺失，暂用硬件分项合计" : "封装 + 独显 + 其他硬件，不含电池充电");
            R(7, WattsOf(f.Adapter), f.Ac == 0 ? "供电状态" : Est(f.Adapter), f.Ac == 0 ? "未接电源" : f.FromMeter ? "插座上报值 × 适配器效率" : "整机负载 + 充电输入 − 电池辅助供电");
            R(8, WattsOf(f.Wall), f.FromMeter ? "外部上报" : f.Ac == 0 ? "供电状态" : Est(f.Wall), f.WallMode < 0 ? "外部数据过期，已暂停计费" : f.FromMeter ? "本地功率计数据 · 未经独立验证" : f.Ac == 0 ? "电池供电，不重复计费" : "适配器输出 ÷ 适配器效率，用于估算电费");
            R(9, WattsOf(f.Wall - f.Adapter), f.Ac == 0 ? "供电状态" : Est(f.Wall), "插座取电 − 适配器输出");
            head.Text = f.Direct ? "电池供电" : f.FromMeter ? "外部电表" : "估算依据";
            var otherHint = f.Direct || f.FromMeter ? "其他硬件按差额显示，未加固定值" : $"其他硬件预设 {h.Base / 100.0:F2} W";
            one.Text = $"{otherHint}   ·   适配器效率 {h.Eff}%   ·   充电效率 {h.Charge}%   ·   当前电价 {(h.Price < 0 ? "未设置" : (h.Price / 10000d).ToString("F4") + " 元/度")}";
            two.Text = "实测指硬件或驱动的上报值，各分项刷新周期不同。外部电表通道开启后，断流时不按估算值补记电费。";
            three.Text = "本次累计    整机 " + (h.Session.LoadSecs > 0 ? Wh(h.Session.LoadWh) : "—") + "    ·    插座 " + h.Session.Energy + "    ·    预估电费 " + (h.Price < 0 ? "未设置" : h.Session.Bill) + "    ·    计费缺失 " + Duration(h.Session.Seconds - h.Session.WallSecs);
        };
    }
}
