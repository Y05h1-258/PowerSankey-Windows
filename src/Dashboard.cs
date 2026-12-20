namespace Watts;

sealed partial class PanelWindow
{
    void Dashboard()
    {
        if (compact) { FocusDiagram(); return; }
        double w = viewW, h = viewH, margin = w >= 800 ? 22 : 14, inner = w - margin * 2;
        double space = h - topBar - (h < 590 ? 39 : 54), gap = 14;
        bool side = w / h > 2.18 && w >= 1080;
        bool stacked = !side && h > w * 1.17 && h > 755;
        bool full = !side && space >= 498;
        double heroH = side ? space : !full ? space - ((space >= 400) ? 92 : 0) : stacked ? Clamp(space * .52, 338, 535) : Clamp(space * .6, 305, space - 185);
        double heroW = side ? inner * .645 : inner;
        double top = topBar;
        bool shortHero = heroH < 336;
        var hero = Card(root, margin, top, heroW, heroH, true);
        var left = heroW > 690 ? 25 : 20;
        Label(hero, "整机功耗", left, shortHero ? 11 : 18, 15, Mid, true);
        var tag = Put(hero, Badge("估算", Orange, Honey, 11.7), left + 72, shortHero ? 10 : 17);
        var number = T("—", shortHero ? 38 : 48, Ink, true, true);
        var unit = Gap(T("W", shortHero ? 18 : 22, Muted, true, true), 6, 14);
        Put(hero, H(number, unit), left - 2, shortHero ? 28 : 37);
        var battery = Put(hero, Box(null, Sea, 17), heroW - 194, shortHero ? 12 : 20, 171, 32);
        var plug = Right(hero, "", heroW - 319, shortHero ? 49 : 62, 293, 14.5, Mid, true);
        plug.ToolTip = "包括适配器损耗与电池充电输入。电费按插座取电量计算。";
        double y0 = shortHero ? 74 : 96;
        var flat = MakeDiagram(hero, 13, y0, heroW - 26, heroH - y0 - 41);
        Rule(hero, 22, heroH - 42, heroW - 44);
        var hint = Label(hero, "", left, heroH - 31, 12.5, Muted);
        hint.MaxWidth = heroW - left - 118; hint.TextTrimming = TextTrimming.CharacterEllipsis;
        Put(hero, Btn(H(T("查看明细", 12.5, Blue, true), Gap(Glyph("\uE76C", 10.5, Blue), 6)), () => Navigate(8), "查看传感器和估算依据"), heroW - 113, heroH - 38, 94, 34);
        Action<Frame, Info>? updateTrace = null, updateCost = null;
        if (side)
        {
            double x = margin + heroW + gap, ww = inner - heroW - gap;
            double hh = Clamp(space * .56, 164, space - 143);
            updateTrace = TrendCard(x, top, ww, hh);
            updateCost = CostCard(x, top + hh + gap, ww, space - hh - gap);
        }
        else if (full)
        {
            double y = top + heroH + gap, remain = space - heroH - gap;
            if (stacked)
            {
                double hh = Min(340, remain - 114);
                updateTrace = TrendCard(margin, y, inner, hh);
                updateCost = CostCard(margin, y + hh + gap, inner, remain - hh - gap, true);
            }
            else
            {
                double cw = Clamp(inner * .33, 209, 330);
                updateTrace = TrendCard(margin, y, inner - cw - gap, remain);
                updateCost = CostCard(margin + inner - cw, y, cw, remain);
            }
        }
        else if (space >= 400) updateCost = CostCard(margin, top + heroH + gap, inner, space - heroH - gap, true);
        else
        {
            var fee = Put(hero, Btn("", () => Navigate(3), "查看账单", LightBlue, Blue, 15), heroW / 2 - 79, shortHero ? 13 : 23, 158, 31);
            updateCost = (_, h) => fee.Content = h.Price < 0 ? "账单 · 电价未设置" : $"今日约 {h.Today.Bill}  ›";
        }
        refresh = (f, summary) =>
        {
            number.Text = F(f.Load); SetBadge(tag, f.State, f.Direct ? Mint : Orange, f.Direct ? Sea : Honey);
            StackPanel bat;
            if (f.HasBattery == 0) bat = H(Glyph("\uE945", 14, Mint), Gap(T(f.Ac == 1 ? "交流供电" : "电源未知", 13, Mint, true), 8));
            else bat = H(T(f.Source, 12.5, Mint, true), Gap(T(f.Percent >= 0 ? f.Percent + "%" : "—", 13, Mint, true, true), 11), Gap(new BatteryMark(f.Percent, f.Battery > 0), 6));
            bat.HorizontalAlignment = Align.Center; battery.Child = bat;
            battery.Width = f.HasBattery == 0 ? 121 : 171; Canvas.SetLeft(battery, heroW - 23 - battery.Width);
            battery.ToolTip = f.HasBattery == 0 ? "未检测到系统电池" : f.BatteryName + "   " + F(f.Voltage, "F2") + " V";
            plug.Text = f.GridPower;
            hint.Text = Explanation(f);
            hint.ToolTip = hint.Text;
            flat.Update(f); updateTrace?.Invoke(f, summary); updateCost?.Invoke(f, summary);
        };
    }
    string Explanation(Frame f)
    {
        if (f.WallMode < 0) return "电表读数过期或不可用，已暂停计费。";
        if (f.Direct) return double.IsFinite(f.Other) ? "整机为电池端实测   ·   其他硬件取剩余差额" : "电池放电实测   ·   部分分项缺失或不同步";
        if (f.FromMeter) return "插座由外部电表上报   ·   整机按效率推算";
        if (f.Kind == 3) return "电池速率不可用，整机按分项估算。";
        if (!double.IsFinite(f.Wall)) return "缺少有效读数，虚线项目未计入总量。可查看接入方式。";
        string left = f.Integrated ? "无独显，核显不重复相加" : f.GpuMode == 3 ? "独显休眠按 0 W 估算" : "CPU 与独显为传感器读数";
        return left + "   ·   ≈ 为估算值   ·   其他硬件" + (opts.Calibrated ? "已校准" : "未校准");
    }
    FlowPlot MakeDiagram(Canvas c, double x, double y, double width, double height)
    {
        flow = Put(c, new FlowPlot { Motion = opts.Motion != 0 && SystemParameters.ClientAreaAnimation, Device = meter.Tag, ClipToBounds = true }, x, y, width, height);
        flow.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { ToggleFocus(); e.Handled = true; }
            else if (compact && !cinema && e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch (InvalidOperationException) { }
            }
        };
        return flow;
    }
    void FocusDiagram()
    {
        double w = viewW, h = viewH;
        var value = Label(root, "—", 46, 7, 20, Ink, true, true);
        var state = Put(root, Badge("估算", Orange, Honey, 11), 145, 11);
        var extra = w >= 710 ? Label(root, "", 223, 12, 13.4, Mid, true) : null;
        var plate = Card(root, 8, topBar, w - 16, h - topBar - 8, true);
        var graph = MakeDiagram(plate, 5, 4, w - 26, h - topBar - 16);
        refresh = (f, info) =>
        {
            value.Text = WattsOf(f.Load);
            value.FontSize = value.Text.Length > 7 ? 16 : 20;
            SetBadge(state, f.State, f.Direct ? Mint : Orange, f.Direct ? Sea : Honey);
            if (extra != null) extra.Text = f.Source + "   ·   " + f.GridPower;
            graph.Update(f);
        };
    }
    Action<Frame, Info> TrendCard(double x, double y, double w, double h)
    {
        var chart = Card(root, x, y, w, h);
        string[] titles = { "整机趋势", "插座取电", "CPU 封装", "独立显卡" };
        Put(chart, Btn(H(T(titles[mode], 15.5, Ink, true), Gap(Glyph("\uE70D", 11.5, Mid), 7, 3)), () =>
        {
            var menu = new ContextMenu { FontFamily = Sans, FontSize = 14, Background = B(Surface), Foreground = B(Ink) };
            for (int i = 0; i < 4; i++) { int m = i; var item = new MenuItem { Header = titles[m], IsChecked = mode == m }; item.Click += (_, _) => { mode = m; Build(1); }; menu.Items.Add(item); }
            menu.PlacementTarget = chart; menu.IsOpen = true;
        }, "切换趋势数据源"), 12, 11, 102, 32);
        int[] lengths = { 1, 5, 15, 60 };
        var ww = Min(w - 132, 232);
        Put(chart, Seg(ww < 203 ? new[] { "1m", "5m", "15m", "1h" } : new[] { "1 分", "5 分", "15 分", "1 小时" }, Array.IndexOf(lengths, minutes), i => { minutes = lengths[i]; Build(1); }, ww, 31, 12), w - ww - 14, 12);
        var plot = Put(chart, new Trace { Minutes = minutes, Mode = mode }, 14, 51, w - 32, h - 102);
        var avg = Label(chart, "", 21, h - 34, 13, Mid, true);
        var peak = Right(chart, "", w * .48, h - 34, w * .52 - 21, 13, Mid, true);
        return (_, _) =>
        {
            plot.Set(meter.History); var (average, high) = plot.Stats();
            avg.Text = "平均   " + WattsOf(average); peak.Text = "峰值   " + WattsOf(high);
            Accessible(plot, titles[mode] + " " + avg.Text + " " + peak.Text);
        };
    }
    Action<Frame, Info> CostCard(double x, double y, double w, double h, bool strip = false)
    {
        var c = Card(root, x, y, w, h);
        var values = new List<TextBlock>();
        string[] names = { "今日预估电费", "插座电量", "电价", "计量时长" };
        var open = Put(c, IconBtn("\uE76C", "打开用电账单", () => Navigate(3)), w - 44, strip ? (h - 32) / 2 : 10, 32, 32);
        if (strip)
        {
            double cell = (w - 44) / 4;
            for (int i = 0; i < 4; i++)
            {
                var tx = 17 + i * cell;
                Label(c, names[i], tx, h / 2 - 25, 12.5, Muted);
                var value = Label(c, "", tx, h / 2 - 5, 15.3, i == 0 ? Blue : Ink, true, true);
                value.MaxWidth = cell - 7; value.TextTrimming = TextTrimming.CharacterEllipsis; values.Add(value);
            }
        }
        else
        {
            bool tight = h < 176;
            Put(c, H(Glyph("\uE8C7", 16, Blue), Gap(T("今日电费", 15, Ink, true), 7), Gap(Badge("估算", Orange, Honey, 11), 8)), 16, 14);
            values.Add(Label(c, "", 16, 40, tight ? 24 : 30, Ink, true, true));
            int count = tight ? 2 : 3;
            double start = tight ? 77 : 90, dy = (h - start - 8) / count;
            Rule(c, 16, start - 4, w - 32);
            for (int i = 0; i < count; i++)
            {
                double ty = start + i * dy + dy / 2 - 10;
                Label(c, names[i + 1], 16, ty, 12.6, Muted);
                values.Add(Right(c, "", 76, ty - 1, w - 92, 13.5, Ink, true));
            }
        }
        return (_, summary) =>
        {
            var t = summary.Today;
            string[] texts = { summary.Price < 0 ? "未设电价" : t.Bill, t.Energy, summary.Price < 0 ? "未设置" : (summary.Price / 10000d).ToString("F4") + " 元/度", Duration(t.WallSecs) };
            for (int i = 0; i < values.Count; i++)
            {
                var v = values[i]; v.Text = texts[i]; v.ToolTip = texts[i]; v.TextTrimming = TextTrimming.CharacterEllipsis;
                if (i == 0 && !strip) v.FontSize = Min(h < 176 ? 24 : 31, (w - 40) / Max(4, texts[i].Length * .57));
            }
        };
    }
}
