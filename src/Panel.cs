namespace Watts;

public static class Entry
{
    [STAThread]
    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            int command = args.Length > 0 && int.TryParse(args[0], out var p) ? p : 1;
            if (FindWindow(Cls, null) == 0)
            {
                if (Lab) throw new IOException("Lab meter is offline");
                Process.Start(new ProcessStartInfo(AppPath) { UseShellExecute = false }); return 0;
            }
            using var m = new Meter();
            for (int i = 0; i < 25 && !m.Read(); i++) Thread.Sleep(40);
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Log(ex); };
            var win = new PanelWindow(m, command); app.MainWindow = win;
            if (Lab && args.Contains("render")) return win.RenderTests(args.Contains("verify"));
            if (Lab) { win.Opacity = 0; win.ShowInTaskbar = false; win.ShowActivated = false; }
            if (Lab && args.Contains("livecheck")) win.LiveCheck();
            return app.Run(win);
        }
        catch (Exception ex) { Log(ex); return 1; }
    }
}
sealed partial class PanelWindow : Window
{
    const double W = 852, Ht = 744;
    readonly Meter meter;
    Options opts;
    int page = 1;
    Canvas root = new();
    Viewbox shell = new();
    DispatcherTimer timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
    Action<Frame, Info>? refresh;
    FlowPlot? flow;
    bool pinned = false, rendering = false;
    DateTime lastBeat = DateTime.MinValue;
    bool stale;
    int mode = 0, minutes = 5;
    TextBlock status = null!, clockLabel = null!;
    readonly BitmapFrame logo = new IconBitmapDecoder(new Uri("pack://application:,,,/PowerSankey.ico"), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.OrderBy(x => x.PixelWidth).Last();

    public PanelWindow(Meter m, int command)
    {
        meter = m; opts = Options.Load();
        Title = "PowerSankey"; Icon = logo; FontFamily = Sans;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize; WindowStartupLocation = WindowStartupLocation.Manual;
        PrepareResize();
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Auto);
        UseLayoutRounding = true;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook(Route);
            uint rounded = 2;
            DwmSetWindowAttribute(handle, 33, ref rounded, 4);
            StyleWindow();
        };
        Content = shell;
        Loaded += (_, _) => { timer.Start(); Update(true); };
        timer.Tick += (_, _) => { try { Update(); } catch (Exception e) { Log(e); timer.Stop(); Close(); } };
        Activated += (_, _) => { if (flow != null) { flow.Active = true; flow.Tune(); } };
        Deactivated += (_, _) => { if (flow != null) { flow.Active = false; flow.Tune(); } };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Close(); else { rememberMax = WindowState == WindowState.Maximized; RefreshTitleButtons(); QueueSize(); } };
        Closing += (_, _) => { timer.Stop(); if (page == 2 && !rendering) RememberMini(); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11) { ToggleFull(); e.Handled = true; return; }
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.None && page == 1) { ToggleFocus(); e.Handled = true; return; }
            if (e.Key == Key.Escape) { if (calibrating) CancelCal(); else if (cinema) ToggleFull(); else if (focusOnly) ToggleFocus(); else Close(); e.Handled = true; }
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                int dest = e.Key switch { Key.D1 => 1, Key.D2 => 3, Key.D3 => 8, Key.D4 => 4, Key.M => page == 2 ? 1 : 2, _ => 0 };
                if (dest != 0) { Navigate(dest); e.Handled = true; }
                if (e.Key == Key.S && page == 4) { SaveOptions(); e.Handled = true; }
            }
        };
        Build(command, true);
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref uint value, uint len);
    void StyleWindow()
    {
        if (new WindowInteropHelper(this).Handle == 0) return;
        uint d = Dark ? 1u : 0u;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref d, 4);
    }
    nint Route(nint h, int msg, nint w, nint l, ref bool done)
    {
        if (msg == 0x0024) { done = HandleLimits(h, l); return 0; }
        if (msg == 0x800C)
        {
            Dispatcher.BeginInvoke(() => { Navigate((int)w); if (!Lab) Activate(); });
            done = true;
        }
        if (msg == 0x001A && opts.Theme == 0 && page != 4) Dispatcher.BeginInvoke(() => Build(page));
        return 0;
    }
    void RememberMini()
    {
        opts.MiniX = Left; opts.MiniY = Top;
        try { opts.Save(); } catch (Exception ex) { Log(ex); }
    }
    void Navigate(int dest)
    {
        if (page == dest) { if (page == 1 && compact) ToggleFocus(); return; }
        if (dest == 2 && cinema) ToggleFull();
        if (dest != 1) focusOnly = false;
        if (page == 2 && !rendering) RememberMini();
        if (page != 2 && dest == 2) { previousMain = CurrentBounds(); rememberMax = WindowState == WindowState.Maximized; if (!rendering) SavePlacement(); }
        if (calibrating) CancelCal();
        Build(dest);
    }
    void Build(int dest, bool first = false)
    {
        if (layoutBusy) return;
        layoutBusy = true;
        try { Compose(dest, first); } finally { layoutBusy = false; }
    }
    void Compose(int dest, bool first)
    {
        if (flow != null) { flow.Active = false; flow.Tune(); flow = null; }
        refresh = null; titleUpdate = null;
        var prev = page; page = dest;
        Dark = opts.Theme == 2 || opts.Theme == 0 &&
            (int)(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) ?? 1) == 0;
        StyleWindow();
        Topmost = !rendering && (!Lab && (page == 2 || pinned || cinema));
        ShowInTaskbar = page != 2 && !Lab;
        Place(prev, first);
        Compute(ready && !rendering && ActualWidth > 0 ? ActualWidth : Width, ready && !rendering && ActualHeight > 0 ? ActualHeight : Height);
        root = new Canvas { Width = viewW, Height = viewH, ClipToBounds = true };
        root.Background = Dark ? Grad("192744", "111B2D", "0B1828", 64) : Grad("E3EFFF", "EFF4FB", "E3F5FA", 63);
        Background = B(BackgroundColor());
        shell.Child = root;

        if (page == 2) Mini();
        else
        {
            Toolbar();
            switch (page)
            {
                case 3: Bills(); break;
                case 4: Settings(); break;
                case 8: Devices(); break;
                default: Dashboard(); break;
            }
            if (!compact) Footer();
        }
        Refresh();
        if (!first && prev != page && !rendering && opts.Motion == 1 && SystemParameters.ClientAreaAnimation)
        {
            var t = new System.Windows.Media.Animation.DoubleAnimation(.70, 1, TimeSpan.FromMilliseconds(145)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
            root.BeginAnimation(OpacityProperty, t);
        }
    }
    static string BackgroundColor() => Skin.Background;
    void DragRegion(Canvas el)
    {
        el.MouseLeftButtonDown += (_, ev) =>
        {
            if (ev.ChangedButton == MouseButton.Left && ev.ButtonState == MouseButtonState.Pressed)
            {
                if (ev.ClickCount == 2) { Maximize(); ev.Handled = true; return; }
                if (cinema) return;
                try { DragMove(); } catch (InvalidOperationException) { }
            }
        };
    }
    void Footer()
    {
        double y = viewH - (page == 1 && viewH < 590 ? 29 : 34);
        status = Label(root, "", 22, y, 12.2, Mid);
        status.MaxWidth = viewW * .59; status.TextTrimming = TextTrimming.CharacterEllipsis;
        clockLabel = Right(root, "", viewW * .60, y, viewW * .40 - 23, 12.2, Muted);
    }
    void Update(bool force = false)
    {
        if (FindWindow(Cls, null) == 0) { if (!rendering) Close(); return; }
        bool diff = meter.Read();
        if (!force && !diff && stale == meter.Stale && (DateTime.UtcNow - lastBeat).TotalSeconds < 3) return;
        Refresh();
    }
    void Refresh()
    {
        stale = meter.Stale;
        var f = stale ? Frame.Blank : meter.Last; var h = meter.Header;
        if (page != 2 && !compact)
        {
            status.Text = h.DB == 0 ? "●  账本写入异常，请检查磁盘空间" : stale ? "●  正在等待后台数据" : !double.IsFinite(f.Wall) ? "●  插座数据不足，本段暂停计费" :
                h.Price < 0 ? "●  正在记录用电量，请在设置中填写电价" : $"●  正在计量   ·   {meter.PC}   ·   {h.Interval} 秒采样";
            status.Foreground = B(h.DB == 0 || stale || !double.IsFinite(f.Wall) ? Orange : Mint);
            clockLabel.Text = f.Time == 0 ? "" : (viewW < 748 ? "" : $"本次计量 {Duration(h.Session.Seconds)}    ·    ") + DateTimeOffset.FromUnixTimeMilliseconds(f.Time).LocalDateTime.ToString("HH:mm:ss");
        }
        refresh?.Invoke(f, h); lastBeat = DateTime.UtcNow;
    }
    void Mini()
    {
        root.Background = B(Surface); DragRegion(root);
        var main = Label(root, "", 15, 7, 25, Ink, true, true);
        var badge = Put(root, Badge("估算", Orange, Honey, 10.5), 121, 14);
        Put(root, IconBtn("\uE740", "恢复主窗口", () => Navigate(1)), 222, 7, 30, 30);
        Put(root, IconBtn("\uE8BB", "收起到托盘", Close), 254, 7, 30, 30);
        var plot = Put(root, new Trace { Minutes = 1, Tiny = true, IsHitTestVisible = false }, 12, 45, 267, 32);
        var parts = Label(root, "", 16, 84, 12.5, Mid, true);
        root.ToolTip = "拖动调整位置，双击恢复主窗口";
        root.PreviewMouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { Navigate(1); e.Handled = true; } };
        refresh = (f, h) =>
        {
            main.Text = WattsOf(f.Load); SetBadge(badge, f.State, f.Direct ? Mint : Orange, f.Direct ? Sea : Honey);
            parts.Text = $"CPU  {WattsOf(f.Cpu)}     GPU  {f.GpuName}"; plot.Set(meter.History);
        };
    }
}
sealed class BatteryMark : FrameworkElement
{
    int percent; bool charging;
    public BatteryMark(int p, bool ch) { percent = p; charging = ch; Width = 26; Height = 14; }
    protected override void OnRender(DrawingContext dc)
    {
        var ink = B(Mint);
        dc.DrawRoundedRectangle(null, new Pen(ink, 1.2), new(1, 1, 21.5, 12), 3.2, 3.2);
        dc.DrawRoundedRectangle(ink, null, new(24, 4.5, 1.8, 5), 1, 1);
        if (percent > 0) dc.DrawRoundedRectangle(ink, null, new(3, 3, 17.5 * percent / 100, 8), 1.5, 1.5);
        if (charging) dc.DrawGeometry(B(Surface), null, Geometry.Parse("M13,1 L8,8 L11,8 L10,13 L16,6 L13,6 Z"));
    }
}
