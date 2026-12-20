namespace Watts;

sealed partial class PanelWindow
{
    bool cinema, focusOnly, compact, layoutBusy, rememberMax, preMax, ready;
    Rect beforeCinema, previousMain;
    double viewW = W, viewH = Ht, topBar = 68;
    readonly DispatcherTimer resizeDelay = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(45) };
    double renderedWidth, renderedHeight;
    int layoutGeneration;
    bool NeedsReflow() => page == 1 && (Abs(ActualWidth - renderedWidth) > .75 || Abs(ActualHeight - renderedHeight) > .75);
    readonly string placementFile = Path.Combine(Home, "window.txt");
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public NativeRect All, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)] struct PointI { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Limits { public PointI Reserved, Max, Pos, MinTrack, MaxTrack; }
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint hwnd, uint option);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(nint mon, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    static bool Monitor(nint hwnd, out MonitorInfo m)
    {
        m = new() { Size = Marshal.SizeOf<MonitorInfo>() }; return GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref m);
    }
    void PrepareResize()
    {
        SetChrome();
        shell.Stretch = Stretch.Uniform;
        shell.HorizontalAlignment = Align.Stretch; shell.VerticalAlignment = VA.Stretch;
        resizeDelay.Tick += (_, _) =>
        {
            resizeDelay.Stop();
            if (!ready || layoutBusy || page != 1 || WindowState == WindowState.Minimized || !NeedsReflow()) return;
            Build(1);
        };
        SizeChanged += (_, _) => QueueSize();
        DpiChanged += (_, _) => QueueSize();
        Loaded += (_, _) =>
        {
            ready = true;
            if (rememberMax && page != 2) WindowState = WindowState.Maximized;
            QueueSize();
        };
        Closing += (_, _) => { ready = false; resizeDelay.Stop(); if (!rendering && page != 2) SavePlacement(); };
    }
    void QueueSize()
    {
        if (!ready || page != 1 || rendering || resizeDelay.IsEnabled || !NeedsReflow()) return;
        resizeDelay.Start();
    }
    void SetChrome()
    {
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, CornerRadius = new(0), ResizeBorderThickness = new Thickness(cinema || page == 2 ? 0 : 7), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
    }
    bool HandleLimits(nint hwnd, nint data)
    {
        if (!Monitor(hwnd, out var display)) return false;
        var b = cinema ? display.All : display.Work;
        var limits = Marshal.PtrToStructure<Limits>(data);
        limits.Pos.X = b.Left - display.All.Left; limits.Pos.Y = b.Top - display.All.Top;
        limits.Max.X = b.Right - b.Left; limits.Max.Y = b.Bottom - b.Top;
        if (cinema) limits.MaxTrack = limits.Max;
        if (page != 2)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            limits.MinTrack.X = (int)Ceiling(MinWidth * dpi.DpiScaleX);
            limits.MinTrack.Y = (int)Ceiling(MinHeight * dpi.DpiScaleY);
        }
        Marshal.StructureToPtr(limits, data, false); return true;
    }
    Rect CurrentBounds() => WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
    void SavePlacement()
    {
        try
        {
            var b = cinema ? beforeCinema : CurrentBounds();
            if (b.IsEmpty || !double.IsFinite(b.Left + b.Top + b.Width + b.Height) || b.Width < 345 || b.Height < 170) return;
            bool mx = cinema ? preMax : WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Minimized) mx = rememberMax;
            File.WriteAllText(placementFile, $"{Round(b.X)} {Round(b.Y)} {Round(b.Width)} {Round(b.Height)} {(mx ? 1 : 0)}");
        }
        catch (Exception ex) { Log(ex); }
    }
    Rect SavedBounds()
    {
        var a = SystemParameters.WorkArea;
        double initial = Min(1, Min((a.Width - 24) / W, (a.Height - 24) / Ht));
        Rect def = new(a.Left + Round((a.Width - W * initial) / 2), a.Top + Round((a.Height - Ht * initial) / 2), Round(W * initial), Round(Ht * initial));
        if (!File.Exists(placementFile) || rendering) return def;
        try
        {
            var v = File.ReadAllText(placementFile).Split(' ').Select(int.Parse).ToArray();
            if (v.Length == 5 && v[2] >= 350 && v[3] >= 185 && v[2] <= SystemParameters.VirtualScreenWidth && v[3] <= SystemParameters.VirtualScreenHeight)
            {
                Rect b = new(v[0], v[1], v[2], v[3]);
                if (b.Left + 145 >= SystemParameters.VirtualScreenLeft && b.Top >= SystemParameters.VirtualScreenTop && b.Top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 52 && b.Left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 145)
                {
                    rememberMax = v[4] == 1; return b;
                }
            }
        }
        catch (Exception) {/* invalid placement should not prevent startup */}
        return def;
    }
    void ApplyRect(Rect b)
    {
        if (b.IsEmpty || !double.IsFinite(b.X + b.Y + b.Width + b.Height)) return;
        Width = b.Width; Height = b.Height; Left = b.Left; Top = b.Top;
    }
    void Readable()
    {
        if (cinema || WindowState == WindowState.Maximized) return;
        var a = SystemParameters.WorkArea;
        double targetW = Min(852, a.Width - 12), targetH = Min(744, a.Height - 12);
        if (Width >= targetW && Height >= targetH) return;
        double w = Max(Width, targetW), h = Max(Height, targetH);
        double x = Left + (Width - w) / 2, y = Top + (Height - h) / 2;
        if (a.Contains(new Point(Left + Width / 2, Top + Height / 2)))
        {
            x = Clamp(x, a.Left, Max(a.Left, a.Right - w)); y = Clamp(y, a.Top, Max(a.Top, a.Bottom - h));
        }
        else y = Max(SystemParameters.VirtualScreenTop, y);
        ApplyRect(new(x, y, w, h));
    }
    void Place(int prev, bool first)
    {
        if (page == 2)
        {
            MinWidth = 0; MinHeight = 0;
            if (first || prev != 2)
            {
                WindowState = WindowState.Normal; ResizeMode = ResizeMode.NoResize;
                var a = SystemParameters.WorkArea; double x = opts.MiniX, y = opts.MiniY;
                if (!double.IsFinite(x + y) || x + 292 < SystemParameters.VirtualScreenLeft + 50 || x > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50 || y < SystemParameters.VirtualScreenTop || y > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50) { x = a.Right - 316; y = a.Top + 28; }
                ApplyRect(new(x, y, 292, 112)); SetChrome();
            }
            return;
        }
        if (first || prev == 2)
        {
            ResizeMode = ResizeMode.CanResize; SetChrome();
            ApplyRect(prev == 2 && !previousMain.IsEmpty && previousMain.Width > 0 ? previousMain : SavedBounds());
            if (prev == 2 && rememberMax) WindowState = WindowState.Maximized;
        }
        if (page != 1 && (prev == 1 || prev == 2 || first)) Readable();
        MinWidth = page == 1 ? 350 : Min(682, SystemParameters.WorkArea.Width - 8);
        MinHeight = page == 1 ? 186 : Min(580, SystemParameters.WorkArea.Height - 8);
    }
    void Compute(double cw, double ch)
    {
        viewW = W; viewH = Ht; compact = false; topBar = 68;
        if (page == 2) { viewW = 292; viewH = 112; return; }
        if (page != 1) return;
        // Replacing the viewbox child may itself issue a fractional SizeChanged
        // at 125/150% DPI. Only rebuild for a new client size.
        renderedWidth = cw;
        renderedHeight = ch;
        layoutGeneration++;
        double w = Max(350, cw), h = Max(186, ch);
        var scale = Max(1, Min(w / 940, h / 770));
        if (opts.Scale != 100 && w > 750 && h > 620) scale = Clamp(scale * opts.Scale / 100, .9, Max(1, Min(w / 705, h / 600)));
        viewW = Round(w / scale); viewH = Round(h / scale);
        compact = focusOnly || viewW < 605 || viewH < 416;
        topBar = compact ? 44 : viewH < 600 ? 56 : 68;
    }
    void ToggleFull()
    {
        if (page == 2) Navigate(1);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        if (!cinema)
        {
            if (!Monitor(hwnd, out var m)) return;
            preMax = WindowState == WindowState.Maximized; beforeCinema = CurrentBounds(); cinema = true;
            WindowState = WindowState.Normal;
            SetChrome(); Topmost = !Lab;
            var b = m.All;
            SetWindowPos(hwnd, 0, b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top, 0x14);
        }
        else
        {
            cinema = false; SetChrome(); Topmost = pinned && !Lab; ApplyRect(beforeCinema);
            if (preMax) WindowState = WindowState.Maximized;
        }
        uint corners = cinema ? 1u : 2u; DwmSetWindowAttribute(hwnd, 33, ref corners, 4);
        if (page == 1) Build(1); else RefreshTitleButtons();
        QueueSize();
    }
    void Maximize()
    {
        if (cinema) { ToggleFull(); return; }
        if (page == 2) { Navigate(1); return; }
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    void ToggleFocus()
    {
        if (page != 1) Navigate(1);
        if (compact) { focusOnly = false; if (!cinema) Readable(); }
        else focusOnly = true;
        Build(1); QueueSize();
    }
    Action? titleUpdate;
    void RefreshTitleButtons() => titleUpdate?.Invoke();
    void Toolbar()
    {
        double width = viewW, cy = topBar / 2;
        var h = Put(root, new Canvas { Background = Brushes.Transparent }, 0, 0, width, topBar);
        DragRegion(h);
        double right = width - 12;
        Button Tool(string icon, string hint, Action callback, double step = 36)
        {
            right -= step;
            return Put(h, IconBtn(icon, hint, callback), right, cy - 15, 32, 31);
        }
        Tool("\uE8BB", "收起到托盘，继续计量", Close);
        Button? max = null;
        if (!compact || width >= 535)
        {
            max = Tool("\uE922", "最大化或还原", Maximize);
            Tool("\uE921", "最小化到托盘", Close);
        }
        var full = Tool("\uE740", "全屏  F11", ToggleFull);
        if (!compact || width >= 394)
        {
            var pin = Tool("\uE718", "窗口置顶", () => { });
            void SetPin()
            {
                pin.Content = Glyph(pinned ? "\uE77A" : "\uE718", 15, pinned ? Blue : Mid);
                pin.Background = pinned ? B(LightBlue) : Brushes.Transparent;
                pin.ToolTip = pinned ? "取消置顶" : "窗口置顶"; Accessible(pin, (string)pin.ToolTip);
            }
            pin.Click += (_, _) => { pinned = !pinned; Topmost = (cinema || pinned) && !Lab; SetPin(); }; SetPin();
        }
        if (!compact && width >= 768) Tool("\uE8A7", "桌面悬浮窗  Ctrl+M", () => Navigate(2));
        if (page == 1) Tool(compact ? "\uE8A9" : "\uE91B", compact ? "展开完整面板  F" : "只看桑基图  F", ToggleFocus);
        titleUpdate = () =>
        {
            if (max != null) max.Content = Glyph(WindowState == WindowState.Maximized ? "\uE923" : "\uE922", 14, Mid);
            full.Content = Glyph(cinema ? "\uE73F" : "\uE740", 15, cinema ? Blue : Mid);
            full.ToolTip = cinema ? "退出全屏  F11 / Esc" : "进入全屏  F11";
            Accessible(full, (string)full.ToolTip);
        };
        RefreshTitleButtons();
        var mark = Put(h, new Image { Source = logo, Stretch = Stretch.Uniform }, compact ? 13 : 20, cy - (compact ? 12 : 16), compact ? 24 : 32, compact ? 24 : 32);
        RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
        if (compact) return;
        double tabWidth = Clamp(width * .35, 237, 350);
        bool title = right - tabWidth >= 234;
        if (title) Label(h, "PowerSankey", 62, cy - 16, 20, Ink, true, true);
        int[] ids = { 1, 3, 8, 4 }; double tabX = Min(right - tabWidth - 16, (width - tabWidth) / 2);
        Put(h, Seg(new[] { "实时", "账单", "传感器", "设置" }, Array.IndexOf(ids, page), i => Navigate(ids[i]), tabWidth, 36, 13.4), Max(title ? 203 : 66, tabX), cy - 18);
    }
}
