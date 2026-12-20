namespace Watts;

abstract class Plot : FrameworkElement
{
    protected Dictionary<string, FormattedText> cache = new();
    protected FormattedText Text(DrawingContext dc, string value, double x, double y, double size, string color, bool bold = false, int align = 0, bool num = false)
    {
        string key = $"{value}|{size}|{color}|{bold}|{num}";
        if (!cache.TryGetValue(key, out var s))
        {
            if (cache.Count > 128) cache.Clear();
            var face = new Typeface(num ? Digits : Sans, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
            s = new(value, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, face, size, B(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            cache[key] = s;
        }
        dc.DrawText(s, new(x - (align == 1 ? s.Width / 2 : align == 2 ? s.Width : 0), y - s.Height / 2)); return s;
    }
    protected static void RectAt(DrawingContext dc, Brush fill, double x, double y, double w, double h, double r, Pen? edge = null)
    {
        if (w > 0 && h > 0) dc.DrawRoundedRectangle(fill, edge, new(x, y, w, h), r, r);
    }
    protected static void LineAt(DrawingContext dc, Pen p, double x, double y, double xx, double yy) => dc.DrawLine(p, new(x, y), new(xx, yy));
    protected static Pen PenOf(string color, double w = 1)
    {
        var p = new Pen(B(color), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p;
    }
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { cache.Clear(); base.OnDpiChanged(oldDpi, newDpi); }
}
sealed class FlowPlot : Plot
{
    Frame f = Frame.Blank;
    readonly double[] last = new double[6], target = new double[6], shown = new double[6];
    readonly Stopwatch clock = Stopwatch.StartNew();
    double from = -3;
    public bool Motion = true, Active = true;
    public bool DemoFreeze = false;
    public double DemoTime = 1.7;
    readonly DispatcherTimer pulse = new(DispatcherPriority.Background);
    readonly string[] marks;
    readonly string[] logoPaths ={
        "M8,2 L8,8 M16,2 L16,8 M5,8 L19,8 L19,11 C19,16 16,18 12,18 C8,18 5,16 5,11 Z M12,18 L12,22",
        "M3,7 Q3,5 5,5 L17,5 Q19,5 19,7 L19,17 Q19,19 17,19 L5,19 Q3,19 3,17 Z M22,10 L22,14 M11,8 L8,13 L13,13 L11,16",
        "M5,7 Q5,5 7,5 L17,5 Q19,5 19,7 L19,17 Q19,19 17,19 L7,19 Q5,19 5,17 Z M9,9 L15,9 L15,15 L9,15 Z M8,2 L8,5 M12,2 L12,5 M16,2 L16,5 M8,19 L8,22 M12,19 L12,22 M16,19 L16,22 M2,8 L5,8 M2,12 L5,12 M2,16 L5,16 M19,8 L22,8 M19,12 L22,12 M19,16 L22,16",
        "M2,4 L2,19 M2,6 L21,6 Q22,6 22,8 L22,16 L2,16 M6,19 L12,19 M12,10 A2.5,2.5 0 1 0 12,12 M18.5,10 A2.5,2.5 0 1 0 18.5,12",
        "M12,2 L22,7.5 L12,13 L2,7.5 Z M2,12 L12,17.5 L22,12 M2,16.5 L12,22 L22,16.5",
        "M3,16 L3,6 Q3,4 5,4 L19,4 Q21,4 21,6 L21,16 Z M1,19 L23,19"
    };
    readonly Geometry[] symbols;
    readonly Pen ghost;
    public FlowPlot()
    {
        symbols = logoPaths.Select(x => { var g = Geometry.Parse(x); g.Freeze(); return g; }).ToArray();
        marks = Dark ? new[] { "6CA9FF", "25D6BB", "B598FF", "FFB255" } : new[] { "2379F4", "0DBFAE", "8B64FA", "FF9B37" };
        ghost = new Pen(B(Muted), 1.2) { DashStyle = DashStyles.Dash }; ghost.Freeze();
        pulse.Tick += (_, _) => { if (IsVisible && Motion) InvalidateVisual(); };
        Loaded += (_, _) => Tune(); Unloaded += (_, _) => pulse.Stop();
        IsVisibleChanged += (_, _) => Tune();
        MouseMove += (_, e) =>
        {
            var pt = e.GetPosition(this);
            string hint = pt.X > ActualWidth * .6 ? pt.Y < ActualHeight * .34 ? "CPU 封装读数独立计入，核心和核显子项不重复累计。" : pt.Y < ActualHeight * .67 ? "独显功率优先由驱动提供，休眠和缺读数会单独标注。" : "含内屏、主板、内存、风扇和电脑供电的外设。独立插墙的屏幕单列。详见「设置 → 填写参考」。"
            : pt.X < 245 ? "适配器为直流输出估算。墙上插座的取电还包含适配器损耗。" : "流带宽度随功率变化，亮带沿供电方向移动。";
            if (!Equals(ToolTip, hint)) ToolTip = hint;
        };
        ToolTipService.SetInitialShowDelay(this, 650);
    }
    public void Tune()
    {
        pulse.Stop(); pulse.Interval = TimeSpan.FromMilliseconds(Active ? 40 : 110);
        if (IsLoaded && IsVisible && Motion && !DemoFreeze) pulse.Start();
        InvalidateVisual();
    }
    public void Update(Frame next)
    {
        var init = f.Time == 0 || f.Ac != next.Ac || f.Kind != next.Kind || f.Source != next.Source || f.GpuMode != next.GpuMode;
        f = next;
        Array.Copy(shown, last, 6); from = clock.Elapsed.TotalSeconds;
        double Z(double v) => double.IsFinite(v) ? Max(0, v) : 0;
        double cpu = Z(f.Cpu), gpu = Z(f.Gpu), other = Z(f.Other);
        double sum = cpu + gpu + other;
        double charge = f.Ac == 1 && f.Battery > 0 ? Z(f.Adapter - f.Load) : 0;
        double discharge = f.Ac == 1 ? Z(-f.Battery) : 0;
        double load = Z(f.Load);
        double scale = Min(126, 60 + Sqrt(Abs(load + charge)) * 6.6) / Max(1, Max(sum, load) + charge);
        // Bound all output silhouettes, including a high-rate charging branch.
        if (charge > 0) scale = Min(scale, 86 / charge);
        if (discharge > 0) scale = Min(scale, 91 / discharge);
        if (cpu > 0) scale = Min(scale, 94 / cpu);
        if (other > 0) scale = Min(scale, 78 / other);
        target[0] = cpu * scale; target[1] = gpu * scale; target[2] = other * scale;
        target[3] = load * scale; target[4] = charge * scale; target[5] = discharge * scale;
        if (init || !Motion || DemoFreeze) { Array.Copy(target, last, 6); Array.Copy(target, shown, 6); }
        Accessible(this, $"{f.Source}，整机{f.State} {WattsOf(f.Load)}，CPU 封装 {WattsOf(f.Cpu)}，独显 {f.GpuName}，其他 {WattsOf(f.Other)}");
        InvalidateVisual();
    }
    void Symbol(DrawingContext dc, int id, double x, double y, double size, string ink, double stroke = 1.8)
    {
        dc.PushTransform(new TranslateTransform(x - size / 2, y - size / 2)); dc.PushTransform(new ScaleTransform(size / 24, size / 24));
        dc.DrawGeometry(null, PenOf(ink, stroke), symbols[id]); dc.Pop(); dc.Pop();
    }
    double sweepX;
    double light(double x) => Max(0, 1 - Abs(sweepX - x) / 86);
    void Band(DrawingContext dc, double x, double y, double end, double to, double thick, string start, string finish, bool unscaled = false)
    {
        double a = x + (end - x) * .49, b = end - (end - x) * .49;
        if (unscaled)
        {
            var dashed = new StreamGeometry(); using (var g = dashed.Open())
            {
                g.BeginFigure(new(x, y), false, false); g.BezierTo(new(a, y), new(b, to), new(end, to), true, false);
            }
            dc.DrawGeometry(null, ghost, dashed); return;
        }
        if (thick <= .03) return;
        double h = Max(.55, thick / 2);
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new(x, y - h), true, true);
            g.BezierTo(new(a, y - h), new(b, to - h), new(end, to - h), true, false);
            g.LineTo(new(end, to + h), true, false);
            g.BezierTo(new(b, to + h), new(a, y + h), new(x, y + h), true, false);
        }
        geo.Freeze();
        var fill = Grad((Dark ? "A6" : "A5") + start, (Dark ? "CE" : "BC") + finish);
        var edge = new Pen(Grad("84" + start, "9C" + finish), .8);
        dc.DrawGeometry(fill, edge, geo);
        dc.DrawGeometry(Grad("47FFFFFF", "00FFFFFF", "1424357A", 90), null, geo);
        if (thick >= 8)
        {
            var rim = new StreamGeometry();
            using (var g = rim.Open())
            {
                g.BeginFigure(new(x, y - h + 1.65), false, false);
                g.BezierTo(new(a, y - h + 1.65), new(b, to - h + 1.65), new(end, to - h + 1.65), true, false);
            }
            dc.DrawGeometry(null, PenOf("50FFFFFF", 1.25), rim);
        }
        if (sweepX > x - 84 && sweepX < end + 84)
        {
            var shine = new LinearGradientBrush
            {
                StartPoint = new(sweepX - 84, 0),
                EndPoint = new(sweepX + 84, 0),
                MappingMode = BrushMappingMode.Absolute,
                GradientStops = new() { new(C("00FFFFFF"), 0), new(C("32FFFFFF"), .33), new(C("83FFFFFF"), .53), new(C("00FFFFFF"), 1) }
            };
            dc.DrawGeometry(shine, null, geo);
        }
    }
    void Rail(DrawingContext dc, double x, double y, double h, double w, string col, bool capped = true)
    {
        h = Max(capped ? 8 : 1, h);
        double r = Min(7, Min(h, w) * .45);
        RectAt(dc, B("17" + col), x - w / 2 - 3, y - h / 2 - 2, w + 6, h + 5, r + 3);
        RectAt(dc, Grad(col, Dark ? "B0" + col : "CA" + col, 78), x - w / 2, y - h / 2, w, h, r, PenOf("C0" + col, .85));
        RectAt(dc, Grad("56FFFFFF", "00FFFFFF", 6), x - w / 2 + .65, y - h / 2 + .7, w - 1.3, h - 1.4, r - .4);
        if (light(x) > .01)
        {
            dc.PushOpacity(light(x) * .48); RectAt(dc, B("FFFFFF"), x - w / 2, y - h / 2, w, h, r); dc.Pop();
        }
    }

    public string Device = "PC";
    void Small(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        bool dense = w < 470 || h < 154;
        double cell = Min(h / (f.Integrated ? 2 : 3), dense ? 60 : 90);
        double cy = h / 2;
        double source = dense ? 72 : 98, end = dense ? w - 85 : w - 134, center = (source + end) / 2;
        if (end - source < 100) return;
        bool charging = f.Battery > 0 && f.Ac == 1 && double.IsFinite(f.Adapter), hybrid = f.Battery < 0 && f.Ac == 1;
        double ratio = Min(1, (cell - 4) / Max(1, Max(shown[0], Max(shown[1], shown[2]))));
        ratio = Min(ratio, h * .54 / Max(1, shown[3] + shown[4]));
        double load = shown[3] * ratio, charge = shown[4] * ratio, fromBattery = shown[5] * ratio;
        double baseY = charging ? cy - h * .12 : cy;
        bool uncertain = !double.IsFinite(f.Load) || f.Kind == 4 || f.Kind == 3;
        double sy = hybrid ? h * .28 : cy;
        var input = f.Ac == 0 ? marks[1] : marks[0];
        string sourceName = f.Ac == 0 ? "电池" : f.Ac == 1 ? "适配器" : "电源";
        string primary = f.Ac == 0 ? (f.Battery < 0 ? WattsOf(-f.Battery) : "—") : double.IsFinite(f.Adapter) ? "≈" + WattsOf(f.Adapter) : "—";
        double leftHalf = (source - 6) / 2;
        Text(dc, sourceName, leftHalf, sy - 10, dense ? 11.3 : 13, Mid, true, 1);
        Text(dc, primary, leftHalf, sy + 9, dense ? 12.5 : 15, Ink, true, 1, true);
        Band(dc, source, sy - charge / 2, center, baseY - fromBattery / 2, load - fromBattery, input, marks[0], uncertain);
        if (!uncertain) Rail(dc, source, sy, load + charge - fromBattery, 7, input);
        if (hybrid)
        {
            var yy = h * .745;
            Text(dc, "电池", leftHalf, yy - 9, 11.5, Mid, true, 1);
            Text(dc, WattsOf(-f.Battery), leftHalf, yy + 8, 12, Ink, true, 1, true);
            Band(dc, source, yy, center, baseY + load / 2 - fromBattery / 2, fromBattery, marks[1], marks[0], uncertain);
            Rail(dc, source, yy, fromBattery, 7, marks[1]);
        }
        if (charging)
        {
            double yy = h - 20 - charge / 2;
            Band(dc, source, cy + load / 2, center, yy, charge, input, marks[1]);
            Rail(dc, center, yy, charge, 7, marks[1]);
            Text(dc, "充电 " + WattsOf(f.Battery), center, h - 10, 11.4, Mint, true, 1);
        }
        string[] labels = { "CPU", "GPU", "其他" };
        string[] nums = { WattsOf(f.Cpu), f.GpuName, double.IsFinite(f.Other) ? (f.Direct || f.FromMeter ? "" : "≈") + WattsOf(f.Other) : "—" };
        double sum = (shown[0] + shown[1] + shown[2]) * ratio;
        double top = baseY - sum / 2;
        for (int i = 0; i < 3; i++)
        {
            if (i == 1 && f.Integrated) continue;
            var yy = cy + (f.Integrated ? (i == 0 ? -.5 : .5) : i - 1) * cell;
            var bar = shown[i] * ratio;
            var missing = nums[i] == "—" || i == 1 && f.GpuMode == 3;
            bool dashed = missing || Abs(sum - load) > 1 || !double.IsFinite(f.Load);
            if (bar > 0 || dashed) Band(dc, center, dashed ? baseY : top + bar / 2, end, yy, bar, marks[0], marks[i + 1], dashed);
            if (!dashed && bar > 0) Rail(dc, end, yy, bar, 7, marks[i + 1]);
            else dc.DrawEllipse(B(Line), null, new(end, yy), 3.4, 3.4);
            var tx = end + (dense ? 11 : 51);
            if (!dense)
            {
                var col = i == 0 ? Mint : i == 1 ? Plum : Orange;
                RectAt(dc, B((Dark ? "33" : "20") + marks[i + 1]), end + 11, yy - 15, 30, 30, 11);
                Symbol(dc, i + 2, end + 26, yy, 18, col);
            }
            Text(dc, labels[i], tx, yy - 9, dense ? 10.8 : 12, Mid, true);
            Text(dc, nums[i], tx, yy + 8, dense ? 12.6 : 14.5, Ink, true, 0, true);
            top += bar;
        }
        Rail(dc, center, baseY, Max(26, load), dense ? 20 : 26, marks[0]);
        Symbol(dc, 5, center, baseY, dense ? 15 : 19, "FFFFFF");
    }

    protected override void OnRender(DrawingContext dc)
    {
        double now = DemoFreeze ? DemoTime : clock.Elapsed.TotalSeconds;
        if (!Motion) Array.Copy(target, shown, 6);
        else
        {
            double t = DemoFreeze ? 1 : Clamp((now - from) / .74, 0, 1); t = t * t * (3 - 2 * t);
            for (int i = 0; i < 6; i++) shown[i] = last[i] + (target[i] - last[i]) * t;
        }
        sweepX = Motion ? (now % 3.4) / 3.4 * 850 - 60 : -500;
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, ActualWidth, ActualHeight));
        if (ActualWidth < 705 || ActualHeight < 200)
        {
            sweepX = Motion ? (now % 3.4) / 3.4 * (ActualWidth + 125) - 70 : -500;
            Small(dc); return;
        }
        double fit = Min(ActualWidth / 743, ActualHeight / 232), logical = ActualWidth / fit;
        dc.PushTransform(new TranslateTransform(0, (ActualHeight - 232 * fit) / 2));
        dc.PushTransform(new ScaleTransform(fit, fit));
        double left = 117, mid = 117 + (logical - 290) * .46, right = logical - 173;
        sweepX = Motion ? (now % 3.4) / 3.4 * (logical + 80) - 60 : -500;
        double y = 116;
        bool charging = f.Ac == 1 && f.Battery > 0 && f.Kind == 1, hybrid = f.Ac == 1 && f.Battery < 0 && f.Kind == 1;
        bool bat = f.Ac == 0;
        double total = shown[3], charge = shown[4], supp = shown[5];
        if (charging) y = 87;
        bool bad = !double.IsFinite(f.Load) || f.Ac < 0 || (f.Ac == 1 && f.Kind == 4);
        double chipSum = shown[0] + shown[1] + shown[2];
        bool mismatch = (f.Kind == 2 || f.Kind == 5) && (!double.IsFinite(f.Other) || Abs(chipSum - total) > .6);
        string src = bat ? marks[1] : marks[0], center = Dark ? "619FFF" : "376FFA";
        double bottom = charging ? 211 - charge / 2 : 195;
        double sy = 116, mainOut = total - supp;
        if (hybrid) sy = 67;
        if (bad) Band(dc, left, sy, mid, y, 0, src, center, true);
        else if (charging)
        {
            Band(dc, left, sy - charge / 2, mid, y, total, src, center);
            Band(dc, left, sy + total / 2, mid, bottom, charge, src, marks[1]);
        }
        else if (hybrid)
        {
            Band(dc, left, sy, mid, y - supp / 2, mainOut, src, center);
            Band(dc, left, 181, mid, y + mainOut / 2, supp, marks[1], center);
        }
        else Band(dc, left, sy, mid, y, total, src, center, f.Kind == 3);
        double top = y - chipSum / 2;
        double[] pos = f.Integrated ? new double[] { 63, 116, 171 } : new double[] { Max(40, 8 + shown[0] / 2), 116, Min(192, 224 - shown[2] / 2) };
        string[] names = { "CPU 封装", "独立显卡", "其他硬件" };
        string[] nums = { WattsOf(f.Cpu), f.GpuName, (double.IsFinite(f.Other) ? (f.Direct || f.FromMeter ? "差额  " : "≈ ") + WattsOf(f.Other) : "未分项") };
        for (int j = 0; j < 3; j++)
        {
            if (j == 1 && f.Integrated) continue;
            double thick = shown[j], ty = pos[j]; var col = marks[j + 1];
            bool missing = j == 0 ? !double.IsFinite(f.Cpu) : j == 1 ? !double.IsFinite(f.Gpu) : !double.IsFinite(f.Other);
            if (thick > .03 || missing) Band(dc, mid, mismatch || bad ? y : top + thick / 2, right, ty, thick, center, col, mismatch || bad || missing);
            top += thick;
            if (!missing && !mismatch && !bad && thick > 0) Rail(dc, right, ty, thick, 10, col);
            else dc.DrawEllipse(B(Line), null, new(right, ty), 4, 4);
            string ic = j == 0 ? Mint : j == 1 ? Plum : Orange;
            RectAt(dc, B((Dark ? "30" : "1B") + col), right + 22, ty - 18, 36, 36, 12);
            Symbol(dc, j + 2, right + 40, ty, 21, ic);
            Text(dc, names[j], right + 71, ty - 12, 12.8, Mid, true);
            Text(dc, nums[j], right + 71, ty + 11, nums[j].Length > 10 ? 15.8 : 18.3, Ink, true, 0, true);
        }
        if (!bad)
        {
            Rail(dc, left, sy, charging ? total + charge : mainOut, 12, src);
            if (hybrid) Rail(dc, left, 181, supp, 12, marks[1]);
            if (charging) Rail(dc, mid, bottom, charge, 12, marks[1]);
        }
        Rail(dc, mid, y, Max(42, total), 32, center);
        Symbol(dc, 5, mid, y, 21, "FFFFFF", 2);
        Text(dc, Device, mid, Max(10, y - Max(42, total) / 2 - 17), 13.4, Mid, true, 1, true);
        if (charging)
        {
            Symbol(dc, 1, mid + 32, bottom, 20, Mint);
            Text(dc, "充入  " + WattsOf(f.Battery), mid + 49, bottom - 8, 13, Mint, true);
            Text(dc, "损耗 ≈ " + WattsOf(Max(0, f.Adapter - f.Load - f.Battery)), mid + 49, bottom + 10, 11.5, Muted);
        }
        if (hybrid || bat) Origin(dc, 1, 53, hybrid ? 181 : sy, Mint, "电池放电", f.Battery < 0 ? WattsOf(-f.Battery) : "无读数", hybrid);
        if (!bat) Origin(dc, 0, 53, sy, Blue, "适配器", "" + (double.IsFinite(f.Adapter) ? "≈ " + WattsOf(f.Adapter) : "—"), hybrid);
        dc.Pop(); dc.Pop();
    }
    void Origin(DrawingContext dc, int id, double x, double y, string ic, string title, string val, bool small)
    {
        var size = small ? 32 : 44;
        RectAt(dc, B(id == 1 ? Sea : LightBlue), x - size / 2, y - 25 - size / 2, size, size, small ? 12 : 16);
        Symbol(dc, id, x, y - 25, small ? 20 : 25, ic, 2);
        Text(dc, title, x, y + 13, 13.3, Mid, true, 1);
        Text(dc, val, x, y + 36, small ? 16 : 18, Ink, true, 1, true);
    }
}
