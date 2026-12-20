namespace Watts;

sealed partial class PanelWindow
{
    TextBox priceBox = null!, otherBox = null!, effBox = null!, chargeBox = null!;
    TextBlock note = null!;
    int bgSeconds, newTheme, newScale;
    int draftBudget, draftWall, draftLhm, draftNotices;
    bool newMotion, newStartup, newTray, calibrating, calibrated;
    Canvas? overlay;
    Action<Frame, Info>? onCalibration;
    Button saveBtn = null!;
    void Settings()
    {
        draftBudget = opts.Budget; draftWall = opts.Wall; draftLhm = opts.Lhm; draftNotices = opts.Notifications;
        bgSeconds = opts.Interval; newScale = opts.Scale; newTheme = opts.Theme; newMotion = opts.Motion == 1; newStartup = Options.Startup; newTray = opts.Tray == 1; calibrated = opts.Calibrated;
        var a = Card(root, 22, 68, 396, 497);
        var b = Card(root, 434, 68, 396, 497);
        Label(a, "电价与估算", 23, 20, 18, Ink, true);
        Label(b, "运行与外观", 23, 20, 18, Ink, true);
        TextBox Field(string name, string text, string unit, string help, double y)
        {
            Label(a, name, 23, y, 14.5, Ink, true);
            Label(a, help, 23, y + 27, 12.1, Muted);
            var input = Put(a, Input(text, name), 213, y - 5, 101, 36);
            Label(a, unit, 322, y + 2, 12.5, Mid);
            Rule(a, 23, y + 61, 349); return input;
        }
        priceBox = Field("每度电单价", opts.Price < 0 ? "" : (opts.Price / 10000.0).ToString("F4"), "元/度", "留空不计费，改价只影响后续用电。", 75);
        otherBox = Field("其他硬件", (opts.Base / 100.0).ToString("F2"), "W", "填电脑供电且尚未计量的合计。独立插电的屏幕单列。", 156);
        Put(a, Btn("填写参考", ShowHardwareGuide, "查看哪些设备需要计入，按分项试算瓦数", LightBlue, Blue, 14, 12.5), 102, 153, 89, 29);
        effBox = Field("适配器效率", opts.Eff.ToString(), "%", "用于从直流输出估算插座取电。", 237);
        chargeBox = Field("充电效率", opts.Charge.ToString(), "%", "仅在接电且电池正在充电时使用。", 318);
        var origin = Label(a, calibrated ? "其他硬件已按校准结果设置" : "其他硬件为未校准估值", 23, 395, 12.4, calibrated ? Mint : Orange);
        otherBox.TextChanged += (_, _) => { calibrated = false; origin.Text = "手动估算，尚未校准"; origin.Foreground = B(Orange); };
        Put(a, Btn("辅助校准", () => StartCalibration(origin), "通过插座功率计或电池放电记录校准", LightBlue, Blue, 17, 13.5), 22, 434, 163, 40);
        Put(a, Btn("恢复估算初值", () => { otherBox.Text = "12.00"; effBox.Text = "90"; chargeBox.Text = "90"; calibrated = false; origin.Text = "其他硬件为未校准估值"; origin.Foreground = B(Orange); }, "恢复为 12 W、90% 和 90%，保留电价", Soft, Mid, 17, 13.5), 197, 434, 175, 40);
        void Toggle(string name, string desc, double y, bool val, Action<bool> change)
        {
            Label(b, name, 23, y, 14.3, Ink, true); Label(b, desc, 23, y + 25, 12.1, Muted);
            var g = new Grid { Width = 46, Height = 26 };
            var thumb = Box(null, "FFFFFF", 11); thumb.Width = 22; thumb.Height = 22; thumb.Margin = new(2);
            thumb.Effect = new DropShadowEffect { ShadowDepth = 1, Opacity = .16, BlurRadius = 4 };
            g.Children.Add(thumb);
            var btn = Put(b, Btn(g, () => { }, name, radius: 16), 325, y + 7, 46, 26);
            void Apply()
            {
                btn.Background = B(val ? (Dark ? "2ABF77" : "24BC71") : (Dark ? "465366" : "CED6E3"));
                thumb.HorizontalAlignment = val ? Align.Right : Align.Left;
                Accessible(btn, name + (val ? "，已开启" : "，已关闭"));
            }
            btn.Click += (_, _) => { val = !val; change(val); Apply(); }; Apply(); Rule(b, 23, y + 57, 349);
        }
        Toggle("登录后自动计量", "开机登录 Windows 后静默启动。", 70, newStartup, v => newStartup = v);
        Toggle("托盘显示瓦数", "蓝色表示估算，绿色表示电池实测。", 143, newTray, v => newTray = v);
        Toggle("桑基图动效", "窗口失焦时降低动画帧率，收起后停止绘图。", 216, newMotion, v => newMotion = v);
        void Pick(string label, string[] names, int i, double y, Action<int> change)
        {
            Label(b, label, 23, y + 7, 13.5, Ink, true);
            ContentControl host = Put(b, new ContentControl(), 120, y, 251, 34);
            void Select(int n) { host.Content = Seg(names, n, k => { change(k); Select(k); }, 251, 34, 12.3); }
            Select(i);
        }
        int[] speeds = { 1, 2, 5, 10 }; int[] scales = { 90, 100, 110, 120 };
        Pick("后台采样", new[] { "1 秒", "2 秒", "5 秒", "10 秒" }, Array.IndexOf(speeds, bgSeconds), 292, i => bgSeconds = speeds[i]);
        Pick("外观", new[] { "跟随系统", "浅色", "深色" }, newTheme, 343, i => newTheme = i);
        Pick("界面缩放", scales.Select(x => x + "%").ToArray(), Array.IndexOf(scales, newScale), 394, i => newScale = scales[i]);
        Label(b, "界面打开时每秒采样。收起后仅保留后台计量。", 23, 452, 12.3, Muted);
        var foot = Card(root, 22, 581, 808, 109, true);
        note = Label(foot, "设置保存在本机。修改后请点击保存。", 23, 18, 13.5, Mid, true);
        Put(foot, Btn("数据目录", () => { try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Home + "\"") { UseShellExecute = true }); } catch (Exception ex) { Notice(ex.Message, true); } }, "打开本地账本与设置目录", Soft, Mid, 14), 21, 56, 100, 34);
        Put(foot, Btn("使用说明", () => { try { Process.Start(new ProcessStartInfo(Path.Combine(Folder, "使用说明.txt")) { UseShellExecute = true }); } catch { Notice("未找到本地使用说明文件。", true); } }, "打开使用说明", Soft, Mid, 14), 130, 56, 100, 34);
        Put(foot, Btn("预算与数据源", MoreOptions, "配置月度预算、功率计和备用传感器", LightBlue, Blue, 14), 240, 56, 127, 34);
        Put(foot, Btn("重置窗口", () => { if (cinema) ToggleFull(); WindowState = WindowState.Normal; var a = SystemParameters.WorkArea; double w = Min(852, a.Width - 16), h = Min(744, a.Height - 16); ApplyRect(new(a.Left + (a.Width - w) / 2, a.Top + (a.Height - h) / 2, w, h)); Notice("已恢复默认窗口大小与位置。"); }, "将窗口移回主屏幕", Soft, Mid, 14), 377, 56, 103, 34);
        Put(foot, Btn("取消更改", () => Build(4), "恢复已保存的设置", Soft, Mid, 19, 13.5), 518, 35, 104, 40);
        saveBtn = Put(foot, Btn("保存设置", SaveOptions, "保存设置  Ctrl+S", "0874EF", "FFFFFF", 20, 14.5), 635, 34, 149, 42);
        refresh = (f, h) => onCalibration?.Invoke(f, h);
    }
    void Notice(string msg, bool err = false)
    {
        note.Text = msg; note.Foreground = B(err ? Orange : Mint); note.ToolTip = msg;
        note.MaxWidth = 480; note.TextTrimming = TextTrimming.CharacterEllipsis;
    }
    static bool ParseNumber(TextBox box, decimal min, decimal max, int places, out int v)
    {
        v = 0; var text = box.Text.Trim().Replace('。', '.').Replace('，', '.').Replace(',', '.');
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) || n < min || n > max || decimal.Round(n, places) != n) return false;
        v = (int)(n * (decimal)Pow(10, places)); return true;
    }
    void SaveOptions()
    {
        if (calibrating) return;
        int rate = -1;
        if (!string.IsNullOrWhiteSpace(priceBox.Text) && !ParseNumber(priceBox, 0, 99.9999m, 4, out rate)) { Notice("电价应为 0 至 99.9999 元/度，最多四位小数。", true); priceBox.Focus(); return; }
        if (!ParseNumber(otherBox, 0, 80, 2, out int aux)) { Notice("其他硬件应为 0 至 80 W，最多两位小数。", true); otherBox.Focus(); return; }
        if (!ParseNumber(effBox, 50, 100, 0, out int eff) || !ParseNumber(chargeBox, 50, 100, 0, out int ce)) { Notice("两项效率都应为 50 至 100 的整数。", true); return; }
        var previous = opts; bool startup = Options.Startup;
        try
        {
            var o = new Options { Price = rate, Budget = draftBudget, Lhm = draftLhm, Wall = draftWall, Notifications = draftNotices, Base = aux, Eff = eff, Charge = ce, Theme = newTheme, Interval = bgSeconds, Tray = newTray ? 1 : 0, Motion = newMotion ? 1 : 0, Scale = newScale, Calibrated = calibrated, MiniX = opts.MiniX, MiniY = opts.MiniY };
            if (newStartup != startup) Options.Startup = newStartup;
            o.Save();
            if (!Signal(5)) throw new IOException("后台未响应");
            opts = o; meter.Read();
            Build(4);
            Notice("设置已保存，新的计量参数已生效。");
        }
        catch (Exception e)
        {
            Log(e);
            try { previous.Save(); opts = previous; Signal(5); if (startup != Options.Startup) Options.Startup = startup; } catch (Exception ex) { Log(ex); }
            Notice("保存失败，请检查数据目录权限。" + e.Message, true);
        }
    }
    void CancelCal()
    {
        if (overlay != null) root.Children.Remove(overlay);
        guideInputs = Array.Empty<TextBox>();
        overlay = null; calibrating = false; onCalibration = null;
        foreach (UIElement e in root.Children) e.IsEnabled = true;
    }
    static (bool ok, double mean, string message) Baseline(IReadOnlyList<Frame> log, double seconds, bool useAC, double eta, double charger)
    {
        double duration = 0, sum = 0;
        for (int i = log.Count - 1; i >= 0 && duration < seconds; i--)
        {
            var f = log[i];
            // Match the native model. A desktop has no battery current and an
            // integrated-only system has no additional discrete GPU wattage.
            double battery = f.HasBattery == 0 && useAC ? 0 : f.Battery;
            double gpu = f.GpuMode is 3 or 5 ? 0 : f.Gpu;
            if (f.Seconds <= 0 || f.Ac != (useAC ? 1 : 0) || !double.IsFinite(f.Cpu) ||
                !double.IsFinite(battery) || !double.IsFinite(gpu) || (!useAC && !f.Direct)) break;
            var dt = Min(f.Seconds, seconds - duration);
            double components = f.Cpu + gpu;
            double watts = useAC ? (components + (battery > 0 ? battery / charger : battery)) / eta : f.Load - components;
            duration += dt; sum += watts * dt;
        }
        if (duration < seconds - .001) return (false, 0, $"连续有效数据 {duration:F0} / {seconds:F0} 秒");
        return (true, sum / duration, "");
    }
    void MoreOptions()
    {
        if (calibrating) return;
        calibrating = true;
        foreach (UIElement e in root.Children) e.IsEnabled = false;
        overlay = Put(root, new Canvas { Background = B("77203049") }, 0, 0, W, Ht);
        var c = Card(overlay, 136, 102, 580, 542);
        Label(c, "预算与数据源", 26, 19, 20, Ink, true);
        Put(c, IconBtn("\uE8BB", "关闭高级设置", CancelCal), 525, 16, 34, 34);
        Label(c, "每月电费预算", 27, 76, 15, Ink, true);
        var budget = Put(c, Input((draftBudget / 100d).ToString("F2"), "每月电费预算"), 369, 69, 126, 38);
        Label(c, "元", 509, 78, 14, Mid);
        Label(c, "设为 0 关闭。预算按当月已有账单累计，费用仅供参考。", 27, 111, 12.6, Mid);
        Rule(c, 25, 144, 528);
        var flags = new[] { draftNotices, draftLhm, draftWall };
        string[] captions = { "预算提醒", "LibreHardwareMonitor 备用读数", "外部插座功率计" };
        string[] detail = { "到达 80% 和 100% 时各发一次静默托盘通知。", "仅在原生读数缺失时，尝试从本机 WMI 读取封装或独显功率。", "读取数据目录中的 wall-watts.txt。数据断流后暂停插电计费。" };
        for (int i = 0; i < 3; i++)
        {
            int k = i; double y = 161 + i * 91;
            Label(c, captions[k], 27, y, 14.8, Ink, true);
            Label(c, detail[k], 27, y + 32, 12.5, Mid);
            var btn = Put(c, Btn("", () => { }, captions[k], radius: 15), 465, y - 2, 84, 33);
            void Set()
            {
                btn.Content = flags[k] == 1 ? "已开启" : "已关闭"; btn.Background = B(flags[k] == 1 ? Sea : Soft); btn.Foreground = B(flags[k] == 1 ? Mint : Muted);
                Accessible(btn, captions[k] + " " + btn.Content);
            }
            btn.Click += (_, _) => { flags[k] = 1 - flags[k]; Set(); }; Set();
            Rule(c, 25, y + 67, 528);
        }
        var error = Label(c, "连接方案见使用说明。程序不会自动安装监控驱动。", 27, 433, 12.6, Muted);
        Put(c, Btn("返回", CancelCal, "取消本页更改", Soft, Mid, 17), 310, 478, 96, 40);
        Put(c, Btn("应用并保存", () =>
        {
            if (!ParseNumber(budget, 0, 999999.99m, 2, out var v))
            {
                error.Text = "预算需在 0 至 999999.99 元之间，最多两位小数。"; error.Foreground = B(Orange); return;
            }
            draftBudget = v; draftNotices = flags[0]; draftLhm = flags[1]; draftWall = flags[2];
            CancelCal(); SaveOptions();
        }, "同时保存设置页的其他修改", "0874EF", "FFFFFF", 18), 416, 478, 139, 40);
        budget.Focus();
    }
    void StartCalibration(TextBlock origin)
    {
        if (!ParseNumber(effBox, 50, 100, 0, out int eff) || !ParseNumber(chargeBox, 50, 100, 0, out int charge))
        {
            Notice("请先输入正确的效率。", true); return;
        }
        calibrating = true;
        foreach (UIElement e in root.Children) e.IsEnabled = false;
        overlay = Put(root, new Canvas { Background = B("77203049") }, 0, 0, W, Ht);
        var p = Card(overlay, 153, 132, 546, 467);
        Label(p, "校准其他硬件功耗", 25, 20, 18, Ink, true);
        Put(p, IconBtn("\uE8BB", "关闭校准", CancelCal), 492, 16, 34, 34);
        Label(p, "只测电脑主机或适配器。保留常用 USB 外设，排除独立插电的显示器。", 25, 67, 13.1, Mid);
        Label(p, "保持亮度、外设和负载稳定，开始后记录同一段 30 秒的平均功率。", 25, 93, 13.1, Mid);
        var start = Put(p, Btn("开始采样", () => { }, "同步采集 30 秒功耗", LightBlue, Blue, 15), 25, 137, 122, 36);
        var progress = Label(p, "等待开始", 163, 146, 13.4, Mid);
        Label(p, "插座平均功率", 25, 205, 14, Ink, true);
        var val = Put(p, Input("", "外接功率计平均瓦数"), 146, 198, 106, 34); Label(p, "W", 261, 205, 13.5, Muted, true);
        var go = Put(p, Btn("使用电表校准值", () => { }, "以插座实测均值为基准", LightBlue, Blue, 16), 351, 197, 169, 36);
        go.IsEnabled = false;
        var result = Label(p, "校准结果仅影响其他硬件估值，不改变传感器读数。", 25, 254, 12.9, Muted);
        Rule(p, 25, 293, 496); Label(p, "没有功率计？", 25, 312, 14, Ink, true);
        Label(p, "可在拔电后用最近 90 秒的平均放电差额作参考。", 25, 341, 12.7, Mid);
        Label(p, "电池与插电时的功耗可能不同。", 25, 365, 12.7, Mid);
        var useBattery = Put(p, Btn("使用放电差额", () => { }, "使用最近 90 秒的平均剩余功耗", Soft, Blue, 16), 354, 343, 166, 36);
        var bh = Label(p, "", 25, 409, 12.7, Muted);
        void ApplyValue(double v)
        {
            if (!double.IsFinite(v) || v < 0 || v > 80) { result.Text = "结果超出 0 至 80 W，请检查电表、采样区间和效率。"; result.Foreground = B(Orange); return; }
            otherBox.Text = v.ToString("F2"); calibrated = true; origin.Text = "校准结果已填入，保存后生效"; origin.Foreground = B(Mint);
            CancelCal(); Notice("已填入 " + v.ToString("F2") + " W，点击保存设置后生效。");
        }
        long stamp = 0; double measured = 0, batt = 0;
        start.Click += (_, _) => { stamp = Now; start.IsEnabled = false; go.IsEnabled = false; progress.Text = "采样中，请保持负载稳定"; };
        go.Click += (_, _) =>
        {
            if (!ParseNumber(val, 1, 600, 3, out int watts)) { result.Text = "请输入 1 至 600 W 的电表均值。"; return; }
            ApplyValue((watts / 1000.0 - measured) * eff / 100.0);
        };
        useBattery.Click += (_, _) => ApplyValue(batt);
        onCalibration = (f, h) =>
        {
            start.IsEnabled = stamp == 0 && f.Ac == 1;
            if (f.Ac != 1) { progress.Text = "需要保持插电"; stamp = 0; go.IsEnabled = false; }
            if (stamp != 0)
            {
                double delta = (f.Time - stamp) / 1000.0;
                progress.Text = $"正在采样，还剩 {Max(0, Ceiling(30 - delta)):F0} 秒";
                if (delta >= 30)
                {
                    var s = Baseline(meter.History, 30, true, eff * .01, charge * .01);
                    go.IsEnabled = s.ok; measured = s.mean; stamp = 0; start.IsEnabled = true; start.Content = "重新采样";
                    progress.Text = s.ok ? "完成，请填写同时段的电表均值" : s.message + "，请重试";
                }
            }
            var z = Baseline(meter.History, 90, false, 1, 1); batt = z.mean;
            useBattery.IsEnabled = f.Ac == 0 && z.ok && batt >= 0 && batt <= 80;
            bh.Text = f.Ac != 0 ? "放电参考需要连续使用电池供电 90 秒。" : !z.ok ? z.message : useBattery.IsEnabled ? $"最近 90 秒平均放电差额 {batt:F2} W" : "差额异常，暂不可用。";
        };
        Refresh(); start.Focus();
    }
}
