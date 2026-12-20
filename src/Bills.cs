namespace Watts;

sealed partial class PanelWindow
{
    int period = 0, offset = 0, picked = -1;
    List<Row> records = new();
    DateTime periodStart, periodEnd;
    TextBlock billInfo = null!;
    BillPlot bars = null!;
    void Bills()
    {
        void Range()
        {
            DateTime d = DateTime.Today;
            periodStart = period switch
            {
                0 => d.AddDays(offset),
                1 => d.AddDays(-6 + offset * 7),
                2 => new DateTime(d.Year, d.Month, 1).AddMonths(offset),
                _ => new DateTime(d.Year, 1, 1).AddYears(offset)
            };
            periodEnd = period switch { 0 => periodStart.AddDays(1), 1 => periodStart.AddDays(7), 2 => periodStart.AddMonths(1), _ => periodStart.AddYears(1) };
        }
        Range();
        void Move(int step) { offset = Clamp(offset + step, -90, 0); picked = -1; Build(3); }
        var a = Card(root, 22, 68, 808, 403, true);
        var nav = Put(a, Seg(new[] { "日", "近 7 天", "月", "年" }, period, i => { period = i; offset = 0; picked = -1; Build(3); }, 258, 34), 22, 18);
        string PeriodTitle() => period switch
        {
            0 => offset == 0 ? "今天  " + periodStart.ToString("M 月 d 日") : periodStart.ToString("yyyy 年 M 月 d 日"),
            1 => periodStart.ToString("yyyy/MM/dd") + " – " + periodEnd.AddDays(-1).ToString("MM/dd"),
            2 => periodStart.ToString("yyyy 年 M 月"),
            _ => periodStart.ToString("yyyy 年")
        };
        var prev = Put(a, IconBtn("\uE76B", "上一时段", () => Move(-1)), 303, 18, 32, 32);
        var range = Put(a, Btn(PeriodTitle(), () => Move(-offset), "回到当前时段", ink: Ink, font: 14), 337, 16, 179, 36);
        var next = Put(a, IconBtn("\uE76C", "下一时段", () => Move(1)), 519, 18, 32, 32);
        prev.IsEnabled = offset > -90; next.IsEnabled = offset < 0;
        var export = Put(a, Btn(H(Glyph("\uE896", 14, Blue), Gap(T("导出 CSV", 13, Blue, true), 7)), Export, "导出当前时段的 5 分钟分组记录", LightBlue, radius: 17), 674, 18, 111, 34);
        var primary = new List<TextBlock>();
        string[] labels = { "预估电费", "插座取电", "整机能耗 · 含估算", "有效计费时长" };
        for (int i = 0; i < 4; i++)
        {
            int x = new[] { 25, 219, 414, 610 }[i];
            Label(a, labels[i], x, 77, 13.4, Muted);
            primary.Add(Label(a, "—", x - 1, 99, i == 3 ? 21 : 25, i == 0 ? Blue : Ink, true, true));
        }
        Rule(a, 24, 149, 760);
        var units = Label(a, "插座取电  /  Wh", 26, 165, 13, Mid, true);
        var tip = Right(a, "点选柱形查看分时明细", 373, 165, 409, 12.4, Muted);
        bars = Put(a, new BillPlot(), 20, 196, 765, 185);
        var b = Card(root, 22, 487, 808, 203);
        var sub = Label(b, "", 25, 18, 15.5, Ink, true);
        var cost = Right(b, "", 344, 17, 439, 15, Blue, true);
        string[] detail = { "平均整机功耗", "整机峰值", "CPU 封装", "独立显卡", "电池放电", "电池充入" };
        var values = new List<TextBlock>();
        bool[] pricesKnown = Array.Empty<bool>();
        for (int i = 0; i < 6; i++)
        {
            double x = 25 + 129 * i;
            Label(b, detail[i], x, 65, 12.8, Muted);
            values.Add(Label(b, "—", x, 86, 16, Ink, true, true));
        }
        Rule(b, 24, 127, 760);
        var coverage = Label(b, "", 25, 139, 12.6, Mid);
        billInfo = Label(b, "电费按各时段单价累计，电池供电时插座取电按 0 计。未采样与休眠时段不补算。", 25, 164, 12.4, Muted);
        void Details(int index)
        {
            if (index < 0 || index >= bars.Bars.Count) return;
            var item = bars.Bars[index]; var t = item.Data;
            bars.Selected = index; bars.InvalidateVisual();
            sub.Text = item.Description;
            cost.Text = t.Seconds > 0 ? "取电  " + t.Energy + "     ·     预估电费  " + (index < pricesKnown.Length && pricesKnown[index] ? t.Bill : "—") : "该时段暂无采样";
            string[] metrics = { WattsOf(t.Avg), t.LoadSecs > 0 ? WattsOf(t.Peak) : "—", t.CpuSecs > 0 ? Wh(t.CpuWh) : "—", t.GpuSecs > 0 ? Wh(t.GpuWh) : "—", t.BatSecs > 0 ? Wh(t.BatteryWh) : "—", t.AcSecs > 0 && t.WallSecs > 0 ? Wh(t.ChargeWh) : "—" };
            for (int i = 0; i < 6; i++) values[i].Text = metrics[i];
            coverage.Text = $"计量 {Duration(t.Seconds)}     ·     接电 {Duration(t.AcSecs)}     ·     电池放电实测 {Duration(t.BatSecs)}     ·     计费数据缺失 {Duration(t.Seconds - t.WallSecs)}";
            Accessible(bars, sub.Text + " " + cost.Text);
        }
        bars.Change = i => { picked = i; Details(i); };
        DateTime lastRead = DateTime.MinValue;
        int cachedDay = -1;
        void ReadBills(Info h)
        {
            try
            {
                Range(); range.Content = PeriodTitle();
                records = meter.Records(DayKey(periodStart), DayKey(periodEnd.AddDays(-1)), period >= 2);
                var total = records.Aggregate(default(Totals), (sum, v) => sum + v.Data);
                bool unpriced = records.Any(r => r.Price < 0 && r.Data.WallWh > 0);
                bool external = records.Any(r => r.External == 1);
                bool mixed = external && records.Any(r => r.External != 1 && r.Data.WallWh > 0);
                var prices = records.Where(r => r.Price >= 0).Select(r => r.Price).Distinct().Order().ToList();
                tip.Text = records.Count == 0 ? "这段时间还没有计量记录" : prices.Count == 0 ? "请在设置中填写电价" : unpriced ? "部分时段未设置电价，未计入金额" : (prices.Count == 1 ? $"单价 {prices[0] / 10000.0:F4} 元/度" : "按 " + prices.Count + " 种电价分段结算") + "   ·   点选柱形查看";
                if (h.Budget > 0 && period == 2)
                {
                    tip.Text = $"月度预算 ¥{h.Budget / 100.0:F2}    ·    已用 {total.Cost * 10000 / h.Budget:F1}%" + (unpriced ? "   ·   有未定价时段" : "");
                }
                billInfo.Text = (mixed ? "含外部电表与模型估算，来源见 CSV。" : external ? "使用外部电表上报读数。" : "插座电量按模型估算。") + (unpriced ? "未定价时段保留电量，不追溯计费。" : "按当时单价计费，电池供电时不重复计算。");
                billInfo.Foreground = B(unpriced ? Orange : Muted);
                string[] vals = { prices.Count == 0 ? "—" : total.Bill, total.Energy, total.LoadSecs > 0 ? Wh(total.LoadWh) : "—", total.Seconds > 0 ? Duration(total.WallSecs) : "—" };
                for (int i = 0; i < 4; i++)
                {
                    primary[i].Text = vals[i];
                    primary[i].FontSize = i == 3 ? 21 : vals[i].Length >= 12 ? 20 : 25;
                }
                int count = period switch { 0 => 24, 1 => 7, 2 => (periodEnd - periodStart).Days, _ => 12 };
                var bins = new Totals[count]; pricesKnown = new bool[count];
                foreach (var r in records)
                {
                    var index = period switch { 0 => r.Slot / 12, 3 => r.Date.Month - 1, _ => (r.Date - periodStart).Days };
                    if (index >= 0 && index < count) { bins[index] += r.Data; pricesKnown[index] |= r.Price >= 0; }
                }
                bars.Bars.Clear();
                for (int i = 0; i < count; i++)
                {
                    var date = period == 3 ? periodStart.AddMonths(i) : periodStart.AddDays(i);
                    string lab = period switch { 0 => i.ToString("D2"), 1 => date.ToString("M/d"), 2 => date.Day.ToString(), _ => date.Month + " 月" };
                    string desc = period switch { 0 => $"{i:D2}:00 – {i + 1:D2}:00", 3 => date.ToString("yyyy 年 M 月"), _ => date.ToString("yyyy 年 M 月 d 日") };
                    bars.Bars.Add((lab, desc, bins[i]));
                }
                units.Text = (mixed ? "插座混合" : external ? "外部电表" : "插座估算") + "  /  " + (bins.Max(x => x.WallWh) >= 1000 ? "kWh" : "Wh");
                int selected = picked >= 0 && picked < count ? picked : Max(0, Array.FindLastIndex(bins, t => t.Seconds > 0));
                Details(selected); export.IsEnabled = records.Count > 0;
                cachedDay = h.Day; lastRead = DateTime.Now;
            }
            catch (Exception ex)
            {
                billInfo.Text = "账本暂不可用，稍后自动重试。" + ex.Message; billInfo.Foreground = B(Orange); lastRead = DateTime.Now; cachedDay = h.Day;
            }
        }
        refresh = (f, h) =>
        {
            if (cachedDay != h.Day || (DateTime.Now - lastRead).TotalSeconds > (period == 0 ? 3 : period == 1 ? 10 : 45)) ReadBills(h);
        };
    }
    void Export()
    {
        var dlg = new SaveFileDialog { FileName = $"PowerSankey_{periodStart:yyyyMMdd}-{periodEnd.AddDays(-1):yyyyMMdd}.csv", Filter = "CSV 表格 (*.csv)|*.csv", AddExtension = true, OverwritePrompt = true };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var data = meter.Records(DayKey(periodStart), DayKey(periodEnd.AddDays(-1)));
            Db.Csv(dlg.FileName, data); billInfo.Text = $"导出成功，共 {data.Count} 条分时记录。"; billInfo.Foreground = B(Mint);
        }
        catch (Exception ex) { billInfo.Text = "导出失败，请检查文件是否被占用。" + ex.Message; billInfo.Foreground = B(Orange); }
    }
}
