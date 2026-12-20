namespace Watts;

sealed class Trace : Plot
{
    public int Minutes = 5, Mode;
    public bool Tiny = false;
    public List<Frame> Points = new();
    Point? cursor = null;
    public Trace()
    {
        MouseMove += (_, e) => { if (!Tiny) { cursor = e.GetPosition(this); InvalidateVisual(); } };
        MouseLeave += (_, _) => { cursor = null; InvalidateVisual(); };
    }
    public void Set(List<Frame> series)
    {
        Points = series; InvalidateVisual();
    }
    public (double Average, double Peak) Stats()
    {
        if (Points.Count == 0) return (double.NaN, double.NaN);
        double acc = 0, secs = 0, max = 0; long start = Points[^1].Time - Minutes * 60000;
        for (int i = Points.Count - 1; i >= 0 && Points[i].Time >= start; i--)
        {
            var v = Points[i].Get(Mode);
            if (!double.IsFinite(v)) continue;
            double dt = Min(Points[i].Seconds, (Points[i].Time - start) / 1000.0);
            acc += v * dt; secs += dt; max = Max(max, v);
        }
        return (secs > 0 ? acc / secs : double.NaN, secs > 0 ? max : double.NaN);
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, w, h));
        double x0 = Tiny ? 3 : 35, x1 = w - (Tiny ? 4 : 7), y0 = Tiny ? 4 : 10, y1 = h - (Tiny ? 4 : 24);
        long end = Points.Count == 0 ? Now : Points[^1].Time;
        long start = end - Minutes * 60000;
        var (avg, peak) = Stats();
        double unit = peak > 200 ? 100 : peak > 100 ? 50 : peak > 40 ? 20 : peak > 10 ? 10 : 5;
        double ceil = double.IsFinite(peak) ? Max(unit, Ceiling(peak * 1.1 / unit) * unit) : 100;
        if (!Tiny)
        {
            for (int i = 0; i < 3; i++)
            {
                double py = y1 - (y1 - y0) * i / 2;
                LineAt(dc, PenOf(Line), x0, py, x1, py);
                Text(dc, (ceil * i / 2).ToString("0.#"), x0 - 9, py, 11.3, Muted, false, 2, true);
            }
            Text(dc, Minutes + " 分钟前", x0, h - 7, 11.5, Muted);
            Text(dc, "现在", x1, h - 7, 11.5, Muted, false, 2);
        }
        string col = Mode switch { 1 => Orange, 2 => Mint, 3 => Plum, _ => Blue };
        var stroke = PenOf(col, Tiny ? 1.8 : 2.1);
        var area = Grad((Dark ? "6A" : "40") + col, "00" + col, 90);
        List<Point> part = new();
        void cap()
        {
            if (part.Count > 1)
            {
                var line = new StreamGeometry();
                using (var ctx = line.Open())
                {
                    ctx.BeginFigure(new(part[0].X, y1), true, false); ctx.LineTo(part[0], false, false);
                    for (int k = 1; k < part.Count; k++)
                    {
                        var a = part[k - 1]; var b = part[k]; double cx = (a.X + b.X) / 2;
                        ctx.BezierTo(new(cx, a.Y), new(cx, b.Y), b, true, true);
                    }
                    ctx.LineTo(new(part[^1].X, y1), false, false);
                }
                line.Freeze(); dc.DrawGeometry(area, stroke, line);
            }
            else if (part.Count == 1) dc.DrawEllipse(B(col), null, part[0], 1.7, 1.7);
            part.Clear();
        }
        Point? last = null, hit = null; double distance = 10000; Frame hover = Frame.Blank;
        foreach (var f in Points)
        {
            if (f.Time < start) continue;
            double v = f.Get(Mode);
            if (f.Seconds == 0 || !double.IsFinite(v)) { cap(); last = null; }
            if (!double.IsFinite(v)) continue;
            var pt = new Point(x0 + (f.Time - start) * (x1 - x0) / (end - start), y1 - (y1 - y0) * v / ceil);
            part.Add(pt); last = pt;
            if (cursor is Point cur && Abs(cur.X - pt.X) < distance) { distance = Abs(cur.X - pt.X); hover = f; hit = pt; }
        }
        cap();
        if (last is Point dot)
        {
            dc.DrawEllipse(B("29" + col), null, dot, 5.5, 5.5); dc.DrawEllipse(B(col), PenOf(Surface, 1.2), dot, 3.8, 3.8);
        }
        if (Tiny) return;
        if (hit is Point pick && distance < 20)
        {
            LineAt(dc, PenOf(Muted), pick.X, y0, pick.X, y1); dc.DrawEllipse(B(col), PenOf(Surface, 1.5), pick, 4, 4);
            double xx = Clamp(pick.X - 80, 1, w - 165);
            double yy = pick.Y < (y1 + y0) / 2 ? y1 - 32 : y0;
            RectAt(dc, B(Ink), xx, yy, 164, 30, 10);
            string stamp = DateTimeOffset.FromUnixTimeMilliseconds(hover.Time).LocalDateTime.ToString("HH:mm:ss");
            Text(dc, stamp + "   " + ((Mode == 0 && !hover.Direct) || (Mode == 1 && hover.Ac == 1) ? "≈ " : "") + WattsOf(hover.Get(Mode)), xx + 82, yy + 15, 12.4, Surface, true, 1, true);
        }
        else if (!double.IsFinite(avg))
        {
            Text(dc, "等待有效采样", w / 2, h / 2 - 11, 13, Muted, false, 1);
        }
    }
}
sealed class BillPlot : Plot
{
    public List<(string Label, string Description, Totals Data)> Bars = new();
    public int Selected = -1;
    public Action<int>? Change;
    public BillPlot()
    {
        Cursor = Cursors.Hand; Focusable = true;
        KeyDown += (_, e) =>
        {
            if (Bars.Count == 0) return;
            int dest = e.Key switch { Key.Left => Selected - 1, Key.Right => Selected + 1, Key.Home => 0, Key.End => Bars.Count - 1, _ => int.MinValue };
            if (dest != int.MinValue) { Change?.Invoke(Clamp(dest, 0, Bars.Count - 1)); e.Handled = true; }
        };
        GotKeyboardFocus += (_, _) => InvalidateVisual(); LostKeyboardFocus += (_, _) => InvalidateVisual();
        MouseLeftButtonDown += (_, e) =>
        {
            Focus();
            if (Bars.Count > 0) Change?.Invoke(Clamp((int)((e.GetPosition(this).X - 38) / (ActualWidth - 44) * Bars.Count), 0, Bars.Count - 1));
        };
        MouseMove += (_, e) =>
        {
            if (Bars.Count == 0) return;
            var i = Clamp((int)((e.GetPosition(this).X - 38) / (ActualWidth - 44) * Bars.Count), 0, Bars.Count - 1);
            var b = Bars[i]; var msg = b.Description + (b.Data.Seconds > 0 ? "   " + b.Data.Energy + "  /  " + b.Data.Bill : "   暂无采样");
            if (!Equals(ToolTip, msg)) ToolTip = msg;
        };
        ToolTipService.SetInitialShowDelay(this, 100);
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, w, h));
        var n = Bars.Count; if (n == 0) return;
        double peak = Bars.Max(b => b.Data.WallWh);
        var scale = peak >= 1000 ? 1000 : 1;
        double unit = peak >= 1000 ? 500 : peak >= 100 ? 50 : peak >= 10 ? 5 : peak > 1 ? 1 : .1;
        double ceil = Max(unit, Ceiling(peak * 1.04 / unit) * unit);
        double dx = (w - 44) / n, thick = Min(dx * .68, 62);
        double y = h - 28;
        for (int j = 0; j <= 2; j++)
        {
            double yy = y - (y - 16) * j / 2;
            LineAt(dc, PenOf(Line), 40, yy, w - 6, yy);
            Text(dc, (ceil * j / 2 / scale).ToString("0.##"), 33, yy, 11.4, Muted, false, 2, true);
        }
        int stride = n >= 27 ? 5 : n > 16 ? 4 : 1;
        for (int i = 0; i < n; i++)
        {
            double x = 38 + (i + .5) * dx; double val = Bars[i].Data.WallWh / ceil * (y - 16);
            bool hot = i == Selected;
            if (hot) RectAt(dc, B(LightBlue), x - dx * .45, 4, dx * .9, y + 1, 9, IsKeyboardFocused ? PenOf(Blue) : null);
            if (Bars[i].Data.WallSecs > 0)
                RectAt(dc, hot ? Grad(Dark ? "71D7FD" : "48CAFF", "256DED", 90) : Grad(Dark ? "5689D4" : "99CDFF", Dark ? "345BAC" : "6CA2F3", 90), x - thick / 2, y - Max(val, 3), thick, Max(val, 3), Min(7, thick / 2));
            if (i % stride == 0 || hot && stride == 1) Text(dc, Bars[i].Label, x, h - 11, 11.7, hot ? Blue : Muted, hot, 1, true);
        }
    }
}
