namespace Watts;

sealed partial class PanelWindow
{
    public void LiveCheck()
    {
        if (!Lab) return;
        Loaded += async (_, _) =>
        {
            string log = Path.Combine(Home, "livecheck.txt");
            File.WriteAllText(log, "");
            void Check(bool ok, string msg) { File.AppendAllText(log, (ok ? "PASS " : "FAIL ") + msg + "\n"); if (!ok) throw new Exception(msg); }
            async System.Threading.Tasks.Task Pause(int time = 400)
            {
                await System.Threading.Tasks.Task.Delay(time);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Update(true);
            }
            async System.Threading.Tasks.Task VerifyLayout(Func<bool> matches, string action)
            {
                var elapsed = Stopwatch.StartNew();
                do
                {
                    await Pause(120);
                    if (matches() && !NeedsReflow())
                    {
                        Check(true, action);
                        return;
                    }
                }
                while (elapsed.Elapsed.TotalSeconds < 6);
                Check(false, $"{action} (window {ActualWidth}×{ActualHeight}, view {viewW}×{viewH}, compact {compact}, graph {flow?.ActualWidth}×{flow?.ActualHeight}, pending={resizeDelay.IsEnabled}, builds={layoutGeneration})");
            }
            try
            {
                await Pause(800);
                var initial = meter.Last;
                Check(ActualWidth > 700 && ActualHeight > 610, $"Active WPF window {ActualWidth} x {ActualHeight}");
                Check(flow != null && flow.IsLoaded && flow.IsVisible, "Sankey ready");
                byte[] Sample()
                {
                    var img = new RenderTargetBitmap(768, 232, 96, 96, PixelFormats.Pbgra32); img.Render(flow!);
                    byte[] values = new byte[768 * 232 * 4]; img.CopyPixels(values, 768 * 4, 0); return values;
                }
                var first = Sample(); bool changed = false;
                for (int i = 0; i < 12 && !changed; i++) { await Pause(175); changed = !first.AsSpan().SequenceEqual(Sample()); }
                Check(changed, "Sankey frame changed");
                await Pause(2350);
                Check(initial.Time != meter.Last.Time, "Live sample refresh");
                Width = 360; Height = 192;
                await VerifyLayout(() => compact && flow != null && flow.ActualWidth > 310 && flow.ActualHeight > 115, "Compact after resize");
                int settled = layoutGeneration;
                await Pause(800);
                Check(layoutGeneration == settled, $"Compact layout remains stable ({settled} → {layoutGeneration})");
                Width = 704; Height = 548;
                await VerifyLayout(() => !compact && flow != null && viewW > 680, "Expand with details");
                var rect = CurrentBounds();
                ToggleFull();
                var h = new WindowInteropHelper(this).Handle;
                await VerifyLayout(() => cinema && Monitor(h, out var mon) && Abs(ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX - (mon.All.Right - mon.All.Left)) <= 2 && Abs(ActualHeight * VisualTreeHelper.GetDpi(this).DpiScaleY - (mon.All.Bottom - mon.All.Top)) <= 2, "Full screen uses monitor bounds");
                ToggleFull();
                await VerifyLayout(() => !cinema && Abs(rect.Width - ActualWidth) <= 2 && Abs(rect.Height - ActualHeight) <= 2, "Fullscreen restores window");
                Maximize(); await Pause(500); Check(WindowState == WindowState.Maximized, "Maximized"); Maximize(); await Pause(600);
                Width = 852; Height = 744; await Pause(500);
                ToggleFocus(); await Pause(); Check(compact, "Manual focus"); ToggleFocus(); await Pause(); Check(!compact, "Manual restore");
                Navigate(4); await Pause();
                int original = meter.Header.Price;
                int varied = original == 7102 ? 7312 : 7102;
                priceBox.Text = (varied / 10000d).ToString("F4"); newTheme = 2; bgSeconds = 1;
                saveBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Pause(2450);
                Check(meter.Header.Price == varied && meter.Header.IntervalSetting == 1 && Dark, "Price + theme + interval applied");
                Navigate(3); await Pause();
                Check(records.Any(r => r.Price == original) && records.Any(r => r.Price == varied), "Historical price preserved");
                Navigate(4); priceBox.Text = "0.7000"; newTheme = 0; bgSeconds = 2; SaveOptions(); await Pause(1300);
                Check(meter.Header.Price == 7000 && meter.Header.IntervalSetting == 2, "Settings restored");
                Navigate(2); await VerifyLayout(() => Abs(ActualWidth - 292) < 1 && Abs(ActualHeight - 112) < 1, "Mini view size");
                Navigate(1); await VerifyLayout(() => ActualWidth > 700 && flow != null, "Restore from mini view");
                Navigate(8); await Pause(); Check(page == 8, "Sensor panel");
                Check(!DiagnosticText().Contains(Environment.UserName + "\\") && !DiagnosticText().Contains(Home), "Compatibility export privacy");
                Navigate(3); await Pause();
                var sums = records.Aggregate(default(Totals), (total, row) => total + row.Data);
                Check(Abs(sums.Cost - meter.Header.Today.Cost) < .0005, "Database, pending records and current daily total agree");
                Check(records.All(r => Abs(r.Data.Cost - r.Data.WallWh * Max(0, r.Price) / 1e7) < 1e-9), "Row-level cost reconciliation");
                File.AppendAllText(log, "PASS all live tests\n");
            }
            catch (Exception e) { Log(e); File.AppendAllText(log, e.ToString() + "\n"); Environment.ExitCode = 2; }
            finally { Close(); }
        };
    }
    public int RenderTests(bool verify)
    {
        if (!Lab) return 3;
        rendering = true; string dir = Path.Combine(Home, "shots"); Directory.CreateDirectory(dir);
        string log = Path.Combine(dir, "report.txt"); File.WriteAllText(log, "");
        void Report(string s) => File.AppendAllText(log, s + "\n");
        void Shot(string name)
        {
            if (flow != null) { flow.DemoFreeze = true; flow.Tune(); }
            var dim = new Size(root.Width, root.Height);
            root.Measure(dim); root.Arrange(new Rect(dim)); root.UpdateLayout();
            double scale = page == 1 && Width > 0 ? Width / dim.Width : 1;
            var img = new RenderTargetBitmap((int)Round(dim.Width * scale), (int)Round(dim.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); img.Render(root);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(img));
            using var stream = File.Create(Path.Combine(dir, name + ".png")); enc.Save(stream); Report(name);
        }
        opts.Theme = 1; Build(1); Shot("home");
        if (verify) MoreTests(Shot, Report);
        return 0;
    }
    void MoreTests(Action<string> shot, Action<string> report)
    {
        static void Assert(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        static IEnumerable<Button> Buttons(DependencyObject node)
        {
            if (node is Button b) yield return b;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) foreach (var c in Buttons(VisualTreeHelper.GetChild(node, i))) yield return c;
        }
        void Press(string name)
        {
            // A tab switch replaces the ContentControl. Let WPF attach its new buttons.
            root.Measure(new Size(root.Width, root.Height));
            root.Arrange(new Rect(0, 0, root.Width, root.Height));
            root.UpdateLayout();
            var btn = Buttons(root).FirstOrDefault(b => b.Content as string == name || AutomationProperties.GetName(b) == name) ?? throw new InvalidOperationException(name);
            Assert(btn.IsEnabled, name + " disabled"); btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Assert(meter.Header.Sequence > 0 && meter.Last.Cpu > 0, "Live CPU");
        Assert(!meter.Stale, "data stale");
        Assert(Marshal.SizeOf<Info>() == 624 && Marshal.SizeOf<Frame>() == 144, "Protocol");
        foreach (var size in new[] { (350, 186), (460, 232), (605, 416), (680, 535), (750, 600), (840, 675), (1024, 768), (1280, 552), (1440, 900), (700, 1040), (1920, 1080) })
        {
            Width = size.Item1; Height = size.Item2; Build(1); shot($"size-{size.Item1}x{size.Item2}");
        }
        Width = 852; Height = 744; Build(1);
        Press("账单"); shot("bill");
        Assert(records.Count > 0 && records.Sum(x => x.Data.Seconds) > 0, "SQLite read");
        Db.Csv(Path.Combine(Home, "test.csv"), records);
        Press("近 7 天"); shot("week"); Press("月"); shot("month"); Press("年"); shot("year");
        Press("上一时段"); shot("empty"); Press("下一时段");
        Press("传感器"); shot("devices"); Press("供电记录"); shot("events"); Press("兼容诊断"); shot("diagnostic"); Press("功耗明细");
        Press("设置"); shot("settings");
        var old = otherBox.Text;
        Press("填写参考"); shot("guide");
        Press("功率举例"); shot("guide-specs");
        Press("去分项试算");
        Press("双屏采集"); shot("guide-sum");
        Assert(guideInputs[5].Text == "0", "Externally powered display excluded");
        Press("计入哪些"); Press("分项试算");
        Assert(guideInputs[4].Text == "2", "Switching tabs keeps the worksheet");
        Press("填回其他硬件");
        Assert(otherBox.Text == "20.00", "Worksheet replaces rather than adds to existing value");
        Press("填写参考"); Press("分项试算"); Press("台式机");
        Press("取消"); Assert(otherBox.Text == "20.00", "Cancel preserves unsaved input");
        Press("填写参考"); Press("分项试算"); Press("笔记本");
        guideInputs[4].Text = "1.25"; guideInputs[5].Text = "6.50";
        Press("填回其他硬件"); Assert(otherBox.Text == "19.75", "Fractional capture and portable monitor");
        Press("填写参考"); Press("分项试算"); Press("台式机");
        var accept = Buttons(root).Single(x => x.Content as string == "填回其他硬件");
        guideInputs[0].Text = "80";
        Assert(!accept.IsEnabled, "Out-of-range total rejected"); shot("guide-limit");
        guideInputs[0].Text = "-2"; Assert(!accept.IsEnabled, "Negative values rejected");
        guideInputs[0].Text = "1.001"; Assert(!accept.IsEnabled, "Extra decimals rejected");
        Press("清空"); Assert(!accept.IsEnabled, "Blank worksheet does not silently replace a saved value");
        Press("台式机"); Press("填回其他硬件"); Assert(otherBox.Text == "27.00", "Desktop subtotal");
        Press("取消更改"); Assert(otherBox.Text == old, "Guide cannot change persisted estimate by itself");
        opts.Theme = 2; Build(4); Press("填写参考"); Press("分项试算"); Press("双屏采集"); shot("guide-dark"); Press("取消");
        opts.Theme = 1; Build(4);
        report("PASS hardware guide, presets, external power boundaries, validation, cancel and unsaved draft.");
        Press("预算与数据源"); shot("advanced"); Press("返回");
        Press("辅助校准"); shot("calibrate"); Press("关闭校准");
        priceBox.Text = "-2"; SaveOptions(); Assert(note.Text.StartsWith("电价"), "reject invalid tariff");
        Press("取消更改");
        opts.Theme = 2; Build(1); shot("dark");
        Build(2); shot("mini");
        Build(1);
        var f = meter.Last;
        f.Ac = 1; f.Percent = 52; f.Cpu = 20; f.Gpu = 6; f.GpuMode = 1; f.Other = 12; f.Kind = 1; f.Battery = 36; f.Load = 38; f.Adapter = 78; f.Wall = 78 / .9;
        refresh!(f, meter.Header); shot("charging");
        f.Percent = 93; f.Cpu = 53; f.Gpu = 111; f.Battery = -17; f.Load = 176; f.Adapter = 159; f.Wall = 159 / .9;
        refresh!(f, meter.Header); shot("hybrid");
        f.Ac = 0; f.Battery = -21; f.Adapter = f.Wall = 0; f.Cpu = 11; f.Gpu = double.NaN; f.GpuMode = 3; f.Load = 21; f.Other = 10; f.Kind = 2;
        refresh!(f, meter.Header); shot("battery");
        f.Cpu = 30; f.Other = double.NaN; refresh!(f, meter.Header); shot("mismatch");
        refresh!(Frame.Blank, meter.Header); shot("gap");
        var points = new List<Frame>(); f.Cpu = 10; f.Seconds = 2;
        for (int i = 0; i < 45; i++) points.Add(f);
        var z = Baseline(points, 90, false, 1, 1);
        Assert(z.ok && Abs(z.mean - 11) < .0001, "battery reference");
        f.Ac = 1; f.HasBattery = 0; f.Battery = double.NaN; f.GpuMode = 5; f.Gpu = double.NaN; f.Cpu = 18;
        var desktop = Baseline(Enumerable.Repeat(f, 15).ToArray(), 30, true, .90, .90);
        Assert(desktop.ok && Abs(desktop.mean - 20) < .0001, "Desktop calibration without a battery or discrete GPU");
        f.GpuMode = 0;
        Assert(!Baseline(Enumerable.Repeat(f, 15).ToArray(), 30, true, .90, .90).ok, "Do not silently treat an unknown GPU as absent");
        report("PASS protocol, live sensor read, tabs, SQL, export, tariff validation, D3 and battery calibration.");
    }
}
